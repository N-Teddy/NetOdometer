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

    /// <summary>Called once at the start of each sync, for sources that have to do their own recording.</summary>
    Task PrepareAsync() => Task.CompletedTask;

    /// <summary>Why there are no per-program figures here, or null when there are: the name of a line in <see cref="Words"/>.</summary>
    string? ProgramsNote => null;

    /// <summary>What this system calls programs: "programs" or "apps", which name their lines in <see cref="Words"/>.</summary>
    string ProgramWord => "programs";
}

/// <summary>Finds a program's real name and icon. The icon is whatever image type the app's UI uses.</summary>
public interface IAppCatalog
{
    /// <param name="ids">Identifiers of one program, busiest first; old versions may no longer exist.</param>
    AppIdentity Find(string key, IReadOnlyList<string> ids);
}

public sealed record AppIdentity(string Name, object? Icon);

/// <summary>Names worked out from the identifier alone.</summary>
public sealed class PlainAppCatalog : IAppCatalog
{
    public AppIdentity Find(string key, IReadOnlyList<string> ids) => new(AppNames.Fallback(ids[0]), null);
}

/// <param name="Adapters">Identifies which adapters were added up. Readings only compare when this is the same.</param>
public readonly record struct CounterReading(string Adapters, Traffic Traffic);
