namespace H5SoloLauncher.Core.Forge;

/// <summary>Nested helpers share one lifetime guard with their owning operation.</summary>
public sealed class PackageExecutionPool
{
    private readonly object gate = new();
    private readonly Dictionary<string, Entry> active = new(StringComparer.Ordinal);
    private sealed class Entry(PackageExecutionLease lease)
    {
        public PackageExecutionLease Lease { get; } = lease;
        public int References = 1;
    }

    public IDisposable Acquire(string package, Func<IPackageExecutionControl> create)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(package);
        lock (gate)
        {
            if (active.TryGetValue(package, out var existing))
            {
                existing.References++;
                return new Reference(this, package, existing);
            }
            var entry = new Entry(PackageExecutionLease.Acquire(create()));
            active.Add(package, entry);
            return new Reference(this, package, entry);
        }
    }

    private void Release(string package, Entry entry)
    {
        lock (gate)
        {
            if (--entry.References != 0) return;
            active.Remove(package);
            entry.Lease.Dispose();
        }
    }

    private sealed class Reference(PackageExecutionPool pool, string package, Entry entry) : IDisposable
    {
        private PackageExecutionPool? owner = pool;
        public void Dispose() => Interlocked.Exchange(ref owner, null)?.Release(package, entry);
    }
}