using Diclin.Domain.Enums;

namespace Diclin.Application.DTOs;

/// <summary>
/// Time range for dashboard statistics.
/// Used by: Dentist, Secretary, Admin.
/// Used for: Dashboard filters: Daily / Weekly (from Saturday) / Monthly.
/// </summary>
public enum DashboardPeriod
{
    Daily = 1,
    Weekly = 2,
    Monthly = 3
}

/// <summary>
/// Which days a dashboard covers: a period (today, this week, this month) or a custom range (at most one year).
/// Used by: Dashboard endpoints (?period= or ?fromDate=&amp;toDate=, optional ?dentistId=).
/// Used for: DashboardService. Empty = today.
/// </summary>
public class DashboardFilterDto
{
    public DashboardPeriod? Period { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }

    /// <summary>Dentist dashboard only: which dentist (head dentist / admin). Empty = the signed-in dentist.</summary>
    public int? DentistId { get; set; }
}

// ---------- Clinic dashboard ----------

/// <summary>
/// Clinic dashboard. Everyone allowed sees the operational numbers and today's cash box;
/// Money (full income, debts, income per dentist) is filled for the ADMIN only.
/// Used by: Admin (everything), Secretary and head dentist (no full money).
/// Used for: GET /api/v1/dashboards/clinic.
/// </summary>
public class ClinicDashboardDto
{
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }

    public ClinicNowDto Now { get; set; } = new();
    public AppointmentCountsDto Appointments { get; set; } = new();

    /// <summary>Booking requests still waiting for approval (all future dates, not only this period).</summary>
    public int PendingRequests { get; set; }

    public int NewPatients { get; set; }

    /// <summary>Patients the check-up recall button would reach now (no visit for 6 months).</summary>
    public int DueForCheckupRecall { get; set; }

    /// <summary>Reception invoices waiting for a dentist's review.</summary>
    public int InvoicesWaitingReview { get; set; }

    public int LowStockItems { get; set; }
    public int PurchaseOrdersWaitingApproval { get; set; }
    public int PurchaseOrdersWaitingDelivery { get; set; }

    /// <summary>Money taken TODAY at the clinic (every role of this dashboard sees it).</summary>
    public CashBoxDto TodayCashBox { get; set; } = new();

    /// <summary>Full money of the period. Null unless the caller is the admin or the head dentist.</summary>
    public ClinicMoneyDto? Money { get; set; }

    /// <summary>Work of each dentist in the period (BilledAmount only for the admin and the head dentist).</summary>
    public List<DentistPerformanceDto> Dentists { get; set; } = new();
}

/// <summary>Live state of the clinic right now. Used inside ClinicDashboardDto.</summary>
public class ClinicNowDto
{
    public int WaitingPatients { get; set; }
    public int ArrivalsToConfirm { get; set; }
    public int PatientsInRooms { get; set; }
    public int RoomsAvailable { get; set; }
    public int RoomsOccupied { get; set; }
    public int RoomsSterilizing { get; set; }
}

/// <summary>Appointment numbers of the period. Used inside the clinic and dentist dashboards.</summary>
public class AppointmentCountsDto
{
    public int Total { get; set; }
    public int Approved { get; set; }
    public int Completed { get; set; }
    public int Cancelled { get; set; }
    public int Rejected { get; set; }
}

/// <summary>Payments received in a time range, split by payment method; refunds are counted separately.</summary>
public class CashBoxDto
{
    public decimal Collected { get; set; }
    public decimal Refunded { get; set; }

    /// <summary>Collected − refunded.</summary>
    public decimal Net { get; set; }
    public int PaymentCount { get; set; }
    public List<CashByMethodDto> ByMethod { get; set; } = new();
}

/// <summary>Net amount received with one payment method. Used inside CashBoxDto.</summary>
public class CashByMethodDto
{
    public PaymentMethod PaymentMethod { get; set; }
    public decimal Amount { get; set; }
}

/// <summary>Full money of the period (admin and head dentist). Used inside ClinicDashboardDto.</summary>
public class ClinicMoneyDto
{
    /// <summary>Payments of the period (the cash box of the whole period).</summary>
    public CashBoxDto Payments { get; set; } = new();

    /// <summary>Total of the invoices issued in the period.</summary>
    public decimal Billed { get; set; }

    /// <summary>Everything still owed by patients today (all unpaid invoices, any date).</summary>
    public decimal Outstanding { get; set; }
}

/// <summary>One dentist's work in the period. Used inside ClinicDashboardDto.</summary>
public class DentistPerformanceDto
{
    public int DentistId { get; set; }
    public string DentistName { get; set; } = string.Empty;
    public int CompletedAppointments { get; set; }
    public int Visits { get; set; }

    /// <summary>Total of this dentist's invoices in the period. Null unless the caller is the admin or the head dentist.</summary>
    public decimal? BilledAmount { get; set; }
}

// ---------- Dentist dashboard ----------

/// <summary>
/// A dentist's own dashboard: today's work, the period's numbers, open work and the money of own invoices.
/// Used by: Dentist (own), head dentist and admin (any dentist with ?dentistId=).
/// Used for: GET /api/v1/dashboards/dentist (Dentist area → Home).
/// </summary>
public class DentistDashboardDto
{
    public int DentistId { get; set; }
    public string DentistName { get; set; } = string.Empty;
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }

    /// <summary>Today's appointments of the dentist, first to last (Pending, Approved and Completed).</summary>
    public List<AppointmentDto> TodayAppointments { get; set; } = new();
    public int WaitingInQueue { get; set; }

    /// <summary>Patient in the dentist's room now (Called / InService), if any.</summary>
    public string? PatientInRoom { get; set; }

    public AppointmentCountsDto Appointments { get; set; } = new();
    public int Visits { get; set; }

    /// <summary>Different patients seen (visits) in the period.</summary>
    public int DistinctPatients { get; set; }

    public int OpenTreatmentPlans { get; set; }
    public int InvoicesToReview { get; set; }

    /// <summary>Total of the dentist's invoices in the period (the dentist's own income).</summary>
    public decimal BilledAmount { get; set; }

    /// <summary>Money received in the period on the dentist's invoices (payments − refunds), whatever the invoice date.</summary>
    public decimal CollectedAmount { get; set; }

    /// <summary>Still owed today on the dentist's invoices (any date).</summary>
    public decimal OutstandingAmount { get; set; }
}
