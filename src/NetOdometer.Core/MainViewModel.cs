using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace NetOdometer.Core;

/// <summary>An entry in the network picker. A null key means every network together.</summary>
public sealed record NetworkChoice(string? Key, string Name)
{
    public override string ToString() => Name;
}

public sealed record UsageRow(string Key, string Name, string Detail, string Size, double Share, object? Icon, bool IsSelected)
{
    public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "?";
    public bool HasIcon => Icon is not null;
}

/// <summary>Everything the dashboard shows and does, shared by the apps on every platform.</summary>
public sealed class MainViewModel : INotifyPropertyChanged
{
    public const int SpeedSamples = 60;
    private const int ProgramsShownAtFirst = 8;
    private const long CatchUpBytes = 5_000_000;
    private static readonly TimeSpan CatchUpAfter = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SyncWhenVisible = TimeSpan.FromSeconds(60), SyncInTray = TimeSpan.FromMinutes(5);

    private readonly IUsageSource _source;
    private readonly UsageStore _store;
    private readonly TimeProvider _clock;
    private readonly UsageSync _sync;
    private readonly LimitMonitor _limits;
    private readonly IAppCatalog _catalog;
    private readonly SpeedMeter _meter = new();
    private readonly SemaphoreSlim _syncGate = new(1, 1);
    private readonly UiTimer _speedTimer, _syncTimer;
    private TimeSpan _lastSync;
    private readonly Stopwatch _elapsed = Stopwatch.StartNew();
    private readonly List<(double, double)> _samples = [];

    private List<string> _connected = [];
    private Traffic _stored, _sinceSync;
    private DateOnly _today;
    private int _refresh;
    private bool _sampling, _visible, _syncAgain, _imported;
    /// <summary>The period or network changed, so the next figures shown may be lower. Holds until a refresh completes.</summary>
    private bool _newView = true;

