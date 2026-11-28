using AutoMapper;
using Diclin.Application.Common.Exceptions;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace Diclin.Application.Services.Appointments;

/// <summary>
/// Dentist working hours and free slots.
/// Used by: DentistsController through IDentistScheduleService.
/// Rules:
///   - Each dentist sets their own fixed weekly schedule (one row per working day); it stays until the dentist changes it.
///   - One period per day; EndTime must be after StartTime; the day must fit at least one slot.
///   - Free slots = working hours of that weekday cut into AppointmentSlotMinutes pieces,
///     minus slots that overlap a Pending/Approved/Completed appointment, minus past times today.
/// </summary>
// ───── Value reference ─────
// dentistWithSchedule  = Dentist row with User and WorkingHours (tracked when editing)
// workingDay           = the dentist's working period for the requested weekday (null = day off)
// bookedAppointments   = appointments that already hold time on that day
// freeSlots            = final list of free slots returned to the client
// scheduleSlots        = final public schedule returned to visitors (time + dentist + booked/free, no patient data)
public class DentistScheduleService(
    IDentistRepository dentistRepository,
    IAppointmentRepository appointmentRepository,
    IGenericRepository<DentistWorkingHours> workingHoursRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IMapper mapper,
    ILogger<DentistScheduleService> logger) : IDentistScheduleService
{
    public async Task<IReadOnlyList<DentistDto>> ListDentistsAsync(CancellationToken cancellationToken = default)
        => mapper.Map<List<DentistDto>>(await dentistRepository.ListActiveAsync(cancellationToken));

    public async Task<DentistScheduleDto> GetScheduleAsync(int dentistId, CancellationToken cancellationToken = default)
    {
        var dentistWithSchedule = await dentistRepository.GetWithScheduleAsync(dentistId, cancellationToken)
            ?? throw new NotFoundException(nameof(Dentist), dentistId);

        return mapper.Map<DentistScheduleDto>(dentistWithSchedule);
    }

    public Task<DentistScheduleDto> GetMyScheduleAsync(CancellationToken cancellationToken = default)
        => GetScheduleAsync(RequireMyDentistId(), cancellationToken);

    public async Task<DentistScheduleDto> SetMyScheduleAsync(SetWorkingHoursDto setWorkingHoursDto, CancellationToken cancellationToken = default)
    {
        var myDentistId = RequireMyDentistId();
        ValidateWorkingDays(setWorkingHoursDto);

        var dentistWithSchedule = await dentistRepository.GetWithScheduleAsync(myDentistId, cancellationToken)
            ?? throw new NotFoundException(nameof(Dentist), myDentistId);

        dentistWithSchedule.AppointmentSlotMinutes = setWorkingHoursDto.AppointmentSlotMinutes;

        // Update days that stay, remove days that became days off, add new days
        // (in place, so the unique "one row per dentist per day" index is never broken mid-save)
        var requestedDays = setWorkingHoursDto.WorkingDays.ToDictionary(day => day.DayOfWeek);
        foreach (var existingDay in dentistWithSchedule.WorkingHours.ToList())
        {
            if (requestedDays.Remove(existingDay.DayOfWeek, out var requestedDay))
                mapper.Map(requestedDay, existingDay);
            else
                workingHoursRepository.Remove(existingDay);
        }
        foreach (var newDay in requestedDays.Values)
        {
            var newWorkingDay = mapper.Map<DentistWorkingHours>(newDay);
            newWorkingDay.DentistId = myDentistId;
            await workingHoursRepository.AddAsync(newWorkingDay, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Dentist {DentistId} updated working hours ({DayCount} days)", myDentistId, setWorkingHoursDto.WorkingDays.Count);

        return await GetScheduleAsync(myDentistId, cancellationToken);
    }

    public async Task<IReadOnlyList<AvailableSlotDto>> GetAvailableSlotsAsync(int dentistId, DateOnly date, CancellationToken cancellationToken = default)
    {
        if (date < BookingRules.Today || date > BookingRules.Today.AddDays(BookingRules.MaxDaysAhead))
            throw new ValidationException(nameof(date), $"Date must be between today and {BookingRules.MaxDaysAhead} days ahead.");

        var dentistWithSchedule = await dentistRepository.GetWithScheduleAsync(dentistId, cancellationToken)
            ?? throw new NotFoundException(nameof(Dentist), dentistId);

        var workingDay = dentistWithSchedule.WorkingHours.FirstOrDefault(day => day.DayOfWeek == date.DayOfWeek);
        if (workingDay is null || !dentistWithSchedule.User.IsActive)
            return [];

        var bookedAppointments = await appointmentRepository.GetBookedAsync(dentistId, date, date, cancellationToken);
        var earliestStart = date == BookingRules.Today ? BookingRules.NowTime : TimeOnly.MinValue;

        var freeSlots = BuildSlots(workingDay, dentistWithSchedule.AppointmentSlotMinutes)
            .Where(slot => slot.Start >= earliestStart && !IsTaken(bookedAppointments, slot.Start, slot.End))
            .Select(slot => new AvailableSlotDto { DentistId = dentistId, Date = date, StartTime = slot.Start, EndTime = slot.End })
            .ToList();

        return freeSlots;
    }

    public async Task<IReadOnlyList<PublicScheduleSlotDto>> GetPublicScheduleAsync(int? dentistId, DateOnly? fromDate, DateOnly? toDate, CancellationToken cancellationToken = default)
    {
        // Default: the next 7 days. Never in the past, never longer than PublicScheduleMaxDays.
        var firstDay = fromDate is null || fromDate < BookingRules.Today ? BookingRules.Today : fromDate.Value;
        var lastDay = toDate ?? firstDay.AddDays(6);
        if (lastDay < firstDay)
            throw new ValidationException(nameof(toDate), "To date must be after From date.");
        if (lastDay.DayNumber - firstDay.DayNumber >= BookingRules.PublicScheduleMaxDays)
            throw new ValidationException(nameof(toDate), $"The schedule can show at most {BookingRules.PublicScheduleMaxDays} days at a time.");

        var dentists = dentistId is null
            ? (await dentistRepository.ListActiveAsync(cancellationToken)).Select(d => d.Id).ToList()
            : [dentistId.Value];

        var bookedAppointments = await appointmentRepository.GetBookedAsync(dentistId, firstDay, lastDay, cancellationToken);

        var scheduleSlots = new List<PublicScheduleSlotDto>();
        foreach (var scheduleDentistId in dentists)
        {
            var dentistWithSchedule = await dentistRepository.GetWithScheduleAsync(scheduleDentistId, cancellationToken);
            if (dentistWithSchedule is null || !dentistWithSchedule.User.IsActive)
                continue;

            for (var day = firstDay; day <= lastDay; day = day.AddDays(1))
            {
                var workingDay = dentistWithSchedule.WorkingHours.FirstOrDefault(w => w.DayOfWeek == day.DayOfWeek);
                if (workingDay is null)
                    continue;

                var dayBookings = bookedAppointments.Where(a => a.DentistId == scheduleDentistId && a.Date == day).ToList();
                scheduleSlots.AddRange(BuildSlots(workingDay, dentistWithSchedule.AppointmentSlotMinutes)
                    .Select(slot => new PublicScheduleSlotDto
                    {
                        DentistId = scheduleDentistId,
                        DentistName = dentistWithSchedule.User.FullName,
                        Date = day,
                        StartTime = slot.Start,
                        EndTime = slot.End,
                        IsBooked = IsTaken(dayBookings, slot.Start, slot.End)
                    }));
            }
        }

        return scheduleSlots.OrderBy(s => s.Date).ThenBy(s => s.StartTime).ThenBy(s => s.DentistName).ToList();
    }

    /// <summary>Cuts a working period into slots of the dentist's length (stops before midnight wrap).</summary>
    private static IEnumerable<(TimeOnly Start, TimeOnly End)> BuildSlots(DentistWorkingHours workingDay, int slotMinutes)
    {
        var slotLength = TimeSpan.FromMinutes(slotMinutes);
        for (var slotStart = workingDay.StartTime;
             slotStart.Add(slotLength) <= workingDay.EndTime && slotStart.Add(slotLength) > slotStart;
             slotStart = slotStart.Add(slotLength))
            yield return (slotStart, slotStart.Add(slotLength));
    }

    /// <summary>True when any booked appointment overlaps the slot.</summary>
    private static bool IsTaken(IEnumerable<Appointment> bookedAppointments, TimeOnly slotStart, TimeOnly slotEnd)
        => bookedAppointments.Any(a => a.StartTime < slotEnd && a.EndTime > slotStart);

    private static void ValidateWorkingDays(SetWorkingHoursDto setWorkingHoursDto)
    {
        var errors = new Dictionary<string, string[]>();

        if (setWorkingHoursDto.WorkingDays.GroupBy(day => day.DayOfWeek).Any(group => group.Count() > 1))
            errors["WorkingDays"] = ["Each day can appear only once."];

        var slotLength = TimeSpan.FromMinutes(setWorkingHoursDto.AppointmentSlotMinutes);
        foreach (var workingDay in setWorkingHoursDto.WorkingDays)
        {
            if (workingDay.EndTime <= workingDay.StartTime)
                errors[$"WorkingDays.{workingDay.DayOfWeek}"] = ["End time must be after start time."];
            else if (workingDay.EndTime - workingDay.StartTime < slotLength)
                errors[$"WorkingDays.{workingDay.DayOfWeek}"] = ["The working period is shorter than one appointment slot."];
        }

        if (errors.Count > 0)
            throw new ValidationException(errors);
    }

    private int RequireMyDentistId()
        => currentUser.DentistId ?? throw new ForbiddenException("Only dentists have working hours.");
}
