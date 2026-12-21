using System.Diagnostics;
using System.Runtime.InteropServices;
using BdoBossTimerz.Core;
using BdoBossTimerz.Ui;

namespace BdoBossTimerz.Tests.Ui;

/// <summary>GDI counters are per process, so these tests never run alongside others.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class GdiSerial { public const string Name = "GDI serial"; }

[Collection(GdiSerial.Name)]
public class BossListPopupTests
{
    [DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr hProcess, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    internal static readonly DateTimeOffset Now = new(new DateTime(2026, 12, 20, 18, 2, 48, DateTimeKind.Local));

    private static TimerView Timer(TimerState s, string name = "Cooking") => s switch
    {
        TimerState.Running => new(name, TimeSpan.FromMinutes(100), s, Now.AddMinutes(63), null, "PageUp"),
        TimerState.Finished => new(name, TimeSpan.FromMinutes(100), s, null, Now.AddMinutes(-4), "PageUp"),
        _ => new(name, TimeSpan.FromMinutes(100), s, null, null, "PageUp"),
    };

    internal static PopupModel Model(TimerState s, DateTimeOffset? now = null)
    {
        static DateTimeOffset At(int day, int h, int m) => new(new DateTime(2026, 12, 20 + day, h, m, 0, DateTimeKind.Local));
        return new([
            new(At(0, 19, 0), ["Golden Pig King", "Nouver"], false, null),
            new(At(0, 20, 0), ["Holiday Gift Box"], true, "Holiday"),
            new(At(0, 22, 15), ["Bulgasal", "Kzarka"], false, null),
            new(At(0, 23, 15), ["Garmoth"], false, null),
            new(At(1, 0, 15), ["Kutum", "Uturi"], false, null),
            new(At(1, 2, 0), ["Karanda", "Sangoon"], false, null),
            new(At(1, 18, 0), ["Rawr-Rawr"], false, null),
            new(At(2, 0, 15), ["Golden Pig King", "Karanda"], false, null),
        ], [Event("Holiday Gift Box (Coastal Cave, Velia)")], new DateOnly(2026, 12, 17), Timer(s), now ?? Now);
    }

    private static EventDef Event(string name) => new("e", name, new(2026, 12, 1), new(2027, 1, 6), [], [], [], null);

    private static PopupModel Extreme(TimerState s)
    {
        string longName = new('W', 60);
        var spawns = Enumerable.Range(0, 8).Select(i => new BossSpawn(Now.AddHours(i * 9 + 30),
            Enumerable.Range(0, (i + 4) % 6 + 1).Select(k => longName + k).ToList(), i % 2 == 0, "E")).ToList();
        return new(spawns, Enumerable.Range(0, 6).Select(i => Event(longName + i)).ToList(), new(2026, 12, 17), Timer(s, longName), Now);
    }

    private static void Click(BossListPopup p, Point at, bool doubleClick = false)
    {
        IntPtr l = at.Y << 16 | at.X;
        SendMessage(p.Handle, doubleClick ? 0x203 : 0x201, 1, l);
        SendMessage(p.Handle, 0x202, 0, l);
    }

    [Theory]
    [InlineData(TimerState.Idle, "Start", "start")]
    [InlineData(TimerState.Idle, "Edit", "edit")]
    [InlineData(TimerState.Running, "Cancel", "reset")]
    [InlineData(TimerState.Running, "Edit", "edit")]
    [InlineData(TimerState.Finished, "OK", "reset")]
    [InlineData(TimerState.Finished, "Repeat timer", "start")]
    public void Click_RaisesExactlyTheMatchingEvent(TimerState state, string button, string expected)
    {
        using var p = new BossListPopup();
        var log = new List<string>();
        p.TimerStart += () => log.Add("start");
        p.TimerReset += () => log.Add("reset");
        p.TimerEdit += () => log.Add("edit");
        p.SetContent(Model(state));
        var r = p.Items.Single(i => i.Kind == ItemKind.Button && i.Text == button).Bounds;
        var center = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        Click(p, center);
        Assert.Equal([expected], log);
        Click(p, center, doubleClick: true); // the second click of a double click does not count
        Click(p, new Point(3, 3));
        Assert.Single(log);
    }

    [Fact]
    public void HitArea_MatchesTheButton()
    {
        using var p = new BossListPopup();
        p.SetContent(Model(TimerState.Idle));
        var start = p.Items.Single(i => i.Text == "Start").Bounds;
        Assert.Equal(PopupAction.Start, p.HitTest(start.Location));
        Assert.Equal(PopupAction.None, p.HitTest(new Point(start.Right, start.Y)));
        Assert.Equal(PopupAction.None, p.HitTest(new Point(start.X, start.Bottom)));
    }

    [Fact]
    public void PerSecondTick_RepaintsOnlyChangedAreas()
    {
        using var p = new BossListPopup();
        p.SetContent(Model(TimerState.Idle));
        _ = p.Handle;
        var dirty = new List<Rectangle>();
        p.Invalidated += (_, e) => dirty.Add(e.InvalidRect);

        p.SetContent(Model(TimerState.Idle));
        Assert.Empty(dirty);

        p.SetContent(Model(TimerState.Idle, Now.AddSeconds(1)));
        Assert.Equal(p.Items.Single(i => i.Font == FontId.Huge).Bounds, Assert.Single(dirty));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(192)]
    public void NothingOverlapsOrOverflows(int dpi)
    {
        using var p = new BossListPopup { MaxHeight = 4000 };
        p.SetDpi(dpi);
        foreach (var s in Enum.GetValues<TimerState>())
            foreach (var m in new[] { Model(s), Extreme(s), Model(s) with { Spawns = [], Events = [], Updated = null } })
            {
                p.SetContent(m);
                var client = new Rectangle(0, 0, 4 * dpi, p.Items.Max(i => i.Bounds.Bottom) + 1);
                var items = p.Items.Where(i => i.Kind != ItemKind.Card).ToList();
                Assert.All(items, i => Assert.True(client.Contains(i.Bounds) && i.Bounds is { Width: > 0, Height: > 0 }, i.ToString()));
                for (int a = 0; a < items.Count; a++)
                    for (int b = a + 1; b < items.Count; b++)
                        Assert.False(items[a].Bounds.IntersectsWith(items[b].Bounds), $"{items[a]} / {items[b]}");
            }
    }

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(192)]
    public void TypicalTexts_FitWithoutTruncation(int dpi)
    {
        using var p = new BossListPopup { MaxHeight = 4000 };
        p.SetDpi(dpi);
        foreach (var s in Enum.GetValues<TimerState>())
        {
            p.SetContent(Model(s, Now.AddHours(-10)) with { Timer = Timer(s) with { EndsAt = Now.AddHours(13) } }); // two-digit hours
            foreach (var i in p.Items.Where(i => i.Kind is ItemKind.Button or ItemKind.Tag or ItemKind.Text))
            {
                using var f = new Font(i.Font >= FontId.Strong ? "Segoe UI Semibold" : "Segoe UI",
                    new[] { 12, 13, 13, 16, 24, 30 }[(int)i.Font] * dpi / 96f, GraphicsUnit.Pixel);
                int w = TextRenderer.MeasureText(i.Text, f, Size.Empty, TextFormatFlags.NoPadding).Width;
                Assert.True(w <= i.Bounds.Width, $"{dpi} dpi: '{i.Text}' {w} > {i.Bounds.Width}");
                Assert.True(i.Kind == ItemKind.Tag || f.Height <= i.Bounds.Height + 1, $"{dpi} dpi: '{i.Text}' height {f.Height} > {i.Bounds.Height}");
            }
        }
    }

