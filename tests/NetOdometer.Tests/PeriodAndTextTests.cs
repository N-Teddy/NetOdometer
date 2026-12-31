using System.Globalization;
using NetOdometer.Core;
using static NetOdometer.Tests.Make;

namespace NetOdometer.Tests;

public class PeriodAndTextTests
{
    private static readonly CultureInfo GB = CultureInfo.GetCultureInfo("en-GB"), US = CultureInfo.GetCultureInfo("en-US"), FR = CultureInfo.GetCultureInfo("fr-FR");

    [Theory]
    [InlineData(PeriodKind.Day, 24), InlineData(PeriodKind.Week, 7), InlineData(PeriodKind.Month, 31), InlineData(PeriodKind.Year, 12)]
    public void Bars_cover_the_period_and_keep_every_byte(PeriodKind kind, int count)
    {
        var clock = Clock(Utc(2026, 12, 31, 15), "W. Europe Standard Time");
        var period = Period.Containing(kind, new(2026, 12, 31), GB);
        var bars = period.ToBars([new(Utc(2026, 12, 31, 10), new(5, 1)), new(Utc(2026, 12, 31, 11), new(7, 2))], clock, GB);
        Assert.Equal(count, bars.Count);
        Assert.Equal(15, bars.Sum(b => b.Traffic.Total));
    }

    [Fact]
    public void Late_evening_utc_belongs_to_the_next_local_day()
    {
        var clock = Clock(Utc(2026, 12, 31, 15), "W. Europe Standard Time");
        var bars = Period.Containing(PeriodKind.Month, new(2026, 12, 31), GB).ToBars([new(Utc(2026, 12, 30, 23), new(9, 0))], clock, GB);
        Assert.Equal(9, bars[30].Traffic.Total);
        Assert.Equal(Utc(2026, 12, 30, 23), clock.LocalMidnightUtc(new(2026, 12, 31)));
    }

    [Theory]
    [InlineData(2026, 3, 29, 23), InlineData(2026, 10, 25, 25)] // the days the clocks change
    public void Clock_change_days_lose_nothing(int y, int m, int d, int hoursInDay)
    {
        var clock = Clock(Utc(2026, 12, 31), "W. Europe Standard Time");
        var day = new DateOnly(y, m, d);
        var start = clock.LocalMidnightUtc(day);
        var end = clock.LocalMidnightUtc(day.AddDays(1));
        Assert.Equal(hoursInDay, (end - start).TotalHours);
        var hours = Enumerable.Range(0, hoursInDay).Select(i => new HourUsage(start.AddHours(i), new(1, 0)));
        Assert.Equal(hoursInDay, new Period(PeriodKind.Day, day).ToBars(hours, clock, GB).Sum(b => b.Traffic.Total));
    }

    [Fact]
    public void Midnight_that_does_not_exist_is_handled()
    {
        // Chile skips 00:00 to 01:00 when daylight saving starts.
        var clock = Clock(Utc(2026, 12, 31), "Pacific SA Standard Time");
        var zone = clock.LocalTimeZone;
        var day = Enumerable.Range(0, 365).Select(i => new DateOnly(2026, 1, 1).AddDays(i)).First(d => zone.IsInvalidTime(d.ToDateTime(TimeOnly.MinValue)));
        Assert.Equal(1, clock.ToLocal(clock.LocalMidnightUtc(day)).Hour);
    }

    [Fact]
    public void Midnight_that_happens_twice_starts_the_day_the_first_time()
    {
        // In the Azores clocks go back from 01:00 to 00:00.
        var clock = Clock(Utc(2026, 12, 31), "Azores Standard Time");
        var day = new DateOnly(2026, 10, 25);
        Assert.Equal(25, (clock.LocalMidnightUtc(day.AddDays(1)) - clock.LocalMidnightUtc(day)).TotalHours);
        Assert.Equal(24, (clock.LocalMidnightUtc(day) - clock.LocalMidnightUtc(day.AddDays(-1))).TotalHours);
    }

    [Fact]
    public void Week_starts_on_the_day_the_region_uses()
    {
        Assert.Equal(new(2026, 12, 28), Period.Containing(PeriodKind.Week, new(2026, 12, 31), GB).Start);
        Assert.Equal(new(2026, 12, 27), Period.Containing(PeriodKind.Week, new(2026, 12, 31), US).Start);
    }

