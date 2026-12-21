using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using BdoBossTimerz.Core;
using BdoBossTimerz.Ui;

namespace BdoBossTimerz.Tests.Ui;

// Not parallel: GDI counts are per process.
[CollectionDefinition("TimerUi", DisableParallelization = true)]
public class TimerUiCollection;

[Collection("TimerUi")]
public class TimerUiTests
{
    [DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr hProcess, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int index);

    private static readonly DateTimeOffset Now = new(new DateTime(2026, 12, 20, 18, 30, 0, DateTimeKind.Local));

    private static TimerView View(string name = "Cooking", DateTimeOffset? at = null) =>
        new(name, TimeSpan.FromMinutes(100), TimerState.Finished, null, at ?? Now, "PageUp");

    private static void Sta(Action test)
    {
        ExceptionDispatchInfo? error = null;
        var t = new Thread(() => { try { test(); } catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        error?.Throw();
    }

    // ---------- Hotkey ----------

    [Theory]
    [InlineData("PageUp", 0u, Keys.PageUp)]
    [InlineData("Prior", 0u, Keys.PageUp)]
    [InlineData("F5", 0u, Keys.F5)]
    [InlineData("Ctrl+Alt+F5", GlobalHotkey.ModCtrl | GlobalHotkey.ModAlt, Keys.F5)]
    [InlineData("ctrl + a", GlobalHotkey.ModCtrl, Keys.A)]
    [InlineData("Win+Shift+D5", GlobalHotkey.ModWin | GlobalHotkey.ModShift, Keys.D5)]
    public void Parse_Accepts(string combo, uint mods, Keys key)
    {
        Assert.True(GlobalHotkey.TryParse(combo, out uint m, out Keys k));
        Assert.Equal((mods, key), (m, k));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("Shift+A")]
    [InlineData("D5")]
    [InlineData("Space")]
    [InlineData("Enter")]
    [InlineData("Return")]
    [InlineData("Tab")]
    [InlineData("Escape")]
    [InlineData("Back")]
    [InlineData("Oem7")]
    [InlineData("Ctrl")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Ctrl+F5")]
    [InlineData("Ctrl+ControlKey")]
    [InlineData("Control")]
    [InlineData("LWin")]
    [InlineData("LButton")]
    [InlineData("33")]
    [InlineData("Ctrl+F1,F2")]
    [InlineData("Foo+F5")]
    [InlineData("Nonsense")]
    public void Parse_Rejects(string? combo) => Assert.False(GlobalHotkey.TryParse(combo, out _, out _));

    [Fact]
    public void Format_And_Parse_RoundTrip()
    {
        Assert.Equal("PageUp", GlobalHotkey.Format(Keys.Prior));
        Assert.Equal("PageDown", GlobalHotkey.Format(Keys.Next));
        Assert.Equal("Ctrl+Alt+Shift+F5", GlobalHotkey.Format(Keys.Control | Keys.Alt | Keys.Shift | Keys.F5));
        var keys = Enum.GetValues<Keys>().Distinct().Where(k =>
            k is (>= Keys.PageUp and <= Keys.Z) or (>= Keys.NumPad0 and <= Keys.F24) or (>= Keys.OemSemicolon and <= Keys.OemBackslash) or Keys.Enter or Keys.CapsLock);
        foreach (var key in keys)
        {
            Assert.True(GlobalHotkey.TryParse(GlobalHotkey.Format(Keys.Control | key), out uint m, out Keys k), key.ToString());
            Assert.Equal((GlobalHotkey.ModCtrl, key), (m, k));
        }
    }

    [Theory]
    [InlineData("PageUp", "Page Up")]
    [InlineData("Next", "Page Down")]
    [InlineData("Ctrl+Shift+PageDown", "Ctrl + Shift + Page Down")]
    [InlineData("Alt+D5", "Alt + 5")]
    [InlineData("NumPad3", "Num 3")]
    [InlineData("", "")]
    public void Display_IsReadable(string combo, string expected) => Assert.Equal(expected, GlobalHotkey.Display(combo));

    [Fact]
    public void Register_ReplacesAndKeepsOldOnFailure() => Sta(() =>
    {
        // Keys that do not exist on common keyboards.
        const string a = "Ctrl+Alt+Shift+F23", b = "Ctrl+Alt+Shift+F24";
        using var first = new GlobalHotkey();
        using var second = new GlobalHotkey();
        int pressed = 0;
        first.Pressed += () => pressed++;
        Assert.True(first.Register(a));
        Assert.True(first.Register(a));
        Assert.True(second.Register(b));

        Assert.False(first.Register(b));       // taken
        Assert.False(first.Register("A"));     // invalid
        Assert.False(second.Register(a));      // a still belongs to the first
        SendMessage(first.Handle, 0x0312, 1, 0);
        Assert.Equal(1, pressed);

        Assert.True(first.Register(""));
        Assert.True(second.Register(a));       // now free, and so is b
        Assert.True(first.Register(b));
        second.Dispose();
        Assert.True(first.Register(a));
    });

    // ---------- Alert window ----------

    private static readonly Rectangle Main = new(0, 0, 1920, 1040), LeftScreen = new(-1280, 100, 1280, 900);
    private static readonly Size Box = new(320, 116);

    private static Point Fit(int x, int y) => TimerAlertForm.FitPosition(new Point(x, y), Box, Main, [Main, LeftScreen], 16);

    [Fact]
    public void Position()
    {
        var fallback = new Point(1920 - 320 - 16, (1040 - 116) / 2);
        Assert.Equal(fallback, TimerAlertForm.FitPosition(null, Box, Main, [Main, LeftScreen], 16));
        Assert.Equal(new Point(300, 200), Fit(300, 200));
        Assert.Equal(new Point(-1000, 500), Fit(-1000, 500));             // second monitor on the left
        Assert.Equal(fallback, Fit(5000, 200));                            // monitor gone
        Assert.Equal(fallback, Fit(-1000, 2000));
        Assert.Equal(new Point(1600, 924), Fit(1900, 1030));              // partly outside
        Assert.Equal(new Point(-1280, 100), Fit(-1400, 50));
        Assert.Equal(new Point(-320, 500), Fit(-200, 500));               // mostly on the left
    }

    [Fact]
    public void TimeText()
    {
        Assert.Equal("Done at 18:30 · Duration 100 min", TimerAlertForm.TimeText(View(), Now.AddHours(2)));
        Assert.Equal("Done on Dec 20 at 18:30 · Duration 100 min", TimerAlertForm.TimeText(View(), Now.AddHours(8)));
        Assert.StartsWith("Done at 18:30", TimerAlertForm.TimeText(View(at: Now.ToOffset(TimeSpan.FromHours(-7))), Now));
    }

    private static void Mouse(Form f, int msg, Point p) => SendMessage(f.Handle, msg, msg == 0x202 ? 0 : 1, (p.Y << 16) | (p.X & 0xFFFF));

    private static void Click(TimerAlertForm f, TimerAlertForm.Part part, bool twice = false)
    {
        var r = f.Area(part);
        var p = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        Mouse(f, 0x201, p);
        Mouse(f, 0x202, p);
        if (!twice) return;
        Mouse(f, 0x203, p);
        Mouse(f, 0x202, p);
    }

    private static (TimerAlertForm Form, List<string> Log) Alert()
    {
        var f = new TimerAlertForm();
        var log = new List<string>();
        f.Acknowledged += () => log.Add("ok");
        f.RepeatRequested += () => log.Add("repeat");
        f.MovedByUser += p => log.Add($"{p.X},{p.Y}");
        f.Prepare(View(), 96, Now);
        return (f, log);
    }

    [Theory]
    [InlineData(1, "ok")]      // OK
    [InlineData(2, "repeat")]  // Repeat timer
    [InlineData(3, "ok")]      // X
    public void Click_RaisesExactlyOneEvent(int part, string expected) => Sta(() =>
    {
        var (f, log) = Alert();
        using (f)
        {
            Click(f, (TimerAlertForm.Part)part, twice: true);
            Assert.Equal([expected], log);
            f.Prepare(View(), 96, Now); // the next alert works again
            Click(f, (TimerAlertForm.Part)part);
            Assert.Equal([expected, expected], log);
            f.Prepare(View(), 96, Now);
        }
        Assert.Equal(2, log.Count); // Dispose reports nothing, even with an open alert
    });

    [Fact]
    public void Close_ActsAsOk_And_MoveReportsPosition() => Sta(() =>
    {
        var (f, log) = Alert();
        using (f)
        {
            var grip = new Point(20, 90);
            f.Location = new Point(100, 100);
            Mouse(f, 0x201, grip); // click without dragging
            Mouse(f, 0x202, grip);
            Assert.Empty(log);
            Mouse(f, 0x201, grip);
            Mouse(f, 0x200, new Point(50, 80));
            Mouse(f, 0x202, grip);
            Assert.Equal(["130,90"], log);
            f.Close();
            f.Close();
            Assert.Equal(["130,90", "ok"], log);
            Assert.False(f.IsDisposed);
        }
    });

    [Fact]
    public void ShowAlert_DoesNotTakeFocus() => Sta(() =>
    {
        var (f, log) = Alert();
        using (f)
        {
            f.Opacity = 0; // no flashing during tests
            f.ShowAlert(View(), null);
            Application.DoEvents();
            Assert.True(f.Visible);
            Assert.NotEqual(f.Handle, GetForegroundWindow());
            Assert.Equal(0x08000088, GetWindowLong(f.Handle, -20) & 0x08000088);
            Assert.Equal(3, SendMessage(f.Handle, 0x21, f.Handle, 0));
            Click(f, TimerAlertForm.Part.Ok);
            Assert.NotEqual(f.Handle, GetForegroundWindow());
            Assert.False(f.Visible);
            Assert.Equal(["ok"], log);
        }
    });

    [Fact]
    public void Size_Scales_And_LongNameIsShortened() => Sta(() =>
    {
        var (f, _) = Alert();
        using var form = f;
        var small = f.ClientSize;
        Assert.Equal(320, small.Width);
        f.Prepare(View(), 192, Now);
        Assert.Equal(small * 2, f.ClientSize);

        using var g = f.CreateGraphics();
        using var font = new Font("Segoe UI", 16, GraphicsUnit.Pixel);
        Assert.Equal("Cooking", TimerAlertForm.Shorten(g, "Cooking", font, 120));
        string cut = TimerAlertForm.Shorten(g, new string('W', 40), font, 120);
        Assert.EndsWith("…", cut);
        Assert.InRange(TextRenderer.MeasureText(g, cut, font, Size.Empty, TextFormatFlags.NoPadding).Width, 60, 120);
    });

    [Fact]
    public void Painting_DoesNotLeakGdiObjects() => Sta(() =>
    {
        var (f, _) = Alert();
        using var form = f;
        using var bmp = new Bitmap(f.Width, f.Height);
        f.DrawToBitmap(bmp, f.ClientRectangle);
        var p = Process.GetCurrentProcess().Handle;
        uint gdi = GetGuiResources(p, 0), user = GetGuiResources(p, 1);
        for (int i = 0; i < 500; i++)
        {
            if (i % 50 == 0) f.Prepare(View(), i % 100 == 0 ? 120 : 96, Now);
            f.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));
        }
        Assert.InRange(GetGuiResources(p, 0), 0u, gdi + 20);
        Assert.InRange(GetGuiResources(p, 1), 0u, user + 20);
    });

    // ---------- Dialog ----------

    [Fact]
    public void Dialog_AppliesOnlyOnSave() => Sta(() =>
    {
        using var d = new TimerSettingsDialog("Cooking", 100, "PageUp");
        Assert.Equal((1m, 40m, "Page Up"), (d.HoursBox.Value, d.MinutesBox.Value, d.HotkeyBox.Text));
        d.NameBox.Text = "  ";
        (d.HoursBox.Value, d.MinutesBox.Value) = (0, 90);
        d.TakeKeys(Keys.Control | Keys.F7, win: false);
        Assert.Equal(("Cooking", 100, "PageUp"), (d.TimerName, d.Minutes, d.Hotkey));
        d.Save();
        Assert.Equal(("Timer", 90, "Ctrl+F7", DialogResult.OK), (d.TimerName, d.Minutes, d.Hotkey, d.DialogResult));
    });

    [Fact]
    public void Dialog_RejectsInvalidInput() => Sta(() =>
    {
        using var d = new TimerSettingsDialog("Cooking", 100, "PageUp");
        d.TakeKeys(Keys.Shift | Keys.A, win: false);
        Assert.Equal("Page Up", d.HotkeyBox.Text);
        Assert.Equal(Theme.Gold, d.Hint.ForeColor);
        foreach (var (h, m) in new[] { (0, 0), (24, 1) })
        {
            (d.HoursBox.Value, d.MinutesBox.Value) = (h, m);
            d.Save();
            Assert.Equal(DialogResult.None, d.DialogResult);
            Assert.Equal(100, d.Minutes);
        }
    });
}
