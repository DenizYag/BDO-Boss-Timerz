namespace BdoBossTimerz.Core;

/// <summary>Computes upcoming spawns. Times are built in the schedule time zone and compared as DateTimeOffset.</summary>
public static class NextBossCalculator
{
    // Upper bound in case the schedule has too few spawns for "count" (e.g. only one distant event).
    private const int MaxDays = 366;

    /// <summary>World and event spawns merged, sorted by time, all with At &gt; now; identical times are combined.</summary>
    public static IReadOnlyList<BossSpawn> Upcoming(Schedule s, DateTimeOffset now, int count)
    {
        if (count <= 0) return [];

        TimeZoneInfo tz = s.TimeZone;
        DateOnly today = Today(s, now);
        var spawns = new Dictionary<DateTimeOffset, Pending>();

        // Days run in order: once a day yields enough spawns, every later day only adds later ones.
        // Week wrap is covered: the search continues while spawns are missing (≥ 8 days for weekly slots).
        for (int d = 0; d < MaxDays && spawns.Count < count; d++)
        {
            DateOnly date = today.AddDays(d);
            DayOfWeek dow = date.DayOfWeek;

            foreach (Slot slot in s.Slots)
                if (slot.Day == dow)
                    Add(ToInstant(date, slot.Time, tz), slot.BossIds, null);

            foreach (EventDef ev in s.Events)
            {
                if (date < ev.ValidFrom || date > ev.ValidTo || !ev.Days.Contains(dow)) continue;
                foreach (TimeOnly time in ev.Times)
                    Add(ToInstant(date, time, tz), ev.BossIds, ev);
            }
        }

        return spawns.OrderBy(p => p.Key).Take(count)
            .Select(p => new BossSpawn(p.Key, p.Value.Names, p.Value.EventName is not null, p.Value.EventName))
            .ToList();

        void Add(DateTimeOffset at, IReadOnlyList<string> ids, EventDef? ev)
        {
            if (at <= now) return;
            if (!spawns.TryGetValue(at, out Pending? p))
                spawns[at] = p = new Pending();
            foreach (string id in ids)
            {
                string name = s.Bosses.TryGetValue(id, out BossInfo? b) ? b.Name : id;
                if (!p.Names.Contains(name)) p.Names.Add(name);
            }
            if (ev is not null)
            {
                if (p.EventName is null) p.EventName = ev.Name;
                else if (!p.EventName.Contains(ev.Name)) p.EventName += ", " + ev.Name;
            }
        }
    }

    /// <summary>Events whose period (validFrom/validTo inclusive, dates in the schedule time zone) includes today.</summary>
    public static IReadOnlyList<EventDef> ActiveEvents(Schedule s, DateTimeOffset now)
    {
        DateOnly today = Today(s, now);
        return s.Events.Where(e => e.ValidFrom <= today && today <= e.ValidTo).ToList();
    }

    private static DateOnly Today(Schedule s, DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, s.TimeZone).DateTime);

    /// <summary>Local time in the zone → instant. Gap (spring) → shifted past the gap; repeated hour (autumn) → first instance.</summary>
    internal static DateTimeOffset ToInstant(DateOnly date, TimeOnly time, TimeZoneInfo tz)
    {
        DateTime local = date.ToDateTime(time, DateTimeKind.Unspecified);
        if (tz.IsInvalidTime(local))
        {
            // Interpret with the offset before the change: 02:30 (+01) = 01:30 UTC = 03:30 (+02).
            TimeSpan before = tz.GetUtcOffset(local.AddDays(-1));
            return TimeZoneInfo.ConvertTime(new DateTimeOffset(local - before, TimeSpan.Zero), tz);
        }
        if (tz.IsAmbiguousTime(local))
            return new DateTimeOffset(local, tz.GetAmbiguousTimeOffsets(local).Max());
        return new DateTimeOffset(local, tz.GetUtcOffset(local));
    }

    private sealed class Pending
    {
        public readonly List<string> Names = new(2);
        public string? EventName;
    }
}
