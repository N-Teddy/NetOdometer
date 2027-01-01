namespace NetOdometer.Core;

/// <summary>Copies new usage from the source into the store.</summary>
public sealed class UsageSync(IUsageSource source, UsageStore store, TimeProvider clock)
{
    /// <summary>
    /// How long a network is still read after it disconnects. The system may file the last of its traffic later:
    /// Android 7 does so up to half a minute after a switch to Wi-Fi. Long enough for a sync in the tray, too.
    /// </summary>
    private static readonly TimeSpan Settling = TimeSpan.FromMinutes(10);

    private readonly Dictionary<string, DateTime> _lastConnected = [];
    private DateTime _lastFullPass;

    /// <summary>Makes the next call cover every network again.</summary>
    public void Restart() => _lastFullPass = default;

    /// <summary>
    /// Brings the store up to date. The first call, and one an hour after that, covers every network. Calls in
    /// between only touch networks that are connected or were a few minutes ago.
    /// A network that fails does not hold up the rest; its error is thrown at the end.
    /// </summary>
    public async Task RunAsync(CancellationToken cancel = default)
    {
        await source.PrepareAsync();
        var networks = source.GetNetworks();
        var now = clock.GetUtcNow().UtcDateTime;
        var everything = (now - _lastFullPass).Duration() >= TimeSpan.FromHours(1);
        var errors = new List<Exception>();
        foreach (var (network, _) in networks.Where(n => n.Connected)) _lastConnected[network.Key] = now;
        foreach (var (network, _) in networks)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                store.SaveNetwork(network);
                if (everything || (_lastConnected.TryGetValue(network.Key, out var last) && (now - last).Duration() < Settling))
                    await SyncNetworkAsync(network, cancel);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                errors.Add(e);
                _lastConnected[network.Key] = now; // try this one again next time, even if it disconnects
            }
        }
        if (everything && errors.Count == 0) _lastFullPass = now;
        if (errors.Count > 0) throw errors[0];
    }

    private async Task SyncNetworkAsync(Network network, CancellationToken cancel)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var oldest = FloorHour(now - source.MaxHistory).AddHours(1);
        // Re-read two hours before the last sync, because its newest hour was still filling up.
        var from = store.GetSyncedUtc(network.Key) is { } last ? FloorHour(last).AddHours(-2) : oldest;
        if (from < oldest) from = oldest;
        if (from > now) from = oldest; // the clock was ahead at the last sync, so that mark means nothing

        // Windows answers at most a month or so per hourly query, so long gaps go in pieces.
        var hours = new List<HourUsage>();
        var end = FloorHour(now).AddHours(1);
        for (var start = from; start < end; start = start.AddDays(28))
        {
            cancel.ThrowIfCancellationRequested();
            var stop = start.AddDays(28);
            hours.AddRange(await source.GetHoursAsync(network, start, stop < end ? stop : end));
        }

        // Only days with traffic can have per-program rows, which spares dozens of empty queries on first run.
        var today = LocalDay(now);
        var apps = new List<(DateOnly, AppUsage)>();
        foreach (var day in hours.Select(h => LocalDay(h.HourUtc)).Distinct().Where(d => d <= today))
        {
            cancel.ThrowIfCancellationRequested();
            if (clock.LocalMidnightUtc(day) < now - source.MaxHistory) continue;
            apps.AddRange((await source.GetAppsAsync(network, day)).Select(a => (day, a)));
        }
        store.SaveSync(network.Key, hours, apps, now);
    }

    private DateOnly LocalDay(DateTime utc) => DateOnly.FromDateTime(clock.ToLocal(utc));

    internal static DateTime FloorHour(DateTime t) => new(t.Year, t.Month, t.Day, t.Hour, 0, 0, DateTimeKind.Utc);
}

public static class ClockExtensions
{
    public static DateTime ToLocal(this TimeProvider clock, DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), clock.LocalTimeZone);

    public static DateOnly Today(this TimeProvider clock) => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public static DateTime LocalMidnightUtc(this TimeProvider clock, DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        // Some zones start daylight saving at midnight, so 00:00 may not exist that day.
        while (clock.LocalTimeZone.IsInvalidTime(local)) local = local.AddMinutes(30);
        // Where clocks go back over midnight, 00:00 happens twice. The day starts at the first one.
        if (clock.LocalTimeZone.IsAmbiguousTime(local))
            return new DateTimeOffset(local, clock.LocalTimeZone.GetAmbiguousTimeOffsets(local).Max()).UtcDateTime;
        return TimeZoneInfo.ConvertTimeToUtc(local, clock.LocalTimeZone);
    }
}
