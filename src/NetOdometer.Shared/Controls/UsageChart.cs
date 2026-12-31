using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using NetOdometer.Core;

namespace NetOdometer.Shared.Controls;

/// <summary>
/// Stacked download and upload bars. Hover, tap or use the arrow keys (or a TV remote) for figures.
/// Click, tap again or press Enter to open a bar.
/// </summary>
public sealed class UsageChart : Control
{
    private const double LabelHeight = 24, TopSpace = 8;

    public static readonly StyledProperty<IReadOnlyList<Bar>?> BarsProperty = AvaloniaProperty.Register<UsageChart, IReadOnlyList<Bar>?>(nameof(Bars));
    public static readonly StyledProperty<IBrush?> DownloadBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(DownloadBrush));
    public static readonly StyledProperty<IBrush?> UploadBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(UploadBrush));
    public static readonly StyledProperty<IBrush?> InkBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(InkBrush));
    public static readonly StyledProperty<IBrush?> MutedBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(MutedBrush));
    public static readonly StyledProperty<IBrush?> LineBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(LineBrush));
    public static readonly StyledProperty<IBrush?> HoverBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(HoverBrush));
    public static readonly StyledProperty<IBrush?> TipBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(TipBrush));
    public static readonly StyledProperty<double> TextSizeProperty = AvaloniaProperty.Register<UsageChart, double>(nameof(TextSize), 12);

    private int _selected = -1;

    static UsageChart()
    {
        AffectsRender<UsageChart>(BarsProperty, DownloadBrushProperty, UploadBrushProperty, InkBrushProperty, MutedBrushProperty, LineBrushProperty, HoverBrushProperty, TipBrushProperty, TextSizeProperty);
        FocusableProperty.OverrideDefaultValue<UsageChart>(true);
    }

    public UsageChart()
    {
        FocusAdorner = null; // the selected bar shows where the focus is
        AutomationProperties.SetName(this, "Usage chart. Use the left and right arrow keys to read each bar.");
    }

    public event EventHandler<Bar>? BarOpened;

    public IReadOnlyList<Bar>? Bars { get => GetValue(BarsProperty); set => SetValue(BarsProperty, value); }
    public IBrush? DownloadBrush { get => GetValue(DownloadBrushProperty); set => SetValue(DownloadBrushProperty, value); }
    public IBrush? UploadBrush { get => GetValue(UploadBrushProperty); set => SetValue(UploadBrushProperty, value); }
    public IBrush? InkBrush { get => GetValue(InkBrushProperty); set => SetValue(InkBrushProperty, value); }
    public IBrush? MutedBrush { get => GetValue(MutedBrushProperty); set => SetValue(MutedBrushProperty, value); }
    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public IBrush? HoverBrush { get => GetValue(HoverBrushProperty); set => SetValue(HoverBrushProperty, value); }
    public IBrush? TipBrush { get => GetValue(TipBrushProperty); set => SetValue(TipBrushProperty, value); }
    public double TextSize { get => GetValue(TextSizeProperty); set => SetValue(TextSizeProperty, value); }

    private double AxisWidth => TextSize * 5;
    private double Slot => Bars is { Count: > 0 } b ? Math.Max(0, Bounds.Width - AxisWidth) / b.Count : 0;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != BarsProperty) return;
        // Keep the reader's place on a live refresh, but not when the period changes.
        var (before, after) = (change.GetOldValue<IReadOnlyList<Bar>?>(), change.GetNewValue<IReadOnlyList<Bar>?>());
        if (before is not { Count: > 0 } || after is not { Count: > 0 } || before.Count != after.Count || before[0].LocalStart != after[0].LocalStart)
            Select(IsFocused ? LastPast(after) : -1);
    }

    public override void Render(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size)); // makes the empty area respond to the pointer
        if (Bars is not { Count: > 0 } bars || Slot <= 0) return;
        var bottom = Bounds.Height - LabelHeight;
        var plot = bottom - TopSpace;
        if (plot <= 0) return;

        var ticks = AxisScale.Ticks(bars.Max(b => b.Traffic.Total));
        var max = ticks[^1] > 0 ? ticks[^1] : 1;
        var hasSelection = _selected >= 0 && _selected < bars.Count;
        if (hasSelection)
            dc.DrawRectangle(HoverBrush, IsFocused ? new Pen(InkBrush, 1.5) : null, new RoundedRect(new(AxisWidth + _selected * Slot, TopSpace - 4, Slot, plot + 4), 4));
        foreach (var tick in ticks)
        {
            var y = Math.Round(bottom - tick / max * plot) + 0.5;
            dc.DrawLine(new Pen(LineBrush, 1), new(AxisWidth, y), new(Bounds.Width, y));
            var text = Text(tick == 0 ? "0" : ByteText.Axis(tick), TextSize, MutedBrush);
            dc.DrawText(text, new(AxisWidth - 10 - text.Width, y - text.Height / 2));
        }

        var width = Math.Min(24, Slot * 0.62);
        var every = Math.Max(1, (int)Math.Ceiling((bars.Max(b => Text(b.Label, TextSize, MutedBrush).Width) + 8) / Slot));
        for (var i = 0; i < bars.Count; i++)
        {
            var center = AxisWidth + (i + 0.5) * Slot;
            var down = bars[i].Traffic.Received / max * plot;
            var up = bars[i].Traffic.Sent / max * plot;
            var gap = down > 3 && up > 1 ? 2 : 0;
            if (up >= 0.5) DrawBar(dc, UploadBrush, center - width / 2, bottom - down - up, width, Math.Max(1, up - gap), true);
            if (down >= 0.5) DrawBar(dc, DownloadBrush, center - width / 2, bottom - down, width, down, up < 0.5);
            if (i % every == 0)
            {
                var label = Text(bars[i].Label, TextSize, i == _selected ? InkBrush : MutedBrush);
                dc.DrawText(label, new(center - label.Width / 2, bottom + 6));
            }
        }
        if (hasSelection) DrawTip(dc, bars[_selected], AxisWidth + (_selected + 0.5) * Slot);
    }

    private static void DrawBar(DrawingContext dc, IBrush? brush, double x, double y, double w, double h, bool rounded)
    {
        var r = rounded ? Math.Min(4, Math.Min(h, w / 2)) : 0;
        dc.DrawRectangle(brush, null, new RoundedRect(new(x, y, w, h), r, r, 0, 0));
    }

    private void DrawTip(DrawingContext dc, Bar bar, double center)
    {
        var size = TextSize + 1;
        var title = Text(bar.FullLabel, size, InkBrush, FontWeight.SemiBold);
        var rows = new (IBrush? Brush, string Name, long Value)[]
        {
            (UploadBrush, "Upload", bar.Traffic.Sent), (DownloadBrush, "Download", bar.Traffic.Received), (null, "Total", bar.Traffic.Total),
        }.Select(r => (r.Brush, Name: Text(r.Name, size, MutedBrush), Value: Text(ByteText.Size(r.Value), size, InkBrush, FontWeight.SemiBold))).ToList();

        const double pad = 12;
        var line = size * 1.6;
        var w = Math.Max(title.Width, rows.Max(r => 16 + r.Name.Width + 24 + r.Value.Width)) + 2 * pad;
        var h = 2 * pad + title.Height + 4 + rows.Count * line;
        // Beside the bar rather than over it, on whichever side has room.
        var x = center + Slot / 2 + 8;
        if (x + w > Bounds.Width) x = center - Slot / 2 - 8 - w;
        x = Math.Max(0, x);
        dc.DrawRectangle(TipBrush, new Pen(LineBrush, 1), new RoundedRect(new(x, TopSpace, w, h), 6));
        dc.DrawText(title, new(x + pad, TopSpace + pad));
        var y = TopSpace + pad + title.Height + 6;
        foreach (var (brush, name, value) in rows)
        {
            if (brush is not null) dc.DrawRectangle(brush, null, new RoundedRect(new(x + pad, y + name.Height / 2 - 4.5, 9, 9), 2));
            dc.DrawText(name, new(x + pad + 16, y));
            dc.DrawText(value, new(x + w - pad - value.Width, y));
            y += line;
        }
    }

    private static FormattedText Text(string s, double size, IBrush? brush, FontWeight weight = FontWeight.Normal) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(AppFont.Family, weight: weight), size, brush);

    private void Select(int index)
    {
        if (index == _selected) return;
        _selected = index;
        if (Bars is { } bars && index >= 0 && index < bars.Count)
            AutomationProperties.SetName(this, $"{bars[index].FullLabel}: {ByteText.Size(bars[index].Traffic.Received)} download, {ByteText.Size(bars[index].Traffic.Sent)} upload");
        InvalidateVisual();
    }

    private static int LastPast(IReadOnlyList<Bar>? bars) => bars is null ? -1 : Math.Max(0, bars.ToList().FindLastIndex(b => !b.IsFuture));

    private int IndexAt(Point p) => p.X < AxisWidth || Slot <= 0 || Bars is null ? -1 : Math.Min((int)((p.X - AxisWidth) / Slot), Bars.Count - 1);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer.Type == PointerType.Mouse) Select(IndexAt(e.GetPosition(this)));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (e.Pointer.Type == PointerType.Mouse) Select(-1);
    }

    protected override void OnTapped(TappedEventArgs e)
    {
        base.OnTapped(e);
        var index = IndexAt(e.GetPosition(this));
        // A finger can't hover, so the first tap shows the figures and the second opens the bar.
        if (e.Pointer.Type == PointerType.Mouse || index == _selected) { Select(index); Open(); }
        else Select(index);
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (_selected < 0 && e.NavigationMethod != NavigationMethod.Pointer) Select(LastPast(Bars));
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        Select(-1);
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Bars is not { Count: > 0 } bars) return;
        switch (e.Key)
        {
            case Key.Left: Select(Math.Max(0, _selected - 1)); break;
            case Key.Right: Select(Math.Min(bars.Count - 1, _selected + 1)); break;
            case Key.Home: Select(0); break;
            case Key.End: Select(bars.Count - 1); break;
            case Key.Enter: Open(); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Open()
    {
        if (Bars is { } bars && _selected >= 0 && _selected < bars.Count && !bars[_selected].IsFuture) BarOpened?.Invoke(this, bars[_selected]);
    }
}
