using System.ComponentModel;
using System.Globalization;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace NetOdometer.Core;

/// <summary>How one operating system puts a new version in place.</summary>
public interface IUpdateInstaller
{
    /// <summary>The end of the name of this system's file in a release, such as "-android.apk".</summary>
    string FileEnding { get; }
    /// <summary>Where to download to.</summary>
    string DownloadFolder { get; }
    /// <summary>False if the button should open the download page instead.</summary>
    bool CanInstall { get; }
    void OpenPage(Uri page);
    /// <summary>
    /// Installs a file whose fingerprint has been checked. The app normally ends during this. Returns false if the
    /// user decided against it, and throws if it went wrong.
    /// </summary>
    Task<bool> InstallAsync(string file);
}

/// <summary>How far an update has got.</summary>
public enum UpdateStage { None, Offered, Downloading, Installing, Failed }

/// <summary>
/// Looks for a newer release about once a day, and downloads and installs it when the user asks.
/// This is the only part of NetOdometer that uses the internet.
/// </summary>
public sealed class Updates : INotifyPropertyChanged
{
    public static readonly Uri ReleasesPage = new("https://github.com/N-Teddy/NetOdometer/releases/latest");
    private const string DownloadsStart = "https://github.com/N-Teddy/NetOdometer/releases/download/";
    private static readonly Uri OfficialFeed = new("https://api.github.com/repos/N-Teddy/NetOdometer/releases/latest");
    private static readonly TimeSpan Every = TimeSpan.FromDays(1);
    private const string SwitchSetting = "update-check", CheckedSetting = "update-checked", FoundSetting = "update-found";

    private sealed record Release(Version Version, Uri File, long Size, string Sha256);

    private readonly UsageStore _store;
    private readonly TimeProvider _clock;
    private readonly IUpdateInstaller _installer;
    private readonly Uri _feed;
    private readonly HttpClient _http;
    private readonly UiTimer _timer;
    private Release? _release;
    private bool _checking;
    private (string Key, string? Detail) _failure;

    /// <param name="feed">Where to look instead of GitHub, for trying the update itself.</param>
    public Updates(UsageStore store, TimeProvider clock, IUpdateInstaller installer, Uri? feed = null, Version? current = null, HttpMessageHandler? handler = null)
    {
        (_store, _clock, _installer, _feed) = (store, clock, installer, feed ?? OfficialFeed);
        Current = ThreeParts(current ?? typeof(Updates).Assembly.GetName().Version!);
        _http = handler is null ? new() : new(handler);
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("NetOdometer", Current.ToString()));
        _timer = new(TimeSpan.FromHours(1), SynchronizationContext.Current, () => _ = CheckAsync());
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Version Current { get; }
    /// <summary>Null when there is nothing to offer.</summary>
    public string? Title { get; private set => Set(ref field, value); }
    public string? Text { get; private set => Set(ref field, value); }
    public string ButtonText => Words.Get(!_installer.CanInstall ? "upd.page" : Stage == UpdateStage.Failed ? "upd.retry" : "upd.button");
    public bool IsBusy { get; private set => Set(ref field, value); }
    public UpdateStage Stage { get; private set { Set(ref field, value); PropertyChanged?.Invoke(this, new(nameof(ButtonText))); } }
    /// <summary>How much of the download has arrived, from 0 to 100.</summary>
    public int Percent { get; private set => Set(ref field, value); }
    /// <summary>The version on offer, or null.</summary>
    public Version? Offered => _release?.Version;

    public bool IsEnabled
    {
        get => _store.GetSetting(SwitchSetting) != "off";
        set
        {
            _store.SetSetting(SwitchSetting, value ? "on" : "off");
            if (value) _ = CheckAsync();
            else if (!IsBusy) { _release = null; Stage = UpdateStage.None; Say(); }
        }
    }

    /// <summary>Checks now if a check is due, and keeps doing so while the app runs.</summary>
    public Task StartAsync()
    {
        _timer.Start();
        return CheckAsync();
    }

    public async Task CheckAsync()
    {
        if (_checking || IsBusy || _release is not null || !IsEnabled || !IsDue()) return;
        _checking = true;
        try
        {
            var release = await Task.Run(FindAsync);
            _store.SetSetting(CheckedSetting, _clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
            _store.SetSetting(FoundSetting, release?.Version.ToString() ?? "");
            if (release is null || !IsEnabled) return;
            _release = release;
            Offer();
        }
        // Being offline is normal, so say nothing and try again later.
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or JsonException or FormatException or KeyNotFoundException or InvalidOperationException) { }
        finally { _checking = false; }
    }

