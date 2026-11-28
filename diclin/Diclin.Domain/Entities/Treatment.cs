using Diclin.Domain.Common;
using System.ComponentModel.DataAnnotations;

namespace Diclin.Domain.Entities;

/// <summary>
/// Visit / medical record written by the dentist: diagnosis and medical notes.
/// Used by: Dentist (creates/edits), Secretary and Patient (read).
/// Used for: Patient history. Services provided in the visit become the lines of its PatientInvoice.
/// </summary>
public class Treatment : BaseEntity
{
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    public int DentistId { get; set; }
    public Dentist Dentist { get; set; } = null!;

    /// <summary>Appointment of this visit (optional for walk-in emergencies).</summary>
    public int? AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }

    /// <summary>Set when the visit is part of a treatment plan.</summary>
    public int? TreatmentPlanId { get; set; }
    public TreatmentPlan? TreatmentPlan { get; set; }

    public DateTime VisitDate { get; set; } = DateTime.UtcNow;

    [MaxLength(500)]
    public string? Diagnosis { get; set; }

    [MaxLength(2000)]
    public string? MedicalNotes { get; set; }

    public PatientInvoice? Invoice { get; set; }
}
