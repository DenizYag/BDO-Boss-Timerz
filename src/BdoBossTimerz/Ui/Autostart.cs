using Microsoft.Win32;

namespace BdoBossTimerz.Ui;

public static class Autostart
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "BDO-Boss Timerz";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue(ValueName) is string;
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
        if (enabled && Environment.ProcessPath is { } path)
            key.SetValue(ValueName, "\"" + path + "\"");
        else
            key.DeleteValue(ValueName, false);
    }
}
