using Diclin.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Diclin.Infrastructure.Data.Configurations;

/// <summary>
/// PatientPayments table: linked to the invoice, the patient file and the staff member who recorded it.
/// All links are Restrict: financial history is never deleted together with other records.
/// </summary>
public class PatientPaymentConfiguration : IEntityTypeConfiguration<PatientPayment>
{
    public void Configure(EntityTypeBuilder<PatientPayment> b)
    {
        b.HasOne(p => p.PatientInvoice)
            .WithMany(i => i.Payments)
            .HasForeignKey(p => p.PatientInvoiceId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(p => p.Patient)
            .WithMany(pt => pt.Payments)
            .HasForeignKey(p => p.PatientId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(p => p.RecordedByUser)
            .WithMany()
            .HasForeignKey(p => p.RecordedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Patient file lists payments newest first
        b.HasIndex(p => new { p.PatientId, p.PaidAt });

        // Cash box and payment lists by date (dashboards, "today's cash box") — phase 8.3
        b.HasIndex(p => p.PaidAt).IncludeProperties(p => new { p.Amount, p.PaymentMethod });
    }
}
