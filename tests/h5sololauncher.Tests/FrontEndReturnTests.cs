using H5SoloLauncher.Core.Runtime;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class FrontEndReturnTests
{
    private const string Menu = @"loaded levels\ui\mainmenu\mainmenu";
    private const string Mission = @"loaded levels\campaignworld030\w3_citadel\w3_citadel";

    [Fact]
    public void ReturnsAfterACampaignMissionAndTheMainMenuFinishedLoading()
    {
        // Sequence measured in Forge on 29/11: menu, mission loading/loaded, Abandon, main menu loading/loaded.
        var watch = new FrontEndReturn();
        Assert.False(watch.Observe(4, Menu));
        Assert.False(watch.Observe(1, Menu)); // mission chosen, not loaded yet
        Assert.False(watch.Observe(1, @"loading levels\campaignworld030\w3_citadel\w3_citadel"));
        Assert.False(watch.Observe(1, Mission));
        Assert.False(watch.Observe(4, Mission)); // Abandon requested, menu not loaded yet
        Assert.False(watch.Observe(4, @"loading levels\ui\mainmenu\mainmenu"));
        Assert.True(watch.Observe(4, Menu));
        Assert.True(watch.Returned);
        Assert.True(watch.Observe(1, Mission)); // stays returned
    }

    [Fact]
    public void TheStartupMenuReloadAndMissionTransitionsAreNotAReturn()
    {
        var watch = new FrontEndReturn();
        Assert.False(watch.Observe(4, @"loading levels\ui\mainmenu\mainmenu"));
        Assert.False(watch.Observe(4, Menu));
        Assert.False(watch.Observe(1, @"loaded levels\campaignworld030\w3_arrival\w3_arrival"));
        Assert.False(watch.Observe(1, Mission)); // next mission
        Assert.False(watch.Observe(1, Menu)); // campaign mode never returns
        Assert.False(watch.Returned);
    }

    [Fact]
    public void UnknownReadsNeverReturn()
    {
        var watch = new FrontEndReturn();
        Assert.False(watch.Observe(1, Mission));
        Assert.False(watch.Observe(uint.MaxValue, Menu));
        Assert.False(watch.Observe(4, null));
        Assert.False(watch.Observe(4, "load-failed levels\\ui\\mainmenu\\mainmenu"));
        Assert.True(watch.Observe(4, "loaded Levels/UI/MainMenu/MainMenu"));
    }
}
