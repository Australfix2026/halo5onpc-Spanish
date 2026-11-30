using System.Text.Json;
using H5SoloLauncher.Core;
using H5SoloLauncher.Core.Preparation;
using H5SoloLauncher.Core.Runtime;
using H5SoloLauncher.Services;
using H5SoloLauncher.ViewModels;
using Xunit;

namespace H5SoloLauncher.Tests;

/// <summary>Language warning, save backup and version checks that run before Play starts Forge.</summary>
public sealed class PlayPreflightTests
{
    private static async Task<CacheViewModel> Model(IndexFixture fixture, Worker worker, string[]? windowsLanguages, Backup? backup, string settingsName = "settings.json")
    {
        var model = new CacheViewModel(new LauncherSettingsStore(Path.Combine(fixture.Destination, settingsName)), worker,
            windowsLanguages is null ? null : new Languages(windowsLanguages), backup);
        model.Configure(fixture.Root, string.Empty, true, "installed-test-package");
        await model.ChooseAsync(fixture.Destination);
        model.SelectedLanguage = "Spanish(Mexico)";
        return model;
    }

    [Fact]
    public async Task MismatchedWindowsLanguageWarnsBeforeAnythingStartsForge()
    {
        using var fixture = new IndexFixture(); var worker = new Worker(); var backup = new Backup();
        var model = await Model(fixture, worker, ["en-US", "es-MX"], backup);
        await model.PrimaryAsync();
        Assert.Empty(worker.Calls); Assert.Equal(0, backup.Calls);
        Assert.True(model.HasLanguageWarning);
        Assert.Contains("Español (México)", model.LanguageWarningTitle);
        Assert.Contains("en-US", model.LanguageWarningMessage); Assert.Contains("es-MX", model.LanguageWarningMessage);
        Assert.Contains("Mismatch", model.PreflightDetails);
        Assert.True(model.CanPrimary); // Not blocked for good: the user can fix Windows and press Play again.
        model.DismissLanguageWarning(); Assert.False(model.HasLanguageWarning);
    }

    [Fact]
    public async Task ContinueAnywayPlaysOnceAndRecordsTheOverride()
    {
        using var fixture = new IndexFixture(); var worker = new Worker(); var backup = new Backup();
        var model = await Model(fixture, worker, ["en-US"], backup);
        await model.PrimaryAsync(); Assert.True(model.HasLanguageWarning);
        await model.ContinueDespiteLanguageAsync();
        Assert.Equal(new[] { "prepare", "play" }, worker.Calls); Assert.False(model.HasLanguageWarning);
        var preflight = worker.PlayRequest!.Preflight!;
        Assert.Equal("Mismatch", preflight.LanguageCheck); Assert.True(preflight.ContinuedDespiteLanguage);
        Assert.Equal("en-US", preflight.WindowsLanguage); Assert.Equal("es-MX", preflight.ExpectedWindowsLanguage);
        await model.PrimaryAsync(); // The next Play checks again.
        Assert.True(model.HasLanguageWarning); Assert.Equal(new[] { "prepare", "play" }, worker.Calls);
    }

    [Fact]
    public async Task MatchingLanguageBacksUpThenPlaysAndLogsBothThroughThePlayRequest()
    {
        using var fixture = new IndexFixture(); var worker = new Worker(); var backup = new Backup();
        var model = await Model(fixture, worker, ["es-MX", "en-US"], backup);
        await model.PrimaryAsync();
        Assert.False(model.HasLanguageWarning);
        Assert.Equal(1, backup.Calls); Assert.True(backup.CalledBeforeWorker(worker));
        Assert.Equal(new[] { "prepare", "play" }, worker.Calls);
        var preflight = worker.PlayRequest!.Preflight!;
        Assert.Equal("Match", preflight.LanguageCheck); Assert.False(preflight.ContinuedDespiteLanguage);
        Assert.Equal("Saved", preflight.Backup); Assert.Equal(@"C:\backups\20261125-100000", preflight.BackupPath);
        Assert.StartsWith("0.14.0-es.1", preflight.LauncherVersion);
        Assert.Contains(@"C:\backups\20261125-100000", model.BackupStatus);
        Assert.Contains("Save backup: Saved", model.Details);
    }

    [Fact]
    public async Task FailedBackupWarnsButNeverStopsPlay()
    {
        using var fixture = new IndexFixture(); var worker = new Worker();
        var backup = new Backup { Result = new("Failed", "Campaign saves could not be backed up: disk full", Details: "IOException") };
        var model = await Model(fixture, worker, ["es-MX"], backup);
        await model.PrimaryAsync();
        Assert.Equal(new[] { "prepare", "play" }, worker.Calls);
        Assert.Equal("Failed", worker.PlayRequest!.Preflight!.Backup);
        Assert.Contains("Backup warning", model.BackupStatus); Assert.Contains("Play continued", model.BackupStatus);

        var throwing = new Backup { Throws = true }; var second = new Worker();
        using var other = new IndexFixture();
        var model2 = await Model(other, second, ["es-MX"], throwing);
        await model2.PrimaryAsync();
        Assert.Equal(new[] { "prepare", "play" }, second.Calls);
        Assert.Equal("Failed", second.PlayRequest!.Preflight!.Backup);
    }

