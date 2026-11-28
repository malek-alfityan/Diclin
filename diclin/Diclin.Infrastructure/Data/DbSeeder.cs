using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Diclin.Infrastructure.Data;

/// <summary>
/// Creates the first Admin account at startup when no admin exists yet.
/// Its phone/password come from the "SeedAdmin" configuration section
/// (appsettings.Development.json in development), never from code, because the
/// password is hashed with a random salt and cannot be stored in a migration.
/// </summary>
public static class DbSeeder
{
    public static async Task SeedAdminAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClinicDbContext>();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DbSeeder));

        if (await db.Users.AnyAsync(u => u.Role == UserRole.Admin))
            return;

        var section = config.GetSection("SeedAdmin");
        var phone = section["PhoneNumber"];
        var password = section["Password"];
        if (string.IsNullOrWhiteSpace(phone) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("No admin exists and SeedAdmin is not configured; skipping admin seed.");
            return;
        }

        var admin = new User
        {
            FirstName = section["FirstName"] ?? "System",
            LastName = section["LastName"] ?? "Admin",
            PhoneNumber = phone,
            Role = UserRole.Admin
        };
        admin.PasswordHash = new PasswordHasher<User>().HashPassword(admin, password);

        db.Users.Add(admin);
        await db.SaveChangesAsync();
        logger.LogInformation("Seeded first admin account.");
    }
}
