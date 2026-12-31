using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NetOdometer.Core;
using Windows.Management.Deployment;

namespace NetOdometer;

internal sealed record AppIdentity(string Name, ImageSource? Icon);

/// <summary>Finds the real name and icon of a program from the identifier Windows recorded. Call off the UI thread.</summary>
internal sealed class AppCatalog
{
    private readonly ConcurrentDictionary<string, AppIdentity> _cache = new();
    private readonly Lazy<List<(string Device, string Drive)>> _drives = new(ReadDrives);

    /// <param name="ids">Identifiers of one program, busiest first; old versions may no longer exist.</param>
    public AppIdentity Find(string key, IReadOnlyList<string> ids) => _cache.GetOrAdd(key, _ =>
        AppNames.KindOf(ids[0]) switch
        {
            AppIdKind.Executable => ids.Select(FromExecutable).FirstOrDefault(a => a is not null),
            AppIdKind.Package => FromPackage(ids[0]),
            _ => null,
        } ?? new AppIdentity(AppNames.Fallback(ids[0]), null));

    private AppIdentity? FromExecutable(string id)
    {
        try
        {
            if (ToPath(id) is not { } path || !File.Exists(path)) return null;
            var description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            var name = string.IsNullOrEmpty(description) || description.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? AppNames.Fallback(id) : description;
            ImageSource? image = null;
            using (var icon = System.Drawing.Icon.ExtractIcon(path, 0, 32))
                if (icon is not null)
                {
                    image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    image.Freeze();
                }
            return new(name, image);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ExternalException or ArgumentException) { return null; }
    }

    private static AppIdentity? FromPackage(string familyName)
    {
        try
        {
            var package = new PackageManager().FindPackagesForUser("", familyName).FirstOrDefault();
            if (package is null || string.IsNullOrWhiteSpace(package.DisplayName)) return null;
            ImageSource? image = null;
            if (package.Logo is { IsFile: true } logo && File.Exists(logo.LocalPath))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = 48;
                bitmap.UriSource = logo;
                bitmap.EndInit();
                bitmap.Freeze();
                image = bitmap;
            }
            return new(package.DisplayName, image);
        }
        // The package API reports a removed or half-installed app with assorted COM errors.
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or FileFormatException) { return null; }
    }

    private string? ToPath(string id)
    {
        foreach (var (device, drive) in _drives.Value)
            if (id.StartsWith(device + "\\", StringComparison.OrdinalIgnoreCase)) return drive + id[device.Length..];
        return Path.IsPathFullyQualified(id) ? id : null;
    }

    private static List<(string, string)> ReadDrives()
    {
        var list = new List<(string, string)>();
        foreach (var root in Environment.GetLogicalDrives())
        {
            var drive = root.TrimEnd('\\');
            var buffer = new StringBuilder(260);
            if (QueryDosDevice(drive, buffer, buffer.Capacity) != 0) list.Add((buffer.ToString(), drive));
        }
        return list;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint QueryDosDevice(string device, StringBuilder target, int size);
}
