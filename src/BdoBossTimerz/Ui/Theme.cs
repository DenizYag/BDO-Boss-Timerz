namespace BdoBossTimerz.Ui;

/// <summary>Shared window colors, matching the neon tray icon.</summary>
internal static class Theme
{
    public static readonly Color Back = Color.FromArgb(14, 15, 24);
    public static readonly Color Card = Color.FromArgb(24, 26, 38);
    public static readonly Color CardHover = Color.FromArgb(36, 39, 56);
    public static readonly Color Border = Color.FromArgb(52, 56, 78);
    public static readonly Color Text = Color.FromArgb(236, 238, 246);
    public static readonly Color Muted = Color.FromArgb(148, 154, 178);
    public static readonly Color Cyan = Color.FromArgb(0, 240, 255);
    public static readonly Color Magenta = Color.FromArgb(255, 45, 220);
    public static readonly Color Hot = Color.FromArgb(255, 50, 90);
    public static readonly Color Green = Color.FromArgb(90, 255, 150);
    public static readonly Color Gold = Color.FromArgb(255, 196, 70);

    public static Color ForRemaining(TimeSpan r) => r.TotalMinutes <= 5 ? Hot : r.TotalMinutes <= 15 ? Magenta : Cyan;
}
