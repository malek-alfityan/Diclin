namespace Diclin.Application.Services.Appointments;

/// <summary>
/// Texts of the notifications sent to patients about their appointments (English, shown in the app or sent by SMS).
/// Used by: AppointmentService when an appointment is approved, rejected or reminded.
/// Edit the wording here only; {0} = dentist name, {1} = date (yyyy-MM-dd), {2} = time (HH:mm), {3} = reason.
/// </summary>
public static class AppointmentMessages
{
    public const string Approved = "Your appointment with Dr. {0} on {1} at {2} is confirmed.";
    public const string Rejected = "Sorry, your appointment request with Dr. {0} on {1} at {2} was not approved. Reason: {3}";
    public const string Reminder24Hours = "Reminder: you have an appointment tomorrow with Dr. {0} on {1} at {2}.";
    public const string Reminder1Hour = "Reminder: your appointment with Dr. {0} is in one hour, at {2}.";
}
