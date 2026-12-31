using System.Globalization;

namespace NetOdometer.Core;

public sealed record LimitAlert(Network Network, int Percent, long Used, long Limit);

/// <summary>Warns once per month when a network reaches 80% and 100% of its monthly limit.</summary>
public sealed class LimitMonitor(UsageStore store, TimeProvider clock)
{
    private static readonly int[] Steps = [100, 80];

    public IReadOnlyList<LimitAlert> Check()
    {
        var month = Period.Containing(PeriodKind.Month, clock.Today());
        var alerts = new List<LimitAlert>();
        foreach (var (network, traffic) in store.GetNetworkTotals(clock.LocalMidnightUtc(month.Start), clock.LocalMidnightUtc(month.End)))
        {
            if (store.GetMonthlyLimit(network.Key) is not { } limit) continue;
            var step = Steps.FirstOrDefault(s => traffic.Total >= (decimal)limit * s / 100);
            if (step == 0) continue;
            // The limit is part of the mark, so changing it arms the warnings again.
            var mark = string.Create(CultureInfo.InvariantCulture, $"{month.Start:yyyy-MM}|{limit}|");
            var name = "alerted:" + network.Key;
            var previous = store.GetSetting(name);
            if (previous?.StartsWith(mark, StringComparison.Ordinal) == true
                && int.Parse(previous[mark.Length..], CultureInfo.InvariantCulture) >= step) continue;
            store.SetSetting(name, mark + step.ToString(CultureInfo.InvariantCulture));
            alerts.Add(new(network, step, traffic.Total, limit));
        }
        return alerts;
    }
}
