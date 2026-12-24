using System.ComponentModel;
using System.IO;
using H5SoloLauncher.Models;
using H5SoloLauncher.Services;

namespace H5SoloLauncher.ViewModels;

public sealed record CacheChoice(string Path, string Label);
public sealed record LanguageChoice(string Code, string Label);
/// <summary>One line of the start-up log: a step and whether it has finished.</summary>
public sealed record StartLogLine(string Text, bool Done)
{
    public string Mark => Done ? "✓" : "·";
}

/// <summary>
/// The simplified window: one status line, one Play button and a few short labels, in Spanish or English.
/// It only reads the existing view models and calls their existing actions; preparation and startup are unchanged.
/// </summary>
public sealed class LauncherScreen : INotifyPropertyChanged
{
    private readonly ILauncherSettingsStore settings;
    private readonly Func<DateTime> now;
    private readonly LearnedGraphics graphics;
    private string lastStep = string.Empty;
    private string mode = "Main";
    private int wizardStep = 1;
    private DateTime? preparingSince;
    private string uiLanguage = UiText.Spanish;
    private string[] recent = [];
    private DateTime? latestBackupOnDisk;

    public LauncherScreen(MainWindowViewModel main, ILauncherSettingsStore settings, Func<DateTime>? now = null, LearnedGraphics? graphics = null)
    {
        Main = main; this.settings = settings; this.now = now ?? (() => DateTime.Now); this.graphics = graphics ?? LearnedGraphics.ForCurrentUser();
        main.PropertyChanged += (_, _) => Refresh();
        main.Campaign.PropertyChanged += (_, _) => Refresh();
        if (main.Cache is not null) main.Cache.PropertyChanged += (_, _) => Refresh();
    }

    public MainWindowViewModel Main { get; }
    private CacheViewModel? Cache => Main.Cache;

    public async Task InitializeAsync()
    {
        uiLanguage = await settings.LoadUiLanguageAsync(); UiText.Language = uiLanguage;
        // The saved cache is listed right away, before startup has checked anything.
        savedCache = await settings.LoadCacheDirectoryAsync() ?? string.Empty;
        recent = await settings.LoadRecentCachesAsync();
        latestBackupOnDisk = LatestBackup(Cache?.BackupsFolder);
        UpdateCaches(); Refresh();
        await Main.InitializeAsync();
        recent = await settings.LoadRecentCachesAsync();
        UpdateCaches(); Refresh();
    }
    private string savedCache = string.Empty;
    private CacheChoice[] caches = [];
    private string listedFor = string.Empty;

    // ---- Fixed labels (all from UiText so the language option covers them) ----
    public string Title => UiText.T("Title");
    public string WindowTitle => $"{Title} · {LauncherVersion.ReleaseName}";
    public string VersionText => UiText.F("Version", LauncherVersion.Display);
    public string CacheLabel => UiText.T("Cache");
    public string VoicesLabel => UiText.T("Voices");
    public string BackupLabel => UiText.T("LastBackup");
    public string NewCacheText => UiText.T("NewCache");
    public string OptionsText => UiText.T("Options");
    public string OpenBackupsText => UiText.T("OpenBackups");
    public string CopyDetailsText => UiText.T("CopyDetails");
    public string BackText => UiText.T("Back");
    public string OpenLanguagesText => UiText.T("OpenLanguages");
    public string PlayAnywayText => UiText.T("PlayAnyway");
    public string CloseText => UiText.T("Close");
    public string StoreText => UiText.T("StoreHalo");
    // XAML binds short labels as Text[Key]; the window refreshes every binding when the language changes.
    public UiTexts Text { get; } = new();

    // ---- Views ----
    public bool IsMain => mode == "Main";
    public bool IsOptions => mode == "Options";
    public bool IsWizard => mode == "Wizard";
    public void ShowMain() { mode = "Main"; Refresh(); }
    public void ShowOptions() { mode = "Options"; Refresh(); _ = Main.CheckDeferredDumpAsync(); }
    public void ShowWizard() { mode = "Wizard"; wizardStep = 1; Refresh(); _ = Main.CheckDeferredDumpAsync(); }

