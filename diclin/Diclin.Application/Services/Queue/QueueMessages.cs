namespace Diclin.Application.Services.Queue;

/// <summary>
/// Texts the queue sends to patients (Arabic, as the clinic uses).
/// Used by: QueueService.DelayNoticeAsync. Placeholders: {0} = dentist name, {1} = minutes.
/// </summary>
public static class QueueMessages
{
    public const string DentistDelayed = "نعتذر، الطبيب {0} متأخر حوالي {1} دقيقة عن المواعيد اليوم. شكراً لتفهمك.";
}
