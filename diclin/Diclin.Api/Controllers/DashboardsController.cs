using Diclin.Api.Security;
using Diclin.Application.DTOs;
using Diclin.Application.Services.Dashboards;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Dashboards: numbers of the clinic and of each dentist for today, this week (from Saturday), this month or a range.
/// Base URL: /api/v1/dashboards
///
/// Endpoints:
///   GET /clinic?period=Daily|Weekly|Monthly  or ?fromDate=&amp;toDate=   (Admin, Secretary, head dentist)
///        now (queue, rooms), appointments, pending requests, new patients, patients due for the check-up recall,
///        invoices to review, low stock, purchase orders, TODAY's cash box, work per dentist.
///        Full money of the period (payments by method, refunds, billed, debts, income per dentist): ADMIN ONLY.
///   GET /dentist?period=...&amp;dentistId=                                (Dentist; head dentist / Admin: any dentist)
///        today's appointments, queue and room, appointments and visits of the period, open plans,
///        invoices to review, own billed amount.
///
/// Empty period = today. A custom range is at most one year.
/// This controller only receives requests and returns responses; all rules are in DashboardService.
/// </summary>
// ───── Value reference ─────
// dashboardFilter    = period or custom range (+ dentistId for the dentist dashboard) from the query string
// clinicDashboard    = final clinic numbers returned to the client
// dentistDashboard   = final dentist numbers returned to the client
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/dashboards")]
[Produces("application/json")]
public class DashboardsController(IDashboardService dashboardService) : ControllerBase
{
    /// <summary>Clinic dashboard.</summary>
    [HttpGet("clinic")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<ClinicDashboardDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ClinicDashboardDto>> GetClinic([FromQuery] DashboardFilterDto dashboardFilter, CancellationToken cancellationToken)
    {
        var clinicDashboard = await dashboardService.GetClinicAsync(dashboardFilter, cancellationToken);
        return Ok(clinicDashboard);
    }

    /// <summary>Dentist dashboard.</summary>
    [HttpGet("dentist")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<DentistDashboardDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<DentistDashboardDto>> GetDentist([FromQuery] DashboardFilterDto dashboardFilter, CancellationToken cancellationToken)
    {
        var dentistDashboard = await dashboardService.GetDentistAsync(dashboardFilter, cancellationToken);
        return Ok(dentistDashboard);
    }
}
