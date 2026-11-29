using Diclin.Application.Common.Exceptions;
using Diclin.Application.Services.Appointments;

namespace Diclin.Application.Common.Paging;

/// <summary>
/// Turns a fromDate/toDate filter typed in clinic local days into a UTC range for columns saved in UTC
/// (visit dates, invoice issue dates, payment dates).
/// Used by: TreatmentService, BillingService list filters.
/// FromUtc = start of fromDate; BeforeUtc = start of the day AFTER toDate (so the whole last day is included).
/// </summary>
// ───── Value reference ─────
// fromUtc    = first moment to include (UTC), null = no lower limit
// beforeUtc  = first moment NOT included (UTC), null = no upper limit
public readonly record struct LocalDateRange(DateTime? FromUtc, DateTime? BeforeUtc)
{
    /// <summary>Longest range a list may ask for (one year).</summary>
    public const int MaxDays = 366;

    /// <summary>Checks the range (to ≥ from, at most MaxDays) and converts it. Field names are used in the 400 response.</summary>
    public static LocalDateRange FromLocalDays(DateOnly? fromDate, DateOnly? toDate, string toDateFieldName = "ToDate")
    {
        if (fromDate is not null && toDate is not null)
        {
            if (toDate < fromDate)
                throw new ValidationException(toDateFieldName, "ToDate must be on or after FromDate.");
            if (toDate.Value.DayNumber - fromDate.Value.DayNumber > MaxDays)
                throw new ValidationException(toDateFieldName, $"The date range can be at most {MaxDays} days.");
        }

        var fromUtc = fromDate is null ? (DateTime?)null : BookingRules.ToUtc(fromDate.Value, TimeOnly.MinValue);
        var beforeUtc = toDate is null ? (DateTime?)null : BookingRules.ToUtc(toDate.Value.AddDays(1), TimeOnly.MinValue);
        return new LocalDateRange(fromUtc, beforeUtc);
    }
}
