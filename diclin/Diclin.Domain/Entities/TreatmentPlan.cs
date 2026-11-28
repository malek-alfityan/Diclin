using Diclin.Domain.Common;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Diclin.Domain.Enums;

namespace Diclin.Domain.Entities;

/// <summary>
/// Proposed treatment for a patient with estimated cost and status (spec section 6).
/// Used by: Dentist (creates/updates), Patient and Secretary (read).
/// Used for: Tracking planned work such as a root canal across one or more visits (Treatment.TreatmentPlanId).
/// </summary>
public class TreatmentPlan : BaseEntity
{
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    public int DentistId { get; set; }
    public Dentist Dentist { get; set; } = null!;

    /// <summary>Proposed service (e.g. Root Canal).</summary>
    public int? ServiceId { get; set; }
    public Service? Service { get; set; }

    [Required, MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string? Description { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal EstimatedCost { get; set; }

    public TreatmentPlanStatus Status { get; set; } = TreatmentPlanStatus.Planned;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }

    public ICollection<Treatment> Treatments { get; set; } = new List<Treatment>();
}
