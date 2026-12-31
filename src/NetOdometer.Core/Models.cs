namespace NetOdometer.Core;

public enum NetworkKind { WiFi, Ethernet, Mobile }

/// <summary>A network this PC has used. <see cref="Key"/> is stable across sessions.</summary>
public sealed record Network(string Key, string Name, NetworkKind Kind);

public readonly record struct Traffic(long Received, long Sent)
{
    public long Total => Received + Sent;
    public static Traffic operator +(Traffic a, Traffic b) => new(a.Received + b.Received, a.Sent + b.Sent);
}

/// <summary>Traffic in the hour starting at <paramref name="HourUtc"/>.</summary>
public sealed record HourUsage(DateTime HourUtc, Traffic Traffic);

/// <summary>Traffic by one program. <paramref name="AppId"/> is the raw identifier Windows records.</summary>
public sealed record AppUsage(string AppId, Traffic Traffic);

public sealed record NetworkUsageTotal(Network Network, Traffic Traffic);
