namespace BdoBossTimerz.Core;

/// <summary>
/// Plans reminders before spawns. The UI checks the window (lastCheck, now]; on start and after waking
/// from sleep it sets lastCheck = now so missed reminders do not arrive all at once.
/// </summary>
public static class ReminderPlanner
{
    /// <summary>Minute value 0 = "spawning now" announcement, <see cref="SpawnLead"/> before the spawn.</summary>
    public const int NowMinutes = 0;
    public static readonly TimeSpan SpawnLead = TimeSpan.FromSeconds(5);

    /// <summary>Reminder time: spawn − m minutes, for m = 0 spawn − 5 s.</summary>
    public static DateTimeOffset TriggerTime(BossSpawn spawn, int minutes) =>
        minutes == NowMinutes ? spawn.At - SpawnLead : spawn.At.AddMinutes(-minutes);

    /// <summary>
    /// Reminders whose time (<see cref="TriggerTime"/>) falls in (lastCheck, now], ordered by time.
    /// At most one per spawn: if several m are due (time jump), only the smallest. Consecutive
    /// windows do not overlap, so each (spawn, m) fires exactly once.
    /// </summary>
    public static IReadOnlyList<Reminder> Due(IReadOnlyList<BossSpawn> upcoming, IReadOnlyCollection<int> minutes,
        DateTimeOffset lastCheck, DateTimeOffset now)
    {
        if (minutes.Count == 0 || now <= lastCheck) return [];

        var due = new List<Reminder>();
        foreach (BossSpawn spawn in upcoming)
        {
            int best = int.MaxValue;
            foreach (int m in minutes)
            {
                DateTimeOffset at = TriggerTime(spawn, m);
                if (at > lastCheck && at <= now && m < best) best = m;
            }
            if (best != int.MaxValue) due.Add(new Reminder(spawn, best));
        }
        due.Sort((a, b) => TriggerTime(a.Spawn, a.Minutes).CompareTo(TriggerTime(b.Spawn, b.Minutes)));
        return due;
    }

    /// <summary>Next reminder time &gt; now (for the timer), null if none.</summary>
    public static DateTimeOffset? NextReminderTime(IReadOnlyList<BossSpawn> upcoming, IReadOnlyCollection<int> minutes,
        DateTimeOffset now)
    {
        DateTimeOffset? next = null;
        foreach (BossSpawn spawn in upcoming)
            foreach (int m in minutes)
            {
                DateTimeOffset at = TriggerTime(spawn, m);
                if (at > now && (next is null || at < next)) next = at;
            }
        return next;
    }

    /// <summary>Spoken text, e.g. "Kzarka and Uturi spawning in 15 minutes".</summary>
    public static string SpokenText(Reminder r)
    {
        IReadOnlyList<string> n = r.Spawn.BossNames;
        string names = n.Count switch
        {
            0 => "Boss",
            1 => n[0],
            _ => string.Join(", ", n.Take(n.Count - 1)) + " and " + n[^1],
        };
        if (r.Minutes == NowMinutes) return $"{names} spawning now";
        return $"{names} spawning in {r.Minutes} {(r.Minutes == 1 ? "minute" : "minutes")}";
    }
}
