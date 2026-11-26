using Microsoft.Win32;

namespace H5SoloLauncher.Services;

public interface IUserLanguageSource
{
    /// <summary>The current Windows account's preferred languages, most preferred first (BCP-47 tags).</summary>
    IReadOnlyList<string> PreferredLanguages();
}

/// <summary>
/// Reads the preferred language list from Windows (Settings &gt; Time &amp; Language &gt; Language). The WinRT list is used first;
/// the per-user registry copy is the fallback when WinRT is unavailable.
/// </summary>
public sealed class WindowsUserLanguages : IUserLanguageSource
{
    public IReadOnlyList<string> PreferredLanguages()
    {
        try
        {
            var languages = Windows.System.UserProfile.GlobalizationPreferences.Languages.ToArray();
            if (languages.Length > 0) return languages;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { /* Fall back to the registry copy below. */ }
        using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\International\User Profile");
        return key?.GetValue("Languages") as string[] ?? [];
    }
}
