using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace NetOdometer.Controls;

/// <summary>
/// A mechanical odometer. The drums roll to each new value, and a drum only moves
/// while the one to its right passes from 9 to 0, as on a real one.
/// </summary>
public sealed class Odometer : FrameworkElement
{
    private const int Decimals = 3, MinWholeDrums = 4;
    private const double DrumWidth = 50, DrumHeight = 76, Gap = 4, PointWidth = 14, FontSize = 58;
    private const double Lower = 3; // Bahnschrift digits sit high in their line box

    private static readonly Typeface Face = new(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Brush Ivory = Frozen(0xF3, 0xEF, 0xE2), Dim = Frozen(0x4F, 0x74, 0x7B), Ink = Frozen(0x12, 0x2A, 0x30);
    private static readonly Brush DarkDrum = Cylinder(Color.FromRgb(0x05, 0x14, 0x18), Color.FromRgb(0x12, 0x2C, 0x33));
    private static readonly Brush LightDrum = Cylinder(Color.FromRgb(0xA9, 0xA6, 0x99), Color.FromRgb(0xF6, 0xF2, 0xE6));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(Odometer),
        new FrameworkPropertyMetadata(0d, (d, e) => ((Odometer)d).RollTo((double)e.NewValue)));

    private readonly List<(DrawingVisual Lit, DrawingVisual Dim)> _drums = [];
    private ContainerVisual? _face;
    private double _shown, _from, _target;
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

    private int WholeDrums => Math.Max(MinWholeDrums, ((long)Math.Max(_shown, _target)).ToString(CultureInfo.InvariantCulture).Length);

    private void RollTo(double value)
    {
        var drums = WholeDrums;
        var before = _target;
        _target = Math.Round(Math.Max(0, double.IsFinite(value) ? value : 0), Decimals);
        AutomationProperties.SetName(this, $"{_target.ToString("0.000", CultureInfo.CurrentCulture)} gigabytes");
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

    protected override Size MeasureOverride(Size available) =>
        new((WholeDrums + Decimals) * (DrumWidth + Gap) - Gap + PointWidth, DrumHeight);

    protected override int VisualChildrenCount => _face is null ? 0 : 1;
    protected override Visual GetVisualChild(int index) => _face ?? throw new ArgumentOutOfRangeException(nameof(index));

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) { Build(); Turn(); }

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
                var point = new DrawingVisual();
                using (var dc = point.RenderOpen())
                {
                    var text = Text(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, Ivory, dpi);
                    dc.DrawText(text, new(x - Gap / 2 + (PointWidth - text.Width) / 2, (DrumHeight - text.Height) / 2 + Lower));
                }
                _face.Children.Add(point);
                x += PointWidth;
            }
            var isDecimal = i >= whole;
            var drum = new DrawingVisual { Offset = new(x, 0), Clip = new RectangleGeometry(new(0, 0, DrumWidth, DrumHeight), 5, 5) };
            using (var dc = drum.RenderOpen()) dc.DrawRectangle(isDecimal ? LightDrum : DarkDrum, null, new(0, 0, DrumWidth, DrumHeight));
            var lit = Digits(isDecimal ? Ink : Ivory, dpi);
            var dim = Digits(Dim, dpi);
            drum.Children.Add(lit);
            drum.Children.Add(dim);
            _face.Children.Add(drum);
            _drums.Add((lit, dim));
            x += DrumWidth + Gap;
        }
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
            dc.DrawText(text, new((DrumWidth - text.Width) / 2, (DrumHeight - text.Height) / 2 + Lower + d * DrumHeight));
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
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, FontSize, brush, dpi);

    private static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    private static Brush Cylinder(Color edge, Color middle)
    {
        var b = new LinearGradientBrush([new(edge, 0), new(middle, 0.32), new(middle, 0.68), new(edge, 1)], 90);
        b.Freeze();
        return b;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(Odometer owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(Odometer);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
    }
}