    /// <remarks>Create it on the UI thread.</remarks>
    public MainViewModel(IUsageSource source, UsageStore store, TimeProvider clock, IAppCatalog? catalog = null)
    {
        (_source, _store, _clock, _catalog) = (source, store, clock, catalog ?? new PlainAppCatalog());
        _sync = new(source, store, clock);
        _limits = new(store, clock);
        _today = clock.Today();
        Period = Period.Containing(PeriodKind.Month, _today);
        var ui = SynchronizationContext.Current;
        _speedTimer = new(TimeSpan.FromSeconds(1), ui, () => _ = SampleSpeedAsync());
        _syncTimer = new(SyncInTray, ui, () => _ = SyncAsync());
        source.NetworksChanged += () =>
        {
            if (ui is null) _ = OnNetworksChangedAsync();
            else ui.Post(_ => _ = OnNetworksChangedAsync(), null);
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<LimitAlert>? LimitReached;
    /// <summary>Raised after each sync with today's traffic on all networks.</summary>
    public event Action<Traffic>? TodayChanged;

    public IReadOnlyList<NetworkChoice> Choices { get; private set => Set(ref field, value); } = [new(null, "All networks")];
    public string? SelectedKey { get; private set; }
    public NetworkChoice? SelectedChoice
    {
        get => Choices.FirstOrDefault(c => c.Key == SelectedKey) ?? Choices[0];
        set
        {
            // The picker briefly reports null while its list is being replaced.
            if (value is null || value.Key == SelectedKey) return;
            SelectNetwork(value.Key);
        }
    }

    public Period Period { get; private set; }
    public PeriodKind Kind { get => Period.Kind; set { if (value != Period.Kind) Show(Period.Containing(value, Period.Contains(_today) ? _today : Period.Start)); } }
    public bool CanGoForward => !Period.Contains(_today) && Period.Start < _today;

    public double TotalGB { get; private set => Set(ref field, value); }
    public string Caption { get; private set => Set(ref field, value); } = "";
    public string Heading { get; private set => Set(ref field, value); } = "";
    public string DownloadText { get; private set => Set(ref field, value); } = "";
    public string UploadText { get; private set => Set(ref field, value); } = "";
    public IReadOnlyList<Bar> Bars { get; private set => Set(ref field, value); } = [];
    public IReadOnlyList<UsageRow> NetworkRows { get; private set => Set(ref field, value); } = [];
    public IReadOnlyList<UsageRow> AppRows { get; private set => Set(ref field, value); } = [];
    public bool ShowAllApps { get; private set; }
    public string? MoreAppsText { get; private set => Set(ref field, value); }
    public string ProgramsTitle => char.ToUpperInvariant(_source.ProgramWord[0]) + _source.ProgramWord[1..];
    /// <summary>Shown in place of the programs list when there is nothing to list.</summary>
    public string? ProgramsNote { get; private set => Set(ref field, value); }
    public string? EmptyText { get; private set => Set(ref field, value); }
    public string? HistoryNote { get; private set => Set(ref field, value); }

    public string DownSpeed { get; private set => Set(ref field, value); } = ByteText.Speed(0);
    public string UpSpeed { get; private set => Set(ref field, value); } = ByteText.Speed(0);
    public IReadOnlyList<(double Down, double Up)> Samples { get; private set => Set(ref field, value); } = [];
    public string? Problem { get; private set => Set(ref field, value); }

    public bool CanSetLimit => SelectedKey is not null;
    public string LimitButtonText { get; private set => Set(ref field, value); } = "";
    public long? Limit { get; private set; }
    public bool ShowLimit { get; private set => Set(ref field, value); }
    public string LimitText { get; private set => Set(ref field, value); } = "";
    /// <summary>How much of the limit is used, from 0 to 1.</summary>
    public double LimitUsed { get; private set => Set(ref field, value); }
    /// <summary>0 = fine, 1 = close to the limit, 2 = over it.</summary>
    public int LimitLevel { get; private set => Set(ref field, value); }

    public async Task StartAsync()
    {
        _syncTimer.Start();
        await SyncAsync();
    }

    /// <summary>Live figures only run while someone can see them.</summary>
    public async void SetVisible(bool visible)
    {
        if (visible == _visible) return;
        _visible = visible;
        _syncTimer.Interval = visible ? SyncWhenVisible : SyncInTray;
        if (!visible) { _speedTimer.Stop(); return; }
        _meter.Reset();
        _samples.Clear();
        _speedTimer.Start();
        await RefreshAsync();
        await SyncAsync();
    }

    /// <summary>
    /// Syncs at once, so a network used only for a minute between two timed syncs is still noticed.
    /// Until that is done, live bytes are not credited to any single network.
    /// </summary>
    internal async Task OnNetworksChangedAsync()
    {
        _connected = [];
        _meter.Reset();
        await SyncAsync();
    }

    /// <summary>Call when the source can suddenly see more, to read its whole history again.</summary>
    public async Task ReimportAsync()
    {
        try { await Task.Run(_store.ForgetSyncTimes); }
        catch (Exception e) { Problem = $"Couldn't update the usage history. ({e.Message.Trim()})"; return; }
        _sync.Restart();
        await SyncAsync();
    }

    /// <summary>Call when the clock or time zone was changed.</summary>
    public async Task OnClockChangedAsync()
    {
        _newView = true;
        await SyncAsync();
    }

    public async Task SyncAsync()
    {
        if (!await _syncGate.WaitAsync(0)) { _syncAgain = true; return; }
        do
        {
            _syncAgain = false;
            await SyncOnceAsync();
        } while (_syncAgain);
        _syncGate.Release();
        if (_visible) await RefreshAsync();
    }

    private async Task SyncOnceAsync()
    {
        try
        {
            var before = _sinceSync;
            _lastSync = _elapsed.Elapsed;
            await Task.Run(() => _sync.RunAsync());
            _sinceSync = new(_sinceSync.Received - before.Received, _sinceSync.Sent - before.Sent);
            _imported = true;
            Problem = null;

            var today = _clock.Today();
            if (today != _today)
            {
                var wasCurrent = Period.Contains(_today);
                _today = today;
                if (wasCurrent) { Period = Period.Containing(Period.Kind, today); _newView = true; }
            }
            var used = await Task.Run(() => Sum(_store.GetHours(null, _clock.LocalMidnightUtc(today), _clock.LocalMidnightUtc(today.AddDays(1)))));
            TodayChanged?.Invoke(used);
            await CheckLimitsAsync();
        }
        catch (Exception e)
        {
            Problem = $"Couldn't update from this device's usage records, so figures may be out of date. Trying again shortly. ({e.Message.Trim()})";
        }
    }

    private async Task CheckLimitsAsync()
    {
        foreach (var alert in await Task.Run(_limits.Check)) LimitReached?.Invoke(alert);
    }

    public void SelectNetwork(string? key)
    {
        SelectedKey = key;
        ShowAllApps = false;
        _newView = true;
        _ = RefreshAsync();
    }

    public void Step(int by) { if (by < 0 || CanGoForward) Show(Period.Shift(by)); }

    /// <summary>Goes one level closer: a month in the year view, or a day in the week and month views.</summary>
    public void Open(Bar bar)
    {
        if (Period.Kind != PeriodKind.Day)
            Show(Period.Containing(Period.Kind == PeriodKind.Year ? PeriodKind.Month : PeriodKind.Day, DateOnly.FromDateTime(bar.LocalStart)));
    }

    public void ToggleAllApps() { ShowAllApps = !ShowAllApps; _ = RefreshAsync(); }

    public async Task SetLimitAsync(long? bytes)
    {
        if (SelectedKey is not { } key) return;
        try
        {
            await Task.Run(() => _store.SetMonthlyLimit(key, bytes));
            await CheckLimitsAsync();
        }
        catch (Exception e) { Problem = $"Couldn't save the limit. ({e.Message.Trim()})"; }
        await RefreshAsync();
    }

    private void Show(Period period)
    {
        Period = period;
        ShowAllApps = false;
        _newView = true;
        _ = RefreshAsync();
    }

    internal async Task RefreshAsync()
    {
        try { await LoadViewAsync(); }
        catch (Exception e) { Problem = $"Couldn't read the usage history. Trying again shortly. ({e.Message.Trim()})"; }
    }

    private async Task LoadViewAsync()
    {
        var id = ++_refresh;
        var (period, key, today, all) = (Period, SelectedKey, _today, ShowAllApps);
        Notify(nameof(Kind)); Notify(nameof(CanGoForward));

        var data = await Task.Run(() =>
        {
            var (from, to) = (_clock.LocalMidnightUtc(period.Start), _clock.LocalMidnightUtc(period.End));
            var hours = _store.GetHours(key, from, to);
            var groups = AppNames.Group(_store.GetApps(key, period.Start, period.End));
            var shown = all ? groups : groups.Take(ProgramsShownAtFirst).ToList();
            var top = groups.Count > 0 ? groups[0].Traffic.Total : 0;
            return (
                Total: Sum(hours),
                Bars: period.ToBars(hours, _clock),
                Networks: _store.GetNetworkTotals(from, to),
                Apps: shown.Select(g =>
                {
                    var app = _catalog.Find(g.Key, g.Ids);
                    return Row(g.Key, app.Name, g.Traffic, top, app.Icon, false);
                }).ToList(),
                AppCount: groups.Count,
                Limit: key is null ? null : _store.GetMonthlyLimit(key),
                First: _store.GetFirstHourUtc(),
                Connected: _source.GetNetworks().Where(n => n.Connected).Select(n => n.Network.Key).ToList());
        });
        if (id != _refresh) return; // the reader has moved on

        _connected = data.Connected;
        var choices = new List<NetworkChoice> { new(null, "All networks") };
        choices.AddRange(data.Networks.Select(n => new NetworkChoice(n.Network.Key, n.Network.Name)).OrderBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase));
        if (!choices.SequenceEqual(Choices)) Choices = choices;
        Notify(nameof(SelectedChoice)); Notify(nameof(CanSetLimit));

        _stored = data.Total;
        Limit = data.Limit;
        // An odometer never runs backwards over a rounding difference, but a figure that was plainly too high is put right.
        ShowTotal(allowDrop: _newView || TotalGB - LiveTotal().Total / (double)ByteText.GB > 0.005);
        _newView = false;
        Bars = data.Bars;

        var name = SelectedChoice?.Name;
        var when = period.Describe(today);
        Caption = key is null ? $"used {Preposition(period, today)}{when} on all networks" : $"used {Preposition(period, today)}{when} on {name}";
        Heading = period.Kind switch { PeriodKind.Day => "By hour", PeriodKind.Year => "By month", _ => "By day" };

        var busiest = data.Networks.Count > 0 ? data.Networks[0].Traffic.Total : 0;
        NetworkRows = data.Networks.Where(n => n.Traffic.Total > 0 || n.Network.Key == key)
            .Select(n => Row(n.Network.Key, n.Network.Name, n.Traffic, busiest, null, n.Network.Key == key)).ToList();
        AppRows = data.Apps;
        ProgramsNote = data.AppCount > 0 ? null : _source.ProgramsNote;
        MoreAppsText = data.AppCount <= ProgramsShownAtFirst ? null : all ? $"Show fewer {_source.ProgramWord}" : $"Show all {data.AppCount} {_source.ProgramWord}";
        EmptyText = data.Total.Total > 0 ? null : !_imported ? "Reading this device's usage records. The first time takes a few seconds." : key is null ? $"No usage recorded {when}." : $"{name} wasn't used {when}.";
        HistoryNote = data.First is { } first && _clock.LocalMidnightUtc(period.Start) < first && period.End > DateOnly.FromDateTime(_clock.ToLocal(first))
            ? $"Records start on {_clock.ToLocal(first):d MMMM yyyy}." : null;
    }

    internal async Task SampleSpeedAsync()
    {
        if (_sampling) return;
        _sampling = true;
        try
        {
            var counters = await Task.Run(_source.ReadCounters);
            var (down, up, delta) = _meter.Sample(counters, _elapsed.Elapsed);
            _sinceSync += delta;
            _samples.Add((down, up));
            if (_samples.Count > SpeedSamples) _samples.RemoveAt(0);
            Samples = _samples.ToArray();
            (DownSpeed, UpSpeed) = (ByteText.Speed(down), ByteText.Speed(up));
            if (!_newView) ShowTotal(allowDrop: false); // otherwise the stored figure still belongs to the old view
            // The drums run ahead of the bars and lists until the next sync. Don't let the gap become plain to see.
            if (_sinceSync.Total > Math.Max(CatchUpBytes, _stored.Total / 50) && _elapsed.Elapsed - _lastSync > CatchUpAfter) _ = SyncAsync();
        }
        catch (Exception)
        {
            _meter.Reset(); // the network changed under the reading; the next tick starts clean
        }
        finally { _sampling = false; }
    }

    /// <summary>Shows recorded usage plus what the adapters have counted since the last sync.</summary>
    private Traffic LiveTotal()
    {
        // With two connections at once there is no telling which one the live bytes used, except in the total for all.
        if (Period.Contains(_today) && (SelectedKey is null || _connected is [var only] && only == SelectedKey)) return _stored + _sinceSync;
        return _stored;
    }

    private void ShowTotal(bool allowDrop)
    {
        var total = LiveTotal();
        var gb = total.Total / (double)ByteText.GB;
        TotalGB = allowDrop ? gb : Math.Max(TotalGB, gb);
        DownloadText = ByteText.Size(total.Received);
        UploadText = ByteText.Size(total.Sent);
        ShowLimitFor(total.Total);
    }

    private void ShowLimitFor(long used)
    {
        LimitButtonText = Limit is null ? "Set monthly limit" : "Change limit";
        ShowLimit = Limit is not null && Period.Kind == PeriodKind.Month;
        if (Limit is not { } limit) { LimitLevel = 0; return; }
        var share = Math.Min(1, used / (double)limit);
        LimitUsed = share;
        LimitLevel = used >= limit ? 2 : used >= limit * 0.8 ? 1 : 0;
        LimitText = LimitLevel == 2 ? $"Over the {ByteText.Size(limit)} limit by {ByteText.Size(used - limit)}"
            : LimitLevel == 1 ? $"Close to the limit: {ByteText.Size(limit - used)} of {ByteText.Size(limit)} left"
            : $"{ByteText.Size(limit - used)} left of {ByteText.Size(limit)}";
    }

    private static string Preposition(Period period, DateOnly today) =>
        period.Contains(today) || period.Kind == PeriodKind.Day && period.Start == today.AddDays(-1) ? ""
        : period.Kind switch { PeriodKind.Day => "on ", PeriodKind.Week => "from ", _ => "in " };

    private static UsageRow Row(string key, string name, Traffic t, long top, object? icon, bool selected)
    {
        var share = top > 0 ? (double)t.Total / top : 0;
        return new(key, name, $"{ByteText.Size(t.Received)} download, {ByteText.Size(t.Sent)} upload", ByteText.Size(t.Total),
            share, icon, selected);
    }

    private static Traffic Sum(IEnumerable<HourUsage> hours) => hours.Aggregate(default(Traffic), (sum, h) => sum + h.Traffic);

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Notify(name);
    }

    private void Notify(string? name) => PropertyChanged?.Invoke(this, new(name));
}
