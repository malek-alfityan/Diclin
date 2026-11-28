using Diclin.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Diclin.Infrastructure.Data.Configurations;

// Delete rule used across the project: Restrict (no cascading deletes).
// Clinic records (patients, visits, invoices) must never disappear because a related row was deleted;
// users/services are deactivated (IsActive = false) instead of deleted.
// Only pure child lines (invoice items, purchase order items, queue tickets) cascade with their parent.

/// <summary>Users table: unique login phone.</summary>
public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        // Phone number is the login, so it must be unique.
        // Nullable (minor without login): SQL Server creates this as a filtered index (WHERE PhoneNumber IS NOT NULL).
        b.HasIndex(u => u.PhoneNumber).IsUnique();
    }
}

/// <summary>Dentists table: 1:1 with User.</summary>
public class DentistConfiguration : IEntityTypeConfiguration<Dentist>
{
    public void Configure(EntityTypeBuilder<Dentist> b)
    {
        b.HasOne(d => d.User)
            .WithOne(u => u.Dentist)
            .HasForeignKey<Dentist>(d => d.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Secretaries table: 1:1 with User.</summary>
public class SecretaryConfiguration : IEntityTypeConfiguration<Secretary>
{
    public void Configure(EntityTypeBuilder<Secretary> b)
    {
        b.HasOne(s => s.User)
            .WithOne(u => u.Secretary)
            .HasForeignKey<Secretary>(s => s.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>Patients table: 1:1 with User, self-reference for guardian → minors.</summary>
public class PatientConfiguration : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> b)
    {
        b.HasOne(p => p.User)
            .WithOne(u => u.Patient)
            .HasForeignKey<Patient>(p => p.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(p => p.Guardian)
            .WithMany(g => g.Dependents)
            .HasForeignKey(p => p.GuardianId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(p => p.ArchivedByUser)
            .WithMany()
            .HasForeignKey(p => p.ArchivedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Active list and archive list both filter on this first
        b.HasIndex(p => p.IsArchived);
    }
}

/// <summary>DentistWorkingHours table: one row per dentist per day; removed with the dentist.</summary>
public class DentistWorkingHoursConfiguration : IEntityTypeConfiguration<DentistWorkingHours>
{
    public void Configure(EntityTypeBuilder<DentistWorkingHours> b)
    {
        b.HasIndex(w => new { w.DentistId, w.DayOfWeek }).IsUnique();

        b.HasOne(w => w.Dentist)
            .WithMany(d => d.WorkingHours)
            .HasForeignKey(w => w.DentistId)
            .OnDelete(DeleteBehavior.Cascade);

        b.ToTable(t => t.HasCheckConstraint("CK_DentistWorkingHours_EndAfterStart", "[EndTime] > [StartTime]"));
    }
}
