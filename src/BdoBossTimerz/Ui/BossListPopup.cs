using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using BdoBossTimerz.Core;

namespace BdoBossTimerz.Ui;

/// <summary>Everything the window shows.</summary>
public sealed record PopupModel(IReadOnlyList<BossSpawn> Spawns, IReadOnlyList<EventDef> Events, DateOnly? Updated, TimerView Timer, DateTimeOffset Now);

internal enum PopupAction { None, Start, Reset, Edit }
internal enum ItemKind { Card, Line, Text, Emblem, Tag, Bar, Check, Button }
internal enum FontId { Small, Body, Strong, Title, Large, Huge }
internal enum TextAlign { Left, Center, Right }

/// <summary>One drawn element. Comparing two states by value yields exactly the areas to repaint.</summary>
internal readonly record struct PopupItem(ItemKind Kind, Rectangle Bounds, string Text = "", FontId Font = FontId.Body,
    Color Color = default, TextAlign Align = TextAlign.Left, PopupAction Action = PopupAction.None, bool Primary = false, int Value = 0);

/// <summary>Owner-drawn window. <see cref="SetContent"/> builds a list of elements; only changed ones are repainted.</summary>
public sealed class BossListPopup : Form
{
    private const int ContentWidth = 384, Edge = 12, Pad = 12, MaxEvents = 3;
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

    private readonly SolidBrush _brush = new(Color.Black);
    private readonly Pen _pen = new(Color.Black);
    private Font[] _fonts = [];
    private float _scale = 1;
    private List<PopupItem> _items = [];
    private PopupModel? _model;
    private PopupAction _hover, _pressed;
    private bool _dwmBorder;

    public DateTime LastHidden { get; private set; } = DateTime.MinValue;

    public event Action? TimerStart;       // also "Repeat"
    public event Action? TimerReset;       // Cancel or OK
    public event Action? TimerEdit;

