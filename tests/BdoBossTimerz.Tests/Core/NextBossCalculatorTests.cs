using BdoBossTimerz.Core;

namespace BdoBossTimerz.Tests.Core;

public class NextBossCalculatorTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    private static Schedule Make(string slots, string events = "[]") => ScheduleLoader.Parse($$"""
        { "region": "EU", "timeZone": "Europe/Berlin", "updated": "2026-12-17",
          "bosses": [ { "id": "kzarka", "name": "Kzarka" }, { "id": "kutum", "name": "Kutum" }, { "id": "eventboss", "name": "Eventboss" } ],
          "slots": {{slots}}, "events": {{events}} }
        """);

    private static DateTimeOffset BerlinTime(int y, int mo, int d, int h, int mi)
    {
        var local = new DateTime(y, mo, d, h, mi, 0);
        return new DateTimeOffset(local, Berlin.GetUtcOffset(local));
    }

    private const string XmasEvent = """
        [ { "id": "xmas", "name": "Winterfest", "validFrom": "2026-12-10", "validTo": "2027-01-07",
            "bosses": ["eventboss"], "days": ["Daily"], "times": ["19:00"] } ]
        """;

    [Fact]
    public void Spring_Dst_Day_HasSummerOffset()
    {
        Schedule s = Make("""[ { "day": "Sunday", "time": "12:00", "bosses": ["kzarka"] } ]""");
        BossSpawn b = NextBossCalculator.Upcoming(s, new DateTimeOffset(2026, 3, 28, 12, 0, 0, TimeSpan.Zero), 1)[0];
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 10, 0, 0, TimeSpan.Zero), b.At);
        Assert.Equal(TimeSpan.FromHours(2), b.At.Offset);
    }

    [Fact]
    public void Autumn_Dst_Day_HasWinterOffset()
    {
        Schedule s = Make("""[ { "day": "Sunday", "time": "12:00", "bosses": ["kzarka"] } ]""");
        BossSpawn b = NextBossCalculator.Upcoming(s, new DateTimeOffset(2026, 10, 24, 12, 0, 0, TimeSpan.Zero), 1)[0];
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 11, 0, 0, TimeSpan.Zero), b.At);
        Assert.Equal(TimeSpan.FromHours(1), b.At.Offset);
    }

    [Fact]
    public void Slot_InSpringGap_IsShiftedForward_NoThrow()
    {
        Schedule s = Make("""[ { "day": "Sunday", "time": "02:30", "bosses": ["kzarka"] } ]""");
        BossSpawn b = NextBossCalculator.Upcoming(s, new DateTimeOffset(2026, 3, 28, 12, 0, 0, TimeSpan.Zero), 1)[0];
        // 02:30 does not exist → 03:30 summer time = 01:30 UTC
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 1, 30, 0, TimeSpan.Zero), b.At);
        Assert.Equal(new DateTime(2026, 3, 29, 3, 30, 0), b.At.DateTime);
    }

    [Fact]
    public void Slot_InAutumnAmbiguousHour_TakesFirstInstance()
    {
        Schedule s = Make("""[ { "day": "Sunday", "time": "02:30", "bosses": ["kzarka"] } ]""");
        BossSpawn b = NextBossCalculator.Upcoming(s, new DateTimeOffset(2026, 10, 24, 12, 0, 0, TimeSpan.Zero), 1)[0];
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), b.At);
    }

    [Fact]
    public void WeekWrap_SundayLate_NextIsMondaySlot()
    {
        Schedule s = Make("""
            [ { "day": "Monday", "time": "00:15", "bosses": ["kutum"] },
              { "day": "Sunday", "time": "20:00", "bosses": ["kzarka"] } ]
            """);
        BossSpawn b = NextBossCalculator.Upcoming(s, BerlinTime(2026, 12, 20, 23, 59), 1)[0]; // So
        Assert.Equal(BerlinTime(2026, 12, 21, 0, 15), b.At);
        Assert.Equal(["Kutum"], b.BossNames);
    }

    [Fact]
    public void TwoBossesInSlot_OneSpawnWithBothNames()
    {
        Schedule s = Make("""[ { "day": "Monday", "time": "00:15", "bosses": ["kutum", "kzarka"] } ]""");
        IReadOnlyList<BossSpawn> list = NextBossCalculator.Upcoming(s, BerlinTime(2026, 12, 17, 12, 0), 2);
        Assert.Equal(2, list.Count);
        Assert.Equal(["Kutum", "Kzarka"], list[0].BossNames);
        Assert.False(list[0].IsEvent);
        Assert.Null(list[0].EventName);
        Assert.Equal(BerlinTime(2026, 12, 21, 0, 15), list[0].At);
        Assert.Equal(BerlinTime(2026, 12, 28, 0, 15), list[1].At);
    }

    [Fact]
    public void WorldAndEventSameTime_MergedIntoOneEventSpawn()
    {
        Schedule s = Make("""[ { "day": "Friday", "time": "19:00", "bosses": ["kzarka"] } ]""", XmasEvent);
        BossSpawn b = NextBossCalculator.Upcoming(s, BerlinTime(2026, 12, 18, 12, 0), 1)[0]; // Fr
        Assert.Equal(BerlinTime(2026, 12, 18, 19, 0), b.At);
        Assert.Equal(["Kzarka", "Eventboss"], b.BossNames);
        Assert.True(b.IsEvent);
        Assert.Equal("Winterfest", b.EventName);
    }

    [Theory]
    [InlineData(2026, 12, 9, 2026, 12, 10)]   // before start → first event spawn on the first day
    [InlineData(2026, 12, 10, 2026, 12, 10)]  // first day
    [InlineData(2027, 1, 7, 2027, 1, 7)]      // last day (inclusive)
    public void Event_OnlyInsidePeriod(int y, int m, int d, int ey, int em, int ed)
    {
        Schedule s = Make("[]", XmasEvent);
        BossSpawn b = Assert.Single(NextBossCalculator.Upcoming(s, BerlinTime(y, m, d, 0, 0), 1));
        Assert.Equal(BerlinTime(ey, em, ed, 19, 0), b.At);
        Assert.True(b.IsEvent);
    }

    [Fact]
    public void Event_AfterPeriod_Ignored()
    {
        Schedule s = Make("[]", XmasEvent);
        Assert.Empty(NextBossCalculator.Upcoming(s, BerlinTime(2027, 1, 8, 0, 0), 5));
    }

    [Theory]
    [InlineData(2026, 12, 9, 23, 59, false)]
    [InlineData(2026, 12, 10, 0, 0, true)]
    [InlineData(2027, 1, 7, 23, 59, true)]
    [InlineData(2027, 1, 8, 0, 0, false)]
    public void ActiveEvents_RespectsPeriodInZone(int y, int m, int d, int h, int mi, bool active)
    {
        Schedule s = Make("[]", XmasEvent);
        Assert.Equal(active ? 1 : 0, NextBossCalculator.ActiveEvents(s, BerlinTime(y, m, d, h, mi)).Count);
    }

    [Fact]
    public void ActiveEvents_UsesScheduleZoneNotUtc()
    {
        Schedule s = Make("[]", XmasEvent);
        // Dec 9 23:30 UTC = Dec 10 00:30 Berlin → active
        Assert.Single(NextBossCalculator.ActiveEvents(s, new DateTimeOffset(2026, 12, 9, 23, 30, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void CountNotPositive_Empty(int count)
    {
        Schedule s = Make("""[ { "day": "Monday", "time": "00:15", "bosses": ["kutum"] } ]""");
        Assert.Empty(NextBossCalculator.Upcoming(s, BerlinTime(2026, 12, 17, 12, 0), count));
    }

    [Fact]
    public void Upcoming_ReturnsExactlyCount_SortedAndAfterNow()
    {
        Schedule s = Make("""
            [ { "day": "Thursday", "time": "12:00", "bosses": ["kzarka"] },
              { "day": "Monday", "time": "00:15", "bosses": ["kutum"] } ]
            """, XmasEvent);
        DateTimeOffset now = BerlinTime(2026, 12, 17, 12, 0); // Thu, exactly at slot time → not included
        IReadOnlyList<BossSpawn> list = NextBossCalculator.Upcoming(s, now, 12);

        Assert.Equal(12, list.Count);
        Assert.All(list, b => Assert.True(b.At > now));
        for (int i = 1; i < list.Count; i++) Assert.True(list[i - 1].At < list[i].At);
        Assert.Equal(BerlinTime(2026, 12, 17, 19, 0), list[0].At);
    }

    [Fact]
    public void Upcoming_ManyAcrossWeeks()
    {
        Schedule s = Make("""[ { "day": "Monday", "time": "00:15", "bosses": ["kutum"] } ]""");
        IReadOnlyList<BossSpawn> list = NextBossCalculator.Upcoming(s, BerlinTime(2026, 12, 17, 12, 0), 5);
        Assert.Equal(5, list.Count);
        Assert.Equal(BerlinTime(2027, 1, 18, 0, 15), list[4].At);
    }
}
