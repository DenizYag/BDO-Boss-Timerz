using System.Drawing;
using BdoBossTimerz.Core;
using BdoBossTimerz.Ui;

namespace BdoBossTimerz.Tests.Ui;

public class TaskbarWidgetTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 23, 14, 0, TimeSpan.FromHours(1));
    private static readonly Rectangle Bar = new(0, 1032, 1920, 48);

    private static BossSpawn Spawn(int minutes, params string[] names) => new(Now.AddMinutes(minutes), names, false, null);
    private static TimerView Idle => new("Cooking", TimeSpan.FromMinutes(100), TimerState.Idle, null, null, "PageUp");

    private static string Text(TaskbarWidget.Segment[] s) => string.Concat(s.Select(x => x.Text));

    [Theory]
    [InlineData(0.5, "1 min")]
    [InlineData(16, "16 min")]
    [InlineData(59, "59 min")]
    [InlineData(72, "1:12 h")]
    [InlineData(600, "10:00 h")]
    public void Rest_Formats(double minutes, string expected) =>
        Assert.Equal(expected, TaskbarWidget.Rest(TimeSpan.FromMinutes(minutes)));

    [Fact]
    public void Line1_ShowsBossesTimeAndRest_InRemainingColor()
    {
        var m = new TaskbarModel(Spawn(4, "Karanda", "Kutum"), null, Idle, Now);
        var line = TaskbarWidget.Line1(m);
        Assert.Equal($"Karanda + Kutum  {Now.AddMinutes(4).ToLocalTime():HH:mm} · 4 min", Text(line));
        Assert.Equal(Theme.Hot, line[0].Color);
    }

    [Fact]
    public void Line2_RunningTimer_WinsOverNextBoss()
    {
        var t = Idle with { State = TimerState.Running, EndsAt = Now.AddMinutes(72) };
        var line = TaskbarWidget.Line2(new TaskbarModel(Spawn(4, "Nouver"), Spawn(60, "Kzarka"), t, Now));
        Assert.Equal("Cooking · 1:12 h left", Text(line));
    }

    [Fact]
    public void Line2_FinishedTimer_ShowsTime()
    {
        var t = Idle with { State = TimerState.Finished, FinishedAt = Now };
        Assert.StartsWith("Cooking · done ", Text(TaskbarWidget.Line2(new TaskbarModel(null, null, t, Now))));
    }

    [Fact]
    public void Line2_IdleTimer_ShowsFollowingBoss()
    {
        var line = TaskbarWidget.Line2(new TaskbarModel(Spawn(4, "Nouver"), Spawn(60, "Kzarka"), Idle, Now));
        Assert.StartsWith("then Kzarka", Text(line));
        Assert.Empty(TaskbarWidget.Line2(new TaskbarModel(null, null, Idle, Now)));
    }

    [Fact]
    public void Layout_Default_SitsLeftOfNotifyArea_VerticallyCentered()
    {
        var r = TaskbarWidget.Layout(Bar, 1700, new Size(230, 42), null, 12);
        Assert.Equal(1700 - 12 - 230, r.X);
        Assert.Equal(1032 + 3, r.Y);
    }

    [Fact]
    public void Layout_UserOffset_IsKeptAndClampedToTaskbar()
    {
        Assert.Equal(1920 - 500 - 230, TaskbarWidget.Layout(Bar, 1700, new Size(230, 42), 500, 12).X);
        Assert.Equal(0, TaskbarWidget.Layout(Bar, 1700, new Size(230, 42), 5000, 12).X);
        Assert.Equal(1920 - 230, TaskbarWidget.Layout(Bar, 1700, new Size(230, 42), -50, 12).X);
    }

    [Fact]
    public void Layout_SecondScreen_StaysOnItsTaskbar()
    {
        var second = new Rectangle(1920, 1040, 1920, 40);
        Assert.Equal(3840 - 131 - 250, TaskbarWidget.Layout(second, 3714, new Size(250, 34), 131, 12).X);
        Assert.Equal(1920, TaskbarWidget.Layout(second, 3714, new Size(250, 34), 5000, 12).X);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("missing")]
    public void UnknownScreen_FallsBackToMainScreen(string? name) =>
        Assert.True(TaskbarWidget.ScreenOrPrimary(name).Primary);

    [Fact]
    public void CoversScreen_OnlyForFullscreen()
    {
        var screen = new Rectangle(0, 0, 1920, 1080);
        Assert.True(TaskbarWidget.CoversScreen(screen, screen));
        Assert.True(TaskbarWidget.CoversScreen(new Rectangle(-8, -8, 1936, 1096), screen)); // maximized without border
        Assert.False(TaskbarWidget.CoversScreen(new Rectangle(0, 0, 1920, 1032), screen)); // normally maximized
    }
}
