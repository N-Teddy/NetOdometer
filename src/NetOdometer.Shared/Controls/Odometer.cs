using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using NetOdometer.Core;

namespace NetOdometer.Shared.Controls;

/// <summary>
/// A mechanical odometer. The drums roll to each new value, and a drum only moves while the one to its right
/// passes from 9 to 0, as on a real one. Only the last drum is ivory: it is the one that turns while data flows.
/// Every measure follows from the height of a drum, and the whole shrinks to fit a narrow screen.
/// </summary>
public sealed class Odometer : Control
{
    private const int Decimals = 3, MinWholeDrums = 4;

    private static readonly IImmutableBrush Ivory = Brush(0xF3EFE2), Dim = Brush(0x4F747B), Part = Brush(0xBDCFCE), Live = Brush(0xCC640F);
    private static readonly IImmutableBrush DarkDrum = Cylinder(0x020C0E, 0x0A2228, 0x133239), LightDrum = Cylinder(0xA19E91, 0xE7E3D6, 0xF7F3E7);
    private static readonly IPen DarkEdge = new ImmutablePen(new ImmutableSolidColorBrush(Colors.Black, 0.45)), LightEdge = new ImmutablePen(new ImmutableSolidColorBrush(Colors.Black, 0.25));

    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<Odometer, double>(nameof(Value));
    public static readonly StyledProperty<double> DrumHeightProperty = AvaloniaProperty.Register<Odometer, double>(nameof(DrumHeight), 78);

    private readonly Dictionary<(int, IBrush), FormattedText> _digits = [];
    private FormattedText? _unit;
    private double _shown, _from, _target, _scale = 1;
    private TimeSpan _duration, _lastFrame;
    private TimeSpan? _startedAt;
    private bool _rolling;

    static Odometer() => AffectsMeasure<Odometer>(DrumHeightProperty);

    public Odometer() => Words.Changed += Relabel;

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    /// <summary>The height of one drum.</summary>
    public double DrumHeight { get => GetValue(DrumHeightProperty); set => SetValue(DrumHeightProperty, value); }

    private double H => DrumHeight;
    private double DrumWidth => H * 0.66;
    private double Gap => H * 0.055;
    private int WholeDrums => Math.Max(MinWholeDrums, ((long)Math.Max(_shown, _target)).ToString(CultureInfo.InvariantCulture).Length);
    private FormattedText Unit => _unit ??= Text(Words.Units[3], H * 0.36, FontWeight.Medium, Ivory);
    private double NaturalWidth
    {
        get
        {
            var drums = WholeDrums + Decimals;
            return drums * DrumWidth + (drums + 1) * Gap + H * 0.1 + H * 0.09 + Unit.Width;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty) RollTo(change.GetNewValue<double>());
        if (change.Property == DrumHeightProperty) { _digits.Clear(); _unit = null; }
    }

