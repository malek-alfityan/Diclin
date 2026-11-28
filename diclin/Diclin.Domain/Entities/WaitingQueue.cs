using Diclin.Domain.Common;
using System.ComponentModel.DataAnnotations;

namespace Diclin.Domain.Entities;

/// <summary>
/// The waiting queue of one day (spec section 11). No ticket numbers: a patient's place is their
/// position among today's checked-in patients of the same dentist ("2 people ahead of you").
/// Used by: Secretary (shows the daily QR code at reception), Patient (scans it to check in), System.
/// Used for: Grouping the day's QueueTickets and holding the day's check-in code.
/// </summary>
public class WaitingQueue : BaseEntity
{
    public DateOnly QueueDate { get; set; }

    /// <summary>
    /// Random code generated each day and shown as a QR code at reception.
    /// Scanning it proves the patient is physically in the clinic; yesterday's code no longer works.
    /// </summary>
    [Required, MaxLength(32)]
    public string CheckInCode { get; set; } = string.Empty;

    public ICollection<QueueTicket> Tickets { get; set; } = new List<QueueTicket>();
}
