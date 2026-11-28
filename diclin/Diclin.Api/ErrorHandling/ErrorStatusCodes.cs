using Diclin.Application.Common.Exceptions;

namespace Diclin.Api.ErrorHandling;

/// <summary>
/// One table that maps each Application exception type to its HTTP status code and title.
/// Used by: GlobalExceptionHandler.
/// Used for: Keeping HTTP knowledge in the API layer; the Application layer only throws typed exceptions.
/// To support a new exception type, add one line here.
/// </summary>
public static class ErrorStatusCodes
{
    public static int FromException(Exception exception) => exception switch
    {
        NotFoundException      => StatusCodes.Status404NotFound,
        ValidationException    => StatusCodes.Status400BadRequest,
        BusinessRuleException  => StatusCodes.Status422UnprocessableEntity,
        ConflictException      => StatusCodes.Status409Conflict,
        UnauthorizedException  => StatusCodes.Status401Unauthorized,
        ForbiddenException     => StatusCodes.Status403Forbidden,
        _                      => StatusCodes.Status500InternalServerError
    };

    public static string Title(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest          => "Validation failed",
        StatusCodes.Status401Unauthorized        => "Unauthorized",
        StatusCodes.Status403Forbidden           => "Forbidden",
        StatusCodes.Status404NotFound            => "Not found",
        StatusCodes.Status409Conflict            => "Conflict",
        StatusCodes.Status422UnprocessableEntity => "Business rule violation",
        _                                        => "Server error"
    };
}
