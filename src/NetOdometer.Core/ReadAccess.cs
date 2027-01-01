namespace NetOdometer.Core;

/// <summary>
/// Remembers which of the device's own records could be read last time. Access can be given while the app is closed,
/// and only then is there a whole history to fetch that the last sync knew nothing of.
/// </summary>
public static class ReadAccess
{
    private const string Setting = "could-read";

    /// <summary>True if more can be read than last time. The next sync then reads everything again.</summary>
    public static bool Gained(UsageStore store, bool usage, bool mobile)
    {
        string[] now = [.. usage ? ["usage"] : Array.Empty<string>(), .. mobile ? ["mobile"] : Array.Empty<string>()];
        var before = store.GetSetting(Setting)?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (now.Order().SequenceEqual(before.Order())) return false;
        var gained = now.Except(before).Any();
        if (gained) store.ForgetSyncTimes();
        store.SetSetting(Setting, string.Join(' ', now));
        return gained;
    }
}
