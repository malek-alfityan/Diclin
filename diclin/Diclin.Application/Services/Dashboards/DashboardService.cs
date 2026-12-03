using AutoMapper;
using Diclin.Application.Common.Exceptions;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Application.Services.Appointments;
using Diclin.Application.Services.Notifications;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;

namespace Diclin.Application.Services.Dashboards;

/// <summary>
/// Clinic and dentist dashboards (daily / weekly / monthly or a custom range).
/// Used by: DashboardsController through IDashboardService.
/// Rules (decided with the clinic owner):
///   - Clinic dashboard: admin, secretary and head dentist. Everyone there sees the operational numbers and TODAY's cash box.
///     The full money of the period (payments, refunds, billed, debts, income per dentist) is for the ADMIN and the
///     HEAD DENTIST (decided by the clinic owner on 4 Dec 2026: the head dentist sees everything).
///   - Dentist dashboard: a dentist sees own numbers and the money of own invoices only: billed in the period, collected in
///     the period (net of refunds) and still owed. A head dentist or the admin may open any dentist's dashboard with ?dentistId=.
///   - Period: empty = today; Weekly starts on Saturday; a custom range is at most one year. All numbers are counted in SQL.
/// </summary>
// ───── Value reference ─────
// fromDate / toDate   = first and last clinic day of the dashboard
// fromUtc / beforeUtc = the same days as UTC moments, for visits, invoices and payments
// seesAllMoney        = the caller may see the full money (admin or head dentist)
// shownDentistId      = dentist whose dashboard is built
public class DashboardService(
    IDashboardRepository dashboardRepository,
    IAppointmentRepository appointmentRepository,
    IDentistRepository dentistRepository,
    IQueueTicketRepository ticketRepository,
    IGenericRepository<Patient> patientRepository,
    IInvoiceRepository invoiceRepository,
    ITreatmentPlanRepository treatmentPlanRepository,
    IGenericRepository<InventoryItem> inventoryItemRepository,
    IPurchaseOrderRepository purchaseOrderRepository,
    INotificationRepository notificationRepository,
    ICurrentUser currentUser,
    IMapper mapper) : IDashboardService
{
    public async Task<ClinicDashboardDto> GetClinicAsync(DashboardFilterDto dashboardFilter, CancellationToken cancellationToken = default)
    {
        if (currentUser.Role == UserRole.Dentist && !currentUser.IsHeadDentist)
            throw new ForbiddenException("The clinic dashboard is for the admin, the secretary and the head dentist.");

        var (fromDate, toDate) = ResolveDays(dashboardFilter);
        var (fromUtc, beforeUtc) = ToUtcRange(fromDate, toDate);
        var seesAllMoney = currentUser.Role == UserRole.Admin || currentUser.IsHeadDentist;
        var today = BookingRules.Today;
        var (todayFromUtc, todayBeforeUtc) = ToUtcRange(today, today);

        var clinicDashboard = new ClinicDashboardDto
        {
            FromDate = fromDate,
            ToDate = toDate,
            Now = await dashboardRepository.GetClinicNowAsync(today, cancellationToken),
            Appointments = await dashboardRepository.GetAppointmentCountsAsync(fromDate, toDate, dentistId: null, cancellationToken),
            PendingRequests = await appointmentRepository.CountAsync(a => a.Status == AppointmentStatus.Pending && a.Date >= today, cancellationToken),
            NewPatients = await patientRepository.CountAsync(p => p.User.CreatedAt >= fromUtc && p.User.CreatedAt < beforeUtc, cancellationToken),
            DueForCheckupRecall = (await notificationRepository.GetRecallCandidatesAsync(
                DateTime.UtcNow.AddMonths(-NotificationRules.RecallAfterMonths), DateTime.UtcNow - NotificationRules.RecallRepeatBlock,
                today, new PagingParams { PageSize = 1 }, cancellationToken)).TotalCount,
            InvoicesWaitingReview = await invoiceRepository.CountAsync(i => i.ReviewStatus == InvoiceReviewStatus.PendingReview, cancellationToken),
            LowStockItems = await inventoryItemRepository.CountAsync(i => i.IsActive && i.Quantity <= i.MinimumQuantity, cancellationToken),
            PurchaseOrdersWaitingApproval = await purchaseOrderRepository.CountAsync(o => o.Status == PurchaseOrderStatus.Submitted, cancellationToken),
            PurchaseOrdersWaitingDelivery = await purchaseOrderRepository.CountAsync(
                o => o.Status == PurchaseOrderStatus.Ordered || o.Status == PurchaseOrderStatus.PartiallyReceived, cancellationToken),
            TodayCashBox = await dashboardRepository.GetCashBoxAsync(todayFromUtc, todayBeforeUtc, cancellationToken),
            Dentists = (await dashboardRepository.GetDentistPerformanceAsync(fromDate, toDate, fromUtc, beforeUtc, includeMoney: seesAllMoney, cancellationToken)).ToList()
        };

        if (seesAllMoney)
            clinicDashboard.Money = new ClinicMoneyDto
            {
                Payments = await dashboardRepository.GetCashBoxAsync(fromUtc, beforeUtc, cancellationToken),
                Billed = await dashboardRepository.GetBilledAsync(fromUtc, beforeUtc, dentistId: null, cancellationToken),
                Outstanding = await dashboardRepository.GetOutstandingAsync(dentistId: null, cancellationToken)
            };
        return clinicDashboard;
    }

    public async Task<DentistDashboardDto> GetDentistAsync(DashboardFilterDto dashboardFilter, CancellationToken cancellationToken = default)
    {
        var shownDentistId = ResolveDentist(dashboardFilter.DentistId);
        var dentist = await dentistRepository.GetWithScheduleAsync(shownDentistId, cancellationToken)
            ?? throw new NotFoundException(nameof(Dentist), shownDentistId);

        var (fromDate, toDate) = ResolveDays(dashboardFilter);
        var (fromUtc, beforeUtc) = ToUtcRange(fromDate, toDate);
        var today = BookingRules.Today;

        var todayAppointments = (await appointmentRepository.GetDayAsync(today, dentist.Id, cancellationToken))
            .Where(a => a.Status is AppointmentStatus.Pending or AppointmentStatus.Approved or AppointmentStatus.Completed)
            .Select(mapper.Map<AppointmentDto>).ToList();
        var todayTickets = await ticketRepository.ListDayAsync(today, dentist.Id, cancellationToken);
        var (visits, distinctPatients) = await dashboardRepository.GetVisitCountsAsync(dentist.Id, fromUtc, beforeUtc, cancellationToken);

        return new DentistDashboardDto
        {
            DentistId = dentist.Id,
            DentistName = dentist.User.FullName,
            FromDate = fromDate,
            ToDate = toDate,
            TodayAppointments = todayAppointments,
            WaitingInQueue = todayTickets.Count(t => t.Status == QueueTicketStatus.Waiting),
            PatientInRoom = todayTickets.FirstOrDefault(t => t.Status is QueueTicketStatus.Called or QueueTicketStatus.InService)?.Patient.User.FullName,
            Appointments = await dashboardRepository.GetAppointmentCountsAsync(fromDate, toDate, dentist.Id, cancellationToken),
            Visits = visits,
            DistinctPatients = distinctPatients,
            OpenTreatmentPlans = await treatmentPlanRepository.CountAsync(p => p.DentistId == dentist.Id
                && (p.Status == TreatmentPlanStatus.Planned || p.Status == TreatmentPlanStatus.InProgress), cancellationToken),
            InvoicesToReview = await invoiceRepository.CountAsync(i => i.DentistId == dentist.Id && i.ReviewStatus == InvoiceReviewStatus.PendingReview, cancellationToken),
            BilledAmount = await dashboardRepository.GetBilledAsync(fromUtc, beforeUtc, dentist.Id, cancellationToken),
            CollectedAmount = await dashboardRepository.GetCollectedAsync(fromUtc, beforeUtc, dentist.Id, cancellationToken),
            OutstandingAmount = await dashboardRepository.GetOutstandingAsync(dentist.Id, cancellationToken)
        };
    }

    /// <summary>A dentist opens only own dashboard; a head dentist or the admin may choose any dentist.</summary>
    private int ResolveDentist(int? requestedDentistId)
    {
        if (currentUser.Role == UserRole.Admin || currentUser.IsHeadDentist)
            return requestedDentistId ?? currentUser.DentistId
                ?? throw new ValidationException(nameof(DashboardFilterDto.DentistId), "Choose the dentist.");

        var myDentistId = currentUser.DentistId ?? throw new ForbiddenException("Only dentists have a dentist dashboard.");
        if (requestedDentistId is not null && requestedDentistId != myDentistId)
            throw new ForbiddenException("You can open only your own dashboard.");
        return myDentistId;
    }

    /// <summary>Custom range (checked, at most one year) or the chosen period; empty = today. Weeks start on Saturday.</summary>
    private static (DateOnly FromDate, DateOnly ToDate) ResolveDays(DashboardFilterDto dashboardFilter)
    {
        if (dashboardFilter.FromDate is not null || dashboardFilter.ToDate is not null)
        {
            var customFrom = dashboardFilter.FromDate ?? dashboardFilter.ToDate!.Value;
            var customTo = dashboardFilter.ToDate ?? dashboardFilter.FromDate!.Value;
            LocalDateRange.FromLocalDays(customFrom, customTo);   // validates order and length
            return (customFrom, customTo);
        }

        var today = BookingRules.Today;
        var startOfMonth = new DateOnly(today.Year, today.Month, 1);
        return dashboardFilter.Period switch
        {
            DashboardPeriod.Weekly => (BookingRules.StartOfWeek(today), BookingRules.StartOfWeek(today).AddDays(6)),
            DashboardPeriod.Monthly => (startOfMonth, startOfMonth.AddMonths(1).AddDays(-1)),
            _ => (today, today)
        };
    }

    private static (DateTime FromUtc, DateTime BeforeUtc) ToUtcRange(DateOnly fromDate, DateOnly toDate)
    {
        var utcRange = LocalDateRange.FromLocalDays(fromDate, toDate);
        return (utcRange.FromUtc!.Value, utcRange.BeforeUtc!.Value);
    }
}

/// <summary>
/// Clinic and dentist dashboards. Implemented by DashboardService.
/// Used by: DashboardsController (Diclin.Api), later the MVC home pages.
/// </summary>
public interface IDashboardService
{
    /// <summary>Clinic numbers (admin, secretary, head dentist); full money for the admin and the head dentist.</summary>
    Task<ClinicDashboardDto> GetClinicAsync(DashboardFilterDto dashboardFilter, CancellationToken cancellationToken = default);

    /// <summary>A dentist's numbers and the money of own invoices (own; head dentist / admin: any with dentistId).</summary>
    Task<DentistDashboardDto> GetDentistAsync(DashboardFilterDto dashboardFilter, CancellationToken cancellationToken = default);
}
