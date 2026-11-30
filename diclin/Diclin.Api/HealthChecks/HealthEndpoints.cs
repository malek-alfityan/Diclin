using System.Text.Json;
using Diclin.Api.Security;
using Diclin.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Diclin.Api.HealthChecks;

/// <summary>
/// Health endpoints (not versioned, not in Swagger):
///   GET /health/live     anonymous   is the process running? (no checks run)               → {"status":"Healthy"}
///   GET /health/ready    anonymous   can it serve requests? (database answers)              → {"status":"Healthy"} / 503
///   GET /health/details  ADMIN ONLY  every check: database + notification worker, durations, short descriptions
/// Rules:
///   - Public endpoints show only the overall status: no check names, timings or messages for strangers.
///   - Even the admin report shows no exception text or stack trace (the details are in the log).
///   - Status codes: Healthy and Degraded → 200, Unhealthy → 503 (what hosting/monitoring tools expect).
/// Used by: Program.cs (MapDiclinHealthChecks).
/// </summary>
// ───── Value reference ─────
// healthReport = result of the checks that ran for one request
public static class HealthEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static WebApplication MapDiclinHealthChecks(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = _ => false,                 // only "the process answers"
            ResponseWriter = WriteStatusOnlyAsync
        }).AllowAnonymous();

        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(DependencyInjection.ReadyHealthTag),
            ResponseWriter = WriteStatusOnlyAsync
        }).AllowAnonymous();

        app.MapHealthChecks("/health/details", new HealthCheckOptions
        {
            ResponseWriter = WriteDetailsAsync
        }).RequireAuthorization(AuthorizationPolicies.AdminOnly);

        return app;
    }

    private static Task WriteStatusOnlyAsync(HttpContext httpContext, HealthReport healthReport)
    {
        httpContext.Response.ContentType = "application/json";
        return httpContext.Response.WriteAsync(JsonSerializer.Serialize(new { status = healthReport.Status.ToString() }, JsonOptions));
    }

    private static Task WriteDetailsAsync(HttpContext httpContext, HealthReport healthReport)
    {
        httpContext.Response.ContentType = "application/json";
        var detailsBody = new
        {
            status = healthReport.Status.ToString(),
            totalDurationMs = Math.Round(healthReport.TotalDuration.TotalMilliseconds, 1),
            checkedAtUtc = DateTime.UtcNow,
            checks = healthReport.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 1),
                description = entry.Value.Description
                              ?? (entry.Value.Status == HealthStatus.Healthy ? "OK" : "Check failed (see the log)."),
                data = entry.Value.Data.Count == 0 ? null : entry.Value.Data
            })
        };
        return httpContext.Response.WriteAsync(JsonSerializer.Serialize(detailsBody, JsonOptions));
    }
}
