using H5SoloLauncher.Core;
using H5SoloLauncher.Core.Preparation;
using H5SoloLauncher.Core.Runtime;
using H5SoloLauncher.Models;
using H5SoloLauncher.Services;
using H5SoloLauncher.ViewModels;
using Xunit;

namespace H5SoloLauncher.Tests;

/// <summary>The simplified window's texts and states. UiText.Language is global, so these tests share one collection.</summary>
[Collection("UiText")]
public sealed class LauncherScreenTests : IDisposable
{
    public LauncherScreenTests() => UiText.Language = UiText.Spanish;
    public void Dispose() => UiText.Language = UiText.Spanish;

    [Fact]
    public void EveryTextExistsInBothLanguages() => Assert.All(UiText.Keys, key => Assert.True(UiText.HasBoth(key), key));

    [Theory]
    [InlineData("Starting Forge", "Abriendo Forge (3 de 9)")]
    [InlineData("Waiting for Forge's title screen", "Abriendo Forge (3 de 9)")]
    [InlineData("Registering campaign audio", "Preparando gráficos y sonido (8 de 9)")]
    [InlineData("Opening Solo", "Abriendo Solo (9 de 9)")]
    public void StartStagesBecomeShortSpanishSteps(string stage, string text) => Assert.Equal(text, UiText.PlayStep(stage)!.Value.Text);

    [Fact]
    public void UnknownStagesKeepThePreviousStep()
    {
        Assert.Null(UiText.PlayStep("Something new from the worker"));
        Assert.Null(UiText.PlayStep(null));
        Assert.Equal("Armando los módulos del juego (8 de 10)", UiText.PrepareStep("Building game modules")!.Value.Text);
        UiText.Language = UiText.English;
        Assert.Equal("Starting Forge (3 of 9)", UiText.PlayStep("Starting Forge")!.Value.Text);
    }

    [Theory]
    [InlineData("CAMPAIGN_AUDIO_LANGUAGE", "Forge se abrió con otro idioma de voces.")]
    [InlineData("HALO_APP_MISSING", "Falta la app Halo, que Forge necesita para abrir.")]
    [InlineData("CAMPAIGN_SESSION_INCOMPLETE", "Forge quedó a medias.")]
    [InlineData("CACHE_NEEDS_SPACE", "No hay espacio suficiente en el disco de la caché.")]
    [InlineData("CACHE_DAMAGED", "La caché está incompleta o cambió.")]
    // YouTube report 04/12: these all ended in the generic "No se pudo abrir la campaña".
    [InlineData("FORGE_SIGN_IN_REQUIRED", "Forge no pasó de la pantalla de inicio.")]
    [InlineData("FORGE_TITLE_WAIT", "Forge no pasó de la pantalla de inicio.")]
    [InlineData("FORGE_TITLE_ENTRY", "Forge no pasó de la pantalla de inicio.")]
    [InlineData("FORGE_TITLE_ENTRY_FAILED", "Forge no pasó de la pantalla de inicio.")]
    [InlineData("FORGE_LOCAL_STATE_MISSING", "Forge no pasó de la pantalla de inicio.")]
    [InlineData("HALO_START_TIMEOUT", "La app Halo no abrió Forge.")]
    [InlineData("HALO_ACTIVATION_FAILED", "La app Halo no abrió Forge.")]
    [InlineData("HALO_LAUNCH_REQUEST_FAILED", "La app Halo no abrió Forge.")]
    [InlineData("HALO_DISCOVERY_FAILED", "La app Halo no abrió Forge.")]
    [InlineData("HALO_BRIDGE_FAILED", "Algo bloqueó al launcher dentro de Forge.")]
    [InlineData("HALO_BRIDGE_MISSING", "Algo bloqueó al launcher dentro de Forge.")]
    [InlineData("FORGE_ATTACH_DENIED", "Algo bloqueó al launcher dentro de Forge.")]
    [InlineData("FORGE_READER_LOAD_FAILED", "Algo bloqueó al launcher dentro de Forge.")]
    [InlineData("FORGE_READER_TIMEOUT", "Algo bloqueó al launcher dentro de Forge.")]
    [InlineData("FORGE_READER_CRASHED", "Algo bloqueó al launcher dentro de Forge.")]
    [InlineData("FORGE_MULTIPLE_PROCESSES", "Forge quedó a medias.")]
    [InlineData("FORGE_LAUNCH_BUSY", "Forge quedó a medias.")]
    [InlineData("FORGE_SESSION_PENDING", "Forge quedó a medias.")]
    [InlineData("FORGE_PROCESS_CHANGED", "Forge quedó a medias.")]
    [InlineData("FORGE_EXITED_DURING_STARTUP", "Forge quedó a medias.")]
    [InlineData("FORGE_EXITED_UNEXPECTEDLY", "Forge quedó a medias.")]
    [InlineData("CAMPAIGN_MENU_TIMEOUT", "Forge quedó a medias.")]
    [InlineData("CAMPAIGN_MENU_FAILED", "Forge quedó a medias.")]
    [InlineData("CAMPAIGN_REGISTRY_TIMEOUT", "Forge quedó a medias.")]
    [InlineData("CAMPAIGN_REGISTRY_FAILED", "Forge quedó a medias.")]
    [InlineData("FORGE_HELPER_PATH_TOO_LONG", "La carpeta de datos de Forge tiene una ruta demasiado larga.")]
    [InlineData("PREPARED_CACHE_CHANGED", "La caché está incompleta o cambió.")]
    [InlineData("PREPARED_CONFIG_DAMAGED", "La caché está incompleta o cambió.")]
    [InlineData("FORGE_EXITED", "Forge se cerró mientras se preparaba la campaña.")]
    public void KnownErrorCodesBecomePlainSentencesWithoutTheCode(string code, string message)
    {
        var (text, hint) = UiText.Problem(code);
        Assert.Equal(message, text);
        Assert.DoesNotContain(code, text + hint);
        Assert.DoesNotContain("_", text + hint);
        Assert.DoesNotContain("Código", hint);
    }

