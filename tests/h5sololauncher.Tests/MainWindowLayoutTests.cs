using System.Diagnostics;
using System.Windows;
using H5SoloLauncher.Core;
using H5SoloLauncher.Models;
using H5SoloLauncher.Services;
using H5SoloLauncher.ViewModels;
using Xunit;

namespace H5SoloLauncher.Tests;

/// <summary>Builds the real window (without showing it) so XAML or binding mistakes fail here instead of at startup.</summary>
[Collection("UiText")]
public sealed class MainWindowLayoutTests
{
    [Fact]
    public void WindowLoadsAndEveryBindingResolvesInAllThreeViews()
    {
        Exception? failure = null; var errors = new List<string>();
        var thread = new Thread(() =>
        {
            try
            {
                using var fixture = new IndexFixture();
                var listener = new Collector(errors);
                PresentationTraceSources.Refresh();
                PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
                PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
                var store = new LauncherSettingsStore(Path.Combine(fixture.Destination, "settings.json"));
                var cache = new CacheViewModel(store, new NoWorker());
                var main = new MainWindowViewModel(new Checker(), CampaignDumpViewModelTests.Empty(), cache);
                var screen = new LauncherScreen(main, store, () => new DateTime(2026, 11, 25, 18, 0, 0));
                var window = new MainWindow(screen);
                var snapshots = Environment.GetEnvironmentVariable("H5_UI_SNAPSHOT_DIR"); // Optional: images of each view for review.
                var views = new (string Name, Action Show)[] { ("main", screen.ShowMain), ("options", screen.ShowOptions), ("wizard", screen.ShowWizard), ("main2", screen.ShowMain) };
                foreach (var (name, show) in views)
                {
                    show();
                    window.Measure(new Size(540, 2000)); window.Arrange(new Rect(0, 0, 540, 2000)); window.UpdateLayout();
                    if (!string.IsNullOrEmpty(snapshots) && window.Content is FrameworkElement content)
                    {
                        content.Measure(new Size(540, 2000)); content.Arrange(new Rect(0, 0, 540, content.DesiredSize.Height)); content.UpdateLayout();
                        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(540, (int)Math.Ceiling(content.DesiredSize.Height) + 8, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                        var white = new System.Windows.Media.DrawingVisual();
                        using (var dc = white.RenderOpen()) dc.DrawRectangle(System.Windows.Media.Brushes.White, null, new Rect(0, 0, 540, bitmap.PixelHeight));
                        bitmap.Render(white); bitmap.Render(content);
                        var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                        Directory.CreateDirectory(snapshots); using var file = File.Create(Path.Combine(snapshots, name + ".png")); png.Save(file);
                    }
                }
                PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
                window.Close();
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        Assert.Null(failure);
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    private sealed class Collector(List<string> errors) : TraceListener
    {
        public override void Write(string? message) { }
        public override void WriteLine(string? message) { if (message is not null) lock (errors) errors.Add(message); }
    }

    private sealed class Checker : IForgeInstallationChecker
    {
        public Task<ForgeCheckResult> CheckAsync() => Task.FromResult(new ForgeCheckResult(ForgeCheckStatus.NotInstalled));
    }

    private sealed class NoWorker : IIndexWorker
    {
        public Task<IndexResult> RunAsync(IndexRequest request, IProgress<IndexProgress> progress, CancellationToken cancellation) => throw new NotSupportedException();
    }
}
