using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using NetOdometer.Core;

namespace NetOdometer.Controls;

/// <summary>
/// Stacked download and upload bars. Point at a bar, or walk along them with the arrow keys, and <see cref="BarRead"/>
/// says which one to read out; click or press Enter to open it.
/// </summary>
public sealed class UsageChart : FrameworkElement
{
    private const double AxisWidth = 48, LabelHeight = 26, TopSpace = 8, TextSize = 12.5;

    public static readonly DependencyProperty BarsProperty = DependencyProperty.Register(nameof(Bars), typeof(IReadOnlyList<Bar>), typeof(UsageChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, e) =>
        {
            // Keep the reader's place on a live refresh, but not when the period changes.
            var chart = (UsageChart)d;
            var (before, after) = ((IReadOnlyList<Bar>?)e.OldValue, (IReadOnlyList<Bar>?)e.NewValue);
            if (before is not { Count: > 0 } || after is not { Count: > 0 } || before.Count != after.Count || before[0].LocalStart != after[0].LocalStart || chart.IsEmpty)
                chart._selected = -1;
            chart.BarRead?.Invoke(chart, chart.Selected);
        }));
    public static readonly DependencyProperty ReferenceProperty = DependencyProperty.Register(nameof(Reference), typeof(ChartReference), typeof(UsageChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty OpensProperty = DependencyProperty.Register(nameof(Opens), typeof(bool), typeof(UsageChart), new FrameworkPropertyMetadata(true));
    public static readonly DependencyProperty DownloadBrushProperty = Register(nameof(DownloadBrush));
    public static readonly DependencyProperty UploadBrushProperty = Register(nameof(UploadBrush));
    public static readonly DependencyProperty InkBrushProperty = Register(nameof(InkBrush));
    public static readonly DependencyProperty MutedBrushProperty = Register(nameof(MutedBrush));
    public static readonly DependencyProperty LineBrushProperty = Register(nameof(LineBrush));
    public static readonly DependencyProperty HoverBrushProperty = Register(nameof(HoverBrush));
    public static readonly DependencyProperty PageBrushProperty = Register(nameof(PageBrush));

    private int _selected = -1;

    public UsageChart()
    {
        Focusable = true;
        FocusVisualStyle = null; // drawn below, inside the plot
    }

    public event EventHandler<Bar>? BarOpened;
    /// <summary>The bar under the pointer or the keyboard changed, or its figures did. Null when there is none.</summary>
    public event EventHandler<Bar?>? BarRead;

    public IReadOnlyList<Bar>? Bars { get => (IReadOnlyList<Bar>?)GetValue(BarsProperty); set => SetValue(BarsProperty, value); }
    /// <summary>A level to measure the bars against, drawn as a dashed line when it is within the scale.</summary>
    public ChartReference? Reference { get => (ChartReference?)GetValue(ReferenceProperty); set => SetValue(ReferenceProperty, value); }
    /// <summary>False when the bars are hours, which open nothing.</summary>
    public bool Opens { get => (bool)GetValue(OpensProperty); set => SetValue(OpensProperty, value); }
    public Brush? DownloadBrush { get => (Brush?)GetValue(DownloadBrushProperty); set => SetValue(DownloadBrushProperty, value); }
    public Brush? UploadBrush { get => (Brush?)GetValue(UploadBrushProperty); set => SetValue(UploadBrushProperty, value); }
    public Brush? InkBrush { get => (Brush?)GetValue(InkBrushProperty); set => SetValue(InkBrushProperty, value); }
    public Brush? MutedBrush { get => (Brush?)GetValue(MutedBrushProperty); set => SetValue(MutedBrushProperty, value); }
    public Brush? LineBrush { get => (Brush?)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public Brush? HoverBrush { get => (Brush?)GetValue(HoverBrushProperty); set => SetValue(HoverBrushProperty, value); }
    /// <summary>What is behind the chart, for the gap between upload and download and behind the words on the dashed line.</summary>
    public Brush? PageBrush { get => (Brush?)GetValue(PageBrushProperty); set => SetValue(PageBrushProperty, value); }

    private static DependencyProperty Register(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(UsageChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private double Slot => Bars is { Count: > 0 } b ? Math.Max(0, ActualWidth - AxisWidth) / b.Count : 0;
    private bool IsEmpty => Bars is not { Count: > 0 } bars || bars.All(b => b.Traffic.Total <= 0);
    private Bar? Selected => Bars is { } bars && _selected >= 0 && _selected < bars.Count ? bars[_selected] : null;

    /// <summary>Reads out one bar as if the pointer were on it.</summary>
    public void Read(int index) => Select(Bars is { } bars && index >= 0 && index < bars.Count && !IsEmpty ? index : -1);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new(RenderSize)); // makes the empty area respond to the mouse
        double w = ActualWidth, h = ActualHeight;
        var bottom = h - LabelHeight;
        var plot = bottom - TopSpace;
        if (w <= AxisWidth || plot <= 0) return;
        if (Bars is not { Count: > 0 } bars || IsEmpty)
        {
            dc.DrawRectangle(LineBrush, null, new(0, h - 1, w, 1)); // the words that say why are laid over this
            return;
        }
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var slot = Slot;

        var ticks = AxisScale.Ticks(bars.Max(b => b.Traffic.Total));
        var max = ticks[^1] > 0 ? ticks[^1] : 1;
        if (_selected >= 0 && _selected < bars.Count)
            dc.DrawRoundedRectangle(HoverBrush, IsKeyboardFocused ? new Pen(InkBrush, 1.5) : null, new(AxisWidth + _selected * slot, TopSpace, slot, h - TopSpace), 4, 4);
        foreach (var tick in ticks)
        {
            var y = Math.Round(bottom - tick / max * plot);
            if (tick > 0) dc.PushOpacity(0.7);
            dc.DrawRectangle(LineBrush, null, new(AxisWidth, y, w - AxisWidth, 1));
            if (tick > 0) dc.Pop();
            var text = Text(tick == 0 ? "0" : ByteText.Axis(tick), MutedBrush, dpi);
            dc.DrawText(text, new(AxisWidth - 10 - text.Width, y - text.Height / 2));
        }

        // Labels thin out when the bars are close together, but never the one being read or the one for now.
        var width = Math.Round(Math.Min(30, slot * 0.64));
        var every = Math.Max(1, (int)Math.Ceiling((bars.Max(b => Text(b.Label, MutedBrush, dpi).Width) + 8) / slot));
        var keep = Enumerable.Range(0, bars.Count).Where(i => bars[i].IsNow || i == _selected).ToList();
        bool Labelled(int i) => keep.Contains(i) || i % every == 0 && !keep.Any(k => Math.Abs(k - i) < Math.Ceiling(every * 0.75));

        for (var i = 0; i < bars.Count; i++)
        {
            var bar = bars[i];
            var center = AxisWidth + (i + 0.5) * slot;
            var left = Math.Round(center - width / 2);
            if (bar.IsFuture) DrawBar(dc, LineBrush, left, bottom - 3, width, 3);
            else if (bar.Traffic.Total > 0)
            {
                var total = Math.Max(1, Math.Round(bar.Traffic.Total / max * plot));
                var up = Math.Round(total * bar.Traffic.Sent / (double)bar.Traffic.Total);
                if (up >= 2 && up < total)
                {
                    // Upload stands on download, with a hair of the page between them.
                    DrawBar(dc, UploadBrush, left, bottom - total, width, up - 1);
                    dc.DrawRectangle(DownloadBrush, null, new(left, bottom - total + up, width, total - up));
                }
                else DrawBar(dc, up >= total ? UploadBrush : DownloadBrush, left, bottom - total, width, total);
            }
            if (!Labelled(i)) continue;
            var strong = bar.IsNow;
            var label = Text(bar.Label, strong || i == _selected ? InkBrush : MutedBrush, dpi, strong ? FontWeights.SemiBold : FontWeights.Normal);
            if (bar.IsFuture && i != _selected) dc.PushOpacity(0.6);
            dc.DrawText(label, new(center - label.Width / 2, bottom + (LabelHeight - label.Height) / 2));
            if (bar.IsFuture && i != _selected) dc.Pop();
            if (strong) dc.DrawRectangle(InkBrush, null, new(Math.Round(center - label.Width / 2), h - 2, Math.Round(label.Width), 2));
        }

        if (Reference is { } reference && reference.Bytes > 0 && reference.Bytes < max)
        {
            var y = Math.Round(bottom - reference.Bytes / max * plot) + 0.25;
            dc.DrawLine(new Pen(MutedBrush, 1.5) { DashStyle = new DashStyle([2.5, 2], 0) }, new(AxisWidth, y), new(w, y));
            var text = Text(reference.Text, InkBrush, dpi);
            var chip = new Size(Math.Ceiling(text.Width) + 14, Math.Ceiling(text.Height) + 2);
            var top = y - 5 - chip.Height;
            if (top < 0) top = y + 5; // no room above the line, so under it
            dc.DrawRoundedRectangle(PageBrush, null, new(w - chip.Width, top, chip.Width, chip.Height), 4, 4);
            dc.DrawText(text, new(w - chip.Width + 7, top + 1));
        }
    }

    /// <summary>A bar with its two top corners rounded.</summary>
    private static void DrawBar(DrawingContext dc, Brush? brush, double x, double y, double w, double h)
    {
        var r = Math.Min(2, Math.Min(h, w / 2));
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(x, y + h), true, true);
            c.LineTo(new(x, y + r), false, false);
            c.ArcTo(new(x + r, y), new(r, r), 0, false, SweepDirection.Clockwise, false, false);
            c.LineTo(new(x + w - r, y), false, false);
            c.ArcTo(new(x + w, y + r), new(r, r), 0, false, SweepDirection.Clockwise, false, false);
            c.LineTo(new(x + w, y + h), false, false);
        }
        g.Freeze();
        dc.DrawGeometry(brush, null, g);
    }

    private static FormattedText Text(string s, Brush? brush, double dpi, FontWeight? weight = null) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Ui.Font, FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal), TextSize, brush, dpi);

    private void Select(int index)
    {
        if (index == _selected) return;
        _selected = index;
        var bar = Selected;
        Cursor = bar is not null && CanOpen(bar) ? Cursors.Hand : null;
        if (UIElementAutomationPeer.FromElement(this) is { } peer) peer.RaiseAutomationEvent(AutomationEvents.AutomationFocusChanged);
        BarRead?.Invoke(this, bar);
        InvalidateVisual();
    }

    private bool CanOpen(Bar bar) => Opens && !bar.IsFuture;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var x = e.GetPosition(this).X - AxisWidth;
        Select(x < 0 || Slot <= 0 || IsEmpty ? -1 : Math.Min((int)(x / Slot), Bars!.Count - 1));
    }

    protected override void OnMouseLeave(MouseEventArgs e) => Select(-1);

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => Open();

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { Select(-1); InvalidateVisual(); }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        if (_selected < 0 && !IsEmpty) Select(Math.Max(0, Bars!.ToList().FindLastIndex(b => !b.IsFuture)));
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Bars is not { Count: > 0 } bars || IsEmpty) return;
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
        if (Selected is { } bar && CanOpen(bar)) BarOpened?.Invoke(this, bar);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(UsageChart owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(UsageChart);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
        protected override string GetNameCore() => ((UsageChart)Owner).Selected switch
        {
            null => Words.Get("chartSays"),
            { IsFuture: true } bar => Words.Format("toComeSays", bar.FullLabel),
            var bar => Words.Format("barSays", bar.FullLabel, ByteText.Size(bar.Traffic.Received), ByteText.Size(bar.Traffic.Sent)),
        };
    }
}
