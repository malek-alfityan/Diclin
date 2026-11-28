using Diclin.Domain.Common;
using System.ComponentModel.DataAnnotations;

namespace Diclin.Domain.Entities;

/// <summary>
/// Dentist profile linked 1:1 to a User with Role = Dentist.
/// Used by: Admin (creates/edits), Secretary (books appointments), Patient (chooses a dentist).
/// Used for: Owning appointments, visits (Treatment) and treatment plans; dentist dashboard.
/// </summary>
public class Dentist : BaseEntity
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    [MaxLength(100)]
    public string? Specialization { get; set; }

    [MaxLength(50)]
    public string? LicenseNumber { get; set; }

    /// <summary>
    /// Head (responsible) dentist: may view the appointments of all other dentists.
    /// Normal dentists see only their own appointments. Set by the Admin.
    /// </summary>
    public bool IsHeadDentist { get; set; }

    /// <summary>Length of one appointment slot in minutes; used with WorkingHours to build free slots.</summary>
    public int AppointmentSlotMinutes { get; set; } = 30;

    /// <summary>Fixed weekly schedule set by the dentist (one row per working day).</summary>
    public ICollection<DentistWorkingHours> WorkingHours { get; set; } = new List<DentistWorkingHours>();

    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
    public ICollection<Treatment> Treatments { get; set; } = new List<Treatment>();
    public ICollection<TreatmentPlan> TreatmentPlans { get; set; } = new List<TreatmentPlan>();
    public ICollection<QueueTicket> QueueTickets { get; set; } = new List<QueueTicket>();
}
