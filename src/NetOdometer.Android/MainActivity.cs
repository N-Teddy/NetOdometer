using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Avalonia;
using Avalonia.Android;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Threading;
using NetOdometer.Core;
using NetOdometer.Shared;

namespace NetOdometer.Droid;

#if EMULATOR // lets the checks read the history file
[Application(Debuggable = true, UsesCleartextTraffic = true)]
#else
[Application]
#endif
public class AndroidApp : AvaloniaAndroidApplication<DashboardApp>
{
    protected AndroidApp(nint handle, JniHandleOwnership transfer) : base(handle, transfer) { }
}

[Activity(Name = "io.github.n_teddy.netodometer.MainActivity", Label = Edition.Name, Theme = "@style/AppTheme", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.UiMode | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.Density)]
[IntentFilter([Intent.ActionMain], Categories = [Intent.CategoryLeanbackLauncher])]
public class MainActivity : AvaloniaMainActivity
{
    internal static MainActivity? Current { get; private set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        Current = this;
        base.OnCreate(savedInstanceState);
        CheckJob.Schedule(this);
    }

    protected override void OnResume()
    {
        base.OnResume();
        DashboardApp.Instance?.OnShown();
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus) DashboardApp.StyleSystemBars();
    }

    protected override void OnPause()
    {
        DashboardApp.Instance?.OnHidden();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        if (Current == this) Current = null;
        base.OnDestroy();
    }
}

public sealed class DashboardApp : SharedApp
{
    private MainViewModel? _model;
    private DashboardView? _view;
    private (bool Usage, bool Mobile) _access;

    internal static DashboardApp? Instance { get; private set; }

    public override void OnFrameworkInitializationCompleted()
    {
        Instance = this;
        var platform = new AndroidPlatform(global::Android.App.Application.Context);
        // A dark picture is easier on the eyes in a living room.
        if (platform.IsTv) RequestedThemeVariant = ThemeVariant.Dark;
        if (ApplicationLifetime is IActivityApplicationLifetime activity) activity.MainViewFactory = () => CreateView(platform);
        base.OnFrameworkInitializationCompleted();
    }

    private DashboardView CreateView(AndroidPlatform platform)
    {
        if (_model is null)
        {
            var services = Services.Current;
            _access = Access();
            _model = new(services.Source, services.Store, TimeProvider.System, new AndroidAppCatalog(global::Android.App.Application.Context));
            _model.LimitReached += services.Notify;
            _ = _model.StartAsync();
#if EMULATOR
            var updates = platform.Updates = new Updates(services.Store, TimeProvider.System, new AndroidInstaller(global::Android.App.Application.Context), new("http://10.0.2.2:8000/latest.json"));
            var now = MainActivity.Current?.Intent?.GetBooleanExtra("update-now", false) == true;
            updates.StartAsync().ContinueWith(_ => now ? updates.InstallAsync() : Task.CompletedTask, TaskScheduler.FromCurrentSynchronizationContext());
#else
            if (!Edition.IsDev) // a release is another app to Android, so it could not replace this one
            {
                platform.Updates = new Updates(services.Store, TimeProvider.System, new AndroidInstaller(global::Android.App.Application.Context));
                _ = platform.Updates.StartAsync();
            }
#endif
            _model.SetVisible(true);
        }
        _view = new(_model, platform);
        _view.Loaded += (_, _) => { StyleSystemBars(); AskForSim(); };
        _view.ActualThemeVariantChanged += (_, _) => StyleSystemBars();
        return _view;
    }

    internal void OnShown()
    {
        if (_model is null) return;
        _view?.RefreshAccess();
        _model.SetVisible(true);
        var access = Access();
        // Access was just switched on, so Android's whole history is readable now.
        if ((access.Usage && !_access.Usage) || (access.Mobile && !_access.Mobile)) _ = _model.ReimportAsync();
        _access = access;
        AskForSim();
    }

    /// <summary>What can be read of Android's own records: anything at all, and mobile data.</summary>
    private static (bool Usage, bool Mobile) Access()
    {
        var context = global::Android.App.Application.Context;
        var usage = UsageAccess.IsAllowed(context);
        return (usage, usage && SimAccess.CanReadMobile(context));
    }

    /// <summary>Comes after usage access, without which it would be of no use.</summary>
    private void AskForSim()
    {
        if (_access.Usage && MainActivity.Current is { } activity) SimAccess.AskOnce(activity, Services.Current.Store);
    }

    /// <summary>The top of the dashboard is dark in both themes, so the clock and battery must be light.</summary>
    internal static void StyleSystemBars() => Dispatcher.UIThread.Post(() => // after Avalonia has set them to suit the theme
    {
        if (MainActivity.Current?.Window is not { DecorView: { } decor } window) return;
        window.ClearFlags(WindowManagerFlags.TranslucentStatus | WindowManagerFlags.TranslucentNavigation); // these add grey strips
        window.AddFlags(WindowManagerFlags.DrawsSystemBarBackgrounds);
        var light = Instance?.ActualThemeVariant == ThemeVariant.Light;
        if (AndroidX.Core.View.WindowCompat.GetInsetsController(window, decor) is { } bars) (bars.AppearanceLightStatusBars, bars.AppearanceLightNavigationBars) = (false, light);
#pragma warning disable CA1422 // from Android 15 the bars are always see-through, and these do nothing
        window.SetStatusBarColor(global::Android.Graphics.Color.Transparent);
        // The colour of the bar of buttons that sits against it, so the system's own stay readable. Before Android 8 they are always white and need the dark panel.
        window.SetNavigationBarColor(global::Android.Graphics.Color.ParseColor(!OperatingSystem.IsAndroidVersionAtLeast(26) ? "#12343B" : light ? "#FFFFFF" : "#14282E"));
#pragma warning restore CA1422
        if (OperatingSystem.IsAndroidVersionAtLeast(29)) window.NavigationBarContrastEnforced = false;
    }, DispatcherPriority.Background);

    internal void OnHidden() => _model?.SetVisible(false);
}

internal sealed class AndroidPlatform(Context context) : PlatformServices
{
    public override DeviceKind Device { get; } =
        ((UiModeManager)context.GetSystemService(Context.UiModeService)!).CurrentModeType == UiMode.TypeTelevision
        || context.PackageManager!.HasSystemFeature(PackageManager.FeatureLeanback) ? DeviceKind.Tv : DeviceKind.Phone;

    public override bool? HasUsageAccess => UsageAccess.IsAllowed(context);

    public override bool OpenUsageAccess() => UsageAccess.OpenSettings(MainActivity.Current ?? context);

    /// <summary>For TVs that have no usage access screen.</summary>
    public override string? AccessCommand => $"adb shell appops set {context.PackageName} GET_USAGE_STATS allow";

    public override void LimitSaved()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33) && context.CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted)
            MainActivity.Current?.RequestPermissions([Manifest.Permission.PostNotifications], 1);
    }
}
