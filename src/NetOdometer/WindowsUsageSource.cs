using System.Net.NetworkInformation;
using NetOdometer.Core;
using Windows.Networking.Connectivity;

namespace NetOdometer;

/// <summary>Reads the usage history Windows keeps for every network. Needs no admin rights.</summary>
public sealed class WindowsUsageSource : IUsageSource
{
    // IANA interface types. Anything else (VPN tunnels, loopback) is skipped, because
    // its traffic is already counted on the physical adapter underneath.
    private const uint Ethernet = 6, WiFi = 71, MobileGsm = 243, MobileCdma = 244;

    private static readonly NetworkUsageStates AnyState = new() { Roaming = TriStates.DoNotCare, Shared = TriStates.DoNotCare };

    // Some VPNs install a fake Ethernet adapter. Their traffic is already counted on the real one.
    private static readonly string[] VpnMarks = ["TAP-", "VPN", "AnyConnect", "WireGuard", "Wintun", "Fortinet", "PANGP", "Juniper Networks Virtual"];

    private volatile NetworkInterface[]? _adapters;

    public WindowsUsageSource() => NetworkInformation.NetworkStatusChanged += _ =>
    {
        _adapters = null;
        NetworksChanged?.Invoke();
    };

    public event Action? NetworksChanged;

    // Windows rejects or silently empties queries that start 60 or more days ago.
    public TimeSpan MaxHistory => TimeSpan.FromDays(59);

    public IReadOnlyList<(Network Network, bool Connected)> GetNetworks() =>
        Profiles().GroupBy(p => p.Network.Key)
            .Select(g => (g.First().Network, g.Any(p => p.Profile.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None))).ToList();

    public async Task<IReadOnlyList<HourUsage>> GetHoursAsync(Network network, DateTime fromUtc, DateTime toUtc)
    {
        if (fromUtc >= toUtc) return [];
        var hours = new SortedDictionary<DateTime, Traffic>();
        foreach (var profile in Find(network))
        {
            var rows = await profile.GetNetworkUsageAsync(
                new DateTimeOffset(fromUtc, TimeSpan.Zero), new DateTimeOffset(toUtc, TimeSpan.Zero),
                DataUsageGranularity.PerHour, AnyState);
            for (var i = 0; i < rows.Count; i++)
            {
                var hour = fromUtc.AddHours(i);
                hours[hour] = hours.GetValueOrDefault(hour) + new Traffic((long)rows[i].BytesReceived, (long)rows[i].BytesSent);
            }
        }
        return hours.Where(h => h.Value.Total > 0).Select(h => new HourUsage(h.Key, h.Value)).ToList();
    }

    public async Task<IReadOnlyList<AppUsage>> GetAppsAsync(Network network, DateOnly day)
    {
        var (from, to) = (TimeProvider.System.LocalMidnightUtc(day), TimeProvider.System.LocalMidnightUtc(day.AddDays(1)));
        var rows = new List<AttributedNetworkUsage>();
        foreach (var profile in Find(network))
            rows.AddRange(await profile.GetAttributedNetworkUsageAsync(new DateTimeOffset(from, TimeSpan.Zero), new DateTimeOffset(to, TimeSpan.Zero), AnyState));
        return rows.GroupBy(r => r.AttributionId ?? "")
                   .Select(g => new AppUsage(g.Key, new(g.Sum(r => (long)r.BytesReceived), g.Sum(r => (long)r.BytesSent))))
                   .Where(a => a.Traffic.Total > 0).ToList();
    }

    public CounterReading ReadCounters()
    {
        // Listing adapters is slow and this runs every second, so the list is kept until the network changes.
        var adapters = _adapters ??= ActiveAdapters();
        try
        {
            var total = default(Traffic);
            foreach (var nic in adapters)
            {
                var s = nic.GetIPStatistics();
                total += new Traffic(s.BytesReceived, s.BytesSent);
            }
            return new(string.Join(' ', adapters.Select(n => n.Id)), total);
        }
        catch (NetworkInformationException)
        {
            _adapters = null; // unplugged since it was listed
            return new("", default);
        }
    }

    private static NetworkInterface[] ActiveAdapters()
    {
        var active = Profiles()
            .Where(p => p.Profile.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None)
            .Select(p => p.Profile.NetworkAdapter.NetworkAdapterId).ToHashSet();
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => Guid.TryParse(n.Id, out var id) && active.Contains(id)).OrderBy(n => n.Id, StringComparer.Ordinal).ToArray();
    }

    /// <summary>Usually one profile, but a PC with two Wi-Fi adapters has one per adapter for the same network.</summary>
    private static List<ConnectionProfile> Find(Network network) =>
        Profiles().Where(p => p.Network.Key == network.Key).Select(p => p.Profile).ToList();

    private static IEnumerable<(Network Network, ConnectionProfile Profile)> Profiles()
    {
        var vpns = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => VpnMarks.Any(m => n.Description.Contains(m, StringComparison.OrdinalIgnoreCase)))
            .Select(n => Guid.TryParse(n.Id, out var id) ? id : default).ToHashSet();
        foreach (var profile in NetworkInformation.GetConnectionProfiles())
        {
            if (profile.NetworkAdapter is not { } adapter || string.IsNullOrEmpty(profile.ProfileName) || vpns.Contains(adapter.NetworkAdapterId)) continue;
            NetworkKind? kind = adapter.IanaInterfaceType switch
            {
                WiFi => NetworkKind.WiFi,
                Ethernet => NetworkKind.Ethernet,
                MobileGsm or MobileCdma => NetworkKind.Mobile,
                _ => null,
            };
            if (kind is not { } k) continue;
            // A Wi-Fi name identifies the network; a wired name like "Network" does not, so add the adapter.
            var key = k == NetworkKind.WiFi ? $"wifi:{profile.ProfileName}" : $"{k}:{adapter.NetworkAdapterId}:{profile.ProfileName}".ToLowerInvariant();
            yield return (new Network(key, profile.ProfileName, k), profile);
        }
    }
}
