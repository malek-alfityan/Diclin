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

namespace Diclin.Application.Services.Patients;

/// <summary>
/// Patient business rules.
/// Used by: PatientsController through IPatientService.
/// Rules:
///   - Adults must have a login phone; minors (under 18) must have a guardian and may have no phone.
///   - A phone number belongs to one account only (Conflict).
///   - A guardian must be another adult patient.
///   - Notification phone: a custom number if given; otherwise adult → own login phone, minor → guardian's notification phone.
///     When a guardian's notification phone changes, dependents that use the default follow it.
///   - A password can only be set together with a login phone.
///   - Patients may only open their own file or the file of a dependent they are guardian of.
///   - Archive (instead of delete): an archived patient is hidden from the normal list, cannot sign in
///     and cannot be edited until restored. The file and its history stay complete.
///     A patient cannot be archived while they have upcoming (pending/approved) appointments
///     or active dependents.
///   - Patients cannot change their own password: they ask the clinic, and a secretary or admin sets a new one
///     (ResetPasswordAsync), which also ends every open session of the patient.
/// </summary>
// ───── Value reference ─────
// patientSearch       = filters + paging sent by the client (name, phone, free text, page, sort)
// patientFilter       = final WHERE condition built from patientSearch
// pagedPatients       = final page of patients returned to the client
// patientAccount      = the User row (name, login phone, password) of the patient
// savedPatient        = the Patient row after saving (its Id is known only after SaveChanges)
// guardian            = the adult patient a minor is linked to
// isArchiveList       = true when listing the archive, false for the normal (active) list
public class PatientService(
    IPatientRepository patientRepository,
    IUserRepository userRepository,
    IGenericRepository<Appointment> appointmentRepository,
    IRefreshTokenRepository refreshTokenRepository,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    ICurrentUser currentUser,
    IMapper mapper,
    ILogger<PatientService> logger) : IPatientService
{
    /// <summary>Age from which a patient is an adult (no guardian needed, login phone required).</summary>
    public const int AdultAge = 18;

    /// <summary>Sort keys the client may send in ?sortBy= (case-insensitive). Default: first name.</summary>
    private static readonly Dictionary<string, Expression<Func<Patient, object>>> AllowedSorts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["firstName"] = p => p.User.FirstName,
        ["lastName"] = p => p.User.LastName,
        ["dateOfBirth"] = p => p.DateOfBirth,
        ["createdAt"] = p => p.User.CreatedAt,
        ["archivedAt"] = p => p.ArchivedAt!
    };

    public Task<PagedResult<PatientDto>> SearchAsync(PatientSearchDto patientSearch, CancellationToken cancellationToken = default)
        => SearchCoreAsync(patientSearch, isArchiveList: false, cancellationToken);

    public Task<PagedResult<PatientDto>> SearchArchiveAsync(PatientSearchDto patientSearch, CancellationToken cancellationToken = default)
        => SearchCoreAsync(patientSearch, isArchiveList: true, cancellationToken);

    private async Task<PagedResult<PatientDto>> SearchCoreAsync(PatientSearchDto patientSearch, bool isArchiveList, CancellationToken cancellationToken)
    {
        // Active list and archive never mix
        Expression<Func<Patient, bool>> patientFilter = p => p.IsArchived == isArchiveList;

        // Free text: every word must match a name part or a phone ("lina haddad", "0791")
        foreach (var searchWord in SplitWords(patientSearch.SearchTerm))
            patientFilter = patientFilter.And(p =>
                p.User.FirstName.Contains(searchWord)
                || (p.User.MiddleName != null && p.User.MiddleName.Contains(searchWord))
                || p.User.LastName.Contains(searchWord)
                || (p.User.PhoneNumber != null && p.User.PhoneNumber.Contains(searchWord))
                || p.NotificationPhoneNumber.Contains(searchWord));

        // Name filter: every word must match a name part
        foreach (var nameWord in SplitWords(patientSearch.Name))
            patientFilter = patientFilter.And(p =>
                p.User.FirstName.Contains(nameWord)
                || (p.User.MiddleName != null && p.User.MiddleName.Contains(nameWord))
                || p.User.LastName.Contains(nameWord));

        if (!string.IsNullOrWhiteSpace(patientSearch.PhoneNumber))
        {
            var phonePart = patientSearch.PhoneNumber.Trim();
            patientFilter = patientFilter.And(p =>
                (p.User.PhoneNumber != null && p.User.PhoneNumber.Contains(phonePart))
                || p.NotificationPhoneNumber.Contains(phonePart));
        }

        var patientsQuery = new PagedQuery<Patient>(patientSearch)
        {
            Filter = patientFilter,
            OrderBy = AllowedSorts.ToOrderBy(patientSearch, defaultSort: p => p.User.FirstName)
        };
        patientsQuery.Includes.Add(p => p.User);
        patientsQuery.Includes.Add(p => p.Guardian!.User);

        var pagedPatients = await patientRepository.GetPagedAsync(patientsQuery, cancellationToken);
        return pagedPatients.Map(mapper.Map<PatientDto>);
    }

    public async Task<PatientDetailsDto> GetFileAsync(int patientId, CancellationToken cancellationToken = default)
    {
        var patientFile = await patientRepository.GetFileAsync(patientId, cancellationToken)
            ?? throw new NotFoundException(nameof(Patient), patientId);

        // A patient may open only their own file or a dependent's file
        if (currentUser.Role == UserRole.Patient
            && patientFile.Id != currentUser.PatientId
            && patientFile.GuardianId != currentUser.PatientId)
            throw new ForbiddenException("You can only view your own file or the file of a dependent.");

        return mapper.Map<PatientDetailsDto>(patientFile);
    }

    public async Task<IReadOnlyList<FamilyMemberDto>> GetMyFamilyAsync(CancellationToken cancellationToken = default)
    {
        var myPatientId = currentUser.PatientId
            ?? throw new ForbiddenException("Only patients have a family list.");

        var patientWithDependents = await patientRepository.GetWithDependentsAsync(myPatientId, cancellationToken)
            ?? throw new NotFoundException(nameof(Patient), myPatientId);

        // familyMembers = final dropdown list: me first, then my active dependents A→Z
        var myself = mapper.Map<FamilyMemberDto>(patientWithDependents);
        myself.IsSelf = true;

        var familyMembers = new List<FamilyMemberDto> { myself };
        familyMembers.AddRange(patientWithDependents.Dependents
            .OrderBy(d => d.User.FirstName)
            .Select(mapper.Map<FamilyMemberDto>));

        return familyMembers;
    }

    public Task<PatientDetailsDto> GetMyFileAsync(CancellationToken cancellationToken = default)
    {
        var myPatientId = currentUser.PatientId
            ?? throw new ForbiddenException("Only patients have a patient file.");

        return GetFileAsync(myPatientId, cancellationToken);
    }

    public async Task<PatientDetailsDto> CreateAsync(CreatePatientDto createPatientDto, CancellationToken cancellationToken = default)
    {
        var isMinor = AgeOn(createPatientDto.DateOfBirth) < AdultAge;
        var phoneNumber = NormalizePhone(createPatientDto.PhoneNumber);

        if (!isMinor && phoneNumber is null)
            throw new ValidationException(nameof(createPatientDto.PhoneNumber), "A login phone number is required for adult patients.");
        if (!string.IsNullOrEmpty(createPatientDto.Password) && phoneNumber is null)
            throw new ValidationException(nameof(createPatientDto.Password), "A password can only be set together with a phone number.");

        await EnsurePhoneIsFreeAsync(phoneNumber, exceptUserId: null, cancellationToken);
        var guardian = await LoadGuardianAsync(createPatientDto.GuardianId, patientId: null, isMinor, cancellationToken);

        var patientAccount = mapper.Map<User>(createPatientDto);
        patientAccount.PhoneNumber = phoneNumber;
        patientAccount.Role = UserRole.Patient;
        if (!string.IsNullOrEmpty(createPatientDto.Password))
            patientAccount.PasswordHash = passwordHasher.HashPassword(patientAccount, createPatientDto.Password);

        var savedPatient = mapper.Map<Patient>(createPatientDto);
        savedPatient.User = patientAccount;
        savedPatient.Guardian = guardian;
        ApplyNotificationPhone(savedPatient, NormalizePhone(createPatientDto.NotificationPhoneNumber), isMinor);

        await patientRepository.AddAsync(savedPatient, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Patient {PatientId} registered by user {UserId}", savedPatient.Id, currentUser.UserId);
        return await GetFileAsync(savedPatient.Id, cancellationToken);
    }

    public async Task<PatientDetailsDto> UpdateAsync(int patientId, UpdatePatientDto updatePatientDto, CancellationToken cancellationToken = default)
    {
        var savedPatient = await LoadActivePatientAsync(patientId, cancellationToken);

        var isMinor = AgeOn(updatePatientDto.DateOfBirth) < AdultAge;
        var phoneNumber = NormalizePhone(updatePatientDto.PhoneNumber);

        if (!isMinor && phoneNumber is null)
            throw new ValidationException(nameof(updatePatientDto.PhoneNumber), "A login phone number is required for adult patients.");
        if (phoneNumber is null && savedPatient.User.PasswordHash is not null)
            throw new BusinessRuleException("This patient can sign in; the login phone number cannot be removed.");

        await EnsurePhoneIsFreeAsync(phoneNumber, exceptUserId: savedPatient.UserId, cancellationToken);
        var guardian = await LoadGuardianAsync(updatePatientDto.GuardianId, patientId, isMinor, cancellationToken);

        mapper.Map(updatePatientDto, savedPatient.User);
        savedPatient.User.PhoneNumber = phoneNumber;
        mapper.Map(updatePatientDto, savedPatient);
        savedPatient.Guardian = guardian;

        // A new custom number replaces the old one; otherwise keep a custom number, or follow the new default
        var customNotificationPhone = NormalizePhone(updatePatientDto.NotificationPhoneNumber)
            ?? (savedPatient.HasCustomNotificationPhone ? savedPatient.NotificationPhoneNumber : null);
        ApplyNotificationPhone(savedPatient, customNotificationPhone, isMinor);
        await UpdateDependentsPhoneAsync(savedPatient, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Patient {PatientId} updated by user {UserId}", patientId, currentUser.UserId);
        return await GetFileAsync(patientId, cancellationToken);
    }

    public async Task EnableLoginAsync(int patientId, CreatePatientLoginDto createPatientLoginDto, CancellationToken cancellationToken = default)
    {
        EnsureRouteIdMatchesBody(patientId, createPatientLoginDto.PatientId);

        var savedPatient = await LoadActivePatientAsync(patientId, cancellationToken);

        if (savedPatient.User.PasswordHash is not null)
            throw new ConflictException("This patient can already sign in.");

        var phoneNumber = NormalizePhone(createPatientLoginDto.PhoneNumber)!;
        await EnsurePhoneIsFreeAsync(phoneNumber, exceptUserId: savedPatient.UserId, cancellationToken);

        savedPatient.User.PhoneNumber = phoneNumber;
        savedPatient.User.PasswordHash = passwordHasher.HashPassword(savedPatient.User, createPatientLoginDto.Password);
        savedPatient.User.IsActive = true;

        // An adult without a custom number now gets notifications on the new login phone
        if (!savedPatient.HasCustomNotificationPhone)
            ApplyNotificationPhone(savedPatient, customNotificationPhone: null, savedPatient.IsMinor);
        await UpdateDependentsPhoneAsync(savedPatient, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Login enabled for patient {PatientId} by user {UserId}", patientId, currentUser.UserId);
    }

    public async Task ResetPasswordAsync(int patientId, ResetPatientPasswordDto resetPasswordDto, CancellationToken cancellationToken = default)
    {
        var savedPatient = await LoadActivePatientAsync(patientId, cancellationToken);
        if (savedPatient.User.PasswordHash is null)
            throw new BusinessRuleException("This patient cannot sign in yet. Use \"Enable login\" to give them a phone and a password.");

        savedPatient.User.PasswordHash = passwordHasher.HashPassword(savedPatient.User, resetPasswordDto.NewPassword);

        // The old password may be known by someone else (lost phone, shared password): end every open session
        var revokedAt = DateTime.UtcNow;
        foreach (var activeToken in await refreshTokenRepository.GetActiveByUserAsync(savedPatient.UserId, cancellationToken))
            activeToken.RevokedAt = revokedAt;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Password of patient {PatientId} set by user {UserId}; all patient sessions ended", patientId, currentUser.UserId);
    }

    public async Task<PatientDetailsDto> LinkGuardianAsync(int patientId, LinkGuardianDto linkGuardianDto, CancellationToken cancellationToken = default)
    {
        EnsureRouteIdMatchesBody(patientId, linkGuardianDto.PatientId);

        var savedPatient = await LoadActivePatientAsync(patientId, cancellationToken);

        savedPatient.Guardian = await LoadGuardianAsync(linkGuardianDto.GuardianId, patientId, savedPatient.IsMinor, cancellationToken);

        if (!savedPatient.HasCustomNotificationPhone)
            ApplyNotificationPhone(savedPatient, customNotificationPhone: null, savedPatient.IsMinor);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetFileAsync(patientId, cancellationToken);
    }

    public async Task<PatientDetailsDto> UpdateNotificationPhoneAsync(int patientId, UpdateNotificationPhoneDto updateNotificationPhoneDto, CancellationToken cancellationToken = default)
    {
        EnsureRouteIdMatchesBody(patientId, updateNotificationPhoneDto.PatientId);

        var savedPatient = await LoadActivePatientAsync(patientId, cancellationToken);

        var customNotificationPhone = updateNotificationPhoneDto.ResetToDefault
            ? null
            : NormalizePhone(updateNotificationPhoneDto.NotificationPhoneNumber)
              ?? throw new ValidationException(nameof(updateNotificationPhoneDto.NotificationPhoneNumber),
                  "Enter a phone number, or choose reset to default.");

        ApplyNotificationPhone(savedPatient, customNotificationPhone, savedPatient.IsMinor);
        await UpdateDependentsPhoneAsync(savedPatient, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetFileAsync(patientId, cancellationToken);
    }

    public async Task<PatientDetailsDto> ArchiveAsync(int patientId, ArchivePatientDto archivePatientDto, CancellationToken cancellationToken = default)
    {
        var savedPatient = await patientRepository.GetForUpdateAsync(patientId, cancellationToken)
            ?? throw new NotFoundException(nameof(Patient), patientId);

        if (savedPatient.IsArchived)
            throw new ConflictException("This patient is already in the archive.");

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (await appointmentRepository.ExistsAsync(a => a.PatientId == patientId && a.Date >= today
                && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Approved), cancellationToken))
            throw new BusinessRuleException("This patient has upcoming appointments. Cancel or complete them before archiving.");

        if (await patientRepository.ExistsAsync(p => p.GuardianId == patientId && !p.IsArchived, cancellationToken))
            throw new BusinessRuleException("This patient is the guardian of active dependents. Archive them or link them to another guardian first.");

        savedPatient.IsArchived = true;
        savedPatient.ArchivedAt = DateTime.UtcNow;
        savedPatient.ArchivedByUserId = currentUser.UserId;
        savedPatient.ArchiveReason = string.IsNullOrWhiteSpace(archivePatientDto.Reason) ? null : archivePatientDto.Reason.Trim();

        // Archived patients cannot sign in; end any open session now
        savedPatient.User.IsActive = false;
        var revokedAt = DateTime.UtcNow;
        foreach (var activeToken in await refreshTokenRepository.GetActiveByUserAsync(savedPatient.UserId, cancellationToken))
            activeToken.RevokedAt = revokedAt;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Patient {PatientId} archived by user {UserId}", patientId, currentUser.UserId);
        return await GetFileAsync(patientId, cancellationToken);
    }

    public async Task<PatientDetailsDto> RestoreAsync(int patientId, CancellationToken cancellationToken = default)
    {
        var savedPatient = await patientRepository.GetForUpdateAsync(patientId, cancellationToken)
            ?? throw new NotFoundException(nameof(Patient), patientId);

        if (!savedPatient.IsArchived)
            throw new ConflictException("This patient is not in the archive.");

        savedPatient.IsArchived = false;
        savedPatient.ArchivedAt = null;
        savedPatient.ArchivedByUserId = null;
        savedPatient.ArchiveReason = null;
        savedPatient.User.IsActive = true;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Patient {PatientId} restored from the archive by user {UserId}", patientId, currentUser.UserId);
        return await GetFileAsync(patientId, cancellationToken);
    }

    /// <summary>Loads a patient for editing; archived patients must be restored first.</summary>
    private async Task<Patient> LoadActivePatientAsync(int patientId, CancellationToken cancellationToken)
    {
        var savedPatient = await patientRepository.GetForUpdateAsync(patientId, cancellationToken)
            ?? throw new NotFoundException(nameof(Patient), patientId);

        return savedPatient.IsArchived
            ? throw new BusinessRuleException("This patient is in the archive. Restore the patient before making changes.")
            : savedPatient;
    }

    /// <summary>
    /// Sets NotificationPhoneNumber: the custom number when given, else the default
    /// (adult → own login phone, minor → guardian's notification phone, or own phone when the minor has one and no guardian).
    /// </summary>
    private static void ApplyNotificationPhone(Patient patient, string? customNotificationPhone, bool isMinor)
    {
        var defaultPhone = isMinor && patient.Guardian is not null
            ? patient.Guardian.NotificationPhoneNumber
            : patient.User.PhoneNumber;

        var notificationPhone = customNotificationPhone ?? defaultPhone
            ?? throw new ValidationException(nameof(Patient.NotificationPhoneNumber),
                "A notification phone number is required (own phone, guardian's phone or a custom number).");

        patient.NotificationPhoneNumber = notificationPhone;
        patient.HasCustomNotificationPhone = customNotificationPhone is not null && customNotificationPhone != defaultPhone;
    }

    /// <summary>Dependents that use the default number follow their guardian's notification phone.</summary>
    private async Task UpdateDependentsPhoneAsync(Patient guardian, CancellationToken cancellationToken)
    {
        foreach (var dependent in await patientRepository.GetDependentsUsingDefaultPhoneAsync(guardian.Id, cancellationToken))
            if (dependent.IsMinor)
                dependent.NotificationPhoneNumber = guardian.NotificationPhoneNumber;
    }

    /// <summary>Loads and checks the guardian. Minors must have one; a guardian must be another adult patient.</summary>
    private async Task<Patient?> LoadGuardianAsync(int? guardianId, int? patientId, bool isMinor, CancellationToken cancellationToken)
    {
        if (guardianId is null)
            return isMinor
                ? throw new ValidationException("GuardianId", "A guardian is required for patients under 18.")
                : null;

        if (guardianId == patientId)
            throw new ValidationException("GuardianId", "A patient cannot be their own guardian.");

        var guardian = await patientRepository.GetForUpdateAsync(guardianId.Value, cancellationToken)
            ?? throw new NotFoundException("Guardian", guardianId.Value);

        if (guardian.IsMinor)
            throw new BusinessRuleException("A guardian must be an adult (18 or older).");
        if (guardian.IsArchived)
            throw new BusinessRuleException("The chosen guardian is in the archive. Restore the guardian first.");

        return guardian;
    }

    private async Task EnsurePhoneIsFreeAsync(string? phoneNumber, int? exceptUserId, CancellationToken cancellationToken)
    {
        if (phoneNumber is null)
            return;

        if (await userRepository.ExistsAsync(u => u.PhoneNumber == phoneNumber && u.Id != exceptUserId, cancellationToken))
            throw new ConflictException("This phone number is already used by another account.");
    }

    private static void EnsureRouteIdMatchesBody(int routePatientId, int bodyPatientId)
    {
        if (routePatientId != bodyPatientId)
            throw new ValidationException("PatientId", "The patient id in the body does not match the URL.");
    }

    private static string? NormalizePhone(string? phoneNumber)
        => string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber.Trim();

    private static IEnumerable<string> SplitWords(string? text)
        => string.IsNullOrWhiteSpace(text)
            ? []
            : text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5);

    private static int AgeOn(DateOnly dateOfBirth)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var age = today.Year - dateOfBirth.Year;
        return dateOfBirth > today.AddYears(-age) ? age - 1 : age;
    }
}
