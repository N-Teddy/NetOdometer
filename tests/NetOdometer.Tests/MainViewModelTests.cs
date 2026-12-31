using NetOdometer.Core;
using static NetOdometer.Tests.Make;

namespace NetOdometer.Tests;

public class MainViewModelTests
{
    private static readonly DateTime Now = Utc(2026, 12, 31, 15);

    private static async Task<(MainViewModel Model, FakeSource Source)> OpenAsync()
    {
        var source = new FakeSource { Networks = [(Home, true), (Office, false)] };
        source.Hours[(Home.Key, Now)] = new(1_000_000_000, 0);
        source.Hours[(Office.Key, Now)] = new(3_000_000_000, 0);
        var model = new MainViewModel(source, new UsageStore(":memory:"), Clock(Now));
        await model.SyncAsync();
        await model.RefreshAsync();
        return (model, source);
    }

    private static async Task CountAsync(MainViewModel model, FakeSource source, string adapters, long received)
    {
        source.Counters = new(adapters, new(received, 0));
        await model.SampleSpeedAsync();
        await Task.Delay(5, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Live_traffic_adds_to_the_total_until_the_next_sync_replaces_it()
    {
        var (model, source) = await OpenAsync();
        Assert.Equal(4, model.TotalGB);
        await CountAsync(model, source, "wifi", 0);
        await CountAsync(model, source, "wifi", 500_000_000);
        Assert.Equal(4.5, model.TotalGB);
        source.Hours[(Home.Key, Now)] = new(1_500_000_000, 0);
        await model.SyncAsync();
        await model.RefreshAsync();
        Assert.Equal(4.5, model.TotalGB);
    }

    [Fact]
    public async Task Plugging_in_a_cable_does_not_add_its_whole_counter()
    {
        var (model, source) = await OpenAsync();
        await CountAsync(model, source, "wifi", 0);
        await CountAsync(model, source, "wifi cable", 40_000_000_000);
        Assert.Equal(4, model.TotalGB);
    }

    [Fact]
    public async Task After_switching_networks_live_traffic_is_not_credited_to_the_old_one()
    {
        var (model, source) = await OpenAsync();
        model.SelectNetwork(Home.Key);
        await model.RefreshAsync();
        Assert.Equal(1, model.TotalGB);
        source.Networks = [(Home, false), (Office, true)];
        await model.OnNetworksChangedAsync();
        await model.RefreshAsync();
        await CountAsync(model, source, "wifi", 0);
        await CountAsync(model, source, "wifi", 500_000_000);
        Assert.Equal(1, model.TotalGB);
    }

    [Fact]
    public async Task Choosing_a_smaller_network_lowers_the_total_even_if_another_refresh_overtakes()
    {
        var (model, _) = await OpenAsync();
        model.SelectNetwork(Home.Key);
        await model.SetLimitAsync(2_000_000_000);
        await model.RefreshAsync();
        Assert.Equal(1, model.TotalGB);
        Assert.True(model.ShowLimit);
        Assert.Equal(0, model.LimitLevel);
    }

    [Fact]
    public async Task The_list_of_networks_starts_with_all_and_says_where_each_limit_stands()
    {
        var (model, _) = await OpenAsync();
        model.SelectNetwork(Office.Key);
        await model.SetLimitAsync(3_500_000_000);
        await model.RefreshAsync();
        Assert.Equal(["All networks", "Office", "Home"], model.NetworkRows.Select(r => r.Name));
        Assert.True(model.NetworkRows[0].IsAll);
        Assert.Equal("4.00 GB", model.NetworkRows[0].Size);
        Assert.Equal(("86% of 3.5 GB", 1, true), (model.NetworkRows[1].LimitNote, model.NetworkRows[1].LimitLevel, model.NetworkRows[1].IsSelected));
        Assert.True(model.NetworkRows[2].IsConnected);
        Assert.Null(model.NetworkRows[2].LimitNote);
        Assert.Equal(("Close to the limit.", " 500 MB of 3.5 GB left"), (model.LimitLead, model.LimitRest));
        Assert.Equal("on Home", model.ConnectedText);

        await model.SetLimitAsync(2_000_000_000);
        await model.RefreshAsync();
        Assert.Equal(("Over the 2 GB limit", "Over 2 GB", 2), (model.NetworkRows[1].LimitNote, model.NetworkRows[1].LimitNoteShort, model.NetworkRows[1].LimitLevel));
        Assert.Equal("Over the limit by 1.00 GB", model.LimitText);
        // An earlier month is judged, and the list says nothing about limits as they stand now.
        model.Step(-1);
        await model.RefreshAsync();
        Assert.Null(model.NetworkRows.FirstOrDefault(r => r.Key == Office.Key)?.LimitNote);
        Assert.Equal("Stayed within the limit, 2.00 GB under 2 GB", model.LimitText);
        Assert.Equal("Back to this month", model.BackText);
        model.GoToNow();
        await model.RefreshAsync();
        Assert.Null(model.BackText);
        Assert.Equal("December 2026", model.Title);
    }

    [Fact]
    public async Task The_bars_are_measured_against_the_limit_or_the_average()
    {
        var (one, _) = await OpenAsync();
        Assert.Null(one.Reference); // one day of usage has no average worth drawing

        var source = new FakeSource { Networks = [(Home, true)] };
        source.Hours[(Home.Key, Now)] = new(1_000_000_000, 0);
        source.Hours[(Home.Key, Now.AddDays(-1))] = new(3_000_000_000, 0);
        var model = new MainViewModel(source, new UsageStore(":memory:"), Clock(Now));
        await model.SyncAsync();
        await model.RefreshAsync();
        Assert.Equal((2e9, "Average 2.00 GB a day"), (model.Reference!.Bytes, model.Reference.Text));
        model.SelectNetwork(Home.Key);
        await model.SetLimitAsync(62_000_000_000);
        await model.RefreshAsync();
        Assert.Equal((2e9, "2.00 GB a day keeps within 62 GB"), (model.Reference!.Bytes, model.Reference.Text));
        model.Kind = PeriodKind.Day;
        await model.RefreshAsync();
        Assert.Null(model.Reference);
        Assert.Equal("Monthly limit of 62 GB. Switch to Month to see how much is left.", model.LimitHint);
    }

    [Fact]
    public async Task Failures_are_shown_instead_of_crashing_and_clear_after_a_good_sync()
    {
        var (model, source) = await OpenAsync();
        source.FailListing = true;
        await model.RefreshAsync();
        Assert.NotNull(model.Problem);
        await model.SyncAsync();
        Assert.NotNull(model.Problem);
        source.FailListing = false;
        await model.SyncAsync();
        Assert.Null(model.Problem);
    }
}
