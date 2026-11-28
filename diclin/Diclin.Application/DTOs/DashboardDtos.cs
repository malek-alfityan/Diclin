namespace Diclin.Application.DTOs;

/// <summary>
/// Time range for dashboard statistics.
/// Used by: Dentist, Secretary, Admin.
/// Used for: Dashboard filters: Daily / Weekly / Monthly.
/// </summary>
public enum DashboardPeriod
{
    Daily = 1,
    Weekly = 2,
    Monthly = 3
}

/// <summary>
/// Dentist dashboard data (spec section 5): today's and upcoming appointments and counts.
/// Used by: Dentist.
/// Used for: Dentist area → Home.
/// </summary>
public class DentistDashboardDto
{
    public DashboardPeriod Period { get; set; }
    public List<AppointmentDto> TodayAppointments { get; set; } = new();
    public List<AppointmentDto> UpcomingAppointments { get; set; } = new();
    public int TotalPatients { get; set; }
    public int CompletedAppointments { get; set; }
    public int CancelledAppointments { get; set; }
    public int WaitingPatients { get; set; }
}

/// <summary>
/// Clinic-wide dashboard: appointments, pending requests, queue, rooms, low stock, revenue.
/// Used by: Secretary, Admin.
/// Used for: Secretary and Admin area → Home.
/// </summary>
public class ClinicDashboardDto
{
    public DashboardPeriod Period { get; set; }
    public int TodayAppointments { get; set; }
    public int PendingRequests { get; set; }
    public int WaitingPatients { get; set; }
    public int AvailableRooms { get; set; }
    public int LowStockItems { get; set; }
    public decimal TotalRevenue { get; set; }
    public decimal UnpaidAmount { get; set; }
}
