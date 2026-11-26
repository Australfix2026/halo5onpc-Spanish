using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace H5SoloLauncher.Services;

/// <param name="State">"Saved", "Partial" (some files could not be copied; listed in Details and backup.json),
/// "Skipped" (nothing to copy or Forge is open) or "Failed". Play continues in every case.</param>
public sealed record SaveBackupResult(string State, string Message, string? Path = null, int Files = 0, long Bytes = 0, int Removed = 0, string? Details = null);

public interface ISaveBackupService
{
    Task<SaveBackupResult> BackupAsync(CancellationToken cancellation = default);
}

/// <summary>
/// Copies Halo 5: Forge's saved data (the same folders as 10_Scripts\Respaldar-Partidas.ps1: LocalState, Settings,
/// RoamingState and SystemAppData\wgs, without the launcher's regenerated LocalState\h5sololauncher\bridge) into
/// backups\&lt;yyyyMMdd-HHmmss&gt; with a SHA-256 manifest, and keeps only the newest backups. It only reads Forge's folder.
/// </summary>
public sealed partial class CampaignSaveBackup(string packageData, string backupsRoot, int keep = 5, Func<bool>? forgeRunning = null, Func<DateTime>? now = null)
    : ISaveBackupService
{
    public const string ManifestName = "MANIFEST.sha256";
    public static readonly string[] Folders = ["LocalState", "Settings", "RoamingState", System.IO.Path.Combine("SystemAppData", "wgs")];
    private static readonly string Excluded = System.IO.Path.Combine("LocalState", "h5sololauncher", "bridge");
    private const string PartialSuffix = ".partial";

    public string PackageData => packageData;
    public string BackupsRoot => backupsRoot;

    public static CampaignSaveBackup ForCurrentUser()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new(System.IO.Path.Combine(local, "Packages", WindowsForgePackageSource.PackageFamilyName),
            System.IO.Path.Combine(local, "h5sololauncher", "backups"), forgeRunning: ForgeIsRunning);
    }

    public Task<SaveBackupResult> BackupAsync(CancellationToken cancellation = default) => Task.Run(() => Run(cancellation));

    public SaveBackupResult Run(CancellationToken cancellation = default)
    {
        string? partial = null;
        try
        {
            if (!Directory.Exists(packageData))
                return new("Skipped", $"Forge's saved data folder was not found, so nothing was backed up: {packageData}");
            if (forgeRunning?.Invoke() == true)
                return new("Skipped", "Forge is already open, so its saves were not copied (they may be in use). Close Forge before Play to back them up.");
            Directory.CreateDirectory(backupsRoot);
            RemoveIncomplete();
            var name = UniqueName((now ?? (() => DateTime.Now))().ToString("yyyyMMdd-HHmmss"));
            partial = System.IO.Path.Combine(backupsRoot, name + PartialSuffix);
            Directory.CreateDirectory(partial);
            var manifest = new List<(string Relative, long Bytes, string Hash)>();
            var failed = new List<(string Relative, string Error)>();
            foreach (var folder in Folders)
            {
                var source = System.IO.Path.Combine(packageData, folder);
                // The top-level folders may be junctions to another drive (apps moved by Windows); follow those, but no nested link.
                if (Directory.Exists(source)) CopyTree(source, folder, partial, manifest, failed, cancellation);
            }
            if (manifest.Count == 0 && failed.Count > 0)
                throw new IOException($"None of the {failed.Count:N0} saved files could be read. First error: {failed[0].Relative}: {failed[0].Error}");
            manifest.Sort((a, b) => StringComparer.Ordinal.Compare(a.Relative, b.Relative));
            var lines = new StringBuilder();
            foreach (var entry in manifest) lines.Append(entry.Hash).Append("  ").Append(entry.Relative.Replace('\\', '/')).Append('\n');
            File.WriteAllText(System.IO.Path.Combine(partial, ManifestName), lines.ToString(), new UTF8Encoding(false));
            var bytes = manifest.Sum(x => x.Bytes);
            File.WriteAllText(System.IO.Path.Combine(partial, "backup.json"), JsonSerializer.Serialize(new
            {
                Format = 1, Created = DateTimeOffset.Now, Source = packageData, Folders, Files = manifest.Count, Bytes = bytes,
                Complete = failed.Count == 0, NotCopied = failed.Select(x => new { Path = x.Relative.Replace('\\', '/'), x.Error }),
                Restore = "Close Forge and the Halo app, then copy these folders back over the ones in Source. Restoring replaces the current saves."
            }, new JsonSerializerOptions { WriteIndented = true }));
            var final = System.IO.Path.Combine(backupsRoot, name);
            Directory.Move(partial, final); partial = null;
            var removed = Prune();
            var size = $"{manifest.Count:N0} files, {bytes / 1024.0 / 1024.0:N1} MiB";
            return failed.Count == 0
                ? new("Saved", $"Campaign saves backed up ({size}).", final, manifest.Count, bytes, removed)
                : new("Partial", $"Campaign saves partly backed up ({size}); {failed.Count:N0} file(s) could not be copied, first: {failed[0].Relative} ({failed[0].Error}).",
                    final, manifest.Count, bytes, removed, string.Join('\n', failed.Select(x => $"{x.Relative}: {x.Error}")));
        }
        catch (OperationCanceledException)
        {
            Discard(partial);
            return new("Skipped", "The save backup was cancelled.");
        }
        catch (Exception error)
        {
            Discard(partial);
            return new("Failed", "Campaign saves could not be backed up: " + error.Message, Details: error.ToString());
        }
    }

    private static void CopyTree(string sourceRoot, string relativeRoot, string destinationRoot, List<(string, long, string)> manifest,
        List<(string, string)> failed, CancellationToken cancellation)
    {
        var pending = new Stack<(string Source, string Relative)>();
        pending.Push((sourceRoot, relativeRoot));
        while (pending.TryPop(out var current))
        {
            Directory.CreateDirectory(System.IO.Path.Combine(destinationRoot, current.Relative));
            foreach (var entry in new DirectoryInfo(current.Source).EnumerateFileSystemInfos())
            {
                cancellation.ThrowIfCancellationRequested();
                var relative = System.IO.Path.Combine(current.Relative, entry.Name);
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue; // Same as robocopy /XJ in the manual script.
                if (entry is DirectoryInfo)
                {
                    if (!relative.Equals(Excluded, StringComparison.OrdinalIgnoreCase)) pending.Push((entry.FullName, relative));
                    continue;
                }
                var target = System.IO.Path.Combine(destinationRoot, relative);
                try { var (length, digest) = CopyPlain(entry.FullName, target, cancellation); manifest.Add((relative, length, digest)); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // One unreadable file must not cost the rest of the backup: record it and keep going.
                    try { if (File.Exists(target)) File.Delete(target); } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
                    failed.Add((relative, error.Message));
                }
            }
        }
    }

    /// <summary>
    /// Copies the file's contents into a new, ordinary file and returns its length and SHA-256.
    /// </summary>
    /// <remarks>
    /// Forge's app data on a secondary drive is EFS-encrypted. File.Copy keeps that encryption and failed with
    /// "the specified file could not be encrypted" when the backup folder cannot hold it (25/11/2026). Reading through a
    /// stream returns the plain bytes (as robocopy did for Respaldar-Partidas.ps1), so the backup is a decrypted copy
    /// that can be restored without the original key. The hash covers exactly the bytes written.
    /// </remarks>
    internal static (long Bytes, string Hash) CopyPlain(string source, string target, CancellationToken cancellation)
    {
        long total = 0; string digest;
        using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan))
        using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            var buffer = new byte[81920]; int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancellation.ThrowIfCancellationRequested();
                output.Write(buffer, 0, read); hash.AppendData(buffer, 0, read); total += read;
            }
            output.Flush(true);
            digest = Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(source));
        return (total, digest);
    }

    private string UniqueName(string stamp)
    {
        var name = stamp;
        for (var i = 2; Directory.Exists(System.IO.Path.Combine(backupsRoot, name)) || Directory.Exists(System.IO.Path.Combine(backupsRoot, name + PartialSuffix)); i++)
            name = $"{stamp}-{i}";
        return name;
    }

    /// <summary>Keeps the newest <c>keep</c> completed backups. Only folders this class names are ever removed.</summary>
    private int Prune()
    {
        var backups = new DirectoryInfo(backupsRoot).EnumerateDirectories()
            .Where(x => BackupName().IsMatch(x.Name) && !x.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .OrderByDescending(x => x.Name, StringComparer.Ordinal).ToArray();
        var removed = 0;
        foreach (var old in backups.Skip(Math.Max(1, keep)))
        {
            try { old.Delete(true); removed++; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* Try again after the next backup. */ }
        }
        return removed;
    }

    private void RemoveIncomplete()
    {
        foreach (var stale in new DirectoryInfo(backupsRoot).EnumerateDirectories("*" + PartialSuffix))
            if (BackupName().IsMatch(stale.Name[..^PartialSuffix.Length]) && !stale.Attributes.HasFlag(FileAttributes.ReparsePoint)) Discard(stale.FullName);
    }

    private static void Discard(string? folder)
    {
        if (folder is null) return;
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static bool ForgeIsRunning()
    {
        var processes = Process.GetProcessesByName("halo5forge");
        try { return processes.Length > 0; }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    [GeneratedRegex(@"^\d{8}-\d{6}(-\d+)?$")]
    private static partial Regex BackupName();
}
