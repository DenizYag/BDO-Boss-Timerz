using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace BdoBossTimerz.Ui;

/// <summary>Draws the remaining time as neon digits (with a glow edge) on a near-black background.</summary>
public static class IconRenderer
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static readonly Color Cyan = Color.FromArgb(0, 240, 255);     // plenty of time
    private static readonly Color Magenta = Color.FromArgb(255, 45, 220); // ≤ 15 min
    private static readonly Color Hot = Color.FromArgb(255, 50, 90);      // ≤ 5 min, "!" and "?"
    private static readonly Color Back = Color.FromArgb(235, 8, 8, 16);

    // A narrow font fits 2 digits more cleanly into 16 px; looked up once.
    private static readonly FontFamily Family = PickFamily();

    internal static Color ColorFor(string text)
    {
        if (text is "!" or "?") return Hot;
        if (int.TryParse(text, out int min)) return min <= 5 ? Hot : min <= 15 ? Magenta : Cyan;
        return Cyan; // "2h", "9+"
    }

    /// <summary>Returns an icon that must be freed with <see cref="Release"/>.</summary>
    public static Icon Render(string text)
    {
        var size = SystemInformation.SmallIconSize;
        int w = size.Width, h = size.Height;
        var neon = ColorFor(text);
        using var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            float rad = h / 4f;
            using (var frame = RoundedRect(new RectangleF(0.5f, 0.5f, w - 1f, h - 1f), rad))
            using (var back = new SolidBrush(Back))
            using (var rim = new Pen(Color.FromArgb(150, neon), Math.Max(1f, h / 16f)))
            {
                g.FillPath(back, frame);
                g.DrawPath(rim, frame);
            }

            // Text as a path, scaled to the inner area and centered → sharp and evenly sized.
            using var glyphs = new GraphicsPath();
            using (var fmt = new StringFormat(StringFormat.GenericTypographic))
                glyphs.AddString(text, Family, (int)FontStyle.Bold, 100f, PointF.Empty, fmt);
            var b = glyphs.GetBounds();
            if (b.Width > 0 && b.Height > 0)
            {
                float pad = Math.Max(2f, h / 8f);
                float boxW = w - 2 * pad, boxH = h - 2 * pad;
                float scale = Math.Min(boxW / b.Width, boxH / b.Height);
                using var m = new Matrix();
                m.Translate(w / 2f, h / 2f);
                m.Scale(scale, scale);
                m.Translate(-(b.X + b.Width / 2f), -(b.Y + b.Height / 2f));
                glyphs.Transform(m);

                // Glow: a thin semi-transparent stroke around the digits, then the bright core.
                // A wide glow would fill the gaps at 16 px.
                using (var glow = new Pen(Color.FromArgb(110, neon), Math.Max(1f, h / 14f)) { LineJoin = LineJoin.Round })
                    g.DrawPath(glow, glyphs);
                using var core = new SolidBrush(Blend(neon, Color.White, 0.2f));
                g.FillPath(core, glyphs);
            }
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    public static void Release(Icon? icon)
    {
        if (icon == null) return;
        IntPtr h = icon.Handle;
        icon.Dispose();
        DestroyIcon(h);
    }

    private static FontFamily PickFamily()
    {
        foreach (var name in new[] { "Bahnschrift SemiBold Condensed", "Bahnschrift", "Segoe UI" })
        {
            try { return new FontFamily(name); } catch (ArgumentException) { }
        }
        return FontFamily.GenericSansSerif;
    }

    private static Color Blend(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    private static GraphicsPath RoundedRect(RectangleF r, float rad)
    {
        float d = rad * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
