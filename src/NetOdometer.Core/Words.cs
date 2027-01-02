using System.Globalization;

namespace NetOdometer.Core;

/// <summary>What kind of device the app runs on, for the few lines that name it.</summary>
public enum DeviceKind { Computer, Phone, Tv }

/// <summary>
/// Every word the app shows, in each language it speaks. English until <see cref="Start"/> or <see cref="Use"/>
/// picks another. Choosing a language also sets how numbers and dates are written.
/// </summary>
public static partial class Words
{
    public const string English = "en";
    private const string Setting = "language";

    /// <summary>Each language under its own name, so it can be found by someone who reads no other.</summary>
    public static readonly IReadOnlyList<(string Code, string Name)> Languages = [(English, "English"), ("fr", "Français"), ("es", "Español")];

    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentCulture, SystemLanguage = CultureInfo.CurrentUICulture;
    private static IReadOnlyDictionary<string, string>? _table; // English until a language is chosen

    public static string Language { get; private set; } = English;

    /// <summary>
    /// How numbers and dates are written in the language in use. Everything the app writes asks here and not the
    /// thread it happens to run on: work that began before the language changed would still carry the old habits.
    /// </summary>
    public static CultureInfo Culture { get; private set; } = SystemCulture;

    /// <summary>Raised after the language changed, on the thread that changed it.</summary>
    public static event Action? Changed;

    /// <summary>Uses the language chosen earlier, or else the system's if the app speaks it.</summary>
    /// <param name="installed">The language picked while installing, which comes before the system's.</param>
    public static void Start(UsageStore store, string? installed = null) => Use(store.GetSetting(Setting) ?? installed);

    /// <summary>Changes the language and remembers the choice.</summary>
    public static void Choose(UsageStore store, string code)
    {
        store.SetSetting(Setting, code);
        Use(code);
    }

    /// <param name="code">Null or unknown for the system's language.</param>
    public static void Use(string? code)
    {
        if (code is null || !Tables.ContainsKey(code))
            code = Tables.ContainsKey(SystemLanguage.TwoLetterISOLanguageName) ? SystemLanguage.TwoLetterISOLanguageName : English;
        // Keep the region's own habits, such as the first day of the week, where the region speaks this language.
        var culture = SystemCulture.TwoLetterISOLanguageName == code ? SystemCulture
            : CultureInfo.GetCultureInfo(code switch { "fr" => "fr-FR", "es" => "es-ES", _ => "en-GB" });
        // Threads and tasks that were never given a culture of their own follow this default, now and after the next
        // change. Setting it on this one as well would pin everything started from here to today's choice.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
        if (!Equals(CultureInfo.CurrentCulture, culture)) CultureInfo.CurrentCulture = culture;
        if (!Equals(CultureInfo.CurrentUICulture, culture)) CultureInfo.CurrentUICulture = culture;
        (Language, Culture, _table) = (code, culture, Tables[code]);
        Changed?.Invoke();
    }

    /// <summary>The line with this name. A name that isn't in the list is returned as it is.</summary>
    public static string Get(string key) => Get(key, _table ?? Tables[English]);

    /// <summary>The line in one language, whatever language is in use.</summary>
    public static string Get(string key, string language) => Get(key, Tables[language]);

    private static string Get(string key, IReadOnlyDictionary<string, string> table) =>
        table.TryGetValue(key, out var text) || Tables[English].TryGetValue(key, out text) ? text.Replace("NetOdometer", Edition.Name, StringComparison.Ordinal) : key;

    public static string Format(string key, params object?[] args) => string.Format(Culture, Get(key), args);

    /// <summary>A line that is worded differently on a computer, a phone and a TV.</summary>
    public static string For(DeviceKind device, string key, params object?[] args) => Format($"{key}.{device}", args);

    /// <summary>"this computer", "this phone" or "this TV".</summary>
    public static string Device(DeviceKind device) => Get($"dev.{device}");

    /// <summary>A share as it is written: 80% or 80 %.</summary>
    public static string Percent(double percent) => Format("pct", Math.Round(percent));

    /// <summary>B, kB, MB and so on.</summary>
    public static string[] Units => Get("units").Split(' ');

    /// <summary>Networks that have no name of their own are named in the reader's language.</summary>
    public static string Name(Network network) => network.Key switch
    {
        "android:wifi" => Get("net.wifi"),
        "android:mobile" => Get("net.mobile"),
        "android:ethernet" => Get("net.wired"),
        _ => network.Name,
    };

    /// <summary>With a capital first letter, for languages that write months and days without one.</summary>
    public static string Capital(string text) => text.Length == 0 ? text : char.ToUpper(text[0], Culture) + text[1..];

    /// <summary>Splits a line like "&lt;b&gt;Over the limit&lt;/b&gt; by 2 GB" into its strong start and the rest.</summary>
    public static (string Lead, string After) Lead(string text)
    {
        var end = text.IndexOf("</b>", StringComparison.Ordinal);
        return text.StartsWith("<b>", StringComparison.Ordinal) && end > 0 ? (text[3..end], text[(end + 4)..]) : ("", text);
    }

    /// <summary>The same line without the marks around its strong start.</summary>
    public static string Plain(string text) => text.Replace("<b>", "", StringComparison.Ordinal).Replace("</b>", "", StringComparison.Ordinal);
}
