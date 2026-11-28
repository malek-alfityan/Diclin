using Diclin.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using IClinicPasswordHasher = Diclin.Application.Interfaces.Security.IPasswordHasher;

namespace Diclin.Infrastructure.Security;

/// <summary>
/// Password hashing with ASP.NET Core Identity's PasswordHasher (PBKDF2, random salt) — the same algorithm DbSeeder uses.
/// Used by: AuthService (login, change password); later user management.
/// Used for: Storing and checking passwords without ever keeping them in plain text.
/// </summary>
public class PasswordHasherService : IClinicPasswordHasher
{
    private readonly PasswordHasher<User> _identityHasher = new();

    public string HashPassword(User user, string password)
        => _identityHasher.HashPassword(user, password);

    public bool VerifyPassword(User user, string passwordHash, string password)
        => _identityHasher.VerifyHashedPassword(user, passwordHash, password) != PasswordVerificationResult.Failed;
}
