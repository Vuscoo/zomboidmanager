using System.Collections.Frozen;

namespace ZomboidManager;

/// <summary>English, German and Ukrainian UI strings for backend / WebView messages.</summary>
public static partial class AppLocalizer
{
    private static readonly FrozenDictionary<string, string> En = BuildEn();
    private static readonly FrozenDictionary<string, string> De = BuildDe();
    private static readonly FrozenDictionary<string, string> Uk = BuildUk();

    public static string NormalizeLanguage(string? lang) =>
        string.Equals(lang, "de", StringComparison.OrdinalIgnoreCase) ? "de"
        : string.Equals(lang, "uk", StringComparison.OrdinalIgnoreCase) ? "uk"
        : "en";

    public static string Get(string? lang, string key)
    {
        string normalized = NormalizeLanguage(lang);
        if (normalized == "de" && De.TryGetValue(key, out string? de))
            return de;
        if (normalized == "uk" && Uk.TryGetValue(key, out string? uk))
            return uk;
        if (En.TryGetValue(key, out string? en))
            return en;
        return key;
    }

    public static string Format(string? lang, string key, params object[] args)
    {
        string format = Get(lang, key);
        try
        {
            return string.Format(format, args);
        }
        catch
        {
            return format;
        }
    }
}