    /// <summary>The unit and the spoken figure are words, so they follow the language.</summary>
    private void Relabel()
    {
        _unit = null;
        Say();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void Say() => AutomationProperties.SetName(this, Words.Format("gbSays", _target.ToString("0.000", Words.Culture)));

    private void RollTo(double value)
    {
        var (before, drums) = (_target, WholeDrums);
        _target = Math.Round(Math.Max(0, double.IsFinite(value) ? value : 0), Decimals);
        Say();
        if (_target == before) return; // too little new traffic to move the last drum
        if (TopLevel.GetTopLevel(this) is not { } top || !IsEffectivelyVisible) _shown = _target;
        else
        {
            _from = _shown;
            _startedAt = null;
            // Live updates arrive every second, so small steps glide for that long; big jumps spin and settle.
            _duration = TimeSpan.FromSeconds(Math.Abs(_target - _from) < 0.05 ? 0.95 : 1.1);
            if (!_rolling) { _rolling = true; top.RequestAnimationFrame(OnFrame); }
        }
        if (WholeDrums != drums) InvalidateMeasure();
        InvalidateVisual();
    }

    private void OnFrame(TimeSpan now)
    {
        _startedAt ??= now;
        var t = Math.Clamp((now - _startedAt.Value) / _duration, 0, 1);
        if (t >= 1 || TopLevel.GetTopLevel(this) is not { } top)
        {
            var drums = WholeDrums;
            (_rolling, _shown) = (false, _target);
            if (WholeDrums != drums) InvalidateMeasure();
            InvalidateVisual();
            return;
        }
        // The slow second-by-second glide looks the same at a third of the frames, and spares the battery.
        if (Math.Abs(_target - _from) >= 0.05 || now - _lastFrame >= TimeSpan.FromMilliseconds(30))
        {
            _lastFrame = now;
            _shown = _from + (_target - _from) * (1 - Math.Pow(1 - t, 3));
            InvalidateVisual();
        }
        top.RequestAnimationFrame(OnFrame);
    }

    protected override Size MeasureOverride(Size available)
    {
        _scale = double.IsInfinity(available.Width) ? 1 : Math.Clamp(available.Width / NaturalWidth, 0.3, 1);
        return new(NaturalWidth * _scale, H * _scale);
    }

    public override void Render(DrawingContext dc)
    {
        // Work out how far round each drum is, from the last one up.
        var whole = WholeDrums;
        var positions = new double[whole + Decimals];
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

        using var _ = dc.PushTransform(Matrix.CreateScale(_scale, _scale));
        var x = 0d;
        var leading = true;
        for (var i = 0; i < positions.Length; i++)
        {
            if (i == whole)
            {
                dc.DrawRectangle(Ivory, null, new RoundedRect(new(x, H * 0.8, H * 0.1, H * 0.1), 1));
                x += H * 0.1 + Gap;
            }
            var last = i == positions.Length - 1;
            leading &= positions[i] == 0 && i < whole - 1;
            var drum = new Rect(x, 0, DrumWidth, H);
            var shape = new RoundedRect(drum, H * 0.08);
            using (dc.PushClip(shape))
            {
                dc.DrawRectangle(last ? LightDrum : DarkDrum, null, drum);
                var low = (int)positions[i];
                var turn = positions[i] - low;
                var brush = last ? Live : i >= whole ? Part : leading ? Dim : Ivory;
                DrawDigit(dc, low, drum, -turn, brush);
                if (turn > 0) DrawDigit(dc, (low + 1) % 10, drum, 1 - turn, brush);
            }
            dc.DrawRectangle(null, last ? LightEdge : DarkEdge, new RoundedRect(drum.Deflate(0.5), H * 0.08));
            x += DrumWidth + Gap;
        }
        dc.DrawText(Unit, new(x + H * 0.09, H - H * 0.07 - H * 0.36 - (Unit.Height - H * 0.36) / 2));
    }

    private void DrawDigit(DrawingContext dc, int digit, Rect drum, double offset, IBrush brush)
    {
        if (!_digits.TryGetValue((digit, brush), out var text))
            _digits[(digit, brush)] = text = Text(digit.ToString(CultureInfo.InvariantCulture), H * 0.8, FontWeight.SemiBold, brush);
        dc.DrawText(text, new(drum.X + (drum.Width - text.Width) / 2, (drum.Height - text.Height) / 2 + offset * drum.Height));
    }

    private static FormattedText Text(string s, double size, FontWeight weight, IBrush brush) =>
        new(s, Words.Culture, FlowDirection.LeftToRight, new Typeface(AppFont.Family, weight: weight), size, brush);

    private static ImmutableSolidColorBrush Brush(uint rgb) => new(Color.FromUInt32(0xFF000000 | rgb));

    /// <summary>A drum seen from the front: darker where it curves away at the top and the bottom.</summary>
    private static IImmutableBrush Cylinder(uint edge, uint shoulder, uint middle)
    {
        Color C(uint rgb) => Color.FromUInt32(0xFF000000 | rgb);
        return new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(0, 1, RelativeUnit.Relative),
            GradientStops = { new(C(edge), 0), new(C(shoulder), 0.24), new(C(middle), 0.5), new(C(shoulder), 0.76), new(C(edge), 1) },
        }.ToImmutable();
    }
}

/// <summary>Barlow, a typeface drawn after road signs and number plates. Bundled, since each system has different fonts.</summary>
internal static class AppFont
{
    public static readonly FontFamily Family = new("avares://NetOdometer.Shared/Assets/Fonts#Barlow");
}
