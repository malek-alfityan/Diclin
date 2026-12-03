using System.Linq.Expressions;
using AutoMapper;
using Diclin.Application.Common.Exceptions;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Application.Services.Appointments;
using Diclin.Application.Services.Billing;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Diclin.Application.Services.Treatments;

/// <summary>
/// Visit (medical record) rules. A "Treatment" row = one visit of one patient to one dentist.
/// Used by: TreatmentsController through ITreatmentService.
/// Rules:
///   - Only a dentist records a visit; the visit is always written under the signed-in dentist.
///   - Reading: every dentist and secretary can read all visits (the medical history must be available to whoever treats
///     the patient); a patient reads own visits and the visits of dependents.
///     Money: a regular dentist does not see the invoice of ANOTHER dentist's visit (InvoiceId, InvoiceTotal and the line
///     prices are empty; the services and teeth stay visible). Head dentist, secretary, admin and patients see it all.
///   - Archived patients: their history can be read, but no new visit can be recorded.
///   - Appointment link (optional; empty = walk-in/emergency): the appointment must be this patient's, this dentist's,
///     Approved or Completed, on or before today, and without a visit yet (one visit per appointment).
///     An Approved appointment becomes Completed automatically and its unsent reminders are removed.
///   - Plan link (optional): the plan must belong to the same patient and must not be Cancelled.
///     A Completed plan still accepts FOLLOW-UP visits (periodic check-ups); its status stays Completed.
///     A Planned plan becomes InProgress when its first visit is recorded.
///   - Services: each line = one active service (+ tooth). Price = catalog price unless the dentist types another one.
///     When at least one service is given, one invoice is created for the visit (Unpaid; total = sum of lines).
///     Lines cannot be changed later from here: invoice corrections belong to the billing module.
///     If the reception already typed today's services for this patient and dentist (queue "Done"), the visit is linked to
///     that invoice instead; sending services as well is refused (422) so nothing is billed twice.
///   - Editing diagnosis, notes or plan link: the dentist who wrote the visit, or a head dentist
///     (so records can still be corrected after a dentist leaves the clinic).
/// </summary>
// ───── Value reference ─────
// treatmentSearch    = filters + paging from the client (patient, dentist, plan, date range, page, sort)
// treatmentFilter    = final WHERE condition built from treatmentSearch
// pagedTreatments    = final page of visits returned to the client
// savedTreatment     = the Treatment row after saving (returned to the client as TreatmentDto)
// visitAppointment   = the appointment this visit is recorded for (null for a walk-in)
// linkedPlan         = the treatment plan the visit belongs to (null when none)
// visitInvoice       = the invoice created from the visit's services (null when no services)
// receptionInvoice   = today's invoice typed by the reception for this patient and dentist (the visit links to it)
// myDentistId        = Dentist id of the signed-in dentist (from the JWT)
public class TreatmentService(
    ITreatmentRepository treatmentRepository,
    ITreatmentPlanRepository treatmentPlanRepository,
    IPatientRepository patientRepository,
    IAppointmentRepository appointmentRepository,
    IGenericRepository<Service> serviceRepository,
    IInvoiceRepository invoiceRepository,
    IInvoiceNumberGenerator invoiceNumberGenerator,
    IGenericRepository<Notification> notificationRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IMapper mapper,
    ILogger<TreatmentService> logger) : ITreatmentService
{
    /// <summary>Sort keys for ?sortBy= (case-insensitive). Default: newest visit first.</summary>
    private static readonly Dictionary<string, Expression<Func<Treatment, object>>> AllowedSorts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["visitDate"] = t => t.VisitDate,
        ["patientName"] = t => t.Patient.User.FirstName,
        ["dentistName"] = t => t.Dentist.User.FirstName
    };

    // ---------- Read ----------

    public Task<PagedResult<TreatmentDto>> SearchAsync(TreatmentSearchDto treatmentSearch, CancellationToken cancellationToken = default)
    {
        Expression<Func<Treatment, bool>> treatmentFilter = t => true;

        if (treatmentSearch.PatientId is not null)
            treatmentFilter = treatmentFilter.And(t => t.PatientId == treatmentSearch.PatientId);
        if (treatmentSearch.DentistId is not null)
            treatmentFilter = treatmentFilter.And(t => t.DentistId == treatmentSearch.DentistId);
        if (treatmentSearch.TreatmentPlanId is not null)
            treatmentFilter = treatmentFilter.And(t => t.TreatmentPlanId == treatmentSearch.TreatmentPlanId);

        treatmentFilter = AddDateRange(treatmentFilter, treatmentSearch.FromDate, treatmentSearch.ToDate);
        return SearchCoreAsync(treatmentFilter, treatmentSearch, cancellationToken);
    }

    public Task<PagedResult<TreatmentDto>> SearchMineAsync(PagingParams paging, CancellationToken cancellationToken = default)
    {
        var myPatientId = currentUser.PatientId ?? throw new ForbiddenException("Only patients have their own visits list.");
        Expression<Func<Treatment, bool>> treatmentFilter = t => t.PatientId == myPatientId || t.Patient.GuardianId == myPatientId;
        return SearchCoreAsync(treatmentFilter, paging, cancellationToken);
    }

    public async Task<TreatmentDto> GetByIdAsync(int treatmentId, CancellationToken cancellationToken = default)
    {
        var savedTreatment = await treatmentRepository.GetDetailsAsync(treatmentId, forUpdate: false, cancellationToken)
            ?? throw new NotFoundException("Visit", treatmentId);

        if (currentUser.Role == UserRole.Patient
            && savedTreatment.PatientId != currentUser.PatientId
            && savedTreatment.Patient.GuardianId != currentUser.PatientId)
            throw new ForbiddenException("You can only view your own visits or the visits of a dependent.");

        return HideOtherDentistsMoney(mapper.Map<TreatmentDto>(savedTreatment));
    }

    // ---------- Record a visit ----------

    public async Task<TreatmentDto> CreateAsync(CreateTreatmentDto createTreatmentDto, CancellationToken cancellationToken = default)
    {
        var myDentistId = currentUser.DentistId ?? throw new ForbiddenException("Only dentists can record visits.");

        var patient = await patientRepository.GetByIdAsync(createTreatmentDto.PatientId, cancellationToken)
            ?? throw new NotFoundException(nameof(Patient), createTreatmentDto.PatientId);
        if (patient.IsArchived)
            throw new BusinessRuleException("This patient is archived. Restore the patient file before recording a visit.");

        var visitAppointment = await LoadVisitAppointmentAsync(createTreatmentDto.AppointmentId, patient.Id, myDentistId, cancellationToken);
        var linkedPlan = await LoadOpenPlanAsync(createTreatmentDto.TreatmentPlanId, patient.Id, cancellationToken);
        var invoiceLines = await BuildInvoiceLinesAsync(createTreatmentDto.Services, cancellationToken);

        var savedTreatment = mapper.Map<Treatment>(createTreatmentDto);
        savedTreatment.DentistId = myDentistId;
        savedTreatment.VisitDate = DateTime.UtcNow;

        if (visitAppointment is not null && visitAppointment.Status == AppointmentStatus.Approved)
        {
            visitAppointment.Status = AppointmentStatus.Completed;
            visitAppointment.UpdatedAt = DateTime.UtcNow;
            RemoveUnsentReminders(visitAppointment);
        }

        if (linkedPlan is not null && linkedPlan.Status == TreatmentPlanStatus.Planned)
            linkedPlan.Status = TreatmentPlanStatus.InProgress;

        // The reception may already have typed today's services (queue "Done"): the visit takes over that invoice
        var receptionInvoice = await invoiceRepository.GetUnlinkedReceptionInvoiceAsync(
            patient.Id, myDentistId, BookingRules.ToUtc(BookingRules.Today, TimeOnly.MinValue), cancellationToken);
        if (receptionInvoice is not null)
        {
            if (invoiceLines.Count > 0)
                throw new BusinessRuleException(
                    $"The reception already entered today's services (invoice {receptionInvoice.InvoiceNumber}). " +
                    "Record the visit without services and review that invoice instead, so nothing is billed twice.");
            savedTreatment.Invoice = receptionInvoice;
        }
        else if (invoiceLines.Count > 0)
        {
            savedTreatment.Invoice = new PatientInvoice
            {
                InvoiceNumber = await invoiceNumberGenerator.NextAsync(cancellationToken),
                PatientId = patient.Id,
                DentistId = myDentistId,
                AppointmentId = visitAppointment?.Id,
                CreatedByUserId = currentUser.UserId,
                ReviewStatus = InvoiceReviewStatus.NotRequired,
                IssueDate = DateTime.UtcNow,
                TotalAmount = invoiceLines.Sum(line => line.Price),
                PaidAmount = 0,
                PaymentStatus = PaymentStatus.Unpaid,
                Items = invoiceLines
            };
        }

        await treatmentRepository.AddAsync(savedTreatment, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Visit {TreatmentId} recorded for patient {PatientId} by dentist {DentistId} (appointment {AppointmentId}, invoice {InvoiceNumber})",
            savedTreatment.Id, patient.Id, myDentistId, savedTreatment.AppointmentId, savedTreatment.Invoice?.InvoiceNumber);
        return await GetByIdAsync(savedTreatment.Id, cancellationToken);
    }

    // ---------- Edit a visit ----------

    public async Task<TreatmentDto> UpdateAsync(int treatmentId, UpdateTreatmentDto updateTreatmentDto, CancellationToken cancellationToken = default)
    {
        var myDentistId = currentUser.DentistId ?? throw new ForbiddenException("Only dentists can edit visits.");

        var savedTreatment = await treatmentRepository.GetDetailsAsync(treatmentId, forUpdate: true, cancellationToken)
            ?? throw new NotFoundException("Visit", treatmentId);
        if (savedTreatment.DentistId != myDentistId && !currentUser.IsHeadDentist)
            throw new ForbiddenException("Only the dentist who recorded this visit (or a head dentist) can edit it.");

        if (updateTreatmentDto.TreatmentPlanId != savedTreatment.TreatmentPlanId)
        {
            var linkedPlan = await LoadOpenPlanAsync(updateTreatmentDto.TreatmentPlanId, savedTreatment.PatientId, cancellationToken);
            if (linkedPlan is not null && linkedPlan.Status == TreatmentPlanStatus.Planned)
                linkedPlan.Status = TreatmentPlanStatus.InProgress;
            savedTreatment.TreatmentPlanId = linkedPlan?.Id;
        }

        mapper.Map(updateTreatmentDto, savedTreatment);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Visit {TreatmentId} (written by dentist {AuthorDentistId}) edited by dentist {DentistId}", treatmentId, savedTreatment.DentistId, myDentistId);
        return await GetByIdAsync(treatmentId, cancellationToken);
    }

    // ---------- Helpers ----------

    private async Task<PagedResult<TreatmentDto>> SearchCoreAsync(
        Expression<Func<Treatment, bool>> treatmentFilter, PagingParams paging, CancellationToken cancellationToken)
    {
        var treatmentsQuery = new PagedQuery<Treatment>(paging)
        {
            Filter = treatmentFilter,
            // No sortBy → newest visit first (the usual way to read a medical history)
            OrderBy = paging.SortBy is null
                ? query => query.OrderByDescending(t => t.VisitDate)
                : AllowedSorts.ToOrderBy(paging, defaultSort: t => t.VisitDate)
        };
        treatmentsQuery.Includes.Add(t => t.Patient.User);
        treatmentsQuery.Includes.Add(t => t.Dentist.User);
        treatmentsQuery.Includes.Add(t => t.TreatmentPlan!);
        treatmentsQuery.Includes.Add(t => t.Invoice!);

        var pagedTreatments = await treatmentRepository.GetPagedAsync(treatmentsQuery, cancellationToken);
        return pagedTreatments.Map(treatment => HideOtherDentistsMoney(mapper.Map<TreatmentDto>(treatment)));
    }

    /// <summary>A regular dentist sees the services of another dentist's visit, but not its money.</summary>
    private TreatmentDto HideOtherDentistsMoney(TreatmentDto treatmentDto)
    {
        if (currentUser.Role != UserRole.Dentist || currentUser.IsHeadDentist || treatmentDto.DentistId == currentUser.DentistId)
            return treatmentDto;

        treatmentDto.InvoiceId = null;
        treatmentDto.InvoiceTotal = null;
        foreach (var serviceLine in treatmentDto.Services)
            serviceLine.Price = null;
        return treatmentDto;
    }

    /// <summary>Local clinic days → UTC range on VisitDate (stored in UTC). Max one year.</summary>
    private static Expression<Func<Treatment, bool>> AddDateRange(Expression<Func<Treatment, bool>> treatmentFilter, DateOnly? fromDate, DateOnly? toDate)
    {
        var visitRange = LocalDateRange.FromLocalDays(fromDate, toDate, nameof(TreatmentSearchDto.ToDate));
        if (visitRange.FromUtc is { } fromUtc)
            treatmentFilter = treatmentFilter.And(t => t.VisitDate >= fromUtc);
        if (visitRange.BeforeUtc is { } beforeUtc)
            treatmentFilter = treatmentFilter.And(t => t.VisitDate < beforeUtc);
        return treatmentFilter;
    }

    /// <summary>The appointment this visit is recorded for, checked and tracked (it may become Completed). Null for a walk-in.</summary>
    private async Task<Appointment?> LoadVisitAppointmentAsync(int? appointmentId, int patientId, int myDentistId, CancellationToken cancellationToken)
    {
        if (appointmentId is null)
            return null;

        var visitAppointment = await appointmentRepository.GetForUpdateAsync(appointmentId.Value, cancellationToken)
            ?? throw new NotFoundException(nameof(Appointment), appointmentId.Value);

        if (visitAppointment.PatientId != patientId)
            throw new ValidationException(nameof(CreateTreatmentDto.AppointmentId), "This appointment belongs to another patient.");
        if (visitAppointment.DentistId != myDentistId)
            throw new ForbiddenException("You can record a visit only for your own appointments.");
        if (visitAppointment.Status is not (AppointmentStatus.Approved or AppointmentStatus.Completed))
            throw new BusinessRuleException($"A visit can be recorded only for an approved or completed appointment (this one is {visitAppointment.Status}).");
        if (visitAppointment.Date > BookingRules.Today)
            throw new BusinessRuleException("A visit can be recorded only on or after the appointment day.");
        if (await treatmentRepository.ExistsAsync(t => t.AppointmentId == visitAppointment.Id, cancellationToken))
            throw new ConflictException("A visit is already recorded for this appointment. Edit that visit instead.");

        return visitAppointment;
    }

    /// <summary>A plan of this patient that can still take visits (not Cancelled), tracked. Null when no plan is given.</summary>
    private async Task<TreatmentPlan?> LoadOpenPlanAsync(int? treatmentPlanId, int patientId, CancellationToken cancellationToken)
    {
        if (treatmentPlanId is null)
            return null;

        var linkedPlan = await treatmentPlanRepository.GetByIdAsync(treatmentPlanId.Value, cancellationToken)
            ?? throw new NotFoundException("Treatment plan", treatmentPlanId.Value);

        if (linkedPlan.PatientId != patientId)
            throw new ValidationException(nameof(CreateTreatmentDto.TreatmentPlanId), "This treatment plan belongs to another patient.");
        // Completed plans still take follow-up visits (check-ups after the work is done); cancelled plans take none
        if (linkedPlan.Status == TreatmentPlanStatus.Cancelled)
            throw new BusinessRuleException("This treatment plan was cancelled and cannot take visits.");

        return linkedPlan;
    }

    /// <summary>One invoice line per requested service. Price = typed price or the catalog price at this moment.</summary>
    private async Task<List<PatientInvoiceItem>> BuildInvoiceLinesAsync(List<CreatePatientInvoiceItemDto> requestedServices, CancellationToken cancellationToken)
    {
        if (requestedServices.Count == 0)
            return [];
        if (requestedServices.Count > 50)
            throw new ValidationException(nameof(CreateTreatmentDto.Services), "A visit can have at most 50 service lines.");

        var serviceIds = requestedServices.Select(s => s.ServiceId).Distinct().ToList();
        var activeServices = (await serviceRepository.ListAsync(s => serviceIds.Contains(s.Id) && s.IsActive, cancellationToken))
            .ToDictionary(s => s.Id);

        var missingServiceId = serviceIds.FirstOrDefault(id => !activeServices.ContainsKey(id));
        if (missingServiceId != 0)
            throw new ValidationException(nameof(CreateTreatmentDto.Services), $"Service {missingServiceId} does not exist or is no longer offered.");

        return requestedServices.Select(requestedService =>
        {
            var invoiceLine = mapper.Map<PatientInvoiceItem>(requestedService);
            invoiceLine.Price = requestedService.Price ?? activeServices[requestedService.ServiceId].Price;
            invoiceLine.ToothNumber = string.IsNullOrWhiteSpace(requestedService.ToothNumber) ? null : requestedService.ToothNumber.Trim();
            return invoiceLine;
        }).ToList();
    }

    /// <summary>Reminders that were not sent yet are removed (sent ones stay as history).</summary>
    private void RemoveUnsentReminders(Appointment appointment)
    {
        foreach (var unsentReminder in appointment.Notifications.Where(n => n.Status == NotificationStatus.Scheduled).ToList())
        {
            appointment.Notifications.Remove(unsentReminder);
            notificationRepository.Remove(unsentReminder);
        }
    }
}
