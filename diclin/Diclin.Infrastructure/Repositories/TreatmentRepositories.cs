using Diclin.Application.Interfaces.Persistence;
using Diclin.Domain.Entities;
using Diclin.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Diclin.Infrastructure.Repositories;

/// <summary>
/// Visit (Treatment) queries: one visit with everything its page shows.
/// Used by: TreatmentService (through ITreatmentRepository).
/// </summary>
public class TreatmentRepository(ClinicDbContext dbContext) : GenericRepository<Treatment>(dbContext), ITreatmentRepository
{
    public Task<Treatment?> GetDetailsAsync(int treatmentId, bool forUpdate = false, CancellationToken cancellationToken = default)
    {
        var treatmentsQuery = forUpdate ? EntitySet.AsQueryable() : EntitySet.AsNoTracking();
        return treatmentsQuery
            .Include(t => t.Patient.User)
            .Include(t => t.Dentist.User)
            .Include(t => t.TreatmentPlan)
            .Include(t => t.Invoice!.Items).ThenInclude(item => item.Service)
            .AsSplitQuery()
            .FirstOrDefaultAsync(t => t.Id == treatmentId, cancellationToken);
    }
}

/// <summary>
/// Treatment plan queries: one plan with patient, dentist and service names.
/// Used by: TreatmentPlanService and TreatmentService (through ITreatmentPlanRepository).
/// </summary>
public class TreatmentPlanRepository(ClinicDbContext dbContext) : GenericRepository<TreatmentPlan>(dbContext), ITreatmentPlanRepository
{
    public Task<TreatmentPlan?> GetDetailsAsync(int treatmentPlanId, bool forUpdate = false, CancellationToken cancellationToken = default)
    {
        var plansQuery = forUpdate ? EntitySet.AsQueryable() : EntitySet.AsNoTracking();
        return plansQuery
            .Include(p => p.Patient.User)
            .Include(p => p.Dentist.User)
            .Include(p => p.Service)
            .FirstOrDefaultAsync(p => p.Id == treatmentPlanId, cancellationToken);
    }
}
