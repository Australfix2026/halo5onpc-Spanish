using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace H5SoloLauncher.Services;

/// <summary>
/// "Arreglo de teclas" (H5-024). Forge is a UWP app: it reads the keyboard through CoreWindow KeyDown/KeyUp, and Windows
/// delivers Alt (a system key) only as an accelerator, never as KeyDown, so Forge cannot see Alt or bind it. While Forge
/// is in front, left Alt is turned into left Ctrl (Forge's crouch key), and Shift/Alt presses are written to keys.log
/// to compare with the game's hitches when sprint does not start. Pure decisions; the Windows hook is KeyboardHook.
/// </summary>
public sealed class KeyRemap
{
    public const int LeftAlt = 0xA4, LeftControl = 0xA2, LeftShift = 0xA0, RightShift = 0xA1, CapsLock = 0x14, W = 0x57, A = 0x41, S = 0x53, D = 0x44;
    /// <summary>
    /// Shortest time Forge sees Shift (sprint) and Caps Lock (thruster) held. Forge's frame can stall 150-200 ms (up to
    /// 1.3 s) while it creates graphics; a tap pressed and released inside one stall is never seen as a press.
    /// </summary>
    public const int MinimumHoldMs = 250;
    public enum Action { Pass, Swallow }
    private bool translating, lastFront = true;
    private int heldShift;
    private readonly HashSet<int> moving = [];
    private readonly Dictionary<int, long> pressedAt = [];

    /// <summary>
    /// For Shift and Caps Lock while Forge is in front: a release that comes less than <see cref="MinimumHoldMs"/> after
    /// the press is held back and sent at press time + MinimumHoldMs (returned as ReleaseAt; 0 = let it through).
    /// </summary>
    public long HoldRelease(int key, bool down, bool injected, bool forgeInFront, long nowMs)
    {
        if (injected || key is not (LeftShift or RightShift or CapsLock)) return 0;
        if (down) { pressedAt.TryAdd(key, nowMs); return 0; } // Windows repeats held keys: keep the first press
        if (!pressedAt.Remove(key, out var at) || !forgeInFront) return 0;
        return nowMs - at < MinimumHoldMs ? at + MinimumHoldMs : 0;
    }

    /// <summary>
    /// Halo 5 starts sprinting on a Shift press made while already moving. When movement starts with Shift already held,
    /// or Forge comes back to the front with Shift held, this returns the Shift key to re-press cleanly (release + press,
    /// sent after the current event) so the game sees a fresh press; 0 otherwise.
    /// </summary>
    public (int Shift, string Reason) RefreshShift(int key, bool down, bool injected, bool forgeInFront)
    {
        if (injected) return (0, "");
        var regained = forgeInFront && !lastFront; lastFront = forgeInFront;
        if (key is LeftShift or RightShift) { heldShift = down ? key : heldShift == key ? 0 : heldShift; return (0, ""); }
        if (key is W or A or S or D)
        {
            if (!down) { moving.Remove(key); return (0, ""); }
            var started = moving.Add(key); // Windows repeats held keys: only the first press counts
            if (started && heldShift != 0 && forgeInFront) return (heldShift, "mover");
        }
        return regained && heldShift != 0 ? (heldShift, "foco") : (0, "");
    }

    /// <summary>What to do with one key event, and which key to send instead (0 = none).</summary>
    public (Action Action, int Send) Decide(int key, bool down, bool injected, bool forgeInFront)
    {
        if (injected || key != LeftAlt) return (Action.Pass, 0);
        if (down)
        {
            if (!forgeInFront && !translating) return (Action.Pass, 0);
            translating = true; return (Action.Swallow, LeftControl);
        }
        // Release what was translated even if Forge lost the front meanwhile, so Ctrl never stays pressed.
        if (!translating) return (Action.Pass, 0);
        translating = false; return (Action.Swallow, LeftControl);
    }

    /// <summary>Only Shift, Alt, Caps Lock and the movement keys W/A/S/D (while Forge is in front) are written: nothing else typed is recorded.</summary>
    public static string? LogLine(int key, bool down, bool injected, bool forgeInFront, DateTime when) => key switch
    {
        LeftShift or RightShift or LeftAlt or CapsLock when !injected =>
            $"{when:HH:mm:ss.fff} {(key == LeftAlt ? "alt" : key == LeftShift ? "shift-izq" : key == RightShift ? "shift-der" : "bloq-mayus")} {(down ? "baja" : "sube")} forge={(forgeInFront ? 1 : 0)}",
        W or A or S or D when !injected && forgeInFront => $"{when:HH:mm:ss.fff} mover-{(char)(key + 32)} {(down ? "baja" : "sube")}",
        _ => null
    };
}

