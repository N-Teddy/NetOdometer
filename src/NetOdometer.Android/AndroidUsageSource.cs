using Android.App.Usage;
using Android.Content;
using Android.Net;
using Android.Provider;
using NetOdometer.Core;
using Network = NetOdometer.Core.Network;

namespace NetOdometer.Droid;

/// <summary>
/// Reads the usage history Android keeps, once the user allows it. Until then, and for wired connections,
/// which Android has no public records of, it counts for itself. So it does for mobile data on Android 7 and 8
/// when it may not know the SIM.
/// </summary>
internal sealed class AndroidUsageSource : IUsageSource
{
    public static readonly Network WiFi = new("android:wifi", "Wi-Fi", NetworkKind.WiFi);
    public static readonly Network Mobile = new("android:mobile", "Mobile data", NetworkKind.Mobile);
    public static readonly Network Wired = new("android:ethernet", "Ethernet", NetworkKind.Ethernet);

    private const int RemovedApps = -4, Tethering = -5, FirstAppUid = 10_000, UidsPerUser = 100_000;

    private static readonly TimeSpan Block = TimeSpan.FromHours(2), ExactHours = TimeSpan.FromDays(7);

    private readonly Context _context;
    private readonly UsageStore _store;
    private readonly NetworkStatsManager _stats;
    private readonly CounterUsageSource _counter;

    public AndroidUsageSource(Context context, UsageStore store)
    {
        (_context, _store) = (context, store);
        _stats = (NetworkStatsManager)context.GetSystemService(Context.NetworkStatsService)!;
        _counter = new(new Probe(context), store, TimeProvider.System, "", key => key == Wired.Key || !UsageAccess.IsAllowed(context) || (key == Mobile.Key && !SimAccess.CanReadMobile(context)));
    }

    public event Action? NetworksChanged { add => _counter.NetworksChanged += value; remove => _counter.NetworksChanged -= value; }
    public TimeSpan MaxHistory => TimeSpan.FromDays(85);
    public string ProgramWord => "apps";
    public string? ProgramsNote => UsageAccess.IsAllowed(_context) ? "wiredNoApps" : "needAccess";

    public Task PrepareAsync() => _counter.PrepareAsync();
    public CounterReading ReadCounters() => _counter.ReadCounters();

    public IReadOnlyList<(Network Network, bool Connected)> GetNetworks()
    {
        var active = _counter.GetNetworks().Select(n => n.Network.Key).ToHashSet();
        var list = new List<(Network, bool)> { (WiFi, active.Contains(WiFi.Key)) };
        if (_context.PackageManager!.HasSystemFeature(global::Android.Content.PM.PackageManager.FeatureTelephony)) list.Add((Mobile, active.Contains(Mobile.Key)));
        if (active.Contains(Wired.Key)) list.Add((Wired, true));
        return list;
    }

    public Task<IReadOnlyList<HourUsage>> GetHoursAsync(Network network, DateTime fromUtc, DateTime toUtc)
    {
        var hours = new List<HourUsage>();
        var records = RecordsOf(network);
        if (records.Count > 0)
        {
            var whole = toUtc - fromUtc > TimeSpan.FromDays(1);
            var recent = DateTime.UtcNow - ExactHours;
            for (var (start, end) = (fromUtc, default(DateTime)); start < toUtc; start = end)
            {
                end = start.Date.AddDays(1) < toUtc ? start.Date.AddDays(1) : toUtc;
                if (whole && Total(records, start, end).Total == 0) continue; // spares asking for each hour of an unused day
                // Blocks are quicker for the long first import. But they are shared out by guesswork, so never mix
                // them with hours already recorded: the larger figure of each hour wins, and that would count twice.
                var exact = start >= recent || _store.GetHours(network.Key, start, end).Count > 0;
                if (exact) for (var hour = start; hour < end; hour = hour.AddHours(1)) hours.Add(new(hour, Total(records, hour, hour.AddHours(1))));
                else hours.AddRange(FromBlocks(records, start, end));
            }
        }
        return Task.FromResult<IReadOnlyList<HourUsage>>(hours.Where(h => h.Traffic.Total > 0).ToList());
    }

    /// <summary>Everything the device used on one kind of connection. Android has exact figures for whole hours.</summary>
    private Traffic Total(IReadOnlyList<Records> records, DateTime fromUtc, DateTime toUtc)
    {
        var sum = default(Traffic);
        foreach (var r in records)
        {
            using var b = _stats.QuerySummaryForDevice(r.Type, r.Subscriber, Millis(fromUtc), Millis(toUtc));
            if (b is not null) sum += new Traffic(b.RxBytes, b.TxBytes);
        }
        return sum;
    }

    /// <summary>Android's two-hour blocks, each shared evenly over its hours.</summary>
    private IEnumerable<HourUsage> FromBlocks(IReadOnlyList<Records> records, DateTime fromUtc, DateTime toUtc)
    {
        var hours = new SortedDictionary<DateTime, Traffic>();
        // Android leaves out blocks that are only partly inside the range, so ask for whole ones.
        foreach (var b in records.SelectMany(r => Read(() => _stats.QueryDetails(r.Type, r.Subscriber, Millis(BlockStart(fromUtc)), Millis(BlockStart(toUtc.Add(Block).AddTicks(-1)))))))
        {
            var start = FromMillis(b.Start);
            var count = Math.Max(1, (int)Math.Round((FromMillis(b.End) - start).TotalHours));
            for (var i = 0; i < count; i++)
            {
                var hour = start.AddHours(i);
                if (hour < fromUtc || hour >= toUtc) continue;
                // The first hour takes what does not divide, so nothing is lost to rounding.
                var share = new Traffic(b.Traffic.Received / count + (i == 0 ? b.Traffic.Received % count : 0), b.Traffic.Sent / count + (i == 0 ? b.Traffic.Sent % count : 0));
                hours[hour] = hours.GetValueOrDefault(hour) + share;
            }
        }
        return hours.Select(h => new HourUsage(h.Key, h.Value));
    }

