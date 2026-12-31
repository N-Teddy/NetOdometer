using System.Security;
using NetOdometer.Shared;

namespace NetOdometer.Desktop;

internal sealed class DesktopServices : PlatformServices
{
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string StartupFile = OperatingSystem.IsMacOS()
        ? Path.Combine(Home, "Library", "LaunchAgents", "io.github.n_teddy.netodometer.plist")
        : Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } config ? config : Path.Combine(Home, ".config"), "autostart", "netodometer.desktop");

    public override string About => "Figures cover everything this computer sent and received since NetOdometer was installed, including traffic between devices at home. It counts while it is running, so leave it on.";

    public override bool CanStartAtLogin => !OperatingSystem.IsWindows();

    public override bool StartsAtLogin
    {
        get => File.Exists(StartupFile);
        set
        {
            if (!value) { File.Delete(StartupFile); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(StartupFile)!);
            var program = Environment.ProcessPath!;
            File.WriteAllText(StartupFile, OperatingSystem.IsMacOS()
                ? $"""
                  <?xml version="1.0" encoding="UTF-8"?>
                  <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                  <plist version="1.0"><dict>
                    <key>Label</key><string>io.github.n_teddy.netodometer</string>
                    <key>ProgramArguments</key><array><string>{SecurityElement.Escape(program)}</string><string>--tray</string></array>
                    <key>RunAtLoad</key><true/>
                  </dict></plist>
                  """
                : $"""
                  [Desktop Entry]
                  Type=Application
                  Name=NetOdometer
                  Comment=Counts the data this computer uses
                  Exec="{program.Replace("\\", @"\\\\").Replace("\"", "\\\\\"").Replace("`", "\\\\`").Replace("$", "\\\\$").Replace("%", "%%")}" --tray
                  Terminal=false
                  """);
        }
    }

    public static void Notify(string title, string text)
    {
        if (OperatingSystem.IsMacOS())
            Shell.Run("osascript", "-e", "on run argv", "-e", "display notification (item 2 of argv) with title (item 1 of argv)", "-e", "end run", title, text);
        else if (OperatingSystem.IsLinux())
            Shell.Run("notify-send", "--app-name=NetOdometer", "--", title, text);
    }
}
