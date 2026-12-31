using System.Globalization;

namespace NetOdometer.Core;

public enum PeriodKind { Day, Week, Month, Year }

/// <summary>One bar on the chart.</summary>
public sealed record Bar(DateTime LocalStart, string Label, string FullLabel, Traffic Traffic, bool IsFuture);

/// <summary>A calendar day, week, month or year, and how it splits into bars.</summary>
public sealed record Period(PeriodKind Kind, DateOnly Start)
{
    public static Period Containing(PeriodKind kind, DateOnly day, CultureInfo? culture = null)
    {
        var first = (culture ?? CultureInfo.CurrentCulture).DateTimeFormat.FirstDayOfWeek;
        return new(kind, kind switch
        {
            PeriodKind.Week => day.AddDays(-(((int)day.DayOfWeek - (int)first + 7) % 7)),
            PeriodKind.Month => new(day.Year, day.Month, 1),
            PeriodKind.Year => new(day.Year, 1, 1),
            _ => day,
        });
    }

    /// <summary>First day after the period.</summary>
    public DateOnly End => Shift(1).Start;

    public Period Shift(int by) => this with
    {
        Start = Kind switch
        {
            PeriodKind.Week => Start.AddDays(7 * by),
            PeriodKind.Month => Start.AddMonths(by),
            PeriodKind.Year => Start.AddYears(by),
            _ => Start.AddDays(by),
        }
    };

    public bool Contains(DateOnly day) => day >= Start && day < End;

    public string Describe(DateOnly today, CultureInfo? culture = null)
    {
        var c = culture ?? CultureInfo.CurrentCulture;
        if (Contains(today))
            return Kind switch { PeriodKind.Day => "today", PeriodKind.Week => "this week", PeriodKind.Month => "this month", _ => "this year" };
        if (Kind == PeriodKind.Day && Start == today.AddDays(-1)) return "yesterday";
        return Kind switch
        {
            PeriodKind.Week => $"{Start.ToString("d MMM", c)} to {End.AddDays(-1).ToString("d MMM yyyy", c)}",
            PeriodKind.Month => Start.ToString("MMMM yyyy", c),
            PeriodKind.Year => Start.Year.ToString(c),
            _ => Start.ToString("ddd d MMM yyyy", c),
        };
    }

    /// <summary>Splits hourly figures into bars: hours of a day, days of a week or month, months of a year.</summary>
    public IReadOnlyList<Bar> ToBars(IEnumerable<HourUsage> hours, TimeProvider clock, CultureInfo? culture = null)
    {
        var c = culture ?? CultureInfo.CurrentCulture;
        var now = clock.GetLocalNow().DateTime;
        var sums = new Dictionary<DateTime, Traffic>();
        foreach (var h in hours)
        {
            var slot = Slot(clock.ToLocal(h.HourUtc));
            sums[slot] = sums.GetValueOrDefault(slot) + h.Traffic;
        }

        var bars = new List<Bar>();
        var end = End.ToDateTime(TimeOnly.MinValue);
        for (var t = Start.ToDateTime(TimeOnly.MinValue); t < end; t = Kind switch
        {
            PeriodKind.Day => t.AddHours(1),
            PeriodKind.Year => t.AddMonths(1),
            _ => t.AddDays(1),
        })
        {
            var (label, full) = Kind switch
            {
                PeriodKind.Day => (t.ToString("HH", c), $"{t.ToString("t", c)} to {t.AddHours(1).ToString("t", c)}"),
                PeriodKind.Week => (t.ToString("ddd", c), t.ToString("dddd d MMMM", c)),
                PeriodKind.Year => (t.ToString("MMM", c), t.ToString("MMMM yyyy", c)),
                _ => (t.Day.ToString(c), t.ToString("dddd d MMMM", c)),
            };
            bars.Add(new(t, label, full, sums.GetValueOrDefault(t), t > now));
        }
        return bars;
    }

    private DateTime Slot(DateTime local) => Kind switch
    {
        PeriodKind.Day => local.Date.AddHours(local.Hour),
        PeriodKind.Year => new(local.Year, local.Month, 1),
        _ => local.Date,
    };
}
