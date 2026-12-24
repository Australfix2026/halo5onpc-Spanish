using System.Text.Json;
using H5SoloLauncher.Core.Runtime;
using H5SoloLauncher.Services;
using H5SoloLauncher.Worker;
using Xunit;

namespace H5SoloLauncher.Tests;

/// <summary>"Precompilar gráficos" and "Arreglo al salir al menú": safe defaults, helper bits, persistence and clearing.</summary>
public sealed class PlayOptionsTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "h5-options-" + Guid.NewGuid().ToString("N"));
    public PlayOptionsTests() => Directory.CreateDirectory(root);
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    [Fact]
    public void DefaultsOnlyMeasureAndLog()
    {
        var options = new PlayOptions();
        Assert.False(options.PrecompileGraphics);
        Assert.False(options.ReleaseMenusOnExit);
        Assert.Equal(2u, options.DeformationOptions); // pipeline timing only: Forge always gets its own pipelines
        Assert.Equal((byte)1, options.UiOptions);     // retention state log only: retention never released
    }

    [Fact]
    public void EachOptionTurnsOnOnlyItsOwnHelperBits()
    {
        Assert.Equal(2u | 4u | 8u, new PlayOptions(PrecompileGraphics: true).DeformationOptions);
        Assert.Equal((byte)1, new PlayOptions(PrecompileGraphics: true).UiOptions);
        Assert.Equal((byte)3, new PlayOptions(ReleaseMenusOnExit: true).UiOptions);
        Assert.Equal(2u, new PlayOptions(ReleaseMenusOnExit: true).DeformationOptions);
    }

    [Fact]
    public void OptionsSurviveTheWorkerProtocolAndOldRequestsGetDefaults()
    {
        var request = new CampaignPlayRequest(new("", root, "", "pkg"), "id", Options: new(true, true));
        var copy = JsonSerializer.Deserialize<CampaignPlayRequest>(JsonSerializer.Serialize(request))!;
        Assert.Equal(new PlayOptions(true, true), copy.Options);
        var old = JsonSerializer.Deserialize<CampaignPlayRequest>(JsonSerializer.Serialize(new CampaignPlayRequest(new("", root, "", "pkg"), "id")))!;
        Assert.Null(old.Options);
    }

    [Fact]
    public void MonitorAcceptsReleasedRetentionButNotMissingAssetsWhileRetaining()
    {
        Assert.True(CampaignUiRuntime.Healthy(new(1, 1554, 0, 0)));
        Assert.False(CampaignUiRuntime.Healthy(new(1, 1554, 0, 3)));
        Assert.True(CampaignUiRuntime.Healthy(new(3, 1554, 0, 40))); // released: Forge evicts the menus again
        Assert.False(CampaignUiRuntime.Healthy(new(2, 1554, 0, 0)));
        Assert.False(CampaignUiRuntime.Healthy(new(0, 0, 0, 0)));
    }

    [Theory]
    [InlineData("ui options=3 passes=2 released_at=0 map=c61813ea mode=1 leave=0", true)]
    [InlineData("ui options=3 passes=3 released_at=3 map=004011a0 mode=1 leave=1", true)]
    [InlineData("ui options=3 passes=0 released_at=0 map=ffffffff mode=4294967295 leave=-1", false)]
    [InlineData("ui options=3 passes=0 released_at=0 map=ffffffff mode=4294967295", false)]
    [InlineData("", false)]
    public void MenuReleaseKnowsWhetherItFoundTheCompletionSignal(string message, bool linked) =>
        Assert.Equal(linked, CampaignUiRuntime.LinkedToCompletion(new(1, 1554, 0, 0, message)));

    [Fact]
    public async Task BothOptionsDefaultOnAndAreRemembered()
    {
        var path = Path.Combine(root, "settings.json");
        var store = new LauncherSettingsStore(path);
        Assert.True(await store.LoadPrecompileGraphicsAsync()); // on by default since 07/12 (fewer first-use stutters)
        Assert.True(await store.LoadReleaseMenusOnExitAsync()); // on by default since 29/11 (H5-014 option A)
        await store.SavePrecompileGraphicsAsync(false);
        await store.SaveReleaseMenusOnExitAsync(false);
        await store.SaveInForgeChecksAsync(false); // unrelated saves keep the choices
        var reopened = new LauncherSettingsStore(path);
        Assert.False(await reopened.LoadPrecompileGraphicsAsync()); // a choice to turn it off is remembered
        Assert.False(await reopened.LoadReleaseMenusOnExitAsync()); // a choice to turn it off is remembered
    }

    [Fact]
    public void ClearingDeletesOnlyTheLearnedFolderAndNeverWithForgeOpen()
    {
        var folder = Path.Combine(root, "LocalState", "h5sololauncher", "graphics");
        var sibling = Path.Combine(root, "LocalState", "h5sololauncher", "diag");
        Directory.CreateDirectory(folder); Directory.CreateDirectory(sibling);
        File.WriteAllBytes(Path.Combine(folder, "learned.h5pso"), new byte[100]);
        File.WriteAllBytes(Path.Combine(sibling, "pso.csv"), new byte[10]);
        var forgeOpen = true;
        var graphics = new LearnedGraphics(folder, () => forgeOpen);
        Assert.Equal(100, graphics.Size());
        Assert.Equal(LearnedGraphics.ClearResult.ForgeOpen, graphics.Clear());
        Assert.True(File.Exists(Path.Combine(folder, "learned.h5pso")));
        forgeOpen = false;
        Assert.Equal(LearnedGraphics.ClearResult.Cleared, graphics.Clear());
        Assert.False(Directory.Exists(folder));
        Assert.True(File.Exists(Path.Combine(sibling, "pso.csv")));
        Assert.Equal(LearnedGraphics.ClearResult.Nothing, graphics.Clear());
        Assert.Equal(0, graphics.Size());
    }
}
