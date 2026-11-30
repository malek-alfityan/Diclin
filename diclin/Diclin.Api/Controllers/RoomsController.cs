using Diclin.Api.Security;
using Diclin.Application.DTOs;
using Diclin.Application.Services.Queue;
using Microsoft.AspNetCore.Authorization;
using Asp.Versioning;
using Diclin.Api.Versioning;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Controllers;

/// <summary>
/// Treatment rooms and their live state.
/// Base URL: /api/v1/rooms
///
/// Endpoints:
///   GET  /?includeInactive=false   (Staff)  rooms with state and current dentist (small list, not paged)
///   POST /                         (Admin)  add a room → 201 (unique name, 409)
///   PUT  /{roomId}                 (Admin)  rename, or isActive=false to archive (not while occupied)
///   POST /{roomId}/status          (Staff)  Sterilizing → Available ("ready") or Available → Sterilizing
///
/// Occupied is set only by calling a patient (POST /api/v1/queue/tickets/{id}/call) and freed only by the queue
/// ("Done" → Sterilizing, "requeue"/"leave" → Available). Rooms are never deleted.
/// This controller only receives requests and returns responses; all rules are in DentalRoomService.
/// </summary>
// ───── Value reference ─────
// roomId            = id of the room from the URL
// includeInactive   = true → also list archived rooms
// rooms             = final list of rooms returned to the client
// savedRoom         = final room after the change, returned to the client
// createRoomDto     = new room (name)
// updateRoomDto     = renamed / archived room
// updateStatusDto   = new state (Available or Sterilizing)
[ApiController]
[ApiVersion(ApiVersions.V1)]
[Route("api/v{version:apiVersion}/rooms")]
[Produces("application/json")]
[Authorize(Policy = AuthorizationPolicies.StaffOnly)]
public class RoomsController(IDentalRoomService roomService) : ControllerBase
{
    /// <summary>Rooms and their state.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DentalRoomDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DentalRoomDto>>> List([FromQuery] bool includeInactive, CancellationToken cancellationToken)
    {
        var rooms = await roomService.ListAsync(includeInactive, cancellationToken);
        return Ok(rooms);
    }

    /// <summary>Adds a room.</summary>
    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [ProducesResponseType<DentalRoomDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DentalRoomDto>> Create(CreateDentalRoomDto createRoomDto, CancellationToken cancellationToken)
    {
        var savedRoom = await roomService.CreateAsync(createRoomDto, cancellationToken);
        return Created($"/api/v1/rooms/{savedRoom.Id}", savedRoom);
    }

    /// <summary>Renames or archives a room.</summary>
    [HttpPut("{roomId:int}")]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [ProducesResponseType<DentalRoomDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<DentalRoomDto>> Update(int roomId, UpdateDentalRoomDto updateRoomDto, CancellationToken cancellationToken)
    {
        var savedRoom = await roomService.UpdateAsync(roomId, updateRoomDto, cancellationToken);
        return Ok(savedRoom);
    }

    /// <summary>"Ready" after sterilizing, or start sterilizing.</summary>
    [HttpPost("{roomId:int}/status")]
    [ProducesResponseType<DentalRoomDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<DentalRoomDto>> ChangeStatus(int roomId, UpdateRoomStatusDto updateStatusDto, CancellationToken cancellationToken)
    {
        var savedRoom = await roomService.ChangeStatusAsync(roomId, updateStatusDto, cancellationToken);
        return Ok(savedRoom);
    }
}
