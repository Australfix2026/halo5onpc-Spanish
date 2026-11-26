using H5SoloLauncher.Core.Planning;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class CampaignLanguagesTests
{
    [Theory]
    [InlineData("English(US)")]
    [InlineData("Spanish(Mexico)")]
    public void PreparedVoiceLanguagesAreSupported(string language) => Assert.True(CampaignLanguages.IsSupported(language));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SFX")]
    [InlineData("French(France)")]
    [InlineData("spanish(mexico)")]
    [InlineData("Spanish(Spain)")]
    public void OtherValuesStayUnsupported(string? language) => Assert.False(CampaignLanguages.IsSupported(language));

    [Fact]
    public void EnglishRemainsTheDefault() => Assert.Equal("English(US)", CampaignLanguages.Default);
}
