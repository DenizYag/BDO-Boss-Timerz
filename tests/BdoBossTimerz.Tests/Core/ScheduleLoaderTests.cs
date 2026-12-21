using BdoBossTimerz.Core;

namespace BdoBossTimerz.Tests.Core;

public class ScheduleLoaderTests
{
    internal const string Valid = """
        { "region": "EU", "timeZone": "Europe/Berlin", "updated": "2026-12-17", "source": "Test",
          "bosses": [ { "id": "kzarka", "name": "Kzarka" }, { "id": "kutum", "name": "Kutum" }, { "id": "eventboss", "name": "Eventboss" } ],
          "slots": [ { "day": "Monday", "time": "00:15", "bosses": ["kutum", "kzarka"] } ],
          "events": [ { "id": "xmas2026", "name": "Winterfest", "validFrom": "2026-12-10", "validTo": "2027-01-07",
              "bosses": ["eventboss"], "days": ["Daily"], "times": ["19:00"], "note": "Hinweis" } ] }
        """;

    [Fact]
    public void Parse_Valid_ReadsAllFields()
    {
        Schedule s = ScheduleLoader.Parse(Valid);

        Assert.Equal("EU", s.Region);
        Assert.Equal(new DateOnly(2026, 12, 17), s.Updated);
        Assert.Equal(3, s.Bosses.Count);
        Assert.Equal("Kzarka", s.Bosses["kzarka"].Name);
        Slot slot = Assert.Single(s.Slots);
        Assert.Equal(DayOfWeek.Monday, slot.Day);
        Assert.Equal(new TimeOnly(0, 15), slot.Time);
        Assert.Equal(["kutum", "kzarka"], slot.BossIds);
        EventDef ev = Assert.Single(s.Events);
        Assert.Equal(7, ev.Days.Count);
        Assert.Equal(new DateOnly(2027, 1, 7), ev.ValidTo);
        Assert.Equal("Hinweis", ev.Note);
        Assert.Equal(TimeSpan.FromHours(1), s.TimeZone.GetUtcOffset(new DateTime(2026, 1, 15)));
    }

    [Fact]
    public void Parse_WithoutEvents_GivesEmptyList()
    {
        Schedule s = ScheduleLoader.Parse(Valid.Replace("\"events\"", "\"ignored\""));
        Assert.Empty(s.Events);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{ \"region\": ")]
    [InlineData("not json")]
    public void Parse_BrokenInput_Throws(string json)
    {
        var ex = Assert.Throws<ScheduleException>(() => ScheduleLoader.Parse(json));
        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
    }

    [Fact]
    public void Parse_Null_Throws() => Assert.Throws<ScheduleException>(() => ScheduleLoader.Parse(null!));

    [Theory]
    [InlineData("\"time\": \"00:15\"", "\"time\": \"25:00\"", "slots[0].time")]
    [InlineData("\"time\": \"00:15\"", "\"time\": 15", "slots[0].time")]
    [InlineData("\"day\": \"Monday\"", "\"day\": \"Montag\"", "slots[0].day")]
    [InlineData("\"day\": \"Monday\"", "\"day\": \"1\"", "slots[0].day")]
    [InlineData("[\"kutum\", \"kzarka\"]", "[\"kutum\", \"karanda\"]", "slots[0].bosses[1]")]
    [InlineData("[\"eventboss\"]", "[\"nouver\"]", "events[0].bosses[0]")]
    [InlineData("[\"Daily\"]", "[\"Feiertag\"]", "events[0].days[0]")]
    [InlineData("[\"19:00\"]", "[\"7 pm\"]", "events[0].times[0]")]
    [InlineData("\"Europe/Berlin\"", "\"Mars/Olympus\"", "timeZone")]
    [InlineData("\"2027-01-07\"", "\"2026-12-01\"", "events[0].validTo")]
    [InlineData("\"2026-12-17\"", "\"17.12.2026\"", "updated")]
    [InlineData("\"slots\"", "\"slotz\"", "slots")]
    [InlineData("{ \"id\": \"kzarka\", \"name\": \"Kzarka\" }", "{ \"id\": \"kzarka\" }", "bosses[0].name")]
    [InlineData("{ \"id\": \"kutum\", \"name\": \"Kutum\" }", "{ \"id\": \"kzarka\", \"name\": \"X\" }", "bosses[1].id")]
    public void Parse_InvalidField_ThrowsWithFieldName(string from, string to, string field)
    {
        string json = Valid.Replace(from, to);
        Assert.NotEqual(Valid, json);
        var ex = Assert.Throws<ScheduleException>(() => ScheduleLoader.Parse(json));
        Assert.Contains(field, ex.Message);
    }

    [Fact]
    public void LoadDefault_ReadsFileNextToExe()
    {
        string dir = Path.Combine(Path.GetTempPath(), "bdo-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "schedule.json"), Valid);
            Schedule s = ScheduleLoader.LoadDefault(dir, typeof(ScheduleLoaderTests).Assembly);
            Assert.Equal("EU", s.Region);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void LoadDefault_NoFileNoResource_Throws()
    {
        string dir = Path.Combine(Path.GetTempPath(), "bdo-test-" + Guid.NewGuid().ToString("N"));
        // Folder does not exist, the test assembly has no resource.
        Assert.Throws<ScheduleException>(() => ScheduleLoader.LoadDefault(dir, typeof(ScheduleLoaderTests).Assembly));
    }
}
