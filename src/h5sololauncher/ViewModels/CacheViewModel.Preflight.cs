using H5SoloLauncher.Core.Planning;
using H5SoloLauncher.Core.Runtime;
using H5SoloLauncher.Services;

namespace H5SoloLauncher.ViewModels;

/// <summary>Checks made before Play starts Forge: Windows language versus the cache's voices, and the save backup.</summary>
public sealed partial class CacheViewModel
{
    private bool backupSaves = true;
    private bool continuedDespiteLanguage;
    private LanguageCheckResult? languageCheck, languageWarning;
    private SaveBackupResult? lastBackup;

    public bool IsBackingUp { get; private set; }
    /// <summary>The latest save of the backup checkbox to settings.json.</summary>
    public Task BackupSettingSaved { get; private set; } = Task.CompletedTask;

    /// <summary>Back up Forge's saved data before every Play. On by default and remembered in settings.json.</summary>
    public bool BackupSavesBeforePlay
    {
        get => backupSaves;
        set
        {
            if (backupSaves == value) return;
            backupSaves = value; Refresh();
            // Kept so callers can wait for the write; reading settings.json while it is being replaced can fail.
            BackupSettingSaved = settings.SaveBackupSavesAsync(value);
        }
    }

    public bool HasLanguageWarning => languageWarning is not null && !IsBusy;
    public string LanguageWarningTitle => languageWarning is null ? string.Empty
        : $"Windows language doesn’t match this cache’s voices ({languageWarning.ExpectedDisplayName}).";
    public string LanguageWarningMessage => languageWarning is null ? string.Empty
        : $"Forge uses the first language in Windows Settings > Time & Language > Language. It is {languageWarning.FirstWindowsLanguage}, " +
          $"but this cache needs {languageWarning.Accepted} first, for example {languageWarning.ExpectedDisplayName} ({languageWarning.ExpectedTag}), or campaign audio fails during startup.\n" +
          "Move such a language to the top, sign out of Windows (or restart Forge if it is open), then press Play again. " +
          "If you are sure this is a false alarm, continue anyway.";

    public string BackupStatus => !backupSaves ? "Save backups before Play are off."
        : lastBackup is null ? "Forge’s saves are copied to " + (saveBackup is CampaignSaveBackup local ? local.BackupsRoot : "the backups folder") + " before Play (last 5 kept)."
        : lastBackup.State switch
        {
            "Saved" => $"Last backup: {lastBackup.Path}",
            "Partial" => $"Last backup (incomplete): {lastBackup.Path}\n{lastBackup.Message} Play continued.",
            "Skipped" => "Last backup skipped: " + lastBackup.Message,
            _ => "Backup warning: " + lastBackup.Message + " Play continued."
        };

    public string PreflightDetails =>
        $"Launcher version: {LauncherVersion.Informational}\n" +
        $"Windows language check: {languageCheck?.Summary ?? "not run yet"}{(continuedDespiteLanguage ? " (continued anyway)" : string.Empty)}\n" +
        $"Save backup: {(!backupSaves ? "Off" : lastBackup is null ? "not run yet" : $"{lastBackup.State}. {lastBackup.Message} {lastBackup.Path}")}\n" +
        (lastBackup?.Details is null ? string.Empty : lastBackup.Details + "\n");

    private string PlayLanguage => string.IsNullOrEmpty(SelectedLanguage) ? CampaignLanguages.Default : SelectedLanguage;

    /// <summary>Returns false (and shows the warning) when Windows lists another language first. Unreadable lists never block Play.</summary>
    private bool LanguageReadyForPlay()
    {
        continuedDespiteLanguage = false; // Every Play checks again; "Continue anyway" applies to one start only.
        if (userLanguages is null) { languageCheck = null; languageWarning = null; return true; }
        IReadOnlyList<string?> preferred;
        try { preferred = [.. userLanguages.PreferredLanguages()]; }
        catch (Exception error) when (error is not OutOfMemoryException) { preferred = []; }
        languageCheck = WindowsLanguageCheck.Compare(PlayLanguage, preferred);
        if (languageCheck.IsMismatch && !continuedDespiteLanguage) { languageWarning = languageCheck; Refresh(); return false; }
        languageWarning = null; Refresh();
        return true;
    }

    /// <summary>"Continue anyway": starts Play once despite the warning. The next Play checks again.</summary>
    public Task ContinueDespiteLanguageAsync()
    {
        if (languageWarning is null || !CanPrimary) return Task.CompletedTask;
        continuedDespiteLanguage = true; languageWarning = null;
        active = PrepareAndPlayAsync(); return active;
    }

    public void DismissLanguageWarning() { languageWarning = null; Refresh(); }

    private async Task BackupBeforePlayAsync()
    {
        if (!backupSaves || saveBackup is null) return;
        IsBusy = true; IsBackingUp = true; progress = null; Refresh();
        try { lastBackup = await saveBackup.BackupAsync(); }
        catch (Exception error) { lastBackup = new("Failed", "Campaign saves could not be backed up: " + error.Message, Details: error.ToString()); }
        finally { IsBusy = false; IsBackingUp = false; Refresh(); }
    }

    private PlayPreflight Preflight() => new(LauncherVersion.Informational,
        languageCheck?.State ?? "NotChecked", languageCheck?.FirstWindowsLanguage, languageCheck?.ExpectedTag, continuedDespiteLanguage,
        !backupSaves || saveBackup is null ? "Off" : lastBackup?.State ?? "NotRun", lastBackup?.Path, lastBackup?.Message);
}
