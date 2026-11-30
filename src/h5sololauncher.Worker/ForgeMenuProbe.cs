using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace H5SoloLauncher.Worker;

/// <summary>
/// H5-014: read-only look at two of Forge's globals (no code runs inside Forge, so it costs nothing in game):
/// the next game's options (+0x5E58EE8, first dword = mode) and the "map" status line its crash reports print
/// (table of 0x600-byte rows at +0x5A21D20, value at +0x400). Offsets belong to Forge 1.194.6192.2, the only
/// build the launcher supports. Any failure reads as "unknown" and never stops the watcher.
/// </summary>
internal sealed class ForgeMenuProbe : IDisposable
{
    private const long NextOptions = 0x5E58EE8, StatusTable = 0x5A21D20, StatusValue = 0x400, StatusStride = 0x600;
    private const int StatusRows = 16;
    private readonly IntPtr handle;
    private readonly long image;

    private ForgeMenuProbe(IntPtr handle, long image) { this.handle = handle; this.image = image; }

    public static ForgeMenuProbe? Open(Process process)
    {
        try
        {
            if (process.MainModule is not { } module) return null;
            var handle = OpenProcess(0x0410, false, process.Id); // PROCESS_QUERY_INFORMATION | PROCESS_VM_READ
            return handle == IntPtr.Zero ? null : new ForgeMenuProbe(handle, module.BaseAddress.ToInt64());
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { return null; }
    }

    public (uint NextMode, string? Status) Read()
    {
        var mode = Read(NextOptions, 4) is { } bytes ? BitConverter.ToUInt32(bytes) : uint.MaxValue;
        for (var row = 0; row < StatusRows; row++)
        {
            if (Read(StatusTable + row * StatusStride + StatusValue, 256) is not { } text) continue;
            var end = Array.IndexOf(text, (byte)0);
            var value = Encoding.ASCII.GetString(text, 0, end < 0 ? text.Length : end);
            if ((value.StartsWith("loading ", StringComparison.Ordinal) || value.StartsWith("loaded ", StringComparison.Ordinal)) && value.Contains("levels", StringComparison.Ordinal))
                return (mode, value);
        }
        return (mode, null);
    }

    private byte[]? Read(long rva, int count)
    {
        var buffer = new byte[count];
        return ReadProcessMemory(handle, new IntPtr(image + rva), buffer, new UIntPtr((uint)count), out var read) && read.ToUInt64() == (ulong)count ? buffer : null;
    }

    public void Dispose() => CloseHandle(handle);

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr read);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
