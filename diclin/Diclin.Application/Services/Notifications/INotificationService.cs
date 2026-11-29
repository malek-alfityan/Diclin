using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;

namespace Diclin.Application.Services.Notifications;

/// <summary>
/// Patient notifications. Implemented by NotificationService.
/// Used by: NotificationsController (Diclin.Api).
/// </summary>
public interface INotificationService
{
    /// <summary>Sending history for secretary/admin (patient, type, channel, status, dates). Newest first.</summary>
    Task<PagedResult<NotificationDto>> SearchAsync(NotificationSearchDto notificationSearch, CancellationToken cancellationToken = default);

    /// <summary>Manual message (in-app, SMS or both; now or later). Returns one row per channel.</summary>
    Task<IReadOnlyList<NotificationDto>> SendAsync(CreateNotificationDto createNotificationDto, CancellationToken cancellationToken = default);

    /// <summary>Stops a scheduled notification before it is sent.</summary>
    Task<NotificationDto> CancelAsync(int notificationId, CancellationToken cancellationToken = default);

    /// <summary>Who would get the check-up recall now (no visit for 6 months), with the total count.</summary>
    Task<PagedResult<RecallCandidateDto>> PreviewCheckupRecallAsync(PagingParams paging, CancellationToken cancellationToken = default);

    /// <summary>The recall button: in-app + SMS to every patient of the preview.</summary>
    Task<RecallResultDto> SendCheckupRecallAsync(CancellationToken cancellationToken = default);

    /// <summary>The signed-in patient's (and dependents') in-app inbox. Newest first.</summary>
    Task<PagedResult<NotificationDto>> SearchMineAsync(PagingParams paging, CancellationToken cancellationToken = default);

    Task<UnreadCountDto> GetMyUnreadCountAsync(CancellationToken cancellationToken = default);
    Task<NotificationDto> MarkReadAsync(int notificationId, CancellationToken cancellationToken = default);
    Task<UnreadCountDto> MarkAllReadAsync(CancellationToken cancellationToken = default);
}
