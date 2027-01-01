using System.IO.Pipes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using NetOdometer.Core;
using NetOdometer.Shared;

namespace NetOdometer.Desktop;

internal static class Program
{
    private const string PipeName = Edition.Id + "-show";

    public static string[] Args { get; private set; } = [];
    public static bool IsDemo => Args.Contains("--demo");
    public static string? Option(string name) => Array.IndexOf(Args, name) is >= 0 and var i && i + 1 < Args.Length ? Args[i + 1] : null;

    public static IUsageSource CreateSource(UsageStore store) =>
        IsDemo ? new DemoUsageSource(TimeProvider.System) : new CounterUsageSource(new DesktopProbe(), store, TimeProvider.System, "noPrograms");

    public static UsageStore OpenStore() => new(IsDemo ? ":memory:"
        : Edition.DatabaseIn(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create)));

    [STAThread]
    public static int Main(string[] args)
    {
        Args = args;
        if (OperatingSystem.IsWindows() && !IsDemo)
        {
            Console.Error.WriteLine("This version is for Linux and macOS. On Windows, use the NetOdometer app made for it, which can also read Windows' usage history.");
            return 1;
        }
        if (args.Contains("--version")) { Console.WriteLine(typeof(Updates).Assembly.GetName().Version!.ToString(3)); return 0; }
        if (args.Contains("--status")) return PrintStatus();
        AppFiles.WaitForOld(args);
        if (IsDemo) return Start();

        // One copy per user. A second launch asks the first to show itself.
        using var single = new Mutex(true, Edition.Id + "-" + Environment.UserName, out var first);
        if (!first)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", PipeName + Environment.UserName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
                pipe.Connect(2000);
                pipe.WriteByte(1);
            }
            catch (Exception e) when (e is TimeoutException or IOException) { Console.Error.WriteLine(Edition.Name + " is already running."); }
            return 0;
        }
        _ = ListenAsync();
        return Start();
    }

    private static int Start() => AppBuilder.Configure<DesktopApp>().UsePlatformDetect().LogToTrace().StartWithClassicDesktopLifetime(Args, ShutdownMode.OnExplicitShutdown);

    private static async Task ListenAsync()
    {
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(PipeName + Environment.UserName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                Dispatcher.UIThread.Post(() => (Application.Current as DesktopApp)?.ShowWindow());
            }
            catch (IOException) { await Task.Delay(1000); }
        }
    }

    /// <summary>Records once and prints this month's figures, for scripts and checks.</summary>
    private static int PrintStatus()
    {
        using var store = OpenStore();
        new UsageSync(CreateSource(store), store, TimeProvider.System).RunAsync().GetAwaiter().GetResult();
        var clock = TimeProvider.System;
        var month = Period.Containing(PeriodKind.Month, clock.Today());
        foreach (var (network, t) in store.GetNetworkTotals(clock.LocalMidnightUtc(month.Start), clock.LocalMidnightUtc(month.End)))
            Console.WriteLine($"{network.Name}\t{t.Received}\t{t.Sent}");
        return 0;
    }
}

internal sealed class DesktopApp : SharedApp
{
    private MainWindow? _window;

    public void ShowWindow()
    {
        if (_window is null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    public override async void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        RequestedThemeVariant = Program.Option("--theme") switch { "dark" => ThemeVariant.Dark, "light" => ThemeVariant.Light, _ => ThemeVariant.Default };

        UsageStore store;
        try { store = Program.OpenStore(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            Console.Error.WriteLine($"{Edition.Name} can't open its history file. {e.Message}");
            desktop.Shutdown(1);
            return;
        }
        // --language fr shows the app in a language other than the one chosen, without changing the choice.
        if (Program.Option("--language") is { } language) Words.Use(language); else Words.Start(store);
        var services = new DesktopServices();
        var model = new MainViewModel(Program.CreateSource(store), store, TimeProvider.System);
        // --update-feed and --update-now are for trying an update before it is released. The development copy is never replaced by a release.
        var updates = Program.IsDemo || (Edition.IsDev && Program.Option("--update-feed") is null) ? null : services.Updates = new Updates(store, TimeProvider.System, new DesktopInstaller(Quit), Program.Option("--update-feed") is { } feed ? new(feed) : null);
        _window = new MainWindow(model, services);
        void Quit() { _window!.IsExiting = true; desktop.Shutdown(); }
        // No desktop.MainWindow: that would show it even when starting quietly at login.

        var icon = new WindowIcon(AssetLoader.Open(new("avares://NetOdometer.Shared/Assets/NetOdometer.ico")));
        _window.Icon = icon;
        var (open, exit) = (new NativeMenuItem(), new NativeMenuItem());
        open.Click += (_, _) => ShowWindow();
        exit.Click += (_, _) => Quit();
        var tray = new TrayIcon { Icon = icon, Menu = [open, exit], IsVisible = true };
        tray.Clicked += (_, _) => ShowWindow();
        Traffic? today = null;
        void Label()
        {
            (open.Header, exit.Header) = (Words.Get("tray.open"), Words.Get("tray.exit"));
            tray.ToolTipText = today is { } used ? $"{Edition.Name}. {Words.Format("tray.today", ByteText.Size(used.Total))}" : Edition.Name;
        }
        Label();
        Words.Changed += Label; // the menu and the tip follow the language chosen in Settings
        TrayIcon.SetIcons(this, [tray]);
        desktop.ShutdownRequested += (_, _) => _window.IsExiting = true;
        desktop.Exit += (_, _) => store.Dispose();

        model.TodayChanged += t => { today = t; Label(); };
        model.LimitReached += a =>
        {
            var title = a.Percent >= 100 ? Words.Format("alert.over", Words.Name(a.Network)) : Words.Format("alert.used", Words.Name(a.Network), Words.Percent(a.Percent));
            var text = Words.Format("alert.text", ByteText.Size(a.Used), ByteText.Size(a.Limit));
            Task.Run(() => DesktopServices.Notify(title, text));
        };

        // Counting only works while the app runs, so start at login unless the user turns that off.
        if (!Program.IsDemo && !Edition.IsDev)
        {
            try
            {
                var firstRun = store.GetSetting("startup-offered") is null;
                if (firstRun) store.SetSetting("startup-offered", "yes");
                if (firstRun || services.StartsAtLogin) services.StartsAtLogin = true; // also corrects the path if the app was moved
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        if (!Program.Args.Contains("--tray")) ShowWindow();
        await model.StartAsync();
        if (updates is not null)
        {
            await updates.StartAsync();
            if (Program.Args.Contains("--update-now")) await updates.InstallAsync();
        }

        if (Program.Option("--capture") is { } file)
        {
            await Task.Delay(8000);
            using (var image = new RenderTargetBitmap(new PixelSize((int)_window.Bounds.Width, (int)_window.Bounds.Height)))
            {
                image.Render(_window);
                image.Save(file, new PngBitmapEncoderOptions());
            }
            Quit();
        }
    }
}

internal sealed class MainWindow : Window
{
    private readonly MainViewModel _model;

    public MainWindow(MainViewModel model, PlatformServices services)
    {
        _model = model;
        (Title, Width, Height, MinWidth, MinHeight) = (Edition.Name, 1080, 860, 380, 480);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = new DashboardView(model, services);
    }

    public bool IsExiting { get; set; }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty || change.Property == WindowStateProperty) _model?.SetVisible(IsVisible && WindowState != WindowState.Minimized);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        // Closing the window keeps the app counting; Exit is in the tray menu.
        if (IsExiting || e.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown) return;
        e.Cancel = true;
        Hide();
    }
}
