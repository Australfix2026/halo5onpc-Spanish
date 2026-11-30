using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace H5SoloLauncher;

/// <summary>Keep each normal window inside its own monitor's work area, including mixed-DPI desktops.</summary>
public static class WindowPlacement
{
    public readonly record struct Bounds(double Left, double Top, double Width, double Height);

    public static Bounds Fit(Bounds window, Bounds workArea, double margin = 12)
    {
        var inset = Math.Max(0, Math.Min(margin, Math.Min(workArea.Width, workArea.Height) / 4));
        var width = Math.Min(window.Width, Math.Max(1, workArea.Width - inset * 2));
        var height = Math.Min(window.Height, Math.Max(1, workArea.Height - inset * 2));
        // A window not placed yet reports NaN; a work area narrower than the window leaves no range. Centre in both cases
        // instead of letting Math.Clamp throw (it rejects min > max) or passing NaN on to WPF.
        static double Place(double value, double start, double length, double size, double inset)
        {
            double low = start + inset, high = start + length - inset - size;
            if (double.IsNaN(value) || double.IsInfinity(value) || high < low) return start + Math.Max(0, (length - size) / 2);
            return Math.Clamp(value, low, high);
        }
        return new Bounds(Place(window.Left, workArea.Left, workArea.Width, width, inset), Place(window.Top, workArea.Top, workArea.Height, height, inset), width, height);
    }

    public static void Attach(Window window)
    {
        HwndSource? source = null;
        var minimumWidth = window.MinWidth;
        var minimumHeight = window.MinHeight;
        var pending = false;

        void Constrain()
        {
            pending = false;
            if (!window.IsVisible || source?.CompositionTarget is not { } composition) return;
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(MonitorFromWindow(source.Handle, 2), ref info)) return;
            var transform = composition.TransformFromDevice;
            var origin = transform.Transform(new Point(info.Work.Left, info.Work.Top));
            var extent = transform.Transform(new Point(info.Work.Right, info.Work.Bottom));
            var work = new Bounds(origin.X, origin.Y, extent.X - origin.X, extent.Y - origin.Y);
            var position = Fit(new Bounds(window.Left, window.Top, window.ActualWidth, window.ActualHeight), work);
            // The minimum may need to shrink on a small display or at a large text scale.
            window.MinWidth = Math.Min(minimumWidth, work.Width - 24);
            window.MinHeight = Math.Min(minimumHeight, work.Height - 24);
            window.MaxWidth = Math.Max(1, work.Width - 24);
            window.MaxHeight = Math.Max(1, work.Height - 24);
            if (window.WindowState != WindowState.Normal) return;
            window.Width = position.Width;
            window.Height = position.Height;
            window.Left = position.Left;
            window.Top = position.Top;
        }

        void Schedule()
        {
            if (pending) return;
            pending = true;
            window.Dispatcher.InvokeAsync(Constrain, DispatcherPriority.Loaded);
        }

        IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // Move/resize finished, monitor DPI changed, display changed, or work area changed.
            if (message is 0x0232 or 0x02E0 or 0x007E or 0x001A) Schedule();
            return IntPtr.Zero;
        }

        window.SourceInitialized += (_, _) =>
        {
            Theme.DarkTitleBar(window);
            source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
            source?.AddHook(Hook);
        };
        window.Loaded += (_, _) => Schedule();
        window.Closed += (_, _) => source?.RemoveHook(Hook);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