    public BossListPopup()
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        BackColor = Theme.Back;
        SetDpi(DeviceDpi);
        Deactivate += (_, _) => Hide();
        VisibleChanged += (_, _) =>
        {
            if (Visible) return;
            LastHidden = DateTime.UtcNow;
            _pressed = PopupAction.None;
            SetHover(PopupAction.None);
        };
    }

    protected override bool ShowWithoutActivation => false;

    // Alt+F4 only hides; otherwise the window would be gone until restart.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }

    internal IReadOnlyList<PopupItem> Items => _items;
    /// <summary>Tests only: fixed maximum height instead of the work area height.</summary>
    internal int? MaxHeight;

    public void SetContent(PopupModel m)
    {
        _model = m;
        var old = _items;
        int max = MaxHeight ?? WorkArea.Height - 2 * S(8);
        int height, rows = m.Spawns.Count;
        do { (_items, height) = Build(m, rows); } while (height > max && --rows > 0);

        var size = new Size(S(ContentWidth), height);
        bool resized = ClientSize != size;
        if (resized)
        {
            ClientSize = size;
            if (Visible) Place();
        }
        if (resized || old.Count != _items.Count) Invalidate();
        else
            for (int i = 0; i < old.Count; i++)
                if (old[i] != _items[i])
                {
                    Invalidate(old[i].Bounds);
                    if (old[i].Bounds != _items[i].Bounds) Invalidate(_items[i].Bounds);
                }

        // After a change the mouse may be over a different button.
        if (Visible) SetHover(HitTest(PointToClient(Cursor.Position)));
    }

    /// <summary>Screen the window opens on; null = main screen.</summary>
    internal string? ScreenName;

    private Rectangle WorkArea => TaskbarWidget.ScreenOrPrimary(ScreenName).WorkingArea;

    public void ShowNearTray()
    {
        Place();
        Show();
        Activate();
    }

    private void Place()
    {
        var wa = WorkArea;
        Location = new Point(Math.Max(wa.Left, wa.Right - Width - S(8)), Math.Max(wa.Top, wa.Bottom - Height - S(8)));
    }

    // ---------- Layout ----------

    private int S(float dip) => (int)MathF.Round(dip * _scale);

    private (List<PopupItem>, int Height) Build(PopupModel m, int maxSpawns)
    {
        var items = new List<PopupItem>(64);
        int x = S(Edge), w = S(ContentWidth) - 2 * x;
        int y = BuildNext(items, m, x, S(Edge), w);
        y = BuildList(items, m, maxSpawns, x, y, w);
        y = BuildTimer(items, m, x, y + S(10), w);
        y = BuildFooter(items, m, x + S(Pad), y + S(8), w - 2 * S(Pad));
        return (items, y + S(10));
    }

    private int BuildNext(List<PopupItem> items, PopupModel m, int x, int y, int w)
    {
        int left = x + S(Pad), inner = w - 2 * S(Pad), top = y + S(10);
        if (m.Spawns.Count == 0)
        {
            items.Add(new(ItemKind.Card, new(x, y, w, S(70)), Color: Theme.Border));
            items.Add(new(ItemKind.Text, new(left, top + S(2), inner, S(24)), "No spawns found", FontId.Title, Theme.Text));
            items.Add(new(ItemKind.Text, new(left, top + S(27), inner, S(20)), "The schedule has no upcoming boss.", FontId.Body, Theme.Muted));
            return y + S(70);
        }

        var s = m.Spawns[0];
        var rest = s.At - m.Now;
        var accent = Theme.ForRemaining(rest);
        int h = S(120);
        items.Add(new(ItemKind.Card, new(x, y, w, h), Color: rest.TotalMinutes <= 15 ? accent : Theme.Border));
        items.Add(new(ItemKind.Text, new(left, top, inner - S(50), S(17)), "Next boss", FontId.Small, Theme.Muted));
        if (s.IsEvent) items.Add(new(ItemKind.Tag, new(left + inner - S(42), top, S(42), S(16)), "Event", FontId.Small, Theme.Gold, TextAlign.Center));

        // One or two large icons side by side, otherwise 2 × 2.
        int n = Math.Min(4, s.BossNames.Count), rows = n > 2 ? 2 : 1, size = n > 2 ? S(34) : n == 2 ? S(50) : S(64), gap = S(6);
        int areaTop = top + S(22), areaH = S(74), ey = areaTop + (areaH - rows * size - (rows - 1) * gap) / 2;
        for (int i = 0; i < n; i++)
            items.Add(new(ItemKind.Emblem, new(left + i % 2 * (size + gap), ey + i / 2 * (size + gap), size, size), s.BossNames[i]));

        int tx = left + Math.Min(2, n) * (size + gap) + S(8), tw = left + inner - tx;
        int ty = areaTop - S(3);
        items.Add(new(ItemKind.Text, new(tx, ty, tw, S(22)), Names(s), FontId.Title, Theme.Text));
        items.Add(new(ItemKind.Text, new(tx, ty += S(22), tw, S(40)), LongRest(rest), FontId.Huge, accent));
        items.Add(new(ItemKind.Text, new(tx, ty + S(40), tw, S(18)), $"{Day(s.At, m.Now)}, {s.At.ToLocalTime():HH:mm}", FontId.Body, Theme.Muted));
        return y + h;
    }

    private int BuildList(List<PopupItem> items, PopupModel m, int count, int x, int y, int w)
    {
        int left = x + S(Pad), inner = w - 2 * S(Pad);
        int slots = 1;
        for (int i = 1; i < count; i++) slots = Math.Clamp(m.Spawns[i].BossNames.Count, slots, 3);
        int rowH = S(28), icon = S(22), step = icon + S(4), timeW = S(66), restW = S(52);
        string? day = null;
        for (int i = 1; i < count; i++)
        {
            var s = m.Spawns[i];
            string d = Day(s.At, m.Now);
            if (d != day)
            {
                day = d;
                y += S(10);
                int dayW = TextRenderer.MeasureText(d, _fonts[(int)FontId.Strong], Size.Empty, TextFormatFlags.NoPadding).Width + S(2);
                items.Add(new(ItemKind.Text, new(left, y, dayW, S(20)), d, FontId.Strong, Theme.Text));
                items.Add(new(ItemKind.Line, new(left + dayW + S(8), y + S(11), inner - dayW - S(8), 1), Color: Theme.Border));
                y += S(22);
            }
            var rest = s.At - m.Now;
            items.Add(new(ItemKind.Text, new(left, y, timeW, rowH), s.At.ToLocalTime().ToString("ddd HH:mm", En), FontId.Body, Theme.Muted));
            int n = Math.Min(slots, s.BossNames.Count), nameX = left + timeW + slots * step + S(4);
            for (int k = 0; k < n; k++) // right-aligned, directly next to the name
                items.Add(new(ItemKind.Emblem, new(left + timeW + (slots - n + k) * step, y + (rowH - icon) / 2, icon, icon), s.BossNames[k]));
            int restX = left + inner - restW, nameEnd = restX - S(4);
            if (s.IsEvent)
            {
                nameEnd -= S(42);
                items.Add(new(ItemKind.Tag, new(nameEnd, y + (rowH - S(16)) / 2, S(42), S(16)), "Event", FontId.Small, Theme.Gold, TextAlign.Center));
                nameEnd -= S(6);
            }
            items.Add(new(ItemKind.Text, new(nameX, y, nameEnd - nameX, rowH), Names(s), FontId.Body, Theme.Text));
            items.Add(new(ItemKind.Text, new(restX, y, restW, rowH), ShortRest(rest), FontId.Strong,
                rest.TotalMinutes <= 15 ? Theme.ForRemaining(rest) : Theme.Text, TextAlign.Right));
            y += rowH;
        }
        return y;
    }

    private int BuildTimer(List<PopupItem> items, PopupModel m, int x, int y, int w)
    {
        var t = m.Timer;
        int left = x + S(Pad), inner = w - 2 * S(Pad), right = left + inner, cy = y + S(10);
        int btnH = S(30), gap = S(6), editW = S(88);
        int card = items.Count;
        items.Add(default); // card, once the height is known
        items.Add(new(ItemKind.Text, new(left, cy, S(80), S(17)), "My timer", FontId.Small, Theme.Muted));
        int captionX = left + S(86), captionW = right - captionX;

        switch (t.State)
        {
            case TimerState.Running:
            {
                var rest = (t.EndsAt ?? m.Now) - m.Now;
                if (t.EndsAt is { } end)
                    items.Add(new(ItemKind.Text, new(captionX, cy, captionW, S(17)), $"done at {end.ToLocalTime():HH:mm}", FontId.Small, Theme.Muted, TextAlign.Right));
                cy += S(20);
                items.Add(new(ItemKind.Text, new(left, cy, inner, S(22)), t.Name, FontId.Title, Theme.Text));
                cy += S(24);
                int cancelW = S(84), bx = right - editW - gap - cancelW;
                items.Add(new(ItemKind.Text, new(left, cy, bx - S(6) - left, S(34)), LongRest(rest), FontId.Large, Theme.Cyan));
                items.Add(Button(bx, cy + S(2), cancelW, btnH, "Cancel", PopupAction.Reset));
                items.Add(Button(right - editW, cy + S(2), editW, btnH, "Edit", PopupAction.Edit));
                cy += S(44);
                double done = t.Duration > TimeSpan.Zero ? Math.Clamp(1 - rest / t.Duration, 0, 1) : 1;
                items.Add(new(ItemKind.Bar, new(left, cy, inner, S(6)), Color: Theme.Cyan, Value: (int)(inner * done)));
                cy += S(6);
                break;
            }
            case TimerState.Finished:
            {
                cy += S(22);
                int icon = S(36), tx = left + icon + S(10), okW = S(84);
                items.Add(new(ItemKind.Check, new(left, cy + S(2), icon, icon), Color: Theme.Magenta));
                items.Add(new(ItemKind.Text, new(tx, cy, right - tx, S(22)), $"{t.Name} complete", FontId.Title, Theme.Text));
                if (t.FinishedAt is { } at)
                    items.Add(new(ItemKind.Text, new(tx, cy + S(22), right - tx, S(18)), $"since {at.ToLocalTime():HH:mm}", FontId.Body, Theme.Muted));
                cy += S(50);
                items.Add(Button(left, cy, okW, btnH, "OK", PopupAction.Reset));
                items.Add(Button(left + okW + gap, cy, inner - okW - gap, btnH, "Repeat timer", PopupAction.Start, Theme.Magenta));
                cy += btnH;
                break;
            }
            default:
            {
                if (GlobalHotkey.Display(t.Hotkey) is { Length: > 0 } key)
                    items.Add(new(ItemKind.Text, new(captionX, cy, captionW, S(17)), $"Key: {key}", FontId.Small, Theme.Muted, TextAlign.Right));
                cy += S(22);
                int startW = S(68), bx = right - editW - gap - startW, tw = bx - S(8) - left;
                items.Add(new(ItemKind.Text, new(left, cy, tw, S(22)), t.Name, FontId.Title, Theme.Text));
                items.Add(new(ItemKind.Text, new(left, cy + S(22), tw, S(18)), DurationText(t.Duration), FontId.Body, Theme.Muted));
                items.Add(Button(bx, cy + S(5), startW, btnH, "Start", PopupAction.Start, Theme.Cyan));
                items.Add(Button(right - editW, cy + S(5), editW, btnH, "Edit", PopupAction.Edit));
                cy += S(40);
                break;
            }
        }
        cy += S(12);
        bool finished = t.State == TimerState.Finished;
        items[card] = new(ItemKind.Card, new(x, y, w, cy - y), Color: finished ? Theme.Magenta : Theme.Border, Primary: finished);
        return cy;
    }

    /// <summary>Main button filled with <paramref name="fill"/>, otherwise outlined only.</summary>
    private static PopupItem Button(int x, int y, int w, int h, string text, PopupAction action, Color? fill = null) =>
        new(ItemKind.Button, new(x, y, w, h), text, FontId.Strong, fill ?? Theme.Text, TextAlign.Center, action, fill != null);

    private int BuildFooter(List<PopupItem> items, PopupModel m, int x, int y, int w)
    {
        int h = S(18), dateW = S(96), shown = Math.Min(MaxEvents, m.Events.Count);
        for (int i = 0; i < shown; i++, y += h)
        {
            var e = m.Events[i];
            items.Add(new(ItemKind.Text, new(x, y, w - dateW - S(6), h), e.Name, FontId.Small, Theme.Gold));
            items.Add(new(ItemKind.Text, new(x + w - dateW, y, dateW, h), $"until {e.ValidTo.ToString("MMM d", En)}", FontId.Small, Theme.Muted, TextAlign.Right));
        }
        var foot = new List<string>(2);
        if (m.Events.Count > shown) foot.Add($"+ {m.Events.Count - shown} more events");
        if (m.Updated is { } u) foot.Add($"Schedule updated {u.ToString("MMM d, yyyy", En)}");
        if (foot.Count == 0) return y;
        items.Add(new(ItemKind.Text, new(x, y, w, h), string.Join(" · ", foot), FontId.Small, Theme.Muted));
        return y + h;
    }

    // ---------- Text ----------

    private static string Names(BossSpawn s) => string.Join(", ", s.BossNames);

    private static string Day(DateTimeOffset at, DateTimeOffset now)
    {
        var d = at.ToLocalTime().Date;
        int days = (d - now.ToLocalTime().Date).Days;
        return days <= 0 ? "Today" : days == 1 ? "Tomorrow" : d.ToString("dddd", En);
    }

    /// <summary>Under an hour mm:ss, otherwise "3 h 12 min".</summary>
    internal static string LongRest(TimeSpan r)
    {
        if (r <= TimeSpan.Zero) return "now";
        int sec = (int)Math.Ceiling(r.TotalSeconds);
        if (sec < 3600) return $"{sec / 60:00}:{sec % 60:00}";
        int min = (int)Math.Ceiling(r.TotalMinutes);
        return $"{min / 60} h {min % 60:00} min";
    }

    /// <summary>"57 min" or "3 h 05".</summary>
    internal static string ShortRest(TimeSpan r)
    {
        if (r <= TimeSpan.Zero) return "now";
        int min = (int)Math.Ceiling(r.TotalMinutes);
        return min < 60 ? $"{min} min" : $"{min / 60} h {min % 60:00}";
    }

    private static string DurationText(TimeSpan d)
    {
        int min = (int)Math.Round(d.TotalMinutes);
        return min < 60 ? $"{min} min" : min % 60 == 0 ? $"{min / 60} h" : $"{min / 60} h {min % 60:00} min";
    }

    // ---------- Painting ----------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var it in _items)
            if (e.ClipRectangle.IntersectsWith(it.Bounds)) DrawItem(g, it);
        if (_dwmBorder) return;
        g.SmoothingMode = SmoothingMode.None;
        _pen.Color = Theme.Border;
        _pen.Width = 1;
        g.DrawRectangle(_pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    private void DrawItem(Graphics g, in PopupItem it)
    {
        var r = it.Bounds;
        switch (it.Kind)
        {
            case ItemKind.Card:
                Box(g, r, S(8), it.Primary ? BossEmblem.Mix(Theme.Card, it.Color, 0.16f) : Theme.Card, it.Color);
                break;
            case ItemKind.Line:
                _brush.Color = it.Color;
                g.FillRectangle(_brush, r);
                break;
            case ItemKind.Text:
                DrawText(g, it, it.Color);
                break;
            case ItemKind.Emblem:
                BossEmblem.Draw(g, r, it.Text);
                break;
            case ItemKind.Tag:
                Box(g, r, r.Height / 2, BossEmblem.Mix(Theme.Card, it.Color, 0.14f), BossEmblem.Mix(Theme.Card, it.Color, 0.55f));
                DrawText(g, it, it.Color);
                break;
            case ItemKind.Bar:
                Box(g, r, r.Height / 2, Theme.Border, null);
                if (it.Value > 0) Box(g, r with { Width = Math.Max(it.Value, r.Height) }, r.Height / 2, it.Color, null);
                break;
            case ItemKind.Check:
                _brush.Color = it.Color;
                g.FillEllipse(_brush, r.X, r.Y, r.Width - 1, r.Height - 1);
                _pen.Color = Color.White;
                _pen.Width = r.Width * 0.1f;
                g.DrawLines(_pen, new PointF[] { new(r.X + r.Width * 0.28f, r.Y + r.Height * 0.5f), new(r.X + r.Width * 0.43f, r.Y + r.Height * 0.65f), new(r.X + r.Width * 0.7f, r.Y + r.Height * 0.34f) });
                break;
            case ItemKind.Button:
                bool hover = it.Action == _hover;
                if (it.Primary) Box(g, r, S(6), hover ? BossEmblem.Mix(it.Color, Color.White, 0.35f) : it.Color, null);
                else Box(g, r, S(6), hover ? Theme.CardHover : Theme.Back, hover ? Theme.Muted : Theme.Border);
                DrawText(g, it, it.Primary ? Theme.Back : it.Color);
                break;
        }
    }

    private void DrawText(Graphics g, in PopupItem it, Color color) =>
        TextRenderer.DrawText(g, it.Text, _fonts[(int)it.Font], it.Bounds, color,
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
            | it.Align switch { TextAlign.Right => TextFormatFlags.Right, TextAlign.Center => TextFormatFlags.HorizontalCenter, _ => TextFormatFlags.Left });

    private void Box(Graphics g, Rectangle r, int radius, Color fill, Color? border)
    {
        using var path = new GraphicsPath();
        BossEmblem.Round(path, r.X, r.Y, r.Width - 1, r.Height - 1, radius);
        _brush.Color = fill;
        g.FillPath(_brush, path);
        if (border is not { } b) return;
        _pen.Color = b;
        _pen.Width = 1;
        g.DrawPath(_pen, path);
    }

    // ---------- Mouse ----------

    internal PopupAction HitTest(Point p)
    {
        foreach (var it in _items)
            if (it.Kind == ItemKind.Button && it.Bounds.Contains(p)) return it.Action;
        return PopupAction.None;
    }

    private void SetHover(PopupAction a)
    {
        if (a == _hover) return;
        foreach (var it in _items)
            if (it.Kind == ItemKind.Button && (it.Action == _hover || it.Action == a)) Invalidate(it.Bounds);
        _hover = a;
        Cursor = a == PopupAction.None ? Cursors.Default : Cursors.Hand;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        SetHover(HitTest(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(PopupAction.None);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        // A double click counts once: otherwise the second click on "Start" would already hit "Cancel".
        _pressed = e.Button == MouseButtons.Left && e.Clicks == 1 ? HitTest(e.Location) : PopupAction.None;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var a = _pressed;
        _pressed = PopupAction.None;
        if (a == PopupAction.None || a != HitTest(e.Location)) return;
        (a switch { PopupAction.Start => TimerStart, PopupAction.Reset => TimerReset, _ => TimerEdit })?.Invoke();
    }

    // ---------- Window ----------

    internal void SetDpi(int dpi)
    {
        _scale = dpi / 96f;
        DisposeFonts();
        Font F(string family, float px) => new(family, px * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _fonts = [F("Segoe UI", 12), F("Segoe UI", 13), F("Segoe UI Semibold", 13), F("Segoe UI Semibold", 16), F("Segoe UI Semibold", 24), F("Segoe UI Semibold", 30)];
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        SetDpi(e.DeviceDpiNew);
        if (_model != null) SetContent(_model);
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int round = 2 /* DWMWCP_ROUND */, color = ColorTranslator.ToWin32(Theme.Border);
            _ = DwmSetWindowAttribute(Handle, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, 4);
            _dwmBorder = DwmSetWindowAttribute(Handle, 34 /* DWMWA_BORDER_COLOR */, ref color, 4) == 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { } // then square with its own border line
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void DisposeFonts() { foreach (var f in _fonts) f.Dispose(); }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        DisposeFonts();
        _brush.Dispose();
        _pen.Dispose();
    }
}
