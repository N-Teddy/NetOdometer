using NetOdometer.Core;
using static NetOdometer.Tests.Make;

namespace NetOdometer.Tests;

public class CounterUsageSourceTests
{
    private sealed class FakeProbe : IAdapterProbe
    {
        public event Action? NetworksChanged { add { } remove { } }
        public string BootId { get; set; } = "boot1";
        public List<AdapterReading> Readings { get; set; } = [];
        public IReadOnlyList<AdapterReading> Read() => Readings;
        public void Set(Network network, long received, long sent = 0, string adapter = "wlan0") => Readings = [new(adapter, network, new(received, sent))];
    }

    private static readonly DateTime Now = Utc(2026, 12, 31, 15);
    private readonly FakeProbe _probe = new();
    private readonly UsageStore _store = new(":memory:");

    private Task SyncAsync(int minute = 0)
    {
        // A new source each time, because the app may have been closed in between.
        var clock = Clock(Now.AddMinutes(minute));
        return new UsageSync(new CounterUsageSource(_probe, _store, clock, "none"), _store, clock).RunAsync(TestContext.Current.CancellationToken);
    }

    private long Total(string? network = null) => _store.GetHours(network, Now.AddDays(-9), Now.AddDays(9)).Sum(h => h.Traffic.Total);

    [Fact]
    public async Task Counts_only_what_moved_since_install()
    {
        _probe.Set(Home, 5_000_000, 100);
        await SyncAsync();
        Assert.Equal(0, Total());
        _probe.Set(Home, 5_000_700, 130);
        await SyncAsync();
        await SyncAsync();
        Assert.Equal(730, Total());
    }

    [Fact]
    public async Task Traffic_goes_to_the_hour_it_was_counted_in()
    {
        _probe.Set(Home, 0); await SyncAsync();
        _probe.Set(Home, 10); await SyncAsync(30);
        _probe.Set(Home, 30); await SyncAsync(90);
        Assert.Equal([10, 20], _store.GetHours(null, Now, Now.AddHours(2)).Select(h => h.Traffic.Total));
    }

    [Fact]
    public async Task Traffic_before_a_switch_belongs_to_the_old_network()
    {
        _probe.Set(Home, 100); await SyncAsync();
        _probe.Set(Office, 150); await SyncAsync();
        _probe.Set(Office, 157); await SyncAsync();
        Assert.Equal(50, Total(Home.Key));
        Assert.Equal(7, Total(Office.Key));
    }

    [Theory]
    [InlineData(40)]   // counters are lower than before the restart
    [InlineData(9000)] // counters have already passed the old figure
    public async Task After_a_restart_everything_counted_so_far_is_new(long received)
    {
        _probe.Set(Home, 1000); await SyncAsync();
        _probe.BootId = "boot2";
        _probe.Set(Home, received); await SyncAsync();
        Assert.Equal(received, Total());
    }

    [Fact]
    public async Task An_adapter_reset_without_a_restart_counts_from_zero()
    {
        _probe.Set(Home, 1000); await SyncAsync();
        _probe.Set(Home, 25); await SyncAsync();
        Assert.Equal(25, Total());
    }

    [Fact]
    public async Task Networks_recorded_elsewhere_are_followed_but_not_counted()
    {
        var source = new CounterUsageSource(_probe, _store, Clock(Now), "none", key => key == Office.Key);
        _probe.Set(Home, 0); await source.PrepareAsync();
        _probe.Set(Office, 100); await source.PrepareAsync(); // moved while on Home, which something else records
        _probe.Set(Office, 107); await source.PrepareAsync();
        Assert.Equal(7, Total());
    }

    [Fact]
    public async Task A_cable_plugged_in_later_starts_from_its_first_reading_and_survives_unplugging()
    {
        var wired = new Network("ethernet:eth0", "Wired", NetworkKind.Ethernet);
        _probe.Set(Home, 0); await SyncAsync();
        _probe.Set(wired, 800_000, adapter: "eth0"); await SyncAsync();
        Assert.Equal(0, Total());
        _probe.Set(Home, 5); await SyncAsync();
        _probe.Set(wired, 800_009, adapter: "eth0"); await SyncAsync();
        Assert.Equal(9, Total(wired.Key));
        Assert.Equal(5, Total(Home.Key));
    }
}
