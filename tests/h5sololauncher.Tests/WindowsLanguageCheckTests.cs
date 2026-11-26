using H5SoloLauncher.Core.Planning;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class WindowsLanguageCheckTests
{
    [Theory]
    [InlineData("English(US)", "en-US")]
    [InlineData("Spanish(Mexico)", "es-MX")]
    public void EachSupportedCacheLanguageHasItsWindowsTag(string cache, string tag)
    {
        Assert.Equal(tag, WindowsLanguageCheck.WindowsTag(cache));
        Assert.All(CampaignLanguages.Supported, x => Assert.NotNull(WindowsLanguageCheck.WindowsTag(x)));
    }

    [Theory]
    [InlineData("Spanish(Mexico)", new[] { "es-MX", "en-US" }, "Match")]
    [InlineData("Spanish(Mexico)", new[] { "es-mx" }, "Match")]
    // Verified 25/11/2026: with es-CL first, Forge registered the Spanish(Mexico) voices (Wwise result 1).
    [InlineData("Spanish(Mexico)", new[] { "es-CL", "en-US" }, "Match")]
    [InlineData("Spanish(Mexico)", new[] { "es-419" }, "Match")]
    [InlineData("Spanish(Mexico)", new[] { "es-AR" }, "Match")]
    [InlineData("Spanish(Mexico)", new[] { "es-US" }, "Match")]
    // Forge ships separate Spanish(Spain) voices, so Spain selects a language this cache does not contain.
    [InlineData("Spanish(Mexico)", new[] { "es-ES" }, "Mismatch")]
    [InlineData("Spanish(Mexico)", new[] { "en-US", "es-MX" }, "Mismatch")] // Only the first language counts: that is what Forge loads.
    [InlineData("Spanish(Mexico)", new[] { "es" }, "Unknown")] // Ambiguous: never block.
    [InlineData("English(US)", new[] { "en-US" }, "Match")]
    [InlineData("English(US)", new[] { "en-GB", "es-MX" }, "Match")] // Forge has no other English voices.
    [InlineData("English(US)", new[] { "es-MX", "en-US" }, "Mismatch")]
    [InlineData("English(US)", new[] { "es-CL" }, "Mismatch")]
    [InlineData("English(US)", new[] { "  ", "en-US" }, "Match")]
    public void ComparesOnlyTheFirstPreferredLanguage(string cache, string[] preferred, string expected)
    {
        var result = WindowsLanguageCheck.Compare(cache, preferred);
        Assert.Equal(expected, result.State);
        Assert.Equal(expected == "Mismatch", result.IsMismatch);
        Assert.Contains(expected, result.Summary);
    }

    [Fact]
    public void UnreadableListOrUnknownLanguageNeverWarns()
    {
        Assert.Equal("Unknown", WindowsLanguageCheck.Compare("Spanish(Mexico)", []).State);
        Assert.Equal("Unknown", WindowsLanguageCheck.Compare("Spanish(Mexico)", null).State);
        Assert.Equal("Unknown", WindowsLanguageCheck.Compare("French(France)", ["en-US"]).State);
        Assert.False(WindowsLanguageCheck.Compare("Spanish(Mexico)", null).IsMismatch);
    }

    [Theory]
    [InlineData("es-MX", "es-MX", true)]
    [InlineData("ES_mx", "es-MX", true)]
    [InlineData("es-Latn-MX", "es-MX", true)]
    [InlineData("en-US-u-rg-mxzzzz", "en-US", true)]
    [InlineData("es", "es-MX", false)]
    [InlineData("en-US", "es-MX", false)]
    [InlineData("", "es-MX", false)]
    public void TagsCompareByLanguageAndRegion(string actual, string expected, bool same) =>
        Assert.Equal(same, WindowsLanguageCheck.SameLanguageAndRegion(actual, expected));

    [Fact]
    public void MismatchNamesTheLanguagesThatWork()
    {
        var result = WindowsLanguageCheck.Compare("Spanish(Mexico)", ["en-US", "es-MX"]);
        Assert.Equal("Español (México)", result.ExpectedDisplayName);
        Assert.Equal("es-MX", result.ExpectedTag);
        Assert.Equal("en-US", result.FirstWindowsLanguage);
        Assert.Contains("es-CL", result.Accepted);
        Assert.Contains("not Spain", result.Accepted);
    }
}
