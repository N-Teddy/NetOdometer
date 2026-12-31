using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using NetOdometer.Core;

namespace NetOdometer.Controls;

/// <summary>Stacked download and upload bars. Hover or use the arrow keys for figures; click or press Enter to open a bar.</summary>
public sealed class UsageChart : FrameworkElement
{
    private const double AxisWidth = 62, LabelHeight = 24, TopSpace = 8;

    public static readonly DependencyProperty BarsProperty = DependencyProperty.Register(nameof(Bars), typeof(IReadOnlyList<Bar>), typeof(UsageChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, e) =>
        {
            // Keep the reader's place on a live refresh, but not when the period changes.
            var (before, after) = ((IReadOnlyList<Bar>?)e.OldValue, (IReadOnlyList<Bar>?)e.NewValue);
            if (before is not { Count: > 0 } || after is not { Count: > 0 } || before.Count != after.Count || before[0].LocalStart != after[0].LocalStart)
                ((UsageChart)d)._selected = -1;
        }));
    public static readonly DependencyProperty DownloadBrushProperty = Register(nameof(DownloadBrush));
    public static readonly DependencyProperty UploadBrushProperty = Register(nameof(UploadBrush));
    public static readonly DependencyProperty InkBrushProperty = Register(nameof(InkBrush));
    public static readonly DependencyProperty MutedBrushProperty = Register(nameof(MutedBrush));
    public static readonly DependencyProperty LineBrushProperty = Register(nameof(LineBrush));
    public static readonly DependencyProperty HoverBrushProperty = Register(nameof(HoverBrush));
    public static readonly DependencyProperty TipBrushProperty = Register(nameof(TipBrush));

    private static readonly FontFamily Family = new("Segoe UI Variable Text, Segoe UI");
    private int _selected = -1;

    public UsageChart()
    {
        Focusable = true;
        FocusVisualStyle = null; // drawn below, inside the plot
    }

    public event EventHandler<Bar>? BarOpened;

    public IReadOnlyList<Bar>? Bars { get => (IReadOnlyList<Bar>?)GetValue(BarsProperty); set => SetValue(BarsProperty, value); }
    public Brush? DownloadBrush { get => (Brush?)GetValue(DownloadBrushProperty); set => SetValue(DownloadBrushProperty, value); }
    public Brush? UploadBrush { get => (Brush?)GetValue(UploadBrushProperty); set => SetValue(UploadBrushProperty, value); }
    public Brush? InkBrush { get => (Brush?)GetValue(InkBrushProperty); set => SetValue(InkBrushProperty, value); }
    public Brush? MutedBrush { get => (Brush?)GetValue(MutedBrushProperty); set => SetValue(MutedBrushProperty, value); }
    public Brush? LineBrush { get => (Brush?)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public Brush? HoverBrush { get => (Brush?)GetValue(HoverBrushProperty); set => SetValue(HoverBrushProperty, value); }
    public Brush? TipBrush { get => (Brush?)GetValue(TipBrushProperty); set => SetValue(TipBrushProperty, value); }

    private static DependencyProperty Register(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(UsageChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private double Slot => Bars is { Count: > 0 } b ? Math.Max(0, ActualWidth - AxisWidth) / b.Count : 0;

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new(RenderSize)); // makes the empty area respond to the mouse
        if (Bars is not { Count: > 0 } bars || Slot <= 0) return;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var bottom = ActualHeight - LabelHeight;
        var plot = bottom - TopSpace;
        if (plot <= 0) return;

        var ticks = AxisScale.Ticks(bars.Max(b => b.Traffic.Total));
        var max = ticks[^1] > 0 ? ticks[^1] : 1;
        if (_selected >= 0 && _selected < bars.Count)
            dc.DrawRoundedRectangle(HoverBrush, IsKeyboardFocused ? new Pen(InkBrush, 1.5) : null, new(AxisWidth + _selected * Slot, TopSpace - 4, Slot, plot + 4), 4, 4);
        foreach (var tick in ticks)
        {
            var y = Math.Round(bottom - tick / max * plot) + 0.5;
            dc.DrawLine(new Pen(LineBrush, 1), new(AxisWidth, y), new(ActualWidth, y));
            var text = Text(tick == 0 ? "0" : TickLabel(tick), 12, MutedBrush, dpi);
            dc.DrawText(text, new(AxisWidth - 10 - text.Width, y - text.Height / 2));
        }

        var width = Math.Min(24, Slot * 0.62);
        var labelWidth = bars.Max(b => Text(b.Label, 12, MutedBrush, dpi).Width) + 10;
        var every = Math.Max(1, (int)Math.Ceiling(labelWidth / Slot));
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
                var label = Text(bars[i].Label, 12, i == _selected ? InkBrush : MutedBrush, dpi);
                dc.DrawText(label, new(center - label.Width / 2, bottom + 6));
            }
        }
        if (_selected >= 0 && _selected < bars.Count) DrawTip(dc, bars[_selected], AxisWidth + (_selected + 0.5) * Slot, dpi);
    }

    private static void DrawBar(DrawingContext dc, Brush? brush, double x, double y, double w, double h, bool rounded)
    {
        var r = rounded ? Math.Min(4, Math.Min(h, w / 2)) : 0;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(x, y + h), true, true);
            c.LineTo(new(x, y + r), false, false);
            if (r > 0) c.ArcTo(new(x + r, y), new(r, r), 0, false, SweepDirection.Clockwise, false, false);
            c.LineTo(new(x + w - r, y), false, false);
            if (r > 0) c.ArcTo(new(x + w, y + r), new(r, r), 0, false, SweepDirection.Clockwise, false, false);
            c.LineTo(new(x + w, y + h), false, false);
        }
        g.Freeze();
        dc.DrawGeometry(brush, null, g);
    }

    private void DrawTip(DrawingContext dc, Bar bar, double center, double dpi)
    {
        var title = Text(bar.FullLabel, 13, InkBrush, dpi, FontWeights.SemiBold);
        var rows = new[]
        {
            (Brush: UploadBrush, Name: "Upload", Value: bar.Traffic.Sent),
            (Brush: DownloadBrush, Name: "Download", Value: bar.Traffic.Received),
            (Brush: null, Name: "Total", Value: bar.Traffic.Total),
        }.Select(r => (r.Brush, Name: Text(r.Name, 12.5, MutedBrush, dpi), Value: Text(ByteText.Size(r.Value), 12.5, InkBrush, dpi, FontWeights.SemiBold))).ToList();

        const double pad = 12, line = 20;
        var w = Math.Max(title.Width, rows.Max(r => 16 + r.Name.Width + 24 + r.Value.Width)) + 2 * pad;
        var h = 2 * pad + title.Height + 4 + rows.Count * line;
        // Beside the bar rather than over it, on whichever side has room.
        var x = center + Slot / 2 + 8;
        if (x + w > ActualWidth) x = center - Slot / 2 - 8 - w;
        x = Math.Max(0, x);
        dc.DrawRoundedRectangle(TipBrush, new Pen(LineBrush, 1), new(x, TopSpace, w, h), 6, 6);
        dc.DrawText(title, new(x + pad, TopSpace + pad));
        var y = TopSpace + pad + title.Height + 6;
        foreach (var (brush, name, value) in rows)
        {
            if (brush is not null) dc.DrawRoundedRectangle(brush, null, new(x + pad, y + name.Height / 2 - 4.5, 9, 9), 2, 2);
            dc.DrawText(name, new(x + pad + 16, y));
            dc.DrawText(value, new(x + w - pad - value.Width, y));
            y += line;
        }
    }

    private static string TickLabel(double bytes)
    {
        string[] units = ["B", "kB", "MB", "GB", "TB", "PB"];
        var u = 0;
        while (bytes >= 1000 && u < units.Length - 1) { bytes /= 1000; u++; }
        return $"{bytes.ToString("0.##", CultureInfo.CurrentCulture)} {units[u]}";
    }

    private static FormattedText Text(string s, double size, Brush? brush, double dpi, FontWeight? weight = null) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Family, FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal), size, brush, dpi);

    private void Select(int index)
    {
        if (index == _selected) return;
        _selected = index;
        var bar = Bars is { } b && index >= 0 && index < b.Count ? b[index] : null;
        Cursor = bar is not null && CanOpen(bar) ? Cursors.Hand : null;
        if (UIElementAutomationPeer.FromElement(this) is { } peer) peer.RaiseAutomationEvent(AutomationEvents.AutomationFocusChanged);
        InvalidateVisual();
    }

    private static bool CanOpen(Bar bar) => !bar.IsFuture;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var x = e.GetPosition(this).X - AxisWidth;
        Select(x < 0 || Slot <= 0 ? -1 : Math.Min((int)(x / Slot), Bars!.Count - 1));
    }

    protected override void OnMouseLeave(MouseEventArgs e) => Select(-1);

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => Open();

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { Select(-1); InvalidateVisual(); }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        if (_selected < 0 && Bars is { Count: > 0 } bars) Select(Math.Max(0, bars.ToList().FindLastIndex(b => !b.IsFuture)));
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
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
        if (Bars is { } bars && _selected >= 0 && _selected < bars.Count && CanOpen(bars[_selected])) BarOpened?.Invoke(this, bars[_selected]);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(UsageChart owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(UsageChart);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
        protected override string GetNameCore()
        {
            var chart = (UsageChart)Owner;
            return chart.Bars is { } bars && chart._selected >= 0 && chart._selected < bars.Count
                ? $"{bars[chart._selected].FullLabel}: {ByteText.Size(bars[chart._selected].Traffic.Received)} download, {ByteText.Size(bars[chart._selected].Traffic.Sent)} upload"
                : "Usage chart. Use the left and right arrow keys to read each bar.";
        }
    }
}
