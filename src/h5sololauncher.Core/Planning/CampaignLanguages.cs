namespace H5SoloLauncher.Core.Planning;

/// <summary>
/// Voice languages the launcher can prepare and play. Each language is prepared into its own cache:
/// the campaign voice package is converted from the dump's sound/Durango/&lt;language&gt;/soundvoice.pck and
/// its Wwise language table is taken from Forge's installed sound/win/&lt;language&gt;/soundvoice.pck, so the
/// generated package only loads when Forge itself runs in that language.
/// </summary>
public static class CampaignLanguages
{
    public const string Default = "English(US)";
    public static readonly string[] Supported = [Default, "Spanish(Mexico)"];
    public static bool IsSupported(string? language) => language is not null && Supported.Contains(language, StringComparer.Ordinal);
}
