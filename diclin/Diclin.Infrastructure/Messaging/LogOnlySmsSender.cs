using Diclin.Application.Interfaces.Messaging;
using Microsoft.Extensions.Logging;

namespace Diclin.Infrastructure.Messaging;

/// <summary>
/// Development SMS sender: writes the SMS to the log instead of sending it (no provider chosen yet, so nothing costs money).
/// Used by: NotificationDispatcher through ISmsSender.
/// To go live, add a class for the chosen provider (Twilio, a local Jordanian provider, ...) that implements ISmsSender
/// and register it in DependencyInjection.AddInfrastructure instead of this one. Nothing else changes.
/// The phone number is masked in the log (only the last 3 digits are shown).
/// </summary>
// ───── Value reference ─────
// maskedPhone = phone number with all but the last 3 digits hidden, for the log
public class LogOnlySmsSender(ILogger<LogOnlySmsSender> logger) : ISmsSender
{
    public Task<SmsSendResult> SendAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
    {
        var maskedPhone = phoneNumber.Length <= 3 ? "***" : new string('*', phoneNumber.Length - 3) + phoneNumber[^3..];
        logger.LogInformation("SMS (log only, not really sent) to {MaskedPhone}: {Message}", maskedPhone, message);
        return Task.FromResult(SmsSendResult.Ok());
    }
}
