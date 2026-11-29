namespace Diclin.Application.Services.Notifications;

/// <summary>
/// Every number of the notifications module in one place.
/// Used by: NotificationService, NotificationDispatcher.
/// </summary>
public static class NotificationRules
{
    /// <summary>Check-up recall goes to patients whose last visit is older than this many months.</summary>
    public const int RecallAfterMonths = 6;

    /// <summary>A patient who got a recall in the last 30 days is skipped, so pressing the button twice never spams anyone.</summary>
    public static readonly TimeSpan RecallRepeatBlock = TimeSpan.FromDays(30);

    /// <summary>SMS sending is tried at most 3 times, 5 minutes apart, before the notification is marked Failed.</summary>
    public const int MaxSendAttempts = 3;
    public static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(5);

    /// <summary>The background sender handles at most this many notifications per round.</summary>
    public const int DispatchBatchSize = 50;

    /// <summary>A manual message can be scheduled at most 90 days ahead.</summary>
    public static readonly TimeSpan MaxScheduleAhead = TimeSpan.FromDays(90);
}

/// <summary>
/// Texts of the notifications module (English, like every text of the system). {0} = patient name.
/// Used by: NotificationService.SendCheckupRecallAsync.
/// </summary>
public static class NotificationMessages
{
    public const string CheckupRecall =
        "Hello {0}, it has been more than 6 months since your last visit to Diclin. Please book a check-up from the app or call the clinic.";
}
