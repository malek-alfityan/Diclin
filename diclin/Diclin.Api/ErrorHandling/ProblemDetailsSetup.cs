using System.Diagnostics;

namespace Diclin.Api.ErrorHandling;

/// <summary>
/// Registers and enables the API's central error handling.
/// Used by: Diclin.Api Program.cs (AddDiclinErrorHandling + UseDiclinErrorHandling).
/// Used for: Making EVERY error response the same shape, whatever produced it:
///   - exceptions (GlobalExceptionHandler),
///   - automatic DTO validation failures from [ApiController] (400),
///   - empty status codes such as an unknown URL (404) or a wrong HTTP method (405).
/// Shape: { type, title, status, detail, instance, errorCode, traceId, errors? }
/// </summary>
// ───── Value reference ─────
// traceId   = id of the request; the same value appears in the log file line → use it to find the error in the logs
// errorCode = short machine-readable code the client can switch on (e.g. "not_found", "validation_failed")
public static class ProblemDetailsSetup
{
    public static IServiceCollection AddDiclinErrorHandling(this IServiceCollection services)
    {
        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
            {
                var problemDetails = context.ProblemDetails;

                // Same id as {TraceId} in the Serilog log lines
                problemDetails.Extensions["traceId"] =
                    Activity.Current?.TraceId.ToString() ?? context.HttpContext.TraceIdentifier;

                // Errors that did not come from an AppException get a code from their status
                if (!problemDetails.Extensions.ContainsKey("errorCode"))
                    problemDetails.Extensions["errorCode"] = ErrorCodeFromStatus(problemDetails.Status);

                problemDetails.Instance ??= context.HttpContext.Request.Path;
            };
        });

        services.AddExceptionHandler<GlobalExceptionHandler>();

        return services;
    }

    /// <summary>Must be the first middleware so it catches errors from everything after it.</summary>
    public static WebApplication UseDiclinErrorHandling(this WebApplication app)
    {
        app.UseExceptionHandler();

        // Turns empty 404/405/401/403 responses into a ProblemDetails body
        app.UseStatusCodePages();

        return app;
    }

    private static string ErrorCodeFromStatus(int? statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest       => "validation_failed",
        StatusCodes.Status401Unauthorized     => "unauthorized",
        StatusCodes.Status403Forbidden        => "forbidden",
        StatusCodes.Status404NotFound         => "not_found",
        StatusCodes.Status405MethodNotAllowed => "method_not_allowed",
        StatusCodes.Status429TooManyRequests  => "too_many_requests",
        _                                     => "server_error"
    };
}
