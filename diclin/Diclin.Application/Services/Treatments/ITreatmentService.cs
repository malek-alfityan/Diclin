using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;

namespace Diclin.Application.Services.Treatments;

/// <summary>
/// Visits (medical records). Implemented by TreatmentService.
/// Used by: TreatmentsController (Diclin.Api) and later the Dentist MVC area.
/// </summary>
public interface ITreatmentService
{
    /// <summary>Paged visits for staff, filtered by patient, dentist, plan or date range. Newest first by default.</summary>
    Task<PagedResult<TreatmentDto>> SearchAsync(TreatmentSearchDto treatmentSearch, CancellationToken cancellationToken = default);

    /// <summary>Paged visits of the signed-in patient and of their dependents.</summary>
    Task<PagedResult<TreatmentDto>> SearchMineAsync(PagingParams paging, CancellationToken cancellationToken = default);

    /// <summary>One visit with its services. A patient may open only own/dependent visits.</summary>
    Task<TreatmentDto> GetByIdAsync(int treatmentId, CancellationToken cancellationToken = default);

    /// <summary>Signed-in dentist records a visit; services become the visit invoice.</summary>
    Task<TreatmentDto> CreateAsync(CreateTreatmentDto createTreatmentDto, CancellationToken cancellationToken = default);

    /// <summary>The dentist who recorded the visit edits diagnosis, notes or plan link.</summary>
    Task<TreatmentDto> UpdateAsync(int treatmentId, UpdateTreatmentDto updateTreatmentDto, CancellationToken cancellationToken = default);
}
