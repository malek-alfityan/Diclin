using System.Linq.Expressions;
using AutoMapper;
using Diclin.Application.Common.Exceptions;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Diclin.Application.Services.Treatments;

/// <summary>
/// Treatment plan rules. A plan = proposed work for a patient (e.g. "Root canal, tooth 36") done over one or more visits.
/// Used by: TreatmentPlansController through ITreatmentPlanService.
/// Rules:
///   - Only a dentist creates a plan; it is written under the signed-in dentist. Archived patients cannot get new plans.
///   - Reading: every dentist and secretary reads all plans; a patient reads own plans and the plans of dependents.
///   - Proposed service (optional) must be active. When EstimatedCost is 0 and a service is chosen, the cost is the service price.
///   - Editing: the dentist who created the plan, or a head dentist. A Completed or Cancelled plan is closed: no more edits.
///     A Completed plan still accepts follow-up visits (check-ups); a new course of treatment = a new plan.
///   - Status changes: Planned → InProgress | Completed | Cancelled;  InProgress → Completed | Cancelled.
///     Going back (e.g. InProgress → Planned) is not allowed. Completed sets CompletedAt.
///   - Recording the first visit of a Planned plan moves it to InProgress automatically (TreatmentService).
/// </summary>
// ───── Value reference ─────
// planSearch      = filters + paging from the client (patient, dentist, status, page, sort)
// planFilter      = final WHERE condition built from planSearch
// pagedPlans      = final page of plans returned to the client
// savedPlan       = the TreatmentPlan row after saving (returned to the client as TreatmentPlanDto)
// proposedService = the catalog service chosen for the plan (null when none)
// myDentistId     = Dentist id of the signed-in dentist (from the JWT)
public class TreatmentPlanService(
    ITreatmentPlanRepository treatmentPlanRepository,
    IPatientRepository patientRepository,
    IGenericRepository<Service> serviceRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IMapper mapper,
    ILogger<TreatmentPlanService> logger) : ITreatmentPlanService
{
    /// <summary>Sort keys for ?sortBy= (case-insensitive). Default: newest plan first.</summary>
    private static readonly Dictionary<string, Expression<Func<TreatmentPlan, object>>> AllowedSorts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["createdAt"] = p => p.CreatedAt,
        ["title"] = p => p.Title,
        ["status"] = p => p.Status,
        ["estimatedCost"] = p => p.EstimatedCost
    };

    /// <summary>Allowed status changes. Staying in the same status is always allowed (edit without status change).</summary>
    private static readonly Dictionary<TreatmentPlanStatus, TreatmentPlanStatus[]> AllowedStatusChanges = new()
    {
        [TreatmentPlanStatus.Planned] = [TreatmentPlanStatus.InProgress, TreatmentPlanStatus.Completed, TreatmentPlanStatus.Cancelled],
        [TreatmentPlanStatus.InProgress] = [TreatmentPlanStatus.Completed, TreatmentPlanStatus.Cancelled],
        [TreatmentPlanStatus.Completed] = [],
        [TreatmentPlanStatus.Cancelled] = []
    };

    // ---------- Read ----------

    public Task<PagedResult<TreatmentPlanDto>> SearchAsync(TreatmentPlanSearchDto planSearch, CancellationToken cancellationToken = default)
    {
        Expression<Func<TreatmentPlan, bool>> planFilter = p => true;

        if (planSearch.PatientId is not null)
            planFilter = planFilter.And(p => p.PatientId == planSearch.PatientId);
        if (planSearch.DentistId is not null)
            planFilter = planFilter.And(p => p.DentistId == planSearch.DentistId);
        if (planSearch.Status is not null)
            planFilter = planFilter.And(p => p.Status == planSearch.Status);

        return SearchCoreAsync(planFilter, planSearch, cancellationToken);
    }

    public Task<PagedResult<TreatmentPlanDto>> SearchMineAsync(PagingParams paging, CancellationToken cancellationToken = default)
    {
        var myPatientId = currentUser.PatientId ?? throw new ForbiddenException("Only patients have their own plans list.");
        Expression<Func<TreatmentPlan, bool>> planFilter = p => p.PatientId == myPatientId || p.Patient.GuardianId == myPatientId;
        return SearchCoreAsync(planFilter, paging, cancellationToken);
    }

    public async Task<TreatmentPlanDto> GetByIdAsync(int treatmentPlanId, CancellationToken cancellationToken = default)
    {
        var savedPlan = await treatmentPlanRepository.GetDetailsAsync(treatmentPlanId, forUpdate: false, cancellationToken)
            ?? throw new NotFoundException("Treatment plan", treatmentPlanId);

        if (currentUser.Role == UserRole.Patient
            && savedPlan.PatientId != currentUser.PatientId
            && savedPlan.Patient.GuardianId != currentUser.PatientId)
            throw new ForbiddenException("You can only view your own treatment plans or the plans of a dependent.");

        return mapper.Map<TreatmentPlanDto>(savedPlan);
    }

    // ---------- Create ----------

    public async Task<TreatmentPlanDto> CreateAsync(CreateTreatmentPlanDto createPlanDto, CancellationToken cancellationToken = default)
    {
        var myDentistId = currentUser.DentistId ?? throw new ForbiddenException("Only dentists can create treatment plans.");

        var patient = await patientRepository.GetByIdAsync(createPlanDto.PatientId, cancellationToken)
            ?? throw new NotFoundException(nameof(Patient), createPlanDto.PatientId);
        if (patient.IsArchived)
            throw new BusinessRuleException("This patient is archived. Restore the patient file before adding a plan.");

        var proposedService = await LoadActiveServiceAsync(createPlanDto.ServiceId, cancellationToken);

        var savedPlan = mapper.Map<TreatmentPlan>(createPlanDto);
        savedPlan.DentistId = myDentistId;
        savedPlan.Title = savedPlan.Title.Trim();
        savedPlan.Status = TreatmentPlanStatus.Planned;
        savedPlan.CreatedAt = DateTime.UtcNow;
        if (savedPlan.EstimatedCost == 0 && proposedService is not null)
            savedPlan.EstimatedCost = proposedService.Price;

        await treatmentPlanRepository.AddAsync(savedPlan, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Treatment plan {TreatmentPlanId} created for patient {PatientId} by dentist {DentistId}",
            savedPlan.Id, patient.Id, myDentistId);
        return await GetByIdAsync(savedPlan.Id, cancellationToken);
    }

    // ---------- Edit + status ----------

    public async Task<TreatmentPlanDto> UpdateAsync(int treatmentPlanId, UpdateTreatmentPlanDto updatePlanDto, CancellationToken cancellationToken = default)
    {
        var myDentistId = currentUser.DentistId ?? throw new ForbiddenException("Only dentists can edit treatment plans.");

        var savedPlan = await treatmentPlanRepository.GetDetailsAsync(treatmentPlanId, forUpdate: true, cancellationToken)
            ?? throw new NotFoundException("Treatment plan", treatmentPlanId);
        if (savedPlan.DentistId != myDentistId && !currentUser.IsHeadDentist)
            throw new ForbiddenException("Only the dentist who created this plan (or a head dentist) can edit it.");

        var oldStatus = savedPlan.Status;
        var newStatus = updatePlanDto.Status;
        if (AllowedStatusChanges[oldStatus].Length == 0)
            throw new BusinessRuleException($"This plan is {oldStatus} and can no longer be changed. Create a new plan instead.");
        if (newStatus != oldStatus && !AllowedStatusChanges[oldStatus].Contains(newStatus))
            throw new BusinessRuleException($"A plan cannot change from {oldStatus} to {newStatus}.");

        if (updatePlanDto.ServiceId != savedPlan.ServiceId)
            savedPlan.Service = await LoadActiveServiceAsync(updatePlanDto.ServiceId, cancellationToken);

        mapper.Map(updatePlanDto, savedPlan);
        savedPlan.Title = savedPlan.Title.Trim();
        savedPlan.Status = newStatus;
        if (newStatus == TreatmentPlanStatus.Completed && oldStatus != TreatmentPlanStatus.Completed)
            savedPlan.CompletedAt = DateTime.UtcNow;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Treatment plan {TreatmentPlanId} edited by dentist {DentistId} ({OldStatus} → {NewStatus})",
            treatmentPlanId, myDentistId, oldStatus, newStatus);
        return await GetByIdAsync(treatmentPlanId, cancellationToken);
    }

    // ---------- Helpers ----------

    private async Task<PagedResult<TreatmentPlanDto>> SearchCoreAsync(
        Expression<Func<TreatmentPlan, bool>> planFilter, PagingParams paging, CancellationToken cancellationToken)
    {
        var plansQuery = new PagedQuery<TreatmentPlan>(paging)
        {
            Filter = planFilter,
            // No sortBy → newest plan first
            OrderBy = paging.SortBy is null
                ? query => query.OrderByDescending(p => p.CreatedAt)
                : AllowedSorts.ToOrderBy(paging, defaultSort: p => p.CreatedAt)
        };
        plansQuery.Includes.Add(p => p.Patient.User);
        plansQuery.Includes.Add(p => p.Dentist.User);
        plansQuery.Includes.Add(p => p.Service!);

        var pagedPlans = await treatmentPlanRepository.GetPagedAsync(plansQuery, cancellationToken);
        return pagedPlans.Map(mapper.Map<TreatmentPlanDto>);
    }

    private async Task<Service?> LoadActiveServiceAsync(int? serviceId, CancellationToken cancellationToken)
    {
        if (serviceId is null)
            return null;

        var proposedService = await serviceRepository.GetByIdAsync(serviceId.Value, cancellationToken)
            ?? throw new NotFoundException(nameof(Service), serviceId.Value);
        return proposedService.IsActive
            ? proposedService
            : throw new ValidationException(nameof(CreateTreatmentPlanDto.ServiceId), "This service is no longer offered.");
    }
}
