using System.ComponentModel;
using System.Diagnostics;

namespace NetOdometer.Desktop;

/// <summary>Runs small system tools without a shell, so names of networks can't be read as commands.</summary>
internal static class Shell
{
    /// <summary>The tool's output, or null if it is missing, fails or hangs.</summary>
    public static string? Run(string tool, params string[] args)
    {
        try
        {
            var info = new ProcessStartInfo(tool) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var a in args) info.ArgumentList.Add(a);
            info.Environment["LC_ALL"] = "C";
            using var p = Process.Start(info);
            if (p is null) return null;
            p.ErrorDataReceived += (_, _) => { };
            p.BeginErrorReadLine();
            var output = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(3000)) { p.Kill(true); return null; }
            return p.ExitCode == 0 ? output.GetAwaiter().GetResult() : null;
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException) { return null; }
    }
}
