using Diclin.Application.Interfaces.Persistence;
using Diclin.Infrastructure.Data;
using Diclin.Infrastructure.Repositories;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Diclin.Infrastructure;

/// <summary>
/// Single entry point for registering the Infrastructure layer.
/// Used by: Diclin.Api and Diclin.Web (Program.cs).
/// Used for: Registering the DbContext, repositories and unit of work (later: JWT, password hashing) and preparing the database at startup.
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
