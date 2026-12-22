namespace BdoBossTimerz.Core;

public enum TimerState { Idle, Running, Finished }

/// <summary>Snapshot of the custom timer for the UI.</summary>
public sealed record TimerView(string Name, TimeSpan Duration, TimerState State, DateTimeOffset? EndsAt, DateTimeOffset? FinishedAt, string Hotkey);

/// <summary>A custom timer (pure logic). State lives in <see cref="Settings"/> so it survives a restart; the caller saves.</summary>
public sealed class CustomTimer(Settings settings)
{
    private TimerState State => settings.TimerFinishedAt is not null ? TimerState.Finished
        : settings.TimerEndsAt is not null ? TimerState.Running : TimerState.Idle;

    public TimerView View => new(settings.TimerName, TimeSpan.FromMinutes(State == TimerState.Idle ? settings.TimerMinutes : settings.TimerRunMinutes ?? settings.TimerMinutes), State,
        settings.TimerEndsAt, settings.TimerFinishedAt, settings.TimerHotkey);
    /// <summary>End time while running (for the tray tick).</summary>
    public DateTimeOffset? NextDue => State == TimerState.Running ? settings.TimerEndsAt : null;
    /// <summary>Next moment the remaining whole minutes change, at the latest the end time; null when not running.</summary>
    public DateTimeOffset? NextChange(DateTimeOffset now)
    {
        if (NextDue is not { } end) return null;
        return end.AddMinutes(-Math.Max(0, Math.Ceiling((end - now).TotalMinutes) - 1));
    }
    /// <summary>Starts from Idle or Finished (= repeat). If already running: false, nothing changes.</summary>
    public bool Start(DateTimeOffset now)
    {
        if (State == TimerState.Running) return false;
        settings.TimerEndsAt = now + TimeSpan.FromMinutes(settings.TimerMinutes);
        settings.TimerFinishedAt = null;
        settings.TimerRunMinutes = settings.TimerMinutes;
        return true;
    }
    /// <summary>Cancels or acknowledges the alert → Idle.</summary>
    public void Reset()
    {
        settings.TimerRunMinutes = null;
        settings.TimerEndsAt = null;
        settings.TimerFinishedAt = null;
    }
    /// <summary>True exactly once when EndsAt is reached; then Finished with FinishedAt = EndsAt.</summary>
    public bool CheckDue(DateTimeOffset now)
    {
        if (State != TimerState.Running || now < settings.TimerEndsAt) return false;
        settings.TimerFinishedAt = settings.TimerEndsAt;
        settings.TimerEndsAt = null;
        return true;
    }
}
