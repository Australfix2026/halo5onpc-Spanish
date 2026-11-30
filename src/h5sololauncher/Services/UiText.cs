namespace H5SoloLauncher.Services;

/// <summary>
/// Short interface texts in Spanish (default) and English. The worker and diagnostics keep their English
/// messages and codes; those only appear under "Copy details".
/// </summary>
public static class UiText
{
    public const string Spanish = "es", English = "en";
    public static string Language { get; set; } = Spanish;

    private static readonly Dictionary<string, (string Es, string En)> Texts = new(StringComparer.Ordinal)
    {
        ["Title"] = ("Halo 5: Guardians · Campaña", "Halo 5: Guardians · Campaign"),
        ["Version"] = ("Versión {0}", "Version {0}"),
        ["Cache"] = ("Caché", "Cache"),
        ["Voices"] = ("Voces", "Voices"),
        ["LastBackup"] = ("Último respaldo", "Last backup"),
        ["NoCache"] = ("Ninguna", "None"),
        ["NoBackup"] = ("Todavía ninguno", "None yet"),
        ["BackupOff"] = ("Desactivado", "Off"),
        ["Today"] = ("hoy {0}", "today {0}"),
        ["Yesterday"] = ("ayer {0}", "yesterday {0}"),
        ["Play"] = ("Jugar", "Play"),
        ["PrepareAndPlay"] = ("Preparar y jugar", "Prepare and play"),
        ["Playing"] = ("Jugando", "Playing"),
        ["Starting"] = ("Iniciando…", "Starting…"),
        ["Cancel"] = ("Cancelar", "Cancel"),
        ["StopWatching"] = ("Dejar de vigilar", "Stop watching"),
        ["NewCache"] = ("Preparar una caché nueva…", "Prepare a new cache…"),
        ["Options"] = ("Opciones", "Options"),
        ["OpenBackups"] = ("Abrir respaldos", "Open backups"),
        ["CopyDetails"] = ("Copiar detalles", "Copy details"),
        ["Back"] = ("Volver", "Back"),
        ["Copied"] = ("Detalles copiados.", "Details copied."),

        ["StatusChecking"] = ("Buscando Halo 5: Forge…", "Looking for Halo 5: Forge…"),
        ["StatusNoForge"] = ("No se encontró Halo 5: Forge.", "Halo 5: Forge wasn't found."),
        ["SubNoForge"] = ("Instálalo desde la Microsoft Store y vuelve a abrir el launcher.", "Install it from the Microsoft Store and open the launcher again."),
        ["StatusForgeProblem"] = ("Forge no está listo.", "Forge isn't ready."),
        ["SubForgeProblem"] = ("Revísalo en Configuración de Windows > Aplicaciones.", "Check it in Windows Settings > Apps."),
        ["StatusNoCache"] = ("Elige una caché o prepara una nueva.", "Choose a cache or prepare a new one."),
        ["StatusNeedsPrepare"] = ("Esta caché no está preparada.", "This cache isn't prepared."),
        ["SubNeedsPrepare"] = ("Prepárala con el volcado del juego.", "Prepare it with the game dump."),
        ["StatusReady"] = ("Listo para jugar.", "Ready to play."),
        ["StatusLoading"] = ("Buscando cachés…", "Looking for caches…"),
        ["SubCheckingDump"] = ("Revisando el volcado del juego…", "Checking the game dump…"),
        ["StatusBackingUp"] = ("Respaldando partidas…", "Backing up saves…"),
        ["StatusStarting"] = ("Abriendo la campaña…", "Opening the campaign…"),
        ["StatusPreparing"] = ("Preparando la campaña…", "Preparing the campaign…"),
        ["SubPreparing"] = ("Suele tardar entre 1 y 3 horas. Puedes pausar y seguir después.", "Usually takes 1 to 3 hours. You can pause and continue later."),
        ["StatusInGame"] = ("Listo. Elige tu misión en Solo.", "Ready. Pick your mission in Solo."),
        ["SubInGame"] = ("No cierres esta ventana mientras juegas.", "Keep this window open while you play."),
        ["StatusClosed"] = ("Forge se cerró. Puedes volver a jugar.", "Forge closed. You can play again."),
        ["StatusMissionLeft"] = ("Misión terminada. Presiona Jugar para elegir otra.", "Mission ended. Press Play to choose another."),
        ["SubMissionLeft"] = ("Forge se cerró a propósito: su menú principal no funciona después de salir de una misión.", "Forge was closed on purpose: its main menu does not work after leaving a mission."),
        ["StatusStopped"] = ("Se dejó de vigilar Forge.", "Stopped watching Forge."),
        ["StatusPaused"] = ("Detenido.", "Stopped."),
        ["SubPaused"] = ("Si Forge quedó abierto, ciérralo antes de volver a jugar.", "If Forge is still open, close it before playing again."),
        ["Step"] = ("{0} ({1} de {2})", "{0} ({1} of {2})"),

        ["WarnLanguage"] = ("Las voces de esta caché no coinciden con el idioma de Windows ({0}).", "This cache's voices don't match the Windows language ({0})."),
        ["WarnLanguageHint"] = ("Pon {0} primero, cierra sesión y vuelve a jugar.", "Put {0} first, sign out and play again."),
        ["OpenLanguages"] = ("Abrir idiomas de Windows", "Open Windows languages"),
        ["PlayAnyway"] = ("Jugar igual", "Play anyway"),
        ["Close"] = ("Cerrar", "Close"),

        ["ErrGeneric"] = ("No se pudo abrir la campaña.", "The campaign couldn't start."),
        ["ErrGenericHint"] = ("Cierra Forge y la app Halo y vuelve a intentarlo. Si se repite, usa Copiar detalles.", "Close Forge and the Halo app and try again. If it keeps happening, use Copy details."),
        ["ErrLanguage"] = ("Forge se abrió con otro idioma de voces.", "Forge started with a different voice language."),
        ["ErrHaloApp"] = ("Falta la app Halo, que Forge necesita para abrir.", "The Halo app, which Forge needs to start, is missing."),
        ["ErrHaloAppHint"] = ("Instálala desde la Microsoft Store.", "Install it from the Microsoft Store."),
        ["ErrForgeClosed"] = ("Forge se cerró mientras se preparaba la campaña.", "Forge closed while the campaign was being set up."),
        ["ErrRestartForge"] = ("Forge quedó a medias.", "Forge is in an incomplete state."),
        ["ErrRestartForgeHint"] = ("Ciérralo (si sigue en el Administrador de tareas, finalízalo) y vuelve a jugar.", "Close it (end it in Task Manager if needed) and play again."),
        ["ErrCache"] = ("La caché está incompleta o cambió.", "The cache is incomplete or changed."),
        ["ErrCacheHint"] = ("Elige el volcado en Opciones y prepárala de nuevo.", "Choose the dump in Options and prepare it again."),
        ["ErrPrepare"] = ("La preparación se detuvo.", "Preparation stopped."),
        ["ErrPrepareHint"] = ("Lo que ya estaba hecho se guardó. Revisa Copiar detalles.", "Finished work was kept. See Copy details."),
        ["ErrSpace"] = ("No hay espacio suficiente en el disco de la caché.", "There isn't enough space on the cache drive."),
        ["ErrForgeVersion"] = ("Esta versión de Forge no es compatible.", "This Forge version isn't supported."),
        ["ErrForgeVersionHint"] = ("Se necesita Forge 1.194.6192.2.", "Forge 1.194.6192.2 is required."),
        ["StoreHalo"] = ("Buscar Halo en la Store", "Find Halo in the Store"),

        ["OptBackups"] = ("Respaldar partidas antes de jugar", "Back up saves before playing"),
        ["OptChecks"] = ("Revisar la campaña dentro de Forge cada 5 minutos", "Check the campaign inside Forge every 5 minutes"),
        ["OptChecksHint"] = ("Desactívalo si notas tirones al apuntar.", "Turn it off if aiming stutters."),
        ["SecPlay"] = ("Al jugar", "While playing"),
        ["SecFixes"] = ("Arreglos", "Fixes"),
        ["SecCache"] = ("Caché y volcado del juego", "Cache and game dump"),
        ["SecLanguage"] = ("Idioma del launcher", "Launcher language"),
        ["ErrUnexpectedTitle"] = ("Algo salió mal", "Something went wrong"),
        ["ErrUnexpected"] = ("El launcher se detuvo por un error inesperado. Ábrelo de nuevo para continuar.", "The launcher stopped because of an unexpected error. Restart it to continue."),
        ["OptPrecompile"] = ("Precompilar gráficos", "Precompile graphics"),
        ["OptPrecompileHint"] = ("Prepara los gráficos de cada misión por adelantado. La primera vez en cada misión puede haber tirones mientras aprende.", "Prepares each mission's graphics ahead. The first time in each mission may stutter while it learns."),
        ["OptClearGraphics"] = ("Borrar gráficos aprendidos", "Delete learned graphics"),
        ["GraphicsCleared"] = ("Gráficos aprendidos borrados.", "Learned graphics deleted."),
        ["GraphicsNone"] = ("No hay gráficos aprendidos.", "There are no learned graphics."),
        ["GraphicsForgeOpen"] = ("Cierra Forge antes de borrarlos.", "Close Forge before deleting them."),
        ["GraphicsFailed"] = ("No se pudieron borrar. Inténtalo de nuevo con Forge cerrado.", "They could not be deleted. Try again with Forge closed."),
        ["OptExitFix"] = ("Cerrar Forge al salir de una misión", "Close Forge when leaving a mission"),
        ["OptExitFixHint"] = ("El menú principal de Forge no funciona después de una misión. Cuando vuelves al menú principal desde una misión, el launcher cierra Forge; para jugar otra, presiona Jugar.", "Forge's main menu does not work after a mission. When you go back to it from a mission, the launcher closes Forge; press Play for another mission."),
        ["OptKeyFix"] = ("Arreglo de teclas: Alt izquierdo agacha", "Key fix: left Alt crouches"),
        ["OptKeyFixHint"] = ("Mientras juegas, Alt izquierdo funciona como Ctrl izquierdo (deja Agacharse en Ctrl izquierdo en Forge) y Alt+Tab se hace con Alt derecho. Si empiezas a moverte con Shift ya presionado, lo vuelve a presionar para que corras. Anota Shift, Alt y W/A/S/D en keys.log.", "While playing, left Alt works as left Ctrl (keep Crouch on left Ctrl in Forge) and Alt+Tab uses right Alt. If you start moving with Shift already held, it presses it again so you sprint. Writes Shift, Alt and W/A/S/D to keys.log."),
        ["OptKeep"] = ("Guardar datos para preparar más rápido", "Keep data for faster preparation"),
        ["OptFullCheck"] = ("Revisión completa de archivos en el próximo Jugar", "Full file check on the next Play"),
        ["OptLanguage"] = ("Idioma del launcher", "Launcher language"),
        ["OptLanguageHint"] = ("Se aplica al volver a abrir el launcher.", "Applies the next time the launcher opens."),
        ["OptDump"] = ("Volcado del juego", "Game dump"),
        ["OptChoose"] = ("Elegir…", "Choose…"),
        ["OptRecheck"] = ("Revisar de nuevo", "Check again"),
        ["OptTools"] = ("Herramientas", "Tools"),
        ["OptStartForge"] = ("Solo abrir Forge", "Only start Forge"),
        ["OptPrepareOnly"] = ("Solo preparar la caché", "Only prepare the cache"),
        ["OptShowPlan"] = ("Ver plan", "Show plan"),
        ["OptShowReport"] = ("Ver informe de Forge", "Show Forge report"),
        ["OptShowInputs"] = ("Ver manifiesto", "Show manifest"),
        ["OptCheckForge"] = ("Buscar Forge de nuevo", "Check Forge again"),
        ["OptDetails"] = ("Detalles técnicos", "Technical details"),
        ["OptNone"] = ("(ninguno)", "(none)"),

        ["WizTitle"] = ("Preparar una caché nueva", "Prepare a new cache"),
        ["WizStep"] = ("Paso {0} de 4", "Step {0} of 4"),
        ["Wiz1"] = ("Elige la carpeta del juego extraído (la que tiene deploy, sound y bink).", "Choose the extracted game folder (the one with deploy, sound and bink)."),
        ["Wiz2"] = ("Elige dónde guardar la caché. Mejor en un SSD.", "Choose where to keep the cache. An SSD is best."),
        ["Wiz2Space"] = ("Necesita unos {0} GB. Libres en ese disco: {1} GB.", "Needs about {0} GB. Free on that drive: {1} GB."),
        ["Wiz2Low"] = ("No hay espacio suficiente en ese disco.", "Not enough space on that drive."),
        ["Wiz3"] = ("Elige el idioma de las voces. Windows debe tener ese idioma primero al jugar.", "Choose the voice language. Windows must list that language first when you play."),
        ["Wiz4"] = ("Todo listo. Preparar tarda entre 1 y 3 horas; puedes pausar y seguir después.", "All set. Preparing takes 1 to 3 hours; you can pause and continue later."),
        ["WizNext"] = ("Siguiente", "Next"),
        ["WizPrepare"] = ("Preparar", "Prepare"),
        ["WizPause"] = ("Pausar", "Pause"),
        ["WizElapsed"] = ("Tiempo: {0}", "Elapsed: {0}"),
        ["WizDone"] = ("Caché preparada. Ya puedes jugar.", "Cache prepared. You can play now."),
        ["WizNeedForge"] = ("Primero hace falta Halo 5: Forge instalado.", "Halo 5: Forge must be installed first."),
        ["DumpOk"] = ("Volcado válido.", "Valid dump."),
        ["DumpBad"] = ("Esa carpeta no es un volcado válido.", "That folder isn't a valid dump."),

        ["LangEnglish"] = ("Inglés (EE. UU.)", "English (US)"),
        ["LangSpanish"] = ("Español (México)", "Spanish (Mexico)"),
    };

