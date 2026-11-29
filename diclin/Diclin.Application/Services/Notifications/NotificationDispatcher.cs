using Diclin.Application.Interfaces.Messaging;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Services.Appointments;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Diclin.Application.Services.Notifications;

/// <summary>
/// Sends the notifications whose time has come. Runs in the background every minute (NotificationDispatchWorker, Api only).
/// Used by: NotificationDispatchWorker (Infrastructure).
/// Rules:
///   - In-app notifications scheduled for later simply become Sent at their time (the patient sees them in the inbox).
///   - SMS goes to the patient's notification phone AT SEND TIME (a changed number is used); the number used is saved.
///     No notification phone → Failed. A failed SMS is retried 3 times, 5 minutes apart, then Failed (LastError says why).
///   - Appointment reminders are stopped (Cancelled) when the appointment is no longer approved or has already started.
/// </summary>
// ───── Value reference ─────
// dueNotifications = scheduled notifications whose time has come (oldest first, at most 50 per round)
// smsResult        = what the SMS provider answered
public class NotificationDispatcher(
    INotificationRepository notificationRepository,
    ISmsSender smsSender,
    IUnitOfWork unitOfWork,
    ILogger<NotificationDispatcher> logger) : INotificationDispatcher
{
    public async Task<int> DispatchDueAsync(CancellationToken cancellationToken = default)
    {
        var nowUtc = DateTime.UtcNow;
        var dueNotifications = await notificationRepository.GetDueAsync(nowUtc, NotificationRules.DispatchBatchSize, cancellationToken);
        if (dueNotifications.Count == 0)
            return 0;

        foreach (var dueNotification in dueNotifications)
        {
            if (IsStaleReminder(dueNotification, nowUtc))
            {
                dueNotification.Status = NotificationStatus.Cancelled;
                dueNotification.LastError = "Not sent: the appointment is no longer approved or has already started.";
                continue;
            }

            if (dueNotification.Channel == NotificationChannel.InApp)
            {
                dueNotification.Status = NotificationStatus.Sent;
                dueNotification.SentAt = nowUtc;
                continue;
            }

            await SendSmsAsync(dueNotification, nowUtc, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Notification dispatcher handled {Count} due notifications", dueNotifications.Count);
        return dueNotifications.Count;
    }

    private async Task SendSmsAsync(Notification smsNotification, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var phoneNumber = smsNotification.Patient.NotificationPhoneNumber;
        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            smsNotification.Status = NotificationStatus.Failed;
            smsNotification.LastError = "The patient has no notification phone.";
            return;
        }

        smsNotification.AttemptCount++;
        SmsSendResult smsResult;
        try
        {
            smsResult = await smsSender.SendAsync(phoneNumber, smsNotification.Message, cancellationToken);
        }
        catch (Exception sendException) when (sendException is not OperationCanceledException)
        {
            logger.LogError(sendException, "SMS provider error for notification {NotificationId}", smsNotification.Id);
            smsResult = SmsSendResult.Failed("SMS provider error.");
        }

        if (smsResult.Succeeded)
        {
            smsNotification.Status = NotificationStatus.Sent;
            smsNotification.SentAt = nowUtc;
            smsNotification.SentToPhoneNumber = phoneNumber;
            smsNotification.LastError = null;
            return;
        }

        smsNotification.LastError = smsResult.Error;
        if (smsNotification.AttemptCount >= NotificationRules.MaxSendAttempts)
        {
            smsNotification.Status = NotificationStatus.Failed;
            logger.LogWarning("SMS notification {NotificationId} failed after {Attempts} attempts: {Error}",
                smsNotification.Id, smsNotification.AttemptCount, smsResult.Error);
        }
        else
            smsNotification.ScheduledAt = nowUtc + NotificationRules.RetryDelay;   // try again later
    }

    private static bool IsStaleReminder(Notification dueNotification, DateTime nowUtc)
        => dueNotification.Type is NotificationType.Reminder24Hours or NotificationType.Reminder1Hour
           && dueNotification.Appointment is { } remindedAppointment
           && (remindedAppointment.Status != AppointmentStatus.Approved
               || BookingRules.ToUtc(remindedAppointment.Date, remindedAppointment.StartTime) <= nowUtc);
}

/// <summary>Sends due notifications. Implemented by NotificationDispatcher.</summary>
public interface INotificationDispatcher
{
    /// <summary>Handles one round of due notifications; returns how many were handled.</summary>
    Task<int> DispatchDueAsync(CancellationToken cancellationToken = default);
}
