using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NetOdometer.Core;

namespace NetOdometer.Shared;

/// <summary>
/// The whole dashboard, laid out three ways: for a window on a computer, for a phone and for a TV.
/// The pieces (the drums, the chart, the list of networks and so on) exist once and are moved into
/// whichever layout is in use. Cards, the walkthrough and Android's first screen are in the other parts of this class.
/// </summary>
public partial class DashboardView : UserControl
{
    private const double NarrowBelow = 720, ShortBelow = 560, TvWidth = 1280, RailWidth = 256, GaugesNeed = 730;
    private const string TourSeen = "tour-seen", AccessAsked = "access-asked";

    private enum Form { Desk, Phone, Tv }

    private readonly MainViewModel _model;
    private readonly PlatformServices _platform;
    private readonly Run _limitLead = new() { FontWeight = FontWeight.SemiBold }, _limitRest = new();
    private IDisposable? _leadColour;
    private Form _form = Form.Desk;
    private (Form Form, bool Stacked, Thickness Edges)? _layout;
    private Thickness _edges;
    private Size _size = new(1080, 860);
    private string? _netKey;
    private bool _started;

    public DashboardView() : this(new MainViewModel(new DemoUsageSource(TimeProvider.System), new UsageStore(":memory:"), TimeProvider.System), new PlatformServices()) { }

    public DashboardView(MainViewModel model, PlatformServices platform)
    {
        InitializeComponent();
        (_model, _platform) = (model, platform);
        model.Device = platform.Device;
        if (platform.IsTv) model.ProgramsShown = 3; // the rest are one press away, in a card
        DataContext = model;

        // Inside the panel, Ink, Muted, Line and the rest mean the panel's own colours.
        foreach (var surface in new Control[] { Rail, DeskCluster, PhoneCluster, TvCluster, AccessScreen })
            surface.Resources.MergedDictionaries.Add((ResourceDictionary)AvaloniaXamlLoader.Load(new Uri("avares://NetOdometer.Shared/PanelColours.axaml")));
        LimitSay.Inlines = [_limitLead, _limitRest];

        NetList.AddHandler(Button.ClickEvent, OnNetworkRow);
        Chart.BarOpened += (_, bar) => { Chart.ClearRead(); _model.Open(bar); };
        Chart.ReadChanged += (_, _) => ShowReadout();
        DeskScroller.SizeChanged += (_, _) => FitChart();
        DeskPage.SizeChanged += (_, _) => FitChart();
        Root.SizeChanged += (_, _) => PlaceOverlays();
        Card.SizeChanged += (_, _) => PlaceCard();
        TourCard.SizeChanged += (_, _) => PlaceTour();
        ActualThemeVariantChanged += (_, _) => ShowTheme();
        model.PropertyChanged += OnModelChanged;
        if (platform.Updates is { } updates) updates.PropertyChanged += (_, _) => ShowUpdate();

        // Some remotes send Select for the middle button, which the standard controls ignore; and a TV has only arrows.
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        // Remember which network the focus is on: its row is made anew whenever the figures change.
        AddHandler(GotFocusEvent, (_, e) => _netKey = e.Source is Control { DataContext: UsageRow row } on && NetList.IsVisualAncestorOf(on) ? row.Key : null, RoutingStrategies.Bubble);

        ApplyLayout(_size);
        ApplyWords();
        ShowTheme();
        ShowKind();
        RefreshAccess();
        Loaded += (_, _) => Dispatcher.UIThread.Post(Start, DispatcherPriority.Background);
    }

    /// <summary>The first time it is on screen: where a remote starts, and what a newcomer is shown.</summary>
    private void Start()
    {
        if (_started) return;
        _started = true;
        if (!AccessScreen.IsVisible && !_model.Remembers(TourSeen)) StartTour();
        else if (_platform.IsTv) FirstFocus()?.Focus(NavigationMethod.Directional);
        ShowUpdate();
    }

    /// <summary>True if the Back button closed something. If not, the system should leave the app.</summary>
    public bool GoBack()
    {
        if (Layer.IsVisible) { CloseCard(); return true; }
        if (TourLayer.IsVisible) { TourBack(); return true; }
        if (Callout.IsVisible) { Chart.ClearRead(); return true; }
        return false;
    }

