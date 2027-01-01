using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NetOdometer.Core;
using NetOdometer.Shared.Controls;

namespace NetOdometer.Shared;

/// <summary>
/// What a newcomer is shown: on Android the screen that asks for usage access, then four stops around the
/// dashboard, each with a ring around the part it talks about and a card beside it.
/// </summary>
public partial class DashboardView
{
    private static readonly string[] Stops = ["Total", "Nets", "Period", "Chart"];
    private int _stop;
    private Button? _tourNext, _accessGo;
    private TextBlock? _accessNote;
    private bool _help;
    private bool? _hadAccess;
    private bool _wentForAccess; // Android's settings were opened from here, and the person hasn't been back yet

    // ---------- The walkthrough ----------

    private void StartTour()
    {
        if (Layer.IsVisible) CloseCard(false);
        Chart.ClearRead();
        // It talks about the screen as it first opens: every network, this month.
        _model.SelectNetwork(null);
        _model.Kind = PeriodKind.Month;
        _model.GoToNow();
        _stop = 0;
        TourLayer.IsVisible = true;
        ShowStop();
    }

    private void ShowStop()
    {
        if (!TourLayer.IsVisible) return;
        var key = Stops[_stop];
        var last = _stop == Stops.Length - 1;
        var device = _platform.Device;
        var text = key switch
        {
            "Total" => Words.Format("tourTotal", Words.Device(device)),
            "Chart" => Words.For(device, "tourChart"),
            _ => Words.Get("tour" + key),
        };

        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = Words.Get($"tour{key}Title"), FontSize = IsTv ? 28 : 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = text, FontSize = IsTv ? 21 : 16, Margin = new(0, IsTv ? 12 : 8, 0, 0), TextWrapping = TextWrapping.Wrap });
        if (last && !IsTv) body.Children.Add(new TextBlock { Text = Words.Get("tourEnd"), Classes = { "muted" }, FontSize = 14, Margin = new(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });

        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = IsTv ? 7 : 5, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < Stops.Length; i++)
        {
            var dot = new Border { Classes = { "tourdot" } };
            dot.Classes.Set("on", i <= _stop);
            dots.Children.Add(dot);
        }
        AutomationProperties.SetName(dots, Words.Format("tourStep", _stop + 1, Stops.Length));

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = IsTv ? 14 : 8 };
        if (!last)
        {
            var skip = new Button { Classes = { "a", "line" }, Content = Words.Get("skip") };
            skip.Click += (_, _) => EndTour();
            buttons.Children.Add(skip);
        }
        var next = new Button { Classes = { "a", "solid" }, Content = Words.Get(last ? "done" : "next") };
        next.Click += (_, _) =>
        {
            if (_stop >= Stops.Length - 1) { EndTour(); return; }
            _stop++;
            ShowStop();
        };
        buttons.Children.Add(next);
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Right);
        body.Children.Add(new DockPanel { Margin = new(0, IsTv ? 28 : 22, 0, 0), Children = { buttons, dots } });

        (Hole.Radius, Hole.Ring, Hole.Dim) = IsTv ? (18, 3, 0.74) : (14, 2, 0.7);
        TourCard.Child = body;
        _tourNext = next;
        AutomationProperties.SetName(TourCard, Words.Get("tourSays"));
        PlaceTour();
        Dispatcher.UIThread.Post(() => { if (_tourNext == next) next.Focus(IsTv ? NavigationMethod.Directional : NavigationMethod.Pointer); }, DispatcherPriority.Loaded);
    }

    /// <summary>The part of the screen a stop is about, in whichever layout is in use.</summary>
    private Control TourPart() => Stops[_stop] switch
    {
        "Total" => _form == Form.Desk ? DeskTotalArea : TotalBlock,
        "Nets" => NetList,
        "Period" => _form switch { Form.Phone => Dock, Form.Tv => TvPeriod, _ => DeskBar },
        _ => IsTv ? Chart : ChartSection,
    };

    private void PlaceTour()
    {
        if (!TourLayer.IsVisible || TourCard.Child is null) return;
        var (w, h) = (Root.Bounds.Width, Root.Bounds.Height);
        if (w <= 0 || h <= 0) return;
        var (edge, gap, pad) = IsTv ? (48.0, 22.0, 14.0) : (16.0, 14.0, 8.0);
        var width = IsPhone ? Math.Max(200, w - 32) : IsTv ? 560 : 344;
        if (TourCard.Width != width) TourCard.Width = width;
        var card = SizeOf(TourCard, new(w, h));
        var part = TourPart();
        if (!part.IsEffectivelyVisible || part.TranslatePoint(default, Root) is not { } at)
        {
            Hole.Hole = null;
            Place(TourCard, (w - card.Width) / 2, (h - card.Height) / 2);
            return;
        }

        var (key, form) = (Stops[_stop], _form);
        var side = (key, form) switch
        {
            ("Nets", Form.Desk or Form.Tv) => "right",
            ("Period" or "Chart", Form.Phone) or ("Chart", Form.Tv) => "above",
            _ => "below",
        };
        var atEnd = key == "Period" && form != Form.Phone || key == "Chart" && form == Form.Tv;

        // On a phone the page slides so that the part and its card are both in view.
        var top = at.Y;
        if (IsPhone && PhoneScroller.IsVisualAncestorOf(part))
        {
            var unscrolled = at.Y + PhoneScroller.Offset.Y;
            var most = Math.Max(0, PhoneScroller.Extent.Height - PhoneScroller.Viewport.Height);
            var want = side == "above" ? Math.Clamp(unscrolled - (_edges.Top + edge + card.Height + gap + pad), 0, most) : 0;
            if (Math.Abs(PhoneScroller.Offset.Y - want) > 0.5) PhoneScroller.Offset = new(0, want);
            top = unscrolled - want;
        }

        var (x1, y1) = (Math.Max(4, at.X - pad), Math.Max(4, top - pad));
        var (x2, y2) = (Math.Min(w - 4, at.X + part.Bounds.Width + pad), Math.Min(h - 4, top + part.Bounds.Height + pad));
        Hole.Hole = new Rect(x1, y1, Math.Max(0, x2 - x1), Math.Max(0, y2 - y1));

        var left = side == "right" ? x2 + gap : atEnd ? x2 - card.Width : x1;
        var y = side == "right" ? y1 : side == "above" ? y1 - gap - card.Height : y2 + gap;
        Place(TourCard,
            Math.Clamp(left, edge + _edges.Left, Math.Max(edge + _edges.Left, w - card.Width - edge - _edges.Right)),
            Math.Clamp(y, edge + _edges.Top, Math.Max(edge + _edges.Top, h - card.Height - edge - _edges.Bottom)));
    }

    /// <summary>The size a card takes, whatever margin it was placed with before.</summary>
    private static Size SizeOf(Border card, Size room)
    {
        if (card.IsMeasureValid && card.IsArrangeValid && card.Bounds is { Width: > 0, Height: > 0 }) return card.Bounds.Size;
        var margin = card.Margin;
        card.Margin = default;
        card.Measure(room);
        var size = card.DesiredSize;
        card.Margin = margin;
        return size;
    }

    private static void Place(Border card, double left, double top)
    {
        var margin = new Thickness(Math.Round(left), Math.Round(top), 0, 0);
        if (card.Margin != margin) card.Margin = margin;
    }

    /// <summary>Back goes one stop back. From the first stop it leaves the walkthrough.</summary>
    private void TourBack()
    {
        if (_stop == 0) { EndTour(); return; }
        _stop--;
        ShowStop();
    }

    private void EndTour()
    {
        if (!TourLayer.IsVisible) return;
        TourLayer.IsVisible = false;
        TourCard.Child = null;
        (Hole.Hole, _tourNext) = (null, null);
        _model.Remember(TourSeen);
        if (IsPhone) PhoneScroller.Offset = default;
        Dispatcher.UIThread.Post(() =>
        {
            KindTab.Focus(IsTv ? NavigationMethod.Directional : NavigationMethod.Pointer);
            ShowUpdate(); // a new version waited for this to be out of the way
        }, DispatcherPriority.Loaded);
    }

    // ---------- Android: usage access ----------

    /// <summary>
    /// Call when the app comes back to the front: the person may have been in Android's settings.
    /// Shows or takes away the request, and says so when access has just been given.
    /// </summary>
    public void RefreshAccess()
    {
        var has = _platform.HasUsageAccess;
        var given = _hadAccess == false && has == true;
        _hadAccess = has;
        AccessCard.IsVisible = has == false;
        TvAppsRow.IsVisible = has != false; // with no access there are no apps to list, and the request takes their row
        if (has == false && !AccessScreen.IsVisible && !_model.Remembers(AccessAsked)) ShowAccessScreen();
        else if (has != false && AccessScreen.IsVisible) LeaveAccessScreen();
        if (given && IsPhone) ShowToast(Words.Get("accessOn"));
        // Some TVs open an empty page that closes by itself, which looks like a settings screen from here.
        if (_wentForAccess && has == false && IsTv)
        {
            if (!AccessScreen.IsVisible) ShowAccessScreen();
            ShowAccessNote("stillNoAccess");
        }
        _wentForAccess = false;
    }

    private void OnAccess(object? sender, RoutedEventArgs e) => AskAccess();

    private void AskAccess()
    {
        if (_wentForAccess = _platform.OpenUsageAccess()) return;
        // Some TVs have no such screen. The first screen says what to do then.
        if (IsTv) { ShowAccessScreen(); ShowAccessNote("noAccessScreen"); }
        else ShowToast(Words.Get("noAccessScreen"));
    }

    private void ShowAccessNote(string why)
    {
        if (_accessNote is null) return;
        (_accessNote.Text, _accessNote.IsVisible) = (Words.Get(why), true);
    }

    private void LeaveAccessScreen()
    {
        AccessScreen.IsVisible = false;
        AccessScreen.Child = null;
        (_accessGo, _accessNote) = (null, null);
        if (!_started) return;
        if (!_model.Remembers(TourSeen)) StartTour();
        else if (IsTv) Dispatcher.UIThread.Post(() => FirstFocus()?.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
        ShowUpdate();
    }

    /// <summary>The first thing a new Android installation shows: what is asked for, why, and how to give it.</summary>
    private void ShowAccessScreen(bool onLanguage = false)
    {
        var device = Words.Device(_platform.Device);
        var tv = IsTv;
        IObservable<object?> Colour(string name) => AccessScreen.GetResourceObservable(name);

        // The language comes first: this screen asks for something, and has to be understood to be answered.
        var languages = LanguageChooser(_ => ShowAccessScreen(true));
        (languages.HorizontalAlignment, languages.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Top);

        var mark = new Icon { Kind = "mark", Size = tv ? 68 : 56, HorizontalAlignment = HorizontalAlignment.Left };
        var title = new TextBlock { Text = Words.Format("accessTitle", device), FontSize = tv ? 38 : 27, FontWeight = FontWeight.SemiBold, LineHeight = tv ? 44 : 32, TextWrapping = TextWrapping.Wrap, Margin = new(0, tv ? 28 : 24, 0, 0) };
        var why = new TextBlock { Text = Words.Format("accessWhy", device), Classes = { "muted" }, FontSize = tv ? 21 : 16, TextWrapping = TextWrapping.Wrap, Margin = new(0, tv ? 18 : 12, 0, 0) };

        var steps = new StackPanel { Spacing = tv ? 20 : 12 };
        for (var i = 1; i <= 3; i++)
        {
            var size = tv ? 40 : 28;
            var number = new Border
            {
                Width = size, Height = size, CornerRadius = new(size / 2.0), BorderThickness = new(1), VerticalAlignment = VerticalAlignment.Center,
                [!Border.BorderBrushProperty] = Colour("Line").ToBinding(),
                Child = new TextBlock { Text = i.ToString(), FontSize = tv ? 19 : 14, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            var say = new TextBlock { Text = Words.Get($"accessStep{i}"), FontSize = tv ? 22 : 16, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new(tv ? 16 : 12, 0, 0, 0) };
            Grid.SetColumn(say, 1);
            steps.Children.Add(new Grid { ColumnDefinitions = new("Auto,*"), Children = { number, say } });
        }

        var go = new Button { Classes = { "a", "solid" }, Content = Words.Get("openSettings"), Height = tv ? 52 : 50, FontSize = tv ? 21 : 16 };
        var later = new Button { Classes = { "a", "line" }, Content = Words.Get("notNow"), Height = tv ? 52 : 50, FontSize = tv ? 21 : 16 };
        if (tv) (later.Padding, later.CornerRadius) = (new(26, 0), new(10));
        var note = new TextBlock { Classes = { "muted" }, FontSize = tv ? 18 : 14, TextWrapping = TextWrapping.Wrap, Margin = new(0, 12, 0, 0), IsVisible = false };
        go.Click += (_, _) =>
        {
            _model.Remember(AccessAsked);
            _wentForAccess = _platform.OpenUsageAccess();
            if (!_wentForAccess) ShowAccessNote("noAccessScreen");
        };
        later.Click += (_, _) =>
        {
            _model.Remember(AccessAsked);
            LeaveAccessScreen();
        };
        var foot = new TextBlock { Text = Words.Get("accessFoot"), Classes = { "muted" }, FontSize = tv ? 18 : 13.5, TextWrapping = TextWrapping.Wrap };

        Control content;
        if (tv)
        {
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new(0, 36, 0, 0), Children = { go, later } };
            foot.Margin = new(0, 18, 0, 0);
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { mark, title, why, actions, foot, note } };
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { steps } };
            if (_platform.AccessCommand is { } command)
            {
                right.Children.Add(new Border
                {
                    Margin = new(0, 36, 0, 0), Padding = new(0, 24, 0, 0), BorderThickness = new(0, 1, 0, 0), [!Border.BorderBrushProperty] = Colour("Line").ToBinding(),
                    Child = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = Words.Get("adb"), Classes = { "muted" }, FontSize = 18, TextWrapping = TextWrapping.Wrap },
                            new Border
                            {
                                Margin = new(0, 10, 0, 0), Padding = new(14, 12), CornerRadius = new(8), [!Border.BackgroundProperty] = Colour("PanelDeep").ToBinding(),
                                Child = new SelectableTextBlock { Text = command, FontFamily = new("Consolas, Menlo, monospace"), FontSize = 15, LineHeight = 22, TextWrapping = TextWrapping.Wrap },
                            },
                        },
                    },
                });
            }
            Grid.SetColumn(right, 2);
            languages.Margin = new(0, 24, 36, 0);
            content = new Panel { Children = { new Grid { ColumnDefinitions = new("*,80,*"), Margin = new(96, 0), Children = { left, right } }, languages } };
        }
        else
        {
            // What the switch looks like in Android's own settings.
            var knob = new Ellipse { Width = 18, Height = 18, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(21, 0, 0, 0) };
            var picture = new Panel { Width = 42, Height = 24, VerticalAlignment = VerticalAlignment.Center, Children = { new Border { CornerRadius = new(12), [!Border.BackgroundProperty] = Colour("Download").ToBinding() }, knob } };
            DockPanel.SetDock(picture, Avalonia.Controls.Dock.Right);
            var icon = new Icon { Kind = "mark", Size = 34, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) };
            DockPanel.SetDock(icon, Avalonia.Controls.Dock.Left);
            var row = new Border
            {
                Margin = new(0, 22, 0, 0), Padding = new(14, 12), CornerRadius = new(12), [!Border.BackgroundProperty] = Colour("PanelDeep").ToBinding(),
                Child = new DockPanel
                {
                    Children =
                    {
                        icon, picture,
                        new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = Edition.Name, FontWeight = FontWeight.Medium }, new TextBlock { Text = Words.Get("accessPermit"), Classes = { "muted" }, FontSize = 13, TextWrapping = TextWrapping.Wrap } } },
                    },
                },
            };
            AutomationProperties.SetAccessibilityView(row, AccessibilityView.Raw);

            (go.HorizontalAlignment, later.HorizontalAlignment) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch);
            var actions = new StackPanel { Spacing = 8, Margin = new(0, 28, 0, 0), Children = { go, later } };
            (foot.Margin, foot.TextAlignment) = (new(0, 12, 0, 0), TextAlignment.Center);
            note.TextAlignment = TextAlignment.Center;

            // Android 13 and later lock the switch for apps from outside the Play Store. The way round is one press away.
            var help = new TextBlock { Text = Words.Get("greyedHelp"), Classes = { "muted" }, FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0), IsVisible = _help };
            var greyed = new Button
            {
                Classes = { "a", "link" }, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 14, 0, 0),
                Content = new TextBlock { Text = Words.Get("greyed"), TextDecorations = TextDecorations.Underline },
            };
            greyed.Click += (_, _) => help.IsVisible = _help = !_help;

            steps.Margin = new(0, 24, 0, 0);
            languages.Margin = new(0, 8, 0, 0);
            var column = new StackPanel
            {
                MaxWidth = 520, Margin = new(24 + _edges.Left, 30 + _edges.Top, 24 + _edges.Right, 10 + _edges.Bottom),
                Children = { new Panel { Children = { mark, languages } }, title, why, steps, row, actions, foot, note, greyed, help },
            };
            content = new ScrollViewer { Content = column, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden };
        }

        if (Layer.IsVisible) CloseCard(false);
        (_accessGo, _accessNote) = (go, note);
        AccessScreen.Child = content;
        AccessScreen.IsVisible = true;
        if (tv || onLanguage)
            Dispatcher.UIThread.Post(() => ((Control?)(onLanguage ? ChosenLanguage(languages) : null) ?? go).Focus(tv ? NavigationMethod.Directional : NavigationMethod.Pointer), DispatcherPriority.Loaded);
    }
}