    // ---- Cache, voices, backup rows ----
    /// <summary>
    /// The current cache (or the saved one while startup restores it) first, then other caches used before that still
    /// exist. Built only when the current cache or the saved list changes, so an open list is not reset by progress.
    /// </summary>
    public IReadOnlyList<CacheChoice> Caches => caches;
    private string CurrentCache => Cache is { HasDirectory: true } c ? c.Directory : savedCache;
    private void UpdateCaches()
    {
        var current = CurrentCache;
        var others = recent.Where(x => !x.Equals(current, StringComparison.OrdinalIgnoreCase) && Exists(x));
        caches = new[] { current }.Concat(others).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(x => new CacheChoice(x, Short(x))).ToArray();
        listedFor = current;
    }
    private static bool Exists(string path) { try { return System.IO.Directory.Exists(path); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; } }
    public CacheChoice? SelectedCache
    {
        get => caches.FirstOrDefault(x => x.Path.Equals(CurrentCache, StringComparison.OrdinalIgnoreCase));
        set { if (value is not null && Cache is not null && !value.Path.Equals(Cache.Directory, StringComparison.OrdinalIgnoreCase)) _ = ChooseCacheAsync(value.Path); }
    }
    public bool CanChangeCache => Cache?.CanChoose == true && !IsBusy && !Main.IsInitializing;
    public async Task ChooseCacheAsync(string path)
    {
        if (Cache is null || !Cache.CanChoose) return;
        await Cache.ChooseAsync(path); recent = await settings.LoadRecentCachesAsync(); UpdateCaches(); Refresh();
        if (!Cache.HasPreparedCache) await Main.CheckDeferredDumpAsync(); // preparing needs the checked dump
    }

    public string VoicesText => UiText.VoiceName(Cache?.VoiceLanguage);
    public string BackupText
    {
        get
        {
            if (Cache is null || !Cache.BackupEnabled) return UiText.T("BackupOff");
            var at = Cache.LastBackupAt ?? latestBackupOnDisk;
            return at is null ? UiText.T("NoBackup") : UiText.When(at.Value, now());
        }
    }

    // ---- Status line ----
    private bool IsBusy => Cache?.IsBusy == true || Main.IsChecking || Main.Campaign.IsChecking;
    public string Status => StatusAndSub().Status;
    public string Sub => StatusAndSub().Sub;
    private (string Status, string Sub) StatusAndSub()
    {
        if (Main.IsChecking) return (UiText.T("StatusChecking"), string.Empty);
        if (Main.IsInitializing)
            return Cache is { HasPreparedCache: true } ? (UiText.T("StatusReady"), UiText.T("SubCheckingDump")) : (UiText.T("StatusLoading"), string.Empty);
        if (Main.ForgeStatus is ForgeCheckStatus.NotInstalled) return (UiText.T("StatusNoForge"), UiText.T("SubNoForge"));
        if (Main.ForgeStatus is ForgeCheckStatus.NeedsAttention or ForgeCheckStatus.CheckFailed) return (UiText.T("StatusForgeProblem"), UiText.T("SubForgeProblem"));
        var cache = Cache;
        if (cache is null) return (UiText.T("StatusNoCache"), string.Empty);
        if (cache.IsBackingUp) return (UiText.T("StatusBackingUp"), string.Empty);
        if (cache.IsWatching) return (UiText.T("StatusInGame"), UiText.T("SubInGame"));
        if (cache.IsPlaying) return (Step(UiText.PlayStep(cache.ProgressStage), UiText.T("StatusStarting")), string.Empty);
        if (cache.IsPreparing) return (Step(UiText.PrepareStep(cache.ProgressStage), UiText.T("StatusPreparing")), UiText.T("SubPreparing"));
        if (cache.IsBusy) return (UiText.T("StatusStarting"), string.Empty);
        if (cache.Problem is { } problem) { var (message, hint) = UiText.Problem(problem.Code); return (message, hint); }
        switch (cache.StartState)
        {
            case "Ready": return (UiText.T("StatusInGame"), UiText.T("SubInGame"));
            case "Exited" when cache.StartCode == "MISSION_LEFT": return (UiText.T("StatusMissionLeft"), UiText.T("SubMissionLeft"));
            case "Exited": return (UiText.T("StatusClosed"), string.Empty);
            case "Detached": return (UiText.T("StatusStopped"), string.Empty);
            case "Paused": return (UiText.T("StatusPaused"), UiText.T("SubPaused"));
        }
        if (!cache.HasDirectory) return (UiText.T("StatusNoCache"), string.Empty);
        if (!cache.HasPreparedCache) return (UiText.T("StatusNeedsPrepare"), UiText.T("SubNeedsPrepare"));
        return (UiText.T("StatusReady"), string.Empty);
    }
    // Worker stages that have no short name keep the last known step instead of showing English text.
    private string Step((string Text, int Index, int Count)? step, string fallback)
    {
        if (step is { } known) lastStep = known.Text;
        return lastStep.Length > 0 ? lastStep + "…" : fallback;
    }
    public bool HasSub => Sub.Length > 0;

