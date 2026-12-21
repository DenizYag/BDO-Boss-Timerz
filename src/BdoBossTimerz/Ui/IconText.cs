using BdoBossTimerz.Core;

namespace BdoBossTimerz.Ui;

public static class IconText
{
    public static string ForRemaining(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero) return "!";
        int minutes = (int)Math.Ceiling(remaining.TotalMinutes);
        if (minutes < 100) return minutes.ToString();
        int hours = (int)Math.Ceiling(remaining.TotalHours);
        return hours >= 10 ? "9+" : hours + "h";
    }

    public static string Tooltip(BossSpawn spawn, DateTimeOffset now)
    {
        var rest = spawn.At - now;
        int min = Math.Max(0, (int)Math.Ceiling(rest.TotalMinutes));
        string in_ = min < 100 ? $"{min} min" : $"{min / 60} h {min % 60} min";
        string text = $"{(spawn.IsEvent ? "[Event] " : "")}{string.Join(", ", spawn.BossNames)} – {spawn.At.ToLocalTime():HH:mm} (in {in_})";
        return Shorten(text, 127);
    }

    internal static string Shorten(string text, int max) =>
        text.Length <= max ? text : text[..(max - 1)] + "…";
}
