using System.Runtime.InteropServices;

namespace BdoBossTimerz.Ui;

/// <summary>A system-wide hotkey via RegisterHotKey (no keyboard hook, no load).</summary>
public sealed class GlobalHotkey : NativeWindow, IDisposable
{
    internal const uint ModAlt = 1, ModCtrl = 2, ModShift = 4, ModWin = 8;
    private const uint ModNoRepeat = 0x4000;
    private const int WmHotkey = 0x0312;
    private static readonly IntPtr HwndMessage = new(-3);

    private int _id;                       // 0 = none active, otherwise 1 or 2 (alternating)
    private (uint Mods, Keys Key) _active;

    public event Action? Pressed;

    /// <summary>Replaces the current hotkey; false if invalid or already taken. Empty = none (true).</summary>
    public bool Register(string combo)
    {
        if (string.IsNullOrWhiteSpace(combo)) { Unregister(); return true; }
        if (!TryParse(combo, out uint mods, out Keys key)) return false;
        if (_id != 0 && _active == (mods, key)) return true;
        if (Handle == IntPtr.Zero) CreateHandle(new CreateParams { Parent = HwndMessage });

        // Register the new one first, then release the old one: the old one stays active if the new one fails.
        int id = _id == 1 ? 2 : 1;
        if (!RegisterHotKey(Handle, id, mods | ModNoRepeat, (uint)key)) return false;
        Unregister();
        (_id, _active) = (id, (mods, key));
        return true;
    }

    private void Unregister()
    {
        if (_id != 0) UnregisterHotKey(Handle, _id);
        _id = 0;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && _id != 0 && m.WParam == _id) { Pressed?.Invoke(); return; }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        Unregister();
        DestroyHandle();
    }

    /// <summary>Parses "PageUp" or "Ctrl+Alt+F5". Typing keys without Ctrl/Alt/Win are invalid.</summary>
    internal static bool TryParse(string? combo, out uint mods, out Keys key)
    {
        mods = 0;
        key = Keys.None;
        var parts = (combo ?? "").Split('+', StringSplitOptions.TrimEntries);
        foreach (var part in parts[..^1])
        {
            uint mod = part.ToLowerInvariant() switch
            {
                "ctrl" or "control" => ModCtrl, "alt" => ModAlt, "shift" => ModShift, "win" => ModWin, _ => 0u,
            };
            if (mod == 0 || (mods & mod) != 0) { mods = 0; return false; }
            mods |= mod;
        }
        // Enum.TryParse also accepts numbers and lists ("A, B"); neither is a key name here.
        string name = parts[^1];
        if (name.Length > 0 && char.IsAsciiLetter(name[0]) && !name.Contains(',')
            && Enum.TryParse(name, true, out Keys k) && IsAllowed(mods, k))
        {
            key = k;
            return true;
        }
        mods = 0;
        return false;
    }

    private static bool IsAllowed(uint mods, Keys k)
    {
        if (k is <= Keys.XButton2 or > Keys.OemClear or Keys.ProcessKey or Keys.Packet) return false;
        if (k is Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LWin or Keys.RWin or (>= Keys.LShiftKey and <= Keys.RMenu)) return false;
        bool typing = k is (>= Keys.A and <= Keys.Z) or (>= Keys.D0 and <= Keys.D9) or Keys.Space or Keys.Enter or Keys.Tab
            or Keys.Escape or Keys.Back || IsOem(k);
        return !typing || (mods & (ModCtrl | ModAlt | ModWin)) != 0;
    }

    /// <summary>Punctuation and (on some layouts) umlauts.</summary>
    private static bool IsOem(Keys k) => k is (>= Keys.OemSemicolon and <= Keys.Oemtilde) or (>= Keys.OemOpenBrackets and <= Keys.Oem8) or Keys.OemBackslash;

    /// <summary>Stored form of a key combination, e.g. "Ctrl+PageUp".</summary>
    internal static string Format(Keys keyData)
    {
        string s = "";
        if ((keyData & Keys.Control) != 0) s += "Ctrl+";
        if ((keyData & Keys.Alt) != 0) s += "Alt+";
        if ((keyData & Keys.Shift) != 0) s += "Shift+";
        return s + Name(keyData & Keys.KeyCode);
    }

    // Values of the Keys enum with two names: ToString would return one or the other.
    private static string Name(Keys k) => k switch
    {
        Keys.PageUp => "PageUp", Keys.PageDown => "PageDown", Keys.Enter => "Enter",
        Keys.CapsLock => "CapsLock", Keys.PrintScreen => "PrintScreen", _ => k.ToString(),
    };

    /// <summary>Display text, e.g. "Ctrl + Page Up". Empty or invalid: empty text.</summary>
    internal static string Display(string combo)
    {
        if (!TryParse(combo, out uint mods, out Keys key)) return "";
        string s = "";
        if ((mods & ModCtrl) != 0) s += "Ctrl + ";
        if ((mods & ModAlt) != 0) s += "Alt + ";
        if ((mods & ModShift) != 0) s += "Shift + ";
        if ((mods & ModWin) != 0) s += "Win + ";
        return s + DisplayKey(key);
    }

    private static string DisplayKey(Keys k)
    {
        if (k is >= Keys.D0 and <= Keys.D9) return ((char)k).ToString();
        if (k is >= Keys.NumPad0 and <= Keys.NumPad9) return $"Num {k - Keys.NumPad0}";
        if (IsOem(k) && (char)(MapVirtualKey((uint)k, 2) & 0xFFFF) is > ' ' and var c) return char.ToUpper(c).ToString();
        return k switch
        {
            Keys.PageUp => "Page Up", Keys.PageDown => "Page Down", Keys.Home => "Home", Keys.End => "End",
            Keys.Insert => "Insert", Keys.Delete => "Delete", Keys.Up => "Up", Keys.Down => "Down",
            Keys.Left => "Left", Keys.Right => "Right", Keys.Space => "Space", Keys.Enter => "Enter",
            Keys.Back => "Backspace", Keys.Escape => "Esc", Keys.CapsLock => "Caps Lock", Keys.PrintScreen => "Print Screen",
            Keys.Scroll => "Scroll Lock", Keys.NumLock => "Num Lock", Keys.Add => "Num +", Keys.Subtract => "Num -",
            Keys.Multiply => "Num *", Keys.Divide => "Num /", Keys.Decimal => "Num .", _ => Name(k),
        };
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")] private static extern uint MapVirtualKey(uint code, uint type);
}
