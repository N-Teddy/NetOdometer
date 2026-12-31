using System.Diagnostics;
using System.Globalization;

namespace NetOdometer.Core;

/// <summary>Replaces the files of the running app, for systems where the app installs its own updates.</summary>
public static class AppFiles
{
    /// <summary>Passed to the new version so it waits for the old one to end.</summary>
    public const string AfterOption = "--after";
    private const string OldEnding = ".netodometer-old";

    /// <summary>
    /// Moves every file of <paramref name="from"/> over the one in <paramref name="to"/>. Files in use can't be deleted
    /// on Windows, but they can be renamed. If anything goes wrong, everything is put back.
    /// </summary>
    public static void Replace(string from, string to)
    {
        var undo = new Stack<Action>();
        try
        {
            foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(to, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (File.Exists(target))
                {
                    var old = target + OldEnding;
                    File.Delete(old);
                    File.Move(target, old);
                    undo.Push(() => File.Move(old, target));
                }
                File.Move(file, target);
                undo.Push(() => File.Move(target, file));
            }
        }
        catch
        {
            while (undo.TryPop(out var step)) step();
            throw;
        }
    }

    /// <summary>Removes what <see cref="Replace"/> left behind. Call on the next start.</summary>
    public static void CleanUp(string folder)
    {
        try
        {
            foreach (var old in Directory.GetFiles(folder, "*" + OldEnding, SearchOption.AllDirectories)) File.Delete(old);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // still in use; next time
    }

    public static void StartNew(string program) =>
        Process.Start(new ProcessStartInfo(program) { ArgumentList = { AfterOption, Environment.ProcessId.ToString(CultureInfo.InvariantCulture) } });

    /// <summary>Waits for the version that was just replaced to end, so that there is never a moment with two.</summary>
    public static void WaitForOld(string[] args)
    {
        var i = Array.IndexOf(args, AfterOption);
        if (i < 0 || i + 1 >= args.Length || !int.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var id)) return;
        try
        {
            using var old = Process.GetProcessById(id);
            old.WaitForExit(TimeSpan.FromSeconds(20));
        }
        catch (ArgumentException) { } // already gone
    }
}
