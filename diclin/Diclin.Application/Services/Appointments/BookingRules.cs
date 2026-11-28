namespace Diclin.Application.Services.Appointments;

/// <summary>
/// The clinic's booking settings in one place. Change a value here and every service follows it.
/// Used by: AppointmentService, DentistScheduleService, PublicScheduleService.
/// </summary>
public static class BookingRules
{
    /// <summary>How far ahead appointments can be booked and free slots looked up.</summary>
    public const int MaxDaysAhead = 90;

    /// <summary>Longest date range one public-schedule request may cover.</summary>
    public const int PublicScheduleMaxDays = 31;

    /// <summary>First day of "this week" for the Weekly filter.</summary>
    public const DayOfWeek WeekStartDay = DayOfWeek.Saturday;

    /// <summary>A patient may have at most this many requests waiting for approval (stops spam booking).</summary>
    public const int MaxPendingRequestsPerPatient = 3;

    /// <summary>A patient request must start at least this many minutes from now.</summary>
    public const int MinMinutesBeforeRequest = 30;

    /// <summary>A patient may cancel a confirmed appointment online only this long before it starts (later: call the clinic).</summary>
    public static readonly TimeSpan PatientCancelNotice = TimeSpan.FromHours(24);

    /// <summary>Reminders sent before an approved appointment.</summary>
    public static readonly TimeSpan FirstReminderBefore = TimeSpan.FromHours(24);
    public static readonly TimeSpan SecondReminderBefore = TimeSpan.FromHours(1);

    /// <summary>Today in the clinic's time zone (the server's local time).</summary>
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Current time of day in the clinic's time zone.</summary>
    public static TimeOnly NowTime => TimeOnly.FromDateTime(DateTime.Now);

    /// <summary>Converts a clinic date + time (local) to UTC, for notification scheduling.</summary>
    public static DateTime ToUtc(DateOnly date, TimeOnly time)
        => date.ToDateTime(time, DateTimeKind.Local).ToUniversalTime();

    /// <summary>First day of the week that contains <paramref name="date"/>.</summary>
    public static DateOnly StartOfWeek(DateOnly date)
        => date.AddDays(-(((int)date.DayOfWeek - (int)WeekStartDay + 7) % 7));
}
