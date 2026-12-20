using System.Globalization;

namespace VibeDoze.Core;

/// <summary>
/// Language of the interface: Spanish or English. "auto" (the default) follows the Windows display language:
/// Spanish for any es-* language, English for everything else. The log stays in Spanish.
/// </summary>
internal static class Loc
{
    public const string Auto = "auto";
    public const string Spanish = "es";
    public const string English = "en";

    /// <summary>"es" or "en": the language the interface is shown in right now.</summary>
    public static string Current { get; private set; } = Resolve(Auto);

    public static bool En => Current == English;

    /// <summary>Raised on the UI thread after <see cref="Apply"/> changes the language: windows relabel themselves.</summary>
    public static event Action? Changed;

    /// <summary>The Windows display language, as VibeDoze supports it.</summary>
    public static string SystemLanguage =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("es", StringComparison.OrdinalIgnoreCase)
            ? Spanish
            : English;

    /// <summary>The language a setting value means ("auto", "es", "en"; anything else counts as "auto").</summary>
    public static string Resolve(string? setting) => setting?.Trim().ToLowerInvariant() switch
    {
        Spanish => Spanish,
        English => English,
        _ => SystemLanguage,
    };

    /// <summary>Normalizes a setting value: "es", "en" or "auto".</summary>
    public static string Normalize(string? setting) => setting?.Trim().ToLowerInvariant() switch
    {
        Spanish => Spanish,
        English => English,
        _ => Auto,
    };

    public static void Apply(string? setting)
    {
        string language = Resolve(setting);
        if (language == Current) return;
        Current = language;
        Log.Info($"Idioma de la interfaz: {(language == English ? "inglés" : "español")}");
        Changed?.Invoke();
    }

    /// <summary>The text in the current language.</summary>
    public static string T(string es, string en) => En ? en : es;

    /// <summary>A local time of day: 24 h in Spanish, the regional short time in English ("5:30 PM" in the US).</summary>
    public static string Clock(DateTime utc)
    {
        var local = utc.ToLocalTime();
        return En ? local.ToString("t", CultureInfo.CurrentCulture) : local.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>"80 %" in Spanish, "80%" in English.</summary>
    public static string Percent(int value) => En ? $"{value}%" : $"{value} %";
}
