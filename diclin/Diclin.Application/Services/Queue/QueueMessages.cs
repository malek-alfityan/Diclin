namespace Diclin.Application.Services.Queue;

/// <summary>
/// Texts the queue sends to patients (English, like every text of the system).
/// Used by: QueueService.DelayNoticeAsync. Placeholders: {0} = dentist name, {1} = minutes.
/// </summary>
public static class QueueMessages
{
    public const string DentistDelayed = "Sorry, Dr. {0} is running about {1} minutes late today. Thank you for your patience.";
}
