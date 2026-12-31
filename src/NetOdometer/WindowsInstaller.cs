using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using NetOdometer.Core;

namespace NetOdometer;

/// <summary>Puts a new version over this one and starts it.</summary>
internal sealed class WindowsInstaller(Action quit) : IUpdateInstaller
{
    private static readonly string Folder = AppContext.BaseDirectory;
    // Beside the app, so the files only have to be renamed into place and nothing large lands on another drive.
    private static readonly string Work = Path.Combine(Folder, "update-files");

    public string FileEnding => "-windows-x64.zip";
    public string DownloadFolder => Work;
    public bool CanInstall => true;
    public void OpenPage(Uri page) => Process.Start(new ProcessStartInfo(page.ToString()) { UseShellExecute = true });

    public async Task<bool> InstallAsync(string file)
    {
        await Task.Run(() =>
        {
            var unpacked = Path.Combine(Work, "unpacked");
            if (Directory.Exists(unpacked)) Directory.Delete(unpacked, true);
            ZipFile.ExtractToDirectory(file, unpacked);
            var app = Path.Combine(unpacked, "NetOdometer");
            if (!File.Exists(Path.Combine(app, "NetOdometer.exe"))) throw new InvalidDataException("The app is missing from the download.");
            AppFiles.Replace(app, Folder);
        });
        AppFiles.StartNew(Path.Combine(Folder, "NetOdometer.exe"));
        quit();
        return true;
    }

    /// <summary>Clears away the previous version after an update.</summary>
    public static void CleanUp()
    {
        AppFiles.CleanUp(Folder);
        try { if (Directory.Exists(Work)) Directory.Delete(Work, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
