using Diclin.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Diclin.Infrastructure.Data.Configurations;

/// <summary>Treatments (visits) table: patient, dentist, optional appointment (1:1) and plan.</summary>
public class TreatmentConfiguration : IEntityTypeConfiguration<Treatment>
{
    public void Configure(EntityTypeBuilder<Treatment> b)
    {
        b.HasOne(t => t.Patient)
            .WithMany(p => p.Treatments)
            .HasForeignKey(t => t.PatientId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(t => t.Dentist)
            .WithMany(d => d.Treatments)
            .HasForeignKey(t => t.DentistId)
            .OnDelete(DeleteBehavior.Restrict);

        // One visit per appointment (unique, nullable for walk-ins)
        b.HasOne(t => t.Appointment)
            .WithOne(a => a.Treatment)
            .HasForeignKey<Treatment>(t => t.AppointmentId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(t => t.TreatmentPlan)
            .WithMany(p => p.Treatments)
            .HasForeignKey(t => t.TreatmentPlanId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>TreatmentPlans table: patient, dentist, optional proposed service.</summary>
public class TreatmentPlanConfiguration : IEntityTypeConfiguration<TreatmentPlan>
{
    public void Configure(EntityTypeBuilder<TreatmentPlan> b)
    {
        b.HasOne(p => p.Patient)
            .WithMany(pt => pt.TreatmentPlans)
            .HasForeignKey(p => p.PatientId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(p => p.Dentist)
            .WithMany(d => d.TreatmentPlans)
            .HasForeignKey(p => p.DentistId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(p => p.Service)
            .WithMany()
            .HasForeignKey(p => p.ServiceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
