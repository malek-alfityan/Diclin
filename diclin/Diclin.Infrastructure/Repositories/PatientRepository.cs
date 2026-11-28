using Diclin.Application.Interfaces.Persistence;
using Diclin.Domain.Entities;
using Diclin.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Diclin.Infrastructure.Repositories;

/// <summary>
/// Patient queries with the related data each screen needs.
/// Used by: PatientService (through IPatientRepository).
/// </summary>
public class PatientRepository(ClinicDbContext dbContext) : GenericRepository<Patient>(dbContext), IPatientRepository
{
    public Task<Patient?> GetFileAsync(int patientId, CancellationToken cancellationToken = default)
        => EntitySet
            // Read-only, but keeps one object per row so every Appointment.Patient points to this patient
            .AsNoTrackingWithIdentityResolution()
            // One SQL query per collection instead of one huge joined result
            .AsSplitQuery()
            .Include(p => p.User)
            .Include(p => p.Guardian!.User)
            .Include(p => p.ArchivedByUser)
            .Include(p => p.Dependents).ThenInclude(d => d.User)
            .Include(p => p.Appointments).ThenInclude(a => a.Dentist.User)
            .Include(p => p.Treatments).ThenInclude(t => t.Dentist.User)
            .Include(p => p.Treatments).ThenInclude(t => t.TreatmentPlan)
            .Include(p => p.Treatments).ThenInclude(t => t.Invoice)
            .Include(p => p.TreatmentPlans).ThenInclude(tp => tp.Dentist.User)
            .Include(p => p.TreatmentPlans).ThenInclude(tp => tp.Service)
            .Include(p => p.Invoices)
            .FirstOrDefaultAsync(p => p.Id == patientId, cancellationToken);

    public Task<Patient?> GetWithDependentsAsync(int patientId, CancellationToken cancellationToken = default)
        => EntitySet
            .AsNoTracking()
            .Include(p => p.User)
            .Include(p => p.Dependents.Where(d => !d.IsArchived)).ThenInclude(d => d.User)
            .FirstOrDefaultAsync(p => p.Id == patientId, cancellationToken);

    public Task<Patient?> GetForUpdateAsync(int patientId, CancellationToken cancellationToken = default)
        => EntitySet
            .Include(p => p.User)
            .Include(p => p.Guardian)
            .FirstOrDefaultAsync(p => p.Id == patientId, cancellationToken);

    public async Task<IReadOnlyList<Patient>> GetDependentsUsingDefaultPhoneAsync(int guardianId, CancellationToken cancellationToken = default)
        => await EntitySet
            .Where(p => p.GuardianId == guardianId && !p.HasCustomNotificationPhone)
            .ToListAsync(cancellationToken);
}
