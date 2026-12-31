using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace NetOdometer.Shared.Controls;

/// <summary>A small line drawing in the colour of the text around it, or the app's own mark.</summary>
public sealed class Icon : Control
{
    /// <summary>Drawn on a 24 by 24 grid with a 1.8 line, round at its ends.</summary>
    private static readonly Dictionary<string, string> Drawings = new()
    {
        ["all"] = "M12 3.5l8.5 4.3-8.5 4.3-8.5-4.3Z M3.5 12l8.5 4.3 8.5-4.3 M3.5 16.2l8.5 4.3 8.5-4.3",
        ["wifi"] = "M2.6 9.4a13.6 13.6 0 0 1 18.8 0 M5.9 12.8a9 9 0 0 1 12.2 0 M9.1 16.1a4.5 4.5 0 0 1 5.8 0 M11.6 19.3a0.4 0.4 0 1 0 0.8 0a0.4 0.4 0 1 0 -0.8 0",
        ["wired"] = "M6 4h12a1.5 1.5 0 0 1 1.5 1.5v7.5a1.5 1.5 0 0 1 -1.5 1.5h-12a1.5 1.5 0 0 1 -1.5 -1.5v-7.5a1.5 1.5 0 0 1 1.5 -1.5Z M9 14.5v3h6v-3 M12 17.5v3 M8.8 7.5v2.2 M12 7.5v2.2 M15.2 7.5v2.2",
        ["mobile"] = "M4.5 19.5v-2.5 M9.5 19.5v-6.5 M14.5 19.5v-10.5 M19.5 19.5v-15",
        ["prev"] = "M14.5 5.5L8 12l6.5 6.5",
        ["next"] = "M9.5 5.5L16 12l-6.5 6.5",
        ["back"] = "M8.5 7.5L4 12l4.5 4.5 M4 12h10.5a5.5 5.5 0 0 1 5.5 5.5",
        ["sliders"] = "M3.5 8h8.5 M18 8h2.5 M3.5 16h2.5 M12 16h8.5 M12.4 8a2.6 2.6 0 1 0 5.2 0a2.6 2.6 0 1 0 -5.2 0 M6.4 16a2.6 2.6 0 1 0 5.2 0a2.6 2.6 0 1 0 -5.2 0",
        ["bell"] = "M6.5 16.5V11a5.5 5.5 0 0 1 11 0v5.5l1.5 2h-14Z M10 20.5a2 2 0 0 0 4 0",
        ["minus"] = "M5.5 12h13",
        ["plus"] = "M5.5 12h13 M12 5.5v13",
        ["check"] = "M5 12.5l4.5 4.5L19 7.5",
    };
    private static readonly Dictionary<string, Geometry> Parsed = [];
    private static readonly IImmutableBrush Tile = Brush(0x17505A), DarkDrum = Brush(0x06181C), Ivory = Brush(0xF3EFE2), Orange = Brush(0xD26A12);
    private static readonly Geometry One = Geometry.Parse("M40.5 27.5l5.5-6h4v21h-4.6V28.2l-4.9 4.6Z");

    public static readonly StyledProperty<string?> KindProperty = AvaloniaProperty.Register<Icon, string?>(nameof(Kind));
    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<Icon, double>(nameof(Size), 18);
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<Icon>();

    static Icon()
    {
        AffectsRender<Icon>(KindProperty, ForegroundProperty);
        AffectsMeasure<Icon>(SizeProperty);
    }

    /// <summary>The name of a drawing, "dot" for a filled circle, or "mark" for the app's icon: a dark drum and an ivory one on a teal tile.</summary>
    public string? Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    public static string For(NetOdometer.Core.UsageRow row) =>
        row.IsAll ? "all" : row.Kind switch { NetOdometer.Core.NetworkKind.Ethernet => "wired", NetOdometer.Core.NetworkKind.Mobile => "mobile", _ => "wifi" };

    protected override Size MeasureOverride(Size available) => new(Size, Size);

    public override void Render(DrawingContext dc)
    {
        if (Kind is not { } kind) return;
        if (kind == "mark")
        {
            using var _ = dc.PushTransform(Matrix.CreateScale(Size / 64, Size / 64));
            dc.DrawRectangle(Tile, null, new RoundedRect(new(0, 0, 64, 64), 14));
            dc.DrawRectangle(DarkDrum, null, new Rect(9, 10, 21, 44));
            dc.DrawRectangle(null, new Pen(Ivory, 4), new RoundedRect(new(14.5, 21.5, 10, 21), 5));
            dc.DrawRectangle(Ivory, null, new Rect(34, 10, 21, 44));
            dc.DrawGeometry(Orange, null, One);
            return;
        }
        if (kind == "dot") { dc.DrawEllipse(Foreground, null, new Point(Size / 2, Size / 2), Size / 2, Size / 2); return; }
        if (!Drawings.TryGetValue(kind, out var data)) return;
        if (!Parsed.TryGetValue(kind, out var drawing)) Parsed[kind] = drawing = Geometry.Parse(data);
        using var scale = dc.PushTransform(Matrix.CreateScale(Size / 24, Size / 24));
        dc.DrawGeometry(null, new Pen(Foreground, 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), drawing);
    }

    private static ImmutableSolidColorBrush Brush(uint rgb) => new(Color.FromUInt32(0xFF000000 | rgb));
}