    [Fact]
    public void TooTallList_IsCut_TimerStays()
    {
        using var p = new BossListPopup { MaxHeight = 420 };
        p.SetDpi(96);
        p.SetContent(Model(TimerState.Finished));
        Assert.InRange(p.ClientSize.Height, 200, 420);
        Assert.Contains(p.Items, i => i.Text == "Repeat timer");
    }

    [Fact]
    public void EmptyList_ShowsHint()
    {
        using var p = new BossListPopup();
        p.SetContent(Model(TimerState.Idle) with { Spawns = [] });
        Assert.Contains(p.Items, i => i.Text == "No spawns found");
    }

    [Theory]
    [InlineData(0, "now", "now")]
    [InlineData(65, "01:05", "2 min")]
    [InlineData(3599, "59:59", "1 h 00")]
    [InlineData(3600, "1 h 00 min", "1 h 00")]
    [InlineData(11520, "3 h 12 min", "3 h 12")]
    public void RemainingTime(int seconds, string longText, string shortText)
    {
        Assert.Equal(longText, BossListPopup.LongRest(TimeSpan.FromSeconds(seconds)));
        Assert.Equal(shortText, BossListPopup.ShortRest(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void Painting_DoesNotLeakGdiObjects()
    {
        var proc = Process.GetCurrentProcess().Handle;
        using var p = new BossListPopup();
        using var bmp = new Bitmap(1200, 2000);
        void Paint(int i)
        {
            p.SetContent(Model((TimerState)(i % 3), Now.AddSeconds(i)));
            p.DrawToBitmap(bmp, p.ClientRectangle);
        }
        for (int i = 0; i < 10; i++) Paint(i);
        uint before = GetGuiResources(proc, 0);
        for (int i = 0; i < 500; i++) Paint(i);
        Assert.InRange(GetGuiResources(proc, 0), 0u, before + 20);
    }
}
