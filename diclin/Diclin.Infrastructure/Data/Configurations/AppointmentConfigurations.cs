using Diclin.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Diclin.Infrastructure.Data.Configurations;

/// <summary>Appointments table: patient, dentist, reviewer; indexed for the schedule view.</summary>
public class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> b)
    {
        b.HasOne(a => a.Patient)
            .WithMany(p => p.Appointments)
            .HasForeignKey(a => a.PatientId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(a => a.Dentist)
            .WithMany(d => d.Appointments)
            .HasForeignKey(a => a.DentistId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(a => a.ReviewedByUser)
            .WithMany()
            .HasForeignKey(a => a.ReviewedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Schedule "by dentist and date" (spec section 4) and overlap checks
        b.HasIndex(a => new { a.DentistId, a.Date, a.StartTime });
        // Pending requests from today on, and clinic-wide date ranges (today's list, schedules, dashboards) — phase 8.3
        b.HasIndex(a => new { a.Status, a.Date });
        b.HasIndex(a => a.Date).IncludeProperties(a => new { a.Status, a.DentistId, a.PatientId });
    }
}

/// <summary>Notifications table: patient and optional appointment; indexed for the reminder sender.</summary>
public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.HasOne(n => n.Patient)
            .WithMany(p => p.Notifications)
            .HasForeignKey(n => n.PatientId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(n => n.Appointment)
            .WithMany(a => a.Notifications)
            .HasForeignKey(n => n.AppointmentId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(n => n.CreatedByUser)
            .WithMany()
            .HasForeignKey(n => n.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // The sender looks for Scheduled notifications whose time has come
        b.HasIndex(n => new { n.Status, n.ScheduledAt });

        // Check-up recall: "did this patient get a recall in the last 30 days?" and the patient's inbox
        b.HasIndex(n => new { n.PatientId, n.Type, n.ScheduledAt });
    }
}
