using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace NetOdometer.Core;

/// <summary>An entry in the network picker. A null key means every network together.</summary>
public sealed record NetworkChoice(string? Key, string Name)
{
    public override string ToString() => Name;
}

/// <summary>A network or a program in a list. Shares are of the busiest row in the same list, from 0 to 1.</summary>
public sealed record UsageRow(string Key, string Name, string Detail, string Size, double Share, object? Icon, bool IsSelected)
{
    public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "?";
    public bool HasIcon => Icon is not null;
    public double DownShare { get; init; }
    public double UpShare { get; init; }
    /// <summary>The first row of the networks: all of them together.</summary>
    public bool IsAll { get; init; }
    public NetworkKind Kind { get; init; }
    public bool IsConnected { get; init; }
    /// <summary>Where the network's monthly limit stands now, such as "84% of 70 GB", or null.</summary>
    public string? LimitNote { get; init; }
    /// <summary>The same in fewer words, for a narrow screen.</summary>
    public string? LimitNoteShort { get; init; }
    /// <summary>0 = fine, 1 = close to the limit, 2 = over it.</summary>
    public int LimitLevel { get; init; }
    public bool HasLimitNote => LimitNote is not null;
    /// <summary>The name in fewer words where a language has them, for a narrow screen.</summary>
    public string ShortName => IsAll ? Words.Get("allNetsShort") : Name;
}

/// <summary>A level to measure the bars against: the daily allowance of a limit, or the average.</summary>
public sealed record ChartReference(double Bytes, string Text);

/// <summary>Everything the dashboard shows and does, shared by the apps on every platform.</summary>
public sealed class MainViewModel : INotifyPropertyChanged
{
    public const int SpeedSamples = 60;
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

    /// <summary>Names the device in a few lines, such as "this phone".</summary>
    public DeviceKind Device { get; set; }
    /// <summary>How many programs the list holds before "Show all".</summary>
    public int ProgramsShown { get; set; } = 6;

    public IReadOnlyList<NetworkChoice> Choices { get; private set => Set(ref field, value); } = [new(null, Words.Get("allNetsRow"))];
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
    /// <summary>The period by its date, for between the two arrows.</summary>
    public string Title => Period.Title();
    /// <summary>The way back to the present, or null when it is on screen.</summary>
    public string? BackText => Period.Contains(_today) ? null : Words.Format("backTo", Words.Get($"now.{Kind}"));
    /// <summary>The same in two words, for where room is short.</summary>
    public string? BackShort => Period.Contains(_today) ? null : Words.Capital(Words.Get($"now.{Kind}"));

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
    /// <summary>"All 12 apps", for a screen that lists the rest elsewhere. Null when the list already has them all.</summary>
    public string? AllAppsText { get; private set => Set(ref field, value); }
    public int AppCount { get; private set => Set(ref field, value); }
    /// <summary>The line under the facts in Settings.</summary>
    public string VersionText => _source is DemoUsageSource ? Words.Get("versionDemo") : Words.Format("versionLine", Edition.Version);

    public string ProgramsTitle => Words.Get(_source.ProgramWord + ".head");
    /// <summary>Shown in place of the programs list when there is nothing to list.</summary>
    public string? ProgramsNote { get; private set => Set(ref field, value); }
    public string? EmptyText { get; private set => Set(ref field, value); }
    public string? HistoryNote { get; private set => Set(ref field, value); }
    public ChartReference? Reference { get; private set => Set(ref field, value); }
    /// <summary>"on Home": the network the live speed belongs to, or null when nothing is connected.</summary>
    public string? ConnectedText { get; private set => Set(ref field, value); }

    public string DownSpeed { get; private set => Set(ref field, value); } = ByteText.Speed(0);
    public string UpSpeed { get; private set => Set(ref field, value); } = ByteText.Speed(0);
    public IReadOnlyList<(double Down, double Up)> Samples { get; private set => Set(ref field, value); } = [];
    public string? Problem { get; private set => Set(ref field, value); }

    public bool CanSetLimit => SelectedKey is not null;
    public string LimitButtonText { get; private set => Set(ref field, value); } = "";
    public long? Limit { get; private set; }
    /// <summary>True when the scale is shown: a network with a limit, in the month view.</summary>
    public bool ShowLimit { get; private set => Set(ref field, value); }
    /// <summary>Shown beside the button when there is no scale to show.</summary>
    public string? LimitHint { get; private set => Set(ref field, value); }
    public string LimitText { get; private set => Set(ref field, value); } = "";
    /// <summary>The strong start of <see cref="LimitText"/>, and the rest of it.</summary>
    public string LimitLead { get; private set => Set(ref field, value); } = "";
    public string LimitRest { get; private set => Set(ref field, value); } = "";
    /// <summary>The amounts under the scale: where the first warning comes, and the limit itself.</summary>
    public string LimitMark { get; private set => Set(ref field, value); } = "";
    public string LimitEnd { get; private set => Set(ref field, value); } = "";
    public string LimitSays { get; private set => Set(ref field, value); } = "";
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
        catch (Exception e) { Problem = Words.Format("problem.history", e.Message.Trim()); return; }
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
            Problem = Words.Format("problem.sync", e.Message.Trim());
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

