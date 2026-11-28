using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Diclin.Domain.Common;
using Diclin.Domain.Enums;

namespace Diclin.Domain.Entities;

/// <summary>
/// Patient medical profile linked 1:1 to a User. Name/phone/login live in User; this table holds medical and family data.
/// Used by: Secretary (creates/edits, links guardian, changes notification phone), Dentist (opens file), Patient (views own data).
/// Used for: Appointments, visits, plans, invoices, queue tickets and SMS reminders. Minors link to a guardian via GuardianId.
/// </summary>
public class Patient : BaseEntity
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public DateOnly DateOfBirth { get; set; }

    public Gender Gender { get; set; }

    /// <summary>
    /// Phone number that receives SMS reminders. Separate from the login phone (User.PhoneNumber),
    /// so the secretary can redirect notifications without changing how the patient signs in.
    /// Auto-filled on creation: adult → own login phone; minor → guardian's notification phone.
    /// </summary>
    [Required, MaxLength(ValidationRules.PhoneMaxLength)]
    public string NotificationPhoneNumber { get; set; } = string.Empty;

    /// <summary>
    /// True when the secretary set NotificationPhoneNumber by hand.
    /// When a guardian's notification phone changes, it is copied to their minor dependents
    /// automatically, except to those where this flag is true.
    /// </summary>
    public bool HasCustomNotificationPhone { get; set; }

    /// <summary>General medical notes: allergies, chronic conditions...</summary>
    [MaxLength(1000)]
    public string? MedicalHistory { get; set; }

    public int? GuardianId { get; set; }
    public Patient? Guardian { get; set; }
    public ICollection<Patient> Dependents { get; set; } = new List<Patient>();

    // ---------- Archive ----------
    // Patients are never deleted (medical and financial history must be kept).
    // Archived patients are hidden from the normal list/search, cannot sign in, and can be restored.

    /// <summary>True = moved to the archive. Indexed: normal lists only read active patients.</summary>
    public bool IsArchived { get; set; }

    public DateTime? ArchivedAt { get; set; }

    /// <summary>Staff member who archived the patient.</summary>
    public int? ArchivedByUserId { get; set; }
    public User? ArchivedByUser { get; set; }

    [MaxLength(300)]
    public string? ArchiveReason { get; set; }

    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
    public ICollection<Treatment> Treatments { get; set; } = new List<Treatment>();
    public ICollection<TreatmentPlan> TreatmentPlans { get; set; } = new List<TreatmentPlan>();
    public ICollection<PatientInvoice> Invoices { get; set; } = new List<PatientInvoice>();
    public ICollection<PatientPayment> Payments { get; set; } = new List<PatientPayment>();
    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
    public ICollection<QueueTicket> QueueTickets { get; set; } = new List<QueueTicket>();

    [NotMapped]
    public int Age
    {
        get
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var age = today.Year - DateOfBirth.Year;
            if (DateOfBirth > today.AddYears(-age)) age--;
            return age;
        }
    }

    [NotMapped]
    public bool IsMinor => Age < 18;
}
