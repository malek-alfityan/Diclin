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
/// Patient invoices: lists, invoice page, balance, payments, refunds and line corrections.
/// Base URL: /api/v1/invoices
///
/// Endpoints:
///   GET    /                              (Staff)        paged invoices; ?patientId=&amp;paymentStatus=Unpaid|PartiallyPaid|Paid&amp;hasBalance=
///                                                        &amp;fromDate=&amp;toDate=&amp;searchTerm=&amp;pageNumber=&amp;pageSize=&amp;sortBy=&amp;sortDescending=
///                                                        (a regular dentist: own invoices only)
///   GET    /mine                          (Patient)      own and dependents' invoices, paged
///   GET    /balance?patientId=            (signed in)    billed / paid / remaining of a patient file (patients: empty = self;
///                                                        a regular dentist: counted on own invoices only)
///   GET    /to-review                     (Staff)        reception invoices waiting for the dentist's review (dentist: own)
///   POST   /                              (Secretary, Admin)  reception types today's services (after queue "Done") → 201,
///                                                        PendingReview; the patient may pay at once
///   POST   /{invoiceId}/review            (dentist of the invoice, head dentist, Admin)  confirms a reception invoice
///   GET    /{invoiceId}                   (signed in)    invoice with lines and payment history (patients: own/dependents;
///                                                        a regular dentist: own invoices only, else 403)
///   POST   /{invoiceId}/payments          (Secretary, Admin)  record a payment (full or partial, never more than remaining)
///   POST   /{invoiceId}/refunds           (Admin)        refund / fix a wrong payment (negative payment row, reason required)
///   POST   /{invoiceId}/items             (visit dentist, Admin)  add a forgotten line
///   DELETE /{invoiceId}/items/{itemId}    (visit dentist, Admin)  remove a wrong line (total may not go below paid)
///
/// Invoices are created when a dentist records a visit (POST /api/v1/treatments) or by the reception (POST /, reviewed later
/// by the dentist; the visit then links to it instead of billing twice). They are never deleted.
/// Every change recalculates total, paid, remaining and status from the rows in the database.
/// sortBy accepts: issueDate (default, newest first), totalAmount, remainingAmount, patientName.
/// This controller only receives requests and returns responses; all rules are in BillingService.
/// </summary>
// ───── Value reference ─────
// invoiceId         = id of the invoice from the URL
// itemId            = id of one invoice line from the URL
// patientId         = patient whose balance is requested (optional for patients: self)
// invoiceSearch     = patient, status, balance, dates, search text, page and sort from the query string
// paging            = page and sort for the patient's own list
// pagedInvoices     = final page of invoice summaries returned to the client
// savedInvoice      = final invoice (lines + payments) after the change, returned to the client
// patientBalance    = final billed/paid/remaining summary returned to the client
// recordPaymentDto  = payment form (amount, method, notes)
// recordRefundDto   = refund form (amount, method, required reason)
// createItemDto     = new line (service, optional price, tooth)
// receptionInvoiceDto = reception invoice (patient, dentist, today's appointment, services)
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/invoices")]
[Produces("application/json")]
public class InvoicesController(IBillingService billingService) : ControllerBase
{
    /// <summary>Paged invoices for staff.</summary>
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<PagedResult<PatientInvoiceSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PatientInvoiceSummaryDto>>> Search([FromQuery] InvoiceSearchDto invoiceSearch, CancellationToken cancellationToken)
    {
        var pagedInvoices = await billingService.SearchInvoicesAsync(invoiceSearch, cancellationToken);
        return Ok(pagedInvoices);
    }

