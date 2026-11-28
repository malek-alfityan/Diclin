using Diclin.Domain.Entities;

namespace Diclin.Application.Interfaces.Persistence;

/// <summary>
/// Visit (Treatment) queries. Implemented in Infrastructure (TreatmentRepository).
/// Used by: TreatmentService.
/// Paged lists use the generic GetPagedAsync (filters are built in TreatmentService).
/// </summary>
public interface ITreatmentRepository : IGenericRepository<Treatment>
{
    /// <summary>
    /// Visit with patient, dentist, plan and invoice lines (+ service names).
    /// <paramref name="forUpdate"/> = true keeps it tracked so it can be edited and saved. Null when not found.
    /// </summary>
    Task<Treatment?> GetDetailsAsync(int treatmentId, bool forUpdate = false, CancellationToken cancellationToken = default);
}

/// <summary>
/// Treatment plan queries. Implemented in Infrastructure (TreatmentPlanRepository).
/// Used by: TreatmentPlanService, TreatmentService (linking a visit to a plan).
/// </summary>
public interface ITreatmentPlanRepository : IGenericRepository<TreatmentPlan>
{
    /// <summary>
    /// Plan with patient, dentist and proposed service names.
    /// <paramref name="forUpdate"/> = true keeps it tracked so it can be edited and saved. Null when not found.
    /// </summary>
    Task<TreatmentPlan?> GetDetailsAsync(int treatmentPlanId, bool forUpdate = false, CancellationToken cancellationToken = default);
}
