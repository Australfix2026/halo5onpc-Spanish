using H5SoloLauncher.Core.Forge;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class PackageExecutionPoolTests
{
    private sealed class Control : IPackageExecutionControl
    {
        public int Prevented, Resumed, Restored, Released;
        public bool Fail;
        public void PreventSuspension() { Prevented++; if (Fail) throw new InvalidOperationException("prevent"); }
        public void Resume() => Resumed++;
        public void Restore() => Restored++;
        public void Dispose() => Released++;
    }

    [Fact]
    public void HelperDisposalDoesNotReleaseTheOwningPreparationGuard()
    {
        var pool=new PackageExecutionPool();var control=new Control();
        var operation=pool.Acquire("forge",()=>control);
        using(pool.Acquire("forge",()=>throw new Exception("must reuse"))) { }
        Assert.Equal(1,control.Prevented);Assert.Equal(1,control.Resumed);
        Assert.Equal(0,control.Restored);Assert.Equal(0,control.Released);
        operation.Dispose();operation.Dispose();
        Assert.Equal(1,control.Restored);Assert.Equal(1,control.Released);
    }

    [Fact]
    public void LastOwnerRestoresEvenWhenReferencesAreReleasedOutOfOrder()
    {
        var pool=new PackageExecutionPool();var control=new Control();
        var outer=pool.Acquire("forge",()=>control);var inner=pool.Acquire("forge",()=>control);
        outer.Dispose();Assert.Equal(0,control.Restored);
        inner.Dispose();Assert.Equal(1,control.Restored);Assert.Equal(1,control.Released);
    }

    [Fact]
    public void FailedAcquisitionDoesNotLeaveAReusableBrokenEntry()
    {
        var pool=new PackageExecutionPool();var broken=new Control{Fail=true};
        Assert.Throws<InvalidOperationException>(()=>pool.Acquire("forge",()=>broken));
        Assert.Equal(1,broken.Released);
        var fresh=new Control();using(pool.Acquire("forge",()=>fresh)) { }
        Assert.Equal(1,fresh.Resumed);Assert.Equal(1,fresh.Restored);
    }

    [Fact]
    public void DifferentPackagesHaveIndependentLifetimes()
    {
        var pool=new PackageExecutionPool();var forge=new Control();var halo=new Control();
        var a=pool.Acquire("forge",()=>forge);var b=pool.Acquire("halo",()=>halo);
        a.Dispose();Assert.Equal(1,forge.Restored);Assert.Equal(0,halo.Restored);
        b.Dispose();Assert.Equal(1,halo.Restored);
    }

    [Fact]
    public void ConcurrentReferenceReleaseRestoresExactlyOnce()
    {
        var pool=new PackageExecutionPool();var control=new Control();
        var references=Enumerable.Range(0,16).Select(_=>pool.Acquire("forge",()=>control)).ToArray();
        Parallel.ForEach(references,reference=>{reference.Dispose();reference.Dispose();});
        Assert.Equal(1,control.Prevented);Assert.Equal(1,control.Restored);Assert.Equal(1,control.Released);
    }
}