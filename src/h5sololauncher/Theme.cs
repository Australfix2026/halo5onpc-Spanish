using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace H5SoloLauncher;

/// <summary>
/// The launcher's look is "Bitácora" (Theme.xaml), chosen by Felipe on 29/11: one dark console style for every window,
/// whatever the Windows theme. This only gives the title bar the same dark colour.
/// </summary>
public static class Theme
{
    /// <summary>Asks Windows for a dark title bar (Windows 10 2004+ / 11; ignored elsewhere).</summary>
    public static void DarkTitleBar(Window window)
    {
        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle; var on = 1;
            if (DwmSetWindowAttribute(handle, 20, ref on, sizeof(int)) != 0) DwmSetWindowAttribute(handle, 19, ref on, sizeof(int)); // 19 = before 20H1
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { }
    }
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}

/// <summary>Text in capitals (labels and main buttons), or in lower case with the parameter "lower" (text links).</summary>
public sealed class UpperConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var text = value?.ToString() ?? string.Empty;
        var spanish = CultureInfo.GetCultureInfo("es-ES");
        return parameter as string == "lower" ? text.ToLower(spanish) : text.ToUpper(spanish);
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
