using VibeDoze.Core;

namespace VibeDoze.UI;

internal static class Format
{
    public static string Remaining(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        if (span.TotalMinutes < 1) return $"{span.Seconds} s";
        if (span.TotalHours < 1) return $"{(int)Math.Ceiling(span.TotalMinutes)} min";
        return span.Minutes == 0 ? $"{(int)span.TotalHours} h" : $"{(int)span.TotalHours} h {span.Minutes:00} min";
    }

    public static string Duration(int minutes) =>
        minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60:00}";

    public static string Since(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span.TotalMinutes < 1) return Loc.T("hace un momento", "just now");
        if (span.TotalHours < 1) return Loc.T($"hace {(int)span.TotalMinutes} min", $"{(int)span.TotalMinutes} min ago");
        return Loc.T($"hace {(int)span.TotalHours} h {span.Minutes:00} min", $"{(int)span.TotalHours} h {span.Minutes:00} min ago");
    }

    /// <summary>A local time of day in the interface language's style (see <see cref="Loc.Clock"/>).</summary>
    public static string Clock(DateTime utc) => Loc.Clock(utc);

    /// <summary>"80 %" in Spanish, "80%" in English.</summary>
    public static string Percent(int value) => Loc.Percent(value);
}
