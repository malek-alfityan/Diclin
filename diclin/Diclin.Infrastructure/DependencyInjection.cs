using Diclin.Application.Common.Security;
using Diclin.Application.Interfaces.Messaging;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Infrastructure.Data;
using Diclin.Infrastructure.HealthChecks;
using Diclin.Infrastructure.Messaging;
using Diclin.Infrastructure.Repositories;
using Diclin.Infrastructure.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Diclin.Infrastructure;

/// <summary>
/// Single entry point for registering the Infrastructure layer.
/// Used by: Diclin.Api and Diclin.Web (Program.cs).
/// Used for: Registering the DbContext, repositories, unit of work, password hashing and JWT tokens, and preparing the database at startup.
/// </summary>
public static class DependencyInjection
{
    /// <summary>Name of the connection string in appsettings.json → ConnectionStrings.</summary>
    public const string ConnectionStringName = "ClinicDb";

    /// <summary>Registers ClinicDbContext on SQL Server (LocalDB in development).</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<ClinicDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString(ConnectionStringName)));

        // Data access: one repository type for every entity + one unit of work per request
        services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // Module repositories (extra queries on top of the generic repository)
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IPatientRepository, PatientRepository>();
        services.AddScoped<IDentistRepository, DentistRepository>();
        services.AddScoped<IAppointmentRepository, AppointmentRepository>();
        services.AddScoped<ITreatmentRepository, TreatmentRepository>();
        services.AddScoped<ITreatmentPlanRepository, TreatmentPlanRepository>();
        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<IPurchaseOrderRepository, PurchaseOrderRepository>();
        services.AddScoped<IQueueTicketRepository, QueueTicketRepository>();
        services.AddScoped<IDentalRoomRepository, DentalRoomRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IDashboardRepository, DashboardRepository>();

        // SMS: log only until a provider is chosen (replace LogOnlySmsSender with the provider's class)
        services.AddSingleton<ISmsSender, LogOnlySmsSender>();

        // Password hashing (used by API login and, later, MVC cookie login)
        services.AddSingleton<IPasswordHasher, PasswordHasherService>();

        // Who is calling: read from the request claims (JWT in the API, cookie in the MVC portals)
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUserService>();

        return services;
    }

    /// <summary>
    /// Background sending of due notifications (reminders, scheduled messages, recall SMS).
    /// Called only by Diclin.Api, so the MVC portals never send the same notification twice.
    /// Reads appsettings → "Notifications" (WorkerEnabled, DispatchIntervalSeconds).
    /// </summary>
    public static IServiceCollection AddNotificationWorker(this IServiceCollection services, IConfiguration configuration)
    {
        var notificationSection = configuration.GetSection(NotificationSettings.SectionName);
        services.Configure<NotificationSettings>(notificationSection);
        services.AddSingleton<NotificationWorkerStatus>();
        if (notificationSection.GetValue(nameof(NotificationSettings.WorkerEnabled), defaultValue: true))
            services.AddHostedService<NotificationDispatchWorker>();
        return services;
    }

    /// <summary>Tag of the checks that decide "ready to take requests" (/health/ready).</summary>
    public const string ReadyHealthTag = "ready";

    /// <summary>
    /// Health checks. Called only by Diclin.Api, after AddNotificationWorker.
    ///   database             (tag "ready") = SQL Server answers a query through ClinicDbContext (Unhealthy → 503)
    ///   notification-worker               = the background sender ran recently (Degraded only: the API still works)
    /// </summary>
    public static IServiceCollection AddDiclinHealthChecks(this IServiceCollection services)
    {
        services.AddHealthChecks()
            .AddDbContextCheck<ClinicDbContext>("database", tags: [ReadyHealthTag])
            .AddCheck<NotificationWorkerHealthCheck>("notification-worker");
        return services;
    }

    /// <summary>
    /// JWT token creation. Called only by Diclin.Api (the MVC portals will use cookie sign-in).
    /// Reads appsettings → "Jwt" and stops the app at startup if the signing key is missing or too short.
    /// </summary>
    public static IServiceCollection AddJwtTokens(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtSettings>()
            .Bind(configuration.GetSection(JwtSettings.SectionName))
            .Validate(settings => settings.SecretKey.Length >= JwtSettings.MinimumSecretKeyLength,
                $"Jwt:SecretKey must be at least {JwtSettings.MinimumSecretKeyLength} characters (set it in appsettings.Development.json or an environment variable).")
            .Validate(settings => !string.IsNullOrWhiteSpace(settings.Issuer) && !string.IsNullOrWhiteSpace(settings.Audience),
                "Jwt:Issuer and Jwt:Audience are required.")
            .Validate(settings => settings.AccessTokenMinutes > 0 && settings.RefreshTokenMinutes > settings.AccessTokenMinutes,
                "Jwt:RefreshTokenMinutes must be greater than Jwt:AccessTokenMinutes.")
            .ValidateOnStart();

        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddSingleton<IRefreshTokenFactory, RefreshTokenFactory>();

        return services;
    }

    /// <summary>
    /// Development only: applies pending migrations and creates the first admin (SeedAdmin settings).
    /// </summary>
    public static async Task InitializeDatabaseAsync(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
            return;

        using (var scope = app.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ClinicDbContext>().Database.MigrateAsync();
        }
        await DbSeeder.SeedAdminAsync(app.Services);
    }
}