/// <summary>Low-level keyboard hook for <see cref="KeyRemap"/>; lives on the launcher's UI thread while a game is watched.</summary>
public sealed class KeyboardHook : IDisposable
{
    private readonly int forgeProcess;
    private readonly KeyRemap remap = new();
    private readonly HookProc callback;
    private readonly StreamWriter? log;
    private nint hook;
    private int lastDown = -1;
    private bool lastFront;
    private readonly Dictionary<int, System.Threading.Timer> pendingRelease = [];
    private readonly object pendingLock = new();

    public KeyboardHook(int forgeProcessId, string? logPath)
    {
        forgeProcess = forgeProcessId; callback = Handle;
        if (logPath is not null)
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(logPath)!); log = new StreamWriter(logPath, append: true) { AutoFlush = true }; log.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} arreglo de teclas activo, Forge {forgeProcessId}"); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { log = null; }
        }
        using var module = Process.GetCurrentProcess().MainModule;
        hook = SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, callback, GetModuleHandle(module?.ModuleName), 0);
        if (hook == 0) log?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} no se pudo instalar (error {Marshal.GetLastWin32Error()})");
    }

    public bool Installed => hook != 0;
    public static string DefaultLog => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "h5sololauncher", "logs", "keys.log");

    private nint Handle(int code, nint message, nint data)
    {
        if (code >= 0)
        {
            var info = Marshal.PtrToStructure<KeyInfo>(data);
            var down = message is 0x100 or 0x104; // WM_KEYDOWN, WM_SYSKEYDOWN
            var injected = (info.Flags & 0x10) != 0;
            var key = (int)info.Key;
            var front = ForgeInFront();
            if (!injected) lock (pendingLock)
                // A new press of a key whose short release is still held back: the key simply stays down.
                if (down && pendingRelease.Remove(key, out var waiting)) waiting.Dispose();
            // Windows repeats held keys; log the first press only.
            if (!(down && key == lastDown) && KeyRemap.LogLine(key, down, injected, front, DateTime.Now) is { } line) log?.WriteLine(line);
            lastDown = down ? key : -1;
            var (shift, reason) = remap.RefreshShift(key, down, injected, front);
            if (shift != 0) { Send(shift, false); Send(shift, true); log?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} shift reenviado ({reason})"); }
            var releaseAt = remap.HoldRelease(key, down, injected, front, Environment.TickCount64);
            if (releaseAt != 0)
            {
                var delay = Math.Max(1, releaseAt - Environment.TickCount64);
                lock (pendingLock)
                {
                    if (pendingRelease.Remove(key, out var old)) old.Dispose();
                    pendingRelease[key] = new System.Threading.Timer(_ => Release(key), null, delay, System.Threading.Timeout.Infinite);
                }
                log?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} soltar retrasado {delay} ms");
                return 1;
            }
            var (action, send) = remap.Decide(key, down, injected, front);
            if (action == KeyRemap.Action.Swallow)
            {
                if (send != 0) Send(send, down);
                return 1;
            }
        }
        return CallNextHookEx(hook, code, message, data);
    }

    private void Release(int key)
    {
        lock (pendingLock) { if (!pendingRelease.Remove(key, out var timer)) return; timer.Dispose(); }
        Send(key, false);
    }

    private bool ForgeInFront() => lastFront = FindForgeInFront() ?? lastFront;

    /// <summary>null while Windows reports no foreground window (focus changes, full screen switches): keep the last answer.</summary>
    private bool? FindForgeInFront()
    {
        var window = GetForegroundWindow(); if (window == 0) return null;
        GetWindowThreadProcessId(window, out var owner); if (owner == forgeProcess) return true;
        // Windowed UWP: the frame belongs to ApplicationFrameHost and the game's CoreWindow is its child.
        var core = FindWindowEx(window, 0, "Windows.UI.Core.CoreWindow", null);
        if (core == 0) return false;
        GetWindowThreadProcessId(core, out owner); return owner == forgeProcess;
    }

    private static void Send(int key, bool down)
    {
        var input = new Input { Type = 1, Keyboard = new() { Key = (ushort)key, Scan = (ushort)MapVirtualKey((uint)key, 0), Flags = down ? 0u : 2u /* KEYEVENTF_KEYUP */ } };
        SendInput(1, [input], Marshal.SizeOf<Input>());
    }

    public void Dispose()
    {
        if (hook != 0) { UnhookWindowsHookEx(hook); hook = 0; }
        // Never leave a held-back key pressed.
        int[] keys; lock (pendingLock) keys = [.. pendingRelease.Keys];
        foreach (var key in keys) Release(key);
        try { log?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} arreglo de teclas detenido"); log?.Dispose(); } catch (IOException) { }
    }

    private delegate nint HookProc(int code, nint message, nint data);
    [StructLayout(LayoutKind.Sequential)] private struct KeyInfo { public uint Key, Scan, Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput { public ushort Key, Scan; public uint Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] private struct Input { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public KeyboardInput Keyboard; }
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookEx(int id, HookProc callback, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowEx(nint parent, nint after, string className, string? title);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);
}
