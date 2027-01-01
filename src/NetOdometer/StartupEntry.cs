using Microsoft.Win32;
using NetOdometer.Core;

namespace NetOdometer;

/// <summary>The per-user "start with Windows" entry.</summary>
internal static class StartupEntry
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = Edition.Name;
    // Task Manager's Startup page records its own on/off here. An odd first byte means off.
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return key?.GetValue(Name) is string && !(approved?.GetValue(Name) is byte[] { Length: > 0 } flags && (flags[0] & 1) == 1);
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
        approved?.DeleteValue(Name, throwOnMissingValue: false);
        if (enabled) key.SetValue(Name, $"\"{Environment.ProcessPath}\" --tray");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
