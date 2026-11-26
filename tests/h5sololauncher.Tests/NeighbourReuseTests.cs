using H5SoloLauncher.Core.Conversion;
using H5SoloLauncher.Core.Preparation;
using H5SoloLauncher.Core.Storage;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class NeighbourReuseTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "h5-neighbours-" + Guid.NewGuid().ToString("N"));
    public NeighbourReuseTests() => Directory.CreateDirectory(root);
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    private string Cache(params string[] parts)
    {
        var path = Path.Combine([root, .. parts]); Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "cache.json"), "{}"); return path;
    }

    [Fact]
    public void FindsSiblingCachesButNotItselfOrPlainFolders()
    {
        var english = Cache("h5sololauncher-cache");
        var spanish = Cache("h5sololauncher-cache-es-MX", "h5sololauncher-cache");
        Directory.CreateDirectory(Path.Combine(root, "not-a-cache"));
        var fromSpanish = NeighbourCaches.Roots(spanish);
        Assert.Contains(fromSpanish, x => x.Equals(english, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(fromSpanish, x => x.Equals(spanish, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(fromSpanish, x => x.EndsWith("not-a-cache", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(NeighbourCaches.Roots(english), x => x.Equals(spanish, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void LinkOrCopyPlacesIdenticalBytesAndReplacingTheTargetLeavesTheSourceIntact()
    {
        var source = Path.Combine(root, "a", "pack.bin"); Directory.CreateDirectory(Path.GetDirectoryName(source)!); File.WriteAllBytes(source, [1, 2, 3, 4]);
        var target = Path.Combine(root, "b", "inputs", "pack.bin");
        NeighbourCaches.LinkOrCopy(source, target);
        Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(target));
        // Stages publish by writing a temporary file and moving it over the destination; that must not touch the source.
        var temporary = target + ".new"; File.WriteAllBytes(temporary, [9, 9]); File.Move(temporary, target, true);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(source));
    }

    [Fact]
    public void PlansThatDifferOnlyByVoiceLanguageShareAConversionIdentity()
    {
        var english = new EffectivePlan(1, "rules", new string('A', 64), "fp", "native", "schema", "English(US)", ["deploy/pc/levels/a.module"], [], [], [], []);
        var spanish = english with { Language = "Spanish(Mexico)", SourcePlanId = new string('B', 64) };
        Assert.Equal(ConvertedAssets.LanguageNeutralId(english), ConvertedAssets.LanguageNeutralId(spanish));
        Assert.NotEqual(ConvertedAssets.LanguageNeutralId(english), ConvertedAssets.LanguageNeutralId(english with { RootModules = ["deploy/pc/levels/b.module"] }));
        Assert.NotEqual(ConvertedAssets.LanguageNeutralId(english), ConvertedAssets.LanguageNeutralId(english with { NativeManifestId = "other" }));
    }
}
