using System.Text.Json;

namespace NetOdometer.Core;

/// <summary>A connected adapter: which network it is on, and its byte counters since it started.</summary>
public sealed record AdapterReading(string Adapter, Network Network, Traffic Counters);

/// <summary>Reads the adapters of one operating system.</summary>
public interface IAdapterProbe
{
    event Action? NetworksChanged;
    /// <summary>Changes each time the device restarts, because its counters then start again from zero.</summary>
    string BootId { get; }
    IReadOnlyList<AdapterReading> Read();
}

/// <summary>
/// Builds a usage history on systems that keep none, by recording how far the adapters' counters have moved
/// between syncs. Traffic from before the app was installed can't be known.
/// </summary>
/// <param name="records">Which networks to record. The others are still followed, so switching between them stays exact.</param>
public sealed class CounterUsageSource(IAdapterProbe probe, UsageStore store, TimeProvider clock, string programsNote, Func<string, bool>? records = null) : IUsageSource
{
    private const string StateName = "counters";
    private readonly Lock _gate = new();

    private sealed record Saved(string Network, long Received, long Sent);
    private sealed record State(string BootId, Dictionary<string, Saved> Adapters);

    public event Action? NetworksChanged { add => probe.NetworksChanged += value; remove => probe.NetworksChanged -= value; }
    public TimeSpan MaxHistory => TimeSpan.FromDays(1);
    public string? ProgramsNote => programsNote;

    public Task PrepareAsync()
    {
        lock (_gate)
        {
            var before = store.GetSetting(StateName) is { } json ? JsonSerializer.Deserialize<State>(json) : null;
            var boot = probe.BootId;
            var readings = probe.Read();
            var added = new List<(string, Traffic)>();
            // Adapters that are away keep their last reading, unless a restart has made it meaningless.
            var adapters = before?.BootId == boot ? new Dictionary<string, Saved>(before.Adapters) : [];
            foreach (var r in readings)
            {
                store.SaveNetwork(r.Network);
                if (before is not null)
                {
                    var known = before.Adapters.GetValueOrDefault(r.Adapter);
                    var restarted = before.BootId != boot;
                    if (known is null)
                    {
                        // An adapter first seen after a restart has only counted since then. Otherwise it may have
                        // been counting for days, so this reading is just the starting point.
                        if (restarted) Add(r.Network.Key, r.Counters);
                    }
                    else if (restarted || r.Counters.Received < known.Received || r.Counters.Sent < known.Sent)
                        Add(r.Network.Key, r.Counters);
                    else
                        // It moved while on the network of the last reading, even if it has just switched.
                        Add(known.Network, new(r.Counters.Received - known.Received, r.Counters.Sent - known.Sent));
                }
                adapters[r.Adapter] = new(r.Network.Key, r.Counters.Received, r.Counters.Sent);
            }
            store.AddTraffic(added, UsageSync.FloorHour(clock.GetUtcNow().UtcDateTime), StateName, JsonSerializer.Serialize(new State(boot, adapters)));

            void Add(string network, Traffic t) { if (t.Total > 0 && records?.Invoke(network) != false) added.Add((network, t)); }
        }
        return Task.CompletedTask;
    }

    public IReadOnlyList<(Network Network, bool Connected)> GetNetworks() =>
        probe.Read().Select(r => r.Network).DistinctBy(n => n.Key).Select(n => (n, true)).ToList();

    // Everything recorded is already in the store.
    public Task<IReadOnlyList<HourUsage>> GetHoursAsync(Network network, DateTime fromUtc, DateTime toUtc) => Task.FromResult<IReadOnlyList<HourUsage>>([]);
    public Task<IReadOnlyList<AppUsage>> GetAppsAsync(Network network, DateOnly day) => Task.FromResult<IReadOnlyList<AppUsage>>([]);

    public CounterReading ReadCounters()
    {
        var readings = probe.Read().OrderBy(r => r.Adapter, StringComparer.Ordinal).ToList();
        return new(string.Join(' ', readings.Select(r => $"{r.Adapter}={r.Network.Key}")), readings.Aggregate(default(Traffic), (sum, r) => sum + r.Counters));
    }
}
