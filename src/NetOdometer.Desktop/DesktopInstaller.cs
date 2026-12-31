using System.Formats.Tar;
using System.IO.Compression;
using NetOdometer.Core;

namespace NetOdometer.Desktop;

/// <summary>Replaces the program on Linux. On a Mac it opens the download page, because macOS distrusts unsigned apps that change themselves.</summary>
internal sealed class DesktopInstaller(Action quit) : IUpdateInstaller
{
    private static readonly string Processor = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();

    public string FileEnding => OperatingSystem.IsMacOS() ? $"-macos-{Processor}.zip" : $"-linux-{Processor}.tar.gz";
    public string DownloadFolder { get; } = Path.Combine(Path.GetTempPath(), "netodometer-" + Environment.UserName);
    public bool CanInstall => OperatingSystem.IsLinux();
    public void OpenPage(Uri page) => Shell.Run(OperatingSystem.IsMacOS() ? "open" : "xdg-open", page.ToString());

    public async Task<bool> InstallAsync(string file)
    {
        var program = Environment.ProcessPath!;
        await Task.Run(() =>
        {
            var next = program + ".new";
            using (var tar = new TarReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress)))
            {
                TarEntry? entry;
                do entry = tar.GetNextEntry() ?? throw new InvalidDataException("The program is missing from the download.");
                while (entry.Name != "netodometer/netodometer");
                entry.ExtractToFile(next, overwrite: true);
            }
            if (OperatingSystem.IsLinux()) File.SetUnixFileMode(next, File.GetUnixFileMode(program));
            File.Move(next, program, overwrite: true); // in one step, so there is always a whole program there
            File.Delete(file);
        });
        AppFiles.StartNew(program);
        quit();
        return true;
    }
}
