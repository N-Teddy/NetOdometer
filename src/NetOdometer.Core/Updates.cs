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
    public string ButtonText => _installer.CanInstall ? "Update" : "Open download page";
    public bool IsBusy { get; private set => Set(ref field, value); }

    public bool IsEnabled
    {
        get => _store.GetSetting(SwitchSetting) != "off";
        set
        {
            _store.SetSetting(SwitchSetting, value ? "on" : "off");
            if (value) _ = CheckAsync();
            else if (!IsBusy) (_release, Title) = (null, null);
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
                var progress = new Progress<int>(percent => { if (IsBusy) Text = $"Downloading, {percent}% of {ByteText.Size(release.Size)}."; });
                Text = $"Downloading {ByteText.Size(release.Size)}.";
                file = await Task.Run(() => DownloadAsync(release, progress));
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
            {
                Text = $"The download didn't finish. Check your connection and try again. ({e.Message.Trim()})";
                return;
            }
            catch (InvalidDataException)
            {
                Text = "The download doesn't match the published file, so it was not installed. Try again later.";
                return;
            }
            Text = "Installing.";
            if (!await _installer.InstallAsync(file)) Offer();
        }
        catch (Exception e)
        {
            Text = $"The update couldn't be installed, so nothing has changed. ({e.Message.Trim()})";
        }
        finally { IsBusy = false; }
    }

    private void Offer()
    {
        Title = $"Version {_release!.Version} is available";
        Text = _installer.CanInstall ? $"You have {Current}. The download is {ByteText.Size(_release.Size)}, and your history stays." : $"You have {Current}. Replacing the app keeps your history.";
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
