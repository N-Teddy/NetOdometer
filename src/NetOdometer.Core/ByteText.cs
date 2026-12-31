using System.Globalization;

namespace NetOdometer.Core;

/// <summary>Formats sizes in decimal units (1 GB = 1,000,000,000 bytes), the way data plans are sold.</summary>
public static class ByteText
{
    public const long GB = 1_000_000_000;
    private static readonly string[] Units = ["B", "kB", "MB", "GB", "TB", "PB"];

    public static string Size(double bytes, CultureInfo? culture = null)
    {
        var unit = 0;
        // 999.5 would round up to "1000", so step to the next unit there.
        while (bytes >= 999.5 && unit < Units.Length - 1) { bytes /= 1000; unit++; }
        var format = unit == 0 || bytes >= 99.95 ? "0" : bytes >= 9.995 ? "0.0" : "0.00";
        return $"{bytes.ToString(format, culture ?? CultureInfo.CurrentCulture)} {Units[unit]}";
    }

    public static string Speed(double bytesPerSecond, CultureInfo? culture = null) => Size(bytesPerSecond, culture) + "/s";

    /// <summary>A round axis value without trailing zeros, such as "2.5 GB".</summary>
    public static string Axis(double bytes, CultureInfo? culture = null)
    {
        var unit = 0;
        while (bytes >= 1000 && unit < Units.Length - 1) { bytes /= 1000; unit++; }
        return $"{bytes.ToString("0.##", culture ?? CultureInfo.CurrentCulture)} {Units[unit]}";
    }

    /// <summary>Reads a limit typed in GB. Returns false for anything that is not a positive, sensible number.</summary>
    public static bool TryParseGB(string text, out long bytes, CultureInfo? culture = null)
    {
        bytes = 0;
        if (!double.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, culture ?? CultureInfo.CurrentCulture, out var gb)
            || !(gb >= 0.001 && gb <= 1_000_000)) return false;
        bytes = (long)Math.Round(gb * GB);
        return true;
    }
}
