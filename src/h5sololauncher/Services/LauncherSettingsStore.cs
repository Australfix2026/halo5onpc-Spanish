using System.IO;
using System.Text.Json;

namespace H5SoloLauncher.Services;

public interface ILauncherSettingsStore
{
    Task<string?> LoadCampaignDirectoryAsync();
    Task SaveCampaignDirectoryAsync(string directory);
    Task<bool> LoadKeepRebuildDataAsync() => Task.FromResult(true);
    Task SaveKeepRebuildDataAsync(bool value) => Task.CompletedTask;
    Task<bool> LoadInForgeChecksAsync() => Task.FromResult(true);
    Task SaveInForgeChecksAsync(bool value) => Task.CompletedTask;
    Task<bool> LoadBackupSavesAsync() => Task.FromResult(true);
    Task SaveBackupSavesAsync(bool value) => Task.CompletedTask;
    Task<bool> LoadPrecompileGraphicsAsync() => Task.FromResult(false);
    Task SavePrecompileGraphicsAsync(bool value) => Task.CompletedTask;
    Task<bool> LoadReleaseMenusOnExitAsync() => Task.FromResult(false);
    Task SaveReleaseMenusOnExitAsync(bool value) => Task.CompletedTask;
    Task<bool> LoadKeyFixAsync() => Task.FromResult(true);
    Task SaveKeyFixAsync(bool value) => Task.CompletedTask;
    Task<string?> LoadCacheDirectoryAsync();
    Task SaveCacheDirectoryAsync(string directory);
    Task<string> LoadUiLanguageAsync() => Task.FromResult(UiText.Spanish);
    Task SaveUiLanguageAsync(string language) => Task.CompletedTask;
    /// <summary>Caches used before, most recent first, for the cache list in the main window.</summary>
    Task<string[]> LoadRecentCachesAsync() => Task.FromResult(Array.Empty<string>());
}

public sealed class LauncherSettingsStore(string settingsPath) : ILauncherSettingsStore
{
    private readonly SemaphoreSlim updateGate = new(1, 1);
    public static LauncherSettingsStore ForCurrentUser() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "h5sololauncher", "settings.json"));

    public async Task<string?> LoadCampaignDirectoryAsync() => (await LoadAsync()).CampaignDirectory;
    public async Task<string?> LoadCacheDirectoryAsync() => (await LoadAsync()).CacheDirectory;

    public async Task<bool> LoadKeepRebuildDataAsync() => (await LoadAsync()).KeepRebuildData;
    public async Task SaveKeepRebuildDataAsync(bool value) => await UpdateAsync(settings => settings with { KeepRebuildData=value });
    public async Task<bool> LoadBackupSavesAsync() => (await LoadAsync()).BackupSaves;
    public async Task SaveBackupSavesAsync(bool value) => await UpdateAsync(settings => settings with { BackupSaves=value });
    public async Task<bool> LoadInForgeChecksAsync() => (await LoadAsync()).InForgeChecks;
    public async Task SaveInForgeChecksAsync(bool value) => await UpdateAsync(settings => settings with { InForgeChecks=value });
    public async Task<bool> LoadKeyFixAsync() => (await LoadAsync()).KeyFix;
    public async Task SaveKeyFixAsync(bool value) => await UpdateAsync(settings => settings with { KeyFix=value });
    public async Task<bool> LoadPrecompileGraphicsAsync() => (await LoadAsync()).PrecompileGraphics;
    public async Task SavePrecompileGraphicsAsync(bool value) => await UpdateAsync(settings => settings with { PrecompileGraphics=value });
    public async Task<bool> LoadReleaseMenusOnExitAsync() => (await LoadAsync()).ReleaseMenusOnExit;
    public async Task SaveReleaseMenusOnExitAsync(bool value) => await UpdateAsync(settings => settings with { ReleaseMenusOnExit=value });

    private async Task<Settings> LoadAsync()
    {
        try
        {
            using var stream = new FileStream(settingsPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length > 16 * 1024) throw new InvalidDataException("Saved settings are too large.");
            var settings = await JsonSerializer.DeserializeAsync<Settings>(stream)
                ?? throw new InvalidDataException("Saved settings are empty.");
            if (settings.SchemaVersion is not (1 or 2)) throw new InvalidDataException("Saved settings use an unknown version.");
            foreach (var path in new[] { settings.CampaignDirectory, settings.CacheDirectory })
                if (!string.IsNullOrWhiteSpace(path) && !Path.IsPathFullyQualified(path))
                    throw new InvalidDataException("A saved folder is not an absolute path.");
            // The recent list is only a convenience: drop anything that is not a plain absolute path instead of failing.
            var recent = (settings.RecentCaches ?? []).Where(x => !string.IsNullOrWhiteSpace(x) && Path.IsPathFullyQualified(x)).Take(MaxRecent).ToArray();
            var language = settings.UiLanguage is UiText.English ? UiText.English : UiText.Spanish;
            return settings with { SchemaVersion = 2, RecentCaches = recent, UiLanguage = language };
        }
        catch (FileNotFoundException) { return new(2, null, null); }
        catch (DirectoryNotFoundException) { return new(2, null, null); }
    }

    public async Task SaveCampaignDirectoryAsync(string directory) => await UpdateAsync(settings => settings with { CampaignDirectory = directory });
    public async Task SaveCacheDirectoryAsync(string directory) => await UpdateAsync(settings => settings with
    {
        CacheDirectory = directory,
        RecentCaches = new[] { directory }.Concat((settings.RecentCaches ?? []).Where(x => !x.Equals(directory, StringComparison.OrdinalIgnoreCase))).Take(MaxRecent).ToArray()
    });
    public async Task<string> LoadUiLanguageAsync() => (await LoadAsync()).UiLanguage ?? UiText.Spanish;
    public async Task SaveUiLanguageAsync(string language) => await UpdateAsync(settings => settings with { UiLanguage = language == UiText.English ? UiText.English : UiText.Spanish });
    public async Task<string[]> LoadRecentCachesAsync() => (await LoadAsync()).RecentCaches ?? [];
    public const int MaxRecent = 8;

    // Serialize the complete read-modify-write operation across this shared store.
    // Atomic file replacement alone cannot preserve concurrent field updates.
    private async Task UpdateAsync(Func<Settings, Settings> update)
    {
        await updateGate.WaitAsync();
        try { await SaveAsync(update(await LoadAsync())); }
        finally { updateGate.Release(); }
    }

    private async Task SaveAsync(Settings settings)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(settingsPath))!;
        Directory.CreateDirectory(parent);
        var temporary = Path.Combine(parent, $"settings-{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(settings));
            File.Move(temporary, settingsPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private sealed record Settings(int SchemaVersion, string? CampaignDirectory, string? CacheDirectory = null, bool KeepRebuildData = true, bool InForgeChecks = true, bool BackupSaves = true,
        string? UiLanguage = UiText.Spanish, string[]? RecentCaches = null, bool PrecompileGraphics = false, bool ReleaseMenusOnExit = false, bool KeyFix = true);
}
