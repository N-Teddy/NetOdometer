namespace NetOdometer.Core;

/// <summary>Turns running byte counters into bytes per second.</summary>
public sealed class SpeedMeter
{
    private (CounterReading Counters, TimeSpan At)? _last;

    public (double Down, double Up, Traffic Delta) Sample(CounterReading counters, TimeSpan at)
    {
        var last = _last;
        _last = (counters, at);
        // A newly connected adapter brings its whole running total with it, which is not traffic from this second.
        if (last is not { } l || at <= l.At || l.Counters.Adapters != counters.Adapters) return default;
        var delta = new Traffic(counters.Traffic.Received - l.Counters.Traffic.Received, counters.Traffic.Sent - l.Counters.Traffic.Sent);
        // Counters restart when the adapter resets.
        if (delta.Received < 0 || delta.Sent < 0) return default;
        var seconds = (at - l.At).TotalSeconds;
        return (delta.Received / seconds, delta.Sent / seconds, delta);
    }

    /// <summary>Call after a pause, so the gap is not averaged into the next speed.</summary>
    public void Reset() => _last = null;
}
