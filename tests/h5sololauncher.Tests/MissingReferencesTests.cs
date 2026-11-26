using H5SoloLauncher.Core.Content;
using H5SoloLauncher.Core.Conversion;
using H5SoloLauncher.Core.Planning;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class MissingReferencesTests
{
    [Fact]
    public void ClearingRequiresTheExactAssetIdEvenWhenTheGroupAndTagMatch()
    {
        var missing = PlanFixture.Missing;
        var available = missing with { AssetId = "0000000000002710" };
        var bytes = CreateTag(missing, available);
        var original = bytes.ToArray();

        var result = MissingReferences.Clear(bytes, new HashSet<AssetReference> { missing });

        Assert.Equal(1, result.Cleared);
        var converted = new TagDocument(result.Bytes);
        Assert.Equal(-1, converted.References[0].Dependency);
        Assert.Equal(1, converted.References[1].Dependency);
        Assert.Equal(original, bytes);
        Assert.Equal(bytes[^32..], result.Bytes[^32..]);
        Assert.All(converted.Block(0).Slice(16, 16).ToArray(), value => Assert.Equal((byte)255, value));
    }

    private static byte[] CreateTag(params AssetReference[] dependencies)
    {
        var table = PlanFixture.Header(dependencies);
        int headerBytes = table.Length + 16 + dependencies.Length * 16;
        int dataBytes = dependencies.Length * 32;
        var bytes = new byte[headerBytes + dataBytes];
        table.CopyTo(bytes, 0);
        IndexFixture.I(bytes, 32, 1);
        IndexFixture.I(bytes, 44, dependencies.Length);
        IndexFixture.I(bytes, 60, headerBytes);
        IndexFixture.I(bytes, 64, dataBytes);
        IndexFixture.I(bytes, table.Length, dataBytes);
        bytes[table.Length + 6] = 1;
        for (var i = 0; i < dependencies.Length; i++)
        {
            var offset = table.Length + 16 + i * 16;
            IndexFixture.I(bytes, offset + 4, i * 32);
            IndexFixture.I(bytes, offset + 8, -1);
            IndexFixture.I(bytes, offset + 12, i);
        }
        return bytes;
    }
}
