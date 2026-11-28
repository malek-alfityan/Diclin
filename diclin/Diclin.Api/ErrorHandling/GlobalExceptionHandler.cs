using Diclin.Application.Common.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.ErrorHandling;

/// <summary>
/// Central exception handler: the ONLY place that turns exceptions into HTTP error responses.
/// Used by: The ASP.NET Core pipeline (app.UseExceptionHandler) for every request.
/// Used for:
///   - Expected errors (AppException subclasses thrown by services) → matching 4xx status with their safe message.
///   - Unexpected errors (anything else: bugs, database down...) → 500 with a generic message.
///     The real exception is written to the log only, never sent to the client.
/// Every response carries a traceId that is also written in the log line, so a reported error can be found in the logs.
/// Controllers and services never need try/catch for error responses.
/// </summary>
// ───── Value reference ─────
// statusCode      = HTTP status chosen for the exception (404, 400, 422, 409, 401, 403 or 500)
// problemDetails  = final error body sent to the client (RFC 7807 format)
// isUnexpected    = true when the exception is not an AppException → logged as Error, message hidden
public class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>Message shown to the client for every unexpected error.</summary>
    public const string UnexpectedErrorMessage = "An unexpected error occurred. Please try again later.";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // Client closed the connection: nothing to answer, not an error
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation("Request {Method} {Path} was cancelled by the client.",
                httpContext.Request.Method, httpContext.Request.Path);
            return true;
        }

        var statusCode = ErrorStatusCodes.FromException(exception);
        var isUnexpected = exception is not AppException;

        if (isUnexpected)
            logger.LogError(exception, "Unhandled exception for {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);
        else
            logger.LogWarning("{ExceptionType} for {Method} {Path}: {Message}",
                exception.GetType().Name, httpContext.Request.Method, httpContext.Request.Path, exception.Message);

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = ErrorStatusCodes.Title(statusCode),
            Detail = isUnexpected ? UnexpectedErrorMessage : exception.Message,
            Instance = httpContext.Request.Path
        };

        if (exception is AppException appException)
            problemDetails.Extensions["errorCode"] = appException.ErrorCode;

        if (exception is ValidationException validationException)
            problemDetails.Extensions["errors"] = validationException.Errors;

        httpContext.Response.StatusCode = statusCode;

        // traceId is added for every error body in ProblemDetailsSetup.AddDiclinProblemDetails
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problemDetails,
            Exception = exception
        });
    }
}
