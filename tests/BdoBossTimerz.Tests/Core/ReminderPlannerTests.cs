using BdoBossTimerz.Core;

namespace BdoBossTimerz.Tests.Core;

public class ReminderPlannerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 17, 18, 0, 0, TimeSpan.FromHours(1));
    private static readonly int[] Both = [15, 5];

    private static BossSpawn Spawn(DateTimeOffset at, params string[] names) => new(at, names, false, null);

    [Fact]
    public void Boundary_ExactlyOnLastCheck_No_ExactlyOnNow_Yes()
    {
        BossSpawn b = Spawn(T0.AddMinutes(30), "Kzarka"); // reminders at +15 and +25
        Assert.Empty(ReminderPlanner.Due([b], Both, T0.AddMinutes(15), T0.AddMinutes(20)));
        Reminder r = Assert.Single(ReminderPlanner.Due([b], Both, T0.AddMinutes(10), T0.AddMinutes(15)));
        Assert.Equal(15, r.Minutes);
        Assert.Same(b, r.Spawn);
    }

    [Fact]
    public void ConsecutiveWindows_NoDuplicate()
    {
        BossSpawn b = Spawn(T0.AddMinutes(30), "Kzarka");
        var all = new List<Reminder>();
        for (DateTimeOffset t = T0; t < T0.AddMinutes(40); t = t.AddMinutes(1))
            all.AddRange(ReminderPlanner.Due([b], Both, t, t.AddMinutes(1)));
        Assert.Equal([15, 5], all.Select(r => r.Minutes));
    }

    [Fact]
    public void LongWindow_AtMostOnePerSpawn_Smallest_Sorted()
    {
        BossSpawn a = Spawn(T0.AddMinutes(60), "Kzarka");
        BossSpawn b = Spawn(T0.AddMinutes(30), "Kutum");
        BossSpawn later = Spawn(T0.AddHours(5), "Nouver");
        IReadOnlyList<Reminder> due = ReminderPlanner.Due([a, b, later], [5, 10, 15], T0, T0.AddHours(2));
        Assert.Equal(2, due.Count);
        Assert.Same(b, due[0].Spawn);
        Assert.Same(a, due[1].Spawn);
        Assert.All(due, r => Assert.Equal(5, r.Minutes));
    }

    [Fact]
    public void EmptyMinutes_Empty()
    {
        BossSpawn b = Spawn(T0.AddMinutes(10), "Kzarka");
        Assert.Empty(ReminderPlanner.Due([b], [], T0, T0.AddHours(1)));
        Assert.Null(ReminderPlanner.NextReminderTime([b], [], T0));
    }

    [Fact]
    public void NextReminderTime_FindsEarliestAfterNow()
    {
        BossSpawn a = Spawn(T0.AddMinutes(30), "Kzarka");
        BossSpawn b = Spawn(T0.AddMinutes(18), "Kutum");
        Assert.Equal(T0.AddMinutes(13), ReminderPlanner.NextReminderTime([a, b], Both, T0.AddMinutes(3)));
        // exactly at now no longer counts
        Assert.Equal(T0.AddMinutes(15), ReminderPlanner.NextReminderTime([a, b], Both, T0.AddMinutes(13)));
        Assert.Null(ReminderPlanner.NextReminderTime([a, b], Both, T0.AddMinutes(25)));
        Assert.Null(ReminderPlanner.NextReminderTime([], Both, T0));
    }

    [Theory]
    [InlineData(5, "Kzarka spawning in 5 minutes", "Kzarka")]
    [InlineData(15, "Kzarka and Uturi spawning in 15 minutes", "Kzarka", "Uturi")]
    [InlineData(10, "Kutum, Nouver and Karanda spawning in 10 minutes", "Kutum", "Nouver", "Karanda")]
    [InlineData(1, "Kzarka spawning in 1 minute", "Kzarka")]
    public void SpokenText_English(int minutes, string expected, params string[] names)
    {
        Assert.Equal(expected, ReminderPlanner.SpokenText(new Reminder(Spawn(T0, names), minutes)));
    }

    [Fact]
    public void SpawnNow_DueFiveSecondsBefore_ExactlyOnce()
    {
        BossSpawn b = Spawn(T0.AddMinutes(10), "Kzarka", "Uturi");
        int[] mins = [5, ReminderPlanner.NowMinutes];
        DateTimeOffset trigger = b.At.AddSeconds(-5);

        Assert.Empty(ReminderPlanner.Due([b], mins, b.At.AddMinutes(-4), trigger.AddSeconds(-1)));
        var due = ReminderPlanner.Due([b], mins, trigger.AddSeconds(-1), trigger.AddMilliseconds(100));
        Assert.Equal(ReminderPlanner.NowMinutes, Assert.Single(due).Minutes);
        Assert.Empty(ReminderPlanner.Due([b], mins, trigger.AddMilliseconds(100), b.At.AddSeconds(-1)));
        Assert.Equal("Kzarka and Uturi spawning now", ReminderPlanner.SpokenText(due[0]));
    }

    [Fact]
    public void NextReminderTime_AfterFiveMinutesComesSpawnNow()
    {
        BossSpawn b = Spawn(T0.AddMinutes(10), "Kzarka");
        int[] mins = [5, ReminderPlanner.NowMinutes];
        Assert.Equal(b.At.AddSeconds(-5), ReminderPlanner.NextReminderTime([b], mins, b.At.AddMinutes(-5)));
    }
}
