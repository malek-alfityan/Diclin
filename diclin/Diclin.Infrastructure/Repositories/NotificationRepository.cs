using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Diclin.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Diclin.Infrastructure.Repositories;

/// <summary>
/// Notification queries: due notifications for the background sender, and the check-up recall list.
/// Used by: NotificationService and NotificationDispatcher (through INotificationRepository).
/// </summary>
public class NotificationRepository(ClinicDbContext dbContext) : GenericRepository<Notification>(dbContext), INotificationRepository
{
    public async Task<IReadOnlyList<Notification>> GetDueAsync(DateTime nowUtc, int take, CancellationToken cancellationToken = default)
        => await EntitySet
            .Include(n => n.Patient)
            .Include(n => n.Appointment)
            .Where(n => n.Status == NotificationStatus.Scheduled && n.ScheduledAt <= nowUtc)
            .OrderBy(n => n.ScheduledAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Notification>> ListByIdsAsync(IReadOnlyCollection<int> notificationIds, CancellationToken cancellationToken = default)
        => await EntitySet
            .AsNoTracking()
            .Include(n => n.Patient.User)
            .Include(n => n.CreatedByUser)
            .Where(n => notificationIds.Contains(n.Id))
            .OrderBy(n => n.Id)
            .ToListAsync(cancellationToken);

    public async Task<PagedResult<RecallCandidateDto>> GetRecallCandidatesAsync(DateTime lastVisitBeforeUtc, DateTime recalledSinceUtc, DateOnly today,
        PagingParams? paging, CancellationToken cancellationToken = default)
    {
        // candidatesQuery = active patients who came at least once, not since the cut-off, with nothing booked and no recent recall
        var candidatesQuery = DbContext.Set<Patient>()
            .AsNoTracking()
            .Where(p => !p.IsArchived
                && p.Treatments.Any()
                && p.Treatments.Max(t => t.VisitDate) < lastVisitBeforeUtc
                && !p.Appointments.Any(a => a.Date >= today && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Approved))
                && !p.Notifications.Any(n => n.Type == NotificationType.CheckupRecall && n.ScheduledAt >= recalledSinceUtc))
            .Select(p => new RecallCandidateDto
            {
                PatientId = p.Id,
                PatientName = p.User.FirstName + " " + p.User.LastName,
                NotificationPhoneNumber = p.NotificationPhoneNumber,
                LastVisitDate = p.Treatments.Max(t => t.VisitDate)
            })
            .OrderBy(c => c.LastVisitDate).ThenBy(c => c.PatientId);

        var totalCount = await candidatesQuery.CountAsync(cancellationToken);
        var pageNumber = paging?.PageNumber ?? 1;
        var pageSize = paging?.PageSize ?? Math.Max(totalCount, 1);
        var pageRows = await candidatesQuery.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return new PagedResult<RecallCandidateDto>(pageRows, totalCount, pageNumber, pageSize);
    }
}
