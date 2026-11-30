using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Diclin.Infrastructure.Data;

public class ClinicDbContext(DbContextOptions<ClinicDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Dentist> Dentists => Set<Dentist>();
    public DbSet<Secretary> Secretaries => Set<Secretary>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<Treatment> Treatments => Set<Treatment>();
    public DbSet<TreatmentPlan> TreatmentPlans => Set<TreatmentPlan>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<PatientInvoice> PatientInvoices => Set<PatientInvoice>();
    public DbSet<PatientInvoiceItem> PatientInvoiceItems => Set<PatientInvoiceItem>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<WaitingQueue> WaitingQueues => Set<WaitingQueue>();
    public DbSet<QueueTicket> QueueTickets => Set<QueueTicket>();
    public DbSet<DentalRoom> DentalRooms => Set<DentalRoom>();
    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderItem> PurchaseOrderItems => Set<PurchaseOrderItem>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<PatientPayment> PatientPayments => Set<PatientPayment>();
    public DbSet<DentistWorkingHours> DentistWorkingHours => Set<DentistWorkingHours>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    /// <summary>
    /// Stores every enum as readable text in the database ("Male", "Pending"...) instead of numbers,
    /// and reads every DateTime back as UTC (so the API sends "...Z" and browsers show the right local time).
    /// A NEW enum must be added here with StoreAsText, or it is stored as a number.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();

        StoreAsText<UserRole>(configurationBuilder);
        StoreAsText<Gender>(configurationBuilder);
        StoreAsText<AppointmentStatus>(configurationBuilder);
        StoreAsText<TreatmentPlanStatus>(configurationBuilder);
        StoreAsText<PaymentStatus>(configurationBuilder);
        StoreAsText<RoomStatus>(configurationBuilder);
        StoreAsText<QueueTicketStatus>(configurationBuilder);
        StoreAsText<CheckInMethod>(configurationBuilder);
        StoreAsText<NotificationType>(configurationBuilder);
        StoreAsText<NotificationChannel>(configurationBuilder);
        StoreAsText<NotificationStatus>(configurationBuilder);
        StoreAsText<PurchaseOrderStatus>(configurationBuilder);
        StoreAsText<PaymentMethod>(configurationBuilder);
        StoreAsText<StockMovementType>(configurationBuilder);
        StoreAsText<InvoiceReviewStatus>(configurationBuilder);
        StoreAsText<DayOfWeek>(configurationBuilder);
    }

    private static void StoreAsText<TEnum>(ModelConfigurationBuilder builder) where TEnum : struct, Enum
        => builder.Properties<TEnum>().HaveConversion<string>().HaveMaxLength(30);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Relationships, indexes and seed data live in Data/Configurations (one file per module).
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ClinicDbContext).Assembly);
    }
}
