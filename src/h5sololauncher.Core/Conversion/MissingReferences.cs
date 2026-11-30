using System.Buffers.Binary;
using H5SoloLauncher.Core.Content;
using H5SoloLauncher.Core.Planning;

namespace H5SoloLauncher.Core.Conversion;

/// <summary>
/// EXPERIMENTAL (black doors/props, 23/11/2026). Some campaign tags reference resources that exist neither in the
/// dump nor in Forge (mostly static lighting "stlm" of doors and elevators). Those references used to keep pointing
/// at a missing tag, which the game appears to draw as black. This turns exactly those references into empty
/// ("none") references so the engine can fall back to its own default instead of a missing resource.
/// Only references whose dependency identity is in the plan's unresolved set are touched.
/// </summary>
public static class MissingReferences
{
    // Revision 3 (30/11/2026) also clears the references of empty structure lightmaps to their empty textures.
    public const string Rules = "missing-reference-none-3";

    /// <summary>Returns a copy of <paramref name="tag"/> with references to <paramref name="missing"/> cleared, and how many were cleared.</summary>
    public static (byte[] Bytes, int Cleared) Clear(byte[] tag, IReadOnlySet<AssetReference> missing)
    {
        if (missing.Count == 0) return (tag, 0);
        var document = new TagDocument(tag);
        var dependencies = checked((int)U(tag, 28));
        var at = checked(80 + dependencies * 24 + document.Blocks.Length * 16 + document.Structures.Length * 32 + document.DataReferences.Length * 20);
        byte[]? output = null; var cleared = 0;
        for (var i = 0; i < document.References.Length; i++, at += 16)
        {
            var reference = document.References[i];
            if (reference.Dependency < 0) continue;
            var entry = 80 + reference.Dependency * 24;
            var groupBytes = tag.AsSpan(entry, 4).ToArray(); Array.Reverse(groupBytes);
            var group = System.Text.Encoding.ASCII.GetString(groupBytes);
            var tagId = BinaryPrimitives.ReadUInt32LittleEndian(tag.AsSpan(entry + 16)).ToString("x8");
            var assetId = BinaryPrimitives.ReadUInt64LittleEndian(tag.AsSpan(entry + 8)).ToString("x16");
            if (!missing.Contains(new AssetReference(group, tagId, assetId))) continue;
            if (I(tag, at + 12) != reference.Dependency) throw new CacheException("MISSING_REFERENCE_LAYOUT", "A tag reference table entry has an unexpected layout.");
            output ??= (byte[])tag.Clone();
            BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(at + 12), -1);
            var field = document.BlockOffset(reference.FieldBlock) + reference.FieldOffset;
            output.AsSpan(field + 8, 4).Fill(0xFF);   // global tag ID
            output.AsSpan(field + 16, 8).Fill(0xFF);  // asset ID
            output.AsSpan(field + 24, 8).Fill(0xFF);  // group and local handle
            cleared++;
        }
        if (output is null) return (tag, 0);
        _ = new TagDocument(output); // still a structurally valid tag
        return (output, cleared);
    }
    private static uint U(byte[] bytes, int at) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at));
    private static int I(byte[] bytes, int at) => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at));
}
