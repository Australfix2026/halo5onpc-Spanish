namespace H5SoloLauncher.ViewModels;

/// <summary>Read-only state for the simplified window. It exposes what the existing flow already tracks; it changes none of it.</summary>
public sealed partial class CacheViewModel
{
    /// <summary>The worker's current stage text while preparing or starting, or null.</summary>
    public string? ProgressStage => IsBusy ? progress?.Stage : null;
    public bool HasPreparedCache => preparedId is not null;
    /// <summary>Voice language of the selected cache (or the one chosen for preparing).</summary>
    public string VoiceLanguage => SelectedLanguage;
    /// <summary>State of the last start: "Ready", "Exited", "Detached", "Paused", "Failed" or null.</summary>
    public string? StartState => playResult?.State;
    /// <summary>Code of the last start's result (e.g. "MISSION_LEFT" when Forge was closed after leaving a mission), or null.</summary>
    public string? StartCode => playResult?.Code;
    /// <summary>State of the last preparation: "Ready", "Paused", "Failed" or null.</summary>
    public string? PrepareState => preparation?.State;

    /// <summary>The error that needs the player's attention, from the last start, preparation or folder check.</summary>
    public (string Code, string Message)? Problem =>
        playResult is { State: "Failed" } p ? (p.Code ?? "CAMPAIGN_PLAY_FAILED", p.Message) :
        preparation is { State: "Failed" } q ? (q.Code ?? "PREPARATION_FAILED", q.Message) :
        result is { State: "Failed" } r ? (r.Code ?? "CACHE_FAILED", r.Message ?? string.Empty) : null;

    // "Directory" is this view model's cache folder property, so the file system type is named in full.
    public DateTime? LastBackupAt => lastBackup is { State: "Saved" or "Partial", Path: { } path } && System.IO.Directory.Exists(path) ? System.IO.Directory.GetCreationTime(path) : null;
    public string? LastBackupState => lastBackup?.State;
    public bool BackupEnabled => backupSaves;
    public string BackupsFolder => saveBackup is Services.CampaignSaveBackup local ? local.BackupsRoot : string.Empty;
}
