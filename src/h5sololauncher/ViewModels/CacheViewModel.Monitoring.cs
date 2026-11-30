using H5SoloLauncher.Core.Runtime;

namespace H5SoloLauncher.ViewModels;

public sealed partial class CacheViewModel
{
    private bool inForgeChecks = true;

    /// <summary>
    /// When off, monitoring still keeps Forge from being suspended and notices when it closes, but never calls
    /// into Forge while playing. Those periodic calls could make aiming stutter. Remembered between sessions.
    /// </summary>
    public bool InForgeChecks
    {
        get => inForgeChecks;
        set
        {
            if (inForgeChecks == value) return;
            inForgeChecks = value; Refresh();
            _ = settings.SaveInForgeChecksAsync(value);
        }
    }

    private bool precompileGraphics, releaseMenusOnExit = true;
    /// <summary>"Precompilar gráficos": off until validated in game. Applies from the next Play.</summary>
    public bool PrecompileGraphics
    {
        get => precompileGraphics;
        set { if (precompileGraphics == value) return; precompileGraphics = value; Refresh(); _ = settings.SavePrecompileGraphicsAsync(value); }
    }
    /// <summary>"Arreglo al salir al menú" (H5-014): on by default since 29/11 (option A: after a mission Forge is closed and the player uses Play again). Applies from the next Play.</summary>
    public bool ReleaseMenusOnExit
    {
        get => releaseMenusOnExit;
        set { if (releaseMenusOnExit == value) return; releaseMenusOnExit = value; Refresh(); _ = settings.SaveReleaseMenusOnExitAsync(value); }
    }
    public PlayOptions PlayOptions() => new(precompileGraphics, releaseMenusOnExit, keyFix);

    private bool keyFix = true;
    /// <summary>"Arreglo de teclas" (H5-024): left Alt acts as left Ctrl while Forge is in front, Shift is re-pressed cleanly when movement starts with it held; Shift/Alt/WASD go to keys.log. On by default (Felipe confirmed Alt, 26/11).</summary>
    public bool KeyFix
    {
        get => keyFix;
        set { if (keyFix == value) return; keyFix = value; Refresh(); _ = settings.SaveKeyFixAsync(value); }
    }
    /// <summary>Creates the keyboard fix for a Forge process while a game is watched; replaceable in tests.</summary>
    public Func<int, IDisposable?> KeyboardFactory { get; set; } = process => new H5SoloLauncher.Services.KeyboardHook(process, H5SoloLauncher.Services.KeyboardHook.DefaultLog);
}
