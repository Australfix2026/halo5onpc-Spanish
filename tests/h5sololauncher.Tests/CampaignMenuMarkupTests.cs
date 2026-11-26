using System.Text;
using System.Xml;
using System.Xml.Linq;
using H5SoloLauncher.Core;
using H5SoloLauncher.Core.Runtime;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class CampaignMenuMarkupTests
{
    private static readonly string[] MissingSounds = ["a2871547", "5ffafede", "a875ae6a", "b130f8bb", "824b8d73"];
    private static string Markup() => "<Menu xmlns:halo=\"urn:test\"><TextBlock Text=\"{halo:Loc found}\"/>"
        + string.Concat(MissingSounds.Select(id => "<Sound Source=\"tagsound://Gx" + id + "\"/>"))
        + "<Sound Source=\"tagsound://Gx0005fc00\"/><Sound Source=\"tagsound://Gxfeedbeef\"/></Menu>";
    private static byte[] Bytes(string markup) => Encoding.UTF8.GetBytes(markup);

    [Fact]
    public void DifficultyAndSkullActionsUseTheResidentSoundAndOtherActionsStayUnchanged()
    {
        var result = MenuConfiguration.RewriteCampaignMarkup(Bytes(Markup()));
        var xml = XDocument.Parse(Encoding.UTF8.GetString(result));
        var sources = xml.Descendants("Sound").Select(x => (string?)x.Attribute("Source")).ToArray();
        Assert.Equal(6, sources.Count(x => x == "tagsound://Gx0005fc00"));
        Assert.Equal("tagsound://Gxfeedbeef", sources[^1]);
        Assert.Equal("", (string?)xml.Descendants("TextBlock").Single().Attribute("Text"));
        foreach (var id in MissingSounds) Assert.DoesNotContain("tagsound://Gx" + id, Encoding.UTF8.GetString(result));
    }

    [Theory]
    [InlineData("a2871547")]
    [InlineData("5ffafede")]
    [InlineData("a875ae6a")]
    [InlineData("b130f8bb")]
    [InlineData("824b8d73")]
    public void MissingSoundActionRejectsAnUnsupportedMenu(string id)
    {
        var xml = Markup().Replace("<Sound Source=\"tagsound://Gx" + id + "\"/>", "");
        Assert.Equal("CAMPAIGN_MENU_CONFIGURATION",
            Assert.Throws<CacheException>(() => MenuConfiguration.RewriteCampaignMarkup(Bytes(xml))).Code);
    }

    [Theory]
    [InlineData("a2871547")]
    [InlineData("5ffafede")]
    [InlineData("a875ae6a")]
    [InlineData("b130f8bb")]
    [InlineData("824b8d73")]
    public void AmbiguousSoundActionRejectsAnUnsupportedMenu(string id)
    {
        var xml = Markup().Replace("</Menu>", "<Sound Source=\"tagsound://Gx" + id + "\"/></Menu>");
        Assert.Equal("CAMPAIGN_MENU_CONFIGURATION",
            Assert.Throws<CacheException>(() => MenuConfiguration.RewriteCampaignMarkup(Bytes(xml))).Code);
    }

    [Fact]
    public void InvalidXmlIsRejectedBeforePublishing()
    {
        Assert.Throws<XmlException>(() => MenuConfiguration.RewriteCampaignMarkup(Bytes(Markup().Replace("</Menu>", ""))));
    }

    [Fact]
    public void Utf8MarkerTerminatorAndInputBytesArePreserved()
    {
        var input = new UTF8Encoding(true).GetPreamble().Concat(Bytes(Markup())).Append((byte)0).ToArray();
        var before = input.ToArray();
        var result = MenuConfiguration.RewriteCampaignMarkup(input);
        Assert.Equal(before, input);
        Assert.Equal(new byte[] { 0xef, 0xbb, 0xbf }, result[..3]);
        Assert.Equal((byte)0, result[^1]);
        _ = XDocument.Parse(Encoding.UTF8.GetString(result).TrimStart('\uFEFF').TrimEnd('\0'));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangedLocalizationActionIsNotSilentlyAccepted(bool duplicate)
    {
        var action = "Text=\"{halo:Loc found}\"";
        var xml = duplicate ? Markup().Replace("</Menu>", "<TextBlock " + action + "/></Menu>") : Markup().Replace(action, "Text=\"changed\"");
        Assert.Equal("CAMPAIGN_MENU_CONFIGURATION",
            Assert.Throws<CacheException>(() => MenuConfiguration.RewriteCampaignMarkup(Bytes(xml))).Code);
    }
}
