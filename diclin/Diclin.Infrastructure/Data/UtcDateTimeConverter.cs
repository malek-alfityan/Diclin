using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Diclin.Infrastructure.Data;

/// <summary>
/// Every DateTime column holds a UTC moment (the code always writes DateTime.UtcNow / BookingRules.ToUtc).
/// SQL Server's datetime2 does not remember that, so values read back had Kind = Unspecified and were sent as
/// "2026-11-29T19:02:23" (no "Z"): a browser reads that as LOCAL time — 3 hours off in Jordan.
/// This converter marks values read from the database as UTC (JSON then shows "...Z") and stores any Local value
/// converted to UTC. Registered for all DateTime / DateTime? properties in ClinicDbContext.ConfigureConventions.
/// </summary>
public class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    toDatabase => toDatabase.Kind == DateTimeKind.Local ? toDatabase.ToUniversalTime() : toDatabase,
    fromDatabase => DateTime.SpecifyKind(fromDatabase, DateTimeKind.Utc));
