using System.Collections.Concurrent;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using NetOdometer.Core;
using Bitmap = Android.Graphics.Bitmap;

namespace NetOdometer.Droid;

/// <summary>Names and icons of installed apps.</summary>
internal sealed class AndroidAppCatalog(Context context) : IAppCatalog
{
    public const string Removed = "android:removed", Tethering = "android:tethering";
    private const int IconSize = 84;

    private readonly ConcurrentDictionary<string, AppIdentity?> _cache = new();

    // Names this app makes up are in its own language, so they are not kept: the language can change.
    public AppIdentity Find(string key, IReadOnlyList<string> ids) => ids[0] switch
    {
        Removed => new(Words.Get("app.removed"), null),
        Tethering => new(Words.Get("app.hotspot"), null),
        "System" => new(Words.Get("app.android"), null),
        var package => _cache.GetOrAdd(key, _ => FromPackage(package)) ?? new(AppNames.Fallback(package), null),
    };

    private AppIdentity? FromPackage(string package)
    {
        try
        {
            var manager = context.PackageManager!;
            var info = manager.GetApplicationInfo(package, (PackageInfoFlags)0)!;
            var name = manager.GetApplicationLabel(info);
            using var drawable = manager.GetApplicationIcon(info);
            using var bitmap = Bitmap.CreateBitmap(IconSize, IconSize, Bitmap.Config.Argb8888!)!;
            using var canvas = new Canvas(bitmap);
            drawable.SetBounds(0, 0, IconSize, IconSize);
            drawable.Draw(canvas);
            using var png = new MemoryStream();
            bitmap.Compress(Bitmap.CompressFormat.Png!, 100, png);
            png.Position = 0;
            return new(string.IsNullOrWhiteSpace(name) ? AppNames.Fallback(package) : name, new Avalonia.Media.Imaging.Bitmap(png));
        }
        catch (Exception e) when (e is PackageManager.NameNotFoundException or Java.Lang.RuntimeException) { return null; }
    }
}