    /// <summary>The button.</summary>
    public async Task InstallAsync()
    {
        if (IsBusy || _release is not { } release) return;
        if (!_installer.CanInstall) { _installer.OpenPage(ReleasesPage); return; }
        IsBusy = true;
        try
        {
            string file;
            try
            {
                var progress = new Progress<int>(percent => { if (Stage == UpdateStage.Downloading) { Percent = percent; Say(); } });
                (Percent, Stage) = (-1, UpdateStage.Downloading);
                Say();
                file = await Task.Run(() => DownloadAsync(release, progress));
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
            {
                Fail("upd.failed", e.Message.Trim());
                return;
            }
            catch (InvalidDataException)
            {
                Fail("upd.mismatch", null);
                return;
            }
            Stage = UpdateStage.Installing;
            Say();
            if (!await _installer.InstallAsync(file)) Offer();
        }
        catch (Exception e)
        {
            Fail("upd.notInstalled", e.Message.Trim());
        }
        finally { IsBusy = false; }
    }

    /// <summary>Says the same thing again after the language changed.</summary>
    public void Relabel()
    {
        Say();
        PropertyChanged?.Invoke(this, new(nameof(ButtonText)));
    }

    private void Offer()
    {
        Stage = UpdateStage.Offered;
        Say();
    }

    private void Fail(string key, string? detail)
    {
        _failure = (key, detail);
        Stage = UpdateStage.Failed;
        Say();
    }

    private void Say()
    {
        if (_release is not { } release || Stage == UpdateStage.None) { (Title, Text) = (null, null); return; }
        var size = ByteText.Size(release.Size);
        Title = Words.Format("upd.title", release.Version);
        Text = Stage switch
        {
            UpdateStage.Downloading => Percent < 0 ? Words.Format("upd.start", size) : Words.Format("upd.busy", Words.Percent(Percent), size),
            UpdateStage.Installing => Words.Get("upd.installing"),
            UpdateStage.Failed => Words.Format(_failure.Key, _failure.Detail),
            _ => _installer.CanInstall ? Words.Format("upd.text", Current, size) : Words.Format("upd.textPage", Current),
        };
    }

    private bool IsDue()
    {
        if (_feed != OfficialFeed) return true; // someone is trying an update
        // A version found earlier is offered again after a restart, without waiting a day.
        if (Version.TryParse(_store.GetSetting(FoundSetting), out var found) && found > Current) return true;
        if (!long.TryParse(_store.GetSetting(CheckedSetting), CultureInfo.InvariantCulture, out var seconds)) return true;
        var passed = _clock.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(seconds);
        return passed >= Every || passed < TimeSpan.Zero; // or the clock was set back
    }

    private async Task<Release?> FindAsync()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var response = await _http.GetAsync(_feed, stop.Token);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // nothing released yet
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(stop.Token));
        var version = ThreeParts(Version.Parse(json.RootElement.GetProperty("tag_name").GetString()!.TrimStart('v')));
        if (version <= Current) return null;
        foreach (var asset in json.RootElement.GetProperty("assets").EnumerateArray())
        {
            if (!asset.GetProperty("name").GetString()!.EndsWith(_installer.FileEnding, StringComparison.Ordinal)) continue;
            var file = asset.GetProperty("browser_download_url").GetString()!;
            // Without a fingerprint there is nothing to check the download against.
            if (asset.GetProperty("digest").GetString() is not { } digest || !digest.StartsWith("sha256:", StringComparison.Ordinal)) return null;
            if (_feed == OfficialFeed && !file.StartsWith(DownloadsStart, StringComparison.Ordinal)) return null;
            return new(version, new(file), asset.GetProperty("size").GetInt64(), digest[7..]);
        }
        return null; // this system's file isn't there, or not yet
    }

    private async Task<string> DownloadAsync(Release release, IProgress<int> progress)
    {
        Directory.CreateDirectory(_installer.DownloadFolder);
        var file = Path.Combine(_installer.DownloadFolder, "NetOdometer-update" + Path.GetExtension(_installer.FileEnding));
        using var response = await _http.GetAsync(release.File, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var from = await response.Content.ReadAsStreamAsync())
        await using (var to = File.Create(file))
        {
            var buffer = new byte[128 * 1024];
            var (done, shown) = (0L, 0);
            while (true)
            {
                using var stalled = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                var read = await from.ReadAsync(buffer, stalled.Token);
                if (read == 0) break;
                if ((done += read) > release.Size) break;
                hash.AppendData(buffer, 0, read);
                await to.WriteAsync(buffer.AsMemory(0, read));
                var percent = (int)(done * 100 / release.Size);
                if (percent != shown) progress.Report(shown = percent);
            }
            if (done < release.Size) throw new IOException("The connection was cut off.");
        }
        if (Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase)) return file;
        File.Delete(file);
        throw new InvalidDataException();
    }

    private static Version ThreeParts(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    private void Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new(name));
    }
}
