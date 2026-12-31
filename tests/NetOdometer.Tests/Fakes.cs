using Microsoft.Extensions.Time.Testing;
using NetOdometer.Core;

namespace NetOdometer.Tests;

internal static class Make
{
    public static readonly Network Home = new("wifi:Home", "Home", NetworkKind.WiFi);
    public static readonly Network Office = new("wifi:Office", "Office", NetworkKind.WiFi);

    public static DateTime Utc(int y, int m, int d, int h = 0) => new(y, m, d, h, 0, 0, DateTimeKind.Utc);

    public static FakeTimeProvider Clock(DateTime utc, string zone = "UTC")
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(utc));
        clock.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById(zone));
        return clock;
    }
}

internal sealed class FakeSource : IUsageSource
{
    public TimeSpan MaxHistory { get; set; } = TimeSpan.FromDays(59);
    public List<(Network, bool)> Networks { get; set; } = [(Make.Home, true)];
    public Dictionary<(string, DateTime), Traffic> Hours { get; } = [];
    public Dictionary<(string, DateOnly), List<AppUsage>> Apps { get; } = [];
    public List<(string Network, DateTime From, DateTime To)> HourCalls { get; } = [];
    public List<(string Network, DateOnly Day)> AppCalls { get; } = [];

    public IReadOnlyList<(Network Network, bool Connected)> GetNetworks() => FailListing ? throw new System.Runtime.InteropServices.COMException("listing failed") : Networks;

    public Task<IReadOnlyList<HourUsage>> GetHoursAsync(Network network, DateTime fromUtc, DateTime toUtc)
    {
        if (network.Key == FailFor) throw new InvalidOperationException("network failed");
        HourCalls.Add((network.Key, fromUtc, toUtc));
        return Task.FromResult<IReadOnlyList<HourUsage>>(Hours
            .Where(h => h.Key.Item1 == network.Key && h.Key.Item2 >= fromUtc && h.Key.Item2 < toUtc)
            .Select(h => new HourUsage(h.Key.Item2, h.Value)).ToList());
    }

    public Task<IReadOnlyList<AppUsage>> GetAppsAsync(Network network, DateOnly day)
    {
        AppCalls.Add((network.Key, day));
        return Task.FromResult<IReadOnlyList<AppUsage>>(Apps.GetValueOrDefault((network.Key, day)) ?? []);
    }

    public event Action? NetworksChanged { add { } remove { } }
    public CounterReading Counters { get; set; } = new("wifi", default);
    public string? FailFor { get; set; }
    public bool FailListing { get; set; }
    public CounterReading ReadCounters() => Counters;
}
