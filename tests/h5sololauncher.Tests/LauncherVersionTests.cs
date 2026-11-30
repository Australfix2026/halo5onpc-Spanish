using H5SoloLauncher.Models;
using H5SoloLauncher.Services;
using H5SoloLauncher.ViewModels;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class LauncherVersionTests
{
    [Fact]
    public void LauncherAndWorkerCarryTheModVersion()
    {
        Assert.StartsWith("0.14.0-es.1", LauncherVersion.Informational);
        var worker = System.Reflection.Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "h5sololauncher.Worker.dll"));
        Assert.StartsWith("0.14.0-es.1", LauncherVersion.Read(worker)); // The worker writes it into the play log's Session event.
    }

    [Theory]
    [InlineData("0.12.0-es.1", "0.12.0-es.1")]
    [InlineData("0.12.0-es.1+0123456789abcdef0123456789abcdef01234567", "0.12.0-es.1")]
    [InlineData("0.12.0-es.1+local.20261125-101500-123", "0.12.0-es.1 (local.20261125-101500-123)")]
    [InlineData("0.12.0-es.1+local.20261125-101500-123.0123456789abcdef0123456789abcdef01234567", "0.12.0-es.1 (local.20261125-101500-123)")]
    public void TitleDropsTheCommitAndShowsTheBuildStamp(string informational, string display) =>
        Assert.Equal(display, LauncherVersion.Shorten(informational));

    [Fact]
    public async Task WindowTitleAndCopiedDetailsShowTheVersion()
    {
        var model = new MainWindowViewModel(new Checker(), CampaignDumpViewModelTests.Empty());
        Assert.StartsWith("h5sololauncher 0.14.0-es.1", model.WindowTitle);
        await model.CheckAsync();
        Assert.StartsWith("h5sololauncher " + LauncherVersion.Informational, model.Details);
    }

    private sealed class Checker : IForgeInstallationChecker
    {
        public Task<ForgeCheckResult> CheckAsync() => Task.FromResult(new ForgeCheckResult(ForgeCheckStatus.NotInstalled));
    }
}
