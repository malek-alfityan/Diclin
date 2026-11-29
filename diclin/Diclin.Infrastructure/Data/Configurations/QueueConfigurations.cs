using Diclin.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Diclin.Infrastructure.Data.Configurations;

/// <summary>WaitingQueues table: one queue per day, unique daily check-in code.</summary>
public class WaitingQueueConfiguration : IEntityTypeConfiguration<WaitingQueue>
{
    public void Configure(EntityTypeBuilder<WaitingQueue> b)
    {
        b.HasIndex(q => q.QueueDate).IsUnique();
        b.HasIndex(q => q.CheckInCode).IsUnique();

        b.HasMany(q => q.Tickets)
            .WithOne(t => t.WaitingQueue)
            .HasForeignKey(t => t.WaitingQueueId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>QueueTickets table: per-dentist order by check-in time, one ticket per appointment.</summary>
public class QueueTicketConfiguration : IEntityTypeConfiguration<QueueTicket>
{
    public void Configure(EntityTypeBuilder<QueueTicket> b)
    {
        // Queue order: same day + same dentist + status, sorted by PriorityTime
        b.HasIndex(t => new { t.WaitingQueueId, t.DentistId, t.Status, t.PriorityTime });

        b.HasOne(t => t.CheckedInByUser)
            .WithMany()
            .HasForeignKey(t => t.CheckedInByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(t => t.MovedByUser)
            .WithMany()
            .HasForeignKey(t => t.MovedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(t => t.Dentist)
            .WithMany(d => d.QueueTickets)
            .HasForeignKey(t => t.DentistId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(t => t.Patient)
            .WithMany(p => p.QueueTickets)
            .HasForeignKey(t => t.PatientId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(t => t.Appointment)
            .WithOne(a => a.QueueTicket)
            .HasForeignKey<QueueTicket>(t => t.AppointmentId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(t => t.DentalRoom)
            .WithMany(r => r.QueueTickets)
            .HasForeignKey(t => t.DentalRoomId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>DentalRooms table: unique name, optional current dentist, starter rooms.</summary>
public class DentalRoomConfiguration : IEntityTypeConfiguration<DentalRoom>
{
    public void Configure(EntityTypeBuilder<DentalRoom> b)
    {
        b.HasIndex(r => r.Name).IsUnique();

        b.HasOne(r => r.CurrentDentist)
            .WithMany()
            .HasForeignKey(r => r.CurrentDentistId)
            .OnDelete(DeleteBehavior.Restrict);

        // Fixed timestamp: HasData values must not change between migrations.
        var seededAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        b.HasData(
            new DentalRoom { Id = 1, Name = "Room 1", StatusChangedAt = seededAt },
            new DentalRoom { Id = 2, Name = "Room 2", StatusChangedAt = seededAt },
            new DentalRoom { Id = 3, Name = "Room 3", StatusChangedAt = seededAt });
    }
}
