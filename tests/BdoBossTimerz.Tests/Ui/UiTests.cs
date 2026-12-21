using System.Diagnostics;
using System.Runtime.InteropServices;
using BdoBossTimerz.Core;
using BdoBossTimerz.Ui;

namespace BdoBossTimerz.Tests.Ui;

public class UiTests
{
    [DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr hProcess, uint flags);

    [Theory]
    [InlineData(0, "!")]
    [InlineData(-5, "!")]
    [InlineData(0.5, "1")]
    [InlineData(23, "23")]
    [InlineData(99, "99")]
    [InlineData(100, "2h")]
    [InlineData(300, "5h")]
    [InlineData(720, "9+")]
    public void ForRemaining(double minutes, string expected) =>
        Assert.Equal(expected, IconText.ForRemaining(TimeSpan.FromMinutes(minutes)));

    [Fact]
    public void Tooltip_Short_And_Event()
    {
        var now = DateTimeOffset.Now;
        var t = IconText.Tooltip(new BossSpawn(now.AddMinutes(23), ["Kzarka", "Nouver"], true, "X"), now);
        Assert.StartsWith("[Event] Kzarka, Nouver – ", t);
        Assert.EndsWith("(in 23 min)", t);
    }

    [Fact]
    public void Tooltip_IsCutTo127()
    {
        var now = DateTimeOffset.Now;
        var names = Enumerable.Range(0, 30).Select(i => new string('A', 40) + i).ToList();
        var t = IconText.Tooltip(new BossSpawn(now.AddMinutes(5), names, false, null), now);
        Assert.Equal(127, t.Length);
        Assert.EndsWith("…", t);
    }

    [Theory]
    [InlineData(0, 0, 0, 60250)]
    [InlineData(0, 30, 0, 30250)]
    [InlineData(0, 59, 900, 1000)]
    [InlineData(0, 59, 0, 1250)]
    public void MsToNextMinute(int min, int sec, int ms, int expected) =>
        Assert.Equal(expected, TrayApp.MsToNextMinute(new DateTime(2026, 1, 1, 12, min, sec, ms)));

    [Fact]
    public void NextTickMs_ReminderSoonerOrMinute()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 10, TimeSpan.Zero);
        int minute = TrayApp.NextTickMs(now, null);
        Assert.Equal(TrayApp.MsToNextMinute(now.LocalDateTime), minute);
        int kurz = TrayApp.NextTickMs(now, now.AddSeconds(20));
        Assert.True(kurz < minute && kurz > 0);
        Assert.Equal(minute, TrayApp.NextTickMs(now, now.AddMinutes(10)));
        Assert.True(TrayApp.NextTickMs(now, now.AddSeconds(-5)) > 0);
    }

    [Fact]
    public void Renderer_DoesNotLeakGdiObjects()
    {
        var p = Process.GetCurrentProcess().Handle;
        Release(IconRenderer.Render("23")); // warm-up
        uint gdi0 = GetGuiResources(p, 0), user0 = GetGuiResources(p, 1);
        Icon? old = null;
        for (int i = 0; i < 2000; i++)
        {
            var icon = IconRenderer.Render(i % 3 == 0 ? "!" : (i % 99 + 1).ToString());
            Assert.True(icon.Width > 0);
            IconRenderer.Release(old);
            old = icon;
        }
        IconRenderer.Release(old);
        Assert.InRange(GetGuiResources(p, 0), 0u, gdi0 + 20);
        Assert.InRange(GetGuiResources(p, 1), 0u, user0 + 20);
    }

    private static void Release(Icon i) => IconRenderer.Release(i);
}
