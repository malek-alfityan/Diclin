using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Diclin.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Diclin.Infrastructure.Repositories;

/// <summary>
/// Patient invoice queries: one invoice with lines and payments, and the balance of a patient file.
/// Used by: BillingService (through IInvoiceRepository).
/// </summary>
public class InvoiceRepository(ClinicDbContext dbContext) : GenericRepository<PatientInvoice>(dbContext), IInvoiceRepository
{
    public Task<PatientInvoice?> GetDetailsAsync(int invoiceId, bool forUpdate = false, CancellationToken cancellationToken = default)
    {
        var invoicesQuery = forUpdate ? EntitySet.AsQueryable() : EntitySet.AsNoTracking();
        return invoicesQuery
            .Include(i => i.Patient.User)
            .Include(i => i.Dentist!.User)
            .Include(i => i.Treatment)
            .Include(i => i.CreatedByUser)
            .Include(i => i.ReviewedByUser)
            .Include(i => i.Items).ThenInclude(item => item.Service)
            .Include(i => i.Payments).ThenInclude(payment => payment.RecordedByUser)
            .AsSplitQuery()
            .FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);
    }

    public Task<PatientInvoice?> GetUnlinkedReceptionInvoiceAsync(int patientId, int dentistId, DateTime fromUtc, CancellationToken cancellationToken = default)
        => EntitySet
            .FirstOrDefaultAsync(i => i.PatientId == patientId && i.DentistId == dentistId && i.TreatmentId == null
                && i.ReviewStatus != InvoiceReviewStatus.NotRequired && i.IssueDate >= fromUtc, cancellationToken);

    public async Task<IReadOnlyList<PatientInvoice>> ListIssuedSinceAsync(IReadOnlyCollection<int> patientIds, DateTime fromUtc, CancellationToken cancellationToken = default)
        => await EntitySet
            .AsNoTracking()
            .Where(i => patientIds.Contains(i.PatientId) && i.IssueDate >= fromUtc)
            .ToListAsync(cancellationToken);

    public async Task<PatientBalanceDto> GetPatientBalanceAsync(int patientId, int? dentistId, CancellationToken cancellationToken = default)
    {
        // balanceRow = one row of sums over all invoices of the patient (null when the patient has no invoices)
        var balanceRow = await EntitySet
            .AsNoTracking()
            .Where(i => i.PatientId == patientId && (dentistId == null || i.DentistId == dentistId))
            .GroupBy(i => i.PatientId)
            .Select(g => new
            {
                TotalBilled = g.Sum(i => i.TotalAmount),
                TotalPaid = g.Sum(i => i.PaidAmount),
                OpenInvoices = g.Count(i => i.PaymentStatus != PaymentStatus.Paid)
            })
            .FirstOrDefaultAsync(cancellationToken);

        return new PatientBalanceDto
        {
            PatientId = patientId,
            TotalBilled = balanceRow?.TotalBilled ?? 0,
            TotalPaid = balanceRow?.TotalPaid ?? 0,
            Remaining = (balanceRow?.TotalBilled ?? 0) - (balanceRow?.TotalPaid ?? 0),
            OpenInvoices = balanceRow?.OpenInvoices ?? 0
        };
    }
}
