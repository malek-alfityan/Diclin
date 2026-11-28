using Diclin.Domain.Entities;

namespace Diclin.Application.Interfaces.Persistence;

/// <summary>
/// Patient queries beyond the generic repository. Implemented in Infrastructure (PatientRepository).
/// Used by: PatientService.
/// Used for: Loading a patient with the related data each screen needs, in one database round trip.
/// The paged patients list uses the generic GetPagedAsync (filters are built in PatientService).
/// </summary>
public interface IPatientRepository : IGenericRepository<Patient>
{
    /// <summary>
    /// Full patient file (read-only): account, guardian, dependents, appointments, visits, plans, invoices,
    /// each with the names the DTOs show. Null when not found.
    /// </summary>
    Task<Patient?> GetFileAsync(int patientId, CancellationToken cancellationToken = default);

    /// <summary>Patient with User and active (not archived) dependents with their User (read-only). Null when not found.</summary>
    Task<Patient?> GetWithDependentsAsync(int patientId, CancellationToken cancellationToken = default);

    /// <summary>Patient with User and Guardian (tracked, for editing). Null when not found.</summary>
    Task<Patient?> GetForUpdateAsync(int patientId, CancellationToken cancellationToken = default);

    /// <summary>Patients whose notification phone follows this guardian (to update them when the guardian's phone changes).</summary>
    Task<IReadOnlyList<Patient>> GetDependentsUsingDefaultPhoneAsync(int guardianId, CancellationToken cancellationToken = default);
}
