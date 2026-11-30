using Diclin.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Diclin.Infrastructure.Data.Configurations;

/// <summary>Services table: unique name + starter catalog from the spec (section 7).</summary>
public class ServiceConfiguration : IEntityTypeConfiguration<Service>
{
    public void Configure(EntityTypeBuilder<Service> b)
    {
        b.HasIndex(s => s.Name).IsUnique();

        // Starter prices in JD; the admin can change them from the Services page.
        b.HasData(
            new Service { Id = 1, Name = "Examination", Description = "General dental examination", Price = 10m },
            new Service { Id = 2, Name = "Dental Cleaning", Description = "Scaling and polishing", Price = 30m },
            new Service { Id = 3, Name = "Filling", Description = "Composite filling, one tooth", Price = 40m },
            new Service { Id = 4, Name = "Root Canal", Description = "Root canal treatment, one tooth", Price = 150m },
            new Service { Id = 5, Name = "Extraction", Description = "Simple tooth extraction", Price = 25m },
            new Service { Id = 6, Name = "Whitening", Description = "In-clinic teeth whitening", Price = 120m });
    }
}

/// <summary>PatientInvoices table: unique invoice number, one invoice per visit.</summary>
public class PatientInvoiceConfiguration : IEntityTypeConfiguration<PatientInvoice>
{
    public void Configure(EntityTypeBuilder<PatientInvoice> b)
    {
        b.HasIndex(i => i.InvoiceNumber).IsUnique();

        b.HasOne(i => i.Patient)
            .WithMany(p => p.Invoices)
            .HasForeignKey(i => i.PatientId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(i => i.Treatment)
            .WithOne(t => t.Invoice)
            .HasForeignKey<PatientInvoice>(i => i.TreatmentId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(i => i.Dentist)
            .WithMany()
            .HasForeignKey(i => i.DentistId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(i => i.Appointment)
            .WithMany()
            .HasForeignKey(i => i.AppointmentId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(i => i.CreatedByUser)
            .WithMany()
            .HasForeignKey(i => i.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(i => i.ReviewedByUser)
            .WithMany()
            .HasForeignKey(i => i.ReviewedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Dentist's "invoices to review" list, and today's invoice of a patient with a dentist (queue "Done")
        b.HasIndex(i => new { i.DentistId, i.ReviewStatus });
        b.HasIndex(i => new { i.PatientId, i.DentistId, i.IssueDate });

        // Billed amount of a period: whole clinic and per dentist (dashboards) — phase 8.3
        b.HasIndex(i => i.IssueDate).IncludeProperties(i => new { i.TotalAmount, i.DentistId });
        b.HasIndex(i => new { i.DentistId, i.IssueDate }).IncludeProperties(i => i.TotalAmount);

        // Lines belong to the invoice and are removed with it
        b.HasMany(i => i.Items)
            .WithOne(it => it.PatientInvoice)
            .HasForeignKey(it => it.PatientInvoiceId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>PatientInvoiceItems table: each line points to a service.</summary>
public class PatientInvoiceItemConfiguration : IEntityTypeConfiguration<PatientInvoiceItem>
{
    public void Configure(EntityTypeBuilder<PatientInvoiceItem> b)
    {
        b.HasOne(it => it.Service)
            .WithMany(s => s.InvoiceItems)
            .HasForeignKey(it => it.ServiceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
