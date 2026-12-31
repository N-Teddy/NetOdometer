using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using NetOdometer.Core;

namespace NetOdometer.Controls;

/// <summary>
/// A mechanical odometer. The drums roll to each new value, and a drum only moves
/// while the one to its right passes from 9 to 0, as on a real one.
/// Only the last drum is ivory: it is the one that turns while data flows.
/// </summary>
public sealed class Odometer : FrameworkElement
{
    private const int Decimals = 3, MinWholeDrums = 4;
    // The mockup works everything out from the height of a drum. These are its figures at 78, to the nearest pixel.
    private const double DrumHeight = 78, DrumWidth = 52, Gap = 4, Corner = 6, PointSize = 8, FontSize = 62.4, UnitGap = 7, UnitSize = 28;
    private const double Foot = 70; // the point and the unit stand on this line, a little under the digits

    private static readonly Typeface Face = new(Ui.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface UnitFace = new(Ui.Font, FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
    private static readonly Brush Ivory = Frozen(0xF3, 0xEF, 0xE2), Dim = Frozen(0x4F, 0x74, 0x7B), Part = Frozen(0xBD, 0xCF, 0xCE), Live = Frozen(0xCC, 0x64, 0x0F);
    private static readonly Brush DarkDrum = Cylinder(0x020C0E, 0x0A2228, 0x133239), LiveDrum = Cylinder(0xA19E91, 0xE7E3D6, 0xF7F3E7);
    private static readonly Pen DarkEdge = Edge(0.45), LiveEdge = Edge(0.25);

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(Odometer),
        new FrameworkPropertyMetadata(0d, (d, e) => ((Odometer)d).RollTo((double)e.NewValue)));
    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(nameof(Unit), typeof(string), typeof(Odometer),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure, (d, _) => ((Odometer)d).Rebuild()));

    private readonly List<(DrawingVisual Lit, DrawingVisual Dim)> _drums = [];
    private ContainerVisual? _face;
    private double _shown, _from, _target, _width;
    private TimeSpan _duration, _lastFrame;
    private TimeSpan? _startedAt;
    private bool _rolling;

