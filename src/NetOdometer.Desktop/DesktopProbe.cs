using System.Net.NetworkInformation;
using NetOdometer.Core;

namespace NetOdometer.Desktop;

/// <summary>Reads the physical adapters of a Linux PC or a Mac.</summary>
internal sealed class DesktopProbe : IAdapterProbe
{
    private readonly Lock _gate = new();
    private List<(NetworkInterface Adapter, Network Network)>? _known;
    private DateTime _listedAt;

    public DesktopProbe()
    {
        NetworkChange.NetworkAddressChanged += (_, _) =>
        {
            lock (_gate) _known = null;
            NetworksChanged?.Invoke();
        };
    }

    public event Action? NetworksChanged;

    public string BootId { get; } =
        (OperatingSystem.IsMacOS() ? Shell.Run("sysctl", "-n", "kern.bootsessionuuid") : File.ReadAllText("/proc/sys/kernel/random/boot_id"))?.Trim() ?? "";

    public IReadOnlyList<AdapterReading> Read()
    {
        lock (_gate)
        {
            // Asking for the Wi-Fi name starts another program, so do it only when something may have changed.
            if (_known is null || DateTime.UtcNow - _listedAt > TimeSpan.FromMinutes(1)) (_known, _listedAt) = (List(), DateTime.UtcNow);
            var readings = new List<AdapterReading>();
            foreach (var (adapter, network) in _known)
            {
                try
                {
                    var s = adapter.GetIPStatistics();
                    readings.Add(new(adapter.Id, network, new(s.BytesReceived, s.BytesSent)));
                }
                catch (NetworkInformationException) { _known = null; break; } // unplugged since it was listed
            }
            return readings;
        }
    }

    private static List<(NetworkInterface, Network)> List()
    {
        var ports = OperatingSystem.IsMacOS() ? MacPorts() : null;
        var list = new List<(NetworkInterface, Network)>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            string? port = null;
            // Only real adapters: traffic through VPNs, containers and bridges is counted on the adapter underneath.
            if (ports is not null ? !ports.TryGetValue(nic.Id, out port) : !Directory.Exists($"/sys/class/net/{nic.Id}/device")) continue;
            var wifi = ports is not null ? port == "Wi-Fi" : Directory.Exists($"/sys/class/net/{nic.Id}/wireless");
            if (nic.GetIPProperties().UnicastAddresses.Count == 0) continue;
            var name = wifi ? (ports is not null ? MacWifiName(nic.Id) : LinuxWifiName(nic.Id)) : null;
            list.Add((nic, wifi
                ? new Network(name is null ? "wifi" : $"wifi:{name}", name ?? "Wi-Fi", NetworkKind.WiFi)
                : new Network($"ethernet:{nic.Id}", port ?? "Ethernet", NetworkKind.Ethernet)));
        }
        return list;
    }

    private static string? LinuxWifiName(string adapter)
    {
        // "yes:My network", with colons in the name escaped.
        var line = Shell.Run("nmcli", "-t", "-f", "ACTIVE,SSID", "device", "wifi", "list", "ifname", adapter, "--rescan", "no")
            ?.Split('\n').FirstOrDefault(l => l.StartsWith("yes:", StringComparison.Ordinal));
        var name = line?[4..].Replace("\\:", ":").Replace("\\\\", "\\") ?? Shell.Run("iwgetid", "-r", adapter);
        return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
    }

    private static string? MacWifiName(string adapter)
    {
        var line = Shell.Run("ipconfig", "getsummary", adapter)?.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("SSID : ", StringComparison.Ordinal));
        // Recent versions of macOS hide the name from apps.
        return line?[7..] is { Length: > 0 } name && name != "<redacted>" ? name : null;
    }

    /// <summary>Real ports by adapter, such as en0 = Wi-Fi.</summary>
    private static Dictionary<string, string> MacPorts()
    {
        var ports = new Dictionary<string, string>();
        string? port = null;
        foreach (var line in (Shell.Run("networksetup", "-listallhardwareports") ?? "").Split('\n'))
        {
            if (line.StartsWith("Hardware Port: ", StringComparison.Ordinal)) port = line[15..].Trim();
            else if (line.StartsWith("Device: ", StringComparison.Ordinal) && port is not null && !port.Contains("Bridge", StringComparison.Ordinal)) ports[line[8..].Trim()] = port;
        }
        return ports;
    }
}
