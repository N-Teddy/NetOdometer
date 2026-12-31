using System.Globalization;

namespace NetOdometer.Core;

public enum PeriodKind { Day, Week, Month, Year }

/// <summary>One bar on the chart.</summary>
/// <param name="IsNow">The hour, day or month that is still running.</param>
public sealed record Bar(DateTime LocalStart, string Label, string FullLabel, Traffic Traffic, bool IsFuture, bool IsNow = false);

/// <summary>A calendar day, week, month or year, and how it splits into bars.</summary>
public sealed record Period(PeriodKind Kind, DateOnly Start)
{
    public static Period Containing(PeriodKind kind, DateOnly day, CultureInfo? culture = null)
    {
        var first = (culture ?? Words.Culture).DateTimeFormat.FirstDayOfWeek;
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

    /// <summary>The period as it reads in a sentence: "this month", "in November 2026", "yesterday".</summary>
    public string Describe(DateOnly today, CultureInfo? culture = null)
    {
        var c = culture ?? Words.Culture;
        if (Contains(today)) return Words.Get($"now.{Kind}");
        if (Kind == PeriodKind.Day && Start == today.AddDays(-1)) return Words.Get("yesterday");
        return Kind switch
        {
            PeriodKind.Week => string.Format(c, Words.Get("when.week"), Start, End.AddDays(-1)),
            PeriodKind.Month => string.Format(c, Words.Get("when.month"), Start),
            PeriodKind.Year => string.Format(c, Words.Get("when.year"), Start),
            _ => string.Format(c, Words.Get("when.day"), Start),
        };
    }

    /// <summary>The period by its date, for the label between the two arrows: "December 2026".</summary>
    public string Title(CultureInfo? culture = null)
    {
        var c = culture ?? Words.Culture;
        var last = End.AddDays(-1);
        return Words.Capital(Kind switch
        {
            PeriodKind.Week => string.Format(c, Words.Get(Start.Month == last.Month ? "title.week" : "title.weekCross"), Start, last),
            PeriodKind.Month => string.Format(c, Words.Get("title.month"), Start),
            PeriodKind.Year => Start.Year.ToString(c),
            _ => string.Format(c, Words.Get("title.day"), Start),
        });
    }

    /// <summary>Splits hourly figures into bars: hours of a day, days of a week or month, months of a year.</summary>
    public IReadOnlyList<Bar> ToBars(IEnumerable<HourUsage> hours, TimeProvider clock, CultureInfo? culture = null)
    {
        var c = culture ?? Words.Culture;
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
            var next = Kind switch { PeriodKind.Day => t.AddHours(1), PeriodKind.Year => t.AddMonths(1), _ => t.AddDays(1) };
            var (label, full) = Kind switch
            {
                PeriodKind.Day => (t.ToString("HH", c), string.Format(c, Words.Get("bar.hour"), t, next)),
                PeriodKind.Week => (string.Format(c, Words.Get("bar.weekday"), t), string.Format(c, Words.Get("bar.day"), t)),
                PeriodKind.Year => (t.ToString("MMM", c), string.Format(c, Words.Get("title.month"), t)),
                _ => (t.Day.ToString(c), string.Format(c, Words.Get("bar.day"), t)),
            };
            bars.Add(new(t, label, Words.Capital(full), sums.GetValueOrDefault(t), t > now, t <= now && now < next));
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
