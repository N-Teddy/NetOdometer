using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NetOdometer.Core;

namespace NetOdometer.Shared;

/// <summary>The whole dashboard, for desktop windows, phones and TVs.</summary>
public partial class DashboardView : UserControl
{
    private const double NarrowBelow = 720, ShortBelow = 560;

    private readonly MainViewModel _model;
    private readonly PlatformServices _platform;
    private AccessRequest? _access;
    private (bool Narrow, bool Scrolls, Thickness Edges)? _layout;
    private Thickness _edges;
    private Flyout? _flyout;

    public DashboardView() : this(new MainViewModel(new DemoUsageSource(TimeProvider.System), new UsageStore(":memory:"), TimeProvider.System), new PlatformServices()) { }

    public DashboardView(MainViewModel model, PlatformServices platform)
    {
        InitializeComponent();
        (_model, _platform) = (model, platform);
        DataContext = model;
        Chart.BarOpened += (_, bar) => { _model.Open(bar); };
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Kind)) ShowKind();
            if (e.PropertyName == nameof(MainViewModel.LimitLevel)) ShowLimitLevel();
            if (e.PropertyName == nameof(MainViewModel.CanSetLimit)) LeadToCards();
        };
        ShowKind();
        ShowLimitLevel();
        ApplyLayout(false, false);
        if (platform.Updates is { } updates) updates.PropertyChanged += (_, _) => ShowUpdate();
        ShowUpdate();
        RefreshAccess();
        if (platform.IsTv)
        {
            Classes.Add("tv");
            FontSize = 17;
            Chart.TextSize = 14;
            Chart.Height = 210;
            XYFocus.SetNavigationModes(this, XYFocusNavigationModes.Enabled);
            // Reaching the top row should also bring back the margin above it.
            Toolbar.AddHandler(GotFocusEvent, (_, _) => Dispatcher.UIThread.Post(() => Scroller.Offset = default, DispatcherPriority.Background));
            // Start on the tabs, so the first press of the remote does something visible.
            Loaded += (_, _) => Dispatcher.UIThread.Post(() => MonthTab.Focus(NavigationMethod.Directional), DispatcherPriority.Background);
        }
        // Some remotes send Select for the middle button, which the standard controls ignore.
        AddHandler(KeyDownEvent, OnRemoteSelect, RoutingStrategies.Tunnel);
    }

    /// <summary>True if the Back button closed something. If not, the system should leave the app.</summary>
    public bool GoBack()
    {
        if (_flyout is not { IsOpen: true }) return false;
        _flyout.Hide();
        return true;
    }

    /// <summary>Call when the app comes back to the front, in case access was granted meanwhile.</summary>
    public void RefreshAccess()
    {
        _access = _platform.GetAccessRequest();
        AccessCard.IsVisible = _access is not null;
        AccessTitle.Text = _access?.Title;
        AccessText.Text = _access?.Text;
        AccessButton.Content = _access?.Button;
        AccessButton.IsVisible = _access?.Open is not null;
        LeadToCards();
    }

    private void ShowUpdate()
    {
        var updates = _platform.Updates;
        UpdateCard.IsVisible = updates?.Title is not null;
        (UpdateTitle.Text, UpdateText.Text, UpdateButton.Content) = (updates?.Title, updates?.Text, updates?.ButtonText);
        // Not switched off while busy: that would strand a TV remote with nothing focused. Pressing it again does nothing.
        UpdateButton.Opacity = updates?.IsBusy == true ? 0.5 : 1;
        LeadToCards();
    }

    /// <summary>On a TV, Down goes to what is straight below, which would skip the cards' buttons at the left edge.</summary>
    private void LeadToCards()
    {
        if (!_platform.IsTv) return;
        var update = UpdateCard.IsVisible ? UpdateButton : null;
        var access = AccessCard.IsVisible && AccessButton.IsVisible ? AccessButton : null;
        var first = update ?? access;
        foreach (var control in new Control[] { NetworkButton, DayTab, WeekTab, MonthTab, YearTab, EarlierButton, LaterButton, SettingsButton })
            XYFocus.SetDown(control, (_model.CanSetLimit ? LimitButton : first)!); // null means the usual choice
        XYFocus.SetDown(LimitButton, first!);
        XYFocus.SetDown(UpdateButton, access ?? (InputElement)Chart);
        XYFocus.SetDown(AccessButton, Chart);
        XYFocus.SetUp(Chart, (access ?? update)!);
    }

    private void OnUpdate(object? sender, RoutedEventArgs e) => _ = _platform.Updates?.InstallAsync();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        top.BackRequested += OnBackRequested;
        if (top.InsetsManager is not { } insets) return;
        // Phones: draw behind the system bars, and keep the content clear of them and of the camera.
        TopLevel.SetAutoSafeAreaPadding(this, false);
        insets.DisplayEdgeToEdgePreference = true;
        insets.SafeAreaChanged += OnSafeAreaChanged;
        _edges = insets.SafeAreaPadding;
        ApplyLayout(Bounds.Size);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } top)
        {
            top.BackRequested -= OnBackRequested;
            if (top.InsetsManager is { } insets) insets.SafeAreaChanged -= OnSafeAreaChanged;
        }
        base.OnDetachedFromVisualTree(e);
    }

    private void OnSafeAreaChanged(object? sender, SafeAreaChangedArgs e)
    {
        _edges = e.SafeAreaPadding;
        ApplyLayout(Bounds.Size);
    }

    private void OnBackRequested(object? sender, RoutedEventArgs e) => e.Handled |= GoBack();

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        ApplyLayout(e.NewSize);
    }

    private void ApplyLayout(Size size)
    {
        var narrow = size.Width - _edges.Left - _edges.Right < NarrowBelow && !_platform.IsTv;
        // On a phone turned sideways a fixed panel would leave no room for the rest.
        ApplyLayout(narrow, narrow || _platform.IsTv || size.Height < ShortBelow);
    }

    private void ApplyLayout(bool narrow, bool scrolls)
    {
        if (_layout == (narrow, scrolls, _edges)) return;
        _layout = (narrow, scrolls, _edges);
        var (from, to) = scrolls ? (FixedPanel, ScrollingPanel) : (ScrollingPanel, FixedPanel);
        from.Content = null;
        to.Content = InstrumentPanel;

        // TVs may cut off the edges of the picture, so keep well clear of them.
        var side = narrow ? 18 : _platform.IsTv ? 48 : 28;
        StatusStrip.Height = _edges.Top;
        InstrumentPanel.Padding = new(side + _edges.Left, _platform.IsTv ? 27 : 14, side + _edges.Right, narrow ? 20 : 26);
        PageContent.Margin = new(side + _edges.Left, 20, side + _edges.Right, (_platform.IsTv ? 40 : 28) + _edges.Bottom);

        Grid.SetRow(Tabs, narrow ? 1 : 0);
        Grid.SetColumn(Tabs, narrow ? 0 : 1);
        Grid.SetColumnSpan(Tabs, narrow ? 3 : 1);
        Tabs.Margin = narrow ? new(-4, 10, 0, 0) : new(14, 0, 0, 0);

        Grid.SetRow(SpeedBlock, narrow ? 1 : 0);
        Grid.SetColumn(SpeedBlock, narrow ? 0 : 1);
        Gauges.ColumnDefinitions = new(narrow ? "*,0" : "Auto,*");
        Gauges.Margin = new(0, narrow ? 16 : 24, 0, 0);
        SpeedBlock.Margin = narrow ? new(0, 18, 0, 0) : new(44, 0, 0, 0);

        Lists.ColumnDefinitions = new(narrow ? "*,0,0" : "2*,36,3*");
        Grid.SetRow(Programs, narrow ? 1 : 0);
        Grid.SetColumn(Programs, narrow ? 0 : 2);
        Programs.Margin = narrow ? new(0, 22, 0, 0) : default;
    }

    private void ShowKind()
    {
        var tab = _model.Kind switch { PeriodKind.Day => DayTab, PeriodKind.Week => WeekTab, PeriodKind.Year => YearTab, _ => MonthTab };
        tab.IsChecked = true;
    }

    private void ShowLimitLevel() =>
        LimitBar.Fill = Application.Current?.FindResource(_model.LimitLevel switch { 2 => "Critical", 1 => "Warning", _ => "PanelInk" }) as IBrush;

    private void OnPeriodTab(object? sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { IsChecked: true } tab && _model is not null)
            _model.Kind = tab == DayTab ? PeriodKind.Day : tab == WeekTab ? PeriodKind.Week : tab == YearTab ? PeriodKind.Year : PeriodKind.Month;
    }

    private void OnEarlier(object? sender, RoutedEventArgs e) => _model.Step(-1);

    private void OnLater(object? sender, RoutedEventArgs e)
    {
        _model.Step(1);
        // At the present this button switches off, which would strand a TV remote with nothing focused.
        if (_platform.IsTv && !_model.CanGoForward) EarlierButton.Focus(NavigationMethod.Directional);
    }

    private void OnMoreApps(object? sender, RoutedEventArgs e) => _model.ToggleAllApps();
    private void OnAccess(object? sender, RoutedEventArgs e) => _access?.Open?.Invoke();

    private void OnNetworkRow(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: UsageRow row }) _model.SelectNetwork(row.IsSelected ? null : row.Key);
    }

    private void OnRemoteSelect(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Select || e.Source is not InputElement target) return;
        e.Handled = true;
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Enter, Source = target });
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, Key = Key.Enter, Source = target });
    }

    private void OnNetworkButton(object? sender, RoutedEventArgs e)
    {
        var list = new StackPanel { MinWidth = 200 };
        Button? current = null;
        foreach (var choice in _model.Choices)
        {
            var item = new Button { Content = choice.Name, Classes = { "row" }, HorizontalAlignment = HorizontalAlignment.Stretch };
            if (choice.Key == _model.SelectedKey) { item.Classes.Add("selected"); current = item; }
            item.Click += (_, _) => { GoBack(); _model.SelectNetwork(choice.Key); };
            list.Children.Add(item);
        }
        Open(NetworkButton, new ScrollViewer { Content = list, MaxHeight = 340 }, current);
    }

    private void OnSettings(object? sender, RoutedEventArgs e)
    {
        var box = new StackPanel { Spacing = 14 };
        ToggleSwitch? startup = null, check = null;
        if (_platform.CanStartAtLogin)
        {
            startup = new ToggleSwitch { Content = "Start when I log in", OnContent = "On", OffContent = "Off", IsChecked = _platform.StartsAtLogin };
            startup.IsCheckedChanged += (_, _) =>
            {
                try { _platform.StartsAtLogin = startup.IsChecked == true; }
                catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { startup.Content = $"This couldn't be changed: {error.Message}"; }
            };
            box.Children.Add(startup);
        }
        if (_platform.Updates is { } updates)
        {
            check = new ToggleSwitch { Content = "Check for new versions", OnContent = "On", OffContent = "Off", IsChecked = updates.IsEnabled };
            check.IsCheckedChanged += (_, _) => updates.IsEnabled = check.IsChecked == true;
            box.Children.Add(check);
        }
        box.Children.Add(new TextBlock { Text = _platform.About, TextWrapping = TextWrapping.Wrap });
        box.Children.Add(new TextBlock { Text = "1 GB is 1,000 MB, as on most data plans. History stays on this device." + (_platform.Updates is { } u ? $" Version {u.Current}." : ""), TextWrapping = TextWrapping.Wrap, Classes = { "muted" } });
        var close = new Button { Content = "Close", Classes = { "row" }, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(-10, 0, 0, 0) };
        close.Click += (_, _) => GoBack();
        box.Children.Add(close);
        Open(SettingsButton, box, (Control?)startup ?? (Control?)check ?? close);
    }

    private void OnLimitButton(object? sender, RoutedEventArgs e)
    {
        var gb = _model.Limit is { } limit ? limit / (double)ByteText.GB : 50;
        var input = new TextBox { Text = gb.ToString("0.###", CultureInfo.CurrentCulture), Width = 110, IsReadOnly = _platform.IsTv, Focusable = !_platform.IsTv };
        TextInputOptions.SetContentType(input, TextInputContentType.Number);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, IsVisible = false };

        // Plus and minus make this usable with a remote, and quicker with a thumb.
        Button StepButton(string text, string name, double by)
        {
            var b = new Button { Content = text, Classes = { "panel", "solid" }, MinWidth = 46 };
            Avalonia.Automation.AutomationProperties.SetName(b, name);
            b.Click += (_, _) =>
            {
                var value = ByteText.TryParseGB(input.Text ?? "", out var bytes) ? bytes / (double)ByteText.GB : 0;
                input.Text = Math.Max(1, by > 0 ? Math.Floor(value / 5 + 1e-9) * 5 + by : Math.Ceiling(value / 5 - 1e-9) * 5 + by).ToString("0.###", CultureInfo.CurrentCulture);
            };
            return b;
        }

        var less = StepButton("−", "5 GB less", -5);
        var more = StepButton("+", "5 GB more", 5);
        var amount = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { less, input, more, new TextBlock { Text = "GB", VerticalAlignment = VerticalAlignment.Center } } };
        var save = new Button { Content = "Save limit", Classes = { "panel", "solid" } };
        async void Save()
        {
            if (!ByteText.TryParseGB(input.Text ?? "", out var bytes))
            {
                (error.Text, error.IsVisible) = ($"Enter the limit as a number of GB, such as {2.5.ToString(CultureInfo.CurrentCulture)}.", true);
                return;
            }
            GoBack();
            await _model.SetLimitAsync(bytes);
            _platform.LimitSaved();
        }
        save.Click += (_, _) => Save();
        input.KeyDown += (_, k) => { if (k.Key == Key.Enter) Save(); };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { save } };
        if (_model.Limit is not null)
        {
            var remove = new Button { Content = "Remove limit", Classes = { "row" } };
            remove.Click += async (_, _) => { GoBack(); await _model.SetLimitAsync(null); };
            buttons.Children.Add(remove);
        }
        Open(LimitButton, new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = $"Monthly limit for {_model.SelectedChoice?.Name}", TextWrapping = TextWrapping.Wrap }, amount, error,
                new TextBlock { Text = "You'll get a notification at 80% and 100%.", Classes = { "muted" }, TextWrapping = TextWrapping.Wrap }, buttons,
            },
        }, _platform.IsTv ? more : input);
    }

    private void Open(Button owner, Control content, Control? focus)
    {
        if (_platform.IsTv) XYFocus.SetNavigationModes(content, XYFocusNavigationModes.Enabled);
        _flyout = new Flyout { Content = content, Placement = PlacementMode.BottomEdgeAlignedLeft, FlyoutPresenterClasses = { "card" } };
        // The remote moves the focus into the card, so hand it back afterwards.
        _flyout.Closed += (_, _) => { if (_platform.IsTv) owner.Focus(NavigationMethod.Directional); };
        _flyout.ShowAt(owner);
        Dispatcher.UIThread.Post(() => focus?.Focus(_platform.IsTv ? NavigationMethod.Directional : NavigationMethod.Unspecified), DispatcherPriority.Background);
    }
}
