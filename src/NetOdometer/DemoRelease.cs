using System.IO;
using System.Net;
using System.Net.Http;
using NetOdometer.Core;

namespace NetOdometer;

/// <summary>
/// A newer version that doesn't exist, for seeing the offer in demo mode: NetOdometer.exe --demo --update.
/// Its download stops at 42% and is never installed.
/// </summary>
internal sealed class DemoRelease : HttpMessageHandler, IUpdateInstaller
{
    private const long Size = 640_000;
    private static readonly Uri Feed = new("http://demo.invalid/feed");

    public static Updates Offer(UsageStore store)
    {
        var release = new DemoRelease();
        return new(store, TimeProvider.System, release, Feed, handler: release);
    }

    public string FileEnding => "-demo.zip";
    public string DownloadFolder => Path.Combine(Path.GetTempPath(), "NetOdometer-demo");
    public bool CanInstall => true;
    public void OpenPage(Uri page) { }
    public Task<bool> InstallAsync(string file) => Task.FromResult(false);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
    {
        var next = typeof(Updates).Assembly.GetName().Version!;
        HttpContent content = request.RequestUri == Feed
            ? new StringContent($$"""{"tag_name":"v{{next.Major}}.{{next.Minor + 1}}.0","assets":[{"name":"NetOdometer-demo.zip","browser_download_url":"http://demo.invalid/file","digest":"sha256:00","size":{{Size}}}]}""")
            : new StreamContent(new Stalling());
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }

    /// <summary>Gives the first 42% of the file and then waits for ever.</summary>
    private sealed class Stalling : Stream
    {
        private long _left = Size * 42 / 100;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken stop = default)
        {
            if (_left == 0) await Task.Delay(Timeout.Infinite, stop);
            await Task.Delay(40, stop); // a little at a time, so the bar is seen to move
            var count = (int)Math.Min(Math.Min(buffer.Length, _left), Size / 50);
            buffer.Span[..count].Clear();
            _left -= count;
            return count;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
