using System.ComponentModel.DataAnnotations;
using Diclin.Application.Common.Paging;
using Diclin.Domain.Enums;

namespace Diclin.Application.DTOs;

// ---------- Treatment (Visit / Medical record) ----------

/// <summary>
/// Read model of a visit record with plan title and invoice total.
/// Used by: Dentist, Secretary; Patient for own visits.
/// Used for: Visit history in the patient file.
/// </summary>
public class TreatmentDto
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public int DentistId { get; set; }
    public string DentistName { get; set; } = string.Empty;
    public int? AppointmentId { get; set; }
    public int? TreatmentPlanId { get; set; }
    public string? TreatmentPlanTitle { get; set; }
    public DateTime VisitDate { get; set; }
    public string? Diagnosis { get; set; }
    public string? MedicalNotes { get; set; }
    public int? InvoiceId { get; set; }
    public decimal? InvoiceTotal { get; set; }

    /// <summary>
    /// Services done in this visit (the lines of its invoice). Empty when nothing was billed.
    /// Filled only on the single-visit page (GET /treatments/{id}); lists leave it empty and show InvoiceTotal.
    /// </summary>
    public List<PatientInvoiceItemDto> Services { get; set; } = new();
}

/// <summary>
/// Filters + paging for the visits list. All filters are optional.
/// Used by: Dentist, Secretary (GET /api/v1/treatments).
/// Used for: Visit history of a patient, of a dentist, or of a date range.
/// </summary>
public class TreatmentSearchDto : PagingParams
{
    public int? PatientId { get; set; }
    public int? DentistId { get; set; }
    public int? TreatmentPlanId { get; set; }

    /// <summary>First visit day to include (clinic local date).</summary>
    public DateOnly? FromDate { get; set; }

    /// <summary>Last visit day to include (clinic local date).</summary>
    public DateOnly? ToDate { get; set; }
}

/// <summary>
/// Records a visit: diagnosis, notes and the services provided (become invoice lines).
/// Used by: Dentist.
/// Used for: Dentist area → Visit → Record.
/// </summary>
public class CreateTreatmentDto
{
    [Required]
    public int PatientId { get; set; }

    public int? AppointmentId { get; set; }

    public int? TreatmentPlanId { get; set; }

    [MaxLength(500)]
    public string? Diagnosis { get; set; }

    [MaxLength(2000)]
    public string? MedicalNotes { get; set; }

    /// <summary>Services provided in this visit (each service is its own line with a tooth number).</summary>
    public List<CreatePatientInvoiceItemDto> Services { get; set; } = new();
}

/// <summary>
/// Edits diagnosis, notes or plan link of a visit.
/// Used by: Dentist.
/// Used for: Dentist area → Visit → Edit.
/// </summary>
public class UpdateTreatmentDto
{
    [MaxLength(500)]
    public string? Diagnosis { get; set; }

    [MaxLength(2000)]
    public string? MedicalNotes { get; set; }

    public int? TreatmentPlanId { get; set; }
}

// ---------- Treatment Plan ----------

/// <summary>
/// Filters + paging for the treatment plans list. All filters are optional.
/// Used by: Dentist, Secretary (GET /api/v1/treatment-plans).
/// Used for: Open plans of a patient, plans of a dentist, plans by status.
/// </summary>
public class TreatmentPlanSearchDto : PagingParams
{
    public int? PatientId { get; set; }
    public int? DentistId { get; set; }
    public TreatmentPlanStatus? Status { get; set; }
}

/// <summary>
/// Read model of a treatment plan with patient, dentist and service names.
/// Used by: Dentist, Secretary; Patient for own plans.
/// Used for: Plans list in the patient file.
/// </summary>
public class TreatmentPlanDto
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public string PatientName { get; set; } = string.Empty;
    public int DentistId { get; set; }
    public string DentistName { get; set; } = string.Empty;
    public int? ServiceId { get; set; }
    public string? ServiceName { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal EstimatedCost { get; set; }
    public TreatmentPlanStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

/// <summary>
/// Creates a treatment plan with title, service and estimated cost.
/// Used by: Dentist.
/// Used for: Dentist area → Patient file → New plan.
/// </summary>
public class CreateTreatmentPlanDto
{
    [Required]
    public int PatientId { get; set; }

    public int? ServiceId { get; set; }

    [Required, MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string? Description { get; set; }

    [Range(0, 1_000_000)]
    public decimal EstimatedCost { get; set; }
}

/// <summary>
/// Edits a treatment plan and changes its status.
/// Used by: Dentist.
/// Used for: Dentist area → Plan → Edit.
/// </summary>
public class UpdateTreatmentPlanDto
{
    public int? ServiceId { get; set; }

    [Required, MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string? Description { get; set; }

    [Range(0, 1_000_000)]
    public decimal EstimatedCost { get; set; }

    public TreatmentPlanStatus Status { get; set; }
}
