using NetOdometer.Core;

namespace NetOdometer.Shared;

/// <summary>Something the reader has to allow before the app can count.</summary>
/// <param name="Open">Takes them to the right settings page, or null when the device has none.</param>
public sealed record AccessRequest(string Title, string Text, string? Button, Action? Open);

/// <summary>What differs between the systems the shared dashboard runs on.</summary>
public class PlatformServices
{
    /// <summary>Lays the dashboard out for viewing from a sofa and for a remote with arrow keys.</summary>
    public virtual bool IsTv => false;

    /// <summary>What the figures cover on this system, shown in Settings.</summary>
    public virtual string About => "";

    public virtual bool CanStartAtLogin => false;
    public virtual bool StartsAtLogin { get => false; set { } }

    /// <summary>Null where the app doesn't look for new versions, as with made-up data.</summary>
    public Updates? Updates { get; set; }

    /// <summary>A limit was set, so this is the moment to ask for permission to notify.</summary>
    public virtual void LimitSaved() { }

    /// <summary>Null when nothing is missing.</summary>
    public virtual AccessRequest? GetAccessRequest() => null;
}
