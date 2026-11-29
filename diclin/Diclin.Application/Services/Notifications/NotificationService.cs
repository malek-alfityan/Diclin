using System.Globalization;
using System.Linq.Expressions;
using AutoMapper;
using Diclin.Application.Common.Exceptions;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Application.Services.Appointments;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Diclin.Application.Services.Notifications;

/// <summary>
/// Patient notifications: sending history, manual messages, the check-up recall button and the patient's inbox.
/// Used by: NotificationsController through INotificationService.
/// Rules (decided with the clinic owner):
///   - Lists and sending are for the SECRETARY and the ADMIN only (dentists do not need them).
///   - Manual message: in the app, by SMS or both; now or later (at most 90 days ahead). One row per channel.
///   - Check-up recall is NOT automatic: the secretary presses a button. First a preview (who and how many), then "Send".
///     It goes to patients who are not archived, whose last visit is older than 6 months, who have nothing booked,
///     and who did not get a recall in the last 30 days (pressing twice never spams). Each gets it in the app AND by SMS.
///   - A scheduled notification (reminder or message) can be cancelled before it is sent.
///   - Patients see only in-app notifications of themselves and their dependents, and mark them as read.
///   - SMS are sent in the background by NotificationDispatcher (every minute).
/// </summary>
// ───── Value reference ─────
// notificationSearch = filters + paging for the sending history
// notificationFilter = final WHERE condition built from notificationSearch
// newNotifications   = rows created by a manual message or the recall (one per channel)
// sendAtUtc          = moment a manual message is (to be) sent
// recallCandidates   = patients who get the check-up recall
public class NotificationService(
    INotificationRepository notificationRepository,
    IPatientRepository patientRepository,
    IAppointmentRepository appointmentRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IMapper mapper,
    ILogger<NotificationService> logger) : INotificationService
{
    /// <summary>Sort keys (?sortBy=). Default: newest first.</summary>
    private static readonly Dictionary<string, Expression<Func<Notification, object>>> AllowedSorts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["scheduledAt"] = n => n.ScheduledAt,
        ["type"] = n => n.Type,
        ["status"] = n => n.Status
    };

    // ---------- Staff ----------

    public Task<PagedResult<NotificationDto>> SearchAsync(NotificationSearchDto notificationSearch, CancellationToken cancellationToken = default)
    {
        Expression<Func<Notification, bool>> notificationFilter = n => true;
        if (notificationSearch.PatientId is not null)
            notificationFilter = notificationFilter.And(n => n.PatientId == notificationSearch.PatientId);
        if (notificationSearch.Type is not null)
            notificationFilter = notificationFilter.And(n => n.Type == notificationSearch.Type);
        if (notificationSearch.Channel is not null)
            notificationFilter = notificationFilter.And(n => n.Channel == notificationSearch.Channel);
        if (notificationSearch.Status is not null)
            notificationFilter = notificationFilter.And(n => n.Status == notificationSearch.Status);

        var scheduledRange = LocalDateRange.FromLocalDays(notificationSearch.FromDate, notificationSearch.ToDate);
        if (scheduledRange.FromUtc is { } fromUtc)
            notificationFilter = notificationFilter.And(n => n.ScheduledAt >= fromUtc);
        if (scheduledRange.BeforeUtc is { } beforeUtc)
            notificationFilter = notificationFilter.And(n => n.ScheduledAt < beforeUtc);

        return SearchCoreAsync(notificationFilter, notificationSearch, cancellationToken);
    }

    public async Task<IReadOnlyList<NotificationDto>> SendAsync(CreateNotificationDto createNotificationDto, CancellationToken cancellationToken = default)
    {
        var channels = createNotificationDto.Channels.Distinct().ToList();
        if (channels.Count == 0)
            throw new ValidationException(nameof(createNotificationDto.Channels), "Choose in-app, SMS or both.");
        var message = createNotificationDto.Message.Trim();
        if (message.Length == 0)
            throw new ValidationException(nameof(createNotificationDto.Message), "Write the message.");

        var patient = await patientRepository.GetByIdAsync(createNotificationDto.PatientId, cancellationToken)
            ?? throw new NotFoundException(nameof(Patient), createNotificationDto.PatientId);
        if (createNotificationDto.AppointmentId is { } appointmentId
            && !await appointmentRepository.ExistsAsync(a => a.Id == appointmentId && a.PatientId == patient.Id, cancellationToken))
            throw new ValidationException(nameof(createNotificationDto.AppointmentId), "This appointment does not belong to the patient.");

        var nowUtc = DateTime.UtcNow;
        var sendAtUtc = createNotificationDto.ScheduledAt?.ToUniversalTime() ?? nowUtc;
        if (sendAtUtc < nowUtc.AddMinutes(-1))
            throw new ValidationException(nameof(createNotificationDto.ScheduledAt), "The sending time is in the past.");
        if (sendAtUtc > nowUtc + NotificationRules.MaxScheduleAhead)
            throw new ValidationException(nameof(createNotificationDto.ScheduledAt), "A message can be scheduled at most 90 days ahead.");
        var sendNow = sendAtUtc <= nowUtc;

        var newNotifications = new List<Notification>();
        foreach (var channel in channels)
        {
            var newNotification = mapper.Map<Notification>(createNotificationDto);
            newNotification.Message = message;
            newNotification.Type = NotificationType.General;
            newNotification.Channel = channel;
            newNotification.ScheduledAt = sendNow ? nowUtc : sendAtUtc;
            newNotification.CreatedByUserId = currentUser.UserId;
            // In-app now = delivered at once; SMS (and later messages) wait for the background sender
            if (channel == NotificationChannel.InApp && sendNow)
            {
                newNotification.Status = NotificationStatus.Sent;
                newNotification.SentAt = nowUtc;
            }
            else
                newNotification.Status = NotificationStatus.Scheduled;

            await notificationRepository.AddAsync(newNotification, cancellationToken);
            newNotifications.Add(newNotification);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Manual message to patient {PatientId} by user {UserId} ({Channels}, at {SendAt})",
            patient.Id, currentUser.UserId, string.Join("+", channels), sendAtUtc);
        return await MapSavedAsync(newNotifications, cancellationToken);
    }

    public async Task<NotificationDto> CancelAsync(int notificationId, CancellationToken cancellationToken = default)
    {
        var savedNotification = await notificationRepository.GetByIdAsync(notificationId, cancellationToken)
            ?? throw new NotFoundException(nameof(Notification), notificationId);
        if (savedNotification.Status != NotificationStatus.Scheduled)
            throw new ConflictException($"Only a scheduled notification can be cancelled (this one is {savedNotification.Status}).");

        savedNotification.Status = NotificationStatus.Cancelled;
        savedNotification.LastError = "Cancelled by the clinic.";
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Notification {NotificationId} cancelled by user {UserId}", notificationId, currentUser.UserId);
        return (await MapSavedAsync([savedNotification], cancellationToken))[0];
    }

    // ---------- Check-up recall (button) ----------

    public Task<PagedResult<RecallCandidateDto>> PreviewCheckupRecallAsync(PagingParams paging, CancellationToken cancellationToken = default)
    {
        var (lastVisitBeforeUtc, recalledSinceUtc) = RecallLimits();
        return notificationRepository.GetRecallCandidatesAsync(lastVisitBeforeUtc, recalledSinceUtc, BookingRules.Today, paging, cancellationToken);
    }

    public async Task<RecallResultDto> SendCheckupRecallAsync(CancellationToken cancellationToken = default)
    {
        var (lastVisitBeforeUtc, recalledSinceUtc) = RecallLimits();
        var recallCandidates = (await notificationRepository.GetRecallCandidatesAsync(
            lastVisitBeforeUtc, recalledSinceUtc, BookingRules.Today, paging: null, cancellationToken)).Items;

        var nowUtc = DateTime.UtcNow;
        var smsQueued = 0;
        foreach (var recallCandidate in recallCandidates)
        {
            var message = string.Format(CultureInfo.InvariantCulture, NotificationMessages.CheckupRecall, recallCandidate.PatientName);
            await notificationRepository.AddAsync(NewRecall(recallCandidate.PatientId, NotificationChannel.InApp, message, nowUtc), cancellationToken);
            await notificationRepository.AddAsync(NewRecall(recallCandidate.PatientId, NotificationChannel.Sms, message, nowUtc), cancellationToken);
            smsQueued++;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Check-up recall sent to {Count} patients by user {UserId}", recallCandidates.Count, currentUser.UserId);
        return new RecallResultDto { RecalledPatients = recallCandidates.Count, SmsQueued = smsQueued };
    }

    // ---------- Patient inbox ----------

    public async Task<PagedResult<NotificationDto>> SearchMineAsync(PagingParams paging, CancellationToken cancellationToken = default)
    {
        var familyIds = await LoadFamilyIdsAsync(cancellationToken);
        return await SearchCoreAsync(n => familyIds.Contains(n.PatientId) && n.Channel == NotificationChannel.InApp && n.Status == NotificationStatus.Sent,
            paging, cancellationToken);
    }

    public async Task<UnreadCountDto> GetMyUnreadCountAsync(CancellationToken cancellationToken = default)
    {
        var familyIds = await LoadFamilyIdsAsync(cancellationToken);
        var unreadCount = await notificationRepository.CountAsync(n => familyIds.Contains(n.PatientId)
            && n.Channel == NotificationChannel.InApp && n.Status == NotificationStatus.Sent && !n.IsRead, cancellationToken);
        return new UnreadCountDto { UnreadCount = unreadCount };
    }

    public async Task<NotificationDto> MarkReadAsync(int notificationId, CancellationToken cancellationToken = default)
    {
        var familyIds = await LoadFamilyIdsAsync(cancellationToken);
        var savedNotification = await notificationRepository.GetByIdAsync(notificationId, cancellationToken);
        if (savedNotification is null || !familyIds.Contains(savedNotification.PatientId) || savedNotification.Channel != NotificationChannel.InApp)
            throw new NotFoundException(nameof(Notification), notificationId);

        savedNotification.IsRead = true;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await MapSavedAsync([savedNotification], cancellationToken))[0];
    }

    public async Task<UnreadCountDto> MarkAllReadAsync(CancellationToken cancellationToken = default)
    {
        var familyIds = await LoadFamilyIdsAsync(cancellationToken);
        // Unread rows are marked in batches of 50 (the page size limit) until none is left (at most 20 rounds)
        for (var round = 0; round < 20; round++)
        {
            var unreadBatch = await notificationRepository.GetPagedAsync(new PagedQuery<Notification>(new PagingParams { PageSize = PagingParams.MaxPageSize })
            {
                Filter = n => familyIds.Contains(n.PatientId) && n.Channel == NotificationChannel.InApp && !n.IsRead,
                AsNoTracking = false
            }, cancellationToken);
            if (unreadBatch.Items.Count == 0)
                break;
            foreach (var unreadNotification in unreadBatch.Items)
                unreadNotification.IsRead = true;
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        return await GetMyUnreadCountAsync(cancellationToken);
    }

    // ---------- Helpers ----------

    private async Task<PagedResult<NotificationDto>> SearchCoreAsync(Expression<Func<Notification, bool>> notificationFilter, PagingParams paging, CancellationToken cancellationToken)
    {
        var notificationsQuery = new PagedQuery<Notification>(paging)
        {
            Filter = notificationFilter,
            OrderBy = paging.SortBy is null
                ? query => query.OrderByDescending(n => n.ScheduledAt).ThenByDescending(n => n.Id)
                : AllowedSorts.ToOrderBy(paging, defaultSort: n => n.ScheduledAt)
        };
        notificationsQuery.Includes.Add(n => n.Patient.User);
        notificationsQuery.Includes.Add(n => n.CreatedByUser!);

        var pagedNotifications = await notificationRepository.GetPagedAsync(notificationsQuery, cancellationToken);
        return pagedNotifications.Map(mapper.Map<NotificationDto>);
    }

    private async Task<IReadOnlyList<NotificationDto>> MapSavedAsync(IReadOnlyCollection<Notification> savedNotifications, CancellationToken cancellationToken)
        => (await notificationRepository.ListByIdsAsync(savedNotifications.Select(n => n.Id).ToList(), cancellationToken))
            .Select(mapper.Map<NotificationDto>).ToList();

    private async Task<List<int>> LoadFamilyIdsAsync(CancellationToken cancellationToken)
    {
        var myPatientId = currentUser.PatientId ?? throw new ForbiddenException("Only patients have a notification inbox.");
        var family = await patientRepository.GetWithDependentsAsync(myPatientId, cancellationToken)
            ?? throw new NotFoundException(nameof(Patient), myPatientId);
        return family.Dependents.Select(d => d.Id).Append(myPatientId).ToList();
    }

    private static (DateTime LastVisitBeforeUtc, DateTime RecalledSinceUtc) RecallLimits()
    {
        var nowUtc = DateTime.UtcNow;
        return (nowUtc.AddMonths(-NotificationRules.RecallAfterMonths), nowUtc - NotificationRules.RecallRepeatBlock);
    }

    private Notification NewRecall(int patientId, NotificationChannel channel, string message, DateTime nowUtc)
        => new()
        {
            PatientId = patientId,
            Type = NotificationType.CheckupRecall,
            Channel = channel,
            // In-app is delivered at once; the SMS waits for the background sender (next minute)
            Status = channel == NotificationChannel.InApp ? NotificationStatus.Sent : NotificationStatus.Scheduled,
            SentAt = channel == NotificationChannel.InApp ? nowUtc : null,
            Message = message,
            ScheduledAt = nowUtc,
            CreatedByUserId = currentUser.UserId
        };
}
