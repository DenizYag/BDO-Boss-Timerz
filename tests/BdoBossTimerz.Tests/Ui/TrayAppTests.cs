using BdoBossTimerz.Ui;

namespace BdoBossTimerz.Tests.Ui;

[Collection("VoiceFolder")]
public class TrayAppTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 20, 18, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public void Earliest_TakesEarlierAndIgnoresNull()
    {
        Assert.Null(TrayApp.Earliest(null, null));
        Assert.Equal(T, TrayApp.Earliest(T, null));
        Assert.Equal(T, TrayApp.Earliest(null, T));
        Assert.Equal(T, TrayApp.Earliest(T, T.AddMinutes(1)));
        Assert.Equal(T, TrayApp.Earliest(T.AddMinutes(1), T));
    }

    [Theory]
    [InlineData("Timer activated")]
    [InlineData("Timer complete")]
    [InlineData("Timer complete. Bulgasal and Kutum spawning now")]
    public void TimerAnnouncements_HaveVoiceClip(string text) => Assert.NotNull(VoiceClips.Build(text));

    [Fact]
    public void Popup_AltF4_OnlyHides()
    {
        Exception? error = null;
        var th = new Thread(() =>
        {
            try
            {
                using var p = new BossListPopup();
                _ = p.Handle;
                p.Close();
                Assert.False(p.IsDisposed);
            }
            catch (Exception ex) { error = ex; }
        });
        th.SetApartmentState(ApartmentState.STA);
        th.Start(); th.Join();
        Assert.Null(error);
    }
}
