using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using BdoBossTimerz.Core;

namespace BdoBossTimerz.Ui;

/// <summary>"Timer complete" alert: always on top, never takes focus from the game, movable, stays until clicked.</summary>
/// <remarks>The buttons are drawn: real buttons take focus on click and bring the window to the foreground.</remarks>
public sealed class TimerAlertForm : Form
{
    internal enum Part { None, Ok, Repeat, Close }

    private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
    private const string Suffix = " complete";

    private TimerView? _timer;
    private int _dpi;
    private Font? _titleFont, _textFont, _buttonFont;
    private string _time = "";
    private bool _open;                    // alert not yet answered
    private Part _hover, _pressed;
    private Point? _dragFrom;              // mouse position inside the window when grabbed
    private bool _moved;

    public event Action? Acknowledged;
    public event Action? RepeatRequested;
    /// <summary>New position after dragging.</summary>
    public event Action<Point>? MovedByUser;

    public TimerAlertForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = Theme.Back;
        Text = "Timer complete";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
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

    public void ShowAlert(TimerView timer, Point? savedPosition)
    {
        _ = Handle; // DeviceDpi is only correct once the handle exists
        Prepare(timer, DeviceDpi, DateTimeOffset.Now);
        Location = FitPosition(savedPosition, Size, Screen.PrimaryScreen!.WorkingArea, [.. Screen.AllScreens.Select(s => s.WorkingArea)], S(16));
        Show();
        SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); // HWND_TOPMOST; NOSIZE | NOMOVE | NOACTIVATE
    }

    /// <summary>Sets content and size without showing the window.</summary>
    internal void Prepare(TimerView timer, int dpi, DateTimeOffset now)
    {
        if (_dpi != dpi)
        {
            _dpi = dpi;
            DisposeFonts();
            _titleFont = new Font("Segoe UI Semibold", S(16), GraphicsUnit.Pixel);
            _textFont = new Font("Segoe UI", S(12), GraphicsUnit.Pixel);
            _buttonFont = new Font("Segoe UI Semibold", S(12), GraphicsUnit.Pixel);
        }
        _timer = timer;
        _time = TimeText(timer, now);
        AccessibleName = $"{timer.Name}{Suffix}. {_time}";
        (_hover, _pressed, _dragFrom, _moved) = (Part.None, Part.None, null, false);
        ClientSize = new Size(S(320), S(116));
        _open = true;
        Invalidate();
    }

    internal static string TimeText(TimerView t, DateTimeOffset now)
    {
        var end = (t.FinishedAt ?? t.EndsAt ?? now).ToLocalTime();
        string day = end.Date == now.ToLocalTime().Date ? "" : $"on {end.ToString("MMM d", System.Globalization.CultureInfo.GetCultureInfo("en-US"))} ";
        return $"Done {day}at {end:HH:mm} · Duration {Math.Round(t.Duration.TotalMinutes)} min";
    }

    /// <summary>Fits the saved position into the screen where it is visible; otherwise right side, vertically centered.</summary>
    internal static Point FitPosition(Point? saved, Size size, Rectangle primary, IReadOnlyList<Rectangle> areas, int margin)
    {
        if (saved is { } p)
        {
            var best = Rectangle.Empty;
            long most = 0;
            foreach (var area in areas)
            {
                var cut = Rectangle.Intersect(area, new Rectangle(p, size));
                long visible = (long)cut.Width * cut.Height;
                if (visible > most) (best, most) = (area, visible);
            }
            if (most > 0)
                return new Point(Math.Max(best.Left, Math.Min(p.X, best.Right - size.Width)), Math.Max(best.Top, Math.Min(p.Y, best.Bottom - size.Height)));
        }
        return new Point(primary.Right - size.Width - margin, primary.Top + (primary.Height - size.Height) / 2);
    }

    /// <summary>Shortens a text with "…" to the width.</summary>
    internal static string Shorten(IDeviceContext g, string text, Font font, int width)
    {
        if (Measure(g, text, font) <= width) return text;
        int n = text.Length;
        while (n > 0 && Measure(g, text[..n].TrimEnd() + "…", font) > width) n--;
        if (n > 0 && char.IsHighSurrogate(text[n - 1])) n--;
        return text[..n].TrimEnd() + "…";
    }

    private static int Measure(IDeviceContext g, string text, Font font) => TextRenderer.MeasureText(g, text, font, new Size(int.MaxValue, int.MaxValue), Flags).Width;

    private int S(int v) => (int)Math.Round(v * _dpi / 96.0);

    internal Rectangle Area(Part part) => part switch
    {
        Part.Close => new Rectangle(ClientSize.Width - S(32), S(6), S(26), S(26)),
        Part.Ok => new Rectangle(ClientSize.Width - S(14) - S(70), S(74), S(70), S(30)),
        Part.Repeat => new Rectangle(S(66), S(74), ClientSize.Width - S(66) - S(14) - S(70) - S(8), S(30)),
        _ => Rectangle.Empty,
    };

    private Part HitTest(Point p) =>
        Area(Part.Close).Contains(p) ? Part.Close : Area(Part.Ok).Contains(p) ? Part.Ok : Area(Part.Repeat).Contains(p) ? Part.Repeat : Part.None;

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_timer is null) return;
        var g = e.Graphics;
        g.Clear(Theme.Back);
        using (var accent = new SolidBrush(Theme.Cyan)) g.FillRectangle(accent, 0, 0, S(4), Height);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        DrawClock(g, new Rectangle(S(18), S(20), S(36), S(36)));

        int left = S(66), suffix = Measure(g, Suffix, _titleFont!);
        string name = Shorten(g, _timer.Name, _titleFont!, Area(Part.Close).Left - S(2) - left - suffix);
        int nameWidth = Measure(g, name, _titleFont!);
        TextRenderer.DrawText(g, name, _titleFont, new Rectangle(left, S(14), nameWidth + S(2), S(24)), Theme.Text, Flags);
        TextRenderer.DrawText(g, Suffix, _titleFont, new Rectangle(left + nameWidth, S(14), suffix + S(2), S(24)), Theme.Cyan, Flags);
        TextRenderer.DrawText(g, _time, _textFont, new Rectangle(left, S(40), ClientSize.Width - left - S(8), S(20)), Theme.Muted, Flags | TextFormatFlags.EndEllipsis);

        DrawButton(g, Part.Repeat, "Repeat timer", Theme.Cyan);
        DrawButton(g, Part.Ok, "OK", Theme.Border);

        var x = Area(Part.Close);
        if (_hover == Part.Close) FillRound(g, x, S(5), Theme.CardHover);
        x.Inflate(-S(8), -S(8));
        using var pen = new Pen(_hover == Part.Close ? Theme.Text : Theme.Muted, S(3) / 2f);
        g.DrawLine(pen, x.Left, x.Top, x.Right, x.Bottom);
        g.DrawLine(pen, x.Right, x.Top, x.Left, x.Bottom);
    }

    private void DrawClock(Graphics g, Rectangle r)
    {
        using var ring = new Pen(Theme.Cyan, S(5) / 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var face = new SolidBrush(Theme.Card);
        g.FillEllipse(face, r);
        g.DrawEllipse(ring, r);
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
        g.DrawLine(ring, cx - S(4), r.Y - S(5), cx + S(4), r.Y - S(5)); // stopwatch button
        g.DrawLine(ring, cx, r.Y - S(5), cx, r.Y);
        using var check = new Pen(Theme.Text, S(3)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(check, [new PointF(cx - S(8), cy + S(1)), new PointF(cx - S(2), cy + S(7)), new PointF(cx + S(8), cy - S(5))]);
    }

    private void DrawButton(Graphics g, Part part, string text, Color border)
    {
        var r = Area(part);
        FillRound(g, r, S(6), _hover == part ? Theme.CardHover : Theme.Card);
        using (var pen = new Pen(border, Math.Max(1, S(1)))) g.DrawRoundedRectangle(pen, r, new Size(S(12), S(12)));
        TextRenderer.DrawText(g, text, _buttonFont, r, Theme.Text, Flags | TextFormatFlags.HorizontalCenter);
    }

    private static void FillRound(Graphics g, Rectangle r, int radius, Color color)
    {
        using var brush = new SolidBrush(color);
        g.FillRoundedRectangle(brush, r, new Size(radius * 2, radius * 2));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !_open) return;
        _pressed = HitTest(e.Location);
        _dragFrom = _pressed == Part.None ? e.Location : null;
        _moved = false;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragFrom is { } from)
        {
            if (e.Location == from) return;
            Location = new Point(Left + e.X - from.X, Top + e.Y - from.Y);
            _moved = true;
            return;
        }
        SetHover(HitTest(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(Part.None);
    }

    private void SetHover(Part part)
    {
        if (_hover == part) return;
        _hover = part;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        var pressed = _pressed;
        _pressed = Part.None;
        EndDrag();
        if (pressed != Part.None && HitTest(e.Location) == pressed) Answer(pressed == Part.Repeat);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) EndDrag(); // e.g. Alt+Tab in the middle of a drag
    }

    private void EndDrag()
    {
        bool moved = _moved && _dragFrom is not null;
        _dragFrom = null;
        _moved = false;
        if (moved) MovedByUser?.Invoke(Location);
    }

    /// <summary>Exactly one answer per alert; any further click is ignored.</summary>
    private void Answer(bool repeat)
    {
        if (!_open) return;
        _open = false;
        Hide();
        (repeat ? RepeatRequested : Acknowledged)?.Invoke();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Answer(false); }
        base.OnFormClosing(e);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2, border = ColorTranslator.ToWin32(Theme.Border);
        DwmSetWindowAttribute(Handle, 33, ref round, 4);  // Windows 11: rounded corners
        DwmSetWindowAttribute(Handle, 34, ref border, 4); // and a matching border
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = 3; return; } // WM_MOUSEACTIVATE → MA_NOACTIVATE
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        _open = false;
        _dragFrom = null;
        if (disposing) DisposeFonts();
        base.Dispose(disposing);
    }

    private void DisposeFonts()
    {
        _titleFont?.Dispose();
        _textFont?.Dispose();
        _buttonFont?.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);
}
