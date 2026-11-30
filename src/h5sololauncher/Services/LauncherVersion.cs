using System.Reflection;
using System.Text.RegularExpressions;

namespace H5SoloLauncher.Services;

/// <summary>
/// The launcher's own version (InformationalVersion, e.g. 0.12.0-es.1+local.20261125-101500-123). Upstream and local
/// builds share the assembly version 0.12.0, so this string is what identifies a build in the window, details and logs.
/// </summary>
public static partial class LauncherVersion
{
    public const string ReleaseName = "Preparación launcher oficial";
    public static string Informational { get; } = Read(typeof(LauncherVersion).Assembly);

    /// <summary>Short form for the window title: the git commit the SDK appends is dropped and build metadata is shown in brackets.</summary>
    public static string Display => Shorten(Informational);

    public static string Read(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? assembly.GetName().Version?.ToString() ?? "unknown";

    public static string Shorten(string informational)
    {
        var withoutCommit = SourceRevision().Replace(informational, string.Empty);
        var plus = withoutCommit.IndexOf('+');
        return plus < 0 ? withoutCommit : $"{withoutCommit[..plus]} ({withoutCommit[(plus + 1)..]})";
    }

    [GeneratedRegex("[+.][0-9a-fA-F]{40}$")]
    private static partial Regex SourceRevision();
}
