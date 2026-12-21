using System.Runtime.InteropServices;

namespace BdoBossTimerz.Ui;

/// <summary>Dialog: name, duration and hotkey of the custom timer. The result applies on DialogResult.OK.</summary>
public sealed class TimerSettingsDialog : Form
{
    private const int MaxMinutes = 1440;

    public string TimerName { get; private set; }
    public int Minutes { get; private set; }
    public string Hotkey { get; private set; }

    internal readonly TextBox NameBox = new() { MaxLength = 40, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Name" };
    internal readonly NumericUpDown HoursBox = new() { Maximum = 24, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Hours" };
    // More than 59 is allowed: typing "100" means 100 minutes.
    internal readonly NumericUpDown MinutesBox = new() { Maximum = MaxMinutes, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Minutes" };
    internal readonly TextBox HotkeyBox = new() { ReadOnly = true, ShortcutsEnabled = false, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Hotkey" };
    internal readonly Label Hint = new() { UseMnemonic = false };
    private readonly Font _font, _small;
    private string _combo;

    public TimerSettingsDialog(string name, int minutes, string hotkey)
    {
        (TimerName, Minutes, Hotkey) = (name, minutes, hotkey);
        _font = new Font("Segoe UI", S(13), GraphicsUnit.Pixel);
        _small = new Font("Segoe UI", S(12), GraphicsUnit.Pixel);

        SuspendLayout();
        AutoScaleMode = AutoScaleMode.None;
        Text = "Custom timer";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        (MaximizeBox, MinimizeBox, ShowIcon, ShowInTaskbar, TopMost) = (false, false, false, false, true);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Font = _font;
        ClientSize = new Size(S(360), S(262));

        AddLabel("Name", 20, 20, 80);
        Place(NameBox, 110, 17, 230);
        NameBox.Text = name;

        int total = Math.Clamp(minutes, 1, MaxMinutes);
        AddLabel("Duration", 20, 58, 80);
        Place(HoursBox, 110, 55, 62);
        AddLabel("h", 178, 58, 34);
        Place(MinutesBox, 218, 55, 70);
        AddLabel("min", 294, 58, 40);
        HoursBox.Value = total / 60;
        MinutesBox.Value = total % 60;

        AddLabel("Hotkey", 20, 96, 80);
        Place(HotkeyBox, 110, 93, 230);
        AddButton("No hotkey", 110, 124, 104, 27, Theme.Border).Click += (_, _) => SetCombo("");
        HotkeyBox.Enter += (_, _) => ShowHint("Press the key or key combination you want.", Theme.Cyan);
        HotkeyBox.Leave += (_, _) => ShowDefaultHint();

        Hint.Font = _small;
        Hint.SetBounds(S(20), S(162), S(320), S(40));
        Controls.Add(Hint);
        _combo = GlobalHotkey.TryParse(hotkey, out _, out _) ? hotkey : "";
        SetCombo(_combo);

        var save = AddButton("Save", 126, 212, 104, 32, Theme.Cyan);
        var cancel = AddButton("Cancel", 236, 212, 104, 32, Theme.Border);
        save.Click += (_, _) => Save();
        cancel.DialogResult = DialogResult.Cancel;
        cancel.Click += (_, _) => Close(); // not modal
        AcceptButton = save;
        CancelButton = cancel;
        ResumeLayout(false);
    }

    private int S(int v) => (int)Math.Round(v * DeviceDpi / 96.0);

    private void AddLabel(string text, int x, int y, int width)
    {
        var label = new Label { Text = text, ForeColor = Theme.Muted };
        label.SetBounds(S(x), S(y), S(width), S(20));
        Controls.Add(label);
    }

    private void Place(Control c, int x, int y, int width)
    {
        c.BackColor = Theme.Card;
        c.ForeColor = Theme.Text;
        c.SetBounds(S(x), S(y), S(width), c.Height);
        Controls.Add(c);
    }

    private Button AddButton(string text, int x, int y, int width, int height, Color border)
    {
        var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = Theme.Card, ForeColor = Theme.Text };
        b.FlatAppearance.BorderColor = border;
        b.FlatAppearance.MouseOverBackColor = b.FlatAppearance.MouseDownBackColor = Theme.CardHover;
        b.SetBounds(S(x), S(y), S(width), S(height));
        Controls.Add(b);
        return b;
    }

    private void ShowHint(string text, Color color) => (Hint.Text, Hint.ForeColor) = (text, color);

    private void ShowDefaultHint() => ShowHint(_combo.Length == 0
        ? "Without a hotkey, start the timer from the window."
        : "While the app is running, this key won't work in the game.", Theme.Muted);

    private void SetCombo(string combo)
    {
        _combo = combo;
        HotkeyBox.Text = combo.Length == 0 ? "No hotkey" : GlobalHotkey.Display(combo);
        ShowDefaultHint();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Dialog keys (Tab, Enter, Esc, Alt+F4) keep their function.
        bool dialogKey = (keyData & ~Keys.Shift) is Keys.Tab or Keys.Enter or Keys.Escape or (Keys.Alt | Keys.F4);
        if (HotkeyBox.Focused && !dialogKey)
        {
            TakeKeys(keyData, GetKeyState((int)Keys.LWin) < 0 || GetKeyState((int)Keys.RWin) < 0);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>Takes a pressed combination or explains why it does not work.</summary>
    internal void TakeKeys(Keys keyData, bool win)
    {
        // No actual key yet, only Ctrl/Alt/Shift/Win held.
        if ((keyData & Keys.KeyCode) is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin) return;
        string combo = (win ? "Win+" : "") + GlobalHotkey.Format(keyData);
        if (GlobalHotkey.TryParse(combo, out _, out _)) SetCombo(combo);
        else ShowHint("Combine this key with Ctrl or Alt, otherwise you couldn't type it anywhere.", Theme.Gold);
    }

    internal void Save()
    {
        int total = (int)(HoursBox.Value * 60 + MinutesBox.Value);
        if (total is < 1 or > MaxMinutes)
        {
            MinutesBox.Focus();
            ShowHint("Duration must be between 1 minute and 24 hours.", Theme.Gold);
            return;
        }
        string name = NameBox.Text.Trim();
        (TimerName, Minutes, Hotkey) = (name.Length == 0 ? "Timer" : name, total, _combo);
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int on = 1;
        DwmSetWindowAttribute(Handle, 20, ref on, 4); // dark title bar
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { _font.Dispose(); _small.Dispose(); }
    }

    [DllImport("user32.dll")] private static extern short GetKeyState(int key);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);
}
