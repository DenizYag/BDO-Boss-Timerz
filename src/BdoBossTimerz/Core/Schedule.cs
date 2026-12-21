namespace BdoBossTimerz.Core;

public sealed record BossInfo(string Id, string Name);

public sealed record Slot(DayOfWeek Day, TimeOnly Time, IReadOnlyList<string> BossIds);

public sealed record EventDef(string Id, string Name, DateOnly ValidFrom, DateOnly ValidTo,
    IReadOnlyList<string> BossIds, IReadOnlyList<DayOfWeek> Days, IReadOnlyList<TimeOnly> Times, string? Note);

public sealed record Schedule(string Region, TimeZoneInfo TimeZone, DateOnly Updated,
    IReadOnlyDictionary<string, BossInfo> Bosses, IReadOnlyList<Slot> Slots, IReadOnlyList<EventDef> Events);

/// <summary>One spawn time; several bosses at the same time are combined.</summary>
public sealed record BossSpawn(DateTimeOffset At, IReadOnlyList<string> BossNames, bool IsEvent, string? EventName);

public sealed class ScheduleException(string message) : Exception(message);

/// <summary>A due reminder: <see cref="Minutes"/> minutes before <see cref="Spawn"/>.</summary>
public sealed record Reminder(BossSpawn Spawn, int Minutes);
