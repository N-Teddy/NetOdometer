using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NetOdometer.Core;
using NetOdometer.Shared.Controls;

namespace NetOdometer.Shared;

/// <summary>
/// Cards that open over the dashboard: Settings, the monthly limit, and on a TV the list of all apps and a new
/// version. A card opens beside its button on a computer, as a sheet from the bottom of a phone, and in the
/// middle of a TV. They are part of the screen itself, not windows of their own, so a remote can reach them.
/// </summary>
public partial class DashboardView
{
    private string? _card;
    private Control? _cardOwner, _cardFocus;
    private ScrollViewer? _cardScroller;
    private ItemsControl? _appsList;
    private DispatcherTimer? _toastTimer;
    // The card for a new version on a TV, while it is open.
    private TextBlock? _updateTitle, _updateSay;
    private ShareBar? _updateBar;
    private Button? _updateGo, _updateLater;
    private bool _updateShown, _cardByKeys;

    private bool IsTv => _form == Form.Tv;
    private bool IsPhone => _form == Form.Phone;
    private double RingRoom => IsTv ? 16 : 8; // a TV's rings are thicker and stand further out
    private NavigationMethod FocusMethod => IsTv ? NavigationMethod.Directional : _cardByKeys ? NavigationMethod.Tab : NavigationMethod.Pointer;

    private void OpenCard(string kind, Control content, Control? owner, Control? focus, double width = double.NaN)
    {
        // A ring is for someone using keys. After a click the focus moves just as well, without one.
        static bool Ringed(object? control) => control is Control c && c.Classes.Contains(":focus-visible");
        var byKeys = IsTv || Ringed(owner)
            || Layer.IsVisible && _card == kind && (_cardByKeys || Ringed(TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement())); // the same card, written again
        if (Layer.IsVisible) CloseCard(false);
        Chart.ClearRead();
        (_card, _cardOwner, _cardFocus, _cardByKeys) = (kind, owner, focus, byKeys);
        if (IsPhone) content = new StackPanel
        {
            Children = { new Border { Width = 40, Height = 4, CornerRadius = new(2), Margin = new(0, 0, 0, 18), HorizontalAlignment = HorizontalAlignment.Center, [!Border.BackgroundProperty] = Card.GetResourceObservable("Line").ToBinding() }, content },
        };
        // The scrolling part reaches a little past its contents, so the ring around a control at the edge is not cut off.
        Card.Child = _cardScroller = new ScrollViewer
        {
            Margin = new(-RingRoom), Content = new Border { Padding = new(RingRoom), Child = content },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        if (double.IsNaN(width) || IsPhone) Card.ClearValue(WidthProperty);
        else Card.Width = width;
        // On a computer the screen stays as it is around the card. A phone and a TV dim it.
        Scrim.Background = _form == Form.Desk ? Brushes.Transparent : new SolidColorBrush(Color.FromRgb(3, 12, 14), IsTv ? 0.74 : 0.62);
        Layer.IsVisible = true;
        PlaceCard();
        // A phone would cover the sheet with its keyboard, so there the amount is only focused when it is touched.
        if (focus is not null && !IsPhone) Dispatcher.UIThread.Post(() => focus.Focus(FocusMethod), DispatcherPriority.Loaded);
    }

    private void CloseCard(bool refocus = true)
    {
        if (!Layer.IsVisible) return;
        var had = Card.IsKeyboardFocusWithin;
        var (kind, owner, method) = (_card, _cardOwner, FocusMethod);
        Layer.IsVisible = false;
        Card.Child = null;
        (_card, _cardOwner, _cardFocus, _cardScroller, _appsList) = (null, null, null, null, null);
        (_updateTitle, _updateSay, _updateBar, _updateGo, _updateLater) = (null, null, null, null, null);
        if (kind == "apps" && _model.ShowAllApps) _model.ToggleAllApps();
        // The remote moved the focus into the card, so hand it back.
        if (refocus && (IsTv || had)) Dispatcher.UIThread.Post(() =>
        {
            var to = owner is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } ? owner : KindTab;
            to.Focus(method);
        }, DispatcherPriority.Loaded);
    }

    private void OnScrim(object? sender, PointerPressedEventArgs e) => CloseCard();

