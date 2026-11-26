namespace H5SoloLauncher.Core.Forge;

public interface IPackageExecutionControl : IDisposable
{
    void PreventSuspension();
    void Resume();
    void Restore();
}

/// <summary>Keeps a package runnable only while its native helper session is owned.</summary>
public sealed class PackageExecutionLease : IDisposable
{
    private IPackageExecutionControl? control;
    private bool enabled;
    private PackageExecutionLease(IPackageExecutionControl control) => this.control = control;

    public static PackageExecutionLease Acquire(IPackageExecutionControl control)
    {
        var lease = new PackageExecutionLease(control);
        try
        {
            control.PreventSuspension();
            lease.enabled = true;
            control.Resume();
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        var owned = Interlocked.Exchange(ref control, null);
        if (owned is null) return;
        try { if (enabled) owned.Restore(); }
        finally { owned.Dispose(); }
    }
}