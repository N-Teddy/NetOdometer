namespace NetOdometer.Core;

/// <summary>Where usage figures come from: Windows in the real app, a fake in tests and demo mode.</summary>
public interface IUsageSource
{
    /// <summary>Raised, on any thread, when a network connects or disconnects.</summary>
    event Action? NetworksChanged;

    /// <summary>How far back the source can answer.</summary>
    TimeSpan MaxHistory { get; }

    IReadOnlyList<(Network Network, bool Connected)> GetNetworks();

    /// <summary>Hourly traffic. Both ends must be whole UTC hours.</summary>
    Task<IReadOnlyList<HourUsage>> GetHoursAsync(Network network, DateTime fromUtc, DateTime toUtc);

    /// <summary>Per-program traffic for one local calendar day.</summary>
    Task<IReadOnlyList<AppUsage>> GetAppsAsync(Network network, DateOnly day);

    /// <summary>Running byte counters of the connected adapters, for live figures.</summary>
    CounterReading ReadCounters();
}

/// <param name="Adapters">Identifies which adapters were added up. Readings only compare when this is the same.</param>
public readonly record struct CounterReading(string Adapters, Traffic Traffic);
