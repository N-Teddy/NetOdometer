namespace NetOdometer.Core;

/// <summary>Made-up but repeatable usage, for trying the app out and for screenshots.</summary>
public sealed class DemoUsageSource(TimeProvider clock) : IUsageSource
{
    private static readonly (Network Network, double Weight, Func<DateTime, bool> InUse)[] Networks =
    [
        (new("wifi:Home", "Home", NetworkKind.WiFi), 1.0, t => t.Hour >= 18 || t.Hour < 1 || IsWeekend(t) && t.Hour >= 9),
        (new("wifi:Office", "Office", NetworkKind.WiFi), 0.55, t => !IsWeekend(t) && t.Hour is >= 9 and < 18),
        (new("wifi:Phone hotspot", "Phone hotspot", NetworkKind.WiFi), 0.12, t => t.DayOfYear % 5 == 0 && t.Hour is 8 or 13),
        (new("ethernet:demo:Desk dock", "Desk dock", NetworkKind.Ethernet), 0.3, t => t.DayOfYear % 3 == 0 && t.Hour is >= 10 and < 16),
    ];

    private static readonly (string Id, double Share)[] Apps =
    [
        (@"\device\demo\Browser.exe", 0.41), (@"\device\demo\Video calls.exe", 0.19), (@"\device\demo\Game launcher.exe", 0.15),
        (@"\device\demo\Cloud backup.exe", 0.09), (@"\device\demo\Music.exe", 0.06), ("System", 0.04),
        (@"\device\demo\Code editor.exe", 0.03), (@"\device\demo\Mail.exe", 0.02), ("", 0.01),
    ];

    private readonly DateTime _start = clock.GetUtcNow().UtcDateTime;

    public event Action? NetworksChanged { add { } remove { } }

    public TimeSpan MaxHistory => TimeSpan.FromDays(364);

    public IReadOnlyList<(Network Network, bool Connected)> GetNetworks() => Networks.Select((n, i) => (n.Network, i == 0)).ToList();

    public Task<IReadOnlyList<HourUsage>> GetHoursAsync(Network network, DateTime fromUtc, DateTime toUtc)
    {
        var rows = new List<HourUsage>();
        for (var t = fromUtc; t < toUtc; t = t.AddHours(1))
            if (HourTraffic(network, t) is { Total: > 0 } traffic) rows.Add(new(t, traffic));
        return Task.FromResult<IReadOnlyList<HourUsage>>(rows);
    }

    public Task<IReadOnlyList<AppUsage>> GetAppsAsync(Network network, DateOnly day)
    {
        var total = default(Traffic);
        var end = clock.LocalMidnightUtc(day.AddDays(1));
        for (var t = clock.LocalMidnightUtc(day); t < end; t = t.AddHours(1)) total += HourTraffic(network, t);
        IReadOnlyList<AppUsage> rows = total.Total == 0 ? [] :
            Apps.Select(a => new AppUsage(a.Id, new((long)(total.Received * a.Share), (long)(total.Sent * a.Share)))).ToList();
        return Task.FromResult(rows);
    }

    public CounterReading ReadCounters()
    {
        var s = (clock.GetUtcNow().UtcDateTime - _start).TotalSeconds;
        // The integral of a wavy, always positive speed, so the counters only ever rise.
        return new("demo", new((long)(2.6e6 * s + 5.5e6 * (1 - Math.Cos(s / 3)) * 0.9 + 1.1e6 * (1 - Math.Cos(s * 1.3))),
                   (long)(0.45e6 * s + 0.6e6 * (1 - Math.Cos(s / 2)))));
    }

    private Traffic HourTraffic(Network network, DateTime hourUtc)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (hourUtc > now) return default;
        var (_, weight, inUse) = Networks.First(n => n.Network.Key == network.Key);
        var local = clock.ToLocal(hourUtc);
        if (!inUse(local)) return default;
        // Seeded by hour and network position, so the same hour always has the same figure.
        var index = Array.FindIndex(Networks, n => n.Network.Key == network.Key);
        var random = new Random((int)(hourUtc.Ticks / TimeSpan.TicksPerHour) * 31 + index);
        var received = weight * 0.9e9 * Math.Pow(random.NextDouble(), 2.2) + 2e7;
        var filled = Math.Min(1, (now - hourUtc).TotalHours);
        return new((long)(received * filled), (long)(received * filled * (0.06 + 0.12 * random.NextDouble())));
    }

    private static bool IsWeekend(DateTime t) => t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
}
