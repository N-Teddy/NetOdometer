using NetOdometer.Core;

namespace NetOdometer.Shared;

/// <summary>What differs between the systems the shared dashboard runs on.</summary>
public class PlatformServices
{
    /// <summary>A TV is laid out for viewing from a sofa and for a remote with arrow keys.</summary>
    public virtual DeviceKind Device => DeviceKind.Computer;
    public bool IsTv => Device == DeviceKind.Tv;

    /// <summary>What the figures mean on this system, a sentence each, for Settings.</summary>
    public virtual IReadOnlyList<string> Facts() =>
    [
        .. Device == DeviceKind.Computer
            ? new[] { Words.Get("factDesk"), Words.Get("factRunning") }
            : [Words.Format("factDevice", Words.Device(Device)), Words.Get("factWifi")],
        Words.Get("factGb"), Words.Format("factHistory", Words.Device(Device)),
    ];

    public virtual bool CanStartAtLogin => false;
    public virtual bool StartsAtLogin { get => false; set { } }

    /// <summary>Null where the app doesn't look for new versions, as with made-up data.</summary>
    public Updates? Updates { get; set; }

    /// <summary>A limit was set, so this is the moment to ask for permission to notify.</summary>
    public virtual void LimitSaved() { }

    /// <summary>
    /// Whether the system lets the app read its usage records: past usage, and which apps used the data.
    /// Null where nothing has to be allowed.
    /// </summary>
    public virtual bool? HasUsageAccess => null;

    /// <summary>Takes the reader to the system's page for it. False if this device has no such page.</summary>
    public virtual bool OpenUsageAccess() => false;

    /// <summary>A command that allows it from a computer, for TVs without the page. Null where that makes no sense.</summary>
    public virtual string? AccessCommand => null;
}
