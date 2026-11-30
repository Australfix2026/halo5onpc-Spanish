using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using H5SoloLauncher;
using H5SoloLauncher.Models;
using H5SoloLauncher.Services;
using H5SoloLauncher.ViewModels;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Off-screen only: no Show(), desktop input, real settings, Forge, or campaign files.
        var destination = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(destination);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var results = new List<object>();
        foreach (var (width, height, scale) in new[] { (744d, 581d, 1d), (744d, 581d, 1.5d), (600d, 280d, 2d), (450d, 400d, 1d) })
        {
            foreach (var view in new[] { "principal", "opciones", "opciones-herramientas", "asistente-1", "asistente-2", "asistente-3", "asistente-4", "mensaje" })
            {
                var settings = new PreviewSettings();
                var campaign = new CampaignDumpViewModel(new CampaignDumpValidator(), settings);
                var cache = new CacheViewModel(settings, new IndexWorkerClient());
                var screen = new LauncherScreen(new MainWindowViewModel(new PreviewChecker(), campaign, cache), settings);
                Window window;
                if (view == "mensaje")
                    window = new MessageWindow("No se pudo abrir la campaña", "Puedes copiar los detalles y volver a intentarlo.", "Información de diagnóstico de ejemplo.\nNo se modificaron archivos del juego.");
                else
                {
                    if (view.StartsWith("opciones")) screen.ShowOptions();
                    if (view.StartsWith("asistente"))
                    {
                        screen.ShowWizard();
                        typeof(LauncherScreen).GetField("wizardStep", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(screen, int.Parse(view[^1..]));
                    }
                    window = new MainWindow(screen);
                }
                window.ApplyTemplate();
                var content = (FrameworkElement)window.Content;
                content.Measure(new Size(width, height));
                content.Arrange(new Rect(0, 0, width, height));
                content.UpdateLayout();
                app.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
                if (view == "opciones-herramientas")
                {
                    Descendants(content).OfType<Expander>().Single().IsExpanded = true;
                    content.UpdateLayout();
                    Descendants(content).OfType<ScrollViewer>().First(x => Rendered(x) && x.ViewportHeight > 0).ScrollToEnd();
                    content.UpdateLayout();
                    app.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
                }
                if (window.FontSize != 14 || !window.UseLayoutRounding) throw new Exception("Shared window metrics were not applied.");
                var scrolls = Descendants(content).OfType<ScrollViewer>().Where(x => Rendered(x) && x.ViewportHeight > 0).ToList();
                if (scrolls.Any(x => x.ViewportHeight > height || x.HorizontalOffset > 0)) throw new Exception("Invalid scroll viewport.");
                foreach (var control in Descendants(content).OfType<Control>().Where(x => Rendered(x) && x is Button or CheckBox or ComboBox))
                {
                    var rect = control.TransformToAncestor(content).TransformBounds(new Rect(control.RenderSize));
                    if (rect.Left < -1 || rect.Right > width + 1) throw new Exception($"Control clipped horizontally: {view}: {control.GetType().Name} {rect}");
                }
                if (view.StartsWith("opciones") || view == "mensaje" || view.StartsWith("asistente"))
                {
                    var name = view == "mensaje" ? "CloseButton" : null;
                    var button = name is not null ? (Button)window.FindName(name) : Descendants(content).OfType<Button>().First(x => Rendered(x) && x.Content?.ToString() == "Volver");
                    var rect = button.TransformToAncestor(content).TransformBounds(new Rect(button.RenderSize));
                    if (rect.Bottom > height + 1 || rect.Top < 0) throw new Exception($"Navigation clipped: {view} {rect}");
                }
                var bitmap = new RenderTargetBitmap((int)(width * scale), (int)(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                bitmap.Render(content);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                var nameOut = $"{view}-{width}x{height}-{scale * 100:0}pct.png";
                using (var output = File.Create(Path.Combine(destination, nameOut))) encoder.Save(output);
                results.Add(new { view, width, height, scale, window.FontSize, scrollViewports = scrolls.Select(x => new { x.ViewportHeight, x.ExtentHeight }).ToArray(), file = nameOut });
                window.Close();
            }
        }
        File.WriteAllText(Path.Combine(destination, "resultados.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"{results.Count} renderizados correctos; navegación visible y tipografía común.");
        app.Shutdown();
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    private static bool Rendered(DependencyObject element)
    {
        for (DependencyObject? current = element; current is not null; current = VisualTreeHelper.GetParent(current))
            if (current is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    private sealed class PreviewChecker : IForgeInstallationChecker
    {
        public Task<ForgeCheckResult> CheckAsync() => Task.FromResult(new ForgeCheckResult(ForgeCheckStatus.NotInstalled));
    }
    private sealed class PreviewSettings : ILauncherSettingsStore
    {
        public Task<string?> LoadCampaignDirectoryAsync() => Task.FromResult<string?>(null);
        public Task<string?> LoadCacheDirectoryAsync() => Task.FromResult<string?>(null);
        public Task SaveCampaignDirectoryAsync(string directory) => Task.CompletedTask;
        public Task SaveCacheDirectoryAsync(string directory) => Task.CompletedTask;
    }
}
