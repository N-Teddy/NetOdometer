using System.Globalization;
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
    private const string InstanceName = @"Local\" + Edition.Name;

    private Mutex? _instance;
    private EventWaitHandle? _showSignal, _quitSignal;
    private UsageStore? _store;
    private MainWindow? _window;
    private Forms.NotifyIcon? _tray;
    private string? _forcedTheme;
    private EventHandler? _clockChanged;
    private Action? _wordsChanged;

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
            // The setup and the uninstaller use this to close the app. See packaging/windows.iss.
            _quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Quit");
            ThreadPool.RegisterWaitForSingleObject(_quitSignal, (_, _) => Dispatcher.BeginInvoke(Quit), null, Timeout.Infinite, true);
        }

        ApplyTheme();
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;

        try { _store = new UsageStore(demo ? ":memory:" : DatabasePath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            MessageBox.Show($"{Edition.Name} can't open its history file:\n{DatabasePath}\n\n{error.Message}\n\nClose any program using the file, or rename it to start a new history.", Edition.Name);
            Shutdown();
            return;
        }
        // --language fr shows the app in a language other than the one chosen, without changing the choice.
        Words.Changed += KeepCulture;
        if (Option(e.Args, "--language") is { } language) Words.Use(language); else Words.Start(_store, WindowsInstaller.Language);

        IUsageSource source = demo ? new DemoUsageSource(TimeProvider.System) : new WindowsUsageSource();
        var model = new MainViewModel(source, _store, TimeProvider.System, new AppCatalog());
        // --update-feed and --update-now are for trying an update before it is released; --demo --update makes one up.
        // The development copy is never replaced by a release.
        var feed = Option(e.Args, "--update-feed");
        var updates = !demo ? Edition.IsDev && feed is null ? null : new Updates(_store, TimeProvider.System, new WindowsInstaller(Quit), feed is null ? null : new(feed))
            : e.Args.Contains("--update") ? DemoRelease.Offer(_store) : null;
        _window = new MainWindow(model, updates);
        MainWindow = _window;

        if (capture is not null)
        {
            await CaptureAsync(model, updates, capture, e.Args);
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
        if (!demo) await WindowsInstaller.CleanUpAsync();
        if (updates is null) return;
        await updates.StartAsync();
        if (e.Args.Contains("--update-now")) await updates.InstallAsync();
    }

    /// <summary>
    /// Makes the language's way of writing numbers and dates the thread's own. The dispatcher gives every piece of
    /// work the thread's own culture, and a change made inside async code is undone when that code first waits,
    /// so the change is made again here, from plain code the dispatcher runs before anything else.
    /// </summary>
    private void KeepCulture() => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Send, () =>
    {
        if (CultureInfo.DefaultThreadCurrentCulture is { } culture) CultureInfo.CurrentCulture = culture;
        if (CultureInfo.DefaultThreadCurrentUICulture is { } language) CultureInfo.CurrentUICulture = language;
    });

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    private static string DatabasePath =>
        Edition.DatabaseIn(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    private void CreateTray(MainViewModel model)
    {
        var menu = new Forms.ContextMenuStrip();
        var open = menu.Items.Add("", null, (_, _) => ShowWindow());
        var exit = menu.Items.Add("", null, (_, _) => Quit());
        using var stream = GetResourceStream(new Uri("Assets/NetOdometer.ico", UriKind.Relative)).Stream;
        var tray = _tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize),
            ContextMenuStrip = menu,
            Visible = true,
        };
        Traffic? today = null;
        void Label()
        {
            (open.Text, exit.Text) = (Words.Get("tray.open"), Words.Get("tray.exit"));
            tray.Text = today is { } used ? $"{Edition.Name}\n{Words.Format("tray.today", ByteText.Size(used.Total))}" : Edition.Name;
        }
        Label();
        Words.Changed += _wordsChanged = Label; // the menu and the tip follow the language chosen in Settings
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowWindow(); };
        tray.BalloonTipClicked += (_, _) => ShowWindow();
        model.TodayChanged += t => { today = t; Label(); };
        model.LimitReached += a => tray.ShowBalloonTip(10_000,
            a.Percent >= 100 ? Words.Format("alert.over", Words.Name(a.Network)) : Words.Format("alert.used", Words.Name(a.Network), Words.Percent(a.Percent)),
            Words.Format("alert.text", ByteText.Size(a.Used), ByteText.Size(a.Limit)), Forms.ToolTipIcon.Warning);
        _window!.HiddenToTray += () =>
        {
            if (_store!.GetSetting("told-about-tray") is not null) return;
            _store.SetSetting("told-about-tray", "yes");
            tray.ShowBalloonTip(8_000, Words.Get("tray.stillTitle"), Words.Get("tray.stillText"), Forms.ToolTipIcon.Info);
        };
    }

    /// <summary>Turns "start with Windows" on once, on first run. After that the user's choice stands. The development copy only starts when asked.</summary>
    private void RegisterStartup()
    {
        if (Edition.IsDev) return;
        try
        {
            var firstRun = _store!.GetSetting("startup-offered") is null;
            if (firstRun) _store.SetSetting("startup-offered", "yes");
            if (firstRun || StartupEntry.IsEnabled) StartupEntry.Set(true); // also corrects the path if the app was moved
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { } // a managed PC may forbid it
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
        Words.Changed -= _wordsChanged;
        Words.Changed -= KeepCulture;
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

    /// <summary>
    /// Saves a picture of the window and quits: --capture file.png [--size 1080x860] [--wait 6] [--language fr]
    /// [--period day] [--step -1] [--network "Home"] [--limit 100] [--apps] [--read 12] [--update [busy]]
    /// [--settings] [--limit-card [--limit-text abc]] [--tour 1] [--choose fr] [--scroll 300].
    /// </summary>
    private async Task CaptureAsync(MainViewModel model, Updates? updates, string file, string[] args)
    {
        var window = _window!;
        if (Option(args, "--size")?.Split('x') is [var w, var h]) { window.Width = double.Parse(w); window.Height = double.Parse(h); }
        window.ShowActivated = false;
        window.OffersTour = false;
        ShowWindow();
        await model.StartAsync();
        if (Option(args, "--network") is { } name && model.Choices.FirstOrDefault(c => c.Name == name) is { Key: not null } choice) model.SelectNetwork(choice.Key);
        if (Option(args, "--limit") is { } limit && ByteText.TryParseGB(limit, out var bytes)) await model.SetLimitAsync(bytes);
        if (Enum.TryParse<PeriodKind>(Option(args, "--period"), true, out var kind)) model.Kind = kind;
        if (int.TryParse(Option(args, "--step"), out var steps)) for (var i = 0; i < Math.Abs(steps); i++) model.Step(Math.Sign(steps));
        if (args.Contains("--apps")) model.ToggleAllApps();
        if (updates is not null)
        {
            await updates.StartAsync();
            if (Option(args, "--update") == "busy") _ = updates.InstallAsync();
        }
        if (Option(args, "--choose") is { } language) window.ChooseLanguage(language); // as the row in Settings does

        var wait = TimeSpan.FromSeconds(double.TryParse(Option(args, "--wait"), out var s) ? s : 6);
        await Task.Delay(wait - TimeSpan.FromSeconds(1) > TimeSpan.Zero ? wait - TimeSpan.FromSeconds(1) : TimeSpan.Zero);
        // What opens over the window goes up last, once the figures under it are in.
        if (int.TryParse(Option(args, "--read"), out var bar)) window.Chart.Read(bar);
        if (args.Contains("--settings")) window.OpenSettings();
        if (args.Contains("--limit-card")) window.OpenLimit(Option(args, "--limit-text"));
        if (int.TryParse(Option(args, "--tour"), out var stop)) window.StartTour(stop - 1);
        if (double.TryParse(Option(args, "--scroll"), out var down)) { window.MainScroll.ScrollToVerticalOffset(down); window.PageScroll.ScrollToVerticalOffset(down); }
        await Task.Delay(TimeSpan.FromSeconds(1));

        var root = window.Root;
        var image = new RenderTargetBitmap((int)(root.ActualWidth * 1.5), (int)(root.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
        image.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(file);
        png.Save(stream);
    }
}