    // ---- Start-up log ("Bitácora", 29/11): the steps of the current Play, oldest first, the running one last ----
    private readonly List<string> startSteps = [];
    private bool wasPlaying;
    private void TrackStart()
    {
        var playing = Cache?.IsPlaying == true;
        if (playing && !wasPlaying) startSteps.Clear(); // a new Play starts a new log
        wasPlaying = playing;
        if (playing && UiText.PlayStep(Cache!.ProgressStage) is { } step && (startSteps.Count == 0 || startSteps[^1] != step.Text)) startSteps.Add(step.Text);
    }
    public IReadOnlyList<StartLogLine> StartLog =>
        startSteps.Select((text, index) => new StartLogLine(text, index < startSteps.Count - 1 || Cache?.IsPlaying != true)).ToArray();
    /// <summary>Shown while Forge starts and while playing; a failed start shows its problem instead.</summary>
    public bool HasStartLog => startSteps.Count > 0 && (Cache?.IsPlaying == true || Cache?.IsWatching == true || Cache?.StartState == "Ready");
    public bool ShowProgress => Cache?.IsWorking == true || Main.IsChecking;
    public bool ProgressIndeterminate => Cache?.IsIndeterminate != false;
    public double Percent => Cache?.Percent ?? 0;

    // ---- Problem and warnings ----
    public bool HasProblem => !IsBusy && Cache?.Problem is not null;
    public bool ShowStoreButton => !IsBusy && (Main.NeedsHaloApp || Cache?.Problem?.Code == "HALO_APP_MISSING");
    public bool HasLanguageWarning => Cache?.HasLanguageWarning == true;
    public string LanguageWarning => UiText.F("WarnLanguage", UiText.VoiceName(Cache?.VoiceLanguage));
    public string LanguageWarningHint => UiText.F("WarnLanguageHint", UiText.VoiceName(Cache?.VoiceLanguage));

    // ---- Buttons ----
    public string PlayText => Cache switch
    {
        null => UiText.T("Play"),
        { IsWatching: true } => UiText.T("Playing"),
        { IsBusy: true } => UiText.T("Starting"),
        { HasPreparedCache: false } => UiText.T("PrepareAndPlay"),
        _ => UiText.T("Play")
    };
    public bool CanPlay => Cache?.CanPrimary == true && !Main.IsStartingForge && !Main.IsInitializing;
    public bool CanCancel => Cache?.CanPause == true;
    public string CancelText => Cache?.IsWatching == true ? UiText.T("StopWatching") : Cache?.IsPreparing == true ? UiText.T("WizPause") : UiText.T("Cancel");

