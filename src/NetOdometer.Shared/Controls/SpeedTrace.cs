using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using NetOdometer.Core;

namespace NetOdometer.Shared.Controls;

/// <summary>
/// The last minute of download and upload speed. The dashed line at the top is a round speed,
/// written beside it, so the height of the trace can be read.
/// </summary>
public sealed class SpeedTrace : Control
{
    public static readonly StyledProperty<IReadOnlyList<(double Down, double Up)>?> SamplesProperty = AvaloniaProperty.Register<SpeedTrace, IReadOnlyList<(double Down, double Up)>?>(nameof(Samples));
    public static readonly StyledProperty<IBrush?> DownloadBrushProperty = AvaloniaProperty.Register<SpeedTrace, IBrush?>(nameof(DownloadBrush));
    public static readonly StyledProperty<IBrush?> UploadBrushProperty = AvaloniaProperty.Register<SpeedTrace, IBrush?>(nameof(UploadBrush));
    public static readonly StyledProperty<IBrush?> LineBrushProperty = AvaloniaProperty.Register<SpeedTrace, IBrush?>(nameof(LineBrush));
    public static readonly StyledProperty<IBrush?> BaseBrushProperty = AvaloniaProperty.Register<SpeedTrace, IBrush?>(nameof(BaseBrush));
    public static readonly StyledProperty<IBrush?> BackBrushProperty = AvaloniaProperty.Register<SpeedTrace, IBrush?>(nameof(BackBrush));
    public static readonly StyledProperty<double> TextSizeProperty = AvaloniaProperty.Register<SpeedTrace, double>(nameof(TextSize), 12.5);

    static SpeedTrace() => AffectsRender<SpeedTrace>(SamplesProperty, DownloadBrushProperty, UploadBrushProperty, LineBrushProperty, BaseBrushProperty, BackBrushProperty, TextSizeProperty);

    public IReadOnlyList<(double Down, double Up)>? Samples { get => GetValue(SamplesProperty); set => SetValue(SamplesProperty, value); }
    public IBrush? DownloadBrush { get => GetValue(DownloadBrushProperty); set => SetValue(DownloadBrushProperty, value); }
    public IBrush? UploadBrush { get => GetValue(UploadBrushProperty); set => SetValue(UploadBrushProperty, value); }
    /// <summary>The dashed line at the top.</summary>
    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    /// <summary>The line the trace stands on, and the words.</summary>
    public IBrush? BaseBrush { get => GetValue(BaseBrushProperty); set => SetValue(BaseBrushProperty, value); }
    /// <summary>What the trace is drawn on, so the speed written at the top can sit over the dashed line.</summary>
    public IBrush? BackBrush { get => GetValue(BackBrushProperty); set => SetValue(BackBrushProperty, value); }
    public double TextSize { get => GetValue(TextSizeProperty); set => SetValue(TextSizeProperty, value); }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height - 1;
        if (w <= 0 || h <= 0) return;
        dc.DrawLine(new Pen(LineBrush, 1, new DashStyle([4, 3], 0)), new(0, 0.5), new(w, 0.5));
        dc.DrawLine(new Pen(BaseBrush, 1), new(0, h + 0.5), new(w, h + 0.5));

        var samples = Samples ?? [];
        // Never scale below 100 kB/s, or background chatter would look like heavy use.
        var top = RoundUp(Math.Max(100_000, samples.Count > 0 ? samples.Max(s => Math.Max(s.Down, s.Up)) : 0));
        if (samples.Count > 1)
        {
            Point At(int i, double v) => new(w - (samples.Count - 1 - i) * w / (MainViewModel.SpeedSamples - 1), h - v / top * (h - 4));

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

            using (dc.PushOpacity(0.2)) dc.DrawGeometry(DownloadBrush, null, Line(s => s.Down, true));
            dc.DrawGeometry(null, new Pen(DownloadBrush, 1.8, lineJoin: PenLineJoin.Round), Line(s => s.Down, false));
            dc.DrawGeometry(null, new Pen(UploadBrush, 1.8, lineJoin: PenLineJoin.Round), Line(s => s.Up, false));
        }

        var label = new FormattedText(ByteText.Axis(top) + "/s", Words.Culture, FlowDirection.LeftToRight, new Typeface(AppFont.Family), TextSize, BaseBrush);
        dc.DrawRectangle(BackBrush, null, new Rect(0, 3, label.Width + 6, label.Height));
        dc.DrawText(label, new(0, 3));
    }

    /// <summary>The next round number up: 1, 2, 2.5 or 5 times a power of ten.</summary>
    private static double RoundUp(double value)
    {
        var power = Math.Pow(10, Math.Floor(Math.Log10(value)));
        var m = value / power;
        return (m <= 1 ? 1 : m <= 2 ? 2 : m <= 2.5 ? 2.5 : m <= 5 ? 5 : 10) * power;
    }
}

