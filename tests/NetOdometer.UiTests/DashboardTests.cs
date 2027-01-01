using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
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

    private class On(DeviceKind kind) : PlatformServices
    {
        public override DeviceKind Device => kind;
    }

    /// <summary>An Android device that has not been given usage access yet.</summary>
    private sealed class Locked(DeviceKind kind, bool hasScreen = true) : On(kind)
    {
        public bool Allowed;
        public int Opened;
        public override bool? HasUsageAccess => Allowed;
        public override bool OpenUsageAccess() { Opened++; return hasScreen; }
        public override string? AccessCommand => "adb shell appops set io.github.n_teddy.netodometer GET_USAGE_STATS allow";
    }

    private sealed record Screen(Window Window, DashboardView View, MainViewModel Model)
    {
        public T Find<T>(string name) where T : Control => View.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
        public bool Shows(string name) => View.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);
        public object? Focused => Window.FocusManager?.GetFocusedElement();

        /// <summary>A button on screen by what it says.</summary>
        public Button Button(string text) => View.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && Says(b) == text);
        public static string? Says(Button button) => button.Content as string ?? (button.Content as TextBlock)?.Text
            ?? button.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()?.Text;
        public IEnumerable<string> Texts => View.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "");

        public async Task ClickAsync(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            await SettleAsync();
        }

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

    /// <param name="newcomer">Leave the walkthrough to open, as on a first launch.</param>
    private static Task OnScreen(int width, int height, PlatformServices platform, ThemeVariant theme, Func<Screen, Task> test, bool newcomer = false, string language = "en") => Session.Dispatch(async () =>
    {
        Application.Current!.RequestedThemeVariant = theme;
        Words.Use(language);
        var model = new MainViewModel(new DemoUsageSource(MidMonth.Clock), new UsageStore(":memory:"), MidMonth.Clock);
        if (!newcomer) model.Remember("tour-seen");
        var view = new DashboardView(model, platform);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        await model.StartAsync();
        model.SetVisible(true);
        var screen = new Screen(window, view, model);
        await screen.SettleAsync(3.5);
        try { await test(screen); }
        finally
        {
            model.SetVisible(false);
            window.Close();
            Words.Use("en");
        }
        return true;
    }, TestContext.Current.CancellationToken);

    // ---------- A computer ----------

    [Fact]
    public Task Desktop_window_needs_no_scrolling() => OnScreen(1080, 860, new PlatformServices(), ThemeVariant.Dark, async s =>
    {
        s.Save("desktop-dark");
        Assert.True(s.Shows("Rail"));
        Assert.False(s.Shows("TourCard"));
        Assert.InRange(s.Find<Odometer>("Drums").Value, 0.001, 100_000); // in GB: little in the first hours of a month
        var scroller = s.Find<ScrollViewer>("DeskScroller");
        Assert.True(scroller.Extent.Height <= scroller.Viewport.Height + 0.5, $"the page is {scroller.Extent.Height} tall in a space of {scroller.Viewport.Height}");

        s.Model.Kind = PeriodKind.Day;
        await s.SettleAsync();
        Assert.True(s.Find<RadioButton>("DayTab").IsChecked);
        Assert.Equal(24, s.Find<UsageChart>("Chart").Bars!.Count);
        s.Save("desktop-day");
        s.Find<RadioButton>("YearTab").IsChecked = true;
        await s.SettleAsync();
        Assert.Equal(PeriodKind.Year, s.Model.Kind);
        Assert.False(s.Shows("BackButton"));
        s.Model.Step(-1);
        await s.SettleAsync();
        Assert.True(s.Shows("BackButton"), "away from the present there is one button back to it");
        s.Save("desktop-year-back");
        await s.ClickAsync(s.Find<Button>("BackButton"));
        Assert.False(s.Shows("BackButton"));
    });

    [Fact]
    public Task A_narrow_window_puts_the_speed_under_the_total() => OnScreen(860, 640, new PlatformServices(), ThemeVariant.Light, async s =>
    {
        s.Model.SelectNetwork("wifi:Home");
        await s.Model.SetLimitAsync(110_000_000_000);
        await s.SettleAsync(1.5);
        s.Save("desktop-narrow");
        Assert.True(s.Shows("Rail"));
        var (total, speed) = (s.Find<Control>("TotalBlock"), s.Find<Control>("SpeedBlock"));
        Assert.True(speed.TranslatePoint(default, s.Window)!.Value.Y > total.TranslatePoint(default, s.Window)!.Value.Y + total.Bounds.Height - 1, "the speed is still beside the total");
        foreach (var name in new[] { "Drums", "LimitBlock", "SpeedBlock", "Tabs", "Chart", "Programs" })
        {
            var control = s.Find<Control>(name);
            var left = control.TranslatePoint(default, s.Window)!.Value.X;
            Assert.True(left >= 256 && left + control.Bounds.Width <= 860.5, $"{name} runs from {left} to {left + control.Bounds.Width}");
        }
    });

    [Fact]
    public Task Desktop_limit_and_settings_open_beside_their_buttons() => OnScreen(1080, 860, new PlatformServices(), ThemeVariant.Light, async s =>
    {
        s.Save("desktop-light");
        s.Model.SelectNetwork("wifi:Home");
        await s.SettleAsync();
        var limit = s.Find<Button>("LimitButton");
        await s.ClickAsync(limit);
        var card = s.Find<Border>("Card");
        Assert.True(card.IsEffectivelyVisible);
        var (at, button) = (card.TranslatePoint(default, s.Window)!.Value, limit.TranslatePoint(default, s.Window)!.Value);
        Assert.True(at.Y > button.Y, "the limit card opens below its button");
        s.Save("desktop-limit-card");

        var amount = s.View.GetVisualDescendants().OfType<TextBox>().Single(t => t.IsEffectivelyVisible);
        amount.Text = "abc";
        await s.ClickAsync(s.Button("Save limit"));
        Assert.True(card.IsEffectivelyVisible, "a wrong amount keeps the card open");
        amount.Text = "110";
        await s.ClickAsync(s.Button("Save limit"));
        await s.SettleAsync(1);
        Assert.False(card.IsEffectivelyVisible);
        Assert.Equal(110_000_000_000, s.Model.Limit);
        s.Save("desktop-limit-set");

        var settings = s.Find<Button>("SettingsButton");
        await s.ClickAsync(settings);
        at = card.TranslatePoint(default, s.Window)!.Value;
        Assert.True(at.Y + card.Bounds.Height <= settings.TranslatePoint(default, s.Window)!.Value.Y, "Settings opens above its button");
        s.Save("desktop-settings");
        await s.PressAsync(Key.Escape);
        Assert.False(card.IsEffectivelyVisible);
    });

    [Fact]
    public Task A_newcomer_is_walked_round_once() => OnScreen(1080, 860, new PlatformServices(), ThemeVariant.Light, async s =>
    {
        Assert.True(s.Shows("TourCard"));
        Assert.Contains("Your total", s.Texts);
        s.Save("desktop-tour-1");
        for (var stop = 2; stop <= 4; stop++)
        {
            await s.ClickAsync(s.Button("Next"));
            s.Save($"desktop-tour-{stop}");
            var (card, hole) = (s.Find<Border>("TourCard"), s.Find<Spotlight>("Hole").Hole!.Value);
            var at = new Rect(card.TranslatePoint(default, s.Window)!.Value, card.Bounds.Size);
            Assert.False(at.Intersects(hole.Deflate(9)), $"at stop {stop} the card covers what it talks about");
            Assert.True(at.Left >= 0 && at.Top >= 0 && at.Right <= 1080 && at.Bottom <= 860, $"at stop {stop} the card is off the screen");
        }
        Assert.False(s.Model.Remembers("tour-seen"));
        await s.ClickAsync(s.Button("Done"));
        Assert.False(s.Shows("TourCard"));
        Assert.True(s.Model.Remembers("tour-seen"));
    }, newcomer: true);

    [Fact]
    public Task The_language_changes_at_once() => OnScreen(1080, 860, new PlatformServices(), ThemeVariant.Dark, async s =>
    {
        await s.ClickAsync(s.Find<Button>("SettingsButton"));
        var french = s.View.GetVisualDescendants().OfType<RadioButton>().First(b => b.IsEffectivelyVisible && b.Content as string == "Français");
        french.IsChecked = true;
        await s.ClickAsync(french);
        await s.SettleAsync(1);
        Assert.Equal("fr", Words.Language);
        Assert.Equal("Jour", s.Find<RadioButton>("DayTab").Content);
        // Figures that are refreshed on a timer follow as well: a comma for the decimals from here on.
        await s.SettleAsync(2.5);
        Assert.DoesNotContain(".", s.Model.DownSpeed + s.Model.UpSpeed);
        Assert.Contains("Réglages", s.Texts);
        Assert.True(s.Find<Border>("Card").IsEffectivelyVisible, "the card stays open, in the new language");
        s.Save("desktop-settings-fr");
        await s.ClickAsync(s.Button("Fermer"));
        s.Save("desktop-fr");
    });

    [Fact]
    public async Task A_computer_and_a_phone_offer_an_update_where_it_does_not_interrupt()
    {
        foreach (var (kind, width, height, name) in new[] { (DeviceKind.Computer, 1080, 860, "desktop"), (DeviceKind.Phone, 384, 832, "phone") })
        {
            var feed = new Feed();
            var platform = new On(kind) { Updates = new(new UsageStore(":memory:"), TimeProvider.System, new NoInstaller(Path.GetTempPath()), handler: feed) };
            await OnScreen(width, height, platform, ThemeVariant.Light, async s =>
            {
                await platform.Updates!.StartAsync();
                await s.SettleAsync();
                Assert.True(s.Shows("UpdateCard"));
                Assert.False(s.Shows("Card"), "only a TV puts the offer in front of everything");
                s.Save(name + "-update");
                await s.ClickAsync(s.Find<Button>("UpdateButton"));
                await s.SettleAsync(1);
                Assert.Equal(1, feed.Downloads);
                Assert.Contains(s.Texts, t => t.Contains("didn't finish"));
                s.Save(name + "-update-failed");
                await s.ClickAsync(s.Find<Button>("SettingsButton"));
                s.Save(name + "-settings-updates");
            });
        }
    }

    // ---------- A phone ----------

    [Fact]
    public Task Phone_screen_fits_and_stacks() => OnScreen(384, 832, new On(DeviceKind.Phone), ThemeVariant.Light, async s =>
    {
        s.Save("phone-light");
        Assert.True(s.Shows("Dock"));
        Assert.False(s.Shows("Rail"));
        foreach (var name in new[] { "Drums", "Chart", "SpeedBlock", "Tabs", "Stepper", "Programs" })
        {
            var control = s.Find<Control>(name);
            var left = control.TranslatePoint(default, s.Window)!.Value.X;
            Assert.True(left >= 0 && left + control.Bounds.Width <= 384.5, $"{name} runs from {left} to {left + control.Bounds.Width}");
        }
        s.Model.SelectNetwork("wifi:Home");
        await s.Model.SetLimitAsync(110_000_000_000);
        await s.SettleAsync(1.5);
        s.Save("phone-limit");
        s.Find<ScrollViewer>("PhoneScroller").ScrollToEnd();
        await s.SettleAsync();
        s.Save("phone-bottom");

        await s.ClickAsync(s.Find<Button>("LimitButton"));
        s.Save("phone-limit-sheet");
        var card = s.Find<Border>("Card");
        Assert.True(card.TranslatePoint(new(0, card.Bounds.Height), s.Window)!.Value.Y >= 831, "on a phone a card is a sheet at the bottom");
        Assert.True(s.View.GoBack());

        await s.ClickAsync(s.Find<Button>("SettingsButton"));
        s.Save("phone-settings");
        Assert.True(s.View.GoBack());
        Assert.False(s.View.GoBack());

        // A tap reads a bar on the chart itself, and away from the present a button floats above the bar of buttons.
        s.Find<ScrollViewer>("PhoneScroller").Offset = default;
        s.Model.Step(-1);
        await s.SettleAsync();
        Assert.True(s.Shows("BackButton"));
        s.Save("phone-back");
    });

    [Fact]
    public Task Phone_asks_for_access_first() => OnScreen(384, 832, new Locked(DeviceKind.Phone), ThemeVariant.Dark, async s =>
    {
        var platform = (Locked)s.View.GetType().GetField("_platform", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(s.View)!;
        Assert.True(s.Shows("AccessScreen"));
        Assert.False(s.Shows("TourCard"));
        s.Save("phone-access");

        await s.ClickAsync(s.Button("The switch is greyed out?"));
        Assert.Contains(s.Texts, t => t.Contains("Allow restricted settings"));
        await s.ClickAsync(s.Button("Open settings"));
        Assert.Equal(1, platform.Opened);
        Assert.True(s.Shows("AccessScreen"), "until access is given, the request stays");

        // Back from Android's settings with the switch on.
        platform.Allowed = true;
        s.View.RefreshAccess();
        await s.SettleAsync();
        Assert.False(s.Shows("AccessScreen"));
        Assert.False(s.Shows("AccessCard"));
        Assert.True(s.Shows("Toast"));
        Assert.True(s.Shows("TourCard"), "the walkthrough follows");
        s.Save("phone-tour-1");
        for (var stop = 2; stop <= 4; stop++)
        {
            await s.ClickAsync(s.Button("Next"));
            s.Save($"phone-tour-{stop}");
        }
        await s.ClickAsync(s.Button("Done"));
        Assert.False(s.Shows("TourCard"));
    }, newcomer: true);

    [Fact]
    public Task Phone_without_access_keeps_a_way_to_give_it() => OnScreen(384, 832, new Locked(DeviceKind.Phone), ThemeVariant.Light, async s =>
    {
        await s.ClickAsync(s.Button("Not now"));
        Assert.False(s.Shows("AccessScreen"));
        Assert.True(s.Shows("AccessCard"));
        Assert.True(s.Model.Remembers("access-asked"));
        s.Save("phone-no-access");
        await s.ClickAsync(s.Find<Button>("SettingsButton"));
        Assert.Contains("Allow", s.View.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(Screen.Says));
        s.Save("phone-settings-no-access");
    });

    [Theory]
    [InlineData(412, 915)]
    [InlineData(411, 731)]
    public Task Turning_a_phone_settles_at_every_stop_of_the_walkthrough(int width, int height) => OnScreen(width, height, new On(DeviceKind.Phone), ThemeVariant.Light, async s =>
    {
        var card = s.Find<Border>("TourCard");
        var moves = 0;
        card.PropertyChanged += (_, e) => { if (e.Property == Layoutable.MarginProperty || e.Property == Visual.BoundsProperty) moves++; };
        for (var stop = 1; stop <= 4; stop++)
        {
            foreach (var (w, h) in new[] { (height, width), (width, height) })
            {
                (s.Window.Width, s.Window.Height) = (w, h);
                await s.SettleAsync(0.6);
                s.Save($"phone-tour-{stop}-{w}x{h}");
                moves = 0;
                await s.SettleAsync(0.3);
                Assert.True(moves == 0, $"stop {stop} at {w} by {h}: the card is still moving, {moves} times in 0.3 s");
                var at = card.TranslatePoint(default, s.Window)!.Value;
                Assert.True(at.X >= 0 && at.Y >= 0 && at.X + card.Bounds.Width <= w + 0.5 && at.Y + card.Bounds.Height <= h + 0.5, $"stop {stop} at {w} by {h}: the card is at {at}, {card.Bounds.Size}");
            }
            if (stop < 4) await s.ClickAsync(s.Button("Next"));
        }
    }, newcomer: true);

    // ---------- A TV ----------

    [Fact]
    public Task Tv_works_with_only_a_remote() => OnScreen(1280, 720, new On(DeviceKind.Tv), ThemeVariant.Dark, async s =>
    {
        s.Save("tv");
        Assert.Same(s.Find<RadioButton>("MonthTab"), s.Focused);

        await s.PressAsync(Key.Left);
        Assert.Same(s.Find<RadioButton>("WeekTab"), s.Focused);
        s.Save("tv-tab");
        await s.PressAsync(Key.Enter);
        Assert.Equal(PeriodKind.Week, s.Model.Kind);

        // Down the list of networks, across to the chart, and into a day.
        await s.PressAsync(Key.Down);
        Assert.True(s.Find<ItemsControl>("NetList").IsVisualAncestorOf((Visual)s.Focused!), $"Down from the tabs reached {s.Focused}");
        await s.PressAsync(Key.Down);
        s.Save("tv-network");
        await s.PressAsync(Key.Up);
        await s.PressAsync(Key.Right);
        var chart = s.Find<UsageChart>("Chart");
        Assert.Same(chart, s.Focused);
        Assert.NotNull(chart.Read);
        var first = chart.ReadIndex; // the latest day with figures
        await s.PressAsync(Key.Left);
        Assert.NotEqual(first, chart.ReadIndex);
        s.Save("tv-chart");
        await s.PressAsync(Key.Select);
        Assert.Equal(PeriodKind.Day, s.Model.Kind);

        // Under the chart: every app, in a card that keeps the remote to itself.
        await s.PressAsync(Key.Down);
        Assert.Same(s.Find<Button>("AllAppsButton"), s.Focused);
        await s.PressAsync(Key.Enter);
        Assert.True(s.Find<Border>("Card").IsEffectivelyVisible);
        s.Save("tv-apps");
        for (var i = 0; i < 4; i++) await s.PressAsync(Key.Up);
        Assert.True(s.Find<Border>("Card").IsVisualAncestorOf((Visual)s.Focused!), "the focus left the card");
        Assert.True(s.View.GoBack());
        await s.SettleAsync();
        Assert.Same(s.Find<Button>("AllAppsButton"), s.Focused);

        for (var i = 0; i < 6; i++) await s.PressAsync(Key.Up);
        Assert.True(s.Find<Border>("TvCluster").IsVisualAncestorOf((Visual)s.Focused!), "the top must be reachable again");
        for (var i = 0; i < 8; i++) await s.PressAsync(Key.Right);
        Assert.Same(s.Find<Button>("SettingsButton"), s.Focused);
        await s.PressAsync(Key.Enter);
        s.Save("tv-settings");
        Assert.True(s.Find<Border>("Card").IsEffectivelyVisible);
    });

    /// <summary>The sides of the focus ring of whatever has the focus that are not drawn in the ring's colour.</summary>
    private static string CutSides(Screen s)
    {
        var control = (Control)s.Focused!;
        var ring = control.GetVisualDescendants().OfType<Border>().First(b => b.Name == "Ring");
        var colour = ((ISolidColorBrush)ring.BorderBrush!).Color;
        var at = ring.TransformToVisual(s.Window)!.Value;
        var (w, h, t) = (ring.Bounds.Width, ring.Bounds.Height, ring.BorderThickness.Left / 2);
        // Only the straight part of a side is looked at. On a round button that is its middle.
        var r = Math.Min(ring.CornerRadius.TopLeft, Math.Min(w, h) / 2);
        double Along(double length, double share) => r + (length - 2 * r) * share;
        using var frame = s.Window.CaptureRenderedFrame()!;
        using var stream = new MemoryStream();
        frame.Save(stream, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        stream.Position = 0;
        using var picture = SkiaSharp.SKBitmap.Decode(stream);
        var cut = new List<string>();
        foreach (var share in new[] { 0.1, 0.5, 0.9 })
            foreach (var (side, point) in new[] { ("left", new Point(t, Along(h, share))), ("right", new Point(w - t, Along(h, share))), ("top", new Point(Along(w, share), t)), ("bottom", new Point(Along(w, share), h - t)) })
            {
                var p = point.Transform(at);
                var seen = picture.GetPixel((int)p.X, (int)p.Y);
                if (!Same(seen) && !cut.Contains(side)) cut.Add(side);
            }
        // Just outside it there must be something else, or the ring runs into a neighbour of its own colour and that side is lost.
        const double beyond = 1.5;
        foreach (var (side, point) in new[] { ("left", new Point(-beyond, h / 2)), ("right", new Point(w + beyond, h / 2)), ("top", new Point(w / 2, -beyond)), ("bottom", new Point(w / 2, h + beyond)) })
        {
            var p = point.Transform(at);
            if (Same(picture.GetPixel((int)p.X, (int)p.Y))) cut.Add(side + " (runs into what is beside it)");
        }
        return string.Join(" ", cut);

        bool Same(SkiaSharp.SKColor seen) => Math.Abs(seen.Red - colour.R) + Math.Abs(seen.Green - colour.G) + Math.Abs(seen.Blue - colour.B) <= 40;
    }

    /// <summary>
    /// Puts the focus on everything the remote can reach in one part of the screen, and lists the rings that
    /// are not whole: cut off by what they are in, or painted over by a neighbour.
    /// </summary>
    private static async Task CheckRingsAsync(Screen s, string where, Func<Visual> within, List<string> cut)
    {
        List<Control> Reachable() => within().GetVisualDescendants().OfType<Control>()
            .Where(c => c is Button or ToggleButton && c.Focusable && c.IsEffectivelyVisible && c.IsEffectivelyEnabled).ToList();
        Assert.NotEmpty(Reachable());
        for (var i = 0; i < Reachable().Count; i++)
        {
            var control = Reachable()[i]; // asked for again each time: the list of networks is written again as figures arrive
            control.Focus(NavigationMethod.Directional);
            await s.SettleAsync(0.15);
            var name = $"{where}, {control.Name ?? control.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()?.Text ?? control.GetType().Name}";
            if (s.Focused is not Control focused || !within().IsVisualAncestorOf(focused)) { cut.Add($"{name}: could not take the focus"); continue; }
            if (CutSides(s) is not { Length: > 0 } sides) continue;
            cut.Add($"{name}: {sides}");
            s.Save($"tv-ring-cut-{s.Window.Width}-{cut.Count}");
        }
    }

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(960, 540)]
    public async Task Tv_focus_rings_are_whole(int width, int height)
    {
        var platform = new On(DeviceKind.Tv) { Updates = new(new UsageStore(":memory:"), TimeProvider.System, new NoInstaller(Path.GetTempPath()), handler: new Feed()) };
        await OnScreen(width, height, platform, ThemeVariant.Dark, async s =>
        {
            var cut = new List<string>();
            var card = s.Find<Border>("Card");
            async Task OpenAsync(string button)
            {
                s.Find<Button>(button).Focus(NavigationMethod.Directional);
                await s.PressAsync(Key.Enter);
                Assert.True(card.IsEffectivelyVisible, $"{button} opened nothing");
            }
            async Task CloseAsync()
            {
                Assert.True(s.View.GoBack());
                await s.SettleAsync();
            }

            await platform.Updates!.StartAsync();
            await s.SettleAsync();
            await CheckRingsAsync(s, "the update card", () => card, cut);
            await CloseAsync();

            // A network in the middle of the list is chosen, so a ring has the ivory plate on one side of it.
            s.Model.SelectNetwork("wifi:Home");
            await s.SettleAsync();
            await CheckRingsAsync(s, "the dashboard", () => s.View, cut);

            // Inside a day there is a way back, and after a step earlier a way forward.
            s.Find<UsageChart>("Chart").Focus(NavigationMethod.Directional);
            await s.PressAsync(Key.Enter);
            s.Find<Button>("EarlierButton").Focus(NavigationMethod.Directional);
            await s.PressAsync(Key.Enter);
            Assert.True(s.Find<Button>("LaterButton").IsEffectivelyEnabled);
            await CheckRingsAsync(s, "a day", () => s.Find<Border>("TvCluster"), cut);

            foreach (var (button, name) in new[] { ("AllAppsButton", "every app"), ("LimitButton", "the limit"), ("SettingsButton", "Settings") })
            {
                await OpenAsync(button);
                await CheckRingsAsync(s, name, () => card, cut);
                await CloseAsync();
            }
            Assert.Empty(cut);
        });
    }

    [Fact]
    public async Task Tv_first_screens_have_whole_rings()
    {
        var cut = new List<string>();
        await OnScreen(1280, 720, new Locked(DeviceKind.Tv, hasScreen: false), ThemeVariant.Dark, s => CheckRingsAsync(s, "asking for access", () => s.Find<Control>("AccessScreen"), cut));
        await OnScreen(1280, 720, new On(DeviceKind.Tv), ThemeVariant.Dark, s => CheckRingsAsync(s, "the walkthrough", () => s.Find<Border>("TourCard"), cut), newcomer: true);
        Assert.Empty(cut);
    }

    [Fact]
    public Task Tv_limit_can_be_set_with_only_a_remote() => OnScreen(960, 540, new On(DeviceKind.Tv), ThemeVariant.Dark, async s =>
    {
        s.Model.SelectNetwork("wifi:Office");
        await s.SettleAsync();
        s.Find<Button>("LimitButton").Focus(NavigationMethod.Directional);
        await s.PressAsync(Key.Enter);
        await s.PressAsync(Key.Enter); // the plus button has the focus
        s.Save("tv-limit");
        await s.PressAsync(Key.Down);
        Assert.Equal("Save limit", Screen.Says((Button)s.Focused!));
        await s.PressAsync(Key.Enter);
        await s.SettleAsync();
        Assert.Equal(55_000_000_000, s.Model.Limit);
        Assert.Same(s.Find<Button>("LimitButton"), s.Focused);
        s.Save("tv-limit-set");
    });

    [Fact]
    public async Task Tv_offers_an_update_once_then_keeps_it_in_settings()
    {
        var feed = new Feed();
        var platform = new On(DeviceKind.Tv) { Updates = new(new UsageStore(":memory:"), TimeProvider.System, new NoInstaller(Path.GetTempPath()), handler: feed) };
        await OnScreen(1280, 720, platform, ThemeVariant.Dark, async s =>
        {
            await platform.Updates!.StartAsync();
            await s.SettleAsync();
            var card = s.Find<Border>("Card");
            Assert.True(card.IsEffectivelyVisible);
            Assert.Equal("Update", Screen.Says((Button)s.Focused!));
            s.Save("tv-update");
            await s.PressAsync(Key.Enter);
            await s.SettleAsync(1);
            Assert.Equal(1, feed.Downloads);
            Assert.Contains(s.Texts, t => t.Contains("didn't finish"));
            Assert.True(card.IsVisualAncestorOf((Visual)s.Focused!), "the remote lost its place when the download failed");
            s.Save("tv-update-failed");

            await s.PressAsync(Key.Right);
            Assert.Equal("Not now", Screen.Says((Button)s.Focused!));
            await s.PressAsync(Key.Enter);
            Assert.False(card.IsEffectivelyVisible);
            Assert.Same(s.Find<Button>("SettingsButton"), s.Focused);
            Assert.True(s.Shows("UpdateDot"));
            await s.PressAsync(Key.Enter);
            Assert.Contains(s.Texts, t => t.Contains("9.9.9"));
            s.Save("tv-settings-update");
        });
    }

    /// <summary>Some Fire TVs open a test page that closes by itself, instead of their settings.</summary>
    [Fact]
    public Task Tv_says_so_when_its_settings_were_no_use() => OnScreen(1280, 720, new Locked(DeviceKind.Tv), ThemeVariant.Dark, async s =>
    {
        await s.PressAsync(Key.Enter);
        Assert.DoesNotContain(s.Texts, t => t.StartsWith("Usage access is still off."));
        s.View.RefreshAccess(); // back in the app, with nothing changed
        await s.SettleAsync(1);
        Assert.Contains(s.Texts, t => t.StartsWith("Usage access is still off."));
        Assert.Equal("Open settings", Screen.Says((Button)s.Focused!));
        s.Save("tv-access-no-use");
        await s.PressAsync(Key.Right);
        await s.PressAsync(Key.Enter);
        Assert.False(s.Shows("AccessScreen"));
    });

    [Fact]
    public Task Tv_asks_for_access_first() => OnScreen(1280, 720, new Locked(DeviceKind.Tv, hasScreen: false), ThemeVariant.Dark, async s =>
    {
        Assert.True(s.Shows("AccessScreen"));
        s.Save("tv-access");
        Assert.Equal("Open settings", Screen.Says((Button)s.Focused!));
        Assert.Contains(s.View.GetVisualDescendants().OfType<SelectableTextBlock>(), t => t.Text!.StartsWith("adb shell"));

        // The languages are one press of Up away, and choosing one keeps the remote there.
        await s.PressAsync(Key.Up);
        Assert.IsType<RadioButton>(s.Focused);
        await s.PressAsync(Key.Right);
        await s.PressAsync(Key.Enter);
        await s.SettleAsync(1);
        Assert.Equal("fr", Words.Language);
        Assert.Equal("Français", (s.Focused as RadioButton)?.Content);
        s.Save("tv-access-fr");
        await s.PressAsync(Key.Left);
        await s.PressAsync(Key.Enter);
        await s.SettleAsync(1);
        Assert.Equal("en", Words.Language);

        await s.PressAsync(Key.Down);
        Assert.Equal("Open settings", Screen.Says((Button)s.Focused!));
        await s.PressAsync(Key.Enter);
        Assert.Contains("This device has no usage access screen.", s.Texts);
        await s.PressAsync(Key.Right);
        Assert.Equal("Not now", Screen.Says((Button)s.Focused!));
        await s.PressAsync(Key.Enter);
        Assert.False(s.Shows("AccessScreen"));

        // With no access there are no apps to list, so the request takes their row.
        Assert.True(s.Shows("TourCard"));
        s.Save("tv-tour-1");
        for (var stop = 2; stop <= 4; stop++)
        {
            await s.PressAsync(Key.Enter);
            s.Save($"tv-tour-{stop}");
        }
        Assert.True(s.View.GoBack()); // Back goes one stop back
        Assert.Contains("Move through time", s.Texts);
        await s.PressAsync(Key.Enter);
        await s.PressAsync(Key.Enter);
        Assert.False(s.Shows("TourCard"));
        Assert.True(s.Shows("AccessCard"));
        Assert.False(s.Shows("AllAppsButton"));
        s.Save("tv-no-access");
    }, newcomer: true);
}

/// <summary>A running clock that started on an afternoon in the middle of a month, so there is always a month to show.</summary>
internal sealed class MidMonth : TimeProvider
{
    public static readonly TimeProvider Clock = new MidMonth();
    private readonly TimeSpan _shift = new DateTimeOffset(2026, 5, 20, 15, 0, 0, TimeSpan.Zero) - DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _shift;
}
