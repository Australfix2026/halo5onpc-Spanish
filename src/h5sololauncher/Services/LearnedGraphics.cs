using System.Diagnostics;
using System.IO;
using H5SoloLauncher.Core.Forge;

namespace H5SoloLauncher.Services;

/// <summary>
/// What "Precompilar gráficos" learns, kept by the helper inside Forge in its own LocalState (Forge cannot write
/// elsewhere): learned.h5pso (pipeline descriptors) and library.bin (the driver's compiled copies).
/// </summary>
public sealed class LearnedGraphics(string folder, Func<bool> forgeRunning)
{
    public enum ClearResult { Cleared, Nothing, ForgeOpen, Failed }
    public string Folder => folder;

    public static LearnedGraphics ForCurrentUser() => new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Packages", WindowsForgePackageSource.PackageFamilyName, "LocalState", "h5sololauncher", "graphics"), ForgeIsRunning);

    public long Size()
    {
        try { return Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles().Sum(x => x.Length) : 0; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>Deletes only this folder, and never while Forge is open (it keeps the files in use).</summary>
    public ClearResult Clear()
    {
        if (forgeRunning()) return ClearResult.ForgeOpen;
        try
        {
            if (!Directory.Exists(folder)) return ClearResult.Nothing;
            Directory.Delete(folder, true);
            return ClearResult.Cleared;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return ClearResult.Failed; }
    }

    private static bool ForgeIsRunning()
    {
        var processes = Process.GetProcessesByName("halo5forge");
        try { return processes.Length > 0; }
        finally { foreach (var process in processes) process.Dispose(); }
    }
}