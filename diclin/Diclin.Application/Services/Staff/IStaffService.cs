using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;

namespace Diclin.Application.Services.Staff;

/// <summary>
/// Staff account management (Admin, Dentist, Secretary). Patients are managed by IPatientService.
/// Used by: UsersController and DentistsController (head dentist) in Diclin.Api.
/// </summary>
public interface IStaffService
{
    /// <summary>Paged staff list: search by name/phone, filter by role and active state.</summary>
    Task<PagedResult<StaffUserDto>> SearchAsync(StaffSearchDto staffSearch, CancellationToken cancellationToken = default);

    /// <summary>One staff account with its profile.</summary>
    Task<StaffUserDto> GetAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Creates a staff account and its Dentist/Secretary profile.</summary>
    Task<StaffUserDto> CreateAsync(CreateUserDto createUserDto, CancellationToken cancellationToken = default);

    /// <summary>Edits name, email, login phone, profile fields and optionally the password.</summary>
    Task<StaffUserDto> UpdateAsync(int userId, UpdateUserDto updateUserDto, CancellationToken cancellationToken = default);

    /// <summary>Disables the account (cannot sign in, sessions ended). Staff are never deleted: their history stays.</summary>
    Task<StaffUserDto> DeactivateAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Enables a deactivated account again.</summary>
    Task<StaffUserDto> ActivateAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Makes a dentist the head (responsible) dentist, or removes that role.</summary>
    Task<StaffUserDto> SetHeadDentistAsync(int dentistId, SetHeadDentistDto setHeadDentistDto, CancellationToken cancellationToken = default);
}
