using Diclin.Domain.Common;
using System.ComponentModel.DataAnnotations;
using Diclin.Domain.Enums;

namespace Diclin.Domain.Entities;

/// <summary>
/// A treatment room and its live state: Available / Occupied / Sterilizing (spec section 13).
/// Used by: Secretary and Dentist (update state), Patient (sees if the room is ready).
/// Used for: Calling tickets to rooms and showing room state on the waiting screen.
/// </summary>
public class DentalRoom : BaseEntity
{
    [Required, MaxLength(50)]
    public string Name { get; set; } = string.Empty;

    public RoomStatus Status { get; set; } = RoomStatus.Available;

    /// <summary>Dentist currently working in the room.</summary>
    public int? CurrentDentistId { get; set; }
    public Dentist? CurrentDentist { get; set; }

    public DateTime StatusChangedAt { get; set; } = DateTime.UtcNow;

    public bool IsActive { get; set; } = true;

    public ICollection<QueueTicket> QueueTickets { get; set; } = new List<QueueTicket>();
}
