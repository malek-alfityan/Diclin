namespace Diclin.Domain.Common;

/// <summary>
/// Base class of every database entity: holds the primary key.
/// Used by: All classes in Diclin.Domain.Entities.
/// Used for: Letting the generic repository work with any entity (GetByIdAsync, default sort by Id).
/// Not a table itself: EF maps Id into each entity's own table, so the schema is unchanged.
/// </summary>
public abstract class BaseEntity
{
    public int Id { get; set; }
}
