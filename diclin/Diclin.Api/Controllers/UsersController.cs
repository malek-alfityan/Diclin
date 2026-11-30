using Diclin.Api.Security;
using Diclin.Application.Common.Paging;
using Diclin.Application.DTOs;
using Diclin.Application.Services.Staff;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Staff accounts: admins, dentists and secretaries. ADMIN ONLY.
/// Base URL: /api/v1/users
///
/// Endpoints:
///   GET  /                    paged staff list; ?role=Admin|Dentist|Secretary&amp;isActive=&amp;searchTerm=&amp;pageNumber=&amp;pageSize=&amp;sortBy=&amp;sortDescending=
///   GET  /{userId}            one staff account with its Dentist/Secretary profile
///   POST /                    create a staff account (role fixed from now on) → 201
///   PUT  /{userId}            edit name, email, login phone, profile fields; optional new password (signs the user out)
///   POST /{userId}/deactivate disable the account (cannot sign in; sessions ended)
///   POST /{userId}/activate   enable it again
///
/// Head dentist: PUT /api/v1/dentists/{dentistId}/head-dentist (DentistsController).
/// Patients are not listed or created here — use /api/v1/patients.
/// Staff are never deleted: their appointments, visits and payments must keep pointing to them.
/// sortBy accepts: firstName (default), lastName, role, createdAt.
/// This controller only receives requests and returns responses; all rules are in StaffService.
/// </summary>
// ───── Value reference ─────
// userId          = id of the staff account (User id) from the URL
// staffSearch     = role, active state, search text, page and sort from the query string
// pagedStaff      = final page of staff accounts returned to the client
// staffAccount    = final staff account (with profile) returned to the client
// createUserDto   = new staff account form (names, phone, password, role, profile fields)
// updateUserDto   = edited staff account form (no role change)
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/users")]
[Produces("application/json")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public class UsersController(IStaffService staffService) : ControllerBase
{
    /// <summary>Paged staff list.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<StaffUserDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<StaffUserDto>>> Search([FromQuery] StaffSearchDto staffSearch, CancellationToken cancellationToken)
    {
        var pagedStaff = await staffService.SearchAsync(staffSearch, cancellationToken);
        return Ok(pagedStaff);
    }

    /// <summary>One staff account.</summary>
    [HttpGet("{userId:int}")]
    [ProducesResponseType<StaffUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StaffUserDto>> Get(int userId, CancellationToken cancellationToken)
    {
        var staffAccount = await staffService.GetAsync(userId, cancellationToken);
        return Ok(staffAccount);
    }

    /// <summary>Creates a staff account.</summary>
    [HttpPost]
    [ProducesResponseType<StaffUserDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StaffUserDto>> Create(CreateUserDto createUserDto, CancellationToken cancellationToken)
    {
        var staffAccount = await staffService.CreateAsync(createUserDto, cancellationToken);
        return CreatedAtAction(nameof(Get), new { userId = staffAccount.Id }, staffAccount);
    }

    /// <summary>Edits a staff account.</summary>
    [HttpPut("{userId:int}")]
    [ProducesResponseType<StaffUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StaffUserDto>> Update(int userId, UpdateUserDto updateUserDto, CancellationToken cancellationToken)
    {
        var staffAccount = await staffService.UpdateAsync(userId, updateUserDto, cancellationToken);
        return Ok(staffAccount);
    }

    /// <summary>Disables a staff account.</summary>
    [HttpPost("{userId:int}/deactivate")]
    [ProducesResponseType<StaffUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<StaffUserDto>> Deactivate(int userId, CancellationToken cancellationToken)
    {
        var staffAccount = await staffService.DeactivateAsync(userId, cancellationToken);
        return Ok(staffAccount);
    }

    /// <summary>Enables a deactivated staff account.</summary>
    [HttpPost("{userId:int}/activate")]
    [ProducesResponseType<StaffUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StaffUserDto>> Activate(int userId, CancellationToken cancellationToken)
    {
        var staffAccount = await staffService.ActivateAsync(userId, cancellationToken);
        return Ok(staffAccount);
    }
}
