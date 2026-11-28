using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;

namespace Diclin.Application.Services.Appointments;

/// <summary>
/// Appointments: today's list, paged schedule, booking, editing and the status workflow.
/// Used by: AppointmentsController (Diclin.Api).
/// Who sees what: a dentist sees own appointments only (a head dentist sees all);
/// secretary/admin see all dentists; a patient sees own (and dependents') appointments.
/// </summary>
public interface IAppointmentService
{
    /// <summary>Today's full list (not paged), ordered from the first appointment to the last.</summary>
    Task<IReadOnlyList<AppointmentDto>> GetTodayAsync(int? dentistId, CancellationToken cancellationToken = default);

    /// <summary>Paged schedule: this week / this month / date range, optionally one dentist, patient or status.</summary>
    Task<PagedResult<AppointmentDto>> SearchAsync(AppointmentFilterDto appointmentFilter, CancellationToken cancellationToken = default);

    /// <summary>The signed-in patient's own appointments (paged, same filters).</summary>
    Task<PagedResult<AppointmentDto>> GetMyAppointmentsAsync(AppointmentFilterDto appointmentFilter, CancellationToken cancellationToken = default);

    /// <summary>One appointment, if the caller may see it.</summary>
    Task<AppointmentDto> GetByIdAsync(int appointmentId, CancellationToken cancellationToken = default);

    /// <summary>Patient requests a booking → Pending, waits for staff approval.</summary>
    Task<AppointmentDto> RequestAsync(RequestAppointmentDto requestAppointmentDto, CancellationToken cancellationToken = default);

    /// <summary>Staff books directly (Approved by default, or Pending).</summary>
    Task<AppointmentDto> CreateAsync(CreateAppointmentDto createAppointmentDto, CancellationToken cancellationToken = default);

    /// <summary>Staff moves or edits a Pending/Approved appointment.</summary>
    Task<AppointmentDto> UpdateAsync(int appointmentId, UpdateAppointmentDto updateAppointmentDto, CancellationToken cancellationToken = default);

    /// <summary>Approve / reject / cancel / complete, following the allowed transitions.</summary>
    Task<AppointmentDto> ChangeStatusAsync(int appointmentId, ChangeAppointmentStatusDto changeStatusDto, CancellationToken cancellationToken = default);
}