    public Odometer()
    {
        Turn();
        // A hidden window must not keep the render loop alive.
        IsVisibleChanged += (_, _) => { if (!IsVisible) Finish(); };
        Unloaded += (_, _) => Finish();
    }

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    /// <summary>What the drums count, written after them: GB, or Go in French.</summary>
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }

    private int WholeDrums => Math.Max(MinWholeDrums, ((long)Math.Max(_shown, _target)).ToString(CultureInfo.InvariantCulture).Length);

    private void RollTo(double value)
    {
        var drums = WholeDrums;
        var before = _target;
        _target = Math.Round(Math.Max(0, double.IsFinite(value) ? value : 0), Decimals);
        Say();
        if (_target == before) return; // too little new traffic to move the last drum
        if (!IsVisible || !SystemParameters.ClientAreaAnimation) { Finish(); }
        else
        {
            _from = _shown;
            _startedAt = null;
            // Live updates arrive every second, so small steps glide for that long; big jumps spin and settle.
            _duration = TimeSpan.FromSeconds(Math.Abs(_target - _from) < 0.05 ? 0.95 : 1.1);
            if (!_rolling) { _rolling = true; CompositionTarget.Rendering += OnFrame; }
        }
        if (WholeDrums != drums) { InvalidateMeasure(); Turn(); }
    }

    private void Say() => AutomationProperties.SetName(this, Words.Format("gbSays", _target.ToString("0.000", CultureInfo.CurrentCulture)));

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        _startedAt ??= now;
        var t = Math.Clamp((now - _startedAt.Value) / _duration, 0, 1);
        if (t >= 1) { Finish(); return; }
        // The slow second-by-second glide looks the same at a third of the frames, and the window may be open all day.
        if (Math.Abs(_target - _from) < 0.05 && now - _lastFrame < TimeSpan.FromMilliseconds(30)) return;
        _lastFrame = now;
        _shown = _from + (_target - _from) * (1 - Math.Pow(1 - t, 3));
        Turn();
    }

    private void Finish()
    {
        if (_rolling) { _rolling = false; CompositionTarget.Rendering -= OnFrame; }
        _shown = _target;
        Turn();
    }

    protected override Size MeasureOverride(Size available)
    {
        if (_face is null) Build();
        return new(_width, DrumHeight);
    }

    protected override int VisualChildrenCount => _face is null ? 0 : 1;
    protected override Visual GetVisualChild(int index) => _face ?? throw new ArgumentOutOfRangeException(nameof(index));

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) => Rebuild();

    private void Rebuild() { Build(); Turn(); Say(); InvalidateMeasure(); }

    /// <summary>Draws each drum once. Rolling then only slides the digits, which costs next to nothing.</summary>
    private void Build()
    {
        if (_face is not null) RemoveVisualChild(_face);
        _face = new ContainerVisual();
        _drums.Clear();
        var whole = WholeDrums;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var x = 0d;
        for (var i = 0; i < whole + Decimals; i++)
        {
            if (i == whole)
            {
                // A small square point.
                var point = new DrawingVisual();
                using (var dc = point.RenderOpen()) dc.DrawRoundedRectangle(Ivory, null, new(x, Foot - PointSize, PointSize, PointSize), 1, 1);
                _face.Children.Add(point);
                x += PointSize + Gap;
            }
            var last = i == whole + Decimals - 1;
            var box = new Rect(0, 0, DrumWidth, DrumHeight);
            var drum = new DrawingVisual { Offset = new(x, 0), Clip = new RectangleGeometry(box, Corner, Corner) };
            using (var dc = drum.RenderOpen()) dc.DrawRectangle(last ? LiveDrum : DarkDrum, null, box);
            var lit = Digits(last ? Live : i >= whole ? Part : Ivory, dpi);
            var dim = Digits(Dim, dpi);
            var edge = new DrawingVisual();
            using (var dc = edge.RenderOpen()) dc.DrawRoundedRectangle(null, last ? LiveEdge : DarkEdge, new(0.5, 0.5, DrumWidth - 1, DrumHeight - 1), Corner - 0.5, Corner - 0.5);
            drum.Children.Add(lit);
            drum.Children.Add(dim);
            drum.Children.Add(edge);
            _face.Children.Add(drum);
            _drums.Add((lit, dim));
            x += DrumWidth + Gap;
        }
        x -= Gap;
        if (Unit.Length > 0)
        {
            var text = new FormattedText(Unit, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, UnitFace, UnitSize, Ivory, dpi);
            var unit = new DrawingVisual();
            using (var dc = unit.RenderOpen()) dc.DrawText(text, new(x + UnitGap, Foot - text.Baseline));
            _face.Children.Add(unit);
            x += UnitGap + Math.Ceiling(text.WidthIncludingTrailingWhitespace);
        }
        _width = x;
        AddVisualChild(_face);
    }

    /// <summary>The digits 0 to 9 and 0 again, one drum height apart.</summary>
    private static DrawingVisual Digits(Brush brush, double dpi)
    {
        var strip = new DrawingVisual();
        using var dc = strip.RenderOpen();
        for (var d = 0; d <= 10; d++)
        {
            var text = Text((d % 10).ToString(CultureInfo.InvariantCulture), brush, dpi);
            dc.DrawText(text, new((DrumWidth - text.Width) / 2, (DrumHeight - text.Height) / 2 + d * DrumHeight));
        }
        return strip;
    }

    private void Turn()
    {
        var whole = WholeDrums;
        if (_drums.Count != whole + Decimals) { Build(); InvalidateMeasure(); }

        // Work out how far round each drum is, from the last one up.
        var positions = new double[_drums.Count];
        var units = _shown * Math.Pow(10, Decimals);
        if (Math.Abs(units - Math.Round(units)) < 1e-6) units = Math.Round(units);
        var carry = units - Math.Floor(units);
        var rest = Math.Floor(units);
        for (var i = positions.Length - 1; i >= 0; i--)
        {
            var digit = rest % 10;
            positions[i] = digit + carry;
            carry = digit == 9 ? carry : 0;
            rest = Math.Floor(rest / 10);
        }

        var leading = true;
        for (var i = 0; i < positions.Length; i++)
        {
            leading &= positions[i] == 0 && i < whole - 1;
            var (lit, dim) = _drums[i];
            lit.Offset = dim.Offset = new(0, -positions[i] * DrumHeight);
            lit.Opacity = leading ? 0 : 1;
            dim.Opacity = leading ? 1 : 0;
        }
    }

    private static FormattedText Text(string s, Brush brush, double dpi) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, FontSize, brush, dpi);

    private static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    private static Color Rgb(int value) => Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);

    private static Brush Cylinder(int edge, int side, int middle)
    {
        var b = new LinearGradientBrush([new(Rgb(edge), 0), new(Rgb(side), 0.24), new(Rgb(middle), 0.5), new(Rgb(side), 0.76), new(Rgb(edge), 1)], 90);
        b.Freeze();
        return b;
    }

    private static Pen Edge(double strength)
    {
        var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(strength * 255), 0, 0, 0)), 1);
        pen.Freeze();
        return pen;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(Odometer owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(Odometer);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
    }
}
