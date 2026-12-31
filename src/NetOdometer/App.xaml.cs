using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using NetOdometer.Core;
using Forms = System.Windows.Forms;

namespace NetOdometer;

public partial class App : Application
{
    private const string InstanceName = @"Local\NetOdometer";

    private Mutex? _instance;
    private EventWaitHandle? _showSignal;
    private UsageStore? _store;
    private MainWindow? _window;
    private Forms.NotifyIcon? _tray;
    private string? _forcedTheme;
    private EventHandler? _clockChanged;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var demo = e.Args.Contains("--demo");
        _forcedTheme = Option(e.Args, "--theme");
        var capture = Option(e.Args, "--capture");

        AppFiles.WaitForOld(e.Args);
        if (!demo)
        {
            _instance = new Mutex(true, InstanceName, out var first);
            _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show");
            if (!first)
            {
                AllowSetForegroundWindow(-1); // only this new process may hand over the foreground
                _showSignal.Set(); // ask the running copy to show itself
                Shutdown();
                return;
            }
            ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) => Dispatcher.BeginInvoke(ShowWindow), null, Timeout.Infinite, false);
        }

        ApplyTheme();
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;

        try { _store = new UsageStore(demo ? ":memory:" : DatabasePath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            MessageBox.Show($"NetOdometer can't open its history file:\n{DatabasePath}\n\n{error.Message}\n\nClose any program using the file, or rename it to start a new history.", "NetOdometer");
            Shutdown();
            return;
        }
        IUsageSource source = demo ? new DemoUsageSource(TimeProvider.System) : new WindowsUsageSource();
        var model = new MainViewModel(source, _store, TimeProvider.System, new AppCatalog());
        // --update-feed and --update-now are for trying an update before it is released.
        var updates = demo ? null : new Updates(_store, TimeProvider.System, new WindowsInstaller(Quit), Option(e.Args, "--update-feed") is { } feed ? new(feed) : null);
        _window = new MainWindow(model, updates);
        MainWindow = _window;

        if (capture is not null)
        {
            await CaptureAsync(model, capture, e.Args);
            Quit();
            return;
        }

        CreateTray(model);
        _clockChanged = (_, _) => Dispatcher.BeginInvoke(async () =>
        {
            TimeZoneInfo.ClearCachedData(); // .NET otherwise keeps the old time zone until restart
            await model.OnClockChangedAsync();
        });
        SystemEvents.TimeChanged += _clockChanged;
        if (!demo) RegisterStartup();
        if (!e.Args.Contains("--tray")) ShowWindow();
        await model.StartAsync();
        if (updates is null) return;
        await Task.Run(WindowsInstaller.CleanUp);
        await updates.StartAsync();
        if (e.Args.Contains("--update-now")) await updates.InstallAsync();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    private static string DatabasePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetOdometer", "usage.db");

    private void CreateTray(MainViewModel model)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open NetOdometer", null, (_, _) => ShowWindow());
        menu.Items.Add("Exit", null, (_, _) => Quit());
        using var stream = GetResourceStream(new Uri("Assets/NetOdometer.ico", UriKind.Relative)).Stream;
        _tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize),
            Text = "NetOdometer",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowWindow(); };
        _tray.BalloonTipClicked += (_, _) => ShowWindow();
        model.TodayChanged += t => _tray.Text = $"NetOdometer\nToday: {ByteText.Size(t.Total)}";
        model.LimitReached += a => _tray.ShowBalloonTip(10_000,
            a.Percent >= 100 ? $"{a.Network.Name} is over its limit" : $"{a.Network.Name} has used {a.Percent}% of its limit",
            $"{ByteText.Size(a.Used)} used this month. The limit is {ByteText.Size(a.Limit)}.", Forms.ToolTipIcon.Warning);
        _window!.HiddenToTray += () =>
        {
            if (_store!.GetSetting("told-about-tray") is not null) return;
            _store.SetSetting("told-about-tray", "yes");
            _tray.ShowBalloonTip(8_000, "NetOdometer is still counting", "Open it or exit from its icon near the clock.", Forms.ToolTipIcon.Info);
        };
    }

    /// <summary>Turns "start with Windows" on once, on first run. After that the user's choice stands.</summary>
    private void RegisterStartup()
    {
#if !DEBUG
        try
        {
            var firstRun = _store!.GetSetting("startup-offered") is null;
            if (firstRun) _store.SetSetting("startup-offered", "yes");
            if (firstRun || StartupEntry.IsEnabled) StartupEntry.Set(true); // also corrects the path if the app was moved
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { } // a managed PC may forbid it
#endif
    }

    private void ShowWindow()
    {
        if (_window is null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void Quit()
    {
        if (_window is not null) { _window.IsExiting = true; _window.Close(); }
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        if (_window is not null) _window.IsExiting = true;
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        SystemEvents.TimeChanged -= _clockChanged;
        _tray?.Dispose();
        _store?.Dispose();
        base.OnExit(e);
    }

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => Dispatcher.BeginInvoke(ApplyTheme);

    private void ApplyTheme()
    {
        var light = _forcedTheme is { } forced ? forced != "dark"
            : Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is not 0;
        var source = new Uri(light ? "Themes/Light.xaml" : "Themes/Dark.xaml", UriKind.Relative);
        if (Resources.MergedDictionaries[0].Source != source) Resources.MergedDictionaries[0] = new ResourceDictionary { Source = source };
    }

    private static string? Option(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>Saves a picture of the window and quits: --capture file.png [--period day] [--network "Home"] [--limit 100] [--size 1080x860].</summary>
    private async Task CaptureAsync(MainViewModel model, string file, string[] args)
    {
        if (Option(args, "--size")?.Split('x') is [var w, var h]) { _window!.Width = double.Parse(w); _window.Height = double.Parse(h); }
        _window!.ShowActivated = false;
        ShowWindow();
        await model.StartAsync();
        if (Option(args, "--network") is { } name && model.Choices.FirstOrDefault(c => c.Name == name) is { Key: not null } choice) model.SelectNetwork(choice.Key);
        if (Option(args, "--limit") is { } limit && ByteText.TryParseGB(limit, out var bytes)) await model.SetLimitAsync(bytes);
        if (Enum.TryParse<PeriodKind>(Option(args, "--period"), true, out var kind)) model.Kind = kind;
        await Task.Delay(TimeSpan.FromSeconds(double.TryParse(Option(args, "--wait"), out var s) ? s : 6));
        var root = _window.Root;
        var image = new RenderTargetBitmap((int)(root.ActualWidth * 1.5), (int)(root.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
        image.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(file);
        png.Save(stream);
    }
}
