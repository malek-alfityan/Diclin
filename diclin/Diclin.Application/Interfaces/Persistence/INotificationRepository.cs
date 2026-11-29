using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;

namespace Diclin.Application.Interfaces.Persistence;

/// <summary>
/// Notification queries. Implemented in Infrastructure (NotificationRepository).
/// Used by: NotificationService (lists, recall) and NotificationDispatcher (background sending).
/// Paged lists use the generic GetPagedAsync (filters are built in NotificationService).
/// </summary>
public interface INotificationRepository : IGenericRepository<Notification>
{
    /// <summary>Scheduled notifications whose time has come, oldest first, with patient and appointment (tracked).</summary>
    Task<IReadOnlyList<Notification>> GetDueAsync(DateTime nowUtc, int take, CancellationToken cancellationToken = default);

    /// <summary>Notifications by id with patient name and creator (read-only), e.g. to return what was just saved.</summary>
    Task<IReadOnlyList<Notification>> ListByIdsAsync(IReadOnlyCollection<int> notificationIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Patients for the check-up recall, oldest last visit first: not archived, last visit before <paramref name="lastVisitBeforeUtc"/>,
    /// no Pending/Approved appointment from <paramref name="today"/> on, and no recall since <paramref name="recalledSinceUtc"/>.
    /// <paramref name="paging"/> null = all of them (used when sending).
    /// </summary>
    Task<PagedResult<RecallCandidateDto>> GetRecallCandidatesAsync(DateTime lastVisitBeforeUtc, DateTime recalledSinceUtc, DateOnly today,
        PagingParams? paging, CancellationToken cancellationToken = default);
}
