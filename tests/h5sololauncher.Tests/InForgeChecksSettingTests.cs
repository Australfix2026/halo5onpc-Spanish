using H5SoloLauncher.Services;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class InForgeChecksSettingTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "h5-settings-" + Guid.NewGuid().ToString("N"));
    public InForgeChecksSettingTests() => Directory.CreateDirectory(root);
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    [Fact]
    public async Task ChecksDefaultOnAndTheChoiceIsRemembered()
    {
        var path = Path.Combine(root, "settings.json");
        var store = new LauncherSettingsStore(path);
        Assert.True(await store.LoadInForgeChecksAsync());
        await store.SaveInForgeChecksAsync(false);
        Assert.False(await new LauncherSettingsStore(path).LoadInForgeChecksAsync());
        await store.SaveKeepRebuildDataAsync(false); // unrelated saves keep the choice
        Assert.False(await new LauncherSettingsStore(path).LoadInForgeChecksAsync());
    }

    [Fact]
    public void WatchRequestsKeepChecksUnlessAskedOtherwise()
    {
        var play = new H5SoloLauncher.Core.Runtime.CampaignPlayRequest(new("", root, "", "pkg"), "id");
        Assert.True(new H5SoloLauncher.Core.Runtime.CampaignWatchRequest(play, 1, 2).InForgeChecks);
        Assert.False(new H5SoloLauncher.Core.Runtime.CampaignWatchRequest(play, 1, 2, false).InForgeChecks);
    }
}
