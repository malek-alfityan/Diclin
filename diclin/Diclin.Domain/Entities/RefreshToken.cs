using System.ComponentModel.DataAnnotations;
using Diclin.Domain.Common;

namespace Diclin.Domain.Entities;

/// <summary>
/// Long-lived sign-in token used to get a new short-lived JWT access token without typing the password again.
/// Lifetime: 1 hour. Every refresh revokes the old token and issues a new one (rotation),
/// so an active user stays signed in, and an idle user is signed out after 1 hour.
/// Used by: Auth service (login, refresh, logout).
/// Used for: Keeping users signed in safely and being able to sign them out (revoke) at any time.
/// Only a SHA-256 hash of the token is stored, never the token itself.
/// </summary>
public class RefreshToken : BaseEntity
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>SHA-256 hash (Base64) of the token the client holds. Unique.</summary>
    [Required, MaxLength(100)]
    public string TokenHash { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime ExpiresAt { get; set; }

    /// <summary>Set on logout, on password change, or when the token is replaced by a refresh.</summary>
    public DateTime? RevokedAt { get; set; }

    /// <summary>Hash of the token that replaced this one (helps detect a stolen, reused token).</summary>
    [MaxLength(100)]
    public string? ReplacedByTokenHash { get; set; }

    public bool IsExpired => DateTime.UtcNow >= ExpiresAt;
    public bool IsActive => RevokedAt == null && !IsExpired;
}
