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
