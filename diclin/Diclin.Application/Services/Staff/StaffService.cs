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

namespace Diclin.Application.Services.Staff;

/// <summary>
/// Staff account rules.
/// Used by: UsersController and DentistsController through IStaffService (Admin only).
/// Rules:
///   - Staff roles: Admin, Dentist, Secretary. Patients are created under /patients, never here.
///   - The role is fixed at creation; a dentist gets a Dentist profile, a secretary a Secretary profile.
///   - A login phone belongs to one account only (any role) → 409.
///   - Staff are never deleted (appointments, visits and payments point to them): they are deactivated.
///   - You cannot deactivate yourself (so at least one admin always remains) or a dentist with upcoming appointments.
///   - Deactivation and a new password end every open session of that user.
///   - Several dentists may be head dentists. Only an active dentist can become one.
///     The change reaches that dentist's access token at the next refresh (at most 15 minutes).
/// </summary>
// ───── Value reference ─────
// staffSearch      = filters + paging from the client (role, active, search text, page, sort)
// staffFilter      = final WHERE condition built from staffSearch (patients always excluded)
// pagedStaff       = final page of staff returned to the client
// staffAccount     = the User row with its Dentist/Secretary profile (tracked for changes)
public class StaffService(
    IUserRepository userRepository,
    IDentistRepository dentistRepository,
    IAppointmentRepository appointmentRepository,
    IRefreshTokenRepository refreshTokenRepository,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    ICurrentUser currentUser,
    IMapper mapper,
    ILogger<StaffService> logger) : IStaffService
{
    /// <summary>Sort keys for ?sortBy= (case-insensitive). Default: first name.</summary>
    private static readonly Dictionary<string, Expression<Func<User, object>>> AllowedSorts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["firstName"] = u => u.FirstName,
        ["lastName"] = u => u.LastName,
        ["role"] = u => u.Role,
        ["createdAt"] = u => u.CreatedAt
    };

    public async Task<PagedResult<StaffUserDto>> SearchAsync(StaffSearchDto staffSearch, CancellationToken cancellationToken = default)
    {
        Expression<Func<User, bool>> staffFilter = u => u.Role != UserRole.Patient;

        if (staffSearch.Role is not null)
            staffFilter = staffFilter.And(u => u.Role == staffSearch.Role);
        if (staffSearch.IsActive is not null)
            staffFilter = staffFilter.And(u => u.IsActive == staffSearch.IsActive);

        var searchWords = (staffSearch.SearchTerm ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5);
        foreach (var searchWord in searchWords)
            staffFilter = staffFilter.And(u =>
                u.FirstName.Contains(searchWord)
                || (u.MiddleName != null && u.MiddleName.Contains(searchWord))
                || u.LastName.Contains(searchWord)
                || (u.PhoneNumber != null && u.PhoneNumber.Contains(searchWord)));

        var staffQuery = new PagedQuery<User>(staffSearch)
        {
            Filter = staffFilter,
            OrderBy = AllowedSorts.ToOrderBy(staffSearch, defaultSort: u => u.FirstName)
        };
        staffQuery.Includes.Add(u => u.Dentist!);
        staffQuery.Includes.Add(u => u.Secretary!);

        var pagedStaff = await userRepository.GetPagedAsync(staffQuery, cancellationToken);
        return pagedStaff.Map(mapper.Map<StaffUserDto>);
    }

    public async Task<StaffUserDto> GetAsync(int userId, CancellationToken cancellationToken = default)
        => mapper.Map<StaffUserDto>(await LoadStaffAccountAsync(userId, cancellationToken));

    public async Task<StaffUserDto> CreateAsync(CreateUserDto createUserDto, CancellationToken cancellationToken = default)
    {
        if (createUserDto.Role == UserRole.Patient)
            throw new ValidationException(nameof(createUserDto.Role), "Patients are registered from the patients page, not as staff.");

        await EnsurePhoneIsFreeAsync(createUserDto.PhoneNumber, exceptUserId: null, cancellationToken);

        var staffAccount = mapper.Map<User>(createUserDto);
        staffAccount.Role = createUserDto.Role;
        staffAccount.IsActive = true;
        staffAccount.PasswordHash = passwordHasher.HashPassword(staffAccount, createUserDto.Password);

        switch (createUserDto.Role)
        {
            case UserRole.Dentist:
                staffAccount.Dentist = new Dentist
                {
                    Specialization = Clean(createUserDto.Specialization),
                    LicenseNumber = Clean(createUserDto.LicenseNumber)
                };
                break;
            case UserRole.Secretary:
                staffAccount.Secretary = new Secretary { HireDate = createUserDto.HireDate };
                break;
        }

        await userRepository.AddAsync(staffAccount, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Staff account {UserId} ({Role}) created by admin {AdminUserId}", staffAccount.Id, staffAccount.Role, currentUser.UserId);
        return mapper.Map<StaffUserDto>(staffAccount);
    }

    public async Task<StaffUserDto> UpdateAsync(int userId, UpdateUserDto updateUserDto, CancellationToken cancellationToken = default)
    {
        var staffAccount = await LoadStaffAccountAsync(userId, cancellationToken);
        await EnsurePhoneIsFreeAsync(updateUserDto.PhoneNumber, exceptUserId: userId, cancellationToken);

        mapper.Map(updateUserDto, staffAccount);

        if (staffAccount.Dentist is not null)
        {
            staffAccount.Dentist.Specialization = Clean(updateUserDto.Specialization);
            staffAccount.Dentist.LicenseNumber = Clean(updateUserDto.LicenseNumber);
        }
        if (staffAccount.Secretary is not null)
            staffAccount.Secretary.HireDate = updateUserDto.HireDate;

        if (!string.IsNullOrEmpty(updateUserDto.NewPassword))
        {
            staffAccount.PasswordHash = passwordHasher.HashPassword(staffAccount, updateUserDto.NewPassword);
            await RevokeAllSessionsAsync(userId, cancellationToken);
            logger.LogInformation("Password of user {UserId} reset by admin {AdminUserId}", userId, currentUser.UserId);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return mapper.Map<StaffUserDto>(staffAccount);
    }

    public async Task<StaffUserDto> DeactivateAsync(int userId, CancellationToken cancellationToken = default)
    {
        var staffAccount = await LoadStaffAccountAsync(userId, cancellationToken);

        if (!staffAccount.IsActive)
            throw new ConflictException("This account is already deactivated.");
        // The caller is always an active admin and cannot deactivate themself, so at least one admin always remains
        if (userId == currentUser.UserId)
            throw new BusinessRuleException("You cannot deactivate your own account.");

        if (staffAccount.Dentist is not null)
        {
            var dentistId = staffAccount.Dentist.Id;
            var today = DateOnly.FromDateTime(DateTime.Now);
            if (await appointmentRepository.ExistsAsync(a => a.DentistId == dentistId && a.Date >= today
                    && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Approved), cancellationToken))
                throw new BusinessRuleException("This dentist has upcoming appointments. Move or cancel them before deactivating.");
        }

        staffAccount.IsActive = false;
        await RevokeAllSessionsAsync(userId, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Staff account {UserId} deactivated by admin {AdminUserId}", userId, currentUser.UserId);
        return mapper.Map<StaffUserDto>(staffAccount);
    }

    public async Task<StaffUserDto> ActivateAsync(int userId, CancellationToken cancellationToken = default)
    {
        var staffAccount = await LoadStaffAccountAsync(userId, cancellationToken);
        if (staffAccount.IsActive)
            throw new ConflictException("This account is already active.");

        staffAccount.IsActive = true;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Staff account {UserId} activated by admin {AdminUserId}", userId, currentUser.UserId);
        return mapper.Map<StaffUserDto>(staffAccount);
    }

    public async Task<StaffUserDto> SetHeadDentistAsync(int dentistId, SetHeadDentistDto setHeadDentistDto, CancellationToken cancellationToken = default)
    {
        var dentist = await dentistRepository.GetWithScheduleAsync(dentistId, cancellationToken)
            ?? throw new NotFoundException(nameof(Dentist), dentistId);

        if (setHeadDentistDto.IsHeadDentist && !dentist.User.IsActive)
            throw new BusinessRuleException("Only an active dentist can be the head dentist.");

        dentist.IsHeadDentist = setHeadDentistDto.IsHeadDentist;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Dentist {DentistId} head dentist = {IsHeadDentist}, set by admin {AdminUserId}",
            dentistId, setHeadDentistDto.IsHeadDentist, currentUser.UserId);
        return await GetAsync(dentist.UserId, cancellationToken);
    }

    /// <summary>Loads a staff account (tracked, with profiles). Patients are not staff → 404.</summary>
    private async Task<User> LoadStaffAccountAsync(int userId, CancellationToken cancellationToken)
    {
        var staffAccount = await userRepository.GetByIdWithProfilesAsync(userId, cancellationToken);
        return staffAccount is null || staffAccount.Role == UserRole.Patient
            ? throw new NotFoundException("Staff member", userId)
            : staffAccount;
    }

    private async Task EnsurePhoneIsFreeAsync(string phoneNumber, int? exceptUserId, CancellationToken cancellationToken)
    {
        var trimmedPhone = phoneNumber.Trim();
        if (await userRepository.ExistsAsync(u => u.PhoneNumber == trimmedPhone && u.Id != exceptUserId, cancellationToken))
            throw new ConflictException("This phone number is already used by another account.");
    }

    private async Task RevokeAllSessionsAsync(int userId, CancellationToken cancellationToken)
    {
        var revokedAt = DateTime.UtcNow;
        foreach (var activeToken in await refreshTokenRepository.GetActiveByUserAsync(userId, cancellationToken))
            activeToken.RevokedAt = revokedAt;
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
