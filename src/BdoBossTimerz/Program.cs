using BdoBossTimerz.Ui;

namespace BdoBossTimerz;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, @"Local\BdoBossTimerz", out bool created);
        if (!created) return;
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }
}