    // ---- Options ----
    public bool BackupSaves { get => Cache?.BackupSavesBeforePlay ?? true; set { if (Cache is not null) Cache.BackupSavesBeforePlay = value; } }
    public bool InForgeChecks { get => Cache?.InForgeChecks ?? true; set { if (Cache is not null) Cache.InForgeChecks = value; } }
    public bool PrecompileGraphics { get => Cache?.PrecompileGraphics ?? false; set { if (Cache is not null) Cache.PrecompileGraphics = value; } }
    public bool ReleaseMenusOnExit { get => Cache?.ReleaseMenusOnExit ?? true; set { if (Cache is not null) Cache.ReleaseMenusOnExit = value; } }
    public bool KeyFix { get => Cache?.KeyFix ?? false; set { if (Cache is not null) Cache.KeyFix = value; } }
    public string GraphicsText { get; private set; } = string.Empty;
    public void ClearLearnedGraphics()
    {
        GraphicsText = graphics.Clear() switch
        {
            LearnedGraphics.ClearResult.Cleared => UiText.T("GraphicsCleared"),
            LearnedGraphics.ClearResult.Nothing => UiText.T("GraphicsNone"),
            LearnedGraphics.ClearResult.ForgeOpen => UiText.T("GraphicsForgeOpen"),
            _ => UiText.T("GraphicsFailed")
        };
        Refresh();
    }
    public bool KeepRebuildData { get => Cache?.KeepRebuildData ?? false; set { if (Cache is not null) { _ = Cache.SetKeepRebuildDataAsync(value); Refresh(); } } }
    /// <summary>What keeping the rebuild data costs: the measured size in this cache, or the usual size before preparing.</summary>
    public string KeepHint
    {
        get
        {
            var bytes = Cache?.RebuildDataBytes ?? 0;
            if (bytes >= 1_000_000_000L)
                return UiText.F(KeepRebuildData ? "OptKeepHintHas" : "OptKeepHintFree", (int)Math.Round(bytes / 1_000_000_000.0));
            return UiText.F("OptKeepHint", RebuildDataGb, PlayableGb);
        }
    }
    public bool CanForgetVerifiedFiles => Cache?.CanForgetVerifiedFiles == true;
    public IReadOnlyList<LanguageChoice> UiLanguages => [new(UiText.Spanish, "Español"), new(UiText.English, "English")];
    public LanguageChoice SelectedUiLanguage
    {
        get => UiLanguages.First(x => x.Code == uiLanguage);
        set { if (value is null || value.Code == uiLanguage) return; uiLanguage = value.Code; UiText.Language = value.Code; _ = settings.SaveUiLanguageAsync(value.Code); Refresh(); }
    }
    public string DumpText => Main.Campaign.HasDirectory ? Main.Campaign.Directory : UiText.T("OptNone");

