using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using NetOdometer.Core;

namespace NetOdometer.Shared.Controls;

/// <summary>The last minute of download and upload speed.</summary>
public sealed class SpeedTrace : Control
{
    public static readonly StyledProperty<IReadOnlyList<(double Down, double Up)>?> SamplesProperty = AvaloniaProperty.Register<SpeedTrace, IReadOnlyList<(double Down, double Up)>?>(nameof(Samples));
    public static readonly StyledProperty<IBrush?> DownloadBrushProperty = AvaloniaProperty.Register<SpeedTrace, IBrush?>(nameof(DownloadBrush));
    public static readonly StyledProperty<IBrush?> UploadBrushProperty = AvaloniaProperty.Register<SpeedTrace, IBrush?>(nameof(UploadBrush));
    public static readonly StyledProperty<IBrush?> LineBrushProperty = AvaloniaProperty.Register<SpeedTrace, IBrush?>(nameof(LineBrush));

    static SpeedTrace() => AffectsRender<SpeedTrace>(SamplesProperty, DownloadBrushProperty, UploadBrushProperty, LineBrushProperty);

    public IReadOnlyList<(double Down, double Up)>? Samples { get => GetValue(SamplesProperty); set => SetValue(SamplesProperty, value); }
    public IBrush? DownloadBrush { get => GetValue(DownloadBrushProperty); set => SetValue(DownloadBrushProperty, value); }
    public IBrush? UploadBrush { get => GetValue(UploadBrushProperty); set => SetValue(UploadBrushProperty, value); }
    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height - 1;
        if (w <= 0 || h <= 0) return;
        dc.DrawLine(new Pen(LineBrush, 1), new(0, h), new(w, h));
        if (Samples is not { Count: > 1 } samples) return;

        // Never scale below 100 kB/s, or background chatter would look like heavy use.
        var max = Math.Max(100_000, samples.Max(s => Math.Max(s.Down, s.Up))) * 1.08;
        Point At(int i, double v) => new(w - (samples.Count - 1 - i) * w / (MainViewModel.SpeedSamples - 1), h - v / max * (h - 2));

        StreamGeometry Line(Func<(double Down, double Up), double> pick, bool area)
        {
            var g = new StreamGeometry();
            using var c = g.Open();
            c.BeginFigure(area ? new(At(0, 0).X, h) : At(0, pick(samples[0])), area);
            for (var i = area ? 0 : 1; i < samples.Count; i++) c.LineTo(At(i, pick(samples[i])));
            if (area) c.LineTo(new(w, h));
            c.EndFigure(area);
            return g;
        }

        using (dc.PushOpacity(0.18)) dc.DrawGeometry(DownloadBrush, null, Line(s => s.Down, true));
        dc.DrawGeometry(null, new Pen(DownloadBrush, 2, lineJoin: PenLineJoin.Round), Line(s => s.Down, false));
        dc.DrawGeometry(null, new Pen(UploadBrush, 2, lineJoin: PenLineJoin.Round), Line(s => s.Up, false));
    }
}

/// <summary>A thin bar filled to a share from 0 to 1.</summary>
public sealed class ShareBar : Control
{
    public static readonly StyledProperty<double> ShareProperty = AvaloniaProperty.Register<ShareBar, double>(nameof(Share));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<ShareBar, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<ShareBar, IBrush?>(nameof(Track));

    static ShareBar() => AffectsRender<ShareBar>(ShareProperty, FillProperty, TrackProperty);

    public double Share { get => GetValue(ShareProperty); set => SetValue(ShareProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    public override void Render(DrawingContext dc)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        dc.DrawRectangle(Track, null, new RoundedRect(new(0, 0, w, h), h / 2));
        var filled = Math.Clamp(Share, 0, 1) * w;
        if (filled > 0) dc.DrawRectangle(Fill, null, new RoundedRect(new(0, 0, Math.Max(filled, Math.Min(h, w)), h), h / 2));
    }
}
