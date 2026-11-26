using System.Runtime.CompilerServices;

namespace H5SoloLauncher.Tests;

/// <summary>
/// Sends every launcher/worker log written during the test run (including worker processes started by tests,
/// which inherit the environment) to a temporary folder instead of the player's real logs.
/// </summary>
internal static class TestLogIsolation
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        var folder = Path.Combine(Path.GetTempPath(), "h5-test-logs-" + Environment.ProcessId);
        Directory.CreateDirectory(folder);
        Environment.SetEnvironmentVariable("H5SOLO_LOG_DIR", folder);
    }
}
