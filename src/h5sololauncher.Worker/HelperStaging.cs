using System.Security.Cryptography;
using H5SoloLauncher.Core;
using H5SoloLauncher.Core.Storage;

namespace H5SoloLauncher.Worker;

/// <summary>
/// Chooses where a package helper DLL is staged inside the app's LocalState bridge folder.
/// </summary>
/// <remarks>
/// The Windows DLL loader (LoadLibraryW in the launcher and inside Forge, which is not long-path aware)
/// rejects paths near MAX_PATH with ERROR_FILENAME_EXCED_RANGE (0x800700CE). LocalState may be redirected
/// to a long X:\WpSystem\&lt;SID&gt;\... root when the app is installed on another drive, so helpers are
/// staged under a 16-hex-digit SHA-256 prefix instead of the full 64-digit hash. The staged copy is still
/// compared against the full hash of the launcher's DLL before it is loaded.
/// </remarks>
public static class HelperStaging
{
    public const int HashFolderLength = 16;
    public const int MaxPathLength = 240;

    public static string Path(string bridge, string helperName, byte[] bytes)
    {
        if (System.IO.Path.GetFileName(helperName) != helperName) throw new ArgumentException("Helper name must be a file name.", nameof(helperName));
        var hash = Convert.ToHexString(SHA256.HashData(bytes), 0, HashFolderLength / 2).ToLowerInvariant();
        var staged = SafePaths.Child(SafePaths.Child(bridge, hash), helperName);
        if (staged.Length > MaxPathLength)
            throw new CacheException("FORGE_HELPER_PATH_TOO_LONG",
                $"The app data folder path is too long for Windows to load the launcher helper ({staged.Length} characters, limit {MaxPathLength}): {staged}");
        return staged;
    }
}