    public static string T(string key) => Texts.TryGetValue(key, out var text) ? (Language == English ? text.En : text.Es) : key;
    public static string F(string key, params object?[] values) => string.Format(T(key), values);
    public static IEnumerable<string> Keys => Texts.Keys;
    public static bool HasBoth(string key) => Texts.TryGetValue(key, out var t) && t.Es.Length > 0 && t.En.Length > 0;

    public static string VoiceName(string? cacheLanguage) => cacheLanguage switch
    {
        "Spanish(Mexico)" => T("LangSpanish"),
        "English(US)" => T("LangEnglish"),
        null or "" => "—",
        _ => cacheLanguage
    };

    /// <summary>Steps shown while Play starts the campaign, in order. Worker stage texts map onto them.</summary>
    private static readonly (string Es, string En, string[] Stages)[] PlaySteps =
    [
        ("Revisando la caché", "Checking the cache", ["Checking the prepared cache", "Checking indexed files"]),
        ("Dando acceso a Forge", "Giving Forge access", ["Allowing Forge to read the cache", "Allowing Forge to read this cache", "Checking Forge access to the cache"]),
        ("Abriendo Forge", "Starting Forge", ["Starting Forge", "Opening the Halo app for Forge startup", "Requesting Forge startup from Halo", "Starting Forge through the Halo app", "Waiting for Forge to finish sign-in", "Waiting for Forge's title screen"]),
        ("Pasando la pantalla de inicio", "Passing the title screen", ["Continuing through the title screen", "Continuing through Forge's title screen"]),
        ("Cargando las misiones", "Loading missions", ["Registering campaign missions", "Registering campaign missions automatically", "Waiting for Forge's campaign registry"]),
        ("Revisando los archivos", "Checking files", ["Checking campaign files inside Forge"]),
        ("Preparando controles y menús", "Setting up controls and menus", ["Preparing campaign controls", "Preparing the campaign menu", "Preparing campaign menus", "Preparing pause menus"]),
        ("Preparando gráficos y sonido", "Setting up graphics and sound", ["Preparing campaign rendering", "Registering campaign audio", "Preparing the opening movie", "Preparing display settings"]),
        ("Abriendo Solo", "Opening Solo", ["Preparing mission completion", "Opening Solo", "Opening Solo automatically", "Showing Forge"]),
    ];

