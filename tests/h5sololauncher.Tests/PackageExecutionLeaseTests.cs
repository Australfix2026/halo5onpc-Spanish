using H5SoloLauncher.Core.Forge;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class PackageExecutionLeaseTests
{
    private sealed class Control : IPackageExecutionControl
    {
        public List<string> Calls { get; } = [];
        public string? FailAt;
        private void Run(string action)
        {
            Calls.Add(action);
            if (FailAt == action) throw new InvalidOperationException(action);
        }
        public void PreventSuspension() => Run("prevent");
        public void Resume() => Run("resume");
        public void Restore() => Run("restore");
        public void Dispose() => Run("release");
    }

    [Fact]
    public void KeepsPreventionUntilTheSessionEndsAndReleasesOnce()
    {
        var control = new Control();
        var lease = PackageExecutionLease.Acquire(control);
        Assert.Equal(new[] { "prevent", "resume" }, control.Calls);
        lease.Dispose();
        lease.Dispose();
        Assert.Equal(new[] { "prevent", "resume", "restore", "release" }, control.Calls);
    }

    [Fact]
    public void ResumeFailureRestoresNormalLifetimeAndReleasesControl()
    {
        var control = new Control { FailAt = "resume" };
        Assert.Equal("resume", Assert.Throws<InvalidOperationException>(() => PackageExecutionLease.Acquire(control)).Message);
        Assert.Equal(new[] { "prevent", "resume", "restore", "release" }, control.Calls);
    }

    [Fact]
    public void FailedPreventionDoesNotResumeThePackageAndStillReleasesControl()
    {
        var control = new Control { FailAt = "prevent" };
        Assert.Throws<InvalidOperationException>(() => PackageExecutionLease.Acquire(control));
        Assert.Equal(new[] { "prevent", "release" }, control.Calls);
    }

    [Fact]
    public void RestoreFailureStillReleasesTheNativeInterface()
    {
        var control = new Control { FailAt = "restore" };
        var lease = PackageExecutionLease.Acquire(control);
        Assert.Throws<InvalidOperationException>(lease.Dispose);
        lease.Dispose();
        Assert.Equal(new[] { "prevent", "resume", "restore", "release" }, control.Calls);
    }

    [Fact]
    public void SessionFailureStillRestoresNormalLifetime()
    {
        var control = new Control();
        Assert.Throws<InvalidOperationException>((Action)(() =>
        {
            using var lease = PackageExecutionLease.Acquire(control);
            throw new InvalidOperationException("helper failure");
        }));
        Assert.Equal(new[] { "prevent", "resume", "restore", "release" }, control.Calls);
    }
}