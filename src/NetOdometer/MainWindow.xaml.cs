using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using NetOdometer.Core;

namespace NetOdometer;

internal partial class MainWindow : Window
{
    private readonly MainViewModel _model;
    private readonly Updates? _updates;

    public MainWindow(MainViewModel model, Updates? updates)
    {
        InitializeComponent();
        DataContext = _model = model;
        model.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.Kind)) ShowKind(); };
        ShowKind();
        _updates = updates;
        if (updates is not null) updates.PropertyChanged += (_, _) => ShowUpdate();
        ShowUpdate();
        IsVisibleChanged += (_, _) => UpdateVisible();
        StateChanged += (_, _) => UpdateVisible();
        SettingsButton.Checked += (_, _) => SettingsPopup.IsOpen = true;
        LimitButton.Checked += (_, _) => LimitPopup.IsOpen = true;
        SourceInitialized += (_, _) => PaintTitleBar();
        // Tall enough for the programs list where the screen allows it.
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 24);
    }

    /// <summary>Set when the app is really quitting; otherwise closing only hides the window.</summary>
    public bool IsExiting { get; set; }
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

    private void ShowUpdate()
    {
        UpdateCard.Visibility = _updates?.Title is null ? Visibility.Collapsed : Visibility.Visible;
        (UpdateTitle.Text, UpdateText.Text, UpdateButton.IsEnabled) = (_updates?.Title ?? "", _updates?.Text ?? "", _updates?.IsBusy != true);
    }

    private void OnUpdate(object sender, RoutedEventArgs e) => _ = _updates?.InstallAsync();
    private void OnUpdateSwitch(object sender, RoutedEventArgs e) { if (_updates is not null) _updates.IsEnabled = UpdateSwitch.IsChecked == true; }

    private void UpdateVisible() => _model.SetVisible(IsVisible && WindowState != WindowState.Minimized);

    private void ShowKind()
    {
        var tab = _model.Kind switch { PeriodKind.Day => DayTab, PeriodKind.Week => WeekTab, PeriodKind.Year => YearTab, _ => MonthTab };
        tab.IsChecked = true;
    }

    private void OnPeriodTab(object sender, RoutedEventArgs e) => _model.Kind = Enum.Parse<PeriodKind>((string)((FrameworkElement)sender).Tag);
    private void OnEarlier(object sender, RoutedEventArgs e) => _model.Step(-1);
    private void OnLater(object sender, RoutedEventArgs e) => _model.Step(1);
    private void OnBarOpened(object? sender, Bar bar) => _model.Open(bar);
    private void OnMoreApps(object sender, RoutedEventArgs e) => _model.ToggleAllApps();

    private void OnNetworkRow(object sender, RoutedEventArgs e)
    {
        var row = (UsageRow)((FrameworkElement)sender).DataContext;
        _model.SelectNetwork(row.IsSelected ? null : row.Key);
    }

    private void OnPopupClosed(object? sender, EventArgs e)
    {
        // Pressing the button closes its popup first. Unchecking on the next turn keeps that press from reopening it.
        var button = sender == SettingsPopup ? SettingsButton : LimitButton;
        if (button.IsMouseOver && Mouse.LeftButton == MouseButtonState.Pressed) return;
        button.IsChecked = false;
    }

    private void OnSettingsOpened(object? sender, EventArgs e)
    {
        StartupSwitch.IsChecked = StartupEntry.IsEnabled;
        (UpdateSwitch.IsChecked, UpdateSwitch.IsEnabled) = (_updates?.IsEnabled ?? false, _updates is not null);
        VersionText.Text = $"Version {_updates?.Current.ToString() ?? "with made-up data"}";
        StartupSwitch.Focus();
    }

    private void OnStartupSwitch(object sender, RoutedEventArgs e)
    {
        try { StartupEntry.Set(StartupSwitch.IsChecked == true); }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            StartupSwitch.IsChecked = StartupEntry.IsEnabled;
            MessageBox.Show(this, "This PC doesn't allow changing startup programs. Its administrator may have blocked it.", "NetOdometer");
        }
    }

    private void OnLimitOpened(object? sender, EventArgs e)
    {
        LimitTitle.Text = $"Monthly limit for {_model.SelectedChoice?.Name}";
        LimitBox.Text = _model.Limit is { } limit ? (limit / (double)ByteText.GB).ToString("0.###", CultureInfo.CurrentCulture) : "";
        LimitError.Text = "";
        RemoveLimit.Visibility = _model.Limit is null ? Visibility.Collapsed : Visibility.Visible;
        LimitBox.Focus();
        LimitBox.SelectAll();
    }

    private void OnLimitKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnSaveLimit(sender, e);
    }

    private async void OnSaveLimit(object sender, RoutedEventArgs e)
    {
        if (!ByteText.TryParseGB(LimitBox.Text, out var bytes))
        {
            LimitError.Text = $"Enter the limit as a number of GB, such as {2.5.ToString(CultureInfo.CurrentCulture)}.";
            return;
        }
        LimitPopup.IsOpen = false;
        await _model.SetLimitAsync(bytes);
    }

    private async void OnRemoveLimit(object sender, RoutedEventArgs e)
    {
        LimitPopup.IsOpen = false;
        await _model.SetLimitAsync(null);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape) SettingsPopup.IsOpen = LimitPopup.IsOpen = false;
        base.OnPreviewKeyDown(e);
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
