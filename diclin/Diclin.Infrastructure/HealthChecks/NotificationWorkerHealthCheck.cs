using Diclin.Infrastructure.Messaging;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Diclin.Infrastructure.HealthChecks;

/// <summary>
/// Last known state of the background notification worker (written by NotificationDispatchWorker after every round).
/// Used by: NotificationDispatchWorker (writes), NotificationWorkerHealthCheck (reads). Registered as a singleton.
/// </summary>
// ───── Value reference ─────
// LastRoundAtUtc    = moment the last round finished (successful or not)
// LastSuccessAtUtc  = moment the last round finished without an error
// LastError         = short error text of the last failed round (no stack trace)
public class NotificationWorkerStatus
{
    private readonly Lock _statusLock = new();

    public DateTime? StartedAtUtc { get; private set; }
    public DateTime? LastRoundAtUtc { get; private set; }
    public DateTime? LastSuccessAtUtc { get; private set; }
    public string? LastError { get; private set; }

    public void MarkStarted() { lock (_statusLock) StartedAtUtc = DateTime.UtcNow; }

    public void MarkSuccess()
    {
        lock (_statusLock)
        {
            LastRoundAtUtc = LastSuccessAtUtc = DateTime.UtcNow;
            LastError = null;
        }
    }

    public void MarkFailure(string error)
    {
        lock (_statusLock)
        {
            LastRoundAtUtc = DateTime.UtcNow;
            LastError = error;
        }
    }
}

/// <summary>
/// Health of the background notification worker (reminders and SMS).
/// Used by: /health/details (admin only).
/// Rules:
///   - Worker turned off in settings (Notifications:WorkerEnabled = false) → Healthy with "disabled" (nothing to watch).
///   - Last successful round within 3 intervals → Healthy.
///   - Started but no successful round for 3 intervals (or never) → Degraded: reminders may be late. The API keeps working.
/// </summary>
// ───── Value reference ─────
// allowedSilence = 3 × DispatchIntervalSeconds: how long the worker may stay without a successful round
public class NotificationWorkerHealthCheck(NotificationWorkerStatus workerStatus, IOptions<NotificationSettings> notificationSettings) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var settings = notificationSettings.Value;
        if (!settings.WorkerEnabled)
            return Task.FromResult(HealthCheckResult.Healthy("Notification worker is disabled in settings."));

        var allowedSilence = TimeSpan.FromSeconds(Math.Max(5, settings.DispatchIntervalSeconds) * 3);
        var details = new Dictionary<string, object>
        {
            ["lastSuccessAtUtc"] = workerStatus.LastSuccessAtUtc?.ToString("O") ?? "never",
            ["intervalSeconds"] = settings.DispatchIntervalSeconds
        };

        var lastGoodMoment = workerStatus.LastSuccessAtUtc ?? workerStatus.StartedAtUtc;
        if (lastGoodMoment is null)
            return Task.FromResult(HealthCheckResult.Degraded("Notification worker has not started yet.", data: details));
        if (DateTime.UtcNow - lastGoodMoment.Value > allowedSilence)
            return Task.FromResult(HealthCheckResult.Degraded(
                $"No successful sending round for more than {allowedSilence.TotalSeconds:0} seconds. Last error: {workerStatus.LastError ?? "none"}.",
                data: details));

        return Task.FromResult(HealthCheckResult.Healthy("Notification worker is sending normally.", details));
    }
}