    [Fact]
    public void Shifting_and_describing()
    {
        var today = new DateOnly(2026, 12, 31);
        var month = Period.Containing(PeriodKind.Month, today, GB);
        Assert.Equal("this month", month.Describe(today, GB));
        Assert.Equal("in November 2026", month.Shift(-1).Describe(today, GB));
        Assert.Equal("November 2026", month.Shift(-1).Title(GB));
        Assert.Equal("28 Dec to 3 Jan 2027", Period.Containing(PeriodKind.Week, today, GB).Title(GB));
        Assert.Equal("yesterday", new Period(PeriodKind.Day, today).Shift(-1).Describe(today, GB));
        Assert.False(month.Shift(-1).Contains(today));
    }

    [Theory]
    [InlineData(0, "0 B"), InlineData(999, "999 B"), InlineData(999_600, "1.00 MB"), InlineData(1_234_567, "1.23 MB")]
    [InlineData(45_600_000_000, "45.6 GB"), InlineData(456_000_000_000, "456 GB"), InlineData(9_996_000_000, "10.0 GB")]
    public void Sizes_read_well(double bytes, string expected) => Assert.Equal(expected, ByteText.Size(bytes, US));

    [Fact]
    public void Limits_are_read_in_the_users_number_format()
    {
        Assert.True(ByteText.TryParseGB("2.5", out var a, US)); Assert.Equal(2_500_000_000, a);
        Assert.True(ByteText.TryParseGB(" 2,5 ", out var b, FR)); Assert.Equal(2_500_000_000, b);
        foreach (var bad in new[] { "", "0", "-5", "abc", "1e9", "NaN", "99999999" }) Assert.False(ByteText.TryParseGB(bad, out _, US), bad);
    }

    [Theory]
    [InlineData(0), InlineData(1), InlineData(7), InlineData(930_000_000), InlineData(1e9), InlineData(58.7e9), InlineData(3.3e12)]
    public void Axis_reaches_the_tallest_bar_with_few_lines(double max)
    {
        var ticks = AxisScale.Ticks(max);
        Assert.True(ticks[^1] >= max * 0.999);
        Assert.InRange(ticks.Count, 1, 6);
    }

    [Fact]
    public void Speed_uses_elapsed_time_and_ignores_counter_resets()
    {
        var meter = new SpeedMeter();
        Assert.Equal(default, meter.Sample(new("wifi", new(1000, 100)), TimeSpan.FromSeconds(1)));
        Assert.Equal((500, 50, new Traffic(1000, 100)), meter.Sample(new("wifi", new(2000, 200)), TimeSpan.FromSeconds(3)));
        Assert.Equal(default, meter.Sample(new("wifi", new(5, 5)), TimeSpan.FromSeconds(4)));
        Assert.Equal((10, 0, new Traffic(10, 0)), meter.Sample(new("wifi", new(15, 5)), TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Connecting_another_adapter_is_not_a_burst()
    {
        var meter = new SpeedMeter();
        meter.Sample(new("wifi", new(1000, 0)), TimeSpan.FromSeconds(1));
        Assert.Equal(default, meter.Sample(new("wifi cable", new(9_000_000, 0)), TimeSpan.FromSeconds(2)));
        Assert.Equal(5, meter.Sample(new("wifi cable", new(9_000_005, 0)), TimeSpan.FromSeconds(3)).Down);
    }

    [Fact]
    public void Updated_programs_are_grouped_and_named()
    {
        var groups = AppNames.Group([
            new(@"\device\harddiskvolume5\x\tool-1.0\tool.exe", new(10, 1)), new(@"\device\harddiskvolume9\x\tool-1.1\Tool.exe", new(20, 2)),
            new("", new(5, 0)), new("System", new(1, 0)), new(@"System\IPv6 Control Message", new(1, 0))]);
        Assert.Equal(["tool.exe", "", "system"], groups.Select(g => g.Key));
        Assert.Equal(33, groups[0].Traffic.Total);
        Assert.Equal("Tool", AppNames.Fallback(groups[0].Ids[0]));
        Assert.Equal("WhatsAppDesktop", AppNames.Fallback("5319275A.WhatsAppDesktop_cv1g1gvanyjgm"));
    }

    [Fact]
    public async Task Demo_programs_add_up_to_demo_hours()
    {
        var clock = Clock(Utc(2026, 12, 31, 15), "W. Europe Standard Time");
        var demo = new DemoUsageSource(clock);
        var day = new DateOnly(2026, 12, 20);
        var hours = await demo.GetHoursAsync(Home, clock.LocalMidnightUtc(day), clock.LocalMidnightUtc(day.AddDays(1)));
        var apps = await demo.GetAppsAsync(Home, day);
        Assert.InRange(apps.Sum(a => (double)a.Traffic.Total) / hours.Sum(h => h.Traffic.Total), 0.99, 1.01);
    }
}
