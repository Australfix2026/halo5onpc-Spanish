using Xunit;
using static H5SoloLauncher.WindowPlacement;

namespace H5SoloLauncher.Tests;

public sealed class WindowPlacementTests
{
    [Fact]
    public void AWindowNotPlacedYetIsCentredInsteadOfFailing()
    {
        // Before Windows places a centred window, WPF can report NaN for Left/Top; Math.Clamp must never see it.
        var result = Fit(new Bounds(double.NaN, double.NaN, 760, 620), new Bounds(0, 0, 1920, 1040));
        Assert.Equal(580, result.Left);
        Assert.Equal(210, result.Top);
    }

    [Fact]
    public void ATinyWorkAreaNeverThrows()
    {
        var result = Fit(new Bounds(100, 100, 760, 620), new Bounds(0, 0, 1, 1));
        Assert.False(double.IsNaN(result.Left));
        Assert.False(double.IsNaN(result.Top));
    }

    [Theory]
    [InlineData(0, 0, 1366, 728, 760, 620)]
    [InlineData(0, 0, 800, 560, 760, 536)]
    [InlineData(0, 0, 640, 336, 616, 312)] // 1280x720 at 200%, excluding taskbar
    [InlineData(-1280, 0, 1280, 680, 760, 620)] // monitor left of primary
    [InlineData(1920, -500, 960, 500, 760, 476)]
    public void OversizedOrOffscreenWindowFitsItsMonitor(double left, double top, double width, double height, double expectedWidth, double expectedHeight)
    {
        var result = Fit(new Bounds(9000, -9000, 760, 620), new Bounds(left, top, width, height));
        Assert.Equal(expectedWidth, result.Width);
        Assert.Equal(expectedHeight, result.Height);
        Assert.True(result.Left >= left + 12);
        Assert.True(result.Top >= top + 12);
        Assert.True(result.Left + result.Width <= left + width - 12);
        Assert.True(result.Top + result.Height <= top + height - 12);
    }

    [Fact]
    public void KeepsAWindowAlreadyInsideTheWorkArea()
    {
        var window = new Bounds(240, 120, 760, 620);
        Assert.Equal(window, Fit(window, new Bounds(0, 0, 1920, 1040)));
    }
}
