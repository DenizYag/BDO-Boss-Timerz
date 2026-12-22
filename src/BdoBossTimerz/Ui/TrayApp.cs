using BdoBossTimerz.Core;
using Microsoft.Win32;

namespace BdoBossTimerz.Ui;

public sealed class TrayApp : ApplicationContext
{
    private readonly NotifyIcon _tray = new();
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly BossListPopup _popup = new();
    private readonly Settings _settings = Settings.Load();
    private readonly CustomTimer _custom;
    private readonly TimerAlertForm _alert = new();
    private readonly GlobalHotkey _hotkey = new();
    private readonly TaskbarWidget _bar = new();
    private TimerSettingsDialog? _dialog;
    private bool _exiting;
    private Schedule? _schedule;
    private string? _error;
    private Icon? _icon;
    private string? _iconText;
    private DateTimeOffset _lastCheck = DateTimeOffset.Now;
    private readonly Speaker _speaker = new();
    private ToolStripMenuItem _miSpeak = null!, _miEvents = null!, _miAuto = null!;
    private readonly ToolStripMenuItem[] _miMin = new ToolStripMenuItem[3];
    private static readonly int[] MinuteChoices = [15, 10, 5];

    public TrayApp()
    {
        _custom = new CustomTimer(_settings);
        _tray.ContextMenuStrip = BuildMenu();
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) TogglePopup(null); };
        _timer.Tick += (_, _) => Update();
        _popup.VisibleChanged += (_, _) => Update();
        _popup.TimerStart += StartTimer;
        _popup.TimerReset += ResetTimer;
        _popup.TimerEdit += EditTimer;
        _alert.RepeatRequested += StartTimer;
        _alert.Acknowledged += ResetTimer;
        _alert.MovedByUser += p => { (_settings.AlertX, _settings.AlertY) = (p.X, p.Y); _settings.Save(); };
        _hotkey.Pressed += StartTimer;
        _bar.Clicked += () => TogglePopup(Screen.FromControl(_bar).DeviceName);
        _bar.RightClicked += () => _tray.ContextMenuStrip!.Show(Cursor.Position);
        _bar.MovedByUser += (x, screen) => { (_settings.TaskbarOffset, _settings.TaskbarScreen) = (x, screen); _settings.Save(); };
        SystemEvents.DisplaySettingsChanged += OnDisplay;
        SystemEvents.PowerModeChanged += OnPower;
        SystemEvents.TimeChanged += OnTime;
        LoadSchedule();
        _tray.Visible = true;
        if (_error != null) _tray.ShowBalloonTip(5000, "BDO-Boss Timerz", _error, ToolTipIcon.Warning);
        RegisterHotkey();
        if (_custom.View.State == TimerState.Finished) ShowAlert(); // not dismissed before the last exit
        Update();
    }

    internal static int MsToNextMinute(DateTime now)
    {
        int ms = 60_000 - (now.Second * 1000 + now.Millisecond) + 250;
        return Math.Max(1000, ms);
    }

    internal static int NextTickMs(DateTimeOffset now, DateTimeOffset? nextReminder)
    {
        int ms = MsToNextMinute(now.LocalDateTime);
        if (nextReminder is { } r)
            ms = Math.Min(ms, Math.Max(1000, (int)Math.Min(int.MaxValue / 2, Math.Ceiling((r - now).TotalMilliseconds)) + 100));
        return ms;
    }

    private void LoadSchedule()
    {
        try { _schedule = ScheduleLoader.LoadDefault(); _error = null; }
        catch (ScheduleException ex) { _schedule = null; _error = ex.Message; }
    }

    private IReadOnlyList<BossSpawn> Spawns(DateTimeOffset now, int count)
    {
        if (_schedule == null) return [];
        // Leave events out entirely instead of filtering: otherwise a world boss spawning together with an event boss would be dropped.
        var s = _settings.ShowEvents ? _schedule : _schedule with { Events = [] };
        return NextBossCalculator.Upcoming(s, now, count);
    }

    private void Update()
    {
        if (_exiting) return; // Dispose still raises VisibleChanged
        var now = DateTimeOffset.Now;
        var upcoming = Spawns(now, 20);
        var spawns = upcoming.Take(8).ToList();
        string text, tip;
        if (spawns.Count == 0)
        {
            text = "?";
            tip = IconText.Shorten(_error ?? "No spawns found", 127);
        }
        else
        {
            var next = spawns[0];
            text = IconText.ForRemaining(next.At - now);
            tip = IconText.Tooltip(next, now);
        }
        // Large gap (sleep, tick before the resume event): do not catch up.
        if (now - _lastCheck > TimeSpan.FromMinutes(2)) _lastCheck = now;
        var due = ReminderPlanner.Due(upcoming, _settings.ActiveReminderMinutes(), _lastCheck, now);
        _lastCheck = now;
        bool timerDone = _custom.CheckDue(now);
        if (timerDone) { _settings.Save(); ShowAlert(); }
        if (due.Count > 0 || timerDone) Announce(due, timerDone);
        if (_custom.View is { State: TimerState.Running, EndsAt: { } ends } t)
            tip = IconText.Shorten($"{tip}\n{t.Name}: done at {ends.ToLocalTime():HH:mm}", 127);
        if (text != _iconText)
        {
            var old = _icon;
            _tray.Icon = _icon = IconRenderer.Render(text);
            _iconText = text;
            IconRenderer.Release(old);
        }
        _tray.Text = tip;
        if (_settings.ShowTaskbarWidget)
            _bar.SetContent(new TaskbarModel(spawns.FirstOrDefault(), spawns.ElementAtOrDefault(1), _custom.View, now), _settings.TaskbarOffset, _settings.TaskbarScreen);
        else _bar.Off();

        if (_popup.Visible)
        {
            _popup.SetContent(Model(spawns, now));
            _timer.Interval = 1000;
        }
        else _timer.Interval = NextTickMs(now, Earliest(_custom.NextChange(now), ReminderPlanner.NextReminderTime(upcoming, _settings.ActiveReminderMinutes(), now)));
        _timer.Start();
    }

    internal static DateTimeOffset? Earliest(DateTimeOffset? a, DateTimeOffset? b) => a is null || b < a ? b : a;

    // Speak everything due at once in one sentence, otherwise one announcement cuts off the other.
    private void Announce(IReadOnlyList<Reminder> due, bool timerDone)
    {
        if (due.Count > 0)
        {
            string names = string.Join(", ", due.SelectMany(d => d.Spawn.BossNames).Distinct());
            int min = due.Min(d => d.Minutes);
            string msg = min == ReminderPlanner.NowMinutes ? $"{names} spawning now" : $"{names} in {min} min";
            _tray.ShowBalloonTip(5000, "BDO-Boss Timerz", msg, ToolTipIcon.Info);
        }
        var parts = due.Select(ReminderPlanner.SpokenText);
        if (timerDone) parts = parts.Prepend("Timer complete");
        Say(string.Join(". ", parts));
    }

    private void Say(string text) { if (_settings.SpeakReminders) _speaker.Speak(text); }

    private void ShowAlert() => _alert.ShowAlert(_custom.View,
        _settings is { AlertX: { } x, AlertY: { } y } ? new Point(x, y) : null);

    /// <summary>Hotkey, "Start" and "Repeat". A running timer is never restarted by accident.</summary>
    private void StartTimer()
    {
        if (!_custom.Start(DateTimeOffset.Now))
        {
            var t = _custom.View;
            _tray.ShowBalloonTip(3000, t.Name, $"Already running, done at {t.EndsAt?.ToLocalTime():HH:mm}", ToolTipIcon.Info);
            return;
        }
        _settings.Save();
        _alert.Hide();
        Say("Timer activated");
        Update();
    }

    private void ResetTimer()
    {
        _custom.Reset();
        _settings.Save();
        _alert.Hide();
        Update();
    }

    private void EditTimer()
    {
        if (_dialog != null) { _dialog.Activate(); return; }
        _hotkey.Register(""); // otherwise the current key would not reach the dialog
        // Not modal: ShowDialog would also block the alert window.
        _dialog = new TimerSettingsDialog(_settings.TimerName, _settings.TimerMinutes, _settings.TimerHotkey);
        _dialog.FormClosed += (_, _) => EditDone();
        _dialog.Show();
        _dialog.Activate();
    }

    private void EditDone()
    {
        if (_exiting || _dialog is not { } d) return;
        _dialog = null;
        if (d.DialogResult == DialogResult.OK)
        {
            (_settings.TimerName, _settings.TimerMinutes, _settings.TimerHotkey) = (d.TimerName, d.Minutes, d.Hotkey);
            _settings.Save();
            if (_custom.View.State == TimerState.Finished) ShowAlert(); // new name
        }
        RegisterHotkey();
        Update();
    }

    private void RegisterHotkey()
    {
        if (_hotkey.Register(_settings.TimerHotkey)) return;
        string key = GlobalHotkey.Display(_settings.TimerHotkey);
        _tray.ShowBalloonTip(5000, "BDO-Boss Timerz", key.Length == 0
            ? "The saved hotkey is invalid. Please set a new one."
            : $"The hotkey {key} is already used by another app.", ToolTipIcon.Warning);
    }

    private PopupModel Model(IReadOnlyList<BossSpawn> spawns, DateTimeOffset now) => new(spawns,
        _schedule == null ? [] : NextBossCalculator.ActiveEvents(_schedule, now), _schedule?.Updated, _custom.View, now);

    private void TogglePopup(string? screen)
    {
        if (_popup.Visible) { _popup.Hide(); return; }
        if ((DateTime.UtcNow - _popup.LastHidden).TotalMilliseconds < 300) return; // the click just closed it via Deactivate
        var now = DateTimeOffset.Now;
        _popup.ScreenName = screen;
        _popup.SetContent(Model(Spawns(now, 8), now));
        _popup.ShowNearTray();
    }

    private ContextMenuStrip BuildMenu()
    {
        var m = new ContextMenuStrip();
        m.Items.Add("Show upcoming bosses", null, (_, _) => TogglePopup(null));
        m.Items.Add("Start custom timer", null, (_, _) => StartTimer());
        m.Items.Add("Custom timer settings…", null, (_, _) => EditTimer());
        m.Items.Add(new ToolStripSeparator());
        for (int i = 0; i < MinuteChoices.Length; i++)
        {
            int min = MinuteChoices[i];
            var mi = _miMin[i] = new ToolStripMenuItem($"Remind {min} min before") { Checked = _settings.ReminderMinutes.Contains(min), CheckOnClick = true };
            mi.Click += (_, _) =>
            {
                _settings.ReminderMinutes.Remove(min);
                if (mi.Checked) _settings.ReminderMinutes.Add(min);
                _settings.Save(); Update();
            };
            m.Items.Add(mi);
        }
        var miNow = new ToolStripMenuItem("Announce spawn (5 s before)") { Checked = _settings.AnnounceSpawn, CheckOnClick = true };
        miNow.Click += (_, _) => { _settings.AnnounceSpawn = miNow.Checked; _settings.Save(); Update(); };
        m.Items.Add(miNow);
        _miSpeak = new ToolStripMenuItem("Voice announcements") { Checked = _settings.SpeakReminders, CheckOnClick = true };
        _miSpeak.Click += (_, _) => { _settings.SpeakReminders = _miSpeak.Checked; _settings.Save(); };
        m.Items.Add(_miSpeak);
        m.Items.Add("Test announcement", null, (_, _) => TestAnnouncement());
        _miEvents = new ToolStripMenuItem("Show event bosses") { Checked = _settings.ShowEvents, CheckOnClick = true };
        _miEvents.Click += (_, _) => { _settings.ShowEvents = _miEvents.Checked; _settings.Save(); Update(); };
        _miAuto = new ToolStripMenuItem("Start with Windows") { Checked = Autostart.IsEnabled, CheckOnClick = true };
        _miAuto.Click += (_, _) => { Autostart.Set(_miAuto.Checked); _miAuto.Checked = Autostart.IsEnabled; };
        var miBar = new ToolStripMenuItem("Show on taskbar") { Checked = _settings.ShowTaskbarWidget, CheckOnClick = true };
        miBar.Click += (_, _) => { _settings.ShowTaskbarWidget = miBar.Checked; _settings.Save(); Update(); };
        var miBarReset = new ToolStripMenuItem("Reset taskbar position");
        miBarReset.Click += (_, _) => { _settings.TaskbarOffset = null; _settings.Save(); Update(); };
        var miScreen = new ToolStripMenuItem("Taskbar screen");
        m.Opening += (_, _) => FillScreens(miScreen); // screens can come and go
        m.Items.AddRange([miBar, miScreen, miBarReset, _miEvents, _miAuto]);
        m.Items.Add("Reload schedule", null, (_, _) => { LoadSchedule(); Update(); });
        m.Items.Add("Open schedule folder", null, (_, _) =>
            System.Diagnostics.Process.Start("explorer.exe", "\"" + AppContext.BaseDirectory + "\""));
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Exit", null, (_, _) => ExitThread());
        return m;
    }

    private void FillScreens(ToolStripMenuItem menu)
    {
        while (menu.DropDownItems.Count > 0) menu.DropDownItems[0].Dispose();
        var screens = Screen.AllScreens.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToArray();
        menu.Visible = screens.Length > 1;
        string current = TaskbarWidget.ScreenOrPrimary(_settings.TaskbarScreen).DeviceName;
        for (int i = 0; i < screens.Length; i++)
        {
            string name = screens[i].DeviceName;
            var mi = new ToolStripMenuItem($"Screen {i + 1} (from left){(screens[i].Primary ? ", main" : "")}") { Checked = name == current };
            mi.Click += (_, _) => { _settings.TaskbarScreen = name; _settings.Save(); Update(); };
            menu.DropDownItems.Add(mi);
        }
    }

    private void TestAnnouncement()
    {
        var now = DateTimeOffset.Now;
        var next = Spawns(now, 1).FirstOrDefault();
        string text = next == null ? "Test" : ReminderPlanner.SpokenText(new Reminder(next, 15));
        if (!_speaker.Speak(text)) _tray.ShowBalloonTip(3000, "BDO-Boss Timerz", "Speech output is not available.", ToolTipIcon.Warning);
    }

    private void OnPower(object? s, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) { _lastCheck = DateTimeOffset.Now; Update(); } }
    private void OnDisplay(object? s, EventArgs e) { _iconText = null; Update(); } // the icon size may have changed
    private void OnTime(object? s, EventArgs e) { _lastCheck = DateTimeOffset.Now; Update(); }

    protected override void ExitThreadCore()
    {
        _exiting = true;
        SystemEvents.PowerModeChanged -= OnPower;
        SystemEvents.TimeChanged -= OnTime;
        SystemEvents.DisplaySettingsChanged -= OnDisplay;
        _timer.Stop();
        _tray.Visible = false;
        _tray.Dispose();
        IconRenderer.Release(_icon);
        _icon = null;
        _hotkey.Dispose();
        _dialog?.Dispose();
        _alert.Dispose();
        _bar.Dispose();
        _popup.Dispose();
        _speaker.Dispose();
        base.ExitThreadCore();
    }
}
