using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace NetOdometer.Controls;

/// <summary>The typeface, and two things every button style needs to say about its box, which a plain button has no property for.</summary>
public static class Ui
{
    /// <summary>
    /// Barlow, a typeface drawn after road signs and number plates. It comes with the app, in three weights:
    /// Normal, Medium and SemiBold. There is no Bold, so nothing asks for one.
    /// </summary>
    public static readonly FontFamily Font = new(new Uri("pack://application:,,,/"), "./Fonts/#Barlow, Segoe UI");

    public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached("Radius", typeof(CornerRadius), typeof(Ui));
    public static readonly DependencyProperty HoverBrushProperty = DependencyProperty.RegisterAttached("HoverBrush", typeof(Brush), typeof(Ui));

    public static CornerRadius GetRadius(DependencyObject o) => (CornerRadius)o.GetValue(RadiusProperty);
    public static void SetRadius(DependencyObject o, CornerRadius value) => o.SetValue(RadiusProperty, value);
    public static Brush? GetHoverBrush(DependencyObject o) => (Brush?)o.GetValue(HoverBrushProperty);
    public static void SetHoverBrush(DependencyObject o, Brush? value) => o.SetValue(HoverBrushProperty, value);
}

/// <summary>A line icon drawn in a 24 by 24 box, in the colour of the text around it.</summary>
public sealed class Icon : FrameworkElement
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(nameof(Data), typeof(Geometry), typeof(Icon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Icon),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public Geometry? Data { get => (Geometry?)GetValue(DataProperty); set => SetValue(DataProperty, value); }
    public Brush? Foreground { get => (Brush?)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    protected override Size MeasureOverride(Size available) => new(Math.Min(18, available.Width), Math.Min(18, available.Height));

    protected override void OnRender(DrawingContext dc)
    {
        if (Data is null || Foreground is null) return;
        var scale = Math.Min(ActualWidth, ActualHeight) / 24;
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.DrawGeometry(null, new Pen(Foreground, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Data);
        dc.Pop();
    }
}

/// <summary>A thin bar of download then upload, as shares of its width. With only the first share it is a plain gauge.</summary>
public sealed class PairBar : FrameworkElement
{
    public static readonly DependencyProperty DownProperty = Register<double>(nameof(Down), 0d);
    public static readonly DependencyProperty UpProperty = Register<double>(nameof(Up), 0d);
    public static readonly DependencyProperty RadiusProperty = Register<double>(nameof(Radius), 2d);
    public static readonly DependencyProperty DownBrushProperty = Register<Brush>(nameof(DownBrush), null);
    public static readonly DependencyProperty UpBrushProperty = Register<Brush>(nameof(UpBrush), null);
    public static readonly DependencyProperty TrackBrushProperty = Register<Brush>(nameof(TrackBrush), null);

    public double Down { get => (double)GetValue(DownProperty); set => SetValue(DownProperty, value); }
    public double Up { get => (double)GetValue(UpProperty); set => SetValue(UpProperty, value); }
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }
    public Brush? DownBrush { get => (Brush?)GetValue(DownBrushProperty); set => SetValue(DownBrushProperty, value); }
    public Brush? UpBrush { get => (Brush?)GetValue(UpBrushProperty); set => SetValue(UpBrushProperty, value); }
    public Brush? TrackBrush { get => (Brush?)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }

    private static DependencyProperty Register<T>(string name, object? initial) => DependencyProperty.Register(name, typeof(T), typeof(PairBar),
        new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.PushClip(new RectangleGeometry(new(0, 0, w, h), Radius, Radius));
        dc.DrawRectangle(TrackBrush, null, new(0, 0, w, h));
        var down = Math.Round(Share(Down) * w);
        var up = Math.Min(w - down, Math.Round(Share(Up) * w));
        if (down > 0) dc.DrawRectangle(DownBrush, null, new(0, 0, down, h));
        if (up > 0) dc.DrawRectangle(UpBrush, null, new(down, 0, up, h));
        dc.Pop();
    }

    private static double Share(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
}

/// <summary>The marks under the scale of a limit: one every tenth, and a stronger one at the first warning and at the end.</summary>
public sealed class GaugeTicks : FrameworkElement
{
    public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(nameof(LineBrush), typeof(Brush), typeof(GaugeTicks),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MarkBrushProperty = DependencyProperty.Register(nameof(MarkBrush), typeof(Brush), typeof(GaugeTicks),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush? LineBrush { get => (Brush?)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public Brush? MarkBrush { get => (Brush?)GetValue(MarkBrushProperty); set => SetValue(MarkBrushProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        for (var i = 0; i <= 10; i++)
            dc.DrawRectangle(i is 8 or 10 ? MarkBrush : LineBrush, null, new(Math.Min(w - 1, Math.Round(i * w / 10)), 0, 1, h));
    }
}
