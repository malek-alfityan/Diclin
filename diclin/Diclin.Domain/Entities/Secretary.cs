using Diclin.Domain.Common;
namespace Diclin.Domain.Entities;

/// <summary>
/// Secretary profile linked 1:1 to a User with Role = Secretary.
/// Used by: Admin (creates/edits).
/// Used for: Identifying secretary accounts; daily clinic operations run under this role.
/// </summary>
public class Secretary : BaseEntity
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public DateOnly? HireDate { get; set; }
}
