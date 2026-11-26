namespace H5SoloLauncher.Core.Planning;

/// <summary>Result of comparing the first Windows preferred language with the voice language of a cache.</summary>
/// <param name="State">"Match", "Mismatch" or "Unknown" (language list unreadable, an ambiguous tag, or a language this check does not know).</param>
public sealed record LanguageCheckResult(string State, string CacheLanguage, string? ExpectedTag, string? FirstWindowsLanguage, string ExpectedDisplayName)
{
    public bool IsMismatch => State == "Mismatch";
    /// <summary>Which Windows languages lead Forge to this cache's voices, for the warning text.</summary>
    public string Accepted => WindowsLanguageCheck.AcceptedDescription(CacheLanguage);
    public string Summary => State switch
    {
        "Match" => $"Match: Windows lists {FirstWindowsLanguage} first; the {CacheLanguage} cache accepts {Accepted}.",
        "Mismatch" => $"Mismatch: Windows lists {FirstWindowsLanguage} first; the {CacheLanguage} cache needs {Accepted}.",
        _ => FirstWindowsLanguage is null
            ? $"Unknown: the Windows language list could not be read; the {CacheLanguage} cache needs {Accepted}."
            : $"Unknown: Windows lists {FirstWindowsLanguage} first, which this check cannot map to Forge's voices for {CacheLanguage}."
    };
}

/// <summary>
/// Forge loads campaign voices for the first language in the user's Windows preferred list. When its voice language
/// differs from the cache's, Wwise rejects the generated package (result 22, H5-010) and campaign audio fails late in
/// Play. This comparison lets the launcher warn before Forge starts. It has no side effects, so it is fully testable.
/// </summary>
/// <remarks>
/// Forge 1.194.6192.2 ships sound\win\English(US), Spanish(Mexico) and Spanish(Spain) among others, and no other
/// English. Evidence (25/11/2026): with es-CL first, Forge registered the Spanish(Mexico) package (Wwise result 1).
/// So any English tag is treated as English(US), and any Spanish tag with a region other than Spain as
/// Spanish(Mexico). es-ES selects Forge's Spanish(Spain) voices and is a mismatch. A bare "es" is ambiguous: no warning.
/// </remarks>
public static class WindowsLanguageCheck
{
    public static string? WindowsTag(string? cacheLanguage) => cacheLanguage switch
    {
        "English(US)" => "en-US",
        "Spanish(Mexico)" => "es-MX",
        _ => null
    };

    public static string DisplayName(string? cacheLanguage) => cacheLanguage switch
    {
        "English(US)" => "English (United States)",
        "Spanish(Mexico)" => "Español (México)",
        _ => cacheLanguage ?? string.Empty
    };

    public static string AcceptedDescription(string? cacheLanguage) => cacheLanguage switch
    {
        "English(US)" => "an English language (en-US, en-GB, …)",
        "Spanish(Mexico)" => "Spanish for Mexico or Latin America (es-MX, es-419, es-CL, es-AR, …), not Spain (es-ES)",
        _ => WindowsTag(cacheLanguage) ?? "an unknown language"
    };

    public static LanguageCheckResult Compare(string cacheLanguage, IReadOnlyList<string?>? preferred)
    {
        var first = preferred?.Select(x => x?.Trim()).FirstOrDefault(x => !string.IsNullOrEmpty(x));
        var state = first is null ? "Unknown" : Classify(cacheLanguage, first);
        return new(state, cacheLanguage, WindowsTag(cacheLanguage), first, DisplayName(cacheLanguage));
    }

    /// <summary>"Match", "Mismatch" or "Unknown" for one Windows tag against a cache language.</summary>
    public static string Classify(string cacheLanguage, string windowsTag)
    {
        var (language, region) = Split(windowsTag);
        if (language.Length == 0) return "Unknown";
        switch (cacheLanguage)
        {
            case "English(US)":
                return language.Equals("en", StringComparison.OrdinalIgnoreCase) ? "Match" : "Mismatch";
            case "Spanish(Mexico)":
                if (!language.Equals("es", StringComparison.OrdinalIgnoreCase)) return "Mismatch";
                if (region.Length == 0) return "Unknown";
                return region.Equals("ES", StringComparison.OrdinalIgnoreCase) ? "Mismatch" : "Match";
            default:
                return "Unknown";
        }
    }

    /// <summary>Compares BCP-47 tags by language and region only, ignoring case, script and extensions ("es-mx" = "es-MX").</summary>
    public static bool SameLanguageAndRegion(string actual, string expected)
    {
        var (language, region) = Split(actual);
        var (wantedLanguage, wantedRegion) = Split(expected);
        return language.Length > 0 && string.Equals(language, wantedLanguage, StringComparison.OrdinalIgnoreCase)
            && string.Equals(region, wantedRegion, StringComparison.OrdinalIgnoreCase);
    }

    private static (string Language, string Region) Split(string tag)
    {
        var parts = tag.Replace('_', '-').Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return (string.Empty, string.Empty);
        // A region is the first 2-letter or 3-digit subtag after the language; a 4-letter script (e.g. "Latn") is skipped.
        var region = parts.Skip(1).TakeWhile(x => x.Length != 1).FirstOrDefault(x => (x.Length == 2 && x.All(char.IsAsciiLetter)) || (x.Length == 3 && x.All(char.IsAsciiDigit)));
        return (parts[0], region ?? string.Empty);
    }
}