    /// <summary>On a computer a card opens next to the button that asked for it. Settings, at the foot of its column, opens upwards.</summary>
    private void PlaceCard()
    {
        if (!Layer.IsVisible) return;
        var (w, h) = (Root.Bounds.Width, Root.Bounds.Height);
        Card.MaxHeight = Math.Max(120, IsPhone ? h - 56 - _edges.Top : h - 24);
        if (_form != Form.Desk) { Card.Margin = default; return; }
        var size = SizeOf(Card, new(w, h));
        var at = _cardOwner?.TranslatePoint(default, Root) ?? default;
        var left = Math.Clamp(at.X, 12, Math.Max(12, w - size.Width - 12));
        var top = _card == "settings" ? at.Y - size.Height - 10 : at.Y + (_cardOwner?.Bounds.Height ?? 0) + 10;
        Place(Card, left, Math.Clamp(top, 12, Math.Max(12, h - size.Height - 12)));
    }

    // ---------- Building blocks ----------

    private Button Act(string text, bool solid, Action click)
    {
        var button = new Button { Classes = { "a", solid ? "solid" : "line", "act" }, Content = text };
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>The buttons at the foot of a card: in a row, or on a phone one under the other at full width.</summary>
    private Panel Actions(params Button[] buttons)
    {
        Panel panel = IsPhone ? new StackPanel { Spacing = 8 } : new WrapPanel { ItemSpacing = IsTv ? 14 : 8, LineSpacing = 8 };
        panel.Margin = new(0, IsTv ? 32 : 24, 0, 0);
        panel.Children.AddRange(buttons);
        return panel;
    }

    private static TextBlock Title(string text) => new() { Text = text, Classes = { "title" } };

    /// <summary>Each language under its own name, so it can be found by someone who reads no other.</summary>
    private Border LanguageChooser(Action<string> chosen)
    {
        var row = new UniformGrid { Rows = 1 };
        foreach (var (code, name) in Words.Languages)
        {
            var choice = new RadioButton { Classes = { "tab", "choice" }, Content = name, GroupName = "language", IsChecked = code == Words.Language, Tag = code };
            choice.Click += async (_, _) =>
            {
                if (code == Words.Language) return;
                await _model.ChooseLanguageAsync(code);
                chosen(code);
            };
            row.Children.Add(choice);
        }
        var box = new Border { Classes = { "tabs" }, Child = row };
        AutomationProperties.SetName(box, Words.Get("language"));
        return box;
    }

    private static RadioButton? ChosenLanguage(Border chooser) =>
        (chooser.Child as Panel)?.Children.OfType<RadioButton>().FirstOrDefault(b => (string?)b.Tag == Words.Language);

    // ---------- Settings ----------

    private void OnSettings(object? sender, RoutedEventArgs e) => OpenSettings(false);

    /// <param name="onLanguage">Put the focus back on the language, after it was changed and the card written again.</param>
    private void OpenSettings(bool onLanguage)
    {
        var main = new StackPanel();
        Control? first = null;

        if (_platform.CanStartAtLogin)
        {
            var startup = new ToggleButton { Classes = { "sw" }, Content = Words.Get("startup"), IsChecked = _platform.StartsAtLogin };
            var problem = new TextBlock { Classes = { "bad", "small" }, TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0), IsVisible = false };
            var setting = false;
            startup.IsCheckedChanged += (_, _) =>
            {
                if (setting) return;
                try { _platform.StartsAtLogin = startup.IsChecked == true; problem.IsVisible = false; }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    (problem.Text, problem.IsVisible) = (Words.Format("startup.failed", error.Message.Trim()), true);
                    setting = true;
                    startup.IsChecked = _platform.StartsAtLogin;
                    setting = false;
                }
            };
            main.Children.Add(startup);
            main.Children.Add(problem);
            first = startup;
        }

