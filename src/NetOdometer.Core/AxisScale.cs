namespace NetOdometer.Core;

/// <summary>Round gridline values for a chart axis of byte sizes.</summary>
public static class AxisScale
{
    /// <summary>Evenly spaced ticks from zero to at or just above <paramref name="max"/>.</summary>
    public static IReadOnlyList<double> Ticks(double max, int target = 4)
    {
        if (max <= 0) return [0];
        var raw = max / target;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var step = new[] { 1, 2, 2.5, 5, 10 }.Select(m => m * magnitude).First(s => s >= raw * 0.999);
        var count = (int)Math.Ceiling(max / step - 1e-9);
        return Enumerable.Range(0, count + 1).Select(i => i * step).ToList();
    }
}
