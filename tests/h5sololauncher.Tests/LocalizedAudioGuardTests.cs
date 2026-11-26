using System.Buffers.Binary;
using H5SoloLauncher.Core;
using H5SoloLauncher.Core.Conversion;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class LocalizedAudioGuardTests
{
    private static byte[] EmptyBank(uint id, uint version = 118)
    {
        var bytes = new byte[48];
        "BKHD"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 28);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), version);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), id);
        "HIRC"u8.CopyTo(bytes.AsSpan(36));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(40), 4);
        return bytes;
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(9505706u)]
    [InlineData(uint.MaxValue)]
    public void AValidHeaderAndKnownBankIdDoNotReplaceTheExactSourceHash(uint id)
    {
        var source = EmptyBank(id);
        var original = source.ToArray();
        var error = Assert.Throws<CacheException>(() => new AudioConverter().Bank(source, id));
        Assert.Equal("AUDIO_BANK_UNSUPPORTED", error.Code);
        Assert.Equal(original, source);
    }

    [Theory]
    [InlineData(112u)]
    [InlineData(117u)]
    [InlineData(119u)]
    public void UnsupportedBankVersionsRemainRejected(uint version)
    {
        Assert.Equal("AUDIO_FORMAT_INVALID",
            Assert.Throws<CacheException>(() => new AudioConverter().Bank(EmptyBank(9505706, version), 9505706)).Code);
    }

    [Fact]
    public void ATruncatedBankIsRejectedBeforeRecipeLookup()
    {
        Assert.Equal("AUDIO_FORMAT_INVALID",
            Assert.Throws<CacheException>(() => new AudioConverter().Bank(EmptyBank(9505706)[..30], 9505706)).Code);
    }
}
