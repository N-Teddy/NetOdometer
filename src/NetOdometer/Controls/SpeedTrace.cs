using System.Globalization;
using System.Windows;
using System.Windows.Media;
using NetOdometer.Core;

namespace NetOdometer.Controls;

/// <summary>
/// The last minute of download and upload speed. The dashed line at the top is the speed written at its left end,
/// and the marks under the bottom line are ten seconds apart.
/// </summary>
public sealed class SpeedTrace : FrameworkElement
{
    private const double Marks = 4; // the height of the marks under the plot

    public static readonly DependencyProperty SamplesProperty = Register<IReadOnlyList<(double Down, double Up)>>(nameof(Samples));
    public static readonly DependencyProperty DownloadBrushProperty = Register<Brush>(nameof(DownloadBrush));
    public static readonly DependencyProperty UploadBrushProperty = Register<Brush>(nameof(UploadBrush));
    public static readonly DependencyProperty LineBrushProperty = Register<Brush>(nameof(LineBrush));
    public static readonly DependencyProperty BaseBrushProperty = Register<Brush>(nameof(BaseBrush));
    public static readonly DependencyProperty LabelBrushProperty = Register<Brush>(nameof(LabelBrush));
    public static readonly DependencyProperty BackBrushProperty = Register<Brush>(nameof(BackBrush));

    private static readonly Typeface Face = new(Ui.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    public IReadOnlyList<(double Down, double Up)>? Samples { get => (IReadOnlyList<(double, double)>?)GetValue(SamplesProperty); set => SetValue(SamplesProperty, value); }
    public Brush? DownloadBrush { get => (Brush?)GetValue(DownloadBrushProperty); set => SetValue(DownloadBrushProperty, value); }
    public Brush? UploadBrush { get => (Brush?)GetValue(UploadBrushProperty); set => SetValue(UploadBrushProperty, value); }
    /// <summary>The dashed line at the top and the marks at the bottom.</summary>
    public Brush? LineBrush { get => (Brush?)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    /// <summary>The line the trace stands on.</summary>
    public Brush? BaseBrush { get => (Brush?)GetValue(BaseBrushProperty); set => SetValue(BaseBrushProperty, value); }
    public Brush? LabelBrush { get => (Brush?)GetValue(LabelBrushProperty); set => SetValue(LabelBrushProperty, value); }
    /// <summary>What is behind the trace, so the label can sit on the dashed line.</summary>
    public Brush? BackBrush { get => (Brush?)GetValue(BackBrushProperty); set => SetValue(BackBrushProperty, value); }

    private static DependencyProperty Register<T>(string name) => DependencyProperty.Register(name, typeof(T), typeof(SpeedTrace),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The next round number up: 1, 2, 2.5 or 5 times a power of ten.</summary>
    internal static double RoundUp(double value)
    {
        var power = Math.Pow(10, Math.Floor(Math.Log10(value)));
        var m = value / power;
        return (m <= 1 ? 1 : m <= 2 ? 2 : m <= 2.5 ? 2.5 : m <= 5 ? 5 : 10) * power;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight - Marks;
        if (w <= 0 || h <= 8) return;
        var samples = Samples ?? [];
        // Never scale below 100 kB/s, or background chatter would look like heavy use.
        var max = RoundUp(Math.Max(100_000, samples.Count > 0 ? samples.Max(s => Math.Max(s.Down, s.Up)) : 0));
        var floor = h - 1;

        if (samples.Count > 1)
        {
            Point At(int i, double v) => new(w - (samples.Count - 1 - i) * w / (MainViewModel.SpeedSamples - 1), floor - v / max * (floor - 4));

            StreamGeometry Line(Func<(double Down, double Up), double> pick, bool area)
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    if (area) c.BeginFigure(new(At(0, 0).X, floor), true, true); else c.BeginFigure(At(0, pick(samples[0])), false, false);
                    for (var i = area ? 0 : 1; i < samples.Count; i++) c.LineTo(At(i, pick(samples[i])), !area, true);
                    if (area) c.LineTo(new(w, floor), false, false);
                }
                g.Freeze();
                return g;
            }

            dc.PushOpacity(0.2);
            dc.DrawGeometry(DownloadBrush, null, Line(s => s.Down, true));
            dc.Pop();
            dc.DrawGeometry(null, new Pen(DownloadBrush, 1.8) { LineJoin = PenLineJoin.Round }, Line(s => s.Down, false));
            dc.DrawGeometry(null, new Pen(UploadBrush, 1.8) { LineJoin = PenLineJoin.Round }, Line(s => s.Up, false));
        }

        dc.DrawLine(new Pen(LineBrush, 1) { DashStyle = new DashStyle([3, 3], 0) }, new(0, 0.5), new(w, 0.5));
        dc.DrawRectangle(BaseBrush, null, new(0, floor, w, 1));
        for (var i = 0; i <= 6; i++) dc.DrawRectangle(LineBrush, null, new(Math.Min(w - 1, Math.Round(i * w / 6)), h, 1, Marks));

        var label = new FormattedText(ByteText.Speed(max), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 12.5, LabelBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawRectangle(BackBrush, null, new(0, 3, Math.Ceiling(label.Width) + 6, Math.Ceiling(label.Height)));
        dc.DrawText(label, new(0, 3));
    }
}
