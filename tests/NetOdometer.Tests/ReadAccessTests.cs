using NetOdometer.Core;

namespace NetOdometer.Tests;

public class ReadAccessTests
{
    private static readonly DateTime Now = new(2026, 5, 20, 15, 0, 0, DateTimeKind.Utc);
    private static readonly Network WiFi = new("wifi", "Wi-Fi", NetworkKind.WiFi);

    private static UsageStore Synced()
    {
        var store = new UsageStore(":memory:");
        store.SaveNetwork(WiFi);
        store.SaveSync(WiFi.Key, [], [], Now);
        return store;
    }

    [Fact]
    public void Access_given_while_the_app_was_closed_has_everything_read_again()
    {
        using var store = Synced();
        Assert.False(ReadAccess.Gained(store, usage: false, mobile: false));
        Assert.Equal(Now, store.GetSyncedUtc(WiFi.Key));

        Assert.True(ReadAccess.Gained(store, usage: true, mobile: false)); // as at the next start
        Assert.Null(store.GetSyncedUtc(WiFi.Key));
    }

    [Fact]
    public void It_happens_once_for_each_thing_gained_and_again_after_losing_it()
    {
        using var store = Synced();
        Assert.True(ReadAccess.Gained(store, true, false));
        Assert.False(ReadAccess.Gained(store, true, false));
        Assert.True(ReadAccess.Gained(store, true, true));
        Assert.False(ReadAccess.Gained(store, false, false));
        Assert.True(ReadAccess.Gained(store, true, true));
    }
}
