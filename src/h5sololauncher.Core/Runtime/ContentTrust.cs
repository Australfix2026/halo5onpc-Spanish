using System.Runtime.InteropServices;
using System.Text.Json;
using H5SoloLauncher.Core.Storage;
using Microsoft.Win32.SafeHandles;

namespace H5SoloLauncher.Core.Runtime;

/// <summary>
/// Remembers which generated game files Forge has already verified with a full SHA-256 pass, so later startups
/// can skip re-hashing files that have not changed. A file is only trusted when its volume serial, NTFS file ID,
/// size, last-write time and NTFS update sequence number (USN, advanced by every write to the file) all still
/// match. The native verifier inside Forge re-reads these values on its own locked handle and falls back to a
/// full hash on any difference or when the USN cannot be read. Deleting the record forces a full check.
/// </summary>
public static class ContentTrust
{
    public const string FileName = "content-trust.json";
    public const int Format = 1;
    public sealed record Fingerprint(uint Volume, ulong FileIndex, long Bytes, long LastWrite, long Usn);
    public sealed record Entry(string CachePath, string Sha256, Fingerprint Fingerprint);
    private sealed record Store(int Format, Entry[] Entries);

    public static string PathIn(string cacheRoot) => SafePaths.Child(cacheRoot, FileName);

    /// <summary>Trusted fingerprints keyed by cache path; only entries whose recorded digest matches <paramref name="files"/>.</summary>
    public static IReadOnlyDictionary<string, Fingerprint> Load(string cacheRoot, IEnumerable<CampaignFile> files)
    {
        var result = new Dictionary<string, Fingerprint>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var path = PathIn(cacheRoot);
            if (!File.Exists(path) || new FileInfo(path).Length > 4 * 1024 * 1024) return result;
            var store = JsonSerializer.Deserialize<Store>(File.ReadAllBytes(path));
            if (store is null || store.Format != Format || store.Entries is null) return result;
            var expected = files.ToDictionary(x => x.CachePath, x => x.Sha256, StringComparer.OrdinalIgnoreCase);
            foreach (var entry in store.Entries)
                if (entry?.Fingerprint is not null && expected.TryGetValue(entry.CachePath, out var sha) && sha.Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase))
                    result[entry.CachePath] = entry.Fingerprint;
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException or CacheException) { result.Clear(); }
        return result;
    }

    /// <summary>Records the current fingerprint of each file. Call only while Forge holds the verified files open without write sharing.</summary>
    public static int Save(string cacheRoot, IEnumerable<CampaignFile> files)
    {
        var entries = new List<Entry>();
        foreach (var file in files)
        {
            var fingerprint = Read(SafePaths.Child(cacheRoot, file.CachePath));
            if (fingerprint is not null) entries.Add(new(file.CachePath, file.Sha256.ToUpperInvariant(), fingerprint));
        }
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Store(Format, entries.ToArray()));
        var path = PathIn(cacheRoot); var temporary = path + ".tmp";
        File.WriteAllBytes(temporary, bytes); File.Move(temporary, path, true);
        return entries.Count;
    }

    /// <summary>Removes the record so the next Play verifies every file in full.</summary>
    public static bool Forget(string cacheRoot)
    {
        var path = PathIn(cacheRoot); if (!File.Exists(path)) return false;
        File.Delete(path); return true;
    }

    public static Fingerprint? Read(string path)
    {
        if (!OperatingSystem.IsWindows()) return null;
        using var handle = Native.CreateFileW(path, 0x80000000 /* GENERIC_READ */, 0x1 /* FILE_SHARE_READ */, 0, 3 /* OPEN_EXISTING */, 0x00200000 /* FILE_FLAG_OPEN_REPARSE_POINT */, 0);
        if (handle.IsInvalid) return null;
        if (!Native.GetFileInformationByHandle(handle, out var info) || (info.Attributes & (0x400 | 0x10)) != 0) return null;
        var usn = ReadUsn(handle); if (usn is null) return null;
        return new(info.VolumeSerialNumber, ((ulong)info.FileIndexHigh << 32) | info.FileIndexLow,
            ((long)info.FileSizeHigh << 32) | info.FileSizeLow, ((long)info.LastWriteHigh << 32) | info.LastWriteLow, usn.Value);
    }

    private static long? ReadUsn(SafeFileHandle handle)
    {
        // FSCTL_READ_FILE_USN_DATA asking for a version 2 record; Usn is at offset 24 of USN_RECORD_V2.
        var input = new byte[] { 2, 0, 2, 0 }; var output = new byte[1024];
        if (!Native.DeviceIoControl(handle, 0x000900EB, input, input.Length, output, output.Length, out var returned, 0) || returned < 32) return null;
        if (BitConverter.ToUInt16(output, 4) != 2) return null;
        return BitConverter.ToInt64(output, 24);
    }

    private static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct FileInformation
        {
            public uint Attributes; public uint CreationLow, CreationHigh, AccessLow, AccessHigh, LastWriteLow, LastWriteHigh;
            public uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool DeviceIoControl(SafeFileHandle handle, uint code, byte[] input, int inputSize, byte[] output, int outputSize, out int returned, nint overlapped);
    }
}
