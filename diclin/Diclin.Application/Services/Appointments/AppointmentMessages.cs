namespace Diclin.Application.Services.Appointments;

/// <summary>
/// Texts of the notifications sent to patients about their appointments (Arabic, shown in the app or sent by SMS).
/// Used by: AppointmentService when an appointment is approved, rejected or reminded.
/// Edit the wording here only; {0} = dentist name, {1} = date (yyyy-MM-dd), {2} = time (HH:mm), {3} = reason.
/// </summary>
public static class AppointmentMessages
{
    public const string Approved = "تم تأكيد موعدك مع الطبيب {0} يوم {1} الساعة {2}.";
    public const string Rejected = "نعتذر، لم تتم الموافقة على طلب موعدك مع الطبيب {0} يوم {1} الساعة {2}. السبب: {3}";
    public const string Reminder24Hours = "تذكير: لديك موعد غداً مع الطبيب {0} يوم {1} الساعة {2}.";
    public const string Reminder1Hour = "تذكير: موعدك مع الطبيب {0} بعد ساعة، الساعة {2}.";
}
