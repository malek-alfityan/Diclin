namespace Diclin.Application.Common.Exceptions;

/// <summary>
/// Base class of every expected, business-level error the services throw on purpose.
/// Used by: Services throw its subclasses; the central exception middleware (Diclin.Api, phase 3) catches them.
/// Used for: Turning each error type into the right HTTP status with a safe message.
/// Any exception that is NOT an AppException is treated as an unexpected 500 and its details are hidden from the client.
/// </summary>
public abstract class AppException(string message) : Exception(message)
{
    /// <summary>Short machine-readable code the client can switch on (e.g. "not_found").</summary>
    public abstract string ErrorCode { get; }
}

/// <summary>
/// The requested record does not exist (→ 404).
/// Example: throw new NotFoundException(nameof(Appointment), appointmentId);
/// </summary>
public class NotFoundException(string entityName, object key)
    : AppException($"{entityName} with id '{key}' was not found.")
{
    public override string ErrorCode => "not_found";
}

/// <summary>
/// Input is invalid beyond what DTO attributes can check (→ 400), with errors per field.
/// Example: throw new ValidationException(nameof(dto.EndTime), "End time must be after start time.");
/// </summary>
public class ValidationException : AppException
{
    /// <summary>Field name → list of error messages for that field.</summary>
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public ValidationException(IReadOnlyDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.")
        => Errors = errors;

    public ValidationException(string fieldName, string errorMessage)
        : this(new Dictionary<string, string[]> { [fieldName] = [errorMessage] }) { }

    public override string ErrorCode => "validation_failed";
}

/// <summary>
/// A clinic rule blocks the action (→ 422), e.g. checking in too early or approving a cancelled appointment.
/// </summary>
public class BusinessRuleException(string message) : AppException(message)
{
    public override string ErrorCode => "business_rule_violation";
}

/// <summary>
/// The action clashes with existing data (→ 409), e.g. a booked time slot or a phone number already in use.
/// </summary>
public class ConflictException(string message) : AppException(message)
{
    public override string ErrorCode => "conflict";
}

/// <summary>
/// The user is not signed in or the credentials are wrong (→ 401).
/// </summary>
public class UnauthorizedException(string message = "Invalid credentials.") : AppException(message)
{
    public override string ErrorCode => "unauthorized";
}

/// <summary>
/// The user is signed in but may not touch this record (→ 403), e.g. a patient opening another patient's invoice.
/// </summary>
public class ForbiddenException(string message = "You do not have permission to perform this action.")
    : AppException(message)
{
    public override string ErrorCode => "forbidden";
}
