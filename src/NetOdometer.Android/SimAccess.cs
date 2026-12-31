using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Telephony;
using NetOdometer.Core;

namespace NetOdometer.Droid;

/// <summary>
/// Android 7 and 8 only give out mobile data records to apps that name the SIM they belong to, and an app needs the
/// phone permission to know that name. Later versions give the records of every SIM without it.
/// </summary>
internal static class SimAccess
{
    private const string Asked = "sim-asked";
    private static bool _asking;

    public static bool IsNeeded { get; } = !OperatingSystem.IsAndroidVersionAtLeast(28);

    private static bool IsAllowed(Context context) => context.CheckSelfPermission(Manifest.Permission.ReadPhoneState) == Permission.Granted;

    /// <summary>Whether Android's own records of mobile data can be read, once usage access is on too.</summary>
    public static bool CanReadMobile(Context context) => !IsNeeded || Subscribers(context).Count > 0;

    /// <summary>The names to ask for mobile data records with. Null stands for every SIM.</summary>
    public static IReadOnlyList<string?> Subscribers(Context context)
    {
        if (!IsNeeded) return [null];
        if (!IsAllowed(context) || context.GetSystemService(Context.TelephonyService) is not TelephonyManager phone) return [];
        var sims = (context.GetSystemService(Context.TelephonySubscriptionService) as SubscriptionManager)?.ActiveSubscriptionInfoList;
#pragma warning disable CA1422 // only withheld from Android 10 on, where it isn't asked for
        var names = sims is { Count: > 0 } ? sims.Select(s => phone.CreateForSubscriptionId(s.SubscriptionId)?.SubscriberId) : [phone.SubscriberId];
#pragma warning restore CA1422
        return names.Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
    }

    /// <summary>Explains Android's question, which only speaks of phone calls, and then has Android ask it. Once.</summary>
    public static void AskOnce(Activity activity, UsageStore store)
    {
        if (!IsNeeded || _asking || IsAllowed(activity) || !activity.PackageManager!.HasSystemFeature(PackageManager.FeatureTelephony) || store.GetSetting(Asked) is not null) return;
        _asking = true;
        using var dialog = new AlertDialog.Builder(activity);
        dialog.SetTitle(Words.Get("sim.title"))!
            .SetMessage(Words.Get("sim.text"))!
            .SetPositiveButton(Words.Get("sim.go"), (_, _) => { Answered(); activity.RequestPermissions([Manifest.Permission.ReadPhoneState], 2); })!
            .SetNegativeButton(Words.Get("notNow"), (_, _) => Answered())!
            .SetCancelable(false)!
            .Show();

        void Answered()
        {
            _asking = false;
            store.SetSetting(Asked, "yes");
        }
    }
}
