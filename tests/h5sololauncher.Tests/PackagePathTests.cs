using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using H5SoloLauncher.Core;
using H5SoloLauncher.Core.Storage;
using Xunit;

namespace H5SoloLauncher.Tests;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class PackagePathTests
{
    [Fact]
    public void RegisteredPackageDoesNotRequireListingItsParent()
    {
        using var fixture = new RestrictedPackageFixture(chain: false);
        fixture.DenyParentListing();
        Assert.Throws<UnauthorizedAccessException>(() => Directory.GetFileSystemEntries(fixture.Work));
        SafePaths.PackageRoot(fixture.Registered);
        Assert.Equal(Path.Combine(fixture.Registered, "halo5forge.exe"),
            SafePaths.PackageChild(fixture.Registered, "halo5forge.exe"));
        Assert.True(SafePaths.PackageChildMatches(fixture.Registered, "halo5forge.exe",
            Path.Combine(fixture.Physical, "halo5forge.exe")));
    }

    [Fact]
    public void RegisteredPackageRejectsAnAdditionalTargetJunction()
    {
        using var fixture = new RestrictedPackageFixture(chain: true);
        Assert.Equal("PATH_LINKED", Assert.Throws<CacheException>(() =>
            SafePaths.PackageRoot(fixture.Registered)).Code);
    }

    [Fact]
    public void ResolvedPackageDataRootAllowsOwnedFilesButKeepsCacheLinksForbidden()
    {
        using var fixture = new RestrictedPackageFixture(chain: false);
        var physical = SafePaths.PhysicalPackageRoot(fixture.Registered);
        Assert.Equal(fixture.Physical, physical);
        var bridge = SafePaths.Child(physical, "h5sololauncher/bridge");
        Directory.CreateDirectory(bridge);
        var marker = SafePaths.Child(bridge, "probe.pending");
        File.WriteAllText(marker, "synthetic");
        Assert.Equal("synthetic", File.ReadAllText(Path.Combine(fixture.Physical, "h5sololauncher/bridge/probe.pending")));
        Assert.Equal("PATH_LINKED", Assert.Throws<CacheException>(() =>
            SafePaths.Child(fixture.Registered, "h5sololauncher/bridge/probe.pending")).Code);
    }
    private sealed class RestrictedPackageFixture : IDisposable
    {
        public string Work { get; } = Path.Combine(Path.GetTempPath(), "h5-package-restricted-" + Guid.NewGuid().ToString("N"));
        public string Physical => Path.Combine(Work, "physical");
        public string Registered => Path.Combine(Work, "registered");
        private string Intermediate => Path.Combine(Work, "intermediate");
        private DirectorySecurity? originalAcl;

        public RestrictedPackageFixture(bool chain)
        {
            Directory.CreateDirectory(Physical);
            File.WriteAllBytes(Path.Combine(Physical, "halo5forge.exe"), [1]);
            try
            {
                if (chain) CreateJunction(Intermediate, Physical);
                CreateJunction(Registered, chain ? Intermediate : Physical);
            }
            catch { Dispose(); throw; }
        }

        public void DenyParentListing()
        {
            var directory = new DirectoryInfo(Work);
            originalAcl = directory.GetAccessControl();
            var restricted = directory.GetAccessControl();
            restricted.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,
                FileSystemRights.ListDirectory, AccessControlType.Deny));
            directory.SetAccessControl(restricted);
        }

        private static void CreateJunction(string link, string target)
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
            {
                UseShellExecute = false, CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true, RedirectStandardError = true
            })!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }

        public void Dispose()
        {
            var owned = Path.GetFullPath(Work);
            var expectedParent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
            if (!string.Equals(Path.GetDirectoryName(owned), expectedParent, StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(owned).StartsWith("h5-package-restricted-", StringComparison.Ordinal))
                throw new InvalidOperationException("Refusing fixture cleanup outside its own temporary folder.");
            if (originalAcl is not null)
            {
                var restored = new DirectorySecurity();
                restored.SetSecurityDescriptorBinaryForm(originalAcl.GetSecurityDescriptorBinaryForm(),
                    AccessControlSections.Access);
                new DirectoryInfo(Work).SetAccessControl(restored);
            }
            SafePaths.NoLinks(Work);
            if (Directory.Exists(Registered)) Directory.Delete(Registered);
            if (Directory.Exists(Intermediate)) Directory.Delete(Intermediate);
            if (Directory.Exists(Work)) Directory.Delete(Work, recursive: true);
        }
    }
    [Fact]
    public void RegisteredPackageJunctionAllowsFilesButRejectsLinkedChildren()
    {
        var work = Path.Combine(Path.GetTempPath(), "h5-package-path-" + Guid.NewGuid().ToString("N"));
        var physical = Path.Combine(work, "physical");
        var registered = Path.Combine(work, "registered");
        Directory.CreateDirectory(physical);
        try
        {
            using var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{registered}\" \"{physical}\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
            mklink.WaitForExit();
            Assert.Equal(0, mklink.ExitCode);

            var executable = Path.Combine(physical, "halo5forge.exe");
            File.WriteAllBytes(executable, [1]);
            Assert.Equal(Path.Combine(registered, "halo5forge.exe"), SafePaths.PackageChild(registered, "halo5forge.exe"));
            Assert.True(SafePaths.PackageChildMatches(registered, "halo5forge.exe", executable));
            Assert.True(SafePaths.PackageChildMatches(registered, "halo5forge.exe", Path.Combine(registered, "halo5forge.exe")));

            var nested = Path.Combine(physical, "nested");
            using var nestedLink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{nested}\" \"{work}\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
            nestedLink.WaitForExit();
            Assert.Equal(0, nestedLink.ExitCode);
            Assert.Equal("PATH_LINKED", Assert.Throws<CacheException>(() => SafePaths.PackageChild(registered, "nested/file.bin")).Code);
        }
        finally
        {
            if (Directory.Exists(registered)) Directory.Delete(registered);
            if (Directory.Exists(Path.Combine(physical, "nested"))) Directory.Delete(Path.Combine(physical, "nested"));
            if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
        }
    }
}
