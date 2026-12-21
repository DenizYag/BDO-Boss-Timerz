using System.Runtime.InteropServices;
using System.Text;
using BdoBossTimerz.Core;

namespace BdoBossTimerz.Ui;

/// <summary>Content of the taskbar display.</summary>
public sealed record TaskbarModel(BossSpawn? Next, BossSpawn? After, TimerView Timer, DateTimeOffset Now);

/// <summary>Small display on the free area of the taskbar (Windows 11 no longer supports desk bands).</summary>
/// <remarks>
/// No timer of its own: it repaints only when the text changes. So the taskbar does not cover it after a click,
/// it is put back on top whenever the foreground window changes (event driven, no polling).
/// When an app runs full screen (e.g. BDO borderless), the taskbar is covered, and so is the display.
/// </remarks>
public sealed class TaskbarWidget : Form
{
    private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;

    internal readonly record struct Segment(string Text, Color Color);

    private TaskbarModel? _model;
    private Segment[] _line1 = [], _line2 = [];
    private string[] _emblems = [];
    private string _key = "";
    private bool _active;
    private int? _offset;
    private string? _screen;
    private IntPtr _cover;                 // full-screen window last seen on the taskbar's screen
    private int _dpi;
    private Font? _font1, _font2;
    private Point? _dragFrom;
    private bool _dragging;
    private IntPtr _hook;
    private readonly WinEventProc _onForeground;

    public event Action? Clicked;
    public event Action? RightClicked;
    /// <summary>After dragging: new distance from the right edge of the taskbar, and the screen it is on.</summary>
    public event Action<int, string>? MovedByUser;

