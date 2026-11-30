using Diclin.Api.Security;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Services.Notifications;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Patient notifications (in-app and SMS): sending history, manual messages, check-up recall, the patient's inbox.
/// Base URL: /api/v1/notifications
///
/// Endpoints:
///   GET  /                       (Secretary, Admin)  paged history; ?patientId=&amp;type=&amp;channel=InApp|Sms&amp;status=Scheduled|Sent|Failed|Cancelled
///                                                    &amp;fromDate=&amp;toDate=&amp;pageNumber=&amp;pageSize=&amp;sortBy=&amp;sortDescending=  (newest first)
///   POST /                       (Secretary, Admin)  manual message: channels [InApp, Sms], now or scheduledAt (≤ 90 days)
///   POST /{notificationId}/cancel(Secretary, Admin)  stop a scheduled reminder/message before it is sent
///   GET  /checkup-recall         (Secretary, Admin)  PREVIEW: patients with no visit for 6 months (+ total count), paged
///   POST /checkup-recall         (Secretary, Admin)  the recall button: in-app + SMS to everyone in the preview
///   GET  /mine                   (Patient)           own and dependents' in-app inbox, paged, newest first
///   GET  /mine/unread-count      (Patient)           number for the bell icon
///   POST /{notificationId}/read  (Patient)           mark one as read
///   POST /mine/read-all          (Patient)           mark all as read
///
/// Dentists do not use this controller (their "running late" message is POST /api/v1/queue/delay-notice).
/// SMS and scheduled messages are sent in the background every minute; all texts are in English.
/// sortBy accepts: scheduledAt (default, newest first), type, status.
/// This controller only receives requests and returns responses; all rules are in NotificationService.
/// </summary>
// ───── Value reference ─────
// notificationId          = id of the notification from the URL
// notificationSearch      = patient, type, channel, status, dates, page and sort from the query string
// paging                  = page and sort (recall preview, patient inbox)
// pagedNotifications      = final page of notifications returned to the client
// savedNotifications      = rows created by a manual message (one per channel)
// savedNotification       = final notification after cancel / read
// createNotificationDto   = manual message (patient, channels, text, optional time)
// recallCandidates        = final page of patients who would get the recall
// recallResult            = how many patients got it and how many SMS were queued
// unreadCount             = unread in-app notifications of the patient
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/notifications")]
[Produces("application/json")]
public class NotificationsController(INotificationService notificationService) : ControllerBase
{
    /// <summary>Sending history.</summary>
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<PagedResult<NotificationDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<NotificationDto>>> Search([FromQuery] NotificationSearchDto notificationSearch, CancellationToken cancellationToken)
    {
        var pagedNotifications = await notificationService.SearchAsync(notificationSearch, cancellationToken);
        return Ok(pagedNotifications);
    }

    /// <summary>Manual message to a patient.</summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<IReadOnlyList<NotificationDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<NotificationDto>>> Send(CreateNotificationDto createNotificationDto, CancellationToken cancellationToken)
    {
        var savedNotifications = await notificationService.SendAsync(createNotificationDto, cancellationToken);
        return Ok(savedNotifications);
    }

    /// <summary>Stops a scheduled notification.</summary>
    [HttpPost("{notificationId:int}/cancel")]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<NotificationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<NotificationDto>> Cancel(int notificationId, CancellationToken cancellationToken)
    {
        var savedNotification = await notificationService.CancelAsync(notificationId, cancellationToken);
        return Ok(savedNotification);
    }

    /// <summary>Preview of the check-up recall.</summary>
    [HttpGet("checkup-recall")]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<PagedResult<RecallCandidateDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<RecallCandidateDto>>> PreviewCheckupRecall([FromQuery] PagingParams paging, CancellationToken cancellationToken)
    {
        var recallCandidates = await notificationService.PreviewCheckupRecallAsync(paging, cancellationToken);
        return Ok(recallCandidates);
    }

    /// <summary>The check-up recall button.</summary>
    [HttpPost("checkup-recall")]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<RecallResultDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<RecallResultDto>> SendCheckupRecall(CancellationToken cancellationToken)
    {
        var recallResult = await notificationService.SendCheckupRecallAsync(cancellationToken);
        return Ok(recallResult);
    }

    /// <summary>The patient's inbox.</summary>
    [HttpGet("mine")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<PagedResult<NotificationDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<NotificationDto>>> GetMine([FromQuery] PagingParams paging, CancellationToken cancellationToken)
    {
        var pagedNotifications = await notificationService.SearchMineAsync(paging, cancellationToken);
        return Ok(pagedNotifications);
    }

    /// <summary>Unread count for the bell icon.</summary>
    [HttpGet("mine/unread-count")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<UnreadCountDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<UnreadCountDto>> GetMyUnreadCount(CancellationToken cancellationToken)
    {
        var unreadCount = await notificationService.GetMyUnreadCountAsync(cancellationToken);
        return Ok(unreadCount);
    }

    /// <summary>Marks one notification as read.</summary>
    [HttpPost("{notificationId:int}/read")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<NotificationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<NotificationDto>> MarkRead(int notificationId, CancellationToken cancellationToken)
    {
        var savedNotification = await notificationService.MarkReadAsync(notificationId, cancellationToken);
        return Ok(savedNotification);
    }

    /// <summary>Marks all notifications as read.</summary>
    [HttpPost("mine/read-all")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<UnreadCountDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<UnreadCountDto>> MarkAllRead(CancellationToken cancellationToken)
    {
        var unreadCount = await notificationService.MarkAllReadAsync(cancellationToken);
        return Ok(unreadCount);
    }
}