    /// <summary>Main steps of preparing a cache.</summary>
    private static readonly (string Es, string En, string[] Stages)[] PrepareSteps =
    [
        ("Revisando el volcado", "Checking the dump", ["Checking dump", "Checking and indexing the dump", "Finding source files", "Reading metadata", "Checking source snapshot"]),
        ("Buscando lo que usa la campaña", "Finding what the campaign uses", ["Finding Osiris through Guardians dependencies", "Checking saved campaign plan", "Reading campaign dependencies", "Reading source identities", "Saving source build plan"]),
        ("Leyendo Forge", "Reading Forge", ["Starting Forge and preparing cache access", "Reading Forge global tables", "Verifying Forge snapshot", "Checking native Forge layouts", "Reading Forge's native layouts", "Collecting native conversion controls", "Collecting native game controls (MiB)", "Verifying saved native module (MiB)", "Reading native menu controls", "Reading native shader controls"]),
        ("Copiando datos de la campaña", "Copying campaign data", ["Caching campaign tags", "Caching verified campaign tags", "Verifying saved input packs", "Input pack saved", "Saving conversion input manifest", "Verifying source tables"]),
        ("Eligiendo el contenido", "Selecting content", ["Selecting campaign layers", "Resolving campaign layers", "Checking conversion layouts and texture shapes"]),
        ("Convirtiendo texturas y modelos", "Converting textures and models", ["Building the playable campaign cache", "Converting campaign assets"]),
        ("Convirtiendo sombreadores", "Converting shaders", ["Preparing campaign shaders", "Resolving source shader programs", "Converting and checking shader programs", "Assembling shared shader banks", "Writing shared campaign shaders"]),
        ("Armando los módulos del juego", "Building game modules", ["Building game modules", "Writing verified campaign modules"]),
        ("Preparando audio, menús y video", "Preparing audio, menus and video", ["Preparing campaign audio", "Checking installed audio tables", "Recording original source audio gaps", "Preparing the mission catalogue", "Converting campaign menu pictures", "Preparing pause and campaign menu retention", "Checking native pause menu assets", "Checking mission localization versions", "Checking the campaign opening movie", "Copying the campaign opening movie", "Preparing mission completion support"]),
        ("Terminando", "Finishing", ["Finishing the portable cache"]),
    ];

