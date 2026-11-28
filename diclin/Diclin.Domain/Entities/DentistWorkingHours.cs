using Diclin.Domain.Common;

namespace Diclin.Domain.Entities;

/// <summary>
/// The dentist's fixed weekly schedule: one row per working day (a missing day = day off).
/// Set once by the dentist from the Dentist portal and changed only when the dentist wants to.
/// Used by: Dentist (sets own hours); booking (Patient, Secretary) reads it.
/// Used for: Calculating free appointment slots (AvailableSlotDto) and rejecting bookings outside working hours.
/// </summary>
public class DentistWorkingHours : BaseEntity
{
    public int DentistId { get; set; }
    public Dentist Dentist { get; set; } = null!;

    /// <summary>Working day. Unique per dentist.</summary>
    public DayOfWeek DayOfWeek { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }
}
