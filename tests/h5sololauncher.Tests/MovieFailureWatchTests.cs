using H5SoloLauncher.Core;
using H5SoloLauncher.Worker;
using Xunit;

namespace H5SoloLauncher.Tests;

// H5-028: a failed movie helper (phase 3) must not end the monitoring of a running Forge.
public sealed class MovieFailureWatchTests
{
    private const string Failure = "The opening movie's audio clock could not be aligned. Copy details for the movie status.; clock 9; viewport 1; audio m0 fix 1 (stereo fold-down applied) reapplied 0";

    [Fact]
    public void AMovieFailureIsLoggedOnceWithItsFullMessageAndMonitoringContinues()
    {
        List<object> log = [];
        var watch = new MovieFailureWatch(log.Add);
        for (var check = 0; check < 3; check++)
        {
            var status = watch.Read(() => throw new CacheException(MovieFailureWatch.FailureCode, Failure));
            Assert.Equal(3u, status.Phase);
            Assert.Equal(Failure, status.Message);
            Assert.True(MovieFailureWatch.Healthy(status, monitoring: true));
        }
        var entry = Assert.Single(log);
        string? Property(string name) => entry.GetType().GetProperty(name)?.GetValue(entry) as string;
        Assert.Equal("Movie helper failed", Property("eventName"));
        Assert.Equal(Failure, Property("message"));
        Assert.Equal("continues", Property("monitoring"));
        Assert.True(watch.Logged);
    }

    [Fact]
    public void AHealthyMovieHelperPassesThroughWithoutLogging()
    {
        List<object> log = [];
        var watch = new MovieFailureWatch(log.Add);
        var ready = new CampaignMovieStatus(2, 1, 1, 1, "movie opens 1");
        Assert.Same(ready, watch.Read(() => ready));
        Assert.Empty(log);
        Assert.False(watch.Logged);
        Assert.True(MovieFailureWatch.Healthy(ready, monitoring: true));
        Assert.True(MovieFailureWatch.Healthy(ready, monitoring: false));
    }

    [Fact]
    public void OtherErrorsStillEndTheCheck()
    {
        List<object> log = [];
        var watch = new MovieFailureWatch(log.Add);
        var closed = Assert.Throws<CacheException>(() => watch.Read(() => throw new CacheException("FORGE_NOT_RUNNING", "Forge closed before movie setup.")));
        Assert.Equal("FORGE_NOT_RUNNING", closed.Code);
        Assert.Throws<TimeoutException>(() => watch.Read(() => throw new TimeoutException()));
        Assert.Empty(log);
    }

    [Fact]
    public void OutsideMonitoringAMovieFailureOrAnUnpreparedHelperIsStillUnhealthy()
    {
        // Play on an already running Forge keeps the former rule: only phase 2 is a complete campaign session.
        Assert.False(MovieFailureWatch.Healthy(new CampaignMovieStatus(3, 0, 0, 0, Failure), monitoring: false));
        Assert.False(MovieFailureWatch.Healthy(new CampaignMovieStatus(0, 0, 0, 0), monitoring: true));
        Assert.False(MovieFailureWatch.Healthy(new CampaignMovieStatus(1, 0, 0, 0), monitoring: true));
    }
}
