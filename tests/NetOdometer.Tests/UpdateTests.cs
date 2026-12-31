using System.Net;
using System.Security.Cryptography;
using System.Text;
using NetOdometer.Core;
using Xunit;

namespace NetOdometer.Tests;

public sealed class UpdateTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("netodometer-test").FullName;
    private readonly UsageStore _store = new(":memory:");
    private readonly Clock _clock = new();
    private readonly Server _server = new();
    private readonly Installer _installer;

    public UpdateTests() => _installer = new() { DownloadFolder = _folder };

    public void Dispose()
    {
        _store.Dispose();
        Directory.Delete(_folder, true); // the folder this test made
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Server : HttpMessageHandler
    {
        public string Tag = "v1.2.0", File = "NetOdometer-1.2.0-test.zip", Url = "https://github.com/N-Teddy/NetOdometer/releases/download/v1.2.0/file.zip";
        public byte[] Published = Encoding.UTF8.GetBytes("the new version"), Sent = Encoding.UTF8.GetBytes("the new version");
        public int Checks, Downloads;
        public bool Offline;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            if (Offline) throw new HttpRequestException("offline");
            if (request.RequestUri!.Host != "api.github.com")
            {
                Downloads++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Sent) });
            }
            Checks++;
            var json = $$"""{"tag_name":"{{Tag}}","assets":[{"name":"other.txt","digest":null,"size":1,"browser_download_url":"x"},{"name":"{{File}}","size":{{Published.Length}},"digest":"sha256:{{Convert.ToHexStringLower(SHA256.HashData(Published))}}","browser_download_url":"{{Url}}"}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }

    private sealed class Installer : IUpdateInstaller
    {
        public string FileEnding => "-test.zip";
        public required string DownloadFolder { get; init; }
        public bool CanInstall { get; set; } = true;
        public Uri? Page;
        public string? Installed;
        public Func<bool> Result = () => true;
        public void OpenPage(Uri page) => Page = page;
        public Task<bool> InstallAsync(string file) { Installed = File.ReadAllText(file); return Task.FromResult(Result()); }
    }

    private Updates Make(string current = "1.1.0") => new(_store, _clock, _installer, null, new(current), _server);

    [Fact]
    public async Task A_newer_release_is_offered_and_installed()
    {
        var updates = Make();
        await updates.CheckAsync();
        Assert.Equal("Version 1.2.0 is available", updates.Title);
        Assert.Equal(0, _server.Downloads); // never without being asked
        await updates.InstallAsync();
        Assert.Equal("the new version", _installer.Installed);
        Assert.False(updates.IsBusy);
    }

    [Theory]
    [InlineData("v1.1.0", "1.1.0")]
    [InlineData("v1.0.9", "1.1.0")]
    [InlineData("v1.9.0", "1.10.0")]
    public async Task The_same_or_an_older_release_is_not_offered(string tag, string current)
    {
        _server.Tag = tag;
        var updates = Make(current);
        await updates.CheckAsync();
        Assert.Null(updates.Title);
    }

    [Fact]
    public async Task A_changed_download_is_never_installed()
    {
        _server.Sent = Encoding.UTF8.GetBytes("a bad version!!");
        var updates = Make();
        await updates.CheckAsync();
        await updates.InstallAsync();
        Assert.Null(_installer.Installed);
        Assert.Contains("doesn't match", updates.Text);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public async Task A_cut_off_download_is_reported_and_can_be_tried_again()
    {
        _server.Sent = _server.Published[..5];
        var updates = Make();
        await updates.CheckAsync();
        await updates.InstallAsync();
        Assert.Contains("didn't finish", updates.Text);
        _server.Sent = _server.Published;
        await updates.InstallAsync();
        Assert.Equal("the new version", _installer.Installed);
    }

    [Fact]
    public async Task Files_from_elsewhere_are_ignored()
    {
        _server.Url = "https://example.com/file.zip";
        var updates = Make();
        await updates.CheckAsync();
        Assert.Null(updates.Title);
    }

    [Fact]
    public async Task It_checks_once_a_day_and_not_when_switched_off()
    {
        _server.Tag = "v1.1.0";
        await Make().CheckAsync();
        await Make().CheckAsync();
        Assert.Equal(1, _server.Checks);
        _clock.Now += TimeSpan.FromHours(25);
        await Make().CheckAsync();
        Assert.Equal(2, _server.Checks);
        _clock.Now += TimeSpan.FromHours(25);
        var updates = Make();
        updates.IsEnabled = false;
        await updates.CheckAsync();
        Assert.Equal(2, _server.Checks);
    }

    [Fact]
    public async Task A_found_release_is_offered_again_after_a_restart()
    {
        await Make().CheckAsync();
        var again = Make();
        await again.CheckAsync();
        Assert.NotNull(again.Title);
        var updated = Make("1.2.0");
        await updated.CheckAsync();
        Assert.Equal(2, _server.Checks);
        Assert.Null(updated.Title);
    }

    [Fact]
    public async Task Being_offline_is_quiet_and_does_not_count_as_a_check()
    {
        _server.Offline = true;
        var updates = Make();
        await updates.CheckAsync();
        Assert.Null(updates.Title);
        _server.Offline = false;
        await updates.CheckAsync();
        Assert.NotNull(updates.Title);
    }

    [Fact]
    public async Task Declining_or_failing_to_install_leaves_the_offer()
    {
        var updates = Make();
        await updates.CheckAsync();
        _installer.Result = () => false;
        await updates.InstallAsync();
        Assert.StartsWith("You have 1.1.0", updates.Text);
        _installer.Result = () => throw new InvalidOperationException("not allowed");
        await updates.InstallAsync();
        Assert.Contains("nothing has changed", updates.Text);
        Assert.False(updates.IsBusy);
    }

    [Fact]
    public async Task Where_it_cannot_install_the_button_opens_the_page()
    {
        _installer.CanInstall = false;
        var updates = Make();
        await updates.CheckAsync();
        await updates.InstallAsync();
        Assert.Equal(Updates.ReleasesPage, _installer.Page);
        Assert.Equal(0, _server.Downloads);
    }

    [Fact]
    public void Replacing_the_app_keeps_other_files_and_cleans_up_later()
    {
        var (from, to) = (Path.Combine(_folder, "new"), Path.Combine(_folder, "app"));
        Write(from, "app.exe", "2"); Write(from, "sub/lib.dll", "2"); Write(from, "added.dll", "2");
        Write(to, "app.exe", "1"); Write(to, "sub/lib.dll", "1"); Write(to, "mine.txt", "mine");
        AppFiles.Replace(from, to);
        Assert.Equal(["2", "2", "2", "mine"], new[] { "app.exe", "sub/lib.dll", "added.dll", "mine.txt" }.Select(f => File.ReadAllText(Path.Combine(to, f))));
        AppFiles.CleanUp(to);
        Assert.Equal(4, Directory.GetFiles(to, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public void A_failed_replacement_puts_everything_back()
    {
        var (from, to) = (Path.Combine(_folder, "new"), Path.Combine(_folder, "app"));
        Write(from, "a.dll", "2"); Write(from, "b.dll", "2"); Write(from, "c.dll", "2");
        Write(to, "a.dll", "1"); Write(to, "c.dll", "1");
        Directory.CreateDirectory(Path.Combine(to, "b.dll")); // a file can't go where a folder is
        Assert.ThrowsAny<Exception>(() => AppFiles.Replace(from, to));
        Assert.Equal("1", File.ReadAllText(Path.Combine(to, "a.dll")));
        Assert.Equal("1", File.ReadAllText(Path.Combine(to, "c.dll")));
        Assert.Equal(3, Directory.GetFiles(from).Length);
    }

    private static void Write(string folder, string name, string text)
    {
        var file = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }
}