    /// <summary>Short step text with its number, or null when the stage is unknown (the caller keeps the previous step).</summary>
    public static (string Text, int Index, int Count)? PlayStep(string? stage) => Step(PlaySteps, stage);
    public static (string Text, int Index, int Count)? PrepareStep(string? stage) => Step(PrepareSteps, stage);

    private static (string Text, int Index, int Count)? Step((string Es, string En, string[] Stages)[] steps, string? stage)
    {
        if (string.IsNullOrWhiteSpace(stage)) return null;
        for (var i = 0; i < steps.Length; i++)
            if (steps[i].Stages.Any(x => string.Equals(x, stage, StringComparison.Ordinal)))
                return (F("Step", Language == English ? steps[i].En : steps[i].Es, i + 1, steps.Length), i + 1, steps.Length);
        return null;
    }

    /// <summary>A short message and a hint for a worker error code. The code itself only appears in Copy details.</summary>
    public static (string Message, string Hint) Problem(string? code) => code switch
    {
        "CAMPAIGN_AUDIO_LANGUAGE" => (T("ErrLanguage"), T("ErrRestartForgeHint")),
        "HALO_APP_MISSING" => (T("ErrHaloApp"), T("ErrHaloAppHint")),
        "FORGE_NOT_RUNNING" or "FORGE_EXITED" => (T("ErrForgeClosed"), T("ErrGenericHint")),
        "CAMPAIGN_SESSION_INCOMPLETE" or "CAMPAIGN_CONTROLS_NOT_READY" or "CAMPAIGN_RENDERER_NOT_READY" or "CAMPAIGN_DEFORMATION_NOT_READY"
            or "CAMPAIGN_UI_NOT_READY" or "CAMPAIGN_AUDIO_NOT_READY" or "CAMPAIGN_COMPLETION_NOT_READY" or "FORGE_HELPER_VERSION_CHANGED" => (T("ErrRestartForge"), T("ErrRestartForgeHint")),
        "CACHE_NEEDS_SPACE" => (T("ErrSpace"), T("ErrPrepareHint")),
        "FORGE_VERSION_UNSUPPORTED" => (T("ErrForgeVersion"), T("ErrForgeVersionHint")),
        { } c when c.StartsWith("CACHE_", StringComparison.Ordinal) || c.StartsWith("PLAYABLE_", StringComparison.Ordinal) => (T("ErrCache"), T("ErrCacheHint")),
        _ => (T("ErrGeneric"), T("ErrGenericHint"))
    };

    /// <summary>"hoy 14:25", "ayer 09:10" or a short date.</summary>
    public static string When(DateTime value, DateTime now)
    {
        var time = value.ToString("HH:mm");
        if (value.Date == now.Date) return F("Today", time);
        if (value.Date == now.Date.AddDays(-1)) return F("Yesterday", time);
        return value.ToString(Language == English ? "MMM d, HH:mm" : "d MMM, HH:mm", Language == English ? System.Globalization.CultureInfo.GetCultureInfo("en-US") : System.Globalization.CultureInfo.GetCultureInfo("es-MX"));
    }
}
