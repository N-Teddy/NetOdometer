using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using NetOdometer.Core;

namespace NetOdometer;

internal partial class MainWindow : Window
{
    private const DeviceKind Device = DeviceKind.Computer;
    private const string TourSeen = "tour-seen";
    /// <summary>The stops of the walkthrough, by the names their lines go under in <see cref="Words"/>.</summary>
    private static readonly string[] TourStops = ["Total", "Nets", "Period", "Chart"];

    private enum Sheet { None, Settings, Limit }

    private readonly MainViewModel _model;
    private readonly Updates? _updates;
    private Sheet _sheet;
    private int _tour = -1; // the stop on screen, or -1 when the walkthrough is not running
    private bool _tourOffered;
    private Rect _hole;
    private Size _dimmed; // the window size the walkthrough last dimmed
    private bool _cramped; // the window is too short for the page, so the panel scrolls with it
    private Bar? _read; // the bar the line above the chart reads out
    private string? _netFocus; // the network whose row has the keyboard, so it can keep it when the list is redrawn

    public MainWindow(MainViewModel model, Updates? updates)
    {
        InitializeComponent();
        Title = Edition.Name;
        DataContext = _model = model;
        _updates = updates;

        // Each language is written in its own words, so it can be found by someone who reads no other.
        foreach (var (code, name) in Words.Languages)
        {
            var choice = new RadioButton { Style = (Style)FindResource("Choice"), Content = name, Tag = code, GroupName = "language", Height = 34, Padding = new(6, 0, 6, 0), IsChecked = code == Words.Language };
            choice.Checked += OnLanguage;
            Languages.Children.Add(choice);
        }
        foreach (var _ in TourStops) TourDots.Children.Add(new Border { Width = 18, Height = 4, CornerRadius = new(2), Margin = new(0, 0, 5, 0) });

        model.PropertyChanged += OnModelChanged;
        if (updates is not null) updates.PropertyChanged += (_, _) => ShowUpdate();
        ApplyWords();
        ShowKind();
        ShowApps();
        ShowLimitBell();

        IsVisibleChanged += (_, _) => { UpdateVisible(); OfferTour(); };
        // The page takes the wheel even when it is not the part that scrolls. Then the wheel goes to the part that does.
        PageScroll.PreviewMouseWheel += (_, e) =>
        {
            if (!_cramped) return;
            e.Handled = true;
            MainScroll.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
        };
        StateChanged += (_, _) => UpdateVisible();
        SourceInitialized += (_, _) => PaintTitleBar();
        Root.LayoutUpdated += (_, _) => Fit();
        Nets.GotKeyboardFocus += (_, e) => _netFocus = (e.NewFocus as FrameworkElement)?.DataContext is UsageRow row ? row.Key : null;
        Nets.LostKeyboardFocus += (_, e) => { if (e.NewFocus is not null && e.NewFocus != this) _netFocus = null; };
        // Tall enough for the programs list where the screen allows it.
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 24);
    }

    /// <summary>Set when the app is really quitting; otherwise closing only hides the window.</summary>
    public bool IsExiting { get; set; }
    /// <summary>False when the window is only shown to be photographed.</summary>
    public bool OffersTour { get; set; } = true;
    public event Action? HiddenToTray;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!IsExiting)
        {
            e.Cancel = true;
            Hide();
            HiddenToTray?.Invoke();
        }
        base.OnClosing(e);
    }

    private void UpdateVisible() => _model.SetVisible(IsVisible && WindowState != WindowState.Minimized);

    // ----- Words -----

    /// <summary>Puts every line that isn't bound to the view model on screen, in the language in use.</summary>
    private void ApplyWords()
    {
        NetsHeading.Text = Words.Get("networks");
        CoverText.Text = Words.Format("figuresCover", Words.Device(Device));
        SettingsLabel.Text = Words.Get("settings");
        Say(EarlierButton, "earlier", tip: true);
        Say(LaterButton, "later", tip: true);
        Say(Tabs, "period");
        (DayTab.Content, WeekTab.Content, MonthTab.Content, YearTab.Content) = (Words.Get("day"), Words.Get("week"), Words.Get("month"), Words.Get("year"));
        Odo.Unit = Words.Units[3];
        (DownLabel.Text, UpLabel.Text) = (Words.Get("down"), Words.Get("up"));
        (MinuteAgo.Text, RightNow.Text) = (Words.Get("minuteAgo"), Words.Get("rightNow"));
        Say(Trace, "speedSays", tip: true);
        (DownloadLabel.Text, UploadLabel.Text) = (Words.Get("download"), Words.Get("upload"));

        SettingsTitle.Text = Words.Get("settings");
        Say(SettingsCard, "settings");
        StartupSwitch.Content = Words.Get("startup.windows");
        (UpdateLabel.Text, UpdateHint.Text) = (Words.Get("checkUpdates"), Words.Get("checkHint"));
        Say(UpdateSwitch, "checkUpdates");
        LanguageLabel.Text = Words.Get("language");
        Say(LanguageTrack, "language");
        foreach (RadioButton choice in Languages.Children) choice.IsChecked = (string)choice.Tag == Words.Language;
        TourAgain.Content = Words.Get("tourAgain");
        FactsTitle.Text = Words.Get("factsTitle");
        Facts.ItemsSource = new[] { Words.Get("factDesk"), Words.Get("factRunning"), Words.Get("factGb"), Words.Format("factHistory", Words.Device(Device)) };
        VersionText.Text = _updates is null ? _model.VersionText : Words.Format("versionLine", _updates.Current);
        CloseSettings.Content = Words.Get("closeBtn");

        Say(LessButton, "less", tip: true);
        Say(MoreButton, "more", tip: true);
        Say(LimitBox, "amountSays");
        LimitUnit.Text = Words.Units[3];
        LimitTitle.Text = Words.Format("limitTitle", _model.SelectedChoice?.Name);
        LimitError.Text = Words.Format("amountError", 2.5.ToString(CultureInfo.CurrentCulture));
        NotifyHint.Text = Words.Get("notifyHint");
        (SaveLimit.Content, RemoveLimit.Content, CancelLimit.Content) = (Words.Get("save"), Words.Get("remove"), Words.Get("cancel"));

        ShowReadout();
        ShowUpdate();
        if (_tour >= 0) ShowTour();
    }

    private static void Say(DependencyObject element, string key, bool tip = false)
    {
        AutomationProperties.SetName(element, Words.Get(key));
        if (tip) ((FrameworkElement)element).ToolTip = Words.Get(key);
    }

    private async void OnLanguage(object sender, RoutedEventArgs e)
    {
        var code = (string)((FrameworkElement)sender).Tag;
        if (code == Words.Language) return;
        await _model.ChooseLanguageAsync(code);
        _updates?.Relabel();
        ApplyWords();
    }

    /// <summary>Changes the language as the row in Settings does.</summary>
    public void ChooseLanguage(string code)
    {
        foreach (RadioButton choice in Languages.Children) if ((string)choice.Tag == code) choice.IsChecked = true;
    }

    // ----- What follows the view model -----

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        var name = e.PropertyName; // null when everything is said again, in another language
        if (name is null or nameof(MainViewModel.Kind)) ShowKind();
        if (name is null or nameof(MainViewModel.AppRows)) ShowApps();
        if (name is null or nameof(MainViewModel.Kind) or nameof(MainViewModel.EmptyText)) ShowReadout();
        if (name is null or nameof(MainViewModel.LimitButtonText) or nameof(MainViewModel.CanSetLimit) or nameof(MainViewModel.ShowLimit)) ShowLimitBell();
        if (name is nameof(MainViewModel.NetworkRows)) KeepNetFocus();
    }

    private void ShowKind()
    {
        var tab = _model.Kind switch { PeriodKind.Day => DayTab, PeriodKind.Week => WeekTab, PeriodKind.Year => YearTab, _ => MonthTab };
        tab.IsChecked = true;
        Chart.Opens = _model.Kind != PeriodKind.Day; // hours open nothing
    }

    /// <summary>The programs read down the first column and then down the second.</summary>
    private void ShowApps()
    {
        var rows = _model.AppRows;
        var half = (rows.Count + 1) / 2;
        AppsLeft.ItemsSource = rows.Take(half).ToList();
        AppsRight.ItemsSource = rows.Skip(half).ToList();
    }

    /// <summary>The bell is on the button only while there is no limit yet.</summary>
    private void ShowLimitBell() => LimitBell.Visibility = _model.Limit is null ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The list is drawn again after each choice. The keyboard stays on the row it was on.</summary>
    private void KeepNetFocus()
    {
        if (_netFocus is not { } key) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (_netFocus != key || _sheet != Sheet.None || _tour >= 0 || Keyboard.FocusedElement is FrameworkElement { IsVisible: true } other && other != this) return;
            var row = _model.NetworkRows.FirstOrDefault(r => r.Key == key);
            if (row is not null && Nets.ItemContainerGenerator.ContainerFromItem(row) is ContentPresenter { } item && VisualTreeHelper.GetChildrenCount(item) > 0)
                (VisualTreeHelper.GetChild(item, 0) as UIElement)?.Focus();
        });
    }

    private void ShowUpdate()
    {
        UpdateCard.Visibility = _updates?.Title is null ? Visibility.Collapsed : Visibility.Visible;
        if (_updates is null) return;
        (UpdateTitle.Text, UpdateText.Text, UpdateButton.Content) = (_updates.Title ?? "", _updates.Text ?? "", _updates.ButtonText);
        var working = _updates.Stage is UpdateStage.Downloading or UpdateStage.Installing;
        (UpdateButton.Visibility, UpdateBar.Visibility) = working ? (Visibility.Collapsed, Visibility.Visible) : (Visibility.Visible, Visibility.Collapsed);
        UpdateBar.Down = _updates.Stage == UpdateStage.Installing ? 1 : Math.Clamp(_updates.Percent, 0, 100) / 100.0;
    }

    /// <summary>The line above the chart: the bar under the pointer or the keyboard, or else what selecting a bar does.</summary>
    private void ShowReadout()
    {
        var bar = _read;
        (ReadBar.Visibility, ReadHint.Visibility) = bar is { IsFuture: false } ? (Visibility.Visible, Visibility.Collapsed) : (Visibility.Collapsed, Visibility.Visible);
        ReadHint.Inlines.Clear();
        if (bar is null)
        {
            ReadHint.Text = _model.EmptyText is not null || _model.Kind == PeriodKind.Day ? ""
                : Words.For(Device, _model.Kind == PeriodKind.Year ? "hintMonth" : "hintDay");
        }
        else if (bar.IsFuture)
        {
            var (lead, rest) = Words.Lead(Words.Format("toCome", bar.FullLabel));
            var strong = new Run(lead) { FontWeight = FontWeights.SemiBold };
            strong.SetResourceReference(TextElement.ForegroundProperty, "Ink");
            ReadHint.Inlines.Add(strong);
            ReadHint.Inlines.Add(new Run(Words.Plain(rest)));
        }
        else
        {
            (ReadName.Text, ReadTotal.Text) = (bar.FullLabel, ByteText.Size(bar.Traffic.Total));
            (ReadDown.Text, ReadUp.Text) = (ByteText.Size(bar.Traffic.Received), ByteText.Size(bar.Traffic.Sent));
        }
    }

    // ----- What the buttons do -----

    private void OnUpdate(object sender, RoutedEventArgs e) => _ = _updates?.InstallAsync();
    private void OnUpdateSwitch(object sender, RoutedEventArgs e) { if (_updates is not null) _updates.IsEnabled = UpdateSwitch.IsChecked == true; }
    private void OnPeriodTab(object sender, RoutedEventArgs e) => _model.Kind = Enum.Parse<PeriodKind>((string)((FrameworkElement)sender).Tag);
    private void OnEarlier(object sender, RoutedEventArgs e) => _model.Step(-1);
    private void OnLater(object sender, RoutedEventArgs e) => _model.Step(1);
    private void OnBack(object sender, RoutedEventArgs e) => _model.GoToNow();
    private void OnBarOpened(object? sender, Bar bar) => _model.Open(bar);
    private void OnBarRead(object? sender, Bar? bar) { _read = bar; ShowReadout(); }
    private void OnMoreApps(object sender, RoutedEventArgs e) => _model.ToggleAllApps();

    private void OnNetworkRow(object sender, RoutedEventArgs e)
    {
        var row = (UsageRow)((FrameworkElement)sender).DataContext;
        _model.SelectNetwork(row.IsAll ? null : row.Key);
    }

    private void OnStartupSwitch(object sender, RoutedEventArgs e)
    {
        try { StartupEntry.Set(StartupSwitch.IsChecked == true); }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            StartupSwitch.IsChecked = StartupEntry.IsEnabled;
            MessageBox.Show(this, Words.Get("startup.blocked"), Edition.Name);
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && (_sheet != Sheet.None || _tour >= 0))
        {
            if (_sheet != Sheet.None) CloseSheet(); else EndTour();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    // ----- Settings and the limit: cards that open beside the button that asked for them -----

    private void OnSettings(object sender, RoutedEventArgs e) => OpenSettings();
    private void OnLimit(object sender, RoutedEventArgs e) => OpenLimit();
    private void OnCloseSheet(object sender, RoutedEventArgs e) => CloseSheet();
    private void OnScrim(object sender, MouseButtonEventArgs e) => CloseSheet();

    public void OpenSettings()
    {
        if (_tour >= 0) return;
        StartupSwitch.IsChecked = StartupEntry.IsEnabled;
        (UpdateSwitch.IsChecked, UpdateSwitch.IsEnabled) = (_updates?.IsEnabled ?? false, _updates is not null);
        Open(Sheet.Settings, StartupSwitch);
    }

    /// <param name="typed">For pictures: what to type into the box before pressing Save.</param>
    public void OpenLimit(string? typed = null)
    {
        if (_tour >= 0 || !_model.CanSetLimit) return;
        LimitTitle.Text = Words.Format("limitTitle", _model.SelectedChoice?.Name);
        LimitBox.Text = ((_model.Limit ?? 50 * ByteText.GB) / (double)ByteText.GB).ToString("0.###", CultureInfo.CurrentCulture);
        LimitError.Visibility = Visibility.Collapsed;
        RemoveLimit.Visibility = _model.Limit is null ? Visibility.Collapsed : Visibility.Visible;
        Open(Sheet.Limit, LimitBox);
        LimitBox.SelectAll();
        if (typed is null) return;
        LimitBox.Text = typed;
        OnSaveLimit(SaveLimit, new RoutedEventArgs());
    }

    private void Open(Sheet sheet, UIElement first)
    {
        _sheet = sheet;
        Scrim.Visibility = Visibility.Visible;
        SettingsCard.Visibility = sheet == Sheet.Settings ? Visibility.Visible : Visibility.Collapsed;
        LimitCard.Visibility = sheet == Sheet.Limit ? Visibility.Visible : Visibility.Collapsed;
        Root.UpdateLayout();
        PlaceSheet();
        first.Focus();
    }

    private void CloseSheet(bool refocus = true)
    {
        if (_sheet == Sheet.None) return;
        var back = _sheet == Sheet.Settings ? SettingsButton : LimitAnchor;
        _sheet = Sheet.None;
        Scrim.Visibility = SettingsCard.Visibility = LimitCard.Visibility = Visibility.Collapsed;
        if (refocus) back.Focus();
    }

    /// <summary>The button that opens the limit card: the one beside the hint, or the one under the scale.</summary>
    private Button LimitAnchor => _model.ShowLimit ? ChangeLimitButton : LimitButton;

    private void OnAmountBox(object sender, MouseButtonEventArgs e) { LimitBox.Focus(); e.Handled = true; }

    private void OnLess(object sender, RoutedEventArgs e) => StepLimit(-5);
    private void OnMore(object sender, RoutedEventArgs e) => StepLimit(5);

    /// <summary>To the next multiple of 5 GB that way, and never under 1 GB.</summary>
    private void StepLimit(int by)
    {
        var gb = ByteText.TryParseGB(LimitBox.Text, out var bytes) ? bytes / (double)ByteText.GB : 0;
        LimitBox.Text = Math.Max(1, by > 0 ? Math.Floor(gb / 5 + 1e-9) * 5 + by : Math.Ceiling(gb / 5 - 1e-9) * 5 + by).ToString("0.###", CultureInfo.CurrentCulture);
        LimitError.Visibility = Visibility.Collapsed;
    }

    private void OnLimitKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnSaveLimit(sender, e);
    }

    private async void OnSaveLimit(object sender, RoutedEventArgs e)
    {
        if (!ByteText.TryParseGB(LimitBox.Text, out var bytes))
        {
            LimitError.Visibility = Visibility.Visible;
            LimitBox.Focus();
            return;
        }
        await SetLimitAsync(bytes);
    }

    private async void OnRemoveLimit(object sender, RoutedEventArgs e) => await SetLimitAsync(null);

    private async Task SetLimitAsync(long? bytes)
    {
        CloseSheet();
        await _model.SetLimitAsync(bytes);
        // Saving can swap the button that opened the card for the other one. The keyboard goes with it.
        if (Keyboard.FocusedElement is not FrameworkElement { IsVisible: true } focused || focused == this) LimitAnchor.Focus();
    }

    // ----- The walkthrough: four stops on the first open, each on a real part of the window -----

    private void OnTourAgain(object sender, RoutedEventArgs e) => StartTour();
    private void OnTourSkip(object sender, RoutedEventArgs e) => EndTour();

    private void OnTourNext(object sender, RoutedEventArgs e)
    {
        if (_tour >= TourStops.Length - 1) { EndTour(); return; }
        _tour++;
        ShowTour();
    }

    private void OfferTour()
    {
        if (!IsVisible || _tourOffered || !OffersTour) return;
        _tourOffered = true;
        if (!_model.Remembers(TourSeen)) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => StartTour());
    }

    /// <summary>Starts the walkthrough on all networks, this month, which is what its words describe.</summary>
    public void StartTour(int stop = 0)
    {
        CloseSheet(refocus: false);
        _model.SelectNetwork(null);
        _model.Kind = PeriodKind.Month;
        _model.GoToNow();
        _tour = Math.Clamp(stop, 0, TourStops.Length - 1);
        ShowTour();
    }

    private void ShowTour()
    {
        var key = TourStops[_tour];
        var last = _tour == TourStops.Length - 1;
        TourTitle.Text = Words.Get($"tour{key}Title");
        TourText.Text = _tour switch { 0 => Words.Format("tourTotal", Words.Device(Device)), 3 => Words.For(Device, "tourChart"), _ => Words.Get("tour" + key) };
        (TourEnd.Text, TourEnd.Visibility) = (Words.Get("tourEnd"), last ? Visibility.Visible : Visibility.Collapsed);
        (SkipTour.Content, SkipTour.Visibility) = (Words.Get("skip"), last ? Visibility.Collapsed : Visibility.Visible);
        NextTour.Content = Words.Get(last ? "done" : "next");
        for (var i = 0; i < TourDots.Children.Count; i++) ((Border)TourDots.Children[i]).SetResourceReference(Border.BackgroundProperty, i <= _tour ? "Ink" : "Track");
        AutomationProperties.SetName(TourCard, Words.Get("tourSays"));
        AutomationProperties.SetName(TourDots, Words.Format("tourStep", _tour + 1, TourStops.Length));
        TourLayer.Visibility = Visibility.Visible;
        TourPart.BringIntoView(); // in a short window the part may be scrolled out of sight
        Root.UpdateLayout();
        PlaceTour();
        NextTour.Focus();
    }

    private void EndTour()
    {
        if (_tour < 0) return;
        _tour = -1;
        TourLayer.Visibility = Visibility.Collapsed;
        _model.Remember(TourSeen);
        (_model.Kind switch { PeriodKind.Day => DayTab, PeriodKind.Week => WeekTab, PeriodKind.Year => YearTab, _ => MonthTab }).Focus();
    }

    // ----- Fitting things to the window -----

    /// <summary>Runs after every layout. Each part only changes something when its answer changes, so this settles at once.</summary>
    private void Fit()
    {
        if (Root.ActualWidth <= 0) return;
        FitPanel();
        FitHeight();
        FitChart();
        PlaceSheet();
        PlaceTour();
    }

    /// <summary>In a narrow window the four periods go under the date, and the speed goes under the drums.</summary>
    private void FitPanel()
    {
        var room = Cluster.ActualWidth - Cluster.Padding.Left - Cluster.Padding.Right;
        if (room <= 0) return;
        var back = BackButton.Visibility == Visibility.Visible ? 140 : 0;
        var wrap = Stepper.DesiredSize.Width + back + Tabs.DesiredSize.Width - Tabs.Margin.Left > room + 8;
        if (wrap != (Grid.GetRow(Tabs) == 1))
        {
            (Tabs.HorizontalAlignment, Tabs.Margin) = wrap ? (HorizontalAlignment.Left, new Thickness(8, 8, 0, 0)) : (HorizontalAlignment.Right, new Thickness());
            Grid.SetRow(Tabs, wrap ? 1 : 0);
            Grid.SetColumn(Tabs, wrap ? 0 : 2);
            Grid.SetColumnSpan(Tabs, wrap ? 3 : 1);
        }
        var stack = room < Odo.ActualWidth + 48 + 210;
        if (stack != (Grid.GetRow(SpeedBlock) == 1))
        {
            SpeedBlock.Margin = stack ? new Thickness(0, 22, 0, 0) : new Thickness(48, 0, 0, 0);
            Grid.SetRow(SpeedBlock, stack ? 1 : 0);
            Grid.SetColumn(SpeedBlock, stack ? 0 : 1);
            Grid.SetColumnSpan(SpeedBlock, stack ? 2 : 1);
        }
    }

    /// <summary>
    /// In a window too short to show the page under the panel, the panel scrolls away with the page
    /// instead of staying put and leaving the page a sliver.
    /// </summary>
    private void FitHeight()
    {
        var cramped = MainScroll.ActualHeight - Cluster.ActualHeight < 260;
        if (cramped == _cramped) return;
        _cramped = cramped;
        MainScroll.VerticalScrollBarVisibility = cramped ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        PageScroll.VerticalScrollBarVisibility = cramped ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
    }

    /// <summary>
    /// The chart is as tall as the room left once the first rows of programs have theirs, within sensible bounds.
    /// So it gives up height when the panel above grows to show a limit, and the window still needs no scrolling.
    /// </summary>
    private void FitChart()
    {
        var rows = AppsLeft.Items.Count;
        var first = rows > 0 ? AppsLeft.ActualHeight / rows * Math.Min(rows, (_model.ProgramsShown + 1) / 2) : 0;
        var rest = PageStack.ActualHeight - Chart.ActualHeight - AppsLeft.ActualHeight + first;
        // When everything scrolls together there is no room to fit to, so the chart has its full height.
        var height = _cramped ? 206 : Math.Floor(Math.Clamp(PageScroll.ActualHeight - PageStack.Margin.Top - PageStack.Margin.Bottom - rest, 150, 206));
        if (Math.Abs(Chart.Height - height) >= 1) Chart.Height = height;
    }

    private Rect BoundsOf(FrameworkElement part) => part.TransformToAncestor(Root).TransformBounds(new(part.RenderSize));

    private void PlaceSheet()
    {
        if (_sheet == Sheet.None) return;
        var (card, anchor) = _sheet == Sheet.Settings ? (SettingsCard, SettingsButton) : (LimitCard, LimitAnchor);
        if (!anchor.IsVisible) return;
        double w = Root.ActualWidth, h = Root.ActualHeight;
        var max = Math.Max(160, h - 24);
        if (card.MaxHeight != max) card.MaxHeight = max;
        var a = BoundsOf(anchor);
        var top = _sheet == Sheet.Settings ? a.Top - card.ActualHeight - 10 : a.Bottom + 10;
        Move(card, Math.Clamp(a.Left, 12, Math.Max(12, w - card.Width - 12)), Math.Clamp(top, 12, Math.Max(12, h - card.ActualHeight - 12)));
    }

    private FrameworkElement TourPart => _tour switch { 0 => TotalBlock, 1 => Nets, 2 => PeriodBar, _ => ChartSection };

    private void PlaceTour()
    {
        if (_tour < 0) return;
        var part = TourPart;
        if (!part.IsVisible) return;
        const double pad = 8, gap = 14, edge = 16;
        double w = Root.ActualWidth, h = Root.ActualHeight, cw = TourCard.Width, ch = TourCard.ActualHeight;
        var r = BoundsOf(part);
        if (part == Nets) r.Intersect(BoundsOf(NetsScroll));
        if (r.IsEmpty) return;
        var hole = new Rect(new Point(Math.Max(4, r.Left - pad), Math.Max(4, r.Top - pad)), new Point(Math.Min(w - 4, r.Right + pad), Math.Min(h - 4, r.Bottom + pad)));
        // Not compared with the bounds of what was drawn: those are rounded, so on a scaled screen they never match and this would run forever.
        if (hole != _hole || TourDim.Data is null || _dimmed != new Size(w, h))
        {
            (_hole, _dimmed) = (hole, new(w, h));
            TourDim.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new(0, 0, w, h)), new RectangleGeometry(hole, 14, 14));
            (TourRing.Margin, TourRing.Width, TourRing.Height) = (new Thickness(hole.Left - 2, hole.Top - 2, 0, 0), hole.Width + 4, hole.Height + 4);
        }
        // Beside the networks, under everything else, and above the chart when there is no room under it.
        var (left, top) = _tour switch
        {
            1 => (hole.Right + gap, hole.Top),
            2 => (hole.Right - cw, hole.Bottom + gap),
            _ => (hole.Left, hole.Bottom + gap),
        };
        if (_tour == 3 && top + ch > h - edge) top = hole.Top - gap - ch;
        Move(TourCard, Math.Clamp(left, edge, Math.Max(edge, w - cw - edge)), Math.Clamp(top, edge, Math.Max(edge, h - ch - edge)));
    }

    private static void Move(UIElement card, double left, double top)
    {
        (left, top) = (Math.Round(left), Math.Round(top));
        if (!(Math.Abs(Canvas.GetLeft(card) - left) < 0.5)) Canvas.SetLeft(card, left);
        if (!(Math.Abs(Canvas.GetTop(card) - top) < 0.5)) Canvas.SetTop(card, top);
    }

    /// <summary>Colours the standard title bar like the panel. Windows 10 ignores this and keeps its own.</summary>
    private void PaintTitleBar()
    {
        var handle = new WindowInteropHelper(this).Handle;
        int panel = 0x3B3412, ink = 0xE2EFF3; // 0x00BBGGRR
        DwmSetWindowAttribute(handle, 35, ref panel, sizeof(int));
        DwmSetWindowAttribute(handle, 36, ref ink, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
