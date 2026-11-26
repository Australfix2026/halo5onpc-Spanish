using H5SoloLauncher.Core.Runtime;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class ContentTrustTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "h5-trust-" + Guid.NewGuid().ToString("N"));
    public ContentTrustTests() { Directory.CreateDirectory(Path.Combine(root, "game")); }
    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    private CampaignFile Write(string name, string text)
    {
        var relative = "game/" + name; var full = Path.Combine(root, "game", name); File.WriteAllText(full, text);
        var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(full)));
        return new("deploy/pc/levels/" + name, relative, new FileInfo(full).Length, sha);
    }

    [Fact]
    public void RecordedFilesAreOfferedOnlyWhileTheirDigestMatches()
    {
        var a = Write("a.module", "alpha"); var b = Write("b.module", "beta");
        Assert.Equal(2, ContentTrust.Save(root, [a, b]));
        Assert.Equal(2, ContentTrust.Load(root, [a, b]).Count);
        var changedManifest = b with { Sha256 = new string('0', 64) };
        var loaded = ContentTrust.Load(root, [a, changedManifest]);
        Assert.True(loaded.ContainsKey(a.CachePath)); Assert.False(loaded.ContainsKey(b.CachePath));
    }

    [Fact]
    public void AnyWriteChangesTheFingerprint()
    {
        var a = Write("a.module", "alpha"); var full = Path.Combine(root, "game", "a.module");
        var before = ContentTrust.Read(full); Assert.NotNull(before);
        var lastWrite = File.GetLastWriteTimeUtc(full);
        using (var stream = new FileStream(full, FileMode.Open, FileAccess.Write)) stream.Write("ALPHA"u8); // same length
        File.SetLastWriteTimeUtc(full, lastWrite); // even with the date restored
        var after = ContentTrust.Read(full); Assert.NotNull(after);
        Assert.Equal(before!.Bytes, after!.Bytes); Assert.NotEqual(before.Usn, after.Usn);
    }

    [Fact]
    public void ForgetRemovesTheRecordAndCorruptRecordsAreIgnored()
    {
        var a = Write("a.module", "alpha"); ContentTrust.Save(root, [a]);
        Assert.True(ContentTrust.Forget(root)); Assert.False(ContentTrust.Forget(root));
        Assert.Empty(ContentTrust.Load(root, [a]));
        File.WriteAllText(ContentTrust.PathIn(root), "{not json");
        Assert.Empty(ContentTrust.Load(root, [a]));
    }

    [Fact]
    public void EncodedConfigurationMarksOnlyTrustedFiles()
    {
        var a = Write("a.module", "alpha"); var b = Write("b.module", "beta");
        var print = new ContentTrust.Fingerprint(7, 9, a.Bytes, 11, 13);
        var trusted = new Dictionary<string, ContentTrust.Fingerprint> { [a.CachePath] = print, [b.CachePath] = print with { Bytes = 999 } };
        var modules = System.Text.Encoding.ASCII.GetBytes("?a\0?b\0?c\0?d\0<0>1\0");
        var route = new CampaignRoute(1, 0, 0, 2, "levels/mission", new string('0', 64), modules, modules, [a.OriginalPath], true);
        byte[] Encode(IReadOnlyDictionary<string, ContentTrust.Fingerprint>? t) => CampaignContent.Encode(new("pkg", root, [a, b], [route]), t);
        var plain = Encode(null); var marked = Encode(trusted);
        Assert.Equal(2, BitConverter.ToInt32(plain, 4)); Assert.Equal(plain.Length, marked.Length);
        Assert.NotEqual(Convert.ToHexString(plain), Convert.ToHexString(marked)); // a is marked; b's size differs so it stays untrusted
    }
}
