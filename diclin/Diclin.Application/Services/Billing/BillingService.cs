using System.Linq.Expressions;
using AutoMapper;
using Diclin.Application.Common.Exceptions;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Diclin.Application.Services.Billing;

/// <summary>
/// Patient invoices and payments.
/// Used by: InvoicesController and PaymentsController through IBillingService.
/// Rules:
///   - Invoices are created only by recording a visit (TreatmentService). They are never deleted.
///   - Reading: staff read every invoice; a patient reads own invoices and the invoices of dependents.
///   - Payments (Secretary/Admin): amount &gt; 0 and at most the remaining amount (no overpaying). Each payment is one
///     PatientPayment row with method, time and who recorded it; it is linked to the invoice AND the patient file.
///   - Payments are never edited or deleted. A refund or a payment typed by mistake is fixed by the admin with a refund:
///     a NEGATIVE payment row with a required reason, at most the amount paid so far.
///   - Lines can be corrected by the dentist of the visit or the admin: add a line, or remove one.
///     The total can never drop below what is already paid (refund first), and an invoice keeps at least one line.
///   - After every change the invoice is recalculated from its rows:
///       TotalAmount = sum of line prices, PaidAmount = sum of payments (refunds are negative),
///       PaymentStatus = Unpaid (paid 0) | PartiallyPaid | Paid (paid = total); PaidAt = moment it became fully paid.
///   - Archived patients: their invoices stay readable and payable (old debts can still be collected).
/// </summary>
// ───── Value reference ─────
// invoiceSearch    = filters + paging for the invoices list (patient, status, balance, dates, search text)
// paymentSearch    = filters + paging for the payments list (patient, method, recorded by, dates)
// invoiceFilter    = final WHERE condition for invoices
// paymentFilter    = final WHERE condition for payments
// savedInvoice     = the invoice row after saving (returned to the client as PatientInvoiceDto)
// newPayment       = the payment (or negative refund) row being added
// remainingAmount  = money still owed on the invoice before this payment
public class BillingService(
    IInvoiceRepository invoiceRepository,
    IGenericRepository<PatientPayment> paymentRepository,
    IGenericRepository<PatientInvoiceItem> invoiceItemRepository,
    IGenericRepository<Service> serviceRepository,
    IPatientRepository patientRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IMapper mapper,
    ILogger<BillingService> logger) : IBillingService
{
    /// <summary>Sort keys for invoices (?sortBy=). Default: newest invoice first.</summary>
    private static readonly Dictionary<string, Expression<Func<PatientInvoice, object>>> InvoiceSorts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["issueDate"] = i => i.IssueDate,
        ["totalAmount"] = i => i.TotalAmount,
        ["remainingAmount"] = i => i.TotalAmount - i.PaidAmount,
        ["patientName"] = i => i.Patient.User.FirstName
    };

    /// <summary>Sort keys for payments (?sortBy=). Default: newest payment first.</summary>
    private static readonly Dictionary<string, Expression<Func<PatientPayment, object>>> PaymentSorts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["paidAt"] = p => p.PaidAt,
        ["amount"] = p => p.Amount
    };

    // ---------- Invoices: read ----------

    public Task<PagedResult<PatientInvoiceSummaryDto>> SearchInvoicesAsync(InvoiceSearchDto invoiceSearch, CancellationToken cancellationToken = default)
    {
        Expression<Func<PatientInvoice, bool>> invoiceFilter = i => true;

        if (invoiceSearch.PatientId is not null)
            invoiceFilter = invoiceFilter.And(i => i.PatientId == invoiceSearch.PatientId);
        if (invoiceSearch.PaymentStatus is not null)
            invoiceFilter = invoiceFilter.And(i => i.PaymentStatus == invoiceSearch.PaymentStatus);
        if (invoiceSearch.HasBalance is true)
            invoiceFilter = invoiceFilter.And(i => i.PaidAmount < i.TotalAmount);
        if (invoiceSearch.HasBalance is false)
            invoiceFilter = invoiceFilter.And(i => i.PaidAmount >= i.TotalAmount);

        var issueRange = LocalDateRange.FromLocalDays(invoiceSearch.FromDate, invoiceSearch.ToDate);
        if (issueRange.FromUtc is { } fromUtc)
            invoiceFilter = invoiceFilter.And(i => i.IssueDate >= fromUtc);
        if (issueRange.BeforeUtc is { } beforeUtc)
            invoiceFilter = invoiceFilter.And(i => i.IssueDate < beforeUtc);

        var searchWords = (invoiceSearch.SearchTerm ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5);
        foreach (var searchWord in searchWords)
            invoiceFilter = invoiceFilter.And(i =>
                i.InvoiceNumber.Contains(searchWord)
                || i.Patient.User.FirstName.Contains(searchWord)
                || (i.Patient.User.MiddleName != null && i.Patient.User.MiddleName.Contains(searchWord))
                || i.Patient.User.LastName.Contains(searchWord));

        return SearchInvoicesCoreAsync(invoiceFilter, invoiceSearch, cancellationToken);
    }

    public Task<PagedResult<PatientInvoiceSummaryDto>> SearchMyInvoicesAsync(PagingParams paging, CancellationToken cancellationToken = default)
    {
        var myPatientId = currentUser.PatientId ?? throw new ForbiddenException("Only patients have their own invoices list.");
        return SearchInvoicesCoreAsync(i => i.PatientId == myPatientId || i.Patient.GuardianId == myPatientId, paging, cancellationToken);
    }

    public async Task<PatientInvoiceDto> GetInvoiceAsync(int invoiceId, CancellationToken cancellationToken = default)
    {
        var savedInvoice = await invoiceRepository.GetDetailsAsync(invoiceId, forUpdate: false, cancellationToken)
            ?? throw new NotFoundException("Invoice", invoiceId);
        EnsurePatientMaySee(savedInvoice.Patient, "You can only view your own invoices or the invoices of a dependent.");
        return mapper.Map<PatientInvoiceDto>(savedInvoice);
    }

    public async Task<PatientBalanceDto> GetBalanceAsync(int? patientId, CancellationToken cancellationToken = default)
    {
        if (currentUser.Role == UserRole.Patient)
            patientId ??= currentUser.PatientId;
        if (patientId is null)
            throw new ValidationException("PatientId", "Choose the patient.");

        var patient = await patientRepository.GetByIdAsync(patientId.Value, cancellationToken)
            ?? throw new NotFoundException(nameof(Patient), patientId.Value);
        EnsurePatientMaySee(patient, "You can only view your own balance or the balance of a dependent.");

        return await invoiceRepository.GetPatientBalanceAsync(patient.Id, cancellationToken);
    }

    // ---------- Payments ----------

    public async Task<PatientInvoiceDto> RecordPaymentAsync(int invoiceId, RecordPaymentDto recordPaymentDto, CancellationToken cancellationToken = default)
    {
        var savedInvoice = await LoadForUpdateAsync(invoiceId, cancellationToken);

        var remainingAmount = savedInvoice.TotalAmount - savedInvoice.PaidAmount;
        if (remainingAmount <= 0)
            throw new BusinessRuleException("This invoice is already fully paid.");
        if (recordPaymentDto.Amount > remainingAmount)
            throw new BusinessRuleException($"The payment is more than the remaining amount ({remainingAmount:0.00}).");

        var newPayment = mapper.Map<PatientPayment>(recordPaymentDto);
        AddPaymentRow(savedInvoice, newPayment);

        RecalculateInvoice(savedInvoice);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Payment of {Amount} ({PaymentMethod}) on invoice {InvoiceNumber} recorded by user {UserId}; status {PaymentStatus}",
            newPayment.Amount, newPayment.PaymentMethod, savedInvoice.InvoiceNumber, currentUser.UserId, savedInvoice.PaymentStatus);
        return await GetInvoiceAsync(invoiceId, cancellationToken);
    }

    public async Task<PatientInvoiceDto> RecordRefundAsync(int invoiceId, RecordRefundDto recordRefundDto, CancellationToken cancellationToken = default)
    {
        var savedInvoice = await LoadForUpdateAsync(invoiceId, cancellationToken);

        if (recordRefundDto.Amount > savedInvoice.PaidAmount)
            throw new BusinessRuleException($"The refund is more than the amount paid so far ({savedInvoice.PaidAmount:0.00}).");

        var newPayment = mapper.Map<PatientPayment>(recordRefundDto);
        newPayment.Amount = -recordRefundDto.Amount;
        newPayment.Notes = recordRefundDto.Notes.Trim();
        AddPaymentRow(savedInvoice, newPayment);

        RecalculateInvoice(savedInvoice);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogWarning("Refund of {Amount} on invoice {InvoiceNumber} recorded by admin {UserId}: {Reason}",
            recordRefundDto.Amount, savedInvoice.InvoiceNumber, currentUser.UserId, newPayment.Notes);
        return await GetInvoiceAsync(invoiceId, cancellationToken);
    }

    public Task<PagedResult<PatientPaymentDto>> SearchPaymentsAsync(PaymentSearchDto paymentSearch, CancellationToken cancellationToken = default)
    {
        Expression<Func<PatientPayment, bool>> paymentFilter = p => true;

        if (paymentSearch.PatientId is not null)
            paymentFilter = paymentFilter.And(p => p.PatientId == paymentSearch.PatientId);
        if (paymentSearch.PaymentMethod is not null)
            paymentFilter = paymentFilter.And(p => p.PaymentMethod == paymentSearch.PaymentMethod);
        if (paymentSearch.RecordedByUserId is not null)
            paymentFilter = paymentFilter.And(p => p.RecordedByUserId == paymentSearch.RecordedByUserId);

        var paidRange = LocalDateRange.FromLocalDays(paymentSearch.FromDate, paymentSearch.ToDate);
        if (paidRange.FromUtc is { } fromUtc)
            paymentFilter = paymentFilter.And(p => p.PaidAt >= fromUtc);
        if (paidRange.BeforeUtc is { } beforeUtc)
            paymentFilter = paymentFilter.And(p => p.PaidAt < beforeUtc);

        return SearchPaymentsCoreAsync(paymentFilter, paymentSearch, cancellationToken);
    }

    public Task<PagedResult<PatientPaymentDto>> SearchMyPaymentsAsync(PagingParams paging, CancellationToken cancellationToken = default)
    {
        var myPatientId = currentUser.PatientId ?? throw new ForbiddenException("Only patients have their own payments list.");
        return SearchPaymentsCoreAsync(p => p.PatientId == myPatientId || p.Patient.GuardianId == myPatientId, paging, cancellationToken);
    }

    // ---------- Line corrections ----------

    public async Task<PatientInvoiceDto> AddItemAsync(int invoiceId, CreatePatientInvoiceItemDto createItemDto, CancellationToken cancellationToken = default)
    {
        var savedInvoice = await LoadForUpdateAsync(invoiceId, cancellationToken);
        EnsureMayCorrectLines(savedInvoice);

        var chosenService = await serviceRepository.GetByIdAsync(createItemDto.ServiceId, cancellationToken);
        if (chosenService is null || !chosenService.IsActive)
            throw new ValidationException(nameof(createItemDto.ServiceId), $"Service {createItemDto.ServiceId} does not exist or is no longer offered.");

        var newLine = mapper.Map<PatientInvoiceItem>(createItemDto);
        newLine.Price = createItemDto.Price ?? chosenService.Price;
        newLine.ToothNumber = string.IsNullOrWhiteSpace(createItemDto.ToothNumber) ? null : createItemDto.ToothNumber.Trim();
        newLine.Service = chosenService;
        savedInvoice.Items.Add(newLine);

        RecalculateInvoice(savedInvoice);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Line {ServiceId} ({Price}) added to invoice {InvoiceNumber} by user {UserId}",
            newLine.ServiceId, newLine.Price, savedInvoice.InvoiceNumber, currentUser.UserId);
        return await GetInvoiceAsync(invoiceId, cancellationToken);
    }

    public async Task<PatientInvoiceDto> RemoveItemAsync(int invoiceId, int itemId, CancellationToken cancellationToken = default)
    {
        var savedInvoice = await LoadForUpdateAsync(invoiceId, cancellationToken);
        EnsureMayCorrectLines(savedInvoice);

        var removedLine = savedInvoice.Items.FirstOrDefault(item => item.Id == itemId)
            ?? throw new NotFoundException("Invoice line", itemId);
        if (savedInvoice.Items.Count == 1)
            throw new BusinessRuleException("An invoice must keep at least one line.");
        if (savedInvoice.TotalAmount - removedLine.Price < savedInvoice.PaidAmount)
            throw new BusinessRuleException("Removing this line would make the total less than what is already paid. Record a refund first.");

        savedInvoice.Items.Remove(removedLine);
        invoiceItemRepository.Remove(removedLine);

        RecalculateInvoice(savedInvoice);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Line {ItemId} ({Price}) removed from invoice {InvoiceNumber} by user {UserId}",
            itemId, removedLine.Price, savedInvoice.InvoiceNumber, currentUser.UserId);
        return await GetInvoiceAsync(invoiceId, cancellationToken);
    }

    // ---------- Helpers ----------

    private async Task<PagedResult<PatientInvoiceSummaryDto>> SearchInvoicesCoreAsync(
        Expression<Func<PatientInvoice, bool>> invoiceFilter, PagingParams paging, CancellationToken cancellationToken)
    {
        var invoicesQuery = new PagedQuery<PatientInvoice>(paging)
        {
            Filter = invoiceFilter,
            OrderBy = paging.SortBy is null
                ? query => query.OrderByDescending(i => i.IssueDate)
                : InvoiceSorts.ToOrderBy(paging, defaultSort: i => i.IssueDate)
        };
        invoicesQuery.Includes.Add(i => i.Patient.User);

        var pagedInvoices = await invoiceRepository.GetPagedAsync(invoicesQuery, cancellationToken);
        return pagedInvoices.Map(mapper.Map<PatientInvoiceSummaryDto>);
    }

    private async Task<PagedResult<PatientPaymentDto>> SearchPaymentsCoreAsync(
        Expression<Func<PatientPayment, bool>> paymentFilter, PagingParams paging, CancellationToken cancellationToken)
    {
        var paymentsQuery = new PagedQuery<PatientPayment>(paging)
        {
            Filter = paymentFilter,
            OrderBy = paging.SortBy is null
                ? query => query.OrderByDescending(p => p.PaidAt)
                : PaymentSorts.ToOrderBy(paging, defaultSort: p => p.PaidAt)
        };
        paymentsQuery.Includes.Add(p => p.PatientInvoice);
        paymentsQuery.Includes.Add(p => p.RecordedByUser);

        var pagedPayments = await paymentRepository.GetPagedAsync(paymentsQuery, cancellationToken);
        return pagedPayments.Map(mapper.Map<PatientPaymentDto>);
    }

    private async Task<PatientInvoice> LoadForUpdateAsync(int invoiceId, CancellationToken cancellationToken)
        => await invoiceRepository.GetDetailsAsync(invoiceId, forUpdate: true, cancellationToken)
           ?? throw new NotFoundException("Invoice", invoiceId);

    /// <summary>A new payment row: linked to the invoice and the patient file, stamped with the time and who recorded it.</summary>
    private void AddPaymentRow(PatientInvoice savedInvoice, PatientPayment newPayment)
    {
        newPayment.PatientId = savedInvoice.PatientId;
        newPayment.PaidAt = DateTime.UtcNow;
        newPayment.RecordedByUserId = currentUser.UserId ?? throw new UnauthorizedException("Sign in again.");
        newPayment.Notes = string.IsNullOrWhiteSpace(newPayment.Notes) ? null : newPayment.Notes.Trim();
        savedInvoice.Payments.Add(newPayment);
    }

    /// <summary>Totals and status always come from the rows themselves, never from numbers sent by the client.</summary>
    private static void RecalculateInvoice(PatientInvoice savedInvoice)
    {
        savedInvoice.TotalAmount = savedInvoice.Items.Sum(item => item.Price);
        savedInvoice.PaidAmount = savedInvoice.Payments.Sum(payment => payment.Amount);

        var newStatus = savedInvoice.PaidAmount <= 0 ? PaymentStatus.Unpaid
            : savedInvoice.PaidAmount < savedInvoice.TotalAmount ? PaymentStatus.PartiallyPaid
            : PaymentStatus.Paid;

        if (newStatus == PaymentStatus.Paid && savedInvoice.PaymentStatus != PaymentStatus.Paid)
            savedInvoice.PaidAt = DateTime.UtcNow;
        if (newStatus != PaymentStatus.Paid)
            savedInvoice.PaidAt = null;
        savedInvoice.PaymentStatus = newStatus;
    }

    /// <summary>Lines are clinical: only the admin or the dentist who recorded the visit may correct them.</summary>
    private void EnsureMayCorrectLines(PatientInvoice savedInvoice)
    {
        var isVisitDentist = currentUser.DentistId is not null && savedInvoice.Treatment?.DentistId == currentUser.DentistId;
        if (currentUser.Role != UserRole.Admin && !isVisitDentist)
            throw new ForbiddenException("Only the dentist of this visit or the admin can change invoice lines.");
    }

    /// <summary>Staff see every patient; a patient sees self and dependents only.</summary>
    private void EnsurePatientMaySee(Patient patient, string forbiddenMessage)
    {
        if (currentUser.Role == UserRole.Patient
            && patient.Id != currentUser.PatientId
            && patient.GuardianId != currentUser.PatientId)
            throw new ForbiddenException(forbiddenMessage);
    }
}