    // ---- Wizard ----
    public int WizardStep => wizardStep;
    public string WizardStepText => UiText.F("WizStep", wizardStep);
    public string WizardText => wizardStep switch
    {
        1 => UiText.T("Wiz1"), 2 => UiText.T("Wiz2"), 3 => UiText.T("Wiz3"), _ => UiText.T("Wiz4")
    };
    public bool WizardOnDump => wizardStep == 1;
    public bool WizardOnCache => wizardStep == 2;
    public bool WizardOnVoices => wizardStep == 3;
    public bool WizardOnPrepare => wizardStep == 4;
    public bool WizardBeforePrepare => wizardStep < 4;
    public bool WizardNeedsForge => Main.ForgeStatus is not ForgeCheckStatus.Installed;
    public string DumpState => Main.Campaign.IsChecking ? UiText.T("StatusChecking") : Main.Campaign.IsRecognized ? UiText.T("DumpOk") : Main.Campaign.HasDirectory ? UiText.T("DumpBad") : string.Empty;
    // Measured on the es-MX "arreglos" cache, 07/12/2026: game 63.3 GiB (~68 GB) + rebuild data 82.1 GiB (~88 GB).
    // The rebuild data is written during preparation and only removed after it, so the free space needed to prepare is
    // the same either way; the option only changes what the cache keeps afterwards.
    public const int PlayableGb = 68, RebuildDataGb = 88;
    public int NeededGb => 165;
    public int FinalGb => KeepRebuildData ? PlayableGb + RebuildDataGb : PlayableGb;
    public string SpaceText => Cache is { HasDirectory: true } c ? UiText.F("Wiz2Space", NeededGb, (int)(c.FreeBytes / 1_000_000_000), FinalGb) : string.Empty;
    public bool LowSpace => Cache is { HasDirectory: true } c && c.FreeBytes < NeededGb * 1_000_000_000L;
    public IReadOnlyList<LanguageChoice> Voices => (Cache?.Languages ?? []).Select(x => new LanguageChoice(x, UiText.VoiceName(x))).ToArray();
    public LanguageChoice? SelectedVoice
    {
        get => Voices.FirstOrDefault(x => x.Code == Cache?.SelectedLanguage);
        set { if (value is not null && Cache is not null) Cache.SelectedLanguage = value.Code; }
    }
    public bool CanWizardNext => wizardStep switch
    {
        1 => Main.Campaign.IsRecognized && !WizardNeedsForge,
        2 => Cache is { HasDirectory: true } && !LowSpace,
        3 => SelectedVoice is not null,
        _ => false
    };
    public void WizardNext() { if (CanWizardNext) { wizardStep++; Refresh(); } }
    public void WizardBack() { if (wizardStep > 1 && Cache?.IsBusy != true) { wizardStep--; Refresh(); } else ShowMain(); }
    public bool CanWizardPrepare => wizardStep == 4 && Cache?.CanPrepare == true;
    public Task WizardPrepareAsync()
    {
        if (!CanWizardPrepare || Cache is null) return Task.CompletedTask;
        preparingSince = now(); lastStep = string.Empty; Refresh();
        return Cache.PrepareAsync();
    }
    public string ElapsedText => preparingSince is { } since && Cache?.IsPreparing == true ? UiText.F("WizElapsed", (now() - since).ToString(@"h\:mm\:ss")) : string.Empty;
    public string WizardResult => Cache is { IsPreparing: false, PrepareState: "Ready" } ? UiText.T("WizDone") : string.Empty;

    // ---- Helpers ----
    public static string Short(string path)
    {
        // Keep the drive and the last two folders, e.g. "D:\Halo5Cache\…\h5sololauncher-cache".
        var parts = path.TrimEnd('\\').Split('\\');
        return parts.Length <= 4 ? path : $"{parts[0]}\\{parts[1]}\\…\\{parts[^2]}\\{parts[^1]}";
    }

    /// <summary>The newest backup folder (yyyyMMdd-HHmmss[-n]) in the backups folder, if any.</summary>
    public static DateTime? LatestBackup(string? folder)
    {
        try
        {
            if (string.IsNullOrEmpty(folder) || !System.IO.Directory.Exists(folder)) return null;
            return System.IO.Directory.EnumerateDirectories(folder).Select(Path.GetFileName)
                .Select(name => DateTime.TryParseExact(name?.Length >= 15 ? name[..15] : name, "yyyyMMdd-HHmmss", null, System.Globalization.DateTimeStyles.None, out var at) ? at : (DateTime?)null)
                .Where(x => x is not null).Max();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    public void Refresh() { TrackStart(); PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty)); }
    public void RefreshTimer() { if (Cache?.IsPreparing == true) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ElapsedText))); }
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Indexer over <see cref="UiText"/> for XAML bindings such as Text[OptBackups].</summary>
public sealed class UiTexts
{
    public string this[string key] => UiText.T(key);
}
