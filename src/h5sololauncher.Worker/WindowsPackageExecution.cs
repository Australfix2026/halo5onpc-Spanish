using System.Runtime.InteropServices;
using H5SoloLauncher.Core;
using H5SoloLauncher.Core.Forge;

namespace H5SoloLauncher.Worker;

internal sealed class WindowsPackageExecution : IPackageExecutionControl
{
    private static readonly PackageExecutionPool Sessions = new();
    private object? instance;
    private readonly IPackageDebugSettings settings;
    private readonly string package;

    private WindowsPackageExecution(PackageTarget target)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Package execution requires Windows.");
        PackageTarget.Verify(target);
        package = target.PackageFullName;
        instance = new PackageDebugSettings();
        try { settings = (IPackageDebugSettings)instance; }
        catch { Dispose(); throw; }
    }

    internal static IDisposable Acquire(PackageTarget target)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Package execution requires Windows.");
        PackageTarget.Verify(target);
        return Sessions.Acquire(target.PackageFullName, () => new WindowsPackageExecution(target));
    }

    public void PreventSuspension() => Check(settings.EnableDebugging(package, null, 0), "prevent automatic suspension");
    public void Resume() => Check(settings.Resume(package), "resume the app");
    public void Restore() => Check(settings.DisableDebugging(package), "restore normal app lifetime management");

    private void Check(int result, string action)
    {
        if (result < 0)
            throw new CacheException("PACKAGE_EXECUTION_FAILED", $"Windows couldn't {action} for {package} (HRESULT 0x{result:X8}). Close Halo and Forge completely, then use Start Forge under the same Windows account.");
    }

    public void Dispose()
    {
        var owned = Interlocked.Exchange(ref instance, null);
        if (owned is not null && OperatingSystem.IsWindows()) Marshal.FinalReleaseComObject(owned);
    }

    [ComImport, Guid("B1AEC16F-2383-4852-B0E9-8F0B1DC66B4D")]
    private class PackageDebugSettings { }

    // Vtable order from the Windows SDK's ShObjIdl_core.h. Suspend occupies slot 3.
    [ComImport, Guid("F27C3930-8029-4AD1-94E3-3DBA417810C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPackageDebugSettings
    {
        [PreserveSig] int EnableDebugging([MarshalAs(UnmanagedType.LPWStr)] string fullName, [MarshalAs(UnmanagedType.LPWStr)] string? debuggerCommandLine, nint environment);
        [PreserveSig] int DisableDebugging([MarshalAs(UnmanagedType.LPWStr)] string fullName);
        [PreserveSig] int Suspend([MarshalAs(UnmanagedType.LPWStr)] string fullName);
        [PreserveSig] int Resume([MarshalAs(UnmanagedType.LPWStr)] string fullName);
    }
}