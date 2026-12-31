using System.Globalization;

namespace NetOdometer.Core;

public enum AppIdKind { Unidentified, System, Executable, Package }

/// <summary>Makes sense of the raw program identifiers Windows records.</summary>
public static class AppNames
{
    public static AppIdKind KindOf(string id) =>
        id.Length == 0 ? AppIdKind.Unidentified
        : id.StartsWith(@"\device\", StringComparison.OrdinalIgnoreCase) || id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? AppIdKind.Executable
        : id.Equals("System", StringComparison.OrdinalIgnoreCase) || id.StartsWith(@"System\", StringComparison.OrdinalIgnoreCase) ? AppIdKind.System
        : AppIdKind.Package;

    /// <summary>
    /// Identifiers with the same key are one program. Programs that update themselves move to a new
    /// folder each time, so an executable is known by its file name alone.
    /// </summary>
    public static string GroupKey(string id) => KindOf(id) switch
    {
        AppIdKind.Unidentified => "",
        AppIdKind.System => "system",
        AppIdKind.Executable => FileName(id).ToLowerInvariant(),
        _ => id.ToLowerInvariant(),
    };

    /// <summary>A readable name worked out from the identifier alone, for when the program can't be looked up.</summary>
    public static string Fallback(string id)
    {
        switch (KindOf(id))
        {
            case AppIdKind.Unidentified: return Words.Get("app.unknown");
            case AppIdKind.System: return Words.Get("app.windows");
            case AppIdKind.Executable:
                var file = FileName(id);
                if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) file = file[..^4];
                return file.Length == 0 ? id : char.ToUpper(file[0], CultureInfo.InvariantCulture) + file[1..];
            default:
                // "Publisher.AppName_hash" becomes "AppName".
                var name = id.Split('_')[0];
                return name[(name.LastIndexOf('.') + 1)..];
        }
    }

    public static IReadOnlyList<(string Key, IReadOnlyList<string> Ids, Traffic Traffic)> Group(IEnumerable<AppUsage> apps) =>
        apps.GroupBy(a => GroupKey(a.AppId))
            .Select(g => (g.Key,
                (IReadOnlyList<string>)g.OrderByDescending(a => a.Traffic.Total).Select(a => a.AppId).ToList(),
                g.Aggregate(default(Traffic), (sum, a) => sum + a.Traffic)))
            .OrderByDescending(g => g.Item3.Total).ToList();

    private static string FileName(string id) => id[(id.LastIndexOf('\\') + 1)..];
}