    /// <summary>Back to the day, week, month or year that is running now.</summary>
    public void GoToNow() { if (!Period.Contains(_today)) Show(Period.Containing(Period.Kind, _today)); }

    /// <summary>Changes the language and says everything again in it.</summary>
    public Task ChooseLanguageAsync(string code)
    {
        Words.Choose(_store, code);
        return RelabelAsync();
    }

    /// <summary>Call after the language changed.</summary>
    public async Task RelabelAsync()
    {
        (DownSpeed, UpSpeed) = _samples.Count > 0 ? (ByteText.Speed(_samples[^1].Item1), ByteText.Speed(_samples[^1].Item2)) : (ByteText.Speed(0), ByteText.Speed(0));
        await RefreshAsync();
        Notify(null);
    }

    /// <summary>Small things to remember between runs, such as whether the walkthrough was seen.</summary>
    public bool Remembers(string name)
    {
        try { return _store.GetSetting(name) is not null; }
        catch (Exception) { return true; } // better not to ask again than to ask every time
    }

    public void Remember(string name)
    {
        try { _store.SetSetting(name, "yes"); }
        catch (Exception) { }
    }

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
        catch (Exception e) { Problem = Words.Format("problem.limit", e.Message.Trim()); }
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
        catch (Exception e) { Problem = Words.Format("problem.read", e.Message.Trim()); }
    }

    private async Task LoadViewAsync()
    {
        var id = ++_refresh;
        var (period, key, today, all, shownAtFirst) = (Period, SelectedKey, _today, ShowAllApps, ProgramsShown);
        Notify(nameof(Kind)); Notify(nameof(CanGoForward)); Notify(nameof(Title)); Notify(nameof(BackText)); Notify(nameof(BackShort));

        var data = await Task.Run(() =>
        {
            var (from, to) = (_clock.LocalMidnightUtc(period.Start), _clock.LocalMidnightUtc(period.End));
            var hours = _store.GetHours(key, from, to);
            var groups = AppNames.Group(_store.GetApps(key, period.Start, period.End));
            var shown = all ? groups : groups.Take(shownAtFirst).ToList();
            var top = groups.Count > 0 ? groups[0].Traffic.Total : 0;
            var networks = _store.GetNetworkTotals(from, to);
            // The list tells where each limit stands now, so it stays quiet while an earlier period is on screen.
            var month = Period.Containing(PeriodKind.Month, today);
            var thisMonth = !period.Contains(today) ? null
                : period == month ? networks : _store.GetNetworkTotals(_clock.LocalMidnightUtc(month.Start), _clock.LocalMidnightUtc(month.End));
            return (
                Total: Sum(hours),
                Bars: period.ToBars(hours, _clock),
                Networks: networks,
                All: networks.Aggregate(default(Traffic), (sum, n) => sum + n.Traffic),
                Limits: thisMonth?.Select(n => (n.Network.Key, Used: n.Traffic.Total, Limit: _store.GetMonthlyLimit(n.Network.Key)))
                    .Where(n => n.Limit is not null).ToDictionary(n => n.Key, n => (n.Used, Limit: n.Limit!.Value)) ?? [],
                Apps: shown.Select(g =>
                {
                    var app = _catalog.Find(g.Key, g.Ids);
                    return Row(g.Key, app.Name, g.Traffic, top, app.Icon, false);
                }).ToList(),
                AppCount: groups.Count,
                Limit: key is null ? null : _store.GetMonthlyLimit(key),
                First: _store.GetFirstHourUtc(),
                Connected: _source.GetNetworks().Where(n => n.Connected).Select(n => n.Network).ToList());
        });
        if (id != _refresh) return; // the reader has moved on

        _connected = data.Connected.Select(n => n.Key).ToList();
        ConnectedText = data.Connected.Count > 0 ? Words.Format("onNet", Words.Name(data.Connected[0])) : null;
        var choices = new List<NetworkChoice> { new(null, Words.Get("allNetsRow")) };
        choices.AddRange(data.Networks.Select(n => new NetworkChoice(n.Network.Key, Words.Name(n.Network))).OrderBy(n => n.Name, StringComparer.Create(Words.Culture, ignoreCase: true)));
        if (!choices.SequenceEqual(Choices)) Choices = choices;
        Notify(nameof(SelectedChoice)); Notify(nameof(CanSetLimit));

        _stored = data.Total;
        Limit = data.Limit;
        // An odometer never runs backwards over a rounding difference, but a figure that was plainly too high is put right.
        ShowTotal(allowDrop: _newView || TotalGB - LiveTotal().Total / (double)ByteText.GB > 0.005);
        _newView = false;
        Bars = data.Bars;
        Reference = ReferenceFor(period, data.Bars, data.Limit);

        var name = SelectedChoice?.Name;
        var when = period.Describe(today);
        Caption = Words.Format("caption", when, key is null ? Words.Get("allNets") : name);
        Heading = Words.Get(period.Kind switch { PeriodKind.Day => "byHour", PeriodKind.Year => "byMonth", _ => "byDay" });

        var busiest = data.Networks.Count > 0 ? data.Networks[0].Traffic.Total : 0;
        var rows = new List<UsageRow> { Row("", Words.Get("allNetsRow"), data.All, 0, null, key is null) with { IsAll = true } };
        rows.AddRange(data.Networks.Where(n => n.Traffic.Total > 0 || n.Network.Key == key || _connected.Contains(n.Network.Key)).Select(n =>
        {
            var row = Row(n.Network.Key, Words.Name(n.Network), n.Traffic, busiest, null, n.Network.Key == key) with { Kind = n.Network.Kind, IsConnected = _connected.Contains(n.Network.Key) };
            if (!data.Limits.TryGetValue(n.Network.Key, out var limit)) return row;
            var level = Level(limit.Used, limit.Limit);
            var amount = ByteText.Axis(limit.Limit);
            var note = Words.Format("pctOf", Words.Percent(limit.Used * 100.0 / limit.Limit), amount);
            return row with { LimitLevel = level, LimitNote = level == 2 ? Words.Format("overRow", amount) : note, LimitNoteShort = level == 2 ? Words.Format("overShort", amount) : note };
        }));
        NetworkRows = rows;
        AppRows = data.Apps;
        AppCount = data.AppCount;
        ProgramsNote = data.AppCount > 0 || _source.ProgramsNote is not { } why ? null : Words.Get(why);
        var word = _source.ProgramWord;
        MoreAppsText = data.AppCount <= shownAtFirst ? null : all ? Words.Get(word + ".fewer") : Words.Format(word + ".all", data.AppCount);
        AllAppsText = data.AppCount <= shownAtFirst ? null : Words.Format(word + ".tv", data.AppCount);
        EmptyText = data.Total.Total > 0 ? null : !_imported ? Words.Format("reading", Words.Device(Device)) : key is null ? Words.Format("noUsage", when) : Words.Format("notUsed", name, when);
        HistoryNote = data.First is { } first && _clock.LocalMidnightUtc(period.Start) < first && period.End > DateOnly.FromDateTime(_clock.ToLocal(first))
            ? Words.Format("recordsStart", Words.Format("date.long", _clock.ToLocal(first))) : null;
        Notify(nameof(ProgramsTitle));
    }

    /// <summary>One line to measure the bars against: the daily allowance if the network has a limit, or else the average.</summary>
    private static ChartReference? ReferenceFor(Period period, IReadOnlyList<Bar> bars, long? limit)
    {
        if (limit is { } bytes && period.Kind == PeriodKind.Month)
        {
            var perDay = bytes / (double)bars.Count;
            return new(perDay, Words.Format("perDay", ByteText.Size(perDay), ByteText.Axis(bytes)));
        }
        if (period.Kind == PeriodKind.Day) return null;
        var used = bars.Where(b => !b.IsFuture && b.Traffic.Total > 0).ToList();
        if (used.Count < 2) return null;
        var average = used.Sum(b => (double)b.Traffic.Total) / used.Count;
        return new(average, Words.Format(period.Kind == PeriodKind.Year ? "avgMonth" : "avgDay", ByteText.Size(average)));
    }

    private static int Level(long used, long limit) => used >= limit ? 2 : used >= limit * 0.8 ? 1 : 0;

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
        LimitButtonText = Words.Get(Limit is null ? "setLimit" : "changeLimit");
        ShowLimit = Limit is not null && Period.Kind == PeriodKind.Month;
        if (Limit is not { } limit)
        {
            (LimitLevel, LimitHint) = (0, SelectedKey is null ? null : Words.Get("warnHint"));
            return;
        }
        var amount = ByteText.Axis(limit);
        LimitHint = ShowLimit ? null : Words.Format("limitOther", amount);
        LimitUsed = Math.Min(1, used / (double)limit);
        LimitLevel = Level(used, limit);
        // A month that is over is judged, not warned about.
        var text = !Period.Contains(_today) ? LimitLevel == 2 ? Words.Format("wentOver", ByteText.Size(used - limit)) : Words.Format("stayed", ByteText.Size(limit - used), amount)
            : LimitLevel == 2 ? Words.Format("over", ByteText.Size(used - limit))
            : Words.Format(LimitLevel == 1 ? "close" : "left", ByteText.Size(limit - used), amount);
        (LimitLead, LimitRest) = Words.Lead(text);
        LimitText = Words.Plain(text);
        (LimitMark, LimitEnd) = (ByteText.Axis(limit * 0.8), amount);
        LimitSays = Words.Format("gaugeSays", Words.Percent(used * 100.0 / limit));
    }

    private static UsageRow Row(string key, string name, Traffic t, long top, object? icon, bool selected)
    {
        var share = top > 0 ? (double)t.Total / top : 0;
        return new(key, name, Words.Format("detail", ByteText.Size(t.Received), ByteText.Size(t.Sent)), ByteText.Size(t.Total), share, icon, selected)
        {
            DownShare = top > 0 ? (double)t.Received / top : 0,
            UpShare = top > 0 ? (double)t.Sent / top : 0,
        };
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