    public TaskbarWidget()
    {
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = Theme.Back;
        Text = "BDO-Boss Timerz";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        _onForeground = (_, _, _, _, _, _, _) => Place();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x80 | 0x8; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST
            return cp;
        }
    }

    /// <summary>New content; repaints only if the text changed.</summary>
    public void SetContent(TaskbarModel model, int? offset, string? screen)
    {
        _model = model;
        (_offset, _screen) = (offset, screen);
        (_line1, _line2, _emblems) = (Line1(model), Line2(model), model.Next?.BossNames.Take(2).ToArray() ?? []);
        string key = string.Join("|", _line1.Concat(_line2).Select(s => s.Text + s.Color.ToArgb())) + string.Join(",", _emblems);
        if (!_active)
        {
            _active = true;
            _hook = SetWinEventHook(3, 3, IntPtr.Zero, _onForeground, 0, 0, 0x2); // EVENT_SYSTEM_FOREGROUND, WINEVENT_SKIPOWNPROCESS
        }
        Place();
        if (key != _key) { _key = key; Invalidate(); }
    }

    /// <summary>Turn off (menu); also unhooks the foreground event.</summary>
    public void Off()
    {
        if (!_active) return;
        _active = false;
        Unhook();
        Hide();
    }

    private void Unhook()
    {
        if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
        _hook = IntPtr.Zero;
    }

    // ---------- Text ----------

    internal static string Rest(TimeSpan r)
    {
        int min = Math.Max(0, (int)Math.Ceiling(r.TotalMinutes));
        return min < 60 ? $"{min} min" : $"{min / 60}:{min % 60:00} h";
    }

    internal static Segment[] Line1(TaskbarModel m)
    {
        if (m.Next is not { } n) return [new("No spawns", Theme.Muted)];
        var rest = n.At - m.Now;
        var color = Theme.ForRemaining(rest);
        return [new(string.Join(" + ", n.BossNames), color), new($"  {n.At.ToLocalTime():HH:mm}", Theme.Muted),
            new(" · ", Theme.Muted), new(rest <= TimeSpan.Zero ? "now" : Rest(rest), color)];
    }

    internal static Segment[] Line2(TaskbarModel m) => m.Timer switch
    {
        { State: TimerState.Running, EndsAt: { } end } t => [new(t.Name, Theme.Text), new(" · ", Theme.Muted), new(Rest(end - m.Now) + " left", Theme.Green)],
        { State: TimerState.Finished, FinishedAt: { } at } t => [new(t.Name, Theme.Text), new(" · ", Theme.Muted), new($"done {at.ToLocalTime():HH:mm}", Theme.Gold)],
        _ when m.After is { } a => [new("then ", Theme.Muted), new(string.Join(" + ", a.BossNames), Theme.Text), new($"  {a.At.ToLocalTime():HH:mm}", Theme.Muted)],
        _ => [],
    };

    // ---------- Position ----------

    /// <summary>Position on the taskbar: right side of the free area, left of the notification area; <paramref name="offset"/> = distance from the right edge chosen by the user.</summary>
    internal static Rectangle Layout(Rectangle taskbar, int? notifyLeft, Size size, int? offset, int gap)
    {
        int right = offset is { } o ? taskbar.Right - o : (notifyLeft ?? taskbar.Right - 3 * size.Width / 4) - gap;
        int x = Math.Clamp(right - size.Width, taskbar.Left, Math.Max(taskbar.Left, taskbar.Right - size.Width));
        return new Rectangle(x, taskbar.Top + (taskbar.Height - size.Height) / 2, size.Width, size.Height);
    }

    /// <summary>A window counts as full screen if it covers the whole screen of the taskbar.</summary>
    internal static bool CoversScreen(Rectangle window, Rectangle screen) => window.Contains(screen);

    internal static Screen ScreenOrPrimary(string? name) =>
        Screen.AllScreens.FirstOrDefault(s => s.DeviceName == name) ?? Screen.PrimaryScreen!;

    /// <summary>Taskbar on the given screen; the main taskbar if that screen is missing or has none.</summary>
    private static IntPtr FindTaskbar(string? screen)
    {
        var main = FindWindow("Shell_TrayWnd", null);
        if (screen is null) return main;
        for (var h = IntPtr.Zero; (h = FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero;)
            if (Screen.FromHandle(h).DeviceName == screen) return h;
        return main;
    }

    private void Place()
    {
        if (!_active || _model is null || _dragging) return;
        var tray = FindTaskbar(_screen);
        if (tray == IntPtr.Zero || !GetWindowRect(tray, out var tr) || !IsWindowVisible(tray) || AutoHide() || FullscreenOnTaskbarScreen(tray))
        {
            Hide();
            return;
        }
        var taskbar = Rectangle.FromLTRB(tr.Left, tr.Top, tr.Right, tr.Bottom);
        if (taskbar.Width < taskbar.Height) { Hide(); return; } // vertical taskbar: no room for two lines
        _ = Handle;
        SetDpi(DeviceDpi);
        int? notifyLeft = null;
        var notify = FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
        if (notify != IntPtr.Zero && GetWindowRect(notify, out var nr) && nr.Right > nr.Left) notifyLeft = nr.Left;
        var size = new Size(S(250), Math.Max(S(28), Math.Min(S(42), taskbar.Height - S(6))));
        Bounds = Layout(taskbar, notifyLeft, size, _offset, S(12));
        if (!Visible) Show();
        SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); // HWND_TOPMOST; NOSIZE | NOMOVE | NOACTIVATE
    }

    private static bool AutoHide()
    {
        var data = new AppBarData { cbSize = Marshal.SizeOf<AppBarData>() };
        return (SHAppBarMessage(4, ref data) & 1) != 0; // ABM_GETSTATE & ABS_AUTOHIDE
    }

    /// <summary>Also true while a full-screen window stays open there and the user works on another screen.</summary>
    private bool FullscreenOnTaskbarScreen(IntPtr tray)
    {
        var fg = GetForegroundWindow();
        if (Covers(fg, tray)) { _cover = fg; return true; }
        bool elsewhere = fg == IntPtr.Zero || Screen.FromHandle(fg).DeviceName != Screen.FromHandle(tray).DeviceName;
        if (elsewhere && IsWindowVisible(_cover) && !IsIconic(_cover) && Covers(_cover, tray)) return true;
        _cover = IntPtr.Zero;
        return false;
    }

    private static bool Covers(IntPtr fg, IntPtr tray)
    {
        if (fg == IntPtr.Zero || fg == tray) return false;
        var cls = new StringBuilder(64);
        GetClassName(fg, cls, cls.Capacity);
        if (cls.ToString() is "Progman" or "WorkerW") return false; // the desktop also covers everything
        if (!GetWindowRect(fg, out var r)) return false;
        var screen = Screen.FromHandle(tray).Bounds;
        return CoversScreen(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), screen);
    }

    // ---------- Painting ----------

    private int S(int v) => (int)Math.Round(v * _dpi / 96.0);

    private void SetDpi(int dpi)
    {
        if (_dpi == dpi) return;
        _dpi = dpi;
        DisposeFonts();
        _font1 = new Font("Segoe UI Semibold", S(12), GraphicsUnit.Pixel);
        _font2 = new Font("Segoe UI", S(11), GraphicsUnit.Pixel);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        SetDpi(e.DeviceDpiNew);
        Place();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_font1 is null) return;
        var g = e.Graphics;
        g.Clear(Theme.Back);
        int h = ClientSize.Height, icon = h - S(10), x = S(6);
        if (_emblems.Length > 0)
        {
            int y = (h - icon) / 2;
            if (_emblems.Length > 1) BossEmblem.Draw(g, new RectangleF(x + icon * 0.45f, y, icon, icon), _emblems[1]);
            BossEmblem.Draw(g, new RectangleF(x, y, icon, icon), _emblems[0]);
            x += (int)(icon * (_emblems.Length > 1 ? 1.45f : 1f)) + S(8);
        }
        int width = ClientSize.Width - x - S(6);
        bool two = _line2.Length > 0;
        int lh = h / 2;
        DrawLine(g, _line1, _font1, new Rectangle(x, two ? S(2) : 0, width, two ? lh : h));
        if (two) DrawLine(g, _line2, _font2!, new Rectangle(x, lh - S(1), width, lh));
    }

    /// <summary>Draws the parts in a row; the first one (name) is shortened when space is tight.</summary>
    private static void DrawLine(Graphics g, Segment[] parts, Font font, Rectangle r)
    {
        if (parts.Length == 0) return;
        int rest = parts.Skip(1).Sum(p => Measure(g, p.Text, font));
        int x = r.Left;
        for (int i = 0; i < parts.Length; i++)
        {
            string text = i == 0 ? TimerAlertForm.Shorten(g, parts[0].Text, font, Math.Max(0, r.Width - rest)) : parts[i].Text;
            int w = Measure(g, text, font);
            TextRenderer.DrawText(g, text, font, new Rectangle(x, r.Top, w + 2, r.Height), parts[i].Color, Flags);
            x += w;
        }
    }

    private static int Measure(IDeviceContext g, string text, Font font) =>
        TextRenderer.MeasureText(g, text, font, new Size(int.MaxValue, int.MaxValue), Flags).Width;

    // ---------- Mouse ----------

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) (_dragFrom, _dragging) = (e.Location, false);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragFrom is not { } from) return;
        if (!_dragging && Math.Abs(e.X - from.X) < S(4)) return;
        _dragging = true;
        // Stays on the taskbar, but follows the mouse to the taskbar of another screen.
        var tray = FindTaskbar(Screen.FromPoint(Cursor.Position).DeviceName);
        if (!GetWindowRect(tray, out var tr)) return;
        Location = new Point(Math.Clamp(Left + e.X - from.X, tr.Left, Math.Max(tr.Left, tr.Right - Width)), tr.Top + (tr.Bottom - tr.Top - Height) / 2);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        bool dragged = _dragging;
        (_dragFrom, _dragging) = (null, false);
        if (dragged)
        {
            _screen = Screen.FromHandle(Handle).DeviceName;
            if (GetWindowRect(FindTaskbar(_screen), out var tr)) { _offset = tr.Right - Right; MovedByUser?.Invoke(_offset.Value, _screen); }
            return;
        }
        if (e.Button == MouseButtons.Left) Clicked?.Invoke();
        else if (e.Button == MouseButtons.Right) RightClicked?.Invoke();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && _dragging) { (_dragFrom, _dragging) = (null, false); Place(); }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2, border = ColorTranslator.ToWin32(Theme.Border);
        DwmSetWindowAttribute(Handle, 33, ref round, 4);  // rounded corners
        DwmSetWindowAttribute(Handle, 34, ref border, 4);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = 3; return; } // WM_MOUSEACTIVATE → MA_NOACTIVATE
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        _active = false;
        Unhook();
        if (disposing) DisposeFonts();
        base.Dispose(disposing);
    }

    private void DisposeFonts()
    {
        _font1?.Dispose();
        _font2?.Dispose();
        (_font1, _font2) = (null, null);
    }

    // ---------- Win32 ----------

    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public Rect rc; public IntPtr lParam; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("shell32.dll")] private static extern uint SHAppBarMessage(uint msg, ref AppBarData data);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);
}
