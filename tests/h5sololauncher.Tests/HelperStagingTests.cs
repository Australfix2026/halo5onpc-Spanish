using H5SoloLauncher.Core;
using H5SoloLauncher.Worker;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class HelperStagingTests : IDisposable
{
    // Length of the physical LocalState root seen when Forge is installed on another drive:
    // X:\WpSystem\S-1-5-21-...-1001\AppData\Local\Packages\Microsoft.Halo5Forge_8wekyb3d8bbwe\LocalState
    private const int RedirectedLocalStateLength = 127;
    private readonly string work = Path.Combine(Path.GetTempPath(), "h5-staging-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void LongestHelperFitsUnderRedirectedLocalState()
    {
        var localState = Pad(RedirectedLocalStateLength);
        var bridge = Path.Combine(localState, "h5sololauncher", "bridge");
        var staged = HelperStaging.Path(bridge, "h5sololauncher.CampaignDeformation.dll", [1, 2, 3]);
        Assert.True(staged.Length <= HelperStaging.MaxPathLength, staged.Length.ToString());
        Assert.Equal(HelperStaging.HashFolderLength, Path.GetFileName(Path.GetDirectoryName(staged))!.Length);
        Assert.StartsWith(bridge + Path.DirectorySeparatorChar, staged);
        Assert.Equal("h5sololauncher.CampaignDeformation.dll", Path.GetFileName(staged));
    }

    [Fact]
    public void FolderNameFollowsContentHash()
    {
        var bridge = Pad(40);
        Assert.Equal(HelperStaging.Path(bridge, "a.dll", [1]), HelperStaging.Path(bridge, "a.dll", [1]));
        Assert.NotEqual(HelperStaging.Path(bridge, "a.dll", [1]), HelperStaging.Path(bridge, "a.dll", [2]));
    }

    [Fact]
    public void TooLongRootFailsWithClearCodeBeforeLoading()
    {
        var bridge = Pad(HelperStaging.MaxPathLength);
        Assert.Equal("FORGE_HELPER_PATH_TOO_LONG",
            Assert.Throws<CacheException>(() => HelperStaging.Path(bridge, "h5sololauncher.CampaignDeformation.dll", [1])).Code);
    }

    [Fact]
    public void RejectsHelperNamesWithFolders()
        => Assert.Throws<ArgumentException>(() => HelperStaging.Path(Pad(40), "..\\x.dll", [1]));

    private string Pad(int length)
    {
        Directory.CreateDirectory(work);
        var path = work + Path.DirectorySeparatorChar;
        if (path.Length >= length) return path.TrimEnd(Path.DirectorySeparatorChar);
        return path + new string('p', length - path.Length);
    }

    public void Dispose() { try { Directory.Delete(work, true); } catch (IOException) { } }
}