/// <summary>A thin bar filled to a share from 0 to 1.</summary>
public sealed class ShareBar : Control
{
    public static readonly StyledProperty<double> ShareProperty = AvaloniaProperty.Register<ShareBar, double>(nameof(Share));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<ShareBar, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<ShareBar, IBrush?>(nameof(Track));
    public static readonly StyledProperty<double> RadiusProperty = AvaloniaProperty.Register<ShareBar, double>(nameof(Radius), 3);

    static ShareBar() => AffectsRender<ShareBar>(ShareProperty, FillProperty, TrackProperty, RadiusProperty);

    public double Share { get => GetValue(ShareProperty); set => SetValue(ShareProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public double Radius { get => GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    public override void Render(DrawingContext dc)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        var shape = new RoundedRect(new(0, 0, w, h), Radius);
        dc.DrawRectangle(Track, null, shape);
        var filled = Math.Clamp(Share, 0, 1) * w;
        if (filled <= 0) return;
        using (dc.PushClip(shape)) dc.DrawRectangle(Fill, null, new Rect(0, 0, Math.Max(filled, 2), h));
    }
}

/// <summary>A thin bar of download then upload, each against the largest in its list.</summary>
public sealed class PairBar : Control
{
    public static readonly StyledProperty<double> DownShareProperty = AvaloniaProperty.Register<PairBar, double>(nameof(DownShare));
    public static readonly StyledProperty<double> UpShareProperty = AvaloniaProperty.Register<PairBar, double>(nameof(UpShare));
    public static readonly StyledProperty<IBrush?> DownBrushProperty = AvaloniaProperty.Register<PairBar, IBrush?>(nameof(DownBrush));
    public static readonly StyledProperty<IBrush?> UpBrushProperty = AvaloniaProperty.Register<PairBar, IBrush?>(nameof(UpBrush));
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<PairBar, IBrush?>(nameof(Track));

    static PairBar()
    {
        AffectsRender<PairBar>(DownShareProperty, UpShareProperty, DownBrushProperty, UpBrushProperty, TrackProperty);
        HeightProperty.OverrideDefaultValue<PairBar>(4);
    }

    public double DownShare { get => GetValue(DownShareProperty); set => SetValue(DownShareProperty, value); }
    public double UpShare { get => GetValue(UpShareProperty); set => SetValue(UpShareProperty, value); }
    public IBrush? DownBrush { get => GetValue(DownBrushProperty); set => SetValue(DownBrushProperty, value); }
    public IBrush? UpBrush { get => GetValue(UpBrushProperty); set => SetValue(UpBrushProperty, value); }
    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    public override void Render(DrawingContext dc)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        var shape = new RoundedRect(new(0, 0, w, h), h / 2);
        dc.DrawRectangle(Track, null, shape);
        var down = Math.Clamp(DownShare, 0, 1) * w;
        var up = Math.Clamp(UpShare, 0, 1 - Math.Clamp(DownShare, 0, 1)) * w;
        using var _ = dc.PushClip(shape);
        if (down > 0) dc.DrawRectangle(DownBrush, null, new Rect(0, 0, down, h));
        if (up > 0) dc.DrawRectangle(UpBrush, null, new Rect(down, 0, up, h));
    }
}

/// <summary>Short marks at even steps along a scale, with a stronger one at its end and at one chosen place.</summary>
public sealed class Ticks : Control
{
    public static readonly StyledProperty<int> DivisionsProperty = AvaloniaProperty.Register<Ticks, int>(nameof(Divisions), 10);
    public static readonly StyledProperty<double> MarkProperty = AvaloniaProperty.Register<Ticks, double>(nameof(Mark), double.NaN);
    public static readonly StyledProperty<IBrush?> LineBrushProperty = AvaloniaProperty.Register<Ticks, IBrush?>(nameof(LineBrush));
    public static readonly StyledProperty<IBrush?> EndBrushProperty = AvaloniaProperty.Register<Ticks, IBrush?>(nameof(EndBrush));

    static Ticks() => AffectsRender<Ticks>(DivisionsProperty, MarkProperty, LineBrushProperty, EndBrushProperty);

    public int Divisions { get => GetValue(DivisionsProperty); set => SetValue(DivisionsProperty, value); }
    /// <summary>Where the stronger mark goes, from 0 to 1. Not a number for none.</summary>
    public double Mark { get => GetValue(MarkProperty); set => SetValue(MarkProperty, value); }
    public IBrush? LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public IBrush? EndBrush { get => GetValue(EndBrushProperty); set => SetValue(EndBrushProperty, value); }

    public override void Render(DrawingContext dc)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (w <= 0 || Divisions <= 0) return;
        var (line, end) = (new Pen(LineBrush, 1), new Pen(EndBrush ?? LineBrush, 1));
        void At(double x, IPen pen) => dc.DrawLine(pen, new(Math.Min(Math.Floor(x), w - 1) + 0.5, 0), new(Math.Min(Math.Floor(x), w - 1) + 0.5, h));
        for (var i = 0; i < Divisions; i++) At(i * w / Divisions, line);
        if (!double.IsNaN(Mark)) At(Mark * w, end);
        At(w, end);
    }
}
