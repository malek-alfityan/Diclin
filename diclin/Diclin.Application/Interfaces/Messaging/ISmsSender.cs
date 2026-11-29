namespace Diclin.Application.Interfaces.Messaging;

/// <summary>
/// Sends one SMS. Implemented in Infrastructure:
///   LogOnlySmsSender (now) = writes the SMS to the log instead of sending it (no provider chosen yet, no cost);
///   a real provider (Twilio, a local Jordanian provider, ...) later — only that class changes.
/// Used by: NotificationDispatcher (background sending of scheduled notifications).
/// </summary>
public interface ISmsSender
{
    Task<SmsSendResult> SendAsync(string phoneNumber, string message, CancellationToken cancellationToken = default);
}

/// <summary>Result of one SMS: Succeeded, or the provider's error text (saved on the notification as LastError).</summary>
public record SmsSendResult(bool Succeeded, string? Error = null)
{
    public static SmsSendResult Ok() => new(true);
    public static SmsSendResult Failed(string error) => new(false, error);
}
