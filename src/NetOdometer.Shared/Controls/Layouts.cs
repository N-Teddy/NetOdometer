using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace NetOdometer.Shared.Controls;

/// <summary>
/// A list in columns that reads down the first column and then down the next, as in a newspaper,
/// with the same number of rows in each.
/// </summary>
public sealed class ColumnsPanel : Panel
{
    public static readonly StyledProperty<int> ColumnsProperty = AvaloniaProperty.Register<ColumnsPanel, int>(nameof(Columns), 2);
    public static readonly StyledProperty<double> ColumnGapProperty = AvaloniaProperty.Register<ColumnsPanel, double>(nameof(ColumnGap), 48);

    static ColumnsPanel() => AffectsMeasure<ColumnsPanel>(ColumnsProperty, ColumnGapProperty);

    public int Columns { get => GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }
    public double ColumnGap { get => GetValue(ColumnGapProperty); set => SetValue(ColumnGapProperty, value); }

    private int Rows => (int)Math.Ceiling(Children.Count / (double)Math.Max(1, Columns));

    protected override Size MeasureOverride(Size available)
    {
        var columns = Math.Max(1, Columns);
        var width = double.IsInfinity(available.Width) ? double.PositiveInfinity : Math.Max(0, (available.Width - ColumnGap * (columns - 1)) / columns);
        var (rows, widest, tallest) = (Rows, 0d, 0d);
        for (var c = 0; c < columns; c++)
        {
            var height = 0d;
            for (var i = c * rows; i < Math.Min(Children.Count, (c + 1) * rows); i++)
            {
                Children[i].Measure(new(width, double.PositiveInfinity));
                height += Children[i].DesiredSize.Height;
                widest = Math.Max(widest, Children[i].DesiredSize.Width);
            }
            tallest = Math.Max(tallest, height);
        }
        return new(double.IsInfinity(available.Width) ? widest * columns + ColumnGap * (columns - 1) : available.Width, tallest);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var columns = Math.Max(1, Columns);
        var width = Math.Max(0, (final.Width - ColumnGap * (columns - 1)) / columns);
        var rows = Rows;
        for (var c = 0; c < columns; c++)
        {
            var y = 0d;
            for (var i = c * rows; i < Math.Min(Children.Count, (c + 1) * rows); i++)
            {
                Children[i].Arrange(new(c * (width + ColumnGap), y, width, Children[i].DesiredSize.Height));
                y += Children[i].DesiredSize.Height;
            }
        }
        return final;
    }
}

/// <summary>
/// A row whose first child gives way: the others take the room they need and the first has what is left,
/// so a long name is cut short before the mark beside it is pushed out of sight.
/// </summary>
public sealed class LeadPanel : Panel
{
    public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<LeadPanel, double>(nameof(Spacing), 8);

    static LeadPanel() => AffectsMeasure<LeadPanel>(SpacingProperty);

    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    protected override Size MeasureOverride(Size available)
    {
        var (others, height) = (0d, 0d);
        foreach (var child in Children.Skip(1).Where(c => c.IsVisible))
        {
            child.Measure(new(double.PositiveInfinity, available.Height));
            others += child.DesiredSize.Width + Spacing;
            height = Math.Max(height, child.DesiredSize.Height);
        }
        if (Children.Count == 0) return default;
        Children[0].Measure(new(Math.Max(0, available.Width - others), available.Height));
        return new(Children[0].DesiredSize.Width + others, Math.Max(height, Children[0].DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (Children.Count == 0) return final;
        var others = Children.Skip(1).Where(c => c.IsVisible).Sum(c => c.DesiredSize.Width + Spacing);
        var x = Math.Min(Children[0].DesiredSize.Width, Math.Max(0, final.Width - others));
        Children[0].Arrange(new(0, 0, x, final.Height));
        foreach (var child in Children.Skip(1).Where(c => c.IsVisible))
        {
            x += Spacing;
            child.Arrange(new(x, (final.Height - child.DesiredSize.Height) / 2, child.DesiredSize.Width, child.DesiredSize.Height));
            x += child.DesiredSize.Width;
        }
        return final;
    }
}

/// <summary>
/// The walkthrough's spotlight: everything is dimmed except one part of the screen, which gets a ring around it.
/// Nothing under it can be pressed.
/// </summary>
public sealed class Spotlight : Control
{
    private static readonly IImmutableBrush Ivory = new ImmutableSolidColorBrush(Color.FromRgb(0xF3, 0xEF, 0xE2));

    public static readonly StyledProperty<Rect?> HoleProperty = AvaloniaProperty.Register<Spotlight, Rect?>(nameof(Hole));
    public static readonly StyledProperty<double> RadiusProperty = AvaloniaProperty.Register<Spotlight, double>(nameof(Radius), 14);
    public static readonly StyledProperty<double> RingProperty = AvaloniaProperty.Register<Spotlight, double>(nameof(Ring), 2);
    public static readonly StyledProperty<double> DimProperty = AvaloniaProperty.Register<Spotlight, double>(nameof(Dim), 0.7);

    static Spotlight() => AffectsRender<Spotlight>(HoleProperty, RadiusProperty, RingProperty, DimProperty);

    /// <summary>The part left bright, or null to dim everything.</summary>
    public Rect? Hole { get => GetValue(HoleProperty); set => SetValue(HoleProperty, value); }
    public double Radius { get => GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }
    public double Ring { get => GetValue(RingProperty); set => SetValue(RingProperty, value); }
    public double Dim { get => GetValue(DimProperty); set => SetValue(DimProperty, value); }

    public override void Render(DrawingContext dc)
    {
        var all = new Rect(Bounds.Size);
        dc.DrawRectangle(Brushes.Transparent, null, all);
        var dim = new ImmutableSolidColorBrush(Color.FromRgb(3, 12, 14), Dim);
        if (Hole is not { } hole) { dc.DrawRectangle(dim, null, all); return; }
        var shape = new RectangleGeometry(hole, Radius, Radius);
        dc.DrawGeometry(dim, null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(all), shape));
        dc.DrawRectangle(null, new Pen(Ivory, Ring), new RoundedRect(hole.Inflate(Ring / 2), Radius + Ring / 2));
    }
}

/// <summary>Small tests for the markup, which can't compare numbers by itself.</summary>
public static class Is
{
    public static readonly IValueConverter One = new FuncValueConverter<int, bool>(v => v == 1);
    public static readonly IValueConverter Two = new FuncValueConverter<int, bool>(v => v == 2);
    /// <summary>Which drawing stands for a network in a list.</summary>
    public static readonly IValueConverter NetIcon = new FuncValueConverter<NetOdometer.Core.UsageRow?, string?>(row => row is null ? null : Icon.For(row));
}
