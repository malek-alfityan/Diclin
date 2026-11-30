using Diclin.Application.Services.Notifications;
using Diclin.Infrastructure.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Diclin.Infrastructure.Messaging;

/// <summary>
/// Background job that sends due notifications (24 h / 1 h reminders, scheduled messages, recall SMS).
/// Used by: Diclin.Api only (registered by AddNotificationWorker), so the MVC portals never send twice.
/// Every <see cref="NotificationSettings.DispatchIntervalSeconds"/> it opens a new DI scope and runs
/// NotificationDispatcher.DispatchDueAsync. While a round returns a full batch (more are waiting), the next batch runs at once.
/// An error in one round is logged and the next round runs normally. Every round updates NotificationWorkerStatus
/// (shown by /health/details).
/// </summary>
// ───── Value reference ─────
// dispatchTimer = ticks every DispatchIntervalSeconds
// handledCount  = notifications handled in one batch
public class NotificationDispatchWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<NotificationSettings> notificationSettings,
    NotificationWorkerStatus workerStatus,
    ILogger<NotificationDispatchWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(5, notificationSettings.Value.DispatchIntervalSeconds));
        logger.LogInformation("Notification worker started (every {Seconds} s)", interval.TotalSeconds);
        workerStatus.MarkStarted();

        using var dispatchTimer = new PeriodicTimer(interval);
        do
        {
            try
            {
                int handledCount;
                do
                {
                    await using var dispatchScope = scopeFactory.CreateAsyncScope();
                    var dispatcher = dispatchScope.ServiceProvider.GetRequiredService<INotificationDispatcher>();
                    handledCount = await dispatcher.DispatchDueAsync(stoppingToken);
                }
                while (handledCount == NotificationRules.DispatchBatchSize && !stoppingToken.IsCancellationRequested);   // full batch: more are waiting

                workerStatus.MarkSuccess();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception roundException)
            {
                logger.LogError(roundException, "Notification worker round failed; trying again next round");
                workerStatus.MarkFailure(roundException.GetType().Name);   // no message or stack trace in the health report
            }
        }
        while (await dispatchTimer.WaitForNextTickAsync(stoppingToken));
    }
}

/// <summary>
/// "Notifications" section of appsettings.json.
/// Used by: NotificationDispatchWorker.
/// </summary>
public class NotificationSettings
{
    public const string SectionName = "Notifications";

    /// <summary>false = the API does not send anything in the background (e.g. while testing).</summary>
    public bool WorkerEnabled { get; set; } = true;

    /// <summary>Seconds between two sending rounds (default 60, at least 5).</summary>
    public int DispatchIntervalSeconds { get; set; } = 60;
}
