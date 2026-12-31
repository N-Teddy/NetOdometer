using Microsoft.Data.Sqlite;

namespace NetOdometer.Core;

/// <summary>Keeps usage history in a local SQLite file, for longer than Windows does.</summary>
public sealed class UsageStore : IDisposable
{
    private readonly SqliteConnection _db;
    private readonly Lock _gate = new();

    public UsageStore(string path)
    {
        if (path != ":memory:") Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        _db.Open();
        Execute("PRAGMA journal_mode=WAL");
        Execute("""
            CREATE TABLE IF NOT EXISTS network(key TEXT PRIMARY KEY, name TEXT NOT NULL, kind INTEGER NOT NULL,
                synced_utc INTEGER, monthly_limit INTEGER);
            CREATE TABLE IF NOT EXISTS hour_usage(network TEXT NOT NULL, hour_utc INTEGER NOT NULL,
                rx INTEGER NOT NULL, tx INTEGER NOT NULL, PRIMARY KEY(network, hour_utc)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS app_usage(network TEXT NOT NULL, day INTEGER NOT NULL, app TEXT NOT NULL,
                rx INTEGER NOT NULL, tx INTEGER NOT NULL, PRIMARY KEY(network, day, app)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS setting(name TEXT PRIMARY KEY, value TEXT NOT NULL);
            """);
    }

    public void SaveNetwork(Network n) => Execute(
        "INSERT INTO network(key,name,kind) VALUES($k,$n,$t) ON CONFLICT(key) DO UPDATE SET name=$n, kind=$t",
        ("$k", n.Key), ("$n", n.Name), ("$t", (int)n.Kind));

    public DateTime? GetSyncedUtc(string network) =>
        Query("SELECT synced_utc FROM network WHERE key=$k AND synced_utc IS NOT NULL", r => FromUnix(r.GetInt64(0)), ("$k", network))
            .Select(d => (DateTime?)d).FirstOrDefault();

    /// <summary>Makes the next sync read as far back as the source goes. Nothing recorded is lost.</summary>
    public void ForgetSyncTimes() => Execute("UPDATE network SET synced_utc=NULL");

    /// <summary>
    /// Saves one sync of a network in a single transaction. A past hour or day can only gain traffic, so the
    /// larger figure wins: this makes repeats harmless and keeps history after Windows prunes its own copy.
    /// </summary>
    public void SaveSync(string network, IEnumerable<HourUsage> hours, IEnumerable<(DateOnly Day, AppUsage Usage)> apps, DateTime syncedUtc)
    {
        lock (_gate)
        {
            using var tx = _db.BeginTransaction();
            foreach (var h in hours)
                Execute("""
                    INSERT INTO hour_usage VALUES($k,$h,$r,$s)
                    ON CONFLICT DO UPDATE SET rx=max(rx,excluded.rx), tx=max(tx,excluded.tx)
                    """, ("$k", network), ("$h", ToUnix(h.HourUtc)), ("$r", h.Traffic.Received), ("$s", h.Traffic.Sent));
            foreach (var (day, a) in apps)
                Execute("""
                    INSERT INTO app_usage VALUES($k,$d,$a,$r,$s)
                    ON CONFLICT DO UPDATE SET rx=max(rx,excluded.rx), tx=max(tx,excluded.tx)
                    """, ("$k", network), ("$d", day.DayNumber), ("$a", a.AppId), ("$r", a.Traffic.Received), ("$s", a.Traffic.Sent));
            Execute("UPDATE network SET synced_utc=$t WHERE key=$k", ("$k", network), ("$t", ToUnix(syncedUtc)));
            tx.Commit();
        }
    }

    /// <summary>
    /// Adds newly counted traffic to an hour, and remembers the counters it came from in the same transaction,
    /// so a crash can neither lose traffic nor count it twice.
    /// </summary>
    public void AddTraffic(IEnumerable<(string Network, Traffic Traffic)> added, DateTime hourUtc, string stateName, string state)
    {
        lock (_gate)
        {
            using var tx = _db.BeginTransaction();
            foreach (var (network, t) in added)
                Execute("""
                    INSERT INTO hour_usage VALUES($k,$h,$r,$s)
                    ON CONFLICT DO UPDATE SET rx=rx+excluded.rx, tx=tx+excluded.tx
                    """, ("$k", network), ("$h", ToUnix(hourUtc)), ("$r", t.Received), ("$s", t.Sent));
            SetSetting(stateName, state);
            tx.Commit();
        }
    }