    [Fact]
    public async Task BackupCheckboxDefaultsOnIsRememberedAndSkipsTheCopyWhenOff()
    {
        using var fixture = new IndexFixture(); var worker = new Worker(); var backup = new Backup();
        var model = await Model(fixture, worker, ["es-MX"], backup);
        Assert.True(model.BackupSavesBeforePlay);
        model.BackupSavesBeforePlay = false;
        var store = new LauncherSettingsStore(Path.Combine(fixture.Destination, "settings.json"));
        // Wait for the write itself: polling raced with the atomic replace of settings.json and failed under load.
        await model.BackupSettingSaved;
        Assert.False(await store.LoadBackupSavesAsync());
        await model.PrimaryAsync();
        Assert.Equal(0, backup.Calls); Assert.Equal("Off", worker.PlayRequest!.Preflight!.Backup);
        Assert.Contains("off", model.BackupStatus);

        var restored = new CacheViewModel(store, worker, new Languages(["es-MX"]), backup);
        await restored.RestoreAsync(); Assert.False(restored.BackupSavesBeforePlay);
    }

    [Fact]
    public async Task UnreadableLanguageListDoesNotBlockPlay()
    {
        using var fixture = new IndexFixture(); var worker = new Worker();
        var model = new CacheViewModel(new LauncherSettingsStore(Path.Combine(fixture.Destination, "settings.json")), worker, new Languages(null), null);
        model.Configure(fixture.Root, string.Empty, true, "installed-test-package"); await model.ChooseAsync(fixture.Destination);
        await model.PrimaryAsync();
        Assert.Equal(new[] { "prepare", "play" }, worker.Calls);
        Assert.Equal("Unknown", worker.PlayRequest!.Preflight!.LanguageCheck);
        Assert.Equal("Off", worker.PlayRequest.Preflight.Backup);
    }

    [Fact]
    public void PreflightSurvivesTheWorkerPipeFormat()
    {
        var request = new CampaignPlayRequest(new("", @"D:\cache", @"F:\Forge", "pkg", "Spanish(Mexico)"), "id",
            new("0.12.0-es.1+local.1", "Mismatch", "en-US", "es-MX", true, "Saved", @"C:\b\1", "ok"));
        var copy = JsonSerializer.Deserialize<WorkerMessage>(JsonSerializer.Serialize(new WorkerMessage("play", PlayRequest: request)))!.PlayRequest!;
        Assert.Equal(request.Preflight, copy.Preflight);
        var legacy = JsonSerializer.Deserialize<CampaignPlayRequest>("""{"Locations":{"SourceRoot":"","CacheRoot":"D:\\c","ForgeRoot":"","PackageFullName":"p"},"PreparedId":"x"}""")!;
        Assert.Null(legacy.Preflight);
    }

    private sealed class Languages(string[]? values) : IUserLanguageSource
    {
        public IReadOnlyList<string> PreferredLanguages() => values ?? throw new UnauthorizedAccessException("registry unavailable");
    }

    private sealed class Backup : ISaveBackupService
    {
        public int Calls; public bool Throws; public long At;
        public SaveBackupResult Result { get; init; } = new("Saved", "Campaign saves backed up (3 files, 0.1 MiB).", @"C:\backups\20261125-100000", 3, 100);
        public Task<SaveBackupResult> BackupAsync(CancellationToken cancellation = default)
        {
            Calls++; At = System.Diagnostics.Stopwatch.GetTimestamp();
            return Throws ? Task.FromException<SaveBackupResult>(new IOException("unexpected")) : Task.FromResult(Result);
        }
        public bool CalledBeforeWorker(Worker worker) => At != 0 && At < worker.FirstCallAt;
    }

    private sealed class Worker : IIndexWorker, IPreparationWorker, ICampaignPlayWorker
    {
        public List<string> Calls { get; } = [];
        public long FirstCallAt;
        public CampaignPlayRequest? PlayRequest { get; private set; }
        private void Call(string name) { if (Calls.Count == 0) FirstCallAt = System.Diagnostics.Stopwatch.GetTimestamp(); Calls.Add(name); }
        public Task<IndexResult> RunAsync(IndexRequest request, IProgress<IndexProgress> progress, CancellationToken cancellation) => throw new NotSupportedException();
        public Task<PreparationResult> PrepareAsync(PrepareRequest request, IProgress<IndexProgress> progress, CancellationToken cancellation)
        { Call("prepare"); return Task.FromResult(new PreparationResult("Ready", "Ready", "Prepared", PreparedId: new string('F', 64))); }
        public Task<CampaignPlayResult> PlayAsync(CampaignPlayRequest request, IProgress<IndexProgress> progress, CancellationToken cancellation)
        { Call("play"); PlayRequest = request; return Task.FromResult(new CampaignPlayResult("Ready", "Solo", "Choose a mission")); }
    }
}
