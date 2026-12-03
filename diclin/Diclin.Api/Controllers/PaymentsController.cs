using Diclin.Api.Security;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Services.Billing;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Payment history (cash book). Payments are RECORDED on an invoice: POST /api/v1/invoices/{invoiceId}/payments.
/// Base URL: /api/v1/payments
///
/// Endpoints:
///   GET /       (Staff)             paged payments; ?patientId=&amp;paymentMethod=Cash|Card|BankTransfer&amp;recordedByUserId=
///                                   &amp;fromDate=&amp;toDate=&amp;pageNumber=&amp;pageSize=&amp;sortBy=&amp;sortDescending=  (newest first)
///                                   Secretary, Admin, head dentist: all payments. A regular dentist: payments on own invoices only.
///   GET /mine   (Patient)           own and dependents' payments, paged
///
/// Each row shows amount, method, time, invoice number and who recorded it. Refunds appear as negative amounts.
/// sortBy accepts: paidAt (default, newest first), amount.
/// This controller only receives requests and returns responses; all rules are in BillingService.
/// </summary>
// ───── Value reference ─────
// paymentSearch   = patient, method, recorded by, dates, page and sort from the query string
// paging          = page and sort for the patient's own list
// pagedPayments   = final page of payments returned to the client
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/payments")]
[Produces("application/json")]
public class PaymentsController(IBillingService billingService) : ControllerBase
{
    /// <summary>Paged payment history.</summary>
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<PagedResult<PatientPaymentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PatientPaymentDto>>> Search([FromQuery] PaymentSearchDto paymentSearch, CancellationToken cancellationToken)
    {
        var pagedPayments = await billingService.SearchPaymentsAsync(paymentSearch, cancellationToken);
        return Ok(pagedPayments);
    }

    /// <summary>The signed-in patient's payments (and dependents').</summary>
    [HttpGet("mine")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<PagedResult<PatientPaymentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PatientPaymentDto>>> GetMine([FromQuery] PagingParams paging, CancellationToken cancellationToken)
    {
        var pagedPayments = await billingService.SearchMyPaymentsAsync(paging, cancellationToken);
        return Ok(pagedPayments);
    }
}
