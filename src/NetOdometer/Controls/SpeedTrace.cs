using System.Windows;
using System.Windows.Media;
using NetOdometer.Core;

namespace NetOdometer.Controls;

/// <summary>The last minute of download and upload speed.</summary>
public sealed class SpeedTrace : FrameworkElement
{
    public static readonly DependencyProperty SamplesProperty = Register<IReadOnlyList<(double Down, double Up)>>(nameof(Samples));
    public static readonly DependencyProperty DownloadBrushProperty = Register<Brush>(nameof(DownloadBrush));
    public static readonly DependencyProperty UploadBrushProperty = Register<Brush>(nameof(UploadBrush));
    public static readonly DependencyProperty LineBrushProperty = Register<Brush>(nameof(LineBrush));

    public IReadOnlyList<(double Down, double Up)>? Samples { get => (IReadOnlyList<(double, double)>?)GetValue(SamplesProperty); set => SetValue(SamplesProperty, value); }
    public Brush? DownloadBrush { get => (Brush?)GetValue(DownloadBrushProperty); set => SetValue(DownloadBrushProperty, value); }
    public Brush? UploadBrush { get => (Brush?)GetValue(UploadBrushProperty); set => SetValue(UploadBrushProperty, value); }
    public Brush? LineBrush { get => (Brush?)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }

    private static DependencyProperty Register<T>(string name) => DependencyProperty.Register(name, typeof(T), typeof(SpeedTrace),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight - 1;
        if (w <= 0 || h <= 0) return;
        dc.DrawLine(new Pen(LineBrush, 1), new(0, h), new(w, h));
        if (Samples is not { Count: > 1 } samples) return;

        // Never scale below 100 kB/s, or background chatter would look like heavy use.
        var max = Math.Max(100_000, samples.Max(s => Math.Max(s.Down, s.Up))) * 1.08;
        Point At(int i, double v) => new(w - (samples.Count - 1 - i) * w / (MainViewModel.SpeedSamples - 1), h - v / max * (h - 2));

        StreamGeometry Line(Func<(double Down, double Up), double> pick, bool area)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                if (area) c.BeginFigure(new(At(0, 0).X, h), true, true); else c.BeginFigure(At(0, pick(samples[0])), false, false);
                for (var i = area ? 0 : 1; i < samples.Count; i++) c.LineTo(At(i, pick(samples[i])), !area, true);
                if (area) c.LineTo(new(w, h), false, false);
            }
            g.Freeze();
            return g;
        }

        dc.PushOpacity(0.18);
        dc.DrawGeometry(DownloadBrush, null, Line(s => s.Down, true));
        dc.Pop();
        dc.DrawGeometry(null, new Pen(DownloadBrush, 2) { LineJoin = PenLineJoin.Round }, Line(s => s.Down, false));
        dc.DrawGeometry(null, new Pen(UploadBrush, 2) { LineJoin = PenLineJoin.Round }, Line(s => s.Up, false));
    }
}