        if (_platform.HasUsageAccess is { } allowed)
        {
            Control state;
            if (allowed)
            {
                state = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center,
                    [!TextElement.ForegroundProperty] = Card.GetResourceObservable("Download").ToBinding(),
                    Children = { new Icon { Kind = "check", Size = 16, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = Words.Get("allowed"), FontWeight = FontWeight.Normal } },
                };
            }
            else
            {
                var allow = new Button { Classes = { "a", "line" }, Content = Words.Get("allow"), VerticalAlignment = VerticalAlignment.Center };
                allow.Click += (_, _) => { CloseCard(); AskAccess(); };
                (state, first) = (allow, first ?? allow);
            }
            DockPanel.SetDock(state, Avalonia.Controls.Dock.Right);
            main.Children.Add(new Border
            {
                MinHeight = IsTv ? 64 : 50, BorderThickness = new(0, 0, 0, 1), [!Border.BorderBrushProperty] = Card.GetResourceObservable("Line").ToBinding(),
                Child = new DockPanel { Children = { state, new TextBlock { Text = Words.Get("usageAccess"), Classes = { "label" }, VerticalAlignment = VerticalAlignment.Center } } },
            });
        }

        if (_platform.Updates is { } updates)
        {
            var check = new ToggleButton
            {
                Classes = { "sw" }, IsChecked = updates.IsEnabled, Padding = IsTv ? new(0, 14, 0, 16) : new(0, 10, 0, 12),
                Content = new StackPanel
                {
                    Spacing = 2,
                    Children = { new TextBlock { Text = Words.Get("checkUpdates") }, new TextBlock { Text = Words.Get("checkHint"), Classes = { "muted", "small" }, FontWeight = FontWeight.Normal, TextWrapping = TextWrapping.Wrap } },
                },
            };
            AutomationProperties.SetName(check, Words.Get("checkUpdates"));
            check.IsCheckedChanged += (_, _) => updates.IsEnabled = check.IsChecked == true;
            main.Children.Add(check);
            first ??= check;
        }

        // The app starts in the system's language. This row is for people who want another.
        var languages = LanguageChooser(_ => OpenSettings(true));
        main.Children.Add(new Border
        {
            Padding = IsTv ? new(0, 22, 0, 24) : new(0, 16, 0, 18), BorderThickness = new(0, 0, 0, 1), [!Border.BorderBrushProperty] = Card.GetResourceObservable("Line").ToBinding(),
            Child = new StackPanel { Spacing = IsTv ? 14 : 10, Children = { new TextBlock { Text = Words.Get("language"), Classes = { "label" } }, languages } },
        });
        first ??= ChosenLanguage(languages);

        var tour = new Button { Classes = { "a", "line" }, Content = Words.Get("tourAgain"), Height = IsTv ? 48 : IsPhone ? 46 : 38, Margin = new(0, IsTv ? 24 : 18, 0, 0), HorizontalAlignment = IsPhone ? HorizontalAlignment.Stretch : HorizontalAlignment.Left };
        tour.Click += (_, _) => { CloseCard(false); StartTour(); };
        main.Children.Add(tour);

        var facts = new StackPanel();
        facts.Children.Add(new TextBlock { Text = Words.Get("factsTitle"), Classes = { "h3" }, Margin = new(0, IsTv ? 30 : 24, 0, 10) });
        foreach (var fact in _platform.Facts())
        {
            var dash = new Border { Width = 5, Height = 1.5, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, IsTv ? 12 : 9, 0, 0), [!Border.BackgroundProperty] = Card.GetResourceObservable("Muted").ToBinding() };
            var text = new TextBlock { Text = fact, Classes = { "fact" } };
            Grid.SetColumn(text, 1);
            facts.Children.Add(new Grid { ColumnDefinitions = new("14,*"), Margin = new(0, 0, 0, IsTv ? 12 : 10), Children = { dash, text } });
        }
        var version = _platform.Updates is { } u ? Words.Format("versionLine", u.Current) : Words.Get("versionDemo");
        if (IsTv && _platform.Updates is { Title: { } title, Stage: UpdateStage.Offered or UpdateStage.Failed } offer)
        {
            // After Not now, the offer waits here.
            var go = new Button { Classes = { "a", "solid" }, Content = offer.ButtonText, VerticalAlignment = VerticalAlignment.Center, Margin = new(20, 0, 0, 0) };
            go.Click += (_, _) => { CloseCard(false); OpenUpdateCard(); _ = offer.InstallAsync(); };
            DockPanel.SetDock(go, Avalonia.Controls.Dock.Right);
            facts.Children.Add(new Border
            {
                Margin = new(0, 10, 0, 0), Padding = new(20, 16, 16, 16), CornerRadius = new(12), [!Border.BackgroundProperty] = Card.GetResourceObservable("Hover").ToBinding(),
                Child = new DockPanel
                {
                    Children = { go, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap }, new TextBlock { Text = version, Classes = { "muted" }, FontSize = 17 } } } },
                },
            });
        }
        else facts.Children.Add(new TextBlock { Text = version, Classes = { "muted", "small" }, Margin = new(0, IsTv ? 8 : 4, 0, 0), TextWrapping = TextWrapping.Wrap });

        var close = Act(Words.Get("closeBtn"), true, () => CloseCard());
        var heading = Title(Words.Get("settings"));
        var actions = Actions(close);
        Control content;
        if (IsTv)
        {
            // What can be changed on the left, what the figures mean on the right.
            var grid = new Grid { ColumnDefinitions = new("*,64,*"), RowDefinitions = new("Auto,Auto,Auto") };
            Grid.SetColumnSpan(heading, 3);
            Grid.SetRow(main, 1);
            (main.Margin, facts.Margin) = (new(0, 14, 0, 0), new(0, 0, 0, 0));
            Grid.SetRow(facts, 1);
            Grid.SetColumn(facts, 2);
            Grid.SetRow(actions, 2);
            Grid.SetColumnSpan(actions, 3);
            grid.Children.AddRange([heading, main, facts, actions]);
            content = grid;
        }
        else
        {
            main.Margin = new(0, 10, 0, 0);
            content = new StackPanel { Children = { heading, main, facts, actions } };
        }
        OpenCard("settings", content, SettingsButton, onLanguage ? ChosenLanguage(languages) : first ?? close, IsTv ? 1040 : 392);
    }

    // ---------- The monthly limit ----------

    private void OnLimitButton(object? sender, RoutedEventArgs e)
    {
        static string Show(double gb) => gb.ToString("0.###", Words.Culture);
        var now = _model.Limit is { } limit ? limit / (double)ByteText.GB : 50;
        // A remote has no keyboard, so on a TV the amount only moves with the two buttons.
        var input = IsTv ? null : new TextBox { Classes = { "amount" }, Text = Show(now) };
        var shown = IsTv ? new TextBlock { Classes = { "amount" }, Text = Show(now) } : null;
        if (input is not null)
        {
            TextInputOptions.SetContentType(input, TextInputContentType.Number);
            AutomationProperties.SetName(input, Words.Get("amountSays"));
        }
        string Draft() => (input is not null ? input.Text : shown!.Text) ?? "";
        var error = new TextBlock { Classes = { "bad" }, FontSize = IsTv ? 18 : 14, Margin = new(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap, IsVisible = false };

        // Less and more make this usable with a remote, and quicker with a thumb.
        Button Step(string drawing, string name, double by)
        {
            var button = new Button { Classes = { "a", "round" }, Content = new Icon { Kind = drawing, Size = 22 } };
            AutomationProperties.SetName(button, Words.Get(name));
            button.Click += (_, _) =>
            {
                var value = ByteText.TryParseGB(Draft(), out var bytes) ? bytes / (double)ByteText.GB : 0;
                var next = Show(Math.Max(1, by > 0 ? Math.Floor(value / 5 + 1e-9) * 5 + by : Math.Ceiling(value / 5 - 1e-9) * 5 + by));
                if (input is not null) input.Text = next; else shown!.Text = next;
                error.IsVisible = false;
            };
            return button;
        }
        var (less, more) = (Step("minus", "less", -5), Step("plus", "more", 5));

        var unit = new TextBlock { Text = Words.Units[3], Classes = { "muted" }, FontSize = IsTv ? 26 : 18, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center, Margin = new(IsTv ? 12 : 8, IsTv ? 14 : 8, 0, 0) };
        var box = new Border
        {
            Classes = { "amount" }, Margin = new(IsTv ? 22 : 12, 0),
            Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { (Control?)input ?? shown!, unit } },
        };
        if (input is not null) box.PointerPressed += (_, _) => input.Focus();
        Grid.SetColumn(box, 1);
        Grid.SetColumn(more, 2);
        var amount = new Grid { ColumnDefinitions = new("Auto,*,Auto"), Margin = new(0, IsTv ? 28 : 20, 0, 0), Children = { less, box, more } };

        var hint = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 7, Margin = new(0, IsTv ? 20 : 14, 0, 0),
            Children = { new Icon { Kind = "bell", Size = IsTv ? 20 : 15, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = Words.Get("notifyHint"), Classes = { "muted", "small" }, TextWrapping = TextWrapping.Wrap } },
        };

        async void Save()
        {
            if (!ByteText.TryParseGB(Draft(), out var bytes))
            {
                (error.Text, error.IsVisible) = (Words.Format("amountError", 2.5.ToString(Words.Culture)), true);
                return;
            }
            CloseCard();
            await _model.SetLimitAsync(bytes);
            _platform.LimitSaved();
        }
        if (input is not null) input.KeyDown += (_, k) => { if (k.Key == Key.Enter) { k.Handled = true; Save(); } };

        var buttons = new List<Button> { Act(Words.Get("save"), true, Save) };
        if (_model.Limit is not null) buttons.Add(Act(Words.Get("remove"), false, async () => { CloseCard(); await _model.SetLimitAsync(null); }));
        buttons.Add(Act(Words.Get("cancel"), false, () => CloseCard()));

        var content = new StackPanel { Children = { Title(Words.Format("limitTitle", _model.SelectedChoice?.Name)), amount, error, hint, Actions([.. buttons]) } };
        OpenCard("limit", content, LimitButton, IsTv ? more : input);
        if (input is not null) Dispatcher.UIThread.Post(() => { if (input.IsFocused) input.SelectAll(); }, DispatcherPriority.Background);
    }

    // ---------- A TV: all the apps ----------

    private void OnAllApps(object? sender, RoutedEventArgs e)
    {
        if (!_model.ShowAllApps) _model.ToggleAllApps();
        _appsList = null;
        var list = new ItemsControl
        {
            ItemTemplate = (IDataTemplate)Resources["AppRow"]!, ItemsSource = _model.AppRows, Margin = new(0, 20, 0, 0),
            ItemsPanel = new FuncTemplate<Panel?>(() => new ColumnsPanel { Columns = 2, ColumnGap = 56 }),
        };
        var close = Act(Words.Get("closeBtn"), true, () => CloseCard());
        var content = new StackPanel
        {
            Children = { Title(_model.AllAppsText ?? _model.ProgramsTitle), new TextBlock { Text = _model.Title, Classes = { "muted", "small" }, Margin = new(0, 6, 0, 0) }, list, Actions(close) },
        };
        OpenCard("apps", content, AllAppsButton, close, 920);
        _appsList = list;
    }

    // ---------- A TV: a new version ----------

    /// <summary>
    /// A TV has no height to spare above the chart. There the offer is a card over the screen, once,
    /// and after Not now a line in Settings, marked by a dot on the Settings button.
    /// </summary>
    private void ShowUpdateCard()
    {
        var updates = _platform.Updates;
        if (_card == "update")
        {
            if (updates?.Title is null) { CloseCard(); return; }
            var working = updates.Stage is UpdateStage.Downloading or UpdateStage.Installing;
            var had = _updateGo!.IsFocused;
            (_updateTitle!.Text, _updateSay!.Text) = (updates.Title, updates.Text);
            (_updateBar!.IsVisible, _updateBar.Share) = (working, updates.Stage == UpdateStage.Installing ? 1 : Math.Max(0, updates.Percent) / 100.0);
            (_updateGo.IsVisible, _updateGo.Content) = (!working, updates.ButtonText);
            _updateLater!.Content = Words.Get(working ? "closeBtn" : "notNow");
            // While it downloads the card stays up, with the ring on Close.
            if (had && working) _updateLater.Focus(NavigationMethod.Directional);
            else if (!working && _updateLater.IsFocused && updates.Stage == UpdateStage.Failed) _updateGo.Focus(NavigationMethod.Directional);
            return;
        }
        if (!IsTv || !_started || _updateShown || updates?.Stage != UpdateStage.Offered) return;
        if (Layer.IsVisible || TourLayer.IsVisible || AccessScreen.IsVisible) return; // it will be offered when they are out of the way
        OpenUpdateCard();
    }

    private void OpenUpdateCard()
    {
        if (_platform.Updates is not { Title: not null } updates) return;
        _updateShown = true;
        var title = Title(updates.Title);
        var say = new TextBlock { Text = updates.Text, Classes = { "muted" }, FontSize = 21, Margin = new(0, 14, 0, 0), TextWrapping = TextWrapping.Wrap };
        var bar = new ShareBar { Height = 8, Radius = 4, Margin = new(0, 26, 0, 0), IsVisible = false, [!ShareBar.FillProperty] = Card.GetResourceObservable("Download").ToBinding(), [!ShareBar.TrackProperty] = Card.GetResourceObservable("Track").ToBinding() };
        var go = Act(updates.ButtonText, true, () => _ = updates.InstallAsync());
        var later = Act(Words.Get("notNow"), false, () => CloseCard());
        OpenCard("update", new StackPanel { Children = { title, say, bar, Actions(go, later) } }, SettingsButton, go, 720);
        (_updateTitle, _updateSay, _updateBar, _updateGo, _updateLater) = (title, say, bar, go, later);
        ShowUpdateCard();
    }

    // ---------- A short message ----------

    private void ShowToast(string text)
    {
        (ToastText.Text, Toast.IsVisible) = (text, true);
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer(TimeSpan.FromSeconds(5), DispatcherPriority.Background, (_, _) => { Toast.IsVisible = false; _toastTimer?.Stop(); });
        _toastTimer.Start();
    }
}
