using Android.App;
using Android.Content;
using Android.Provider;

namespace NetOdometer.Droid;

/// <summary>Android's "Usage access" switch, which only the user can turn on.</summary>
internal static class UsageAccess
{
    public static bool IsAllowed(Context context)
    {
        var ops = (AppOpsManager)context.GetSystemService(Context.AppOpsService)!;
#pragma warning disable CA1422 // marked obsolete from Android 10 to 15, but it works on every version and is the advised call again
        var mode = ops.CheckOpNoThrow(AppOpsManager.OpstrGetUsageStats!, context.ApplicationInfo!.Uid, context.PackageName!);
#pragma warning restore CA1422
        return mode == AppOpsManagerMode.Allowed;
    }

    /// <summary>Opens the switch. False if this device has no such page, as on some TVs.</summary>
    public static bool OpenSettings(Context context)
    {
        foreach (var direct in new[] { true, false })
        {
            try
            {
                var intent = new Intent(Settings.ActionUsageAccessSettings).AddFlags(ActivityFlags.NewTask);
                // Newer versions can jump straight to this app; older ones only know the list.
                if (direct) intent.SetData(global::Android.Net.Uri.FromParts("package", context.PackageName, null));
                context.StartActivity(intent);
                return true;
            }
            catch (Exception e) when (e is ActivityNotFoundException or Java.Lang.SecurityException) { }
        }
        return false;
    }
}
