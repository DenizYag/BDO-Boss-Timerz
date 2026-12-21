using System.Drawing.Drawing2D;
using System.Globalization;

namespace BdoBossTimerz.Ui;

/// <summary>Simple vector badges per boss, used when no portrait is available. Drawn in a 100 × 100 unit box.</summary>
internal static class BossEmblem
{
    public static void Draw(Graphics g, RectangleF r, string bossName)
    {
        var state = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float size = Math.Min(r.Width, r.Height);
            g.TranslateTransform(r.X + (r.Width - size) / 2, r.Y + (r.Height - size) / 2);
            g.ScaleTransform(size / 100, size / 100);

            var color = ColorFor(bossName);
            if (Portrait(bossName) is { } img)
            {
                using var face = new SolidBrush(Mix(color, Color.Black, 0.6f));
                g.FillEllipse(face, 2, 2, 96, 96);
                using (var clip = new GraphicsPath())
                {
                    clip.AddEllipse(5, 5, 90, 90);
                    var old = g.Clip;
                    g.SetClip(clip, CombineMode.Intersect);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(img, 5, 5, 90, 90);
                    g.Clip = old;
                    old.Dispose();
                }
                using var edge = new Pen(Mix(color, Color.White, 0.25f), 6);
                g.DrawEllipse(edge, 4, 4, 92, 92);
                return;
            }
            using (var back = new LinearGradientBrush(new RectangleF(0, 0, 100, 100), color, Mix(color, Color.Black, 0.45f), 90f))
                g.FillEllipse(back, 2, 2, 96, 96);
            using (var ring = new Pen(Mix(color, Color.White, 0.35f), 4))
                g.DrawEllipse(ring, 4, 4, 92, 92);

            using var light = new SolidBrush(Mix(color, Color.White, 0.9f));
            using var dark = new SolidBrush(Mix(color, Color.Black, 0.62f));
            Motif(g, bossName, light, dark);
        }
        finally { g.Restore(state); }
    }

    /// <summary>Folder with portraits (file name = slug of the name, .png); if an image is missing, the badge is drawn.</summary>
    internal static string PortraitFolder { get; set; } = Path.Combine(AppContext.BaseDirectory, "portraits");
    private static readonly Dictionary<string, Image?> Portraits = [];

    /// <summary>Loaded once and kept (96 × 96 each, under 0.5 MB in total); the file is not locked.</summary>
    internal static Image? Portrait(string name)
    {
        lock (Portraits) return LoadPortrait(name);
    }

    private static Image? LoadPortrait(string name)
    {
        if (Portraits.TryGetValue(name, out var img)) return img;
        string path = Path.Combine(PortraitFolder, VoiceClips.Slug(name) + ".png");
        try
        {
            if (File.Exists(path)) { using var file = Image.FromFile(path); img = new Bitmap(file); }
        }
        catch (Exception ex) when (ex is OutOfMemoryException or IOException or ArgumentException or UnauthorizedAccessException) { img = null; }
        return Portraits[name] = img;
    }

    internal static void ClearPortraits()
    {
        lock (Portraits)
        {
            foreach (var img in Portraits.Values) img?.Dispose();
            Portraits.Clear();
        }
    }

    internal static bool IsKnown(string name) => Known(name) != null;

    internal static Color ColorFor(string name) => Known(name) ?? FromName(name);

    private static Color? Known(string name) => name switch
    {
        "Kzarka" => Color.FromArgb(214, 34, 48),
        "Garmoth" => Color.FromArgb(240, 98, 20),
        "Karanda" => Color.FromArgb(58, 128, 245),
        "Kutum" => Color.FromArgb(146, 76, 220),
        "Nouver" => Color.FromArgb(196, 152, 88),
        "Vell" => Color.FromArgb(0, 142, 178),
        "Offin" => Color.FromArgb(62, 168, 66),
        "Quint" => Color.FromArgb(112, 124, 148),
        "Muraka" => Color.FromArgb(150, 92, 56),
        "Golden Pig King" => Color.FromArgb(232, 170, 12),
        "Bulgasal" => Color.FromArgb(232, 54, 136),
        "Uturi" => Color.FromArgb(84, 84, 214),
        "Sangoon" => Color.FromArgb(0, 168, 128),
        "Rawr-Rawr" => Color.FromArgb(142, 188, 32),
        "Holiday Gift Box" => Color.FromArgb(104, 178, 226),
        _ => null,
    };

    private static void Motif(Graphics g, string name, Brush light, Brush dark)
    {
        using var p = new GraphicsPath { FillMode = FillMode.Winding };
        switch (name)
        {
            case "Kzarka": // three claw marks
                for (int dx = -21; dx <= 21; dx += 21)
                {
                    p.StartFigure();
                    p.AddBezier(62 + dx, 20, 64 + dx, 44, 56 + dx, 64, 36 + dx, 82);
                    p.AddBezier(36 + dx, 82, 42 + dx, 62, 46 + dx, 42, 62 + dx, 20);
                    p.CloseFigure();
                }
                g.FillPath(light, p);
                using (var edge = new Pen(light, 4) { LineJoin = LineJoin.Round }) g.DrawPath(edge, p);
                break;

            case "Garmoth": // horned dragon head in profile
                p.AddPolygon(new PointF[] { new(13, 53), new(22, 42), new(40, 36), new(50, 28), new(84, 15), new(67, 33), new(90, 34),
                    new(72, 47), new(82, 62), new(78, 84), new(48, 86), new(50, 74), new(24, 72), new(27, 64), new(46, 59), new(16, 60) });
                g.FillPath(light, p);
                g.FillPolygon(dark, new PointF[] { new(42, 46), new(57, 41), new(53, 51) });
                break;

            case "Karanda": // spread wings
                for (int s = -1; s <= 1; s += 2)
                {
                    p.StartFigure();
                    p.AddBezier(50 + s * 3, 74, 50 + s * 3, 48, 50 + s * 14, 30, 50 + s * 40, 24);
                    p.AddLines(new PointF[] { new(50 + s * 40, 24), new(50 + s * 37, 42), new(50 + s * 30, 43), new(50 + s * 31, 56),
                        new(50 + s * 22, 56), new(50 + s * 21, 68), new(50 + s * 13, 66) });
                    p.CloseFigure();
                }
                g.FillPath(light, p);
                break;

            case "Kutum": // scarab
                using (var leg = new Pen(light, 6) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    for (int s = -1; s <= 1; s += 2)
                    {
                        g.DrawLines(leg, new PointF[] { new(50 + s * 14, 44), new(50 + s * 28, 36), new(50 + s * 27, 24) });
                        g.DrawLine(leg, 50 + s * 14, 56, 50 + s * 34, 56);
                        g.DrawLines(leg, new PointF[] { new(50 + s * 14, 66), new(50 + s * 27, 72), new(50 + s * 26, 82) });
                    }
                g.FillEllipse(light, 38, 18, 24, 22);
                g.FillEllipse(light, 30, 34, 40, 50);
                using (var line = new Pen(dark, 5))
                {
                    g.DrawLine(line, 50, 46, 50, 84);
                    g.DrawArc(line, 28, 20, 44, 27, 15, 150);
                }
                break;

            case "Nouver": // dragon eye
                p.AddBezier(12, 50, 30, 20, 70, 20, 88, 50);
                p.AddBezier(88, 50, 70, 80, 30, 80, 12, 50);
                g.FillPath(light, p);
                g.FillEllipse(dark, 42, 27, 16, 46);
                break;

            case "Vell": // breaking wave
                p.AddBezier(12, 72, 18, 40, 38, 18, 60, 20);
                p.AddBezier(60, 20, 76, 22, 84, 34, 82, 46);
                p.AddBezier(82, 46, 74, 36, 60, 38, 58, 50);
                p.AddBezier(58, 50, 57, 62, 72, 68, 89, 64);
                p.AddBezier(89, 64, 80, 84, 24, 88, 12, 72);
                g.FillPath(light, p);
                break;

            case "Offin": // leaf
                p.AddBezier(24, 78, 12, 36, 42, 18, 82, 18);
                p.AddBezier(82, 18, 84, 60, 64, 88, 24, 78);
                g.FillPath(light, p);
                using (var vein = new Pen(dark, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(vein, 18, 84, 66, 34);
                    g.DrawLine(vein, 44, 57, 43, 38);
                    g.DrawLine(vein, 44, 57, 64, 57);
                }
                break;

            case "Quint": // troll fist
                for (int i = 0; i < 4; i++) Round(p, 20 + i * 15.5f, 24, 13.5f, 32, 6);
                Round(p, 20, 47, 60, 24, 8);
                Round(p, 32, 66, 38, 18, 3);
                g.FillPath(light, p);
                using (var thumb = new Pen(dark, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(thumb, new PointF[] { new(22, 53), new(54, 53), new(58, 59), new(52, 65), new(38, 65) });
                break;

            case "Muraka": // spiked club
                g.TranslateTransform(50, 50);
                g.RotateTransform(45);
                g.FillPolygon(light, new PointF[] { new(-7, 0), new(7, 0), new(5, 41), new(-5, 41) });
                g.FillEllipse(light, -16, -38, 32, 44);
                for (int s = -1; s <= 1; s += 2)
                    for (int y = -32; y <= -6; y += 13)
                        g.FillPolygon(light, new PointF[] { new(s * 10, y - 1), new(s * 26, y + 3), new(s * 10, y + 9) });
                using (var band = new Pen(dark, 4))
                {
                    g.DrawLine(band, -13, -24, 13, -15);
                    g.DrawLine(band, -14, -11, 11, -2);
                }
                break;

            case "Golden Pig King": // snout with crown
                g.FillPolygon(light, new PointF[] { new(29, 40), new(23, 17), new(39, 27), new(50, 11), new(61, 27), new(77, 17), new(71, 40) });
                g.FillEllipse(light, 19, 45, 62, 40);
                g.FillEllipse(dark, 33, 55, 11, 20);
                g.FillEllipse(dark, 56, 55, 11, 20);
                break;

            case "Bulgasal": // flame
                p.AddBezier(54, 10, 58, 32, 80, 42, 77, 64);
                p.AddBezier(77, 64, 74, 90, 28, 92, 24, 64);
                p.AddBezier(24, 64, 22, 50, 32, 42, 35, 32);
                p.AddBezier(35, 32, 40, 38, 42, 42, 43, 46);
                p.AddBezier(43, 46, 52, 36, 54, 24, 54, 10);
                g.FillPath(light, p);
                p.Reset();
                p.AddBezier(53, 48, 56, 58, 65, 62, 63, 72);
                p.AddBezier(63, 72, 60, 84, 41, 84, 39, 71);
                p.AddBezier(39, 71, 39, 63, 50, 58, 53, 48);
                g.FillPath(dark, p);
                break;

            case "Uturi": // sword
                g.FillPolygon(light, new PointF[] { new(50, 9), new(59, 22), new(59, 59), new(41, 59), new(41, 22) });
                Round(p, 25, 59, 50, 10, 4);
                Round(p, 45, 66, 10, 17, 2);
                g.FillPath(light, p);
                g.FillEllipse(light, 42, 78, 16, 13);
                using (var groove = new Pen(dark, 4)) g.DrawLine(groove, 50, 24, 50, 58);
                break;

            case "Sangoon": // tiger paw
                g.FillEllipse(light, 15, 37, 16, 23);
                g.FillEllipse(light, 32, 18, 17, 26);
                g.FillEllipse(light, 51, 18, 17, 26);
                g.FillEllipse(light, 69, 37, 16, 23);
                p.AddBezier(50, 47, 62, 47, 78, 66, 72, 77);
                p.AddBezier(72, 77, 66, 88, 58, 80, 50, 80);
                p.AddBezier(50, 80, 42, 80, 34, 88, 28, 77);
                p.AddBezier(28, 77, 22, 66, 38, 47, 50, 47);
                g.FillPath(light, p);
                break;

            case "Rawr-Rawr": // roaring monster face
                g.FillPolygon(light, new PointF[] { new(22, 42), new(24, 14), new(44, 28) });
                g.FillPolygon(light, new PointF[] { new(78, 42), new(76, 14), new(56, 28) });
                Round(p, 19, 25, 62, 58, 22);
                g.FillPath(light, p);
                g.FillEllipse(dark, 31, 37, 11, 13);
                g.FillEllipse(dark, 58, 37, 11, 13);
                g.FillPolygon(dark, new PointF[] { new(28, 57), new(36, 66), new(43, 57), new(50, 66), new(57, 57), new(64, 66), new(72, 57), new(66, 76), new(34, 76) });
                break;

            case "Holiday Gift Box": // gift with bow
                using (var ribbon = new SolidBrush(Color.FromArgb(214, 28, 60)))
                using (var bow = new Pen(ribbon, 7) { LineJoin = LineJoin.Round })
                using (var gap = new Pen(dark, 3))
                {
                    g.FillRectangle(light, 25, 50, 50, 33);
                    g.FillRectangle(light, 20, 37, 60, 14);
                    g.DrawLine(gap, 25, 52, 75, 52);
                    g.FillRectangle(ribbon, 44, 37, 12, 46);
                    g.DrawPolygon(bow, new PointF[] { new(50, 35), new(28, 31), new(34, 17) });
                    g.DrawPolygon(bow, new PointF[] { new(50, 35), new(72, 31), new(66, 17) });
                }
                break;

            default: // initial letter
                string text = name.Trim();
                text = text.Length == 0 ? "?" : StringInfo.GetNextTextElement(text).ToUpperInvariant();
                using (var family = new FontFamily("Segoe UI"))
                    p.AddString(text, family, (int)FontStyle.Bold, 64, PointF.Empty, StringFormat.GenericTypographic);
                var b = p.GetBounds();
                g.TranslateTransform(50 - b.X - b.Width / 2, 50 - b.Y - b.Height / 2);
                g.FillPath(light, p);
                break;
        }
    }

    internal static void Round(GraphicsPath p, float x, float y, float w, float h, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(w, h));
        p.StartFigure();
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
    }

    internal static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    /// <summary>Hue from FNV-1a: stable across runs (unlike string.GetHashCode).</summary>
    private static Color FromName(string name)
    {
        uint h = 2166136261;
        foreach (char c in name) h = unchecked((h ^ c) * 16777619);
        float hue = h % 360 / 60f, x = 1 - Math.Abs(hue % 2 - 1);
        var (r, g, b) = (int)hue switch { 0 => (1f, x, 0f), 1 => (x, 1f, 0f), 2 => (0f, 1f, x), 3 => (0f, x, 1f), 4 => (x, 0f, 1f), _ => (1f, 0f, x) };
        return Color.FromArgb((int)(60 + 140 * r), (int)(60 + 140 * g), (int)(60 + 140 * b));
    }
}
