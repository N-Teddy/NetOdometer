using System.IO;
using NetOdometer.Core;
using static NetOdometer.Tests.Make;

namespace NetOdometer.Tests;

public class StoreAndSyncTests
{
    private static readonly DateTime Now = Utc(2026, 12, 31, 15);

    [Fact]
    public async Task First_sync_reads_all_history_in_pieces_without_gaps_or_overlap()
    {
        var source = new FakeSource();
        using var store = new UsageStore(":memory:");
        await new UsageSync(source, store, Clock(Now.AddMinutes(20))).RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(Now.AddHours(1), source.HourCalls[^1].To);
        Assert.True(source.HourCalls[0].From > Now.AddDays(-59) && source.HourCalls[0].From <= Now.AddDays(-59).AddHours(1));
        Assert.All(source.HourCalls, c => Assert.True(c.To - c.From <= TimeSpan.FromDays(28)));
        for (var i = 1; i < source.HourCalls.Count; i++) Assert.Equal(source.HourCalls[i - 1].To, source.HourCalls[i].From);
    }

    [Fact]
    public async Task Repeating_a_sync_never_double_counts()
    {
        var source = new FakeSource();
        source.Hours[("wifi:Home", Now)] = new(100, 10);
        source.Apps[("wifi:Home", new(2026, 12, 31))] = [new("a.exe", new(90, 9))];
        using var store = new UsageStore(":memory:");
        var sync = new UsageSync(source, store, Clock(Now));
        await sync.RunAsync(TestContext.Current.CancellationToken);
        source.Hours[("wifi:Home", Now)] = new(150, 15);
        await sync.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new Traffic(150, 15), Assert.Single(store.GetHours(null, Now, Now.AddHours(1))).Traffic);
        Assert.Equal(new Traffic(90, 9), Assert.Single(store.GetApps(null, new(2026, 12, 31), new(2027, 1, 1))).Traffic);
    }

    [Fact]
    public async Task History_survives_after_windows_forgets_it()
    {
        var source = new FakeSource();
        source.Hours[("wifi:Home", Now)] = new(100, 10);
        using var store = new UsageStore(":memory:");
        var clock = Clock(Now);
        var sync = new UsageSync(source, store, clock);
        await sync.RunAsync(TestContext.Current.CancellationToken);
        source.Hours.Clear();
        clock.Advance(TimeSpan.FromDays(200));
        await sync.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(110, store.GetHours("wifi:Home", Now, Now.AddHours(1)).Sum(h => h.Traffic.Total));
    }

    [Fact]
    public async Task Later_syncs_skip_idle_networks_but_finish_one_that_just_disconnected()
    {
        var source = new FakeSource { Networks = [(Home, true), (Office, false)] };
        using var store = new UsageStore(":memory:");
        var clock = Clock(Now);
        var sync = new UsageSync(source, store, clock);
        await sync.RunAsync(TestContext.Current.CancellationToken);
        Assert.Contains(source.HourCalls, c => c.Network == "wifi:Office");

        source.HourCalls.Clear();
        source.Networks = [(Home, false), (Office, false)];
        await sync.RunAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["wifi:Home"], source.HourCalls.Select(c => c.Network).Distinct());

        source.HourCalls.Clear();
        clock.Advance(TimeSpan.FromMinutes(11));
        await sync.RunAsync(TestContext.Current.CancellationToken);
        Assert.Empty(source.HourCalls);
    }

    [Fact]
    public async Task Traffic_filed_late_for_a_network_that_disconnected_is_still_read()
    {
        // Switching networks causes several syncs at once, and Android files the last of the old network's traffic up to half a minute later.
        var source = new FakeSource { Networks = [(Home, false), (Office, true)] };
        var clock = Clock(Now);
        using var store = new UsageStore(":memory:");
        var sync = new UsageSync(source, store, clock);
        await sync.RunAsync(TestContext.Current.CancellationToken);
        source.Networks = [(Home, true), (Office, false)];
        for (var i = 0; i < 3; i++) await sync.RunAsync(TestContext.Current.CancellationToken);

        source.Hours[(Office.Key, Now)] = new(700, 0);
        clock.Advance(TimeSpan.FromMinutes(5)); // as often as it syncs while nobody is looking
        await sync.RunAsync(TestContext.Current.CancellationToken);
        Assert.Equal(700, store.GetHours(Office.Key, Now, Now.AddHours(1)).Sum(h => h.Traffic.Total));
    }

    [Fact]
    public async Task A_network_used_only_between_syncs_is_picked_up_within_the_hour()
    {
        var source = new FakeSource { Networks = [(Home, true), (Office, false)] };
        var clock = Clock(Now);
        using var store = new UsageStore(":memory:");
        var sync = new UsageSync(source, store, clock);
        await sync.RunAsync(TestContext.Current.CancellationToken);
        source.Hours[(Office.Key, Now)] = new(700, 0);
        clock.Advance(TimeSpan.FromMinutes(61));
        await sync.RunAsync(TestContext.Current.CancellationToken);
        Assert.Equal(700, store.GetHours(Office.Key, Now, Now.AddHours(1)).Sum(h => h.Traffic.Total));
    }

    [Fact]
    public async Task One_failing_network_does_not_block_the_others()
    {
        var source = new FakeSource { Networks = [(Home, true), (Office, true)], FailFor = Home.Key };
        source.Hours[(Office.Key, Now)] = new(5, 0);
        source.Hours[(Home.Key, Now)] = new(7, 0);
        using var store = new UsageStore(":memory:");
        var sync = new UsageSync(source, store, Clock(Now));
        await Assert.ThrowsAsync<InvalidOperationException>(() => sync.RunAsync(TestContext.Current.CancellationToken));
        Assert.Equal(5, store.GetHours(null, Now, Now.AddHours(1)).Sum(h => h.Traffic.Total));
        source.FailFor = null;
        await sync.RunAsync(TestContext.Current.CancellationToken);
        Assert.Equal(12, store.GetHours(null, Now, Now.AddHours(1)).Sum(h => h.Traffic.Total));
    }

    [Fact]
    public async Task A_clock_that_was_ahead_leaves_no_gap()
    {
        var source = new FakeSource();
        using var store = new UsageStore(":memory:");
        store.SaveNetwork(Home);
        store.SaveSync(Home.Key, [], [], Now.AddDays(300));
        source.Hours[(Home.Key, Now.AddHours(-9))] = new(900, 0);
        await new UsageSync(source, store, Clock(Now)).RunAsync(TestContext.Current.CancellationToken);
        Assert.Equal(900, store.GetHours(null, Now.AddDays(-1), Now).Sum(h => h.Traffic.Total));
    }

    [Fact]
    public async Task Sync_after_midnight_also_completes_yesterdays_programs()
    {
        var source = new FakeSource();
        var clock = Clock(Utc(2026, 12, 30, 23).AddMinutes(50));
        source.Hours[("wifi:Home", Utc(2026, 12, 30, 23))] = new(5, 5);
        using var store = new UsageStore(":memory:");
        var sync = new UsageSync(source, store, clock);
        await sync.RunAsync(TestContext.Current.CancellationToken);
        source.AppCalls.Clear();
        source.Hours[("wifi:Home", Utc(2026, 12, 31, 0))] = new(5, 5);
        clock.Advance(TimeSpan.FromMinutes(20));
        await sync.RunAsync(TestContext.Current.CancellationToken);
        Assert.Equal([new DateOnly(2026, 12, 30), new DateOnly(2026, 12, 31)], source.AppCalls.Select(c => c.Day).Order());
    }

    [Fact]
    public void Totals_split_by_network_and_add_up_for_all()
    {
        using var store = new UsageStore(":memory:");
        store.SaveNetwork(Home); store.SaveNetwork(Office);
        store.SaveSync(Home.Key, [new(Now, new(100, 1))], [], Now);
        store.SaveSync(Office.Key, [new(Now, new(300, 3))], [], Now);

        Assert.Equal(["Office", "Home"], store.GetNetworkTotals(Now, Now.AddHours(1)).Select(t => t.Network.Name));
        Assert.Equal(new Traffic(400, 4), Assert.Single(store.GetHours(null, Now, Now.AddHours(1))).Traffic);
        Assert.Equal(new Traffic(100, 1), Assert.Single(store.GetHours(Home.Key, Now, Now.AddHours(1))).Traffic);
        Assert.All(store.GetNetworkTotals(Now.AddHours(1), Now.AddHours(2)), t => Assert.Equal(0, t.Traffic.Total));
    }

    [Fact]
    public void Data_is_kept_when_the_file_is_reopened()
    {
        var path = Path.Combine(Path.GetTempPath(), $"netodometer-{Guid.NewGuid():N}.db");
        try
        {
            using (var store = new UsageStore(path))
            {
                store.SaveNetwork(Home);
                store.SetMonthlyLimit(Home.Key, 5);
                store.SaveSync(Home.Key, [new(Now, new(1, 2))], [], Now);
            }
            using (var store = new UsageStore(path))
            {
                store.SaveNetwork(Home with { Name = "Renamed" });
                Assert.Equal(5, store.GetMonthlyLimit(Home.Key));
                Assert.Equal(Now, store.GetSyncedUtc(Home.Key));
                Assert.Equal(Now, store.GetFirstHourUtc());
            }
        }
        finally { foreach (var f in new[] { path, path + "-wal", path + "-shm" }) File.Delete(f); }
    }

    [Fact]
    public void Limit_warns_once_at_80_and_once_at_100_then_again_next_month_or_after_a_change()
    {
        using var store = new UsageStore(":memory:");
        var clock = Clock(Now);
        var monitor = new LimitMonitor(store, clock);
        store.SaveNetwork(Home);
        store.SetMonthlyLimit(Home.Key, 1000);

        store.SaveSync(Home.Key, [new(Now, new(799, 0))], [], Now);
        Assert.Empty(monitor.Check());
        store.SaveSync(Home.Key, [new(Now, new(800, 0))], [], Now);
        Assert.Equal(80, Assert.Single(monitor.Check()).Percent);
        Assert.Empty(monitor.Check());
        store.SaveSync(Home.Key, [new(Now, new(1000, 0))], [], Now);
        Assert.Equal(100, Assert.Single(monitor.Check()).Percent);
        Assert.Empty(monitor.Check());

        store.SetMonthlyLimit(Home.Key, 1200);
        Assert.Equal(80, Assert.Single(monitor.Check()).Percent);

        clock.Advance(TimeSpan.FromDays(1));
        Assert.Empty(monitor.Check());
        var january = Utc(2027, 1, 1, 15);
        store.SaveSync(Home.Key, [new(january, new(1200, 0))], [], january);
        Assert.Equal(100, Assert.Single(monitor.Check()).Percent);
    }
}
