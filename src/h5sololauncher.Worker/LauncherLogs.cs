namespace H5SoloLauncher.Worker;

/// <summary>
/// Folder for the launcher's own startup/play logs. Automated tests set H5SOLO_LOG_DIR so synthetic runs never
/// write into the player's real logs (they used to add FORGE_IDENTITY_INVALID "D:\Forge" lines there).
/// </summary>
internal static class LauncherLogs
{
    public const string OverrideVariable = "H5SOLO_LOG_DIR";
    public static string Directory
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable(OverrideVariable);
            return !string.IsNullOrWhiteSpace(custom) && Path.IsPathFullyQualified(custom)
                ? custom
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "h5sololauncher", "logs");
        }
    }
}
