using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using NetOdometer.Core;

namespace NetOdometer.Shared.Controls;

/// <summary>
/// Stacked download and upload bars. Pointing at a bar, or walking along them with the arrow keys or a remote,
/// reads it: the bar is marked and <see cref="ReadChanged"/> lets the screen say its figures in a line of text,
/// so nothing hides in a tooltip. Selecting a bar opens it.
/// </summary>
public sealed class UsageChart : Control
{
    private const double TopSpace = 8;

    public static readonly StyledProperty<IReadOnlyList<Bar>?> BarsProperty = AvaloniaProperty.Register<UsageChart, IReadOnlyList<Bar>?>(nameof(Bars));
    public static readonly StyledProperty<ChartReference?> ReferenceProperty = AvaloniaProperty.Register<UsageChart, ChartReference?>(nameof(Reference));
    public static readonly StyledProperty<IBrush?> DownloadBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(DownloadBrush));
    public static readonly StyledProperty<IBrush?> UploadBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(UploadBrush));
    public static readonly StyledProperty<IBrush?> InkBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(InkBrush));
    public static readonly StyledProperty<IBrush?> MutedBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(MutedBrush));
    public static readonly StyledProperty<IBrush?> LineBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(LineBrush));
    public static readonly StyledProperty<IBrush?> HoverBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(HoverBrush));
    public static readonly StyledProperty<IBrush?> PageBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(PageBrush));
    public static readonly StyledProperty<double> TextSizeProperty = AvaloniaProperty.Register<UsageChart, double>(nameof(TextSize), 12.5);
    public static readonly StyledProperty<double> LabelHeightProperty = AvaloniaProperty.Register<UsageChart, double>(nameof(LabelHeight), 26);
    public static readonly StyledProperty<double> AxisWidthProperty = AvaloniaProperty.Register<UsageChart, double>(nameof(AxisWidth), 48);
    public static readonly StyledProperty<double> BarShareProperty = AvaloniaProperty.Register<UsageChart, double>(nameof(BarShare), 0.64);
    public static readonly StyledProperty<int> MaxLabelsProperty = AvaloniaProperty.Register<UsageChart, int>(nameof(MaxLabels), 31);
    public static readonly StyledProperty<double> RingProperty = AvaloniaProperty.Register<UsageChart, double>(nameof(Ring), 2);
    public static readonly StyledProperty<bool> ReadsFirstProperty = AvaloniaProperty.Register<UsageChart, bool>(nameof(ReadsFirst));

    private int _read = -1;
    private bool _byKeys;

    static UsageChart()
    {
        AffectsRender<UsageChart>(BarsProperty, ReferenceProperty, DownloadBrushProperty, UploadBrushProperty, InkBrushProperty, MutedBrushProperty, LineBrushProperty,
            HoverBrushProperty, PageBrushProperty, TextSizeProperty, LabelHeightProperty, AxisWidthProperty, BarShareProperty, MaxLabelsProperty, RingProperty);
        FocusableProperty.OverrideDefaultValue<UsageChart>(true);
    }

    public UsageChart()
    {
        FocusAdorner = null; // the bar being read shows where the focus is
        Say();
    }

    /// <summary>Raised when a bar that leads somewhere is selected: with a click, a second tap or Enter.</summary>
    public event EventHandler<Bar>? BarOpened;
    /// <summary>Raised when <see cref="Read"/> changes.</summary>
    public event EventHandler? ReadChanged;

    public IReadOnlyList<Bar>? Bars { get => GetValue(BarsProperty); set => SetValue(BarsProperty, value); }
    /// <summary>A level to measure the bars against, drawn as a dashed line with its meaning on it.</summary>
    public ChartReference? Reference { get => GetValue(ReferenceProperty); set => SetValue(ReferenceProperty, value); }
    public IBrush? DownloadBrush { get => GetValue(DownloadBrushProperty); set => SetValue(DownloadBrushProperty, value); }
    public IBrush? UploadBrush { get => GetValue(UploadBrushProperty); set => SetValue(UploadBrushProperty, value); }
    public IBrush? InkBrush { get => GetValue(InkBrushProperty); set => SetValue(InkBrushProperty, value); }
    public IBrush? MutedBrush { get => GetValue(MutedBrushProperty); set => SetValue(MutedBrushProperty, value); }
    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public IBrush? HoverBrush { get => GetValue(HoverBrushProperty); set => SetValue(HoverBrushProperty, value); }
    /// <summary>What the chart is drawn on.</summary>
    public IBrush? PageBrush { get => GetValue(PageBrushProperty); set => SetValue(PageBrushProperty, value); }
    public double TextSize { get => GetValue(TextSizeProperty); set => SetValue(TextSizeProperty, value); }
    public double LabelHeight { get => GetValue(LabelHeightProperty); set => SetValue(LabelHeightProperty, value); }
    public double AxisWidth { get => GetValue(AxisWidthProperty); set => SetValue(AxisWidthProperty, value); }
    /// <summary>How much of its slot a bar fills, from 0 to 1.</summary>
    public double BarShare { get => GetValue(BarShareProperty); set => SetValue(BarShareProperty, value); }
    /// <summary>The most labels to write under the bars, where the room would allow more.</summary>
    public int MaxLabels { get => GetValue(MaxLabelsProperty); set => SetValue(MaxLabelsProperty, value); }
    /// <summary>How thick the outline around the bar the keys are on is.</summary>
    public double Ring { get => GetValue(RingProperty); set => SetValue(RingProperty, value); }
    /// <summary>For fingers, which can't point without pressing: the first press reads a bar and the second opens it.</summary>
    public bool ReadsFirst { get => GetValue(ReadsFirstProperty); set => SetValue(ReadsFirstProperty, value); }

    /// <summary>The bar being read, or null.</summary>
    public Bar? Read => Bars is { } bars && _read >= 0 && _read < bars.Count ? bars[_read] : null;
    public int ReadIndex => _read;

    private double Slot => Bars is { Count: > 0 } b ? Math.Max(0, Bounds.Width - AxisWidth) / b.Count : 0;

    /// <summary>Stops reading, as when the reader turns to something else.</summary>
    public void ClearRead() => Select(-1);

    /// <summary>Moves along the bars. False at either end, so a remote can go on to what lies beyond.</summary>
    public bool Step(int by)
    {
        if (Bars is not { Count: > 0 } bars) return false;
        var to = _read < 0 ? LastPast(bars) : _read + by;
        if (to < 0 || to >= bars.Count) return false;
        _byKeys = true;
        Select(to);
        return true;
    }

    /// <summary>Opens the bar being read, if it leads anywhere.</summary>
    public void OpenRead()
    {
        if (Read is { IsFuture: false } bar) BarOpened?.Invoke(this, bar);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != BarsProperty) return;
        // Keep the reader's place on a live refresh, but not when the period changes.
        var (before, after) = (change.GetOldValue<IReadOnlyList<Bar>?>(), change.GetNewValue<IReadOnlyList<Bar>?>());
        var same = before is { Count: > 0 } && after is { Count: > 0 } && before.Count == after.Count && before[0].LocalStart == after[0].LocalStart;
        if (!same)
        {
            _read = -2; // so that the next line always tells the screen
            Select(IsFocused && _byKeys ? LastPast(after) : -1);
        }
        else if (_read >= 0) { Say(); ReadChanged?.Invoke(this, EventArgs.Empty); } // the same bar, with newer figures
    }

    public override void Render(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size)); // makes the empty area respond to the pointer
        if (Bars is not { Count: > 0 } bars || Slot <= 0) return;
        var (slot, axis) = (Slot, AxisWidth);
        var bottom = Math.Round(Bounds.Height - LabelHeight);
        var plot = bottom - TopSpace;
        if (plot <= 0) return;

        var ticks = AxisScale.Ticks(bars.Max(b => b.Traffic.Total));
        var max = ticks[^1] > 0 ? ticks[^1] : 1;

        var reading = _read >= 0 && _read < bars.Count;
        if (reading)
        {
            var column = new Rect(axis + _read * slot, 0, slot, Bounds.Height);
            dc.DrawRectangle(HoverBrush, null, new RoundedRect(column, 4));
            if (IsFocused && _byKeys) dc.DrawRectangle(null, new Pen(InkBrush, Ring), new RoundedRect(column.Deflate(Ring / 2), 4));
        }

        var grid = new Pen(LineBrush, 1);
        foreach (var tick in ticks)
        {
            var y = Math.Round(bottom - tick / max * plot) + 0.5;
            if (tick == 0) dc.DrawLine(grid, new(axis, y), new(Bounds.Width, y));
            else using (dc.PushOpacity(0.7)) dc.DrawLine(grid, new(axis, y), new(Bounds.Width, y));
            var text = Text(tick == 0 ? "0" : ByteText.Axis(tick), TextSize, MutedBrush);
            dc.DrawText(text, new(axis - 10 - text.Width, y - text.Height / 2));
        }

        var width = Math.Min(30, slot * BarShare);
        for (var i = 0; i < bars.Count; i++)
        {
            var left = Math.Round(axis + (i + 0.5) * slot - width / 2);
            if (bars[i].IsFuture)
            {
                dc.DrawRectangle(LineBrush, null, new RoundedRect(new(left, bottom - 3, width, 3), 2, 2, 0, 0));
                continue;
            }
            var down = bars[i].Traffic.Received / max * plot;
            var up = bars[i].Traffic.Sent / max * plot;
            if (down + up < 0.5) continue;
            using (dc.PushClip(new RoundedRect(new(left, bottom - down - up, width, down + up), 2, 2, 0, 0)))
            {
                dc.DrawRectangle(UploadBrush, null, new Rect(left, bottom - down - up, width, up));
                dc.DrawRectangle(DownloadBrush, null, new Rect(left, bottom - down, width, down));
                // A hairline of the page between the two, so they read as two things in any colours.
                if (up >= 2 && down >= 2) dc.DrawRectangle(PageBrush, null, new Rect(left, Math.Round(bottom - down) - 1, width, 1));
            }
        }

        if (Reference is { } reference && reference.Bytes < max)
        {
            var y = Math.Round(bottom - reference.Bytes / max * plot) + 0.25;
            dc.DrawLine(new Pen(MutedBrush, 1.5, new DashStyle([4, 3], 0)), new(axis, y), new(Bounds.Width, y));
            var text = Text(reference.Text, TextSize, InkBrush);
            var chip = new Rect(Bounds.Width - text.Width - 14, y - 5 - text.Height - 2, text.Width + 14, text.Height + 2);
            if (chip.Y >= 0)
            {
                dc.DrawRectangle(PageBrush, null, new RoundedRect(chip, 4));
                dc.DrawText(text, new(chip.X + 7, chip.Y + 1));
            }
        }

        // Fewer labels where they would touch. Today and the bar being read always keep theirs, and push a neighbour out.
        var every = Math.Max(Math.Max(1, (int)Math.Ceiling(bars.Count / (double)Math.Max(1, MaxLabels))),
            (int)Math.Ceiling((bars.Max(b => Text(b.Label, TextSize, MutedBrush).Width) + 6) / slot));
        var keep = Enumerable.Range(0, bars.Count).Where(i => bars[i].IsNow || i == _read).ToList();
        for (var i = 0; i < bars.Count; i++)
        {
            var kept = keep.Contains(i);
            if (!kept && (i % every != 0 || keep.Any(k => Math.Abs(k - i) < Math.Ceiling(every * 0.75)))) continue;
            var strong = bars[i].IsNow;
            var label = Text(bars[i].Label, TextSize, kept ? InkBrush : MutedBrush, strong ? FontWeight.SemiBold : FontWeight.Normal);
            var center = axis + (i + 0.5) * slot;
            using (dc.PushOpacity(bars[i].IsFuture && !kept ? 0.6 : 1))
                dc.DrawText(label, new(Math.Clamp(center - label.Width / 2, axis - 4, Math.Max(axis - 4, Bounds.Width - label.Width)), bottom + (LabelHeight - label.Height) / 2));
            if (strong) dc.DrawRectangle(InkBrush, null, new Rect(Math.Round(axis + i * slot), Bounds.Height - 2, Math.Max(2, Math.Round(slot)), 2));
        }
    }

    private static FormattedText Text(string s, double size, IBrush? brush, FontWeight weight = FontWeight.Normal) =>
        new(s, Words.Culture, FlowDirection.LeftToRight, new Typeface(AppFont.Family, weight: weight), size, brush);

    private void Select(int index)
    {
        if (index == _read) return;
        _read = index;
        Say();
        InvalidateVisual();
        ReadChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Say() => AutomationProperties.SetName(this, Read is not { } bar ? Words.Get("chartSays")
        : bar.IsFuture ? Words.Format("toComeSays", bar.FullLabel)
        : Words.Format("barSays", bar.FullLabel, ByteText.Size(bar.Traffic.Received), ByteText.Size(bar.Traffic.Sent)));

    /// <summary>Where the keys start: on the bar that is running now, or else the last one with anything in it.</summary>
    private static int LastPast(IReadOnlyList<Bar>? bars) => bars is null ? -1 : Math.Max(0, bars.ToList().FindLastIndex(b => !b.IsFuture));

    private int IndexAt(Point p) => p.X < AxisWidth || Slot <= 0 || Bars is null ? -1 : Math.Min((int)((p.X - AxisWidth) / Slot), Bars.Count - 1);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer.Type != PointerType.Mouse || ReadsFirst) return;
        _byKeys = false;
        Select(IndexAt(e.GetPosition(this)));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (e.Pointer.Type == PointerType.Mouse && !ReadsFirst && !_byKeys) Select(-1);
    }

    protected override void OnTapped(TappedEventArgs e)
    {
        base.OnTapped(e);
        var index = IndexAt(e.GetPosition(this));
        _byKeys = false;
        // A finger can't hover, so the first tap shows the figures and the second opens the bar.
        var opens = !(ReadsFirst || e.Pointer.Type != PointerType.Mouse) || index == _read;
        Select(index);
        if (opens) OpenRead();
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (e.NavigationMethod == NavigationMethod.Pointer) return;
        _byKeys = true;
        if (_read < 0) Select(LastPast(Bars));
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        if (_byKeys) Select(-1);
        _byKeys = false;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Bars is not { Count: > 0 } bars) return;
        switch (e.Key)
        {
            case Key.Left: Step(-1); break;
            case Key.Right: Step(1); break;
            case Key.Home: _byKeys = true; Select(0); break;
            case Key.End: _byKeys = true; Select(bars.Count - 1); break;
            case Key.Enter or Key.Space: OpenRead(); break;
            default: return;
        }
        e.Handled = true;
    }
}