    // ---------- Words ----------

    /// <summary>Everything this screen says for itself, in the language in use. The figures come from the model.</summary>
    private void ApplyWords()
    {
        (DayTab.Content, WeekTab.Content, MonthTab.Content, YearTab.Content) = (Words.Get("day"), Words.Get("week"), Words.Get("month"), Words.Get("year"));
        AutomationProperties.SetName(Tabs, Words.Get("period"));
        AutomationProperties.SetName(EarlierButton, Words.Get("earlier"));
        AutomationProperties.SetName(LaterButton, Words.Get("later"));
        NetsHeading.Text = Words.Get("networks");
        CoverText.Text = PhoneFoot.Text = Words.Format("figuresCover", Words.Device(_platform.Device));
        SettingsLabel.Text = Words.Get("settings");
        (DownLabel.Text, UpLabel.Text) = (Words.Get("down"), Words.Get("up"));
        (AgoLabel.Text, NowLabel.Text) = (Words.Get("minuteAgo"), Words.Get("rightNow"));
        AutomationProperties.SetName(Trace, Words.Get("speedSays"));
        (DownloadLabel.Text, UploadLabel.Text) = (Words.Get("download"), Words.Get("upload"));
        (AccessLead.Text, AccessRest.Text) = Words.Lead(Words.Get("banner"));
        AccessRest.Text = AccessRest.Text.Trim();
        AccessButtonText.Text = Words.Get("bannerBtn");
        ShowBack();
        ShowLimit();
        ShowReadout();
        ShowUpdate();
    }

    private void OnWordsChanged()
    {
        _platform.Updates?.Relabel();
        ApplyWords();
    }