    [Theory]
    [InlineData("SOMETHING_ELSE")]
    [InlineData("CAMPAIGN_PLAY_FAILED")]
    [InlineData("FORGE_TITLE_SOURCE")]
    [InlineData("FORGE_READER_ARCHITECTURE")]
    public void UnknownErrorCodesKeepTheGenericMessageAndShowTheCode(string code)
    {
        var (text, hint) = UiText.Problem(code);
        Assert.Equal("No se pudo abrir la campaña.", text);
        Assert.StartsWith("Cierra Forge y la app Halo y vuelve a intentarlo.", hint);
        Assert.EndsWith("Código: " + code, hint);
        UiText.Language = UiText.English;
        Assert.EndsWith("Code: " + code, UiText.Problem(code).Hint);
    }

    [Fact]
    public void WithoutACodeTheGenericHintHasNoCodeLine()
    {
        Assert.Equal(("No se pudo abrir la campaña.", "Cierra Forge y la app Halo y vuelve a intentarlo. Si se repite, usa Copiar detalles."), UiText.Problem(null));
        Assert.DoesNotContain("Código", UiText.Problem("").Hint);
    }

    [Fact]
    public void SignInPromptAtTitleScreenHasItsOwnCodeAndMessage()
    {
        var waiting = H5SoloLauncher.Worker.TitleAutomation.AfterContinue(4)!;
        Assert.Equal("SignInRequired", waiting.State);
        Assert.Equal("FORGE_SIGN_IN_REQUIRED", waiting.Code);
        Assert.Equal("Forge no pasó de la pantalla de inicio.", UiText.Problem(waiting.Code).Message);
        Assert.Contains("Xbox Identity Provider", UiText.Problem(waiting.Code).Hint);

        var menu = H5SoloLauncher.Worker.TitleAutomation.AfterContinue(3)!;
        Assert.Equal("MainMenu", menu.State);
        Assert.Null(menu.Code);
        Assert.Null(H5SoloLauncher.Worker.TitleAutomation.AfterContinue(2)); // still signing in: keep waiting
    }

    [Fact]
    public void BackupTimesReadNaturally()
    {
        var now = new DateTime(2026, 11, 25, 18, 0, 0);
        Assert.Equal("hoy 14:25", UiText.When(new DateTime(2026, 11, 25, 14, 25, 0), now));
        Assert.Equal("ayer 09:10", UiText.When(new DateTime(2026, 11, 24, 9, 10, 0), now));
        Assert.StartsWith("20 nov", UiText.When(new DateTime(2026, 11, 20, 8, 0, 0), now));
    }

