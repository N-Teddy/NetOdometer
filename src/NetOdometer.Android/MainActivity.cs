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

[Activity(Name = "io.github.n_teddy.netodometer.MainActivity", Label = "NetOdometer", Theme = "@style/AppTheme", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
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
    private bool _hadAccess;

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
            _hadAccess = UsageAccess.IsAllowed(global::Android.App.Application.Context);
            _model = new(services.Source, services.Store, TimeProvider.System, new AndroidAppCatalog(global::Android.App.Application.Context));
            _model.LimitReached += services.Notify;
            _ = _model.StartAsync();
#if EMULATOR
            var updates = platform.Updates = new Updates(services.Store, TimeProvider.System, new AndroidInstaller(global::Android.App.Application.Context), new("http://10.0.2.2:8000/latest.json"));
            var now = MainActivity.Current?.Intent?.GetBooleanExtra("update-now", false) == true;
            updates.StartAsync().ContinueWith(_ => now ? updates.InstallAsync() : Task.CompletedTask, TaskScheduler.FromCurrentSynchronizationContext());
#else
            platform.Updates = new Updates(services.Store, TimeProvider.System, new AndroidInstaller(global::Android.App.Application.Context));
            _ = platform.Updates.StartAsync();
#endif
            _model.SetVisible(true);
        }
        _view = new(_model, platform);
        _view.Loaded += (_, _) => StyleSystemBars();
        _view.ActualThemeVariantChanged += (_, _) => StyleSystemBars();
        return _view;
    }

    internal void OnShown()
    {
        if (_model is null) return;
        _view?.RefreshAccess();
        _model.SetVisible(true);
        var access = UsageAccess.IsAllowed(global::Android.App.Application.Context);
        // Access was just switched on, so Android's whole history is readable now.
        if (access && !_hadAccess) _ = _model.ReimportAsync();
        _hadAccess = access;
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
        // The page's own colour, so the buttons stay readable. Before Android 8 they are always white and need the dark panel.
        window.SetNavigationBarColor(global::Android.Graphics.Color.ParseColor(!OperatingSystem.IsAndroidVersionAtLeast(26) ? "#12343B" : light ? "#F2F6F6" : "#0F1D21"));
#pragma warning restore CA1422
        if (OperatingSystem.IsAndroidVersionAtLeast(29)) window.NavigationBarContrastEnforced = false;
    }, DispatcherPriority.Background);

    internal void OnHidden() => _model?.SetVisible(false);
}

internal sealed class AndroidPlatform(Context context) : PlatformServices
{
    public override bool IsTv { get; } =
        ((UiModeManager)context.GetSystemService(Context.UiModeService)!).CurrentModeType == UiMode.TypeTelevision
        || context.PackageManager!.HasSystemFeature(PackageManager.FeatureLeanback);

    public override string About => (IsTv ? "Figures cover this TV only" : "Figures cover this device only")
        + ", for everything it sent and received. Android doesn't tell apps the names of Wi-Fi networks without your location, so all Wi-Fi is counted together.";

    public override AccessRequest? GetAccessRequest()
    {
        if (UsageAccess.IsAllowed(context)) return null;
        var text = "Android already keeps records of past usage and of each app, but only shows them to apps you allow. In the next screen, choose NetOdometer and turn it on. Until then it counts from now, without apps.";
        if (IsTv) text += $"\n\nIf your TV has no such screen, connect a computer with adb and run:\nadb shell appops set {context.PackageName} GET_USAGE_STATS allow";
        return new("Allow usage access", text, "Open settings", () =>
        {
            if (!UsageAccess.OpenSettings(MainActivity.Current ?? context))
                global::Android.Widget.Toast.MakeText(context, "This device has no usage access screen.", global::Android.Widget.ToastLength.Long)!.Show();
        });
    }

    public override void LimitSaved()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33) && context.CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted)
            MainActivity.Current?.RequestPermissions([Manifest.Permission.PostNotifications], 1);
    }
}
