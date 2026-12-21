using BdoBossTimerz.Core;

namespace BdoBossTimerz.Tests.Core;

[Collection("VoiceFolder")]
public class RealScheduleTests
{
    [Fact]
    public void EmbeddedSchedule_LoadsAndYieldsSpawns()
    {
        var s = ScheduleLoader.LoadDefault();
        Assert.Equal("EU", s.Region);
        var next = NextBossCalculator.Upcoming(s, DateTimeOffset.Now, 10);
        Assert.Equal(10, next.Count);
    }

    [Fact]
    public void EveryAnnouncementOfNextWeek_HasVoiceClip()
    {
        var s = ScheduleLoader.LoadDefault();
        var start = new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.FromHours(1)); // Mon, event running
        var missing = NextBossCalculator.Upcoming(s, start, 200)
            .Where(sp => sp.At < start.AddDays(7))
            .SelectMany(sp => new[] { 15, 10, 5, 0 }.Select(m => ReminderPlanner.SpokenText(new Reminder(sp, m))))
            .Distinct()
            .Where(t => BdoBossTimerz.Ui.VoiceClips.Build(t) == null)
            .ToList();
        Assert.True(missing.Count == 0, "Fehlende Sprachdateien: " + string.Join(" | ", missing.Take(5)));
    }
}
