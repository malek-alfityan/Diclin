using Diclin.Application.Services.Appointments;
using Diclin.Application.Services.Auth;
using Diclin.Application.Services.Billing;
using Diclin.Application.Services.Dashboards;
using Diclin.Application.Services.Inventory;
using Diclin.Application.Services.Notifications;
using Diclin.Application.Services.Patients;
using Diclin.Application.Services.Queue;
using Diclin.Application.Services.Staff;
using Diclin.Application.Services.Treatments;
using Microsoft.Extensions.DependencyInjection;

namespace Diclin.Application;

/// <summary>
/// Single entry point for registering the Application layer.
/// Used by: Diclin.Api and Diclin.Web (Program.cs).
/// Used for: Registering AutoMapper profiles (Mapping/) and business services (Services/).
/// </summary>
public static class DependencyInjection
{
    /// <summary>Configuration key of the optional AutoMapper license key (free Community license).</summary>
    public const string AutoMapperLicenseKeySetting = "AutoMapper:LicenseKey";

    /// <summary>
    /// Services shared by the API and the MVC portals.
    /// <paramref name="autoMapperLicenseKey"/>: AutoMapper 15+ works without it but logs a license warning at startup.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services, string? autoMapperLicenseKey = null)
    {
        // Finds every Profile class in this project (Mapping/*MappingProfile.cs)
        services.AddAutoMapper(config =>
        {
            if (!string.IsNullOrWhiteSpace(autoMapperLicenseKey))
                config.LicenseKey = autoMapperLicenseKey;
        }, typeof(DependencyInjection).Assembly);

        // Business services (one per module)
        services.AddScoped<IPatientService, PatientService>();
        services.AddScoped<IAppointmentService, AppointmentService>();
        services.AddScoped<IDentistScheduleService, DentistScheduleService>();
        services.AddScoped<IStaffService, StaffService>();
        services.AddScoped<ITreatmentService, TreatmentService>();
        services.AddScoped<ITreatmentPlanService, TreatmentPlanService>();
        services.AddScoped<IServiceCatalogService, ServiceCatalogService>();
        services.AddScoped<IBillingService, BillingService>();
        services.AddScoped<IInvoiceNumberGenerator, InvoiceNumberGenerator>();
        services.AddScoped<IInventoryService, InventoryService>();
        services.AddScoped<IPurchaseOrderService, PurchaseOrderService>();
        services.AddScoped<IQueueService, QueueService>();
        services.AddScoped<IDentalRoomService, DentalRoomService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<INotificationDispatcher, NotificationDispatcher>();
        services.AddScoped<IDashboardService, DashboardService>();

        return services;
    }

    /// <summary>
    /// JWT sign-in service. Called only by Diclin.Api, together with Infrastructure's AddJwtTokens
    /// (the MVC portals will use cookie sign-in and do not register the JWT services).
    /// </summary>
    public static IServiceCollection AddJwtAuthService(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        return services;
    }
}
