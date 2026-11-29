using System.Globalization;
using AutoMapper;
using Diclin.Application.Common.Exceptions;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Application.Services.Appointments;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Diclin.Application.Services.Queue;

/// <summary>
/// Today's waiting queue, per dentist. No ticket numbers: patients see "N people ahead of you".
/// Used by: QueueController through IQueueService.
/// Rules (decided with the clinic owner, numbers in QueueRules):
///   - Arrival: the patient presses "I've arrived" (30 min before → 15 min after the appointment) → PendingConfirmation.
///     The SECRETARY confirms it (✓) when she sees the patient, or rejects it (✗ with a reason): pressing from home gains nothing.
///     The secretary can also check a patient in directly (forgot to press, no phone, walk-in, emergency).
///   - Order: appointment time when the patient arrived on time or up to 15 minutes late, otherwise arrival time.
///     Walk-ins and emergencies have no appointment: the secretary or dentist chooses their place (after a ticket, or a time);
///     without a choice they go to the end, so they never push patients who booked.
///     A booked patient can be moved too (e.g. arrives early with an emergency), but only with a written reason;
///     every move saves the reason, who and when.
///   - A dentist running late never changes the order. The wait estimate uses the dentist's estimate per case and the real
///     time already spent in the room. "Notify delay" sends an in-app message to waiting and later patients.
///   - Flow: PendingConfirmation → Waiting → Called (room becomes Occupied) → InService → Done (room → Sterilizing,
///     appointment → Completed). Called → Waiting again if the patient does not answer (room freed).
///     Any active ticket → Left with a reason (apologised: the appointment is cancelled too).
///   - Who: secretary and admin act on every dentist; a dentist only on own patients (a head dentist on all).
///     Patients only send their arrival and read their own status (and dependents').
///   - Only today's queue can be changed. Pages refresh after each action or with a refresh button (no automatic polling).
/// </summary>
// ───── Value reference ─────
// today / nowUtc     = clinic date of today / current moment (UTC)
// dentistScope       = dentist whose queue the caller may see (null = all dentists)
// shownDentistId     = dentist shown on the board (scope, or the secretary's ?dentistId= filter; null = all)
// dayTickets         = every ticket of today (or of one dentist), read-only
// orderedLine        = one dentist's tickets in queue order (in the room first, then waiting)
// positions          = people ahead + estimated wait of each waiting ticket
// savedTicket        = the ticket being changed (tracked), returned as QueueTicketDto
// todayQueue         = the WaitingQueue row of today (created on the first check-in of the day)
public class QueueService(
    IQueueTicketRepository ticketRepository,
    IGenericRepository<WaitingQueue> waitingQueueRepository,
    IAppointmentRepository appointmentRepository,
    IDentistRepository dentistRepository,
    IPatientRepository patientRepository,
    IDentalRoomRepository roomRepository,
    IInvoiceRepository invoiceRepository,
    IGenericRepository<Notification> notificationRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IMapper mapper,
    ILogger<QueueService> logger) : IQueueService
{
    // ---------- Secretary home page ----------

    public async Task<QueueBoardDto> GetBoardAsync(int? dentistId, CancellationToken cancellationToken = default)
    {
        var today = BookingRules.Today;
        var nowUtc = DateTime.UtcNow;
        var dentistScope = ResolveDentistScope();
        if (dentistScope is not null && dentistId is not null && dentistId != dentistScope)
            throw new ForbiddenException("You can see only your own patients. Ask the head dentist for others.");
        var shownDentistId = dentistScope ?? dentistId;

        var dayTickets = await ticketRepository.ListDayAsync(today, shownDentistId, cancellationToken);
        var todayAppointments = await appointmentRepository.GetDayAsync(today, shownDentistId, cancellationToken);

        // positions = people ahead + wait of every waiting ticket, counted inside its own dentist's queue
        var positions = dayTickets.GroupBy(t => t.DentistId)
            .SelectMany(g => QueueRules.Positions(QueueRules.OrderLine(g), nowUtc))
            .ToDictionary(p => p.Key, p => p.Value);

        var appointmentsInQueue = dayTickets
            .Where(t => t.AppointmentId != null && t.Status != QueueTicketStatus.Left)
            .Select(t => t.AppointmentId!.Value).ToHashSet();
        var finishedTickets = dayTickets.Where(t => t.Status == QueueTicketStatus.Done).ToList();
        var todayInvoices = await LoadTodayInvoicesAsync(finishedTickets.Select(t => t.PatientId).Distinct().ToList(), cancellationToken);

        return new QueueBoardDto
        {
            Date = today,
            PendingConfirmations = dayTickets
                .Where(t => t.Status == QueueTicketStatus.PendingConfirmation)
                .OrderBy(t => t.ArrivalRequestedAt)
                .Select(t => mapper.Map<QueueTicketDto>(t)).ToList(),
            InQueue = QueueRules.OrderLine(dayTickets)
                .Select(t => ToDto(t, positions, todayInvoices)).ToList(),
            NotArrivedYet = todayAppointments
                .Where(a => a.Status == AppointmentStatus.Approved && !appointmentsInQueue.Contains(a.Id))
                .OrderBy(a => a.StartTime).ThenBy(a => a.Dentist.User.FirstName)
                .Select(mapper.Map<AppointmentDto>).ToList(),
            Finished = finishedTickets
                .OrderByDescending(t => t.CompletedAt)
                .Select(t => ToDto(t, positions, todayInvoices)).ToList(),
            Rooms = (await roomRepository.ListWithDentistAsync(includeInactive: false, cancellationToken))
                .Select(mapper.Map<DentalRoomDto>).ToList()
        };
    }

    // ---------- Arrival ----------

    public async Task<IReadOnlyList<MyQueueStatusDto>> RequestArrivalAsync(ArrivalRequestDto arrivalRequestDto, CancellationToken cancellationToken = default)
    {
        var myPatientId = currentUser.PatientId ?? throw new ForbiddenException("Only patients can press \"I've arrived\".");
        var appointment = await appointmentRepository.GetForUpdateAsync(arrivalRequestDto.AppointmentId, cancellationToken)
            ?? throw new NotFoundException(nameof(Appointment), arrivalRequestDto.AppointmentId);

        if (appointment.PatientId != myPatientId && appointment.Patient.GuardianId != myPatientId)
            throw new ForbiddenException("You can check in only for your own appointments or a dependent's.");
        EnsureAppointmentIsToday(appointment);

        var nowUtc = DateTime.UtcNow;
        var appointmentStartUtc = BookingRules.ToUtc(appointment.Date, appointment.StartTime);
        if (nowUtc < appointmentStartUtc - QueueRules.ArrivalWindowBefore)
            throw new BusinessRuleException(
                $"You can press \"I've arrived\" from {appointment.StartTime.Add(-QueueRules.ArrivalWindowBefore).ToString("HH:mm", CultureInfo.InvariantCulture)}.");
        if (nowUtc > appointmentStartUtc + QueueRules.ArrivalWindowAfter)
            throw new BusinessRuleException("It is too late to check in online for this appointment. Please tell the reception.");

        var savedTicket = await ticketRepository.GetByAppointmentAsync(appointment.Id, cancellationToken);
        if (savedTicket is { Status: QueueTicketStatus.PendingConfirmation })
            throw new ConflictException("Your arrival was already sent. Please wait for the reception to confirm it.");
        if (savedTicket is not null && savedTicket.Status != QueueTicketStatus.Left)
            throw new ConflictException("You are already in today's queue.");

        if (savedTicket is null)
        {
            savedTicket = new QueueTicket
            {
                WaitingQueue = await GetOrCreateTodayQueueAsync(cancellationToken),
                PatientId = appointment.PatientId,
                DentistId = appointment.DentistId,
                AppointmentId = appointment.Id
            };
            await ticketRepository.AddAsync(savedTicket, cancellationToken);
        }
        ResetTicket(savedTicket, QueueTicketStatus.PendingConfirmation, CheckInMethod.ArrivedButton);
        savedTicket.ArrivalRequestedAt = nowUtc;
        savedTicket.EstimatedMinutes = AppointmentMinutes(appointment);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Arrival requested for appointment {AppointmentId} by patient {PatientId}", appointment.Id, myPatientId);
        return await GetMyStatusAsync(cancellationToken);
    }

    public async Task<QueueTicketDto> ConfirmArrivalAsync(int ticketId, CancellationToken cancellationToken = default)
    {
        var savedTicket = await LoadTodayTicketAsync(ticketId, cancellationToken);
        if (savedTicket.Status != QueueTicketStatus.PendingConfirmation)
            throw new ConflictException("This arrival is not waiting for confirmation.");
        if (savedTicket.Appointment is not { Status: AppointmentStatus.Approved })
            throw new BusinessRuleException("The appointment of this arrival is no longer approved.");

        ActivateWithAppointment(savedTicket, savedTicket.Appointment, savedTicket.CheckInMethod);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Arrival of ticket {TicketId} confirmed by user {UserId}", ticketId, currentUser.UserId);
        return await BuildDtoAsync(savedTicket.Id, cancellationToken);
    }

    public async Task<QueueTicketDto> ReceptionCheckInAsync(ReceptionCheckInDto checkInDto, CancellationToken cancellationToken = default)
    {
        var patient = await patientRepository.GetByIdAsync(checkInDto.PatientId, cancellationToken)
            ?? throw new NotFoundException(nameof(Patient), checkInDto.PatientId);
        if (patient.IsArchived)
            throw new BusinessRuleException("This patient is archived. Restore the patient file first.");

        QueueTicket? savedTicket;
        if (checkInDto.AppointmentId is { } appointmentId)
        {
            if (checkInDto.PlaceAfterTicketId is not null || checkInDto.PlannedTime is not null)
                throw new ValidationException(nameof(checkInDto.PlaceAfterTicketId), "Patients with an appointment keep their appointment's place; choosing a place is for walk-ins only.");

            var appointment = await appointmentRepository.GetForUpdateAsync(appointmentId, cancellationToken)
                ?? throw new NotFoundException(nameof(Appointment), appointmentId);
            if (appointment.PatientId != patient.Id)
                throw new ValidationException(nameof(checkInDto.AppointmentId), "This appointment belongs to another patient.");
            EnsureAppointmentIsToday(appointment);
            EnsureMayHandleDentist(appointment.DentistId);

            savedTicket = await ticketRepository.GetByAppointmentAsync(appointment.Id, cancellationToken);
            if (savedTicket is not null && savedTicket.Status is not (QueueTicketStatus.PendingConfirmation or QueueTicketStatus.Left))
                throw new ConflictException("This patient is already in today's queue.");

            var checkInMethod = savedTicket is { Status: QueueTicketStatus.PendingConfirmation } ? CheckInMethod.ArrivedButton : CheckInMethod.Reception;
            if (savedTicket is null)
            {
                savedTicket = new QueueTicket
                {
                    WaitingQueue = await GetOrCreateTodayQueueAsync(cancellationToken),
                    PatientId = patient.Id,
                    DentistId = appointment.DentistId,
                    AppointmentId = appointment.Id
                };
                await ticketRepository.AddAsync(savedTicket, cancellationToken);
            }
            savedTicket.EstimatedMinutes = checkInDto.EstimatedMinutes ?? AppointmentMinutes(appointment);
            ActivateWithAppointment(savedTicket, appointment, checkInMethod);
        }
        else
        {
            // Walk-in or emergency: the staff choose the place
            var dentistId = checkInDto.DentistId
                ?? throw new ValidationException(nameof(checkInDto.DentistId), "Choose the dentist for a patient without an appointment.");
            var dentist = await dentistRepository.GetWithScheduleAsync(dentistId, cancellationToken)
                ?? throw new NotFoundException(nameof(Dentist), dentistId);
            if (!dentist.User.IsActive)
                throw new BusinessRuleException("This dentist account is deactivated.");
            EnsureMayHandleDentist(dentist.Id);

            var activeStatuses = QueueRules.ActiveStatuses;
            if (await ticketRepository.ExistsAsync(t => t.WaitingQueue.QueueDate == BookingRules.Today && t.PatientId == patient.Id
                    && t.DentistId == dentist.Id && activeStatuses.Contains(t.Status), cancellationToken))
                throw new ConflictException("This patient is already in this dentist's queue today.");

            savedTicket = new QueueTicket
            {
                WaitingQueue = await GetOrCreateTodayQueueAsync(cancellationToken),
                PatientId = patient.Id,
                DentistId = dentist.Id,
                EstimatedMinutes = checkInDto.EstimatedMinutes ?? dentist.AppointmentSlotMinutes
            };
            ResetTicket(savedTicket, QueueTicketStatus.Waiting, CheckInMethod.Reception);
            savedTicket.CheckedInAt = DateTime.UtcNow;
            savedTicket.CheckedInByUserId = currentUser.UserId;
            savedTicket.PriorityTime = await ChoosePlaceAsync(dentist.Id, checkInDto.PlaceAfterTicketId, checkInDto.PlannedTime, exceptTicketId: null, cancellationToken);
            await ticketRepository.AddAsync(savedTicket, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Patient {PatientId} checked in by user {UserId} (ticket {TicketId}, appointment {AppointmentId})",
            patient.Id, currentUser.UserId, savedTicket.Id, savedTicket.AppointmentId);
        return await BuildDtoAsync(savedTicket.Id, cancellationToken);
    }

    public async Task<QueueTicketDto> MoveAsync(int ticketId, MoveTicketDto moveTicketDto, CancellationToken cancellationToken = default)
    {
        var savedTicket = await LoadTodayTicketAsync(ticketId, cancellationToken);
        if (savedTicket.Status != QueueTicketStatus.Waiting)
            throw new BusinessRuleException("Only a waiting patient can be moved.");

        // A booked patient normally keeps the appointment's place: moving them needs a written reason (e.g. an emergency)
        var moveReason = string.IsNullOrWhiteSpace(moveTicketDto.Reason) ? null : moveTicketDto.Reason.Trim();
        if (savedTicket.AppointmentId is not null && moveReason is null)
            throw new ValidationException(nameof(moveTicketDto.Reason),
                "This patient has an appointment. Write the reason for moving them (e.g. \"Emergency: severe pain\").");
        if (moveTicketDto.PlaceAfterTicketId is null && moveTicketDto.PlannedTime is null)
            throw new ValidationException(nameof(moveTicketDto.PlannedTime), "Choose a patient to follow or a time.");

        var oldPriorityTime = savedTicket.PriorityTime;
        savedTicket.PriorityTime = await ChoosePlaceAsync(savedTicket.DentistId, moveTicketDto.PlaceAfterTicketId, moveTicketDto.PlannedTime, savedTicket.Id, cancellationToken);
        savedTicket.MoveReason = moveReason;
        savedTicket.MovedByUserId = currentUser.UserId;
        savedTicket.MovedAt = DateTime.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogWarning("Ticket {TicketId} (appointment {AppointmentId}) moved by user {UserId}: {OldPriority} → {NewPriority}. Reason: {Reason}",
            ticketId, savedTicket.AppointmentId, currentUser.UserId, oldPriorityTime, savedTicket.PriorityTime, moveReason);
        return await BuildDtoAsync(savedTicket.Id, cancellationToken);
    }

    // ---------- In the room ----------

    public async Task<QueueTicketDto> CallAsync(int ticketId, CallTicketDto callTicketDto, CancellationToken cancellationToken = default)
    {
        var savedTicket = await LoadTodayTicketAsync(ticketId, cancellationToken);
        if (savedTicket.Status != QueueTicketStatus.Waiting)
            throw new BusinessRuleException($"Only a waiting patient can be called (this one is {savedTicket.Status}).");

        var calledRoom = await roomRepository.GetByIdAsync(callTicketDto.DentalRoomId, cancellationToken)
            ?? throw new NotFoundException("Room", callTicketDto.DentalRoomId);
        if (!calledRoom.IsActive)
            throw new BusinessRuleException("This room is not in use.");
        if (calledRoom.Status != RoomStatus.Available)
            throw new BusinessRuleException($"{calledRoom.Name} is {calledRoom.Status}. Choose an available room.");

        var nowUtc = DateTime.UtcNow;
        SetRoomStatus(calledRoom, RoomStatus.Occupied, savedTicket.DentistId, nowUtc);
        savedTicket.Status = QueueTicketStatus.Called;
        savedTicket.CalledAt = nowUtc;
        savedTicket.DentalRoomId = calledRoom.Id;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Ticket {TicketId} called to room {RoomId} by user {UserId}", ticketId, calledRoom.Id, currentUser.UserId);
        return await BuildDtoAsync(savedTicket.Id, cancellationToken);
    }

    public async Task<QueueTicketDto> StartAsync(int ticketId, CancellationToken cancellationToken = default)
    {
        var savedTicket = await LoadTodayTicketAsync(ticketId, cancellationToken);
        if (savedTicket.Status != QueueTicketStatus.Called)
            throw new BusinessRuleException("Call the patient to a room first.");

        savedTicket.Status = QueueTicketStatus.InService;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await BuildDtoAsync(savedTicket.Id, cancellationToken);
    }

    public async Task<QueueTicketDto> DoneAsync(int ticketId, CancellationToken cancellationToken = default)
    {
        var savedTicket = await LoadTodayTicketAsync(ticketId, cancellationToken);
        if (savedTicket.Status is not (QueueTicketStatus.Called or QueueTicketStatus.InService))
            throw new BusinessRuleException("Only a patient who is in a room can be finished.");

        var nowUtc = DateTime.UtcNow;
        savedTicket.Status = QueueTicketStatus.Done;
        savedTicket.CompletedAt = nowUtc;
        if (savedTicket.DentalRoom is not null)
            SetRoomStatus(savedTicket.DentalRoom, RoomStatus.Sterilizing, currentDentistId: null, nowUtc);

        if (savedTicket.Appointment is { Status: AppointmentStatus.Approved } finishedAppointment)
        {
            finishedAppointment.Status = AppointmentStatus.Completed;
            finishedAppointment.UpdatedAt = nowUtc;
            RemoveUnsentReminders(finishedAppointment);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Ticket {TicketId} done by user {UserId}; room {RoomId} → Sterilizing", ticketId, currentUser.UserId, savedTicket.DentalRoomId);
        return await BuildDtoAsync(savedTicket.Id, cancellationToken);
    }

    public async Task<QueueTicketDto> RequeueAsync(int ticketId, CancellationToken cancellationToken = default)
    {
        var savedTicket = await LoadTodayTicketAsync(ticketId, cancellationToken);
        if (savedTicket.Status != QueueTicketStatus.Called)
            throw new BusinessRuleException("Only a called patient (who did not come in) can go back to waiting.");

        if (savedTicket.DentalRoom is not null)
            SetRoomStatus(savedTicket.DentalRoom, RoomStatus.Available, currentDentistId: null, DateTime.UtcNow);
        savedTicket.Status = QueueTicketStatus.Waiting;
        savedTicket.DentalRoomId = null;
        savedTicket.CalledAt = null;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await BuildDtoAsync(savedTicket.Id, cancellationToken);
    }

    public async Task<QueueTicketDto> LeaveAsync(int ticketId, LeaveQueueDto leaveQueueDto, CancellationToken cancellationToken = default)
    {
        var savedTicket = await LoadTodayTicketAsync(ticketId, cancellationToken);
        if (!QueueRules.ActiveStatuses.Contains(savedTicket.Status))
            throw new BusinessRuleException($"This patient is not in the queue any more ({savedTicket.Status}).");

        var reason = leaveQueueDto.Reason.Trim();
        if (reason.Length == 0)
            throw new ValidationException(nameof(leaveQueueDto.Reason), "Please write the reason.");

        var nowUtc = DateTime.UtcNow;
        if (savedTicket.DentalRoom is not null && savedTicket.Status is QueueTicketStatus.Called or QueueTicketStatus.InService)
            SetRoomStatus(savedTicket.DentalRoom,
                savedTicket.Status == QueueTicketStatus.InService ? RoomStatus.Sterilizing : RoomStatus.Available, currentDentistId: null, nowUtc);

        savedTicket.Status = QueueTicketStatus.Left;
        savedTicket.LeftReason = reason;
        savedTicket.CompletedAt = nowUtc;

        if (leaveQueueDto.CancelAppointment && savedTicket.Appointment is { Status: AppointmentStatus.Approved } cancelledAppointment)
        {
            cancelledAppointment.Status = AppointmentStatus.Cancelled;
            cancelledAppointment.CancellationReason = reason;
            cancelledAppointment.UpdatedAt = nowUtc;
            RemoveUnsentReminders(cancelledAppointment);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Ticket {TicketId} left the queue (by user {UserId}): {Reason}; appointment cancelled: {Cancelled}",
            ticketId, currentUser.UserId, reason, leaveQueueDto.CancelAppointment && savedTicket.AppointmentId is not null);
        return await BuildDtoAsync(savedTicket.Id, cancellationToken);
    }

    public async Task<QueueTicketDto> SetEstimateAsync(int ticketId, SetEstimateDto setEstimateDto, CancellationToken cancellationToken = default)
    {
        var savedTicket = await LoadTodayTicketAsync(ticketId, cancellationToken);
        if (!QueueRules.ActiveStatuses.Contains(savedTicket.Status))
            throw new BusinessRuleException("This case is already finished.");

        savedTicket.EstimatedMinutes = setEstimateDto.EstimatedMinutes;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await BuildDtoAsync(savedTicket.Id, cancellationToken);
    }

    // ---------- Delay notice ----------

    public async Task<DelayNoticeResultDto> DelayNoticeAsync(DelayNoticeDto delayNoticeDto, CancellationToken cancellationToken = default)
    {
        EnsureMayHandleDentist(delayNoticeDto.DentistId);
        var dentist = await dentistRepository.GetWithScheduleAsync(delayNoticeDto.DentistId, cancellationToken)
            ?? throw new NotFoundException(nameof(Dentist), delayNoticeDto.DentistId);

        var today = BookingRules.Today;
        var nowLocalTime = TimeOnly.FromDateTime(DateTime.Now);
        var dayTickets = await ticketRepository.ListDayAsync(today, dentist.Id, cancellationToken);
        var laterAppointments = await appointmentRepository.GetDayAsync(today, dentist.Id, cancellationToken);

        // notifiedPatients = patient id → appointment id (waiting in the queue, or booked later today and not arrived yet)
        var notifiedPatients = new Dictionary<int, int?>();
        foreach (var waitingTicket in dayTickets.Where(t => t.Status is QueueTicketStatus.PendingConfirmation or QueueTicketStatus.Waiting))
            notifiedPatients.TryAdd(waitingTicket.PatientId, waitingTicket.AppointmentId);
        var arrivedAppointments = dayTickets.Where(t => t.AppointmentId != null && t.Status != QueueTicketStatus.Left).Select(t => t.AppointmentId).ToHashSet();
        foreach (var laterAppointment in laterAppointments.Where(a => a.Status == AppointmentStatus.Approved
                     && a.StartTime > nowLocalTime && !arrivedAppointments.Contains(a.Id)))
            notifiedPatients.TryAdd(laterAppointment.PatientId, laterAppointment.Id);

        var message = string.IsNullOrWhiteSpace(delayNoticeDto.Message)
            ? string.Format(CultureInfo.InvariantCulture, QueueMessages.DentistDelayed, dentist.User.FullName, delayNoticeDto.DelayMinutes)
            : delayNoticeDto.Message.Trim();
        var nowUtc = DateTime.UtcNow;
        foreach (var (patientId, appointmentId) in notifiedPatients)
            await notificationRepository.AddAsync(new Notification
            {
                PatientId = patientId,
                AppointmentId = appointmentId,
                Type = NotificationType.QueueDelay,
                Channel = NotificationChannel.InApp,
                Status = NotificationStatus.Sent,
                Message = message,
                ScheduledAt = nowUtc,
                SentAt = nowUtc
            }, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Delay notice ({DelayMinutes} min) for dentist {DentistId} sent to {Count} patients by user {UserId}",
            delayNoticeDto.DelayMinutes, dentist.Id, notifiedPatients.Count, currentUser.UserId);
        return new DelayNoticeResultDto { NotifiedPatients = notifiedPatients.Count };
    }

    // ---------- Patient ----------

    public async Task<IReadOnlyList<MyQueueStatusDto>> GetMyStatusAsync(CancellationToken cancellationToken = default)
    {
        var myPatientId = currentUser.PatientId ?? throw new ForbiddenException("Only patients have a queue status.");
        var family = await patientRepository.GetWithDependentsAsync(myPatientId, cancellationToken)
            ?? throw new NotFoundException(nameof(Patient), myPatientId);
        var familyIds = family.Dependents.Select(d => d.Id).Append(myPatientId).ToHashSet();

        var today = BookingRules.Today;
        var nowUtc = DateTime.UtcNow;
        var dayTickets = await ticketRepository.ListDayAsync(today, dentistId: null, cancellationToken);
        var familyAppointments = (await appointmentRepository.GetDayAsync(today, dentistId: null, cancellationToken))
            .Where(a => familyIds.Contains(a.PatientId) && a.Status is AppointmentStatus.Approved or AppointmentStatus.Completed)
            .ToList();

        var positionsByDentist = dayTickets.GroupBy(t => t.DentistId)
            .ToDictionary(g => g.Key, g => QueueRules.Positions(QueueRules.OrderLine(g), nowUtc));

        var myStatuses = new List<MyQueueStatusDto>();
        foreach (var appointment in familyAppointments.OrderBy(a => a.StartTime))
        {
            var appointmentTicket = dayTickets.FirstOrDefault(t => t.AppointmentId == appointment.Id);
            var startUtc = BookingRules.ToUtc(appointment.Date, appointment.StartTime);
            var canRequestArrival = appointment.Status == AppointmentStatus.Approved
                && appointmentTicket is null or { Status: QueueTicketStatus.Left }
                && nowUtc >= startUtc - QueueRules.ArrivalWindowBefore && nowUtc <= startUtc + QueueRules.ArrivalWindowAfter;
            myStatuses.Add(ToMyStatus(appointment.Patient, appointment.Dentist.User.FullName, appointment.Id, appointment.StartTime,
                appointmentTicket, canRequestArrival, positionsByDentist));
        }
        foreach (var walkInTicket in dayTickets.Where(t => t.AppointmentId == null && familyIds.Contains(t.PatientId)))
            myStatuses.Add(ToMyStatus(walkInTicket.Patient, walkInTicket.Dentist.User.FullName, null, null, walkInTicket, false, positionsByDentist));
        return myStatuses;
    }

    // ---------- Helpers ----------

    private static MyQueueStatusDto ToMyStatus(Patient patient, string dentistName, int? appointmentId, TimeOnly? appointmentTime,
        QueueTicket? ticket, bool canRequestArrival, Dictionary<int, Dictionary<int, (int PeopleAhead, int EstimatedWaitMinutes)>> positionsByDentist)
    {
        var myStatus = new MyQueueStatusDto
        {
            PatientId = patient.Id,
            PatientName = patient.User.FullName,
            AppointmentId = appointmentId,
            AppointmentTime = appointmentTime,
            DentistName = dentistName,
            Status = ticket?.Status,
            CanRequestArrival = canRequestArrival
        };
        if (ticket is null)
            return myStatus;
        if (positionsByDentist.TryGetValue(ticket.DentistId, out var positions) && positions.TryGetValue(ticket.Id, out var position))
        {
            myStatus.PeopleAhead = position.PeopleAhead;
            myStatus.EstimatedWaitMinutes = position.EstimatedWaitMinutes;
        }
        if (ticket.Status is QueueTicketStatus.Called or QueueTicketStatus.InService)
            myStatus.RoomName = ticket.DentalRoom?.Name;
        return myStatus;
    }

    /// <summary>A dentist (not head) works only on own queue; secretary, admin and head dentists on all.</summary>
    private int? ResolveDentistScope()
        => currentUser.Role == UserRole.Dentist && !currentUser.IsHeadDentist
            ? currentUser.DentistId ?? throw new ForbiddenException("Dentist profile not found.")
            : null;

    private void EnsureMayHandleDentist(int dentistId)
    {
        var dentistScope = ResolveDentistScope();
        if (dentistScope is not null && dentistScope != dentistId)
            throw new ForbiddenException("You can manage only your own patients in the queue.");
    }

    /// <summary>Loads a ticket of TODAY for an action and checks the caller may handle that dentist's queue.</summary>
    private async Task<QueueTicket> LoadTodayTicketAsync(int ticketId, CancellationToken cancellationToken)
    {
        var savedTicket = await ticketRepository.GetForUpdateAsync(ticketId, cancellationToken)
            ?? throw new NotFoundException("Queue ticket", ticketId);
        if (savedTicket.WaitingQueue.QueueDate != BookingRules.Today)
            throw new BusinessRuleException("This ticket belongs to an old queue and can no longer be changed.");
        EnsureMayHandleDentist(savedTicket.DentistId);
        return savedTicket;
    }

    private static void EnsureAppointmentIsToday(Appointment appointment)
    {
        if (appointment.Status != AppointmentStatus.Approved)
            throw new BusinessRuleException($"Only an approved appointment can be checked in (this one is {appointment.Status}).");
        if (appointment.Date != BookingRules.Today)
            throw new BusinessRuleException("Check-in is possible only on the day of the appointment.");
    }

    /// <summary>Arrival confirmed now: the place is the appointment time (or the arrival time when more than 15 minutes late).</summary>
    private void ActivateWithAppointment(QueueTicket savedTicket, Appointment appointment, CheckInMethod checkInMethod)
    {
        var nowUtc = DateTime.UtcNow;
        var arrivalRequestedAt = savedTicket.Status == QueueTicketStatus.PendingConfirmation ? savedTicket.ArrivalRequestedAt : null;
        ResetTicket(savedTicket, QueueTicketStatus.Waiting, checkInMethod);
        savedTicket.ArrivalRequestedAt = arrivalRequestedAt;
        savedTicket.CheckedInAt = nowUtc;
        savedTicket.CheckedInByUserId = currentUser.UserId;
        savedTicket.PriorityTime = QueueRules.PriorityFor(BookingRules.ToUtc(appointment.Date, appointment.StartTime), nowUtc);
    }

    private static void ResetTicket(QueueTicket ticket, QueueTicketStatus newStatus, CheckInMethod checkInMethod)
    {
        ticket.Status = newStatus;
        ticket.CheckInMethod = checkInMethod;
        ticket.ArrivalRequestedAt = null;
        ticket.CheckedInAt = null;
        ticket.CheckedInByUserId = null;
        ticket.PriorityTime = null;
        ticket.DentalRoomId = null;
        ticket.CalledAt = null;
        ticket.CompletedAt = null;
        ticket.LeftReason = null;
        ticket.MoveReason = null;
        ticket.MovedByUserId = null;
        ticket.MovedAt = null;
    }

    /// <summary>
    /// Place of a walk-in / emergency chosen by the staff: right after a ticket, at a time of today, or (nothing chosen) at the end.
    /// </summary>
    private async Task<DateTime> ChoosePlaceAsync(int dentistId, int? placeAfterTicketId, TimeOnly? plannedTime, int? exceptTicketId, CancellationToken cancellationToken)
    {
        if (placeAfterTicketId is not null && plannedTime is not null)
            throw new ValidationException(nameof(ReceptionCheckInDto.PlannedTime), "Choose either a patient to follow or a time, not both.");

        var nowUtc = DateTime.UtcNow;
        if (plannedTime is { } chosenTime)
            return BookingRules.ToUtc(BookingRules.Today, chosenTime);

        var dentistTickets = (await ticketRepository.ListDayAsync(BookingRules.Today, dentistId, cancellationToken))
            .Where(t => t.Id != exceptTicketId).ToList();
        var waitingLine = QueueRules.OrderLine(dentistTickets).Where(t => t.Status == QueueTicketStatus.Waiting).ToList();

        if (placeAfterTicketId is { } afterTicketId)
        {
            var afterTicket = dentistTickets.FirstOrDefault(t => t.Id == afterTicketId)
                ?? throw new ValidationException(nameof(ReceptionCheckInDto.PlaceAfterTicketId), "Choose a patient in this dentist's queue today.");
            if (afterTicket.Status is QueueTicketStatus.Called or QueueTicketStatus.InService)
                return waitingLine.Count == 0 ? nowUtc : waitingLine[0].PriorityTime!.Value.AddSeconds(-1);   // next in line
            if (afterTicket.Status != QueueTicketStatus.Waiting)
                throw new BusinessRuleException("Choose a patient who is still waiting.");

            var followingTicket = waitingLine.ElementAtOrDefault(waitingLine.IndexOf(afterTicket) + 1);
            return followingTicket is null
                ? afterTicket.PriorityTime!.Value.AddMinutes(1)
                : afterTicket.PriorityTime!.Value + (followingTicket.PriorityTime!.Value - afterTicket.PriorityTime!.Value) / 2;
        }

        var endOfLine = waitingLine.LastOrDefault()?.PriorityTime?.AddMinutes(1) ?? nowUtc;
        return endOfLine > nowUtc ? endOfLine : nowUtc;
    }

    private async Task<WaitingQueue> GetOrCreateTodayQueueAsync(CancellationToken cancellationToken)
    {
        var today = BookingRules.Today;
        var todayQueue = await waitingQueueRepository.FirstOrDefaultAsync(q => q.QueueDate == today, cancellationToken);
        if (todayQueue is not null)
            return todayQueue;

        todayQueue = new WaitingQueue { QueueDate = today, CheckInCode = Guid.NewGuid().ToString("N") };
        await waitingQueueRepository.AddAsync(todayQueue, cancellationToken);
        return todayQueue;
    }

    /// <summary>Re-reads the dentist's line after a change, so the reply shows the new place and wait.</summary>
    private async Task<QueueTicketDto> BuildDtoAsync(int ticketId, CancellationToken cancellationToken)
    {
        var ticketDentistId = (await ticketRepository.GetByIdAsync(ticketId, cancellationToken))!.DentistId;
        var dentistTickets = await ticketRepository.ListDayAsync(BookingRules.Today, ticketDentistId, cancellationToken);
        var changedTicket = dentistTickets.First(t => t.Id == ticketId);
        var positions = QueueRules.Positions(QueueRules.OrderLine(dentistTickets), DateTime.UtcNow);
        var todayInvoices = changedTicket.Status == QueueTicketStatus.Done
            ? await LoadTodayInvoicesAsync([changedTicket.PatientId], cancellationToken)
            : [];
        return ToDto(changedTicket, positions, todayInvoices);
    }

    private QueueTicketDto ToDto(QueueTicket ticket, Dictionary<int, (int PeopleAhead, int EstimatedWaitMinutes)> positions, IReadOnlyList<PatientInvoice> todayInvoices)
    {
        var ticketDto = mapper.Map<QueueTicketDto>(ticket);
        if (positions.TryGetValue(ticket.Id, out var position))
        {
            ticketDto.PeopleAhead = position.PeopleAhead;
            ticketDto.EstimatedWaitMinutes = position.EstimatedWaitMinutes;
        }
        var ticketInvoice = todayInvoices.FirstOrDefault(i => i.PatientId == ticket.PatientId && i.DentistId == ticket.DentistId);
        if (ticketInvoice is not null)
        {
            ticketDto.InvoiceId = ticketInvoice.Id;
            ticketDto.InvoicePaymentStatus = ticketInvoice.PaymentStatus;
            ticketDto.InvoiceRemainingAmount = ticketInvoice.TotalAmount - ticketInvoice.PaidAmount;
        }
        return ticketDto;
    }

    private async Task<IReadOnlyList<PatientInvoice>> LoadTodayInvoicesAsync(IReadOnlyCollection<int> patientIds, CancellationToken cancellationToken)
        => patientIds.Count == 0
            ? []
            : await invoiceRepository.ListIssuedSinceAsync(patientIds, BookingRules.ToUtc(BookingRules.Today, TimeOnly.MinValue), cancellationToken);

    private static int AppointmentMinutes(Appointment appointment)
        => Math.Max(5, (int)(appointment.EndTime - appointment.StartTime).TotalMinutes);

    private static void SetRoomStatus(DentalRoom room, RoomStatus newStatus, int? currentDentistId, DateTime nowUtc)
    {
        room.Status = newStatus;
        room.CurrentDentistId = currentDentistId;
        room.StatusChangedAt = nowUtc;
    }

    /// <summary>Reminders that were not sent yet are removed (sent ones stay as history).</summary>
    private void RemoveUnsentReminders(Appointment appointment)
    {
        foreach (var unsentReminder in appointment.Notifications.Where(n => n.Status == NotificationStatus.Scheduled).ToList())
        {
            appointment.Notifications.Remove(unsentReminder);
            notificationRepository.Remove(unsentReminder);
        }
    }
}
