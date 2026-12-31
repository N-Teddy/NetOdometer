using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NetOdometer.Core;
using NetOdometer.Shared;
using NetOdometer.Shared.Controls;

namespace NetOdometer.UiTests;

/// <summary>Runs the real dashboard without a screen, at desktop, phone and TV sizes.</summary>
public class DashboardTests
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));

    public static class TestAppBuilder
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<SharedApp>().UseSkia().UseHeadless(new() { UseHeadlessDrawing = false });
    }

    private sealed class Tv : PlatformServices { public override bool IsTv => true; public override string About => "Figures cover this TV."; }
    private sealed class Locked : PlatformServices
    {
        public override AccessRequest? GetAccessRequest() => new("Let NetOdometer see your usage", "Android keeps the records, but only shows them to apps you allow. Choose NetOdometer in the next screen and turn it on.", "Open settings", () => { });
    }

    private sealed record Screen(Window Window, DashboardView View, MainViewModel Model)
    {
        public T Find<T>(string name) where T : Control => View.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
        public object? Focused => Window.FocusManager?.GetFocusedElement();

        public async Task SettleAsync(double seconds = 0.4)
        {
            // Real time has to pass for the background queries and the rolling drums.
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < until) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); await Task.Delay(15); }
        }

        public async Task PressAsync(Key key)
        {
            Window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
            Window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
            await SettleAsync(0.25);
        }

        public void Save(string name)
        {
            if (Environment.GetEnvironmentVariable("NETODOMETER_SHOTS") is not { Length: > 0 } folder) return;
            Directory.CreateDirectory(folder);
            Window.CaptureRenderedFrame()!.Save(Path.Combine(folder, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    private sealed class NoInstaller(string folder) : IUpdateInstaller
    {
        public string FileEnding => "-android.apk";
        public string DownloadFolder => folder;
        public bool CanInstall => true;
        public void OpenPage(Uri page) { }
        public Task<bool> InstallAsync(string file) => Task.FromResult(false);
    }

    private sealed class Feed : HttpMessageHandler
    {
        public int Downloads;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            if (request.RequestUri!.Host != "api.github.com") { Downloads++; throw new HttpRequestException("no route"); }
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent("""{"tag_name":"v9.9.9","assets":[{"name":"NetOdometer-9.9.9-android.apk","size":32000000,"digest":"sha256:00","browser_download_url":"https://github.com/N-Teddy/NetOdometer/releases/download/v9.9.9/a.apk"}]}""") });
        }
    }

    [Fact]
    public async Task An_update_can_be_started_with_only_a_remote()
    {
        var feed = new Feed();
        var platform = new Tv { Updates = new(new UsageStore(":memory:"), TimeProvider.System, new NoInstaller(Path.GetTempPath()), handler: feed) };
        await OnScreen(960, 540, platform, ThemeVariant.Dark, async s =>
        {
            await platform.Updates!.StartAsync();
            await s.SettleAsync();
            Assert.True(s.Find<Border>("UpdateCard").IsVisible);
            s.Save("tv-update");
            await s.PressAsync(Key.Down);
            Assert.Same(s.Find<Button>("UpdateButton"), s.Focused);
            await s.PressAsync(Key.Enter);
            Assert.Equal(1, feed.Downloads);
            Assert.Contains("didn't finish", s.Find<TextBlock>("UpdateText").Text);
            await s.PressAsync(Key.Down);
            Assert.Same(s.Find<UsageChart>("Chart"), s.Focused);
            await s.PressAsync(Key.Up);
            Assert.Same(s.Find<Button>("UpdateButton"), s.Focused);
        });
    }

    private static Task OnScreen(int width, int height, PlatformServices platform, ThemeVariant theme, Func<Screen, Task> test) => Session.Dispatch(async () =>
    {
        Application.Current!.RequestedThemeVariant = theme;
        var model = new MainViewModel(new DemoUsageSource(TimeProvider.System), new UsageStore(":memory:"), TimeProvider.System);
        var view = new DashboardView(model, platform);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        await model.StartAsync();
        model.SetVisible(true);
        var screen = new Screen(window, view, model);
        await screen.SettleAsync(3.5);
        await test(screen);
        model.SetVisible(false);
        window.Close();
        return true;
    }, TestContext.Current.CancellationToken);

    [Fact]
    public Task Desktop_window() => OnScreen(1080, 860, new PlatformServices(), ThemeVariant.Dark, async s =>
    {
        s.Save("desktop-dark");
        Assert.InRange(s.Find<Odometer>("Drums").Value, 1, 100_000);
        s.Model.Kind = PeriodKind.Day;
        await s.SettleAsync();
        Assert.True(s.Find<RadioButton>("DayTab").IsChecked);
        Assert.Equal(24, s.Find<UsageChart>("Chart").Bars!.Count);
        s.Find<RadioButton>("YearTab").IsChecked = true;
        await s.SettleAsync();
        Assert.Equal(PeriodKind.Year, s.Model.Kind);
    });

    [Fact]
    public Task Phone_screen_fits_and_stacks() => OnScreen(384, 832, new PlatformServices(), ThemeVariant.Light, async s =>
    {
        s.Save("phone-light");
        foreach (var name in new[] { "Drums", "Chart", "SpeedBlock", "Tabs", "Programs" })
        {
            var control = s.Find<Control>(name);
            var left = control.TranslatePoint(default, s.Window)!.Value.X;
            Assert.True(left >= 0 && left + control.Bounds.Width <= 384.5, $"{name} runs from {left} to {left + control.Bounds.Width}");
        }
        s.Model.SelectNetwork("wifi:Home");
        await s.Model.SetLimitAsync(110_000_000_000);
        await s.SettleAsync(1.5);
        s.Save("phone-limit");
        s.Find<ScrollViewer>("Scroller").ScrollToEnd();
        await s.SettleAsync();
        s.Save("phone-bottom");
        s.Find<Button>("SettingsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await s.SettleAsync();
        Assert.True(s.View.GoBack());
        Assert.False(s.View.GoBack());
    });

    [Fact]
    public Task Phone_asks_for_access() => OnScreen(384, 832, new Locked(), ThemeVariant.Dark, s =>
    {
        s.Save("phone-access");
        Assert.True(s.Find<Border>("AccessCard").IsVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Tv_works_with_only_a_remote() => OnScreen(960, 540, new Tv(), ThemeVariant.Dark, async s =>
    {
        s.Save("tv");
        Assert.Same(s.Find<RadioButton>("MonthTab"), s.Focused);

        await s.PressAsync(Key.Left);
        Assert.Same(s.Find<RadioButton>("WeekTab"), s.Focused);
        await s.PressAsync(Key.Enter);
        Assert.Equal(PeriodKind.Week, s.Model.Kind);

        await s.PressAsync(Key.Down);
        Assert.Same(s.Find<UsageChart>("Chart"), s.Focused);
        await s.PressAsync(Key.Left);
        s.Save("tv-chart");
        await s.PressAsync(Key.Select);
        Assert.Equal(PeriodKind.Day, s.Model.Kind);

        for (var i = 0; i < 6; i++) await s.PressAsync(Key.Down);
        s.Save("tv-bottom");
        Assert.True(s.Find<ScrollViewer>("Scroller").Offset.Y > 100, "moving down should scroll the page");
        for (var i = 0; i < 12; i++) await s.PressAsync(Key.Up);
        Assert.True(s.Find<Border>("InstrumentPanel").IsVisualAncestorOf((Visual)s.Focused!), "the top must be reachable again");
        Assert.Equal(0, s.Find<ScrollViewer>("Scroller").Offset.Y);
    });

    [Fact]
    public Task Tv_limit_can_be_set_with_only_a_remote() => OnScreen(960, 540, new Tv(), ThemeVariant.Dark, async s =>
    {
        s.Model.SelectNetwork("wifi:Office");
        await s.SettleAsync();
        s.Find<Button>("LimitButton").Focus(NavigationMethod.Directional);
        await s.PressAsync(Key.Enter);
        await s.PressAsync(Key.Enter); // the plus button has the focus
        s.Save("tv-limit");
        await s.PressAsync(Key.Down);
        await s.PressAsync(Key.Enter);
        await s.SettleAsync();
        Assert.Equal(55_000_000_000, s.Model.Limit);
        Assert.Same(s.Find<Button>("LimitButton"), s.Focused);
    });
}
