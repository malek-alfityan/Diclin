using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;

namespace Diclin.Application.Services.Treatments;

/// <summary>
/// Treatment plans. Implemented by TreatmentPlanService.
/// Used by: TreatmentPlansController (Diclin.Api) and later the Dentist MVC area.
/// </summary>
public interface ITreatmentPlanService
{
    /// <summary>Paged plans for staff, filtered by patient, dentist or status. Newest first by default.</summary>
    Task<PagedResult<TreatmentPlanDto>> SearchAsync(TreatmentPlanSearchDto planSearch, CancellationToken cancellationToken = default);

    /// <summary>Paged plans of the signed-in patient and of their dependents.</summary>
    Task<PagedResult<TreatmentPlanDto>> SearchMineAsync(PagingParams paging, CancellationToken cancellationToken = default);

    /// <summary>One plan. A patient may open only own/dependent plans.</summary>
    Task<TreatmentPlanDto> GetByIdAsync(int treatmentPlanId, CancellationToken cancellationToken = default);

    /// <summary>Signed-in dentist creates a plan (status Planned).</summary>
    Task<TreatmentPlanDto> CreateAsync(CreateTreatmentPlanDto createPlanDto, CancellationToken cancellationToken = default);

    /// <summary>Creator dentist or a head dentist edits the plan and/or moves its status forward.</summary>
    Task<TreatmentPlanDto> UpdateAsync(int treatmentPlanId, UpdateTreatmentPlanDto updatePlanDto, CancellationToken cancellationToken = default);
}
