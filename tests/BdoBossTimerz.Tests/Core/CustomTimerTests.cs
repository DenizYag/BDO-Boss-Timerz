using BdoBossTimerz.Core;

namespace BdoBossTimerz.Tests.Core;

public sealed class CustomTimerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "bdo-test-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.FromHours(1));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static (Settings, CustomTimer) Make(int minutes = 100)
    {
        var s = new Settings { TimerMinutes = minutes };
        return (s, new CustomTimer(s));
    }

    [Fact]
    public void Idle_Start_Running()
    {
        var (s, t) = Make();
        Assert.Equal(TimerState.Idle, t.View.State);
        Assert.Null(t.NextDue);
        Assert.True(t.Start(T0));
        Assert.Equal(TimerState.Running, t.View.State);
        Assert.Equal(T0.AddMinutes(100), s.TimerEndsAt);
        Assert.Equal(T0.AddMinutes(100), t.NextDue);
        Assert.Equal(TimeSpan.FromMinutes(100), t.View.Duration);
    }

    [Fact]
    public void DoubleStart_Unchanged()
    {
        var (s, t) = Make();
        t.Start(T0);
        Assert.False(t.Start(T0.AddMinutes(10)));
        Assert.Equal(T0.AddMinutes(100), s.TimerEndsAt);
    }

    [Fact]
    public void CheckDue_OnlyOnce_AndNotBefore()
    {
        var (s, t) = Make(5);
        Assert.False(t.CheckDue(T0));
        t.Start(T0);
        Assert.False(t.CheckDue(T0.AddMinutes(5).AddTicks(-1)));
        Assert.True(t.CheckDue(T0.AddMinutes(7)));
        Assert.False(t.CheckDue(T0.AddMinutes(8)));
        Assert.Equal(TimerState.Finished, t.View.State);
        Assert.Equal(T0.AddMinutes(5), s.TimerFinishedAt);
        Assert.Null(s.TimerEndsAt);
        Assert.Null(t.NextDue);
    }

    [Fact]
    public void Repeat_FromFinished()
    {
        var (s, t) = Make(5);
        t.Start(T0);
        t.CheckDue(T0.AddMinutes(5));
        Assert.True(t.Start(T0.AddMinutes(6)));
        Assert.Equal(TimerState.Running, t.View.State);
        Assert.Null(s.TimerFinishedAt);
        Assert.Equal(T0.AddMinutes(11), s.TimerEndsAt);
    }

    [Fact]
    public void Reset_FromAllStates()
    {
        var (s, t) = Make(5);
        t.Start(T0);
        t.Reset();
        Assert.Equal(TimerState.Idle, t.View.State);
        t.Start(T0);
        t.CheckDue(T0.AddMinutes(5));
        t.Reset();
        Assert.Null(s.TimerEndsAt);
        Assert.Null(s.TimerFinishedAt);
        Assert.Equal(TimerState.Idle, t.View.State);
    }

    [Fact]
    public void ChangingMinutesWhileRunning_KeepsEndsAt()
    {
        var (s, t) = Make(100);
        t.Start(T0);
        s.TimerMinutes = 30;
        Assert.Equal(T0.AddMinutes(100), t.View.EndsAt);
        Assert.Equal(TimeSpan.FromMinutes(100), t.View.Duration);
    }

    [Fact]
    public void ExpiredWhileAppOff_KeepsOriginalEndsAt()
    {
        var (s, t) = Make(10);
        t.Start(T0);
        s.Save(FilePath);
        var loaded = Settings.Load(FilePath);
        var t2 = new CustomTimer(loaded);
        Assert.Equal(TimerState.Running, t2.View.State);
        Assert.Equal(s.TimerEndsAt, loaded.TimerEndsAt);
        Assert.True(t2.CheckDue(T0.AddHours(5)));
        Assert.Equal(T0.AddMinutes(10), loaded.TimerFinishedAt);
    }

    [Fact]
    public void Timestamps_RoundTrip()
    {
        var s = new Settings { TimerFinishedAt = T0, AlertX = 10, AlertY = 20, TimerName = "Cooking", TimerHotkey = "" };
        s.Save(FilePath);
        var l = Settings.Load(FilePath);
        Assert.Equal(T0, l.TimerFinishedAt);
        Assert.Equal(T0.Offset, l.TimerFinishedAt!.Value.Offset);
        Assert.Equal((10, 20), (l.AlertX, l.AlertY));
        Assert.Equal("", l.TimerHotkey);
        Assert.Equal("Cooking", l.TimerName);
        Assert.Equal(TimerState.Finished, new CustomTimer(l).View.State);
    }

    private Settings LoadJson(string json)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, json);
        return Settings.Load(FilePath);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(5000, 1440)]
    [InlineData(90, 90)]
    public void Minutes_Clamped(int input, int expected) =>
        Assert.Equal(expected, LoadJson($"{{\"timerMinutes\":{input}}}").TimerMinutes);

    [Fact]
    public void Name_Normalized()
    {
        Assert.Equal("Timer", LoadJson("{\"timerName\":\"   \"}").TimerName);
        Assert.Equal("Timer", LoadJson("{\"timerName\":null}").TimerName);
        Assert.Equal("Koch", LoadJson("{\"timerName\":\"  Koch \"}").TimerName);
        Assert.Equal(40, LoadJson($"{{\"timerName\":\"{new string('x', 60)}\"}}").TimerName.Length);
    }

    [Fact]
    public void Hotkey_NullDefault_EmptyKept()
    {
        Assert.Equal("PageUp", LoadJson("{\"timerHotkey\":null}").TimerHotkey);
        Assert.Equal("", LoadJson("{\"timerHotkey\":\"\"}").TimerHotkey);
    }

    [Fact]
    public void BothSet_FinishedWins()
    {
        var l = LoadJson("{\"timerEndsAt\":\"2026-01-01T12:00:00+01:00\",\"timerFinishedAt\":\"2026-01-01T11:00:00+01:00\"}");
        Assert.Null(l.TimerEndsAt);
        Assert.NotNull(l.TimerFinishedAt);
    }

    [Fact]
    public void EndsAtFarInFuture_Dropped()
    {
        var far = DateTimeOffset.Now.AddMinutes(1500).ToString("o");
        var near = DateTimeOffset.Now.AddMinutes(60).ToString("o");
        Assert.Null(LoadJson($"{{\"timerEndsAt\":\"{far}\"}}").TimerEndsAt);
        Assert.NotNull(LoadJson($"{{\"timerEndsAt\":\"{near}\"}}").TimerEndsAt);
    }

    [Fact]
    public void OldFile_WithoutTimerFields_Defaults()
    {
        var l = LoadJson("{\"speakReminders\":false,\"reminderMinutes\":[10]}");
        Assert.False(l.SpeakReminders);
        Assert.Equal("Timer", l.TimerName);
        Assert.Equal(100, l.TimerMinutes);
        Assert.Equal("PageUp", l.TimerHotkey);
        Assert.Equal(TimerState.Idle, new CustomTimer(l).View.State);
    }

    [Fact]
    public void MinutesChangedWhileRunning_ViewKeepsStartedDuration()
    {
        var s = new Settings { TimerMinutes = 100 };
        var t = new CustomTimer(s);
        var now = new DateTimeOffset(2026, 12, 20, 18, 0, 0, TimeSpan.FromHours(1));
        t.Start(now);
        s.TimerMinutes = 30;
        Assert.Equal(TimeSpan.FromMinutes(100), t.View.Duration);
        Assert.True(t.CheckDue(now.AddMinutes(100)));
        Assert.Equal(TimeSpan.FromMinutes(100), t.View.Duration);
        t.Start(now.AddMinutes(101));
        Assert.Equal(TimeSpan.FromMinutes(30), t.View.Duration);
    }

    [Theory]
    [InlineData(183, 3)]   // 3:03 left → next change when 3 whole minutes are left
    [InlineData(180, 2)]
    [InlineData(61, 1)]
    [InlineData(60, 0)]
    [InlineData(5, 0)]
    public void NextChange_FollowsTheTimerNotTheClock(int secondsLeft, int minutesLeftThen)
    {
        var end = new DateTimeOffset(2026, 12, 22, 14, 47, 3, TimeSpan.FromHours(1));
        var c = new CustomTimer(new Settings { TimerEndsAt = end });
        Assert.Equal(end.AddMinutes(-minutesLeftThen), c.NextChange(end.AddSeconds(-secondsLeft)));
    }

    [Fact]
    public void NextChange_NotRunning_Null() => Assert.Null(new CustomTimer(new Settings()).NextChange(DateTimeOffset.Now));
}