    // ---------- What the model says ----------

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        bool Is(params string[] names) => string.IsNullOrEmpty(e.PropertyName) || names.Contains(e.PropertyName);
        if (Is(nameof(MainViewModel.Kind))) ShowKind();
        if (Is(nameof(MainViewModel.BackText), nameof(MainViewModel.BackShort))) ShowBack();
        if (Is(nameof(MainViewModel.LimitLevel), nameof(MainViewModel.LimitLead), nameof(MainViewModel.LimitRest), nameof(MainViewModel.LimitHint),
               nameof(MainViewModel.ShowLimit), nameof(MainViewModel.CanSetLimit), nameof(MainViewModel.LimitButtonText))) ShowLimit();
        if (Is(nameof(MainViewModel.AppRows))) ShowApps();
        if (Is(nameof(MainViewModel.Bars), nameof(MainViewModel.EmptyText), nameof(MainViewModel.Kind), nameof(MainViewModel.DownloadText), nameof(MainViewModel.UploadText))) ShowReadout();
        if (Is(nameof(MainViewModel.NetworkRows))) KeepNetworkFocus();
    }

    private void ShowKind()
    {
        var tab = _model.Kind switch { PeriodKind.Day => DayTab, PeriodKind.Week => WeekTab, PeriodKind.Year => YearTab, _ => MonthTab };
        tab.IsChecked = true;
    }

    private RadioButton KindTab => _model.Kind switch { PeriodKind.Day => DayTab, PeriodKind.Week => WeekTab, PeriodKind.Year => YearTab, _ => MonthTab };

    /// <summary>On a TV the top row is shared with everything else, so the way back is said in two words.</summary>
    private void ShowBack()
    {
        var had = BackButton.IsKeyboardFocusWithin;
        BackButton.IsVisible = _model.BackText is not null;
        BackLabel.Text = _form == Form.Tv ? _model.BackShort : _model.BackText;
        // Back at the present the button goes away, which would strand a remote with nothing focused.
        if (had && !BackButton.IsVisible) KindTab.Focus(NavigationMethod.Directional);
    }

    private void ShowLimit()
    {
        var (level, scale) = (_model.LimitLevel, _model.ShowLimit);
        LimitBlock.Classes.Set("lv1", scale && level == 1);
        LimitBlock.Classes.Set("lv2", scale && level == 2);
        (_limitLead.Text, _limitRest.Text) = scale ? (_model.LimitLead, _model.LimitRest) : ("", _model.LimitHint ?? "");
        LimitSay.Classes.Set("muted", !scale);
        LimitSay.Classes.Set("small", !scale);
        LimitBell.IsVisible = _model.Limit is null;

        // The strong start of the line takes the colour of the warning; the rest stays as it is.
        _leadColour?.Dispose();
        _leadColour = scale && level > 0 ? _limitLead.Bind(TextElement.ForegroundProperty, LimitSay.GetResourceObservable(level == 2 ? "CritText" : "WarnText")) : null;
        if (_leadColour is null) _limitLead.ClearValue(TextElement.ForegroundProperty);
        ArrangeLimit();
    }

    /// <summary>With a scale: what is left, then the button. Without: the button, then what it is for.</summary>
    private void ArrangeLimit()
    {
        var scale = _model.ShowLimit;
        var stacked = _form == Form.Tv || _form == Form.Phone && !scale;
        var buttonFirst = !scale;
        LimitLine.ColumnDefinitions = new(stacked ? "*" : buttonFirst ? "Auto,*" : "*,Auto");
        Grid.SetRow(LimitButton, stacked && !buttonFirst ? 1 : 0);
        Grid.SetColumn(LimitButton, stacked || buttonFirst ? 0 : 1);
        Grid.SetRow(LimitSay, stacked && buttonFirst ? 1 : 0);
        Grid.SetColumn(LimitSay, stacked || !buttonFirst ? 0 : 1);
        var gap = _form == Form.Tv ? 12 : 8;
        LimitButton.Margin = stacked ? new(0, buttonFirst ? 0 : gap + 2, 0, 0) : buttonFirst ? default : new(16, 0, 0, 0);
        LimitSay.Margin = stacked ? new(0, buttonFirst ? gap : 0, 0, 0) : buttonFirst ? new(12, 0, 0, 0) : default;
        LimitEndText.IsVisible = _form != Form.Tv; // in that narrow column the two bells would touch
    }

    /// <summary>The line above the chart reads out the bar under the pointer or the focus.</summary>
    private void ShowReadout()
    {
        Readout.Children.Clear();
        var bar = Chart.Read;
        ShowCallout(bar);
        // A TV has no width for both the bar's figures and the period's, so there the key gives the bar's while one is read.
        var inKey = _form == Form.Tv && bar is { IsFuture: false };
        (DownloadFigure.Text, UploadFigure.Text) = inKey ? (ByteText.Size(bar!.Traffic.Received), ByteText.Size(bar.Traffic.Sent)) : (_model.DownloadText, _model.UploadText);
        if (_form == Form.Phone || bar is null)
        {
            // Nothing is being read, so say what selecting a bar would do.
            var hint = _model.EmptyText is not null ? null : _model.Kind switch
            {
                PeriodKind.Day => null,
                PeriodKind.Year => Words.For(_platform.Device, "hintMonth"),
                _ => Words.For(_platform.Device, "hintDay"),
            };
            if (hint is not null) Readout.Children.Add(new TextBlock { Text = hint, Classes = { "muted" }, TextTrimming = TextTrimming.CharacterEllipsis });
            return;
        }
        if (bar.IsFuture)
        {
            var (lead, rest) = Words.Lead(Words.Format("toCome", bar.FullLabel));
            if (lead.Length > 0) Readout.Children.Add(new TextBlock { Text = lead, Classes = { "strong" } });
            Readout.Children.Add(new TextBlock { Text = rest.Trim(), Classes = { "muted" } });
            return;
        }
        Readout.Children.Add(new TextBlock { Text = bar.FullLabel, Classes = { "strong" } });
        Readout.Children.Add(new TextBlock { Text = ByteText.Size(bar.Traffic.Total), Classes = { "strong" } });
        if (inKey) return;
        Readout.Children.Add(Figure("down", ByteText.Size(bar.Traffic.Received)));
        Readout.Children.Add(Figure("up", ByteText.Size(bar.Traffic.Sent)));
    }

    /// <summary>A square of the colour of download or upload, and an amount.</summary>
    private static StackPanel Figure(string which, string text) => new()
    {
        Orientation = Orientation.Horizontal,
        Children = { new Border { Classes = { "sw", which } }, new TextBlock { Text = text, Classes = { "muted" } } },
    };

    /// <summary>A finger has no hover, so on a phone the bar that was tapped is read out on the chart, with the way into it.</summary>
    private void ShowCallout(Bar? bar)
    {
        if (_form != Form.Phone || bar is null) { Callout.IsVisible = false; return; }
        var box = new StackPanel { Spacing = 3 };
        box.Children.Add(new TextBlock { Text = bar.FullLabel, Classes = { "strong" }, FontSize = 14 });
        if (bar.IsFuture) box.Children.Add(new TextBlock { Text = Words.Get("toComeShort"), Classes = { "muted" }, FontSize = 14 });
        else
        {
            box.Children.Add(new TextBlock { Text = ByteText.Size(bar.Traffic.Total), FontSize = 20, FontWeight = FontWeight.SemiBold });
            box.Children.Add(Figure("down", ByteText.Size(bar.Traffic.Received)));
            box.Children.Add(Figure("up", ByteText.Size(bar.Traffic.Sent)));
            if (_model.Kind != PeriodKind.Day)
            {
                var open = new Button { Classes = { "a", "solid" }, Height = 36, Padding = new(14, 0), Margin = new(0, 7, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Content = Words.Get(_model.Kind == PeriodKind.Year ? "seeDays" : "seeHours") };
                open.Click += (_, _) => Chart.OpenRead();
                box.Children.Add(open);
            }
        }
        Callout.Child = box;
        // On the side away from the bar, so the bar itself stays in view.
        Callout.HorizontalAlignment = Chart.ReadIndex < (_model.Bars.Count + 1) / 2 ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        Callout.IsVisible = true;
    }

    /// <summary>A TV names its three busiest apps under the chart. The whole list is in a card.</summary>
    private void ShowApps()
    {
        TvApps.ItemsSource = _model.AppRows.Take(3).ToList();
        if (_appsList is not null) _appsList.ItemsSource = _model.AppRows;
    }

    private void KeepNetworkFocus()
    {
        if (_netKey is not { } key) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (_netKey != key || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual { IsEffectivelyVisible: true }) return;
            NetList.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.DataContext is UsageRow row && row.Key == key)?.Focus(NavigationMethod.Directional);
        }, DispatcherPriority.Loaded);
    }

    /// <summary>A new version: said once, with one button. Nothing is downloaded until it is pressed.</summary>
    private void ShowUpdate()
    {
        var updates = _platform.Updates;
        var offered = updates?.Title is not null;
        var working = updates?.Stage is UpdateStage.Downloading or UpdateStage.Installing;
        UpdateCard.IsVisible = offered && _form != Form.Tv;
        (UpdateTitle.Text, UpdateText.Text, UpdateButtonText.Text) = (updates?.Title, updates?.Text, updates?.ButtonText);
        UpdateButton.IsVisible = !working;
        UpdateBar.IsVisible = working;
        UpdateBar.Share = updates?.Stage == UpdateStage.Installing ? 1 : Math.Max(0, updates?.Percent ?? 0) / 100.0;
        UpdateDot.IsVisible = offered && _form == Form.Tv;
        AutomationProperties.SetName(SettingsButton, offered && _form == Form.Tv ? $"{Words.Get("settings")}, {updates!.Title}" : Words.Get("settings"));
        ShowUpdateCard();
    }

    // ---------- What the buttons do ----------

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

    private void OnBack(object? sender, RoutedEventArgs e) => _model.GoToNow();
    private void OnMoreApps(object? sender, RoutedEventArgs e) => _model.ToggleAllApps();
    private void OnUpdate(object? sender, RoutedEventArgs e) => _ = _platform.Updates?.InstallAsync();

    private void OnNetworkRow(object? sender, RoutedEventArgs e)
    {
        if (e.Source is not Control { DataContext: UsageRow row }) return;
        Chart.ClearRead();
        _model.SelectNetwork(row.IsAll ? null : row.Key);
    }

    // ---------- Laying it out ----------

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Words.Changed += OnWordsChanged;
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
        Words.Changed -= OnWordsChanged;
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

    private void ShowTheme() => Root.Classes.Set("light", ActualThemeVariant == ThemeVariant.Light);

    private void ApplyLayout(Size size)
    {
        if (size.Width <= 0 || size.Height <= 0) size = _size;
        _size = size;
        var wide = size.Width - _edges.Left - _edges.Right;
        // A phone turned sideways has no height for a panel that stays put.
        var form = _platform.IsTv ? Form.Tv
            : wide < NarrowBelow || size.Height < ShortBelow && _platform.Device == DeviceKind.Phone ? Form.Phone : Form.Desk;
        var scale = form == Form.Tv ? size.Width / TvWidth : 1;
        Scaler.LayoutTransform = scale == 1 ? null : new ScaleTransform(scale, scale);
        // Beside the drums the speed needs room. Without it, it goes below them.
        var stacked = form == Form.Desk && wide - RailWidth - 64 < GaugesNeed;
        if (_layout == (form, stacked, _edges)) return;
        _layout = (form, stacked, _edges);
        _form = form;

        var (desk, phone, tv) = (form == Form.Desk, form == Form.Phone, form == Form.Tv);
        Root.Classes.Set("desk", desk);
        Root.Classes.Set("phone", phone);
        Root.Classes.Set("tv", tv);
        (DeskLayout.IsVisible, PhoneLayout.IsVisible, TvLayout.IsVisible) = (desk, phone, tv);
        FontSize = tv ? 21 : 15;

        void Put(Control piece, Border onDesk, Border onPhone, Border onTv)
        {
            var to = form switch { Form.Phone => onPhone, Form.Tv => onTv, _ => onDesk };
            if (piece.Parent == to) return;
            if (piece.Parent is Decorator from) from.Child = null;
            to.Child = piece;
        }
        Put(Stepper, DeskStepper, PhoneStepper, TvStepper);
        Put(BackButton, DeskBack, PhoneBack, TvBack);
        Put(Tabs, DeskTabs, PhoneTabs, TvTabs);
        Put(SettingsButton, DeskSettings, PhoneSettings, TvSettings);
        Put(NetList, DeskNets, PhoneNets, TvNets);
        Put(TotalBlock, DeskTotal, PhoneTotal, TvTotal);
        Put(LimitBlock, DeskLimit, PhoneLimit, TvLimit);
        Put(SpeedBlock, DeskSpeed, PhoneSpeed, TvSpeed);
        Put(ChartSection, DeskChart, PhoneChart, TvChart);
        Put(AppsSection, DeskApps, PhoneApps, DeskApps);
        Put(UpdateCard, DeskUpdate, PhoneUpdate, DeskUpdate);
        Put(AccessCard, DeskAccess, PhoneAccess, TvAccess);

        // Networks: a column, or on a phone a few buttons side by side.
        NetList.ItemTemplate = (IDataTemplate)Resources[phone ? "NetChip" : "NetRow"]!;
        NetList.ItemsPanel = phone ? new FuncTemplate<Panel?>(() => new UniformGrid { Rows = 1, ColumnSpacing = 8 }) : new FuncTemplate<Panel?>(() => new StackPanel());

        // The Settings button: a row with its name at the foot of the column, or just the drawing.
        SettingsButton.Classes.Set("ghost", desk);
        SettingsButton.Classes.Set("step", !desk);
        SettingsButton.HorizontalAlignment = desk ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        SettingsLabel.IsVisible = desk;

        // The period.
        When.HorizontalAlignment = HorizontalAlignment.Stretch;
        Stepper.HorizontalAlignment = phone ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        Tabs.HorizontalAlignment = phone ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;

        // The total, its limit and the speed.
        LimitBlock.Margin = new(0, tv ? 28 : 18, 0, 0);
        Grid.SetColumn(DeskSpeed, stacked ? 0 : 2);
        Grid.SetRow(DeskSpeed, stacked ? 1 : 0);
        DeskGauges.ColumnDefinitions = new(stacked ? "*,0,0" : "Auto,48,*");
        DeskSpeed.Margin = stacked ? new(0, 24, 0, 0) : default;
        SpeedFigures.Spacing = phone ? 18 : 28;
        DownFigure.Orientation = UpFigure.Orientation = desk ? Orientation.Vertical : Orientation.Horizontal;
        DownLabel.Classes.Set("small", desk);
        UpLabel.Classes.Set("small", desk);
        Trace.Margin = new(0, tv ? 10 : 6, 0, 0);

        // The chart.
        (Chart.AxisWidth, Chart.TextSize, Chart.LabelHeight) = tv ? (70, 16, 30) : (phone ? 42 : 48, 12.5, 26);
        (Chart.BarShare, Chart.MaxLabels, Chart.Ring, Chart.ReadsFirst) = (phone ? 0.7 : 0.64, phone ? 8 : 31, tv ? 3 : 2, phone);
        Chart.Height = tv ? double.NaN : 206;
        ChartArea.Margin = new(0, phone ? 8 : 12, 0, 0);
        TextElement.SetFontSize(Legend, tv ? 18 : phone ? 13.5 : 14);
        TextElement.SetFontSize(Readout, tv ? 18 : phone ? 13.5 : 14);
        Legend.Spacing = phone ? 12 : tv ? 20 : 18;
        Readout.Spacing = tv ? 20 : 14;
        // On a phone the line that reads a bar has a row of its own under the heading.
        Grid.SetRow(Readout, phone ? 1 : 0);
        Grid.SetColumn(Readout, phone ? 0 : 1);
        Grid.SetColumnSpan(Readout, phone ? 3 : 1);
        Readout.Margin = phone ? default : new(tv ? 24 : 18, 0);
        Readout.MinHeight = phone ? 22 : 0;
        ChartHead.MinHeight = tv ? 36 : 32;

        // What asks for something.
        UpdateCard.Classes.Set("inrail", desk);
        UpdateButton.Classes.Set("line", desk);
        UpdateButton.Classes.Set("solid", !desk);
        DockPanel.SetDock(AccessButton, phone ? Avalonia.Controls.Dock.Bottom : Avalonia.Controls.Dock.Right);
        AccessButton.Margin = phone ? new(0, 12, 0, 0) : new(tv ? 28 : 18, 0, 0, 0);
        Toast.Margin = new(16, 0, 16, phone ? 132 + _edges.Bottom : 40);

        // TVs may cut off the edges of the picture, and phones have their own bars: keep clear of both.
        StatusStrip.Height = _edges.Top;
        Dock.Padding = new(14 + _edges.Left, 8, 14 + _edges.Right, 6 + _edges.Bottom);
        PhoneCluster.Padding = new(20 + _edges.Left, 4, 20 + _edges.Right, 26);
        PhonePage.Margin = new(20 + _edges.Left, 26, 20 + _edges.Right, 34);
        Rail.Padding = new(14 + _edges.Left, 24 + _edges.Top, 14, 16 + _edges.Bottom);
        DeskCluster.Padding = new(32, 20 + _edges.Top, 32 + _edges.Right, 28);
        DeskPage.Margin = new(32, 28, 32 + _edges.Right, 32 + _edges.Bottom);

        ShowBack();
        ArrangeLimit();
        ShowReadout();
        ShowApps();
        ShowUpdate();
        RefreshAccess();
        if (Layer.IsVisible) CloseCard(false); // a card is built for one layout
        if (AccessScreen.IsVisible) ShowAccessScreen();
        if (TourLayer.IsVisible) Dispatcher.UIThread.Post(ShowStop, DispatcherPriority.Loaded);
        FitChart();
    }

    /// <summary>
    /// In a window the chart is as tall as the room left once the programs have theirs, within sensible bounds,
    /// so that at the window's opening size nothing needs scrolling.
    /// </summary>
    private void FitChart()
    {
        if (_form != Form.Desk || DeskScroller.Bounds.Height <= 0 || Chart.Bounds.Height <= 0) return;
        var others = DeskPage.Bounds.Height - Chart.Bounds.Height + DeskPage.Margin.Top + DeskPage.Margin.Bottom;
        var height = Math.Clamp(Math.Floor(DeskScroller.Bounds.Height - others), 150, 206);
        if (Math.Abs(Chart.Height - height) >= 1) Chart.Height = height;
    }

    private void PlaceOverlays()
    {
        PlaceCard();
        PlaceTour();
    }
}