    [Fact]
    public void LongCachePathsAreShortened()
    {
        Assert.Equal(@"D:\Halo5Cache\…\h5sololauncher-cache-es-MX\h5sololauncher-cache",
            LauncherScreen.Short(@"D:\Halo5Cache\deep\folder\h5sololauncher-cache-es-MX\h5sololauncher-cache"));
        Assert.Equal(@"D:\Cache\h5sololauncher-cache", LauncherScreen.Short(@"D:\Cache\h5sololauncher-cache"));
    }

    [Fact]
    public void LatestBackupComesFromTheFolderNames()
    {
        var root = Path.Combine(Path.GetTempPath(), "h5-ui-backups-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var name in new[] { "20261125-101500", "20261125-142559", "20261125-142559-2.partial", "notes" }) Directory.CreateDirectory(Path.Combine(root, name));
            Assert.Equal(new DateTime(2026, 11, 25, 14, 25, 59), LauncherScreen.LatestBackup(root));
            Assert.Null(LauncherScreen.LatestBackup(Path.Combine(root, "missing")));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task WithoutForgeTheWindowSaysSoInOneSentence()
    {
        using var fixture = new IndexFixture();
        var screen = Screen(fixture, new Checker(ForgeCheckStatus.NotInstalled), new Worker(), ["es-MX"]);
        await screen.Main.CheckAsync();
        Assert.Equal("No se encontró Halo 5: Forge.", screen.Status);
        Assert.False(screen.CanPlay);
        Assert.Equal("Halo 5: Guardians · Campaña", screen.Title);
        Assert.StartsWith("Versión 0.15.0-es.1", screen.VersionText);
    }

    [Fact]
    public async Task PlayFlowShowsShortStatesAndTheLanguageWarningInSpanish()
    {
        using var fixture = new IndexFixture();
        var worker = new Worker();
        var screen = Screen(fixture, new Checker(ForgeCheckStatus.Installed), worker, ["en-US"]);
        await screen.Main.CheckAsync();
        screen.Main.Cache!.Configure(fixture.Root, string.Empty, true, "installed-test-package");
        await screen.Main.Cache.ChooseAsync(fixture.Destination);
        screen.Main.Cache.SelectedLanguage = "Spanish(Mexico)";
        Assert.Equal("Esta caché no está preparada.", screen.Status);
        Assert.Equal("Preparar y jugar", screen.PlayText);
        Assert.Equal("Español (México)", screen.VoicesText);

        await screen.Main.Cache.PrimaryAsync(); // Windows lists en-US first: warn before anything starts.
        Assert.True(screen.HasLanguageWarning);
        Assert.Contains("no coinciden", screen.LanguageWarning);
        Assert.Empty(worker.Calls);

        await screen.Main.Cache.ContinueDespiteLanguageAsync();
        Assert.Equal(new[] { "prepare", "play" }, worker.Calls);
        Assert.Equal("Listo. Elige tu misión en Solo.", screen.Status);
        Assert.Equal("No cierres esta ventana mientras juegas.", screen.Sub);
    }

    [Fact]
    public async Task FailuresShowAPlainMessageAndKeepTheCodeForDetails()
    {
        using var fixture = new IndexFixture();
        var worker = new Worker { PlayResult = new CampaignPlayResult("Failed", "Startup", "Forge is running in a different voice language", Code: "CAMPAIGN_AUDIO_LANGUAGE") };
        var screen = Screen(fixture, new Checker(ForgeCheckStatus.Installed), worker, ["es-MX"]);
        await screen.Main.CheckAsync();
        screen.Main.Cache!.Configure(fixture.Root, string.Empty, true, "installed-test-package");
        await screen.Main.Cache.ChooseAsync(fixture.Destination);
        screen.Main.Cache.SelectedLanguage = "Spanish(Mexico)";
        await screen.Main.Cache.PrimaryAsync();
        Assert.Equal("Forge se abrió con otro idioma de voces.", screen.Status);
        Assert.DoesNotContain("CAMPAIGN", screen.Status + screen.Sub);
        Assert.Contains("CAMPAIGN_AUDIO_LANGUAGE", screen.Main.Details);
    }

    [Fact]
    public async Task SavedCacheIsListedAndRestoredEvenWithDeletedRecentCaches()
    {
        // Felipe 25/11: the list came up empty with a valid cache in settings.json and two caches deleted from disk.
        using var fixture = new IndexFixture();
        var store = new LauncherSettingsStore(Path.Combine(fixture.Destination, "settings.json"));
        H5SoloLauncher.Core.Storage.CacheFolders.Select(fixture.Destination, fixture.Root, null);
        await store.SaveCacheDirectoryAsync(@"F:\deleted\one");
        await store.SaveCacheDirectoryAsync(@"F:\deleted\two");
        await store.SaveCacheDirectoryAsync(fixture.Cache);
        var screen = Screen(fixture, new Checker(ForgeCheckStatus.Installed), new Worker(), ["es-MX"], store);
        await screen.InitializeAsync();
        Assert.Equal(fixture.Cache, screen.Main.Cache!.Directory);
        Assert.Equal(new[] { fixture.Cache }, screen.Caches.Select(x => x.Path));
        Assert.Equal(fixture.Cache, screen.SelectedCache!.Path);
        Assert.NotEqual("Elige una caché o prepara una nueva.", screen.Status);
        Assert.False(screen.Main.IsInitializing);
    }

    [Fact]
    public async Task RecentCachesAndLauncherLanguageAreRemembered()
    {
        using var fixture = new IndexFixture();
        var path = Path.Combine(fixture.Destination, "settings.json");
        var store = new LauncherSettingsStore(path);
        await store.SaveCacheDirectoryAsync(@"D:\one");
        await store.SaveCacheDirectoryAsync(@"D:\two");
        await store.SaveCacheDirectoryAsync(@"D:\one");
        Assert.Equal(new[] { @"D:\one", @"D:\two" }, await store.LoadRecentCachesAsync());
        Assert.Equal(UiText.Spanish, await store.LoadUiLanguageAsync());
        await store.SaveUiLanguageAsync(UiText.English);
        Assert.Equal(UiText.English, await new LauncherSettingsStore(path).LoadUiLanguageAsync());
        Assert.Equal(@"D:\one", await store.LoadCacheDirectoryAsync());
    }

    private static LauncherScreen Screen(IndexFixture fixture, IForgeInstallationChecker checker, Worker worker, string[] windowsLanguages, LauncherSettingsStore? existing = null)
    {
        var store = existing ?? new LauncherSettingsStore(Path.Combine(fixture.Destination, "settings.json"));
        var cache = new CacheViewModel(store, worker, new Languages(windowsLanguages), null);
        var main = new MainWindowViewModel(checker, CampaignDumpViewModelTests.Empty(), cache);
        return new LauncherScreen(main, store, () => new DateTime(2026, 11, 25, 18, 0, 0));
    }

    private sealed class Checker(ForgeCheckStatus status) : IForgeInstallationChecker
    {
        public Task<ForgeCheckResult> CheckAsync() => Task.FromResult(status == ForgeCheckStatus.Installed
            ? new ForgeCheckResult(status, new("installed-test-package", new Version(1, 194, 6192, 2), @"C:\Forge", true))
            : new ForgeCheckResult(status));
    }

    private sealed class Languages(string[] values) : IUserLanguageSource
    { public IReadOnlyList<string> PreferredLanguages() => values; }

    private sealed class Worker : IIndexWorker, IPreparationWorker, ICampaignPlayWorker
    {
        public List<string> Calls { get; } = [];
        public CampaignPlayResult PlayResult { get; init; } = new("Ready", "Solo", "Choose a mission");
        public Task<IndexResult> RunAsync(IndexRequest request, IProgress<IndexProgress> progress, CancellationToken cancellation) => throw new NotSupportedException();
        public Task<PreparationResult> PrepareAsync(PrepareRequest request, IProgress<IndexProgress> progress, CancellationToken cancellation)
        { Calls.Add("prepare"); return Task.FromResult(new PreparationResult("Ready", "Ready", "Prepared", PreparedId: new string('A', 64))); }
        public Task<CampaignPlayResult> PlayAsync(CampaignPlayRequest request, IProgress<IndexProgress> progress, CancellationToken cancellation)
        { Calls.Add("play"); return Task.FromResult(PlayResult); }
    }
}

[CollectionDefinition("UiText", DisableParallelization = true)]
public sealed class UiTextCollection;
