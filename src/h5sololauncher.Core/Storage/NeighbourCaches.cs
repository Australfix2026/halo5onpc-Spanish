using System.Runtime.InteropServices;

namespace H5SoloLauncher.Core.Storage;

/// <summary>
/// Finds other launcher caches next to a cache (siblings, and siblings' h5sololauncher-cache subfolders), e.g. the
/// English cache when a Spanish cache is prepared beside it. Their content-addressed results can be reused only
/// after the same full verification the owning stage applies to its own files.
/// </summary>
public static class NeighbourCaches
{
    public static IReadOnlyList<string> Roots(string root, int limit = 4)
    {
        List<string> result = [];
        try
        {
            var self = Path.GetFullPath(root).TrimEnd('\\');
            var parent = Path.GetDirectoryName(self); var grandparent = parent is null ? null : Path.GetDirectoryName(parent);
            IEnumerable<string> Candidates(string? folder) => folder is null || !Directory.Exists(folder) ? [] :
                Directory.EnumerateDirectories(folder).SelectMany(x => new[] { x, Path.Combine(x, "h5sololauncher-cache") });
            foreach (var candidate in Candidates(parent).Concat(Candidates(grandparent)).Select(x => Path.GetFullPath(x).TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (result.Count >= limit) break;
                if (candidate.Equals(self, StringComparison.OrdinalIgnoreCase) || !File.Exists(Path.Combine(candidate, "cache.json"))) continue;
                if (new DirectoryInfo(candidate).Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                result.Add(candidate);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return result;
    }

    /// <summary>Places <paramref name="source"/> at <paramref name="target"/> as a hard link when both are on one NTFS volume, otherwise copies it.</summary>
    public static bool LinkOrCopy(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (OperatingSystem.IsWindows() && CreateHardLinkW(target, source, 0)) return true;
        var temporary = target + ".tmp"; File.Copy(source, temporary, true); File.Move(temporary, target, true); return false;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkW(string fileName, string existingFileName, nint security);
}
