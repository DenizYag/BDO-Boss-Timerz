using BdoBossTimerz.Core;

namespace BdoBossTimerz.Tests.Core;

public sealed class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "bdo-test-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "sub", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private void WriteFile(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, content);
    }

    private static void AssertDefaults(Settings s)
    {
        Assert.True(s.SpeakReminders);
        Assert.Equal([15, 5], s.ReminderMinutes);
        Assert.True(s.AnnounceSpawn);
        Assert.True(s.ShowEvents);
    }

    [Fact]
    public void MissingFile_Defaults() => AssertDefaults(Settings.Load(FilePath));

    [Theory]
    [InlineData("{kaputt")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[1,2]")]
    [InlineData("{ \"showEvents\": \"ja\" }")]
    public void BrokenFile_Defaults(string content)
    {
        WriteFile(content);
        AssertDefaults(Settings.Load(FilePath));
    }

    [Fact]
    public void SaveLoad_RoundTrip_CreatesDirectory()
    {
        var s = new Settings { SpeakReminders = false, ReminderMinutes = [10], ShowEvents = false };
        s.Save(FilePath);

        Settings loaded = Settings.Load(FilePath);
        Assert.False(loaded.SpeakReminders);
        Assert.Equal([10], loaded.ReminderMinutes);
        Assert.False(loaded.ShowEvents);
    }

    [Fact]
    public void ReminderMinutes_Filtered_Deduplicated_Descending()
    {
        WriteFile("""{ "reminderMinutes": [7, 5, 5, 99] }""");
        Assert.Equal([5], Settings.Load(FilePath).ReminderMinutes);

        WriteFile("""{ "reminderMinutes": [5, 15, 10, 15] }""");
        Assert.Equal([15, 10, 5], Settings.Load(FilePath).ReminderMinutes);
    }

    [Fact]
    public void ReminderMinutes_EmptyStaysEmpty()
    {
        new Settings { ReminderMinutes = [] }.Save(FilePath);
        Assert.Empty(Settings.Load(FilePath).ReminderMinutes);
    }

    [Fact]
    public void ReminderMinutes_MissingOrNull_Default()
    {
        WriteFile("""{ "showEvents": false }""");
        Settings s = Settings.Load(FilePath);
        Assert.False(s.ShowEvents);
        Assert.Equal([15, 5], s.ReminderMinutes);

        WriteFile("""{ "reminderMinutes": null }""");
        Assert.Equal([15, 5], Settings.Load(FilePath).ReminderMinutes);
    }

    [Fact]
    public void ActiveReminderMinutes_IncludesZeroOnlyWithSpawnAnnouncement()
    {
        var s = new Settings { ReminderMinutes = [15] };
        Assert.Equal([15, 0], s.ActiveReminderMinutes());
        s.AnnounceSpawn = false;
        Assert.Equal([15], s.ActiveReminderMinutes());
    }

    [Fact]
    public void Save_ReplacesExistingFile_LeavesNoTempFile()
    {
        new Settings { TimerMinutes = 10 }.Save(FilePath);
        new Settings { TimerMinutes = 20 }.Save(FilePath);
        Assert.Equal(20, Settings.Load(FilePath).TimerMinutes);
        Assert.False(File.Exists(FilePath + ".tmp"));
    }
}