    /// <summary>Hourly traffic, for one network or (null) all of them added together.</summary>
    public IReadOnlyList<HourUsage> GetHours(string? network, DateTime fromUtc, DateTime toUtc) => Query("""
        SELECT hour_utc, sum(rx), sum(tx) FROM hour_usage
        WHERE hour_utc >= $f AND hour_utc < $t AND ($k IS NULL OR network = $k)
        GROUP BY hour_utc ORDER BY hour_utc
        """, r => new HourUsage(FromUnix(r.GetInt64(0)), new(r.GetInt64(1), r.GetInt64(2))),
        ("$k", network), ("$f", ToUnix(fromUtc)), ("$t", ToUnix(toUtc)));

    /// <summary>Every known network with its traffic in the period, busiest first.</summary>
    public IReadOnlyList<NetworkUsageTotal> GetNetworkTotals(DateTime fromUtc, DateTime toUtc) => Query("""
        SELECT n.key, n.name, n.kind, coalesce(sum(h.rx),0), coalesce(sum(h.tx),0)
        FROM network n LEFT JOIN hour_usage h ON h.network = n.key AND h.hour_utc >= $f AND h.hour_utc < $t
        GROUP BY n.key ORDER BY coalesce(sum(h.rx),0) + coalesce(sum(h.tx),0) DESC, n.name
        """, r => new NetworkUsageTotal(new(r.GetString(0), r.GetString(1), (NetworkKind)r.GetInt32(2)), new(r.GetInt64(3), r.GetInt64(4))),
        ("$f", ToUnix(fromUtc)), ("$t", ToUnix(toUtc)));

    /// <summary>Per-program traffic for local days in [from, to).</summary>
    public IReadOnlyList<AppUsage> GetApps(string? network, DateOnly from, DateOnly to) => Query("""
        SELECT app, sum(rx), sum(tx) FROM app_usage
        WHERE day >= $f AND day < $t AND ($k IS NULL OR network = $k) GROUP BY app
        """, r => new AppUsage(r.GetString(0), new(r.GetInt64(1), r.GetInt64(2))),
        ("$k", network), ("$f", from.DayNumber), ("$t", to.DayNumber));

    public DateTime? GetFirstHourUtc() =>
        Query("SELECT hour_utc FROM hour_usage ORDER BY hour_utc LIMIT 1", r => (DateTime?)FromUnix(r.GetInt64(0))).FirstOrDefault();

    public long? GetMonthlyLimit(string network) =>
        Query("SELECT monthly_limit FROM network WHERE key=$k AND monthly_limit IS NOT NULL", r => (long?)r.GetInt64(0), ("$k", network)).FirstOrDefault();

    public void SetMonthlyLimit(string network, long? bytes) =>
        Execute("UPDATE network SET monthly_limit=$v WHERE key=$k", ("$k", network), ("$v", bytes));

    public string? GetSetting(string name) => Query("SELECT value FROM setting WHERE name=$n", r => r.GetString(0), ("$n", name)).FirstOrDefault();

    public void SetSetting(string name, string value) =>
        Execute("INSERT INTO setting VALUES($n,$v) ON CONFLICT DO UPDATE SET value=$v", ("$n", name), ("$v", value));

    public void Dispose() => _db.Dispose();

    private static long ToUnix(DateTime utc) => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeSeconds();
    private static DateTime FromUnix(long s) => DateTimeOffset.FromUnixTimeSeconds(s).UtcDateTime;

    private void Execute(string sql, params (string, object?)[] args)
    {
        lock (_gate) { using var c = Command(sql, args); c.ExecuteNonQuery(); }
    }

    private List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params (string, object?)[] args)
    {
        lock (_gate)
        {
            using var c = Command(sql, args);
            using var r = c.ExecuteReader();
            var list = new List<T>();
            while (r.Read()) list.Add(map(r));
            return list;
        }
    }

    private SqliteCommand Command(string sql, (string, object?)[] args)
    {
        var c = _db.CreateCommand();
        c.CommandText = sql;
        foreach (var (n, v) in args) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return c;
    }
}
