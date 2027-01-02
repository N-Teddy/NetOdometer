using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using NetOdometer.Core;

namespace NetOdometer;

/// <summary>
/// Puts a new version over this one and starts it. A copy that was installed leaves that to the new version's setup,
/// so that Windows' list of apps stays right. An unzipped copy replaces its own files.
/// </summary>
internal sealed class WindowsInstaller(Action quit) : IUpdateInstaller
{
    private static readonly string Folder = AppContext.BaseDirectory, Program = Path.GetFileName(Environment.ProcessPath!);
    private static readonly bool IsInstalled = File.Exists(Path.Combine(Folder, "unins000.exe"));
    // Beside the app, so the files only have to be renamed into place and nothing large lands on another drive.
    private static readonly string Work = Path.Combine(Folder, "update-files");

    /// <summary>The language picked in the setup, which writes it down here. Null in an unzipped copy.</summary>
    public static string? Language
    {
        get
        {
            try { return File.ReadAllText(Path.Combine(Folder, "language.txt")).Trim(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        }
    }

    public string FileEnding => IsInstalled ? "-windows-setup.exe" : "-windows-x64.zip";
    public string DownloadFolder => Work;
    public bool CanInstall => true;
    public void OpenPage(Uri page) => Process.Start(new ProcessStartInfo(page.ToString()) { UseShellExecute = true });

    public async Task<bool> InstallAsync(string file)
    {
        if (IsInstalled)
        {
            // It waits for this copy to end, shows its progress, and starts the new version.
            var setup = new ProcessStartInfo(file) { ArgumentList = { "/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/UPDATE=yes", "/DIR=" + Path.TrimEndingDirectorySeparator(Folder) } };
            Process.Start(setup)!.Dispose();
            quit();
            return true;
        }
        await Task.Run(() =>
        {
            var unpacked = Path.Combine(Work, "unpacked");
            if (Directory.Exists(unpacked)) Directory.Delete(unpacked, true);
            ZipFile.ExtractToDirectory(file, unpacked);
            var app = Path.Combine(unpacked, "NetOdometer");
            if (!File.Exists(Path.Combine(app, Program))) throw new InvalidDataException("The app is missing from the download.");
            AppFiles.Replace(app, Folder);
        });
        AppFiles.StartNew(Path.Combine(Folder, Program));
        quit();
        return true;
    }

    /// <summary>Clears away the previous version after an update.</summary>
    public static async Task CleanUpAsync()
    {
        for (var tries = 0; tries < 10; tries++)
        {
            try
            {
                await Task.Run(() =>
                {
                    AppFiles.CleanUp(Folder);
                    if (Directory.Exists(Work)) Directory.Delete(Work, true);
                });
                return;
            }
            // The setup that started this version may need a moment to end.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(1000); }
        }
    }
}