    /// <summary>The signed-in patient's invoices (and dependents').</summary>
    [HttpGet("mine")]
    [Authorize(Policy = AuthorizationPolicies.PatientOnly)]
    [ProducesResponseType<PagedResult<PatientInvoiceSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PatientInvoiceSummaryDto>>> GetMine([FromQuery] PagingParams paging, CancellationToken cancellationToken)
    {
        var pagedInvoices = await billingService.SearchMyInvoicesAsync(paging, cancellationToken);
        return Ok(pagedInvoices);
    }

    /// <summary>Money summary of a patient file.</summary>
    [HttpGet("balance")]
    [ProducesResponseType<PatientBalanceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PatientBalanceDto>> GetBalance([FromQuery] int? patientId, CancellationToken cancellationToken)
    {
        var patientBalance = await billingService.GetBalanceAsync(patientId, cancellationToken);
        return Ok(patientBalance);
    }

    /// <summary>Reception invoices waiting for the dentist's review.</summary>
    [HttpGet("to-review")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<PagedResult<PatientInvoiceSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PatientInvoiceSummaryDto>>> GetToReview([FromQuery] PagingParams paging, CancellationToken cancellationToken)
    {
        var pagedInvoices = await billingService.SearchToReviewAsync(paging, cancellationToken);
        return Ok(pagedInvoices);
    }

    /// <summary>Reception types today's services; the dentist reviews them later.</summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<PatientInvoiceDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PatientInvoiceDto>> CreateReceptionInvoice(CreateReceptionInvoiceDto receptionInvoiceDto, CancellationToken cancellationToken)
    {
        var savedInvoice = await billingService.CreateReceptionInvoiceAsync(receptionInvoiceDto, cancellationToken);
        return CreatedAtAction(nameof(Get), new { invoiceId = savedInvoice.Id }, savedInvoice);
    }

    /// <summary>Dentist confirms a reception invoice.</summary>
    [HttpPost("{invoiceId:int}/review")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<PatientInvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PatientInvoiceDto>> Review(int invoiceId, CancellationToken cancellationToken)
    {
        var savedInvoice = await billingService.ReviewAsync(invoiceId, cancellationToken);
        return Ok(savedInvoice);
    }

    /// <summary>One invoice with lines and payments.</summary>
    [HttpGet("{invoiceId:int}")]
    [ProducesResponseType<PatientInvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PatientInvoiceDto>> Get(int invoiceId, CancellationToken cancellationToken)
    {
        var savedInvoice = await billingService.GetInvoiceAsync(invoiceId, cancellationToken);
        return Ok(savedInvoice);
    }

    /// <summary>Records a payment.</summary>
    [HttpPost("{invoiceId:int}/payments")]
    [Authorize(Policy = AuthorizationPolicies.SecretaryOrAdmin)]
    [ProducesResponseType<PatientInvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PatientInvoiceDto>> RecordPayment(int invoiceId, RecordPaymentDto recordPaymentDto, CancellationToken cancellationToken)
    {
        var savedInvoice = await billingService.RecordPaymentAsync(invoiceId, recordPaymentDto, cancellationToken);
        return Ok(savedInvoice);
    }

    /// <summary>Records a refund or corrects a wrong payment (admin).</summary>
    [HttpPost("{invoiceId:int}/refunds")]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [ProducesResponseType<PatientInvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PatientInvoiceDto>> RecordRefund(int invoiceId, RecordRefundDto recordRefundDto, CancellationToken cancellationToken)
    {
        var savedInvoice = await billingService.RecordRefundAsync(invoiceId, recordRefundDto, cancellationToken);
        return Ok(savedInvoice);
    }

    /// <summary>Adds a line (visit dentist or admin).</summary>
    [HttpPost("{invoiceId:int}/items")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<PatientInvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PatientInvoiceDto>> AddItem(int invoiceId, CreatePatientInvoiceItemDto createItemDto, CancellationToken cancellationToken)
    {
        var savedInvoice = await billingService.AddItemAsync(invoiceId, createItemDto, cancellationToken);
        return Ok(savedInvoice);
    }

    /// <summary>Removes a line (visit dentist or admin).</summary>
    [HttpDelete("{invoiceId:int}/items/{itemId:int}")]
    [Authorize(Policy = AuthorizationPolicies.StaffOnly)]
    [ProducesResponseType<PatientInvoiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PatientInvoiceDto>> RemoveItem(int invoiceId, int itemId, CancellationToken cancellationToken)
    {
        var savedInvoice = await billingService.RemoveItemAsync(invoiceId, itemId, cancellationToken);
        return Ok(savedInvoice);
    }
}
