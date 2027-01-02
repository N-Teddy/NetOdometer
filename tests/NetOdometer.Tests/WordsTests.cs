using System.Globalization;
using System.Text.RegularExpressions;
using NetOdometer.Core;

namespace NetOdometer.Tests;

/// <summary>The other tests run in English, so none of these switch the language for the whole process.</summary>
public class WordsTests
{
    public static TheoryData<string> Others => [.. Words.Languages.Select(l => l.Code).Where(c => c != Words.English)];

    private static string[] Marks(string text) => [.. Regex.Matches(text, @"\{\d").Select(m => m.Value).Distinct().Order()];

    [Theory, MemberData(nameof(Others))]
    public void A_language_has_no_lines_of_its_own_and_fills_in_what_English_does(string language)
    {
        var english = Words.Keys(Words.English).ToHashSet();
        Assert.DoesNotContain(Words.Keys(language), k => !english.Contains(k));
        foreach (var key in english)
            Assert.True(Marks(Words.Get(key, Words.English)).SequenceEqual(Marks(Words.Get(key, language))), $"{language} fills in other things than English does in \"{key}\"");
    }

    [Theory, MemberData(nameof(Others))]
    public void Every_line_that_is_read_is_translated(string language)
    {
        // Patterns for dates and a few names are the same in more than one language.
        var same = new[] { "units", "title.", "bar.", "date.", "when.year", "net.wifi", "versionLine", "pct", "gbSays" };
        var missing = Words.Keys(Words.English).Except(Words.Keys(language)).Where(k => !same.Any(k.StartsWith)).ToList();
        Assert.True(missing.Count == 0, $"{language} lacks: {string.Join(", ", missing)}");
    }

    [Fact]
    public void The_language_picked_in_the_setup_counts_until_one_is_chosen_in_the_app()
    {
        using var store = new UsageStore(":memory:");
        try
        {
            Words.Start(store, "es");
            Assert.Equal("es", Words.Language);
            Words.Choose(store, "fr");
            Words.Start(store, "es");
            Assert.Equal("fr", Words.Language);
        }
        finally { Words.Use("en"); }
    }

    [Fact]
    public void Dates_follow_each_language()
    {
        var day = new DateOnly(2026, 12, 18);
        Assert.Equal("in November 2026", string.Format(CultureInfo.GetCultureInfo("en-GB"), Words.Get("when.month", "en"), day.AddMonths(-1)));
        Assert.Equal("en novembre 2026", string.Format(CultureInfo.GetCultureInfo("fr-FR"), Words.Get("when.month", "fr"), day.AddMonths(-1)));
        Assert.Equal("en noviembre de 2026", string.Format(CultureInfo.GetCultureInfo("es-ES"), Words.Get("when.month", "es"), day.AddMonths(-1)));
        Assert.Equal("14 al 20 dic 2026", string.Format(CultureInfo.GetCultureInfo("es-ES"), Words.Get("title.week", "es"), day.AddDays(-4), day.AddDays(2)));
    }

    [Fact]
    public void A_strong_start_is_told_from_the_rest()
    {
        Assert.Equal(("Over the limit", " by 2 GB"), Words.Lead("<b>Over the limit</b> by 2 GB"));
        Assert.Equal(("", "Plain"), Words.Lead("Plain"));
        Assert.Equal("Over the limit by 2 GB", Words.Plain("<b>Over the limit</b> by 2 GB"));
    }

    [Fact]
    public void An_unknown_name_is_shown_as_it_is() => Assert.Equal("none", Words.Get("none"));
}