    public Task<IReadOnlyList<AppUsage>> GetAppsAsync(Network network, DateOnly day)
    {
        var clock = TimeProvider.System;
        var (from, to) = (clock.LocalMidnightUtc(day), clock.LocalMidnightUtc(day.AddDays(1)));
        // Apps are only recorded in blocks. While midnight lies inside the current one, Android would add all of it to
        // both days. Wait for it to end, which is at most two hours, and Android divides it.
        var records = RecordsOf(network);
        if (records.Count == 0 || IsInsideCurrentBlock(from) || IsInsideCurrentBlock(to)) return Task.FromResult<IReadOnlyList<AppUsage>>([]);
        return Task.FromResult<IReadOnlyList<AppUsage>>(records.SelectMany(r => Read(() => _stats.QuerySummary(r.Type, r.Subscriber, Millis(from), Millis(to))))
            .GroupBy(b => AppId(b.Uid))
            .Select(g => new AppUsage(g.Key, g.Aggregate(default(Traffic), (sum, b) => sum + b.Traffic)))
            .Where(a => a.Traffic.Total > 0).ToList());
    }

    private static DateTime BlockStart(DateTime utc) => new(utc.Ticks - utc.Ticks % Block.Ticks, DateTimeKind.Utc);
    private static bool IsInsideCurrentBlock(DateTime utc) => utc <= DateTime.UtcNow && BlockStart(utc) == BlockStart(DateTime.UtcNow) && BlockStart(utc) != utc;

    /// <summary>One set of records Android keeps: a kind of connection, and for mobile data which SIM.</summary>
    private readonly record struct Records(ConnectivityType Type, string? Subscriber);

    /// <summary>Where Android keeps a network's records. Empty if there are none, or none this app may read.</summary>
    private IReadOnlyList<Records> RecordsOf(Network network) =>
        !UsageAccess.IsAllowed(_context) ? []
        : network.Key == WiFi.Key ? [new(ConnectivityType.Wifi, null)]
        : network.Key == Mobile.Key ? SimAccess.Subscribers(_context).Select(s => new Records(ConnectivityType.Mobile, s)).ToList()
        : [];

    private static List<(int Uid, long Start, long End, Traffic Traffic)> Read(Func<NetworkStats?> query)
    {
        var rows = new List<(int, long, long, Traffic)>();
        using var stats = query();
        if (stats is null) return rows;
        using var bucket = new NetworkStats.Bucket();
        while (stats.HasNextBucket && stats.GetNextBucket(bucket))
            rows.Add((bucket.Uid, bucket.StartTimeStamp, bucket.EndTimeStamp, new(bucket.RxBytes, bucket.TxBytes)));
        stats.Close();
        return rows;
    }

    private string AppId(int uid) => uid switch
    {
        RemovedApps => AndroidAppCatalog.Removed,
        Tethering => AndroidAppCatalog.Tethering,
        _ => _context.PackageManager!.GetPackagesForUid(uid)?.Order(StringComparer.Ordinal).FirstOrDefault()
            ?? (uid % UidsPerUser < FirstAppUid ? "System" : AndroidAppCatalog.Removed),
    };

    private static long Millis(DateTime utc) => new DateTimeOffset(utc, TimeSpan.Zero).ToUnixTimeMilliseconds();
    private static DateTime FromMillis(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;

    /// <summary>The device's total byte counters, credited to whichever connection is in use.</summary>
    private sealed class Probe : IAdapterProbe
    {
        private readonly ConnectivityManager _connectivity;

        public Probe(Context context)
        {
            _connectivity = (ConnectivityManager)context.GetSystemService(Context.ConnectivityService)!;
            BootId = Settings.Global.GetInt(context.ContentResolver, Settings.Global.BootCount, 0).ToString(global::System.Globalization.CultureInfo.InvariantCulture);
            _connectivity.RegisterDefaultNetworkCallback(new Callback(() => NetworksChanged?.Invoke()));
        }

        public event Action? NetworksChanged;
        public string BootId { get; }

        public IReadOnlyList<AdapterReading> Read()
        {
            if (_connectivity.ActiveNetwork is not { } active || _connectivity.GetNetworkCapabilities(active) is not { } can) return [];
            var network = can.HasTransport(TransportType.Wifi) ? WiFi : can.HasTransport(TransportType.Ethernet) ? Wired : can.HasTransport(TransportType.Cellular) ? Mobile : null;
            var (received, sent) = (TrafficStats.TotalRxBytes, TrafficStats.TotalTxBytes);
            return network is null || received < 0 || sent < 0 ? [] : [new("device", network, new(received, sent))];
        }

        private sealed class Callback(Action changed) : ConnectivityManager.NetworkCallback
        {
            public override void OnAvailable(global::Android.Net.Network network) => changed();
            public override void OnLost(global::Android.Net.Network network) => changed();
        }
    }
}
