using System.Text.Json;

namespace BdoBossTimerz.Core;

/// <summary>User settings in %APPDATA%\BDO-Boss Timerz\settings.json.</summary>
public sealed class Settings
{
    /// <summary>Allowed reminder lead times in minutes.</summary>
    public static readonly IReadOnlyList<int> AllowedReminderMinutes = [15, 10, 5];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>Also speak reminders (the balloon always shows).</summary>
    public bool SpeakReminders { get; set; } = true;
    /// <summary>Subset of {5, 10, 15}, descending; empty = no reminder.</summary>
    public List<int> ReminderMinutes { get; set; } = [15, 5];
    /// <summary>"X spawning now" announcement 5 s before the spawn.</summary>
    public bool AnnounceSpawn { get; set; } = true;
    public bool ShowEvents { get; set; } = true;

    // Custom timer
    public string TimerName { get; set; } = "Timer";
    public int TimerMinutes { get; set; } = 100;
    public string TimerHotkey { get; set; } = "PageUp";
    public DateTimeOffset? TimerEndsAt { get; set; }
    public DateTimeOffset? TimerFinishedAt { get; set; }
    /// <summary>Duration of the started timer; kept when <see cref="TimerMinutes"/> changes while running.</summary>
    public int? TimerRunMinutes { get; set; }
    /// <summary>Alert window position moved by the user; null = default on the right.</summary>
    public int? AlertX { get; set; }
    public int? AlertY { get; set; }

    /// <summary>Small display on the taskbar.</summary>
    public bool ShowTaskbarWidget { get; set; } = true;
    /// <summary>Distance of the taskbar display from the right edge of the taskbar chosen by the user (pixels); null = next to the notification area.</summary>
    public int? TaskbarOffset { get; set; }
    /// <summary>Device name of the screen whose taskbar carries the display (e.g. \\.\DISPLAY2); null or not connected = main screen.</summary>
    public string? TaskbarScreen { get; set; }

    /// <summary>All active lead times including 0 (= spawn announcement), for <see cref="ReminderPlanner"/>.</summary>
    public IReadOnlyCollection<int> ActiveReminderMinutes() =>
        AnnounceSpawn ? [.. ReminderMinutes, ReminderPlanner.NowMinutes] : ReminderMinutes;

    internal static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BDO-Boss Timerz", "settings.json");

    /// <summary>Broken or missing file → defaults.</summary>
    public static Settings Load() => Load(DefaultPath);

    internal static Settings Load(string path)
    {
        Settings settings;
        try
        {
            settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), JsonOptions) ?? new Settings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new Settings();
        }
        settings.ReminderMinutes = Normalize(settings.ReminderMinutes);
        settings.NormalizeTimer(DateTimeOffset.Now);
        return settings;
    }

    private void NormalizeTimer(DateTimeOffset now)
    {
        TimerMinutes = Math.Clamp(TimerMinutes, 1, 1440);
        if (TimerRunMinutes is { } run) TimerRunMinutes = Math.Clamp(run, 1, 1440);
        var name = (TimerName ?? "").Trim();
        if (name.Length == 0) name = "Timer";
        TimerName = name.Length > 40 ? name[..40] : name;
        TimerHotkey ??= "PageUp";
        if (TimerFinishedAt is not null) TimerEndsAt = null;
        else if (TimerEndsAt > now.AddMinutes(1440)) TimerEndsAt = null;
    }

    /// <summary>Saves; write errors are ignored (settings are not critical).</summary>
    public void Save() => Save(DefaultPath);

    internal void Save(string path)
    {
        ReminderMinutes = Normalize(ReminderMinutes);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Write next to the file, then swap: a crash while writing leaves the old settings intact.
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    // Drop unknown values and duplicates, sort descending; null (field set to null) → default.
    private static List<int> Normalize(List<int>? minutes) =>
        minutes is null ? [15, 5] : minutes.Where(AllowedReminderMinutes.Contains).Distinct().OrderDescending().ToList();
}
