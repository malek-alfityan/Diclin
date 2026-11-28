using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Diclin.Domain.Common;
using Diclin.Domain.Enums;

namespace Diclin.Domain.Entities;

/// <summary>
/// Login account and personal data (first/middle/last name, phone, email) for every person in the system.
/// Used by: All roles: Admin, Dentist, Secretary, Patient.
/// Used for: Sign-in (PhoneNumber + PasswordHash), role checks, showing names. Dentist/Secretary/Patient profiles point to it via UserId.
/// </summary>
public class User : BaseEntity
{
    [Required, MaxLength(ValidationRules.NamePartMaxLength)]
    public string FirstName { get; set; } = string.Empty;

    [MaxLength(ValidationRules.NamePartMaxLength)]
    public string? MiddleName { get; set; }

    [Required, MaxLength(ValidationRules.NamePartMaxLength)]
    public string LastName { get; set; } = string.Empty;

    /// <summary>Login identifier. Unique (unique index in the DbContext).</summary>
    [MaxLength(ValidationRules.PhoneMaxLength)]
    public string? PhoneNumber { get; set; }

    [MaxLength(256)]
    public string? PasswordHash { get; set; }

    [MaxLength(ValidationRules.EmailMaxLength), EmailAddress]
    public string? Email { get; set; }

    public UserRole Role { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Profile linked to this account (exactly one, depending on Role)
    public Dentist? Dentist { get; set; }
    public Secretary? Secretary { get; set; }
    public Patient? Patient { get; set; }

    // Active and past sign-in sessions
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();

    [NotMapped]
    public string FullName => string.Join(" ",
        new[] { FirstName, MiddleName, LastName }.Where(p => !string.IsNullOrWhiteSpace(p)));

    [NotMapped]
    public bool CanLogin => IsActive && PhoneNumber != null && PasswordHash != null;
}
