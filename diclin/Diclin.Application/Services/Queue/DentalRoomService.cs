using AutoMapper;
using Diclin.Application.Common.Exceptions;
using Diclin.Application.DTOs;
using Diclin.Application.Interfaces.Persistence;
using Diclin.Application.Interfaces.Security;
using Diclin.Domain.Entities;
using Diclin.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Diclin.Application.Services.Queue;

/// <summary>
/// Treatment rooms and their state.
/// Used by: RoomsController through IDentalRoomService.
/// Rules:
///   - States: Available → Occupied (only by calling a patient) → Sterilizing (after "Done") → Available ("ready").
///   - By hand, staff may only switch Sterilizing → Available ("ready") or Available → Sterilizing.
///     An Occupied room is freed only by the queue ("Done", "back to waiting", "remove").
///   - The admin adds rooms (unique name, 409) and archives them (IsActive = false); an occupied room cannot be archived.
///   - Rooms are never deleted: old queue tickets point to them.
/// </summary>
// ───── Value reference ─────
// includeInactive  = true → also list archived rooms
// savedRoom        = the DentalRoom row after saving (returned as DentalRoomDto)
public class DentalRoomService(
    IDentalRoomRepository roomRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IMapper mapper,
    ILogger<DentalRoomService> logger) : IDentalRoomService
{
    public async Task<IReadOnlyList<DentalRoomDto>> ListAsync(bool includeInactive, CancellationToken cancellationToken = default)
        => (await roomRepository.ListWithDentistAsync(includeInactive, cancellationToken)).Select(mapper.Map<DentalRoomDto>).ToList();

    public async Task<DentalRoomDto> CreateAsync(CreateDentalRoomDto createRoomDto, CancellationToken cancellationToken = default)
    {
        var roomName = createRoomDto.Name.Trim();
        await EnsureNameIsFreeAsync(roomName, exceptRoomId: null, cancellationToken);

        var savedRoom = mapper.Map<DentalRoom>(createRoomDto);
        savedRoom.Name = roomName;
        savedRoom.Status = RoomStatus.Available;
        savedRoom.IsActive = true;
        savedRoom.StatusChangedAt = DateTime.UtcNow;

        await roomRepository.AddAsync(savedRoom, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Room {RoomId} ({RoomName}) created by admin {UserId}", savedRoom.Id, roomName, currentUser.UserId);
        return mapper.Map<DentalRoomDto>(savedRoom);
    }

    public async Task<DentalRoomDto> UpdateAsync(int roomId, UpdateDentalRoomDto updateRoomDto, CancellationToken cancellationToken = default)
    {
        var savedRoom = await LoadAsync(roomId, cancellationToken);
        var roomName = updateRoomDto.Name.Trim();
        await EnsureNameIsFreeAsync(roomName, exceptRoomId: roomId, cancellationToken);
        if (!updateRoomDto.IsActive && savedRoom.Status == RoomStatus.Occupied)
            throw new BusinessRuleException("A patient is in this room. Finish the patient before archiving the room.");

        mapper.Map(updateRoomDto, savedRoom);
        savedRoom.Name = roomName;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Room {RoomId} edited by admin {UserId} (active {IsActive})", roomId, currentUser.UserId, savedRoom.IsActive);
        return mapper.Map<DentalRoomDto>(savedRoom);
    }

    public async Task<DentalRoomDto> ChangeStatusAsync(int roomId, UpdateRoomStatusDto updateStatusDto, CancellationToken cancellationToken = default)
    {
        var savedRoom = await LoadAsync(roomId, cancellationToken);
        var oldStatus = savedRoom.Status;
        var newStatus = updateStatusDto.NewStatus;

        var isAllowed = (oldStatus, newStatus) is (RoomStatus.Sterilizing, RoomStatus.Available) or (RoomStatus.Available, RoomStatus.Sterilizing);
        if (!isAllowed)
            throw new BusinessRuleException(oldStatus == RoomStatus.Occupied
                ? "A patient is in this room. Use \"Done\" in the queue to free it."
                : $"A room cannot change from {oldStatus} to {newStatus} by hand.");

        savedRoom.Status = newStatus;
        savedRoom.CurrentDentistId = null;
        savedRoom.StatusChangedAt = DateTime.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Room {RoomId}: {OldStatus} → {NewStatus} by user {UserId}", roomId, oldStatus, newStatus, currentUser.UserId);
        return (await ListAsync(includeInactive: true, cancellationToken)).First(r => r.Id == roomId);
    }

    private async Task<DentalRoom> LoadAsync(int roomId, CancellationToken cancellationToken)
        => await roomRepository.GetByIdAsync(roomId, cancellationToken) ?? throw new NotFoundException("Room", roomId);

    private async Task EnsureNameIsFreeAsync(string roomName, int? exceptRoomId, CancellationToken cancellationToken)
    {
        if (await roomRepository.ExistsAsync(r => r.Name == roomName && r.Id != exceptRoomId, cancellationToken))
            throw new ConflictException("A room with this name already exists.");
    }
}

/// <summary>
/// Treatment rooms. Implemented by DentalRoomService.
/// Used by: RoomsController (Diclin.Api).
/// </summary>
public interface IDentalRoomService
{
    Task<IReadOnlyList<DentalRoomDto>> ListAsync(bool includeInactive, CancellationToken cancellationToken = default);
    Task<DentalRoomDto> CreateAsync(CreateDentalRoomDto createRoomDto, CancellationToken cancellationToken = default);
    Task<DentalRoomDto> UpdateAsync(int roomId, UpdateDentalRoomDto updateRoomDto, CancellationToken cancellationToken = default);

    /// <summary>Sterilizing → Available ("ready") or Available → Sterilizing.</summary>
    Task<DentalRoomDto> ChangeStatusAsync(int roomId, UpdateRoomStatusDto updateStatusDto, CancellationToken cancellationToken = default);
}
