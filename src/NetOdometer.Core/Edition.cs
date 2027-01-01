namespace NetOdometer.Core;

/// <summary>
/// Which copy of the app this is. Everything built from the code is the development copy, with a name, a history file
/// and a startup entry of its own, so that trying things never touches the released app on the same device.
/// Only builds made with -p:Official=true, as the downloads are, are the real one.
/// </summary>
public static class Edition
{
#if OFFICIAL
    public const string Name = "NetOdometer", Id = "netodometer";
#else
    public const string Name = "NetOdometer Dev", Id = "netodometer-dev";
#endif
    public static Version Version { get; } = Updates.ThreeParts(typeof(Edition).Assembly.GetName().Version!);

    public static bool IsDev => Id.EndsWith("-dev", StringComparison.Ordinal);

    /// <summary>Where the history is kept on a computer.</summary>
    public static string DatabaseIn(string folder) => Path.Combine(folder, Name, "usage.db");
}
