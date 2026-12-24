using System.IO;
using System.Text.Json;
using H5SoloLauncher.Services;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class LauncherSettingsStoreTests
{
    [Fact]
    public async Task ConcurrentSavesRetainAllSelectedFields()
    {
        using var fixture = new ExportFixture();
        var store = new LauncherSettingsStore(Path.Combine(fixture.Root, "settings.json"));
        for (var i = 0; i < 25; i++)
        {
            await store.SaveCampaignDirectoryAsync(fixture.Root);
            await store.SaveCacheDirectoryAsync(fixture.Root);
            await store.SaveKeepRebuildDataAsync(true);
            var campaign = Path.Combine(fixture.Root, "campaign " + i);
            var cache = Path.Combine(fixture.Root, "cache " + i);
            await Task.WhenAll(
                store.SaveCampaignDirectoryAsync(campaign),
                store.SaveCacheDirectoryAsync(cache),
                store.SaveKeepRebuildDataAsync(false));
            Assert.Equal(campaign, await store.LoadCampaignDirectoryAsync());
            Assert.Equal(cache, await store.LoadCacheDirectoryAsync());
            Assert.False(await store.LoadKeepRebuildDataAsync());
        }
    }
    [Fact]
    public async Task SavesOnlyTheSelectedPathAndCanReplaceIt()
    {
        using var fixture = new ExportFixture();
        var path = Path.Combine(fixture.Root, "settings", "settings.json");
        var store = new LauncherSettingsStore(path);
        Assert.Null(await store.LoadCampaignDirectoryAsync());
        await store.SaveCampaignDirectoryAsync(fixture.Root);
        Assert.Equal(fixture.Root, await store.LoadCampaignDirectoryAsync());
        var moved = Path.Combine(fixture.Root, "second export");
        await store.SaveCampaignDirectoryAsync(moved);
        Assert.Equal(moved, await store.LoadCampaignDirectoryAsync());
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!));
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        Assert.Equal(11, json.RootElement.EnumerateObject().Count()); // + InForgeChecks, + BackupSaves, + UiLanguage, + RecentCaches, + PrecompileGraphics, + ReleaseMenusOnExit, + KeyFix
        Assert.True(json.RootElement.GetProperty("KeyFix").GetBoolean()); // on by default since 26/11
        Assert.True(json.RootElement.GetProperty("PrecompileGraphics").GetBoolean()); // on by default since 07/12 (fewer first-use stutters)
        Assert.True(json.RootElement.GetProperty("ReleaseMenusOnExit").GetBoolean()); // on by default since 29/11
        Assert.True(json.RootElement.GetProperty("BackupSaves").GetBoolean());
        Assert.Equal("es", json.RootElement.GetProperty("UiLanguage").GetString());
        Assert.Equal(JsonValueKind.Array, json.RootElement.GetProperty("RecentCaches").ValueKind);
        Assert.Equal(2, json.RootElement.GetProperty("SchemaVersion").GetInt32());
        Assert.False(json.RootElement.GetProperty("KeepRebuildData").GetBoolean()); // off by default since 07/12: saves ~82 GB
    }

    [Fact]
    public async Task MalformedSettingsAreReportedRatherThanSilentlyTrusted()
    {
        using var fixture = new ExportFixture();
        var path = Path.Combine(fixture.Root, "settings.json");
        await File.WriteAllTextAsync(path, "{broken");
        await Assert.ThrowsAsync<JsonException>(() => new LauncherSettingsStore(path).LoadCampaignDirectoryAsync());
    }

    [Theory]
    [InlineData("{\"SchemaVersion\":99,\"CampaignDirectory\":\"D:\\\\export\"}")]
    [InlineData("{\"SchemaVersion\":1,\"CampaignDirectory\":\"relative-export\"}")]
    public async Task UnknownSettingsVersionOrRelativePathCannotRedirectStartup(string contents)
    {
        using var fixture = new ExportFixture();
        var path = Path.Combine(fixture.Root, "settings.json");
        await File.WriteAllTextAsync(path, contents);
        await Assert.ThrowsAsync<InvalidDataException>(() => new LauncherSettingsStore(path).LoadCampaignDirectoryAsync());
    }
}
