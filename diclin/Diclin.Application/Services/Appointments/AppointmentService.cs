using System.Globalization;
using System.Linq.Expressions;
using AutoMapper;
using Diclin.Application.Common.Exceptions;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Diclin.Application.Services.Appointments;

/// <summary>
/// Appointment business rules.
/// Used by: AppointmentsController through IAppointmentService.
/// Visibility:
///   - Dentist: own appointments only; asking for another dentist → 403.
///   - Head dentist (Dentist.IsHeadDentist), Secretary, Admin: all dentists, or one chosen dentist.
///   - Patient: own appointments and those of dependents they are guardian of.
/// Booking:
///   - Dentist must be active and have working hours for that weekday; the appointment must fit inside them.
///   - Patient must not be archived. Dates from today up to BookingRules.MaxDaysAhead.
///   - No overlaps: a dentist never has two Pending/Approved/Completed appointments at the same time
///     (checked for patient requests, staff bookings and edits → 409).
///   - Bookings outside the dentist's working hours are refused for everyone, staff included (→ 422).
///   - Patient requests: for themselves or a dependent they are guardian of; start at least 30 minutes from now;
///     length = dentist's slot; at most 3 pending requests per patient.
///   - Patient cancellation: reason required; a confirmed (Approved) appointment only 24 h or more before it starts.
/// Status workflow (anything else → 422):
///   Pending  → Approved (staff) | Rejected (staff, reason required) | Cancelled (staff or the patient)
///   Approved → Completed (staff, from the appointment day) | Cancelled (staff, or the patient before it starts)
/// Notifications: approval → in-app message + SMS reminders 24 h and 1 h before; rejection → in-app message;
/// cancel/reject/complete/reschedule → reminders not yet sent are removed.
/// </summary>
// ───── Value reference ─────
// appointmentFilter    = period/date range, dentist, patient, status, page and sort sent by the client
// dentistScope         = the dentist whose appointments the caller may see (null = all dentists)
// appointmentFilterExpr= final WHERE condition built from appointmentFilter + visibility
// pagedAppointments    = final page of appointments returned to the client
// todayAppointments    = final unpaged list for today, ordered by start time
// savedAppointment     = the Appointment row after saving
// dentistWithSchedule  = dentist row with working hours, used to check the booking time
public class AppointmentService(
    IAppointmentRepository appointmentRepository,
    IDentistRepository dentistRepository,
    IPatientRepository patientRepository,
    IGenericRepository<Notification> notificationRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IMapper mapper,
    ILogger<AppointmentService> logger) : IAppointmentService
{
    /// <summary>Longest custom date range for the paged list.</summary>
    public const int MaxSearchRangeDays = 366;

    public async Task<IReadOnlyList<AppointmentDto>> GetTodayAsync(int? dentistId, CancellationToken cancellationToken = default)
    {
        var dentistScope = ResolveDentistScope(dentistId);
        var todayAppointments = await appointmentRepository.GetDayAsync(BookingRules.Today, dentistScope, cancellationToken);
        return mapper.Map<List<AppointmentDto>>(todayAppointments);
    }

    public Task<PagedResult<AppointmentDto>> SearchAsync(AppointmentFilterDto appointmentFilter, CancellationToken cancellationToken = default)
    {
        var dentistScope = ResolveDentistScope(appointmentFilter.DentistId);
        Expression<Func<Appointment, bool>> visibilityFilter = a => dentistScope == null || a.DentistId == dentistScope;
        return SearchCoreAsync(appointmentFilter, visibilityFilter, cancellationToken);
    }

    public Task<PagedResult<AppointmentDto>> GetMyAppointmentsAsync(AppointmentFilterDto appointmentFilter, CancellationToken cancellationToken = default)
    {
        var myPatientId = currentUser.PatientId ?? throw new ForbiddenException("Only patients have their own appointments list.");

        // Own appointments + dependents' appointments (patientId filter may narrow it to one of them)
        var dentistId = appointmentFilter.DentistId;
        Expression<Func<Appointment, bool>> visibilityFilter = a =>
            (a.PatientId == myPatientId || a.Patient.GuardianId == myPatientId)
            && (dentistId == null || a.DentistId == dentistId);
        return SearchCoreAsync(appointmentFilter, visibilityFilter, cancellationToken);
    }

    public async Task<AppointmentDto> GetByIdAsync(int appointmentId, CancellationToken cancellationToken = default)
    {
        var savedAppointment = await appointmentRepository.GetForUpdateAsync(appointmentId, cancellationToken)
            ?? throw new NotFoundException(nameof(Appointment), appointmentId);

        EnsureCanSee(savedAppointment);
        return mapper.Map<AppointmentDto>(savedAppointment);
    }

    public async Task<AppointmentDto> RequestAsync(RequestAppointmentDto requestAppointmentDto, CancellationToken cancellationToken = default)
    {
        var myPatientId = currentUser.PatientId ?? throw new ForbiddenException("Only patients can request appointments.");

        // For myself, or for a dependent (minor) I am the guardian of
        var bookedForPatientId = requestAppointmentDto.PatientId ?? myPatientId;
        var bookedForPatient = await LoadBookablePatientAsync(bookedForPatientId, cancellationToken);
        if (bookedForPatientId != myPatientId && bookedForPatient.GuardianId != myPatientId)
            throw new ForbiddenException("You can request appointments only for yourself or for a dependent you are guardian of.");

        var dentistWithSchedule = await LoadBookableDentistAsync(requestAppointmentDto.DentistId, cancellationToken);
        var endTime = requestAppointmentDto.StartTime.AddMinutes(dentistWithSchedule.AppointmentSlotMinutes);

        var earliestStart = DateTime.Now.AddMinutes(BookingRules.MinMinutesBeforeRequest);
        if (requestAppointmentDto.Date.ToDateTime(requestAppointmentDto.StartTime) < earliestStart)
            throw new ValidationException(nameof(requestAppointmentDto.StartTime),
                $"Requests must start at least {BookingRules.MinMinutesBeforeRequest} minutes from now.");

        EnsureBookableTime(dentistWithSchedule, requestAppointmentDto.Date, requestAppointmentDto.StartTime, endTime);

        // The limit is per patient: a guardian can still book for each child separately
        var pendingCount = await appointmentRepository.CountAsync(a => a.PatientId == bookedForPatientId
            && a.Status == AppointmentStatus.Pending && a.Date >= BookingRules.Today, cancellationToken);
        if (pendingCount >= BookingRules.MaxPendingRequestsPerPatient)
            throw new BusinessRuleException($"There are already {pendingCount} requests waiting for approval for this patient.");

        await EnsureSlotIsFreeAsync(dentistWithSchedule.Id, requestAppointmentDto.Date, requestAppointmentDto.StartTime, endTime,
            exceptAppointmentId: null, cancellationToken);

        var savedAppointment = mapper.Map<Appointment>(requestAppointmentDto);
        savedAppointment.PatientId = bookedForPatientId;
        savedAppointment.EndTime = endTime;
        savedAppointment.Status = AppointmentStatus.Pending;

        await appointmentRepository.AddAsync(savedAppointment, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Patient {PatientId} requested appointment {AppointmentId} for patient {BookedForPatientId}",
            myPatientId, savedAppointment.Id, bookedForPatientId);
        return await GetByIdAsync(savedAppointment.Id, cancellationToken);
    }

    public async Task<AppointmentDto> CreateAsync(CreateAppointmentDto createAppointmentDto, CancellationToken cancellationToken = default)
    {
        if (createAppointmentDto.Status is not (AppointmentStatus.Pending or AppointmentStatus.Approved))
            throw new ValidationException(nameof(createAppointmentDto.Status), "A new appointment can only be Pending or Approved.");

        ResolveDentistScope(createAppointmentDto.DentistId);
        await LoadBookablePatientAsync(createAppointmentDto.PatientId, cancellationToken);
        var dentistWithSchedule = await LoadBookableDentistAsync(createAppointmentDto.DentistId, cancellationToken);
        EnsureBookableTime(dentistWithSchedule, createAppointmentDto.Date, createAppointmentDto.StartTime, createAppointmentDto.EndTime);
        await EnsureSlotIsFreeAsync(createAppointmentDto.DentistId, createAppointmentDto.Date, createAppointmentDto.StartTime,
            createAppointmentDto.EndTime, exceptAppointmentId: null, cancellationToken);

        var savedAppointment = mapper.Map<Appointment>(createAppointmentDto);
        await appointmentRepository.AddAsync(savedAppointment, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (savedAppointment.Status == AppointmentStatus.Approved)
        {
            var approvedAppointment = (await appointmentRepository.GetForUpdateAsync(savedAppointment.Id, cancellationToken))!;
            approvedAppointment.ReviewedByUserId = currentUser.UserId;
            await AddApprovalNotificationsAsync(approvedAppointment, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation("Appointment {AppointmentId} booked by user {UserId}", savedAppointment.Id, currentUser.UserId);
        return await GetByIdAsync(savedAppointment.Id, cancellationToken);
    }

    public async Task<AppointmentDto> UpdateAsync(int appointmentId, UpdateAppointmentDto updateAppointmentDto, CancellationToken cancellationToken = default)
    {
        var savedAppointment = await appointmentRepository.GetForUpdateAsync(appointmentId, cancellationToken)
            ?? throw new NotFoundException(nameof(Appointment), appointmentId);

        EnsureCanSee(savedAppointment);
        ResolveDentistScope(updateAppointmentDto.DentistId);

        if (savedAppointment.Status is not (AppointmentStatus.Pending or AppointmentStatus.Approved))
            throw new BusinessRuleException($"A {savedAppointment.Status} appointment cannot be edited.");

        var dentistWithSchedule = await LoadBookableDentistAsync(updateAppointmentDto.DentistId, cancellationToken);
        EnsureBookableTime(dentistWithSchedule, updateAppointmentDto.Date, updateAppointmentDto.StartTime, updateAppointmentDto.EndTime);
        await EnsureSlotIsFreeAsync(updateAppointmentDto.DentistId, updateAppointmentDto.Date, updateAppointmentDto.StartTime,
            updateAppointmentDto.EndTime, exceptAppointmentId: appointmentId, cancellationToken);

        var timeChanged = savedAppointment.DentistId != updateAppointmentDto.DentistId
            || savedAppointment.Date != updateAppointmentDto.Date
            || savedAppointment.StartTime != updateAppointmentDto.StartTime;

        mapper.Map(updateAppointmentDto, savedAppointment);
        savedAppointment.Dentist = dentistWithSchedule;
        savedAppointment.UpdatedAt = DateTime.UtcNow;

        // Reminders follow the new time
        if (timeChanged && savedAppointment.Status == AppointmentStatus.Approved)
        {
            RemoveUnsentReminders(savedAppointment);
            AddReminders(savedAppointment);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetByIdAsync(appointmentId, cancellationToken);
    }

    public async Task<AppointmentDto> ChangeStatusAsync(int appointmentId, ChangeAppointmentStatusDto changeStatusDto, CancellationToken cancellationToken = default)
    {
        var savedAppointment = await appointmentRepository.GetForUpdateAsync(appointmentId, cancellationToken)
            ?? throw new NotFoundException(nameof(Appointment), appointmentId);

        EnsureCanSee(savedAppointment);

        var oldStatus = savedAppointment.Status;
        var newStatus = changeStatusDto.NewStatus;
        var reason = string.IsNullOrWhiteSpace(changeStatusDto.Reason) ? null : changeStatusDto.Reason.Trim();
        var isPatient = currentUser.Role == UserRole.Patient;

        if (isPatient && newStatus != AppointmentStatus.Cancelled)
            throw new ForbiddenException("Patients can only cancel their appointments.");

        switch (oldStatus, newStatus)
        {
            case (AppointmentStatus.Pending, AppointmentStatus.Approved):
                savedAppointment.ReviewedByUserId = currentUser.UserId;
                await AddApprovalNotificationsAsync(savedAppointment, cancellationToken);
                break;

            case (AppointmentStatus.Pending, AppointmentStatus.Rejected):
                savedAppointment.RejectionReason = reason
                    ?? throw new ValidationException(nameof(changeStatusDto.Reason), "A reason is required when rejecting a request.");
                savedAppointment.ReviewedByUserId = currentUser.UserId;
                await AddInAppNotificationAsync(savedAppointment, NotificationType.AppointmentRejected,
                    FormatMessage(AppointmentMessages.Rejected, savedAppointment, reason), cancellationToken);
                break;

            case (AppointmentStatus.Pending or AppointmentStatus.Approved, AppointmentStatus.Cancelled):
                if (isPatient)
                {
                    // Patients must give a reason, and a confirmed appointment can be cancelled only 24 h before it starts
                    if (reason is null)
                        throw new ValidationException(nameof(changeStatusDto.Reason), "Please write the reason for cancelling.");
                    if (oldStatus == AppointmentStatus.Approved
                        && savedAppointment.Date.ToDateTime(savedAppointment.StartTime) - DateTime.Now < BookingRules.PatientCancelNotice)
                        throw new BusinessRuleException(
                            $"Confirmed appointments can be cancelled online only {BookingRules.PatientCancelNotice.TotalHours:0} hours before they start. Please call the clinic.");
                }
                savedAppointment.CancellationReason = reason;
                RemoveUnsentReminders(savedAppointment);
                break;

            case (AppointmentStatus.Approved, AppointmentStatus.Completed):
                if (savedAppointment.Date > BookingRules.Today)
                    throw new BusinessRuleException("An appointment can be completed only on or after its day.");
                RemoveUnsentReminders(savedAppointment);
                break;

            default:
                throw new BusinessRuleException($"An appointment cannot change from {oldStatus} to {newStatus}.");
        }

        savedAppointment.Status = newStatus;
        savedAppointment.UpdatedAt = DateTime.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Appointment {AppointmentId}: {OldStatus} → {NewStatus} by user {UserId}",
            appointmentId, oldStatus, newStatus, currentUser.UserId);
        return mapper.Map<AppointmentDto>(savedAppointment);
    }

    // ---------- Search ----------

    private async Task<PagedResult<AppointmentDto>> SearchCoreAsync(
        AppointmentFilterDto appointmentFilter, Expression<Func<Appointment, bool>> visibilityFilter, CancellationToken cancellationToken)
    {
        var appointmentFilterExpr = visibilityFilter;

        var (fromDate, toDate) = ResolveDateRange(appointmentFilter);
        if (fromDate is not null)
            appointmentFilterExpr = appointmentFilterExpr.And(a => a.Date >= fromDate);
        if (toDate is not null)
            appointmentFilterExpr = appointmentFilterExpr.And(a => a.Date <= toDate);

        if (appointmentFilter.PatientId is not null)
            appointmentFilterExpr = appointmentFilterExpr.And(a => a.PatientId == appointmentFilter.PatientId);
        if (appointmentFilter.Status is not null)
            appointmentFilterExpr = appointmentFilterExpr.And(a => a.Status == appointmentFilter.Status);

        var nameWords = (appointmentFilter.PatientName ?? appointmentFilter.SearchTerm ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5);
        foreach (var nameWord in nameWords)
            appointmentFilterExpr = appointmentFilterExpr.And(a =>
                a.Patient.User.FirstName.Contains(nameWord)
                || (a.Patient.User.MiddleName != null && a.Patient.User.MiddleName.Contains(nameWord))
                || a.Patient.User.LastName.Contains(nameWord));

        var appointmentsQuery = new PagedQuery<Appointment>(appointmentFilter)
        {
            Filter = appointmentFilterExpr,
            OrderBy = BuildOrderBy(appointmentFilter)
        };
        appointmentsQuery.Includes.Add(a => a.Patient.User);
        appointmentsQuery.Includes.Add(a => a.Dentist.User);

        var pagedAppointments = await appointmentRepository.GetPagedAsync(appointmentsQuery, cancellationToken);
        return pagedAppointments.Map(mapper.Map<AppointmentDto>);
    }

    /// <summary>FromDate/ToDate win over Period. Period: Daily = today, Weekly = this week, Monthly = this month.</summary>
    private static (DateOnly? FromDate, DateOnly? ToDate) ResolveDateRange(AppointmentFilterDto appointmentFilter)
    {
        if (appointmentFilter.FromDate is not null || appointmentFilter.ToDate is not null)
        {
            if (appointmentFilter.FromDate > appointmentFilter.ToDate)
                throw new ValidationException(nameof(appointmentFilter.FromDate), "From date must be before To date.");
            if (appointmentFilter.FromDate is not null && appointmentFilter.ToDate is not null
                && appointmentFilter.ToDate.Value.DayNumber - appointmentFilter.FromDate.Value.DayNumber > MaxSearchRangeDays)
                throw new ValidationException(nameof(appointmentFilter.ToDate), $"The date range can be at most {MaxSearchRangeDays} days.");
            return (appointmentFilter.FromDate, appointmentFilter.ToDate);
        }

        var today = BookingRules.Today;
        return appointmentFilter.Period switch
        {
            DashboardPeriod.Daily => (today, today),
            DashboardPeriod.Weekly => (BookingRules.StartOfWeek(today), BookingRules.StartOfWeek(today).AddDays(6)),
            DashboardPeriod.Monthly => (new DateOnly(today.Year, today.Month, 1), new DateOnly(today.Year, today.Month, 1).AddMonths(1).AddDays(-1)),
            _ => (null, null)
        };
    }

    /// <summary>sortBy: date (default: date then start time), patientName, dentistName, status, createdAt.</summary>
    private static Func<IQueryable<Appointment>, IOrderedQueryable<Appointment>> BuildOrderBy(PagingParams paging)
    {
        var descending = paging.SortDescending;
        return (paging.SortBy?.ToLowerInvariant()) switch
        {
            "patientname" => q => descending
                ? q.OrderByDescending(a => a.Patient.User.FirstName).ThenByDescending(a => a.Patient.User.LastName)
                : q.OrderBy(a => a.Patient.User.FirstName).ThenBy(a => a.Patient.User.LastName),
            "dentistname" => q => descending
                ? q.OrderByDescending(a => a.Dentist.User.FirstName).ThenBy(a => a.Date).ThenBy(a => a.StartTime)
                : q.OrderBy(a => a.Dentist.User.FirstName).ThenBy(a => a.Date).ThenBy(a => a.StartTime),
            "status" => q => descending
                ? q.OrderByDescending(a => a.Status).ThenBy(a => a.Date).ThenBy(a => a.StartTime)
                : q.OrderBy(a => a.Status).ThenBy(a => a.Date).ThenBy(a => a.StartTime),
            "createdat" => q => descending ? q.OrderByDescending(a => a.CreatedAt) : q.OrderBy(a => a.CreatedAt),
            _ => q => descending
                ? q.OrderByDescending(a => a.Date).ThenByDescending(a => a.StartTime)
                : q.OrderBy(a => a.Date).ThenBy(a => a.StartTime)
        };
    }

    // ---------- Visibility ----------

    /// <summary>
    /// Which dentist's appointments the caller may see. Normal dentist → always their own id;
    /// head dentist / secretary / admin → the requested dentist, or null (= all).
    /// </summary>
    private int? ResolveDentistScope(int? requestedDentistId)
    {
        if (currentUser.Role != UserRole.Dentist || currentUser.IsHeadDentist)
            return requestedDentistId;

        var myDentistId = currentUser.DentistId ?? throw new ForbiddenException("Dentist profile not found.");
        if (requestedDentistId is not null && requestedDentistId != myDentistId)
            throw new ForbiddenException("You can only view your own appointments. Ask the head dentist for others.");

        return myDentistId;
    }

    private void EnsureCanSee(Appointment appointment)
    {
        switch (currentUser.Role)
        {
            case UserRole.Patient when appointment.PatientId != currentUser.PatientId
                                    && appointment.Patient.GuardianId != currentUser.PatientId:
                throw new ForbiddenException("You can only view your own appointments.");
            case UserRole.Dentist when !currentUser.IsHeadDentist && appointment.DentistId != currentUser.DentistId:
                throw new ForbiddenException("You can only view your own appointments. Ask the head dentist for others.");
        }
    }

    // ---------- Booking checks ----------

    private async Task<Patient> LoadBookablePatientAsync(int patientId, CancellationToken cancellationToken)
    {
        var patient = await patientRepository.GetByIdAsync(patientId, cancellationToken)
            ?? throw new NotFoundException(nameof(Patient), patientId);
        if (patient.IsArchived)
            throw new BusinessRuleException("This patient is in the archive. Restore the patient before booking.");
        return patient;
    }

    /// <summary>
    /// A dentist can never have two overlapping appointments that hold time (Pending, Approved, Completed).
    /// <paramref name="exceptAppointmentId"/> = the appointment being edited (it may keep its own time).
    /// </summary>
    private async Task EnsureSlotIsFreeAsync(int dentistId, DateOnly date, TimeOnly startTime, TimeOnly endTime,
        int? exceptAppointmentId, CancellationToken cancellationToken)
    {
        var bookedThatDay = await appointmentRepository.GetBookedAsync(dentistId, date, date, cancellationToken);
        var clashingAppointment = bookedThatDay.FirstOrDefault(a => a.Id != exceptAppointmentId
            && a.StartTime < endTime && a.EndTime > startTime);

        if (clashingAppointment is not null)
            throw new ConflictException(
                $"The dentist already has an appointment {clashingAppointment.StartTime:HH\\:mm}–{clashingAppointment.EndTime:HH\\:mm} at this time. Please choose another time.");
    }

    private async Task<Dentist> LoadBookableDentistAsync(int dentistId, CancellationToken cancellationToken)
    {
        var dentistWithSchedule = await dentistRepository.GetWithScheduleAsync(dentistId, cancellationToken)
            ?? throw new NotFoundException(nameof(Dentist), dentistId);
        if (!dentistWithSchedule.User.IsActive)
            throw new BusinessRuleException("This dentist is not accepting appointments.");
        if (dentistWithSchedule.WorkingHours.Count == 0)
            throw new BusinessRuleException("This dentist has not set working hours yet.");
        return dentistWithSchedule;
    }

    private static void EnsureBookableTime(Dentist dentistWithSchedule, DateOnly date, TimeOnly startTime, TimeOnly endTime)
    {
        if (date < BookingRules.Today || date > BookingRules.Today.AddDays(BookingRules.MaxDaysAhead))
            throw new ValidationException(nameof(Appointment.Date), $"Date must be between today and {BookingRules.MaxDaysAhead} days ahead.");
        if (endTime <= startTime)
            throw new ValidationException(nameof(Appointment.EndTime), "End time must be after start time.");

        var workingDay = dentistWithSchedule.WorkingHours.FirstOrDefault(day => day.DayOfWeek == date.DayOfWeek)
            ?? throw new BusinessRuleException($"The dentist does not work on {date.DayOfWeek}.");
        if (startTime < workingDay.StartTime || endTime > workingDay.EndTime)
            throw new BusinessRuleException($"The dentist works {workingDay.StartTime:HH\\:mm}–{workingDay.EndTime:HH\\:mm} on {date.DayOfWeek}.");
    }

    // ---------- Notifications ----------

    /// <summary>In-app "approved" message + SMS reminders 24 h and 1 h before (only those still in the future).</summary>
    private async Task AddApprovalNotificationsAsync(Appointment appointment, CancellationToken cancellationToken)
    {
        await AddInAppNotificationAsync(appointment, NotificationType.AppointmentApproved,
            FormatMessage(AppointmentMessages.Approved, appointment), cancellationToken);
        AddReminders(appointment);
    }

    private void AddReminders(Appointment appointment)
    {
        var startsAtUtc = BookingRules.ToUtc(appointment.Date, appointment.StartTime);
        AddReminder(appointment, NotificationType.Reminder24Hours, AppointmentMessages.Reminder24Hours, startsAtUtc - BookingRules.FirstReminderBefore);
        AddReminder(appointment, NotificationType.Reminder1Hour, AppointmentMessages.Reminder1Hour, startsAtUtc - BookingRules.SecondReminderBefore);
    }

    private void AddReminder(Appointment appointment, NotificationType reminderType, string messageTemplate, DateTime sendAtUtc)
    {
        if (sendAtUtc <= DateTime.UtcNow)
            return;

        appointment.Notifications.Add(new Notification
        {
            PatientId = appointment.PatientId,
            Type = reminderType,
            Channel = NotificationChannel.Sms,
            Status = NotificationStatus.Scheduled,
            Message = FormatMessage(messageTemplate, appointment),
            SentToPhoneNumber = appointment.Patient.NotificationPhoneNumber,
            ScheduledAt = sendAtUtc
        });
    }

    private async Task AddInAppNotificationAsync(Appointment appointment, NotificationType notificationType, string message, CancellationToken cancellationToken)
        => await notificationRepository.AddAsync(new Notification
        {
            PatientId = appointment.PatientId,
            AppointmentId = appointment.Id,
            Type = notificationType,
            Channel = NotificationChannel.InApp,
            Status = NotificationStatus.Sent,
            Message = message,
            ScheduledAt = DateTime.UtcNow,
            SentAt = DateTime.UtcNow
        }, cancellationToken);

    /// <summary>Reminders that were not sent yet are removed (sent ones stay as history).</summary>
    private void RemoveUnsentReminders(Appointment appointment)
    {
        foreach (var unsentReminder in appointment.Notifications.Where(n => n.Status == NotificationStatus.Scheduled).ToList())
        {
            appointment.Notifications.Remove(unsentReminder);
            notificationRepository.Remove(unsentReminder);
        }
    }

    private static string FormatMessage(string template, Appointment appointment, string? reason = null)
        => string.Format(CultureInfo.InvariantCulture, template,
            appointment.Dentist.User.FullName,
            appointment.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            appointment.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture),
            reason ?? string.Empty);
}
