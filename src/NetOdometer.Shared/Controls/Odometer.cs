using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace NetOdometer.Shared.Controls;

/// <summary>
/// A mechanical odometer. The drums roll to each new value, and a drum only moves
/// while the one to its right passes from 9 to 0, as on a real one. It shrinks to fit narrow screens.
/// </summary>
public sealed class Odometer : Control
{
    private const int Decimals = 3, MinWholeDrums = 4;
    private const double DrumWidth = 50, DrumHeight = 76, Gap = 4, PointWidth = 14, FontSize = 60;

    private static readonly IImmutableBrush Ivory = Brush(0xF3EFE2), Dim = Brush(0x4F747B), Ink = Brush(0x122A30);
    private static readonly IImmutableBrush DarkDrum = Cylinder(0x051418, 0x122C33), LightDrum = Cylinder(0xA9A699, 0xF6F2E6);

    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<Odometer, double>(nameof(Value));

    private readonly Dictionary<(int, IBrush), FormattedText> _digits = [];
    private double _shown, _from, _target, _scale = 1;
    private TimeSpan _duration, _lastFrame;
    private TimeSpan? _startedAt;
    private bool _rolling;

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    private int WholeDrums => Math.Max(MinWholeDrums, ((long)Math.Max(_shown, _target)).ToString(CultureInfo.InvariantCulture).Length);
    private double NaturalWidth => (WholeDrums + Decimals) * (DrumWidth + Gap) - Gap + PointWidth;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty) RollTo(change.GetNewValue<double>());
    }

    private void RollTo(double value)
    {
        var (before, drums) = (_target, WholeDrums);
        _target = Math.Round(Math.Max(0, double.IsFinite(value) ? value : 0), Decimals);
        AutomationProperties.SetName(this, $"{_target.ToString("0.000", CultureInfo.CurrentCulture)} gigabytes");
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
        return new(NaturalWidth * _scale, DrumHeight * _scale);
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
                var point = Text(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, Ivory);
                dc.DrawText(point, new(x - Gap / 2 + (PointWidth - point.Width) / 2, (DrumHeight - point.Height) / 2));
                x += PointWidth;
            }
            var isDecimal = i >= whole;
            leading &= positions[i] == 0 && i < whole - 1;
            var drum = new Rect(x, 0, DrumWidth, DrumHeight);
            using (dc.PushClip(new RoundedRect(drum, 5)))
            {
                dc.DrawRectangle(isDecimal ? LightDrum : DarkDrum, null, drum);
                var low = (int)positions[i];
                var turn = positions[i] - low;
                var brush = isDecimal ? Ink : leading ? Dim : Ivory;
                DrawDigit(dc, low, drum, -turn, brush);
                if (turn > 0) DrawDigit(dc, (low + 1) % 10, drum, 1 - turn, brush);
            }
            x += DrumWidth + Gap;
        }
    }

    private void DrawDigit(DrawingContext dc, int digit, Rect drum, double offset, IBrush brush)
    {
        if (!_digits.TryGetValue((digit, brush), out var text)) _digits[(digit, brush)] = text = Text(digit.ToString(CultureInfo.InvariantCulture), brush);
        dc.DrawText(text, new(drum.X + (drum.Width - text.Width) / 2, (drum.Height - text.Height) / 2 + offset * drum.Height));
    }

    private static FormattedText Text(string s, IBrush brush) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(AppFont.Family, weight: FontWeight.Medium), FontSize, brush);

    private static ImmutableSolidColorBrush Brush(uint rgb) => new(Color.FromUInt32(0xFF000000 | rgb));

    private static IImmutableBrush Cylinder(uint edge, uint middle)
    {
        var (e, m) = (Color.FromUInt32(0xFF000000 | edge), Color.FromUInt32(0xFF000000 | middle));
        return new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(0, 1, RelativeUnit.Relative),
            GradientStops = { new(e, 0), new(m, 0.32), new(m, 0.68), new(e, 1) },
        }.ToImmutable();
    }
}

/// <summary>Barlow, a typeface drawn after road signs and number plates. Bundled, since each system has different fonts.</summary>
internal static class AppFont
{
    public static readonly FontFamily Family = new("avares://NetOdometer.Shared/Assets/Fonts#Barlow");
}
