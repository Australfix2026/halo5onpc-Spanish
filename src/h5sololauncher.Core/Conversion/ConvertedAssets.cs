using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using H5SoloLauncher.Core.Content;
using H5SoloLauncher.Core.Forge;
using H5SoloLauncher.Core.Planning;
using H5SoloLauncher.Core.Preparation;
using H5SoloLauncher.Core.Storage;

namespace H5SoloLauncher.Core.Conversion;

public sealed record ConvertedAsset(int Item, string Name, byte[] Entry, int[] Resources, long Offset, int Length, string? Sha256, string Method);
public sealed record ConvertedAssetBatch(string Rules, string Key, string SourceFile, string SourceDigest, string PackId, long PackBytes, ConvertedAsset[] Assets);
public sealed record ConvertedAssetManifest(int Format, string Rules, string EffectivePlanId, string[] BatchIds, int Tags, int Resources, long Bytes);
public sealed record AssetConversionResult(string State, string? ManifestId = null, int Tags = 0, int Resources = 0, int ReusedModules = 0, string? Code = null, string? Message = null, string? Details = null);

/// <summary>Sealed resource packs are independent of module assembly and can be reused after interruption.</summary>
public static class ConvertedAssets
{
    public const string Rules = "campaign-assets-1";
    internal static ReadOnlySpan<byte> Header => "H5CA\x01\0\0\0"u8;
    public static AssetConversionResult Run(ConversionAuditRequest request, IProgress<IndexProgress> progress, CancellationToken cancellation)
    {
        string? current = null; var tags = 0; var resources = 0; var reused = 0;
        try
        {
            var input = request.Inputs; var source = SourceDiscovery.Describe(input.SourceRoot); var cache = CacheFolders.Open(input.CacheRoot, source.Root, input.ForgeRoot);
            using var lease = new FileStream(SafePaths.Child(cache.Root, "index.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            using var catalog = new CatalogSnapshot(cache, source); BuildPlanStore.ReadVerified(cache, catalog, input.PlanId);
            var plan = InputFiles.Read<EffectivePlan>(cache.Root, InputFiles.PathFor("effective-plans", request.EffectivePlanId), 128L * 1024 * 1024, request.EffectivePlanId);
            if (plan.SourcePlanId != input.PlanId || plan.InputFingerprint != catalog.Fingerprint || plan.Rules != EffectivePlanBuilder.Rules) throw InputFiles.Damaged();
            var schemas = InputFiles.Read<NativeSchemaSnapshot>(cache.Root, InputFiles.PathFor("native-schemas", plan.SchemaId), 4 * 1024 * 1024, plan.SchemaId);
            var converter = new StructuralConverter(schemas); var files = catalog.Files.ToDictionary(x => x.Path);
            var chiefAnimation = ChiefAnimationCompatibility.Load(cache.Root, plan, cancellation);
            var neighbours = NeighbourPlans(cache.Root, plan); var shared = 0; var clearedReferences = 0;
            // Modules whose tags reference resources missing from both the dump and Forge get those references
            // cleared (MissingReferences, experimental). Only those modules change key; all others are reused.
            var missing = plan.Unresolved.Select(x => x.Identity).ToHashSet();
            // H5-019 (30/11/2026): 30 structure lightmaps have no stored data in any layer of the dump. Their textures
            // are written without pixels and the rocks they light render black. Their references to those empty
            // textures are cleared too, so Forge falls back to its default instead of an empty lightmap.
            var emptyLighting = EmptyLightmapTextures(source.Root, plan, cancellation); missing.UnionWith(emptyLighting);
            CacheLog.Write(cache.Root, $"Empty lightmap textures treated as missing: {emptyLighting.Count}");
            // The verified effective plan includes dependencies even when the planner reused a complete neighbouring plan.
            bool Affected(IEnumerable<EffectiveTag> group) =>
                missing.Count > 0 && group.Any(tag => tag.Metadata.Dependencies.Any(dependency => missing.Contains(dependency.Identity)));
            string Wrap(string value, bool affected) => affected ? InputFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(new { InputKey = value, MissingReferenceRules = MissingReferences.Rules })) : value;
            List<string> batches = []; long bytes = 0;
            foreach (var group in plan.Tags.GroupBy(x => x.File).OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                cancellation.ThrowIfCancellationRequested(); current = group.Key;
                var path = SafePaths.Child(source.Root, group.Key); var metadata = FileMetadata.Read(path, "Module", cancellation);
                if (metadata.Digest != files[group.Key].Digest || metadata.FileLength != files[group.Key].Length) throw new CacheException("DUMP_CHANGED", "A source module changed after indexing.");
                var key = InputFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(new { Rules, Plan = request.EffectivePlanId, File = group.Key, metadata.Digest }));
                if (chiefAnimation is not null && group.Any(ChiefAnimationCompatibility.AppliesTo))
                    key = InputFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(new { InputKey = key, AnimationRules = ChiefAnimationCompatibility.Rules }));
                var affected = Affected(group); key = Wrap(key, affected);
                var checkpoint = InputFiles.PathFor("asset-checkpoints", key);
                ConvertedAssetBatch? batch = null;
                if (File.Exists(SafePaths.Child(cache.Root, checkpoint)))
                {
                    try
                    {
                        var old = InputFiles.Read<ConvertedAssetBatch>(cache.Root, checkpoint, 32 * 1024 * 1024);
                        if (old.Rules == Rules && old.Key == key && old.SourceFile == group.Key && old.SourceDigest == metadata.Digest)
                        { Verify(cache.Root, old, cancellation); batch = old; reused++; }
                    }
                    catch (Exception e) when (e is IOException or CacheException or JsonException) { /* Rebuild this module's owned conversion pack. */ }
                }
                if (batch is null)
                {
                    // Another cache converted this exact source module under an effective plan that differs only by voice
                    // language. Reuse its pack (hard link or copy) after the full per-asset SHA-256 verification.
                    foreach (var neighbour in neighbours)
                    {
                        var other = InputFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(new { Rules, Plan = neighbour.PlanId, File = group.Key, metadata.Digest }));
                        if (chiefAnimation is not null && group.Any(ChiefAnimationCompatibility.AppliesTo))
                            other = InputFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(new { InputKey = other, AnimationRules = ChiefAnimationCompatibility.Rules }));
                        other = Wrap(other, affected);
                        batch = Borrow(cache.Root, neighbour.Root, other, key, group.Key, metadata.Digest, cancellation);
                        if (batch is not null) { InputFiles.Write(cache.Root, checkpoint, JsonSerializer.SerializeToUtf8Bytes(batch)); reused++; shared++; break; }
                    }
                }
                if (batch is null)
                {
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    using var writer = new ConvertedAssetWriter(cache.Root);
                    var emitted = new HashSet<int>();
                    foreach (var tag in group.OrderBy(x => x.Item))
                    {
                        cancellation.ThrowIfCancellationRequested(); current = group.Key + " / item " + tag.Item;
                        var entry = metadata.Entry(tag.Item); var payload = ModulePayloadReader.Read(stream, metadata, entry, cancellation);
                        if (payload.Sha256 != tag.Sha256) throw new CacheException("DUMP_CHANGED", "A source tag changed after selecting campaign layers.");
                        var compatibleChief = chiefAnimation is not null && ChiefAnimationCompatibility.AppliesTo(tag);
                        var tagBytes = payload.Bytes;
                        if (compatibleChief)
                        {
                            if (entry.ResourceCount != 1) throw new CacheException("CHIEF_ANIMATION_COMPATIBILITY", "Chief's campaign graph has an unsupported local resource layout.");
                            var localResource = metadata.Entry(metadata.Resource(entry.ResourceIndex));
                            if (localResource.Parent != entry.Index || localResource.ResourceCount != 0)
                                throw new CacheException("CHIEF_ANIMATION_COMPATIBILITY", "Chief's campaign animation resource has an unsupported owner or children.");
                            tagBytes = chiefAnimation!.Replace(payload.Bytes, ModulePayloadReader.ReadResource(stream, metadata, localResource, cancellation).Bytes);
                        }
                        var document = new TagDocument(tagBytes); var converted = converter.Convert(tag.Identity.Group, document);
                        if (affected && converted.Bytes is not null)
                        {
                            var (patched, count) = MissingReferences.Clear(converted.Bytes, missing);
                            if (count > 0) { converted = converted with { Bytes = patched }; clearedReferences += count; }
                        }
                        int[] Children(ModuleEntry value) => Enumerable.Range(value.ResourceIndex, value.ResourceCount).Select(metadata.Resource).ToArray();
                        void Add(ModuleEntry value, byte[]? data, string method)
                        {
                            if (!emitted.Add(value.Index)) throw new CacheException("RESOURCE_GRAPH_DUPLICATE", "A resource is claimed more than once in the selected campaign graph.");
                            if (data is null && (value.StoredSize != 0 || value.LogicalSize != 0)) throw new CacheException("RESOURCE_STRIPPED_INVALID", "An empty resource still declares stored or logical bytes.");
                            writer.Add(value, Children(value), data, method);
                        }
                        Add(entry, converted.Bytes, compatibleChief ? "NativeChiefAnimationGraph" : converted.Method);
                        if (tag.Identity.Group == "bitm" && document.Metadata.Schema == BitmapConverter.SourceTagSchema)
                        {
                            var children = Children(entry);
                            var imageRef = document.Structures.Single(x => x.FieldBlock == 0 && x.FieldOffset == 240);
                            var images = imageRef.Target < 0 ? [] : document.Block(imageRef.Target).ToArray();
                            if (images.Length != children.Length * 40) throw new CacheException("BITMAP_IMAGES", "The bitmap image count differs from its resource graph.");
                            for (var j = 0; j < children.Length; j++)
                            {
                                var child = metadata.Entry(children[j]); if (child.Parent != entry.Index) throw Parent();
                                var chunks = Children(child);
                                if (child.StoredSize == 0)
                                {
                                    Add(child, null, "StrippedLayerResource");
                                    foreach (var chunk in chunks.Select(metadata.Entry))
                                    {
                                        if (chunk.Parent != child.Index || chunk.ResourceCount != 0 || chunk.StoredSize != 0 || chunk.LogicalSize != 0)
                                            throw new CacheException("BITMAP_STRIPPED_CHUNKS", "A stripped texture has a stored or unsupported streamed chunk.");
                                        Add(chunk, null, "StrippedLayerResource");
                                    }
                                    continue;
                                }
                                var chunkEntries = chunks.Select(metadata.Entry).ToArray();
                                if (chunkEntries.Any(x => x.Parent != child.Index || x.ResourceCount != 0)) throw Parent();
                                var chunkBytes = chunkEntries.Select(x => ModulePayloadReader.ReadResource(stream, metadata, x, cancellation).Bytes).ToArray();
                                var resource = new TagDocument(ModulePayloadReader.ReadResource(stream, metadata, child, cancellation).Bytes, resource: true);
                                var bitmap = BitmapConverter.Convert(images.AsSpan(j * 40, 40), resource, chunkBytes, TextureAddresses.BuiltIn, cancellation);
                                var check = converter.Convert("bitm/resource", new TagDocument(bitmap.Resource, resource: true));
                                if (check.Method != "NativeLayout") throw new CacheException("BITMAP_NATIVE_LAYOUT", "The converted texture resource doesn't match Forge's native layout.");
                                Add(child, bitmap.Resource, "UntiledBitmapResource");
                                for (var k = 0; k < chunks.Length; k++) Add(chunkEntries[k], bitmap.Chunks[k], "UntiledBitmapMip");
                            }
                        }
                        else
                        {
                            Queue<(int Index, int Parent)> pending = new(Children(entry).Select(x => (x, entry.Index)));
                            while (pending.TryDequeue(out var next))
                            {
                                cancellation.ThrowIfCancellationRequested(); var child = metadata.Entry(next.Index);
                                if (child.Parent != next.Parent) throw Parent();
                                byte[]? data = child.StoredSize == 0 ? null : ModulePayloadReader.ReadResource(stream, metadata, child, cancellation).Bytes;
                                var method = data is null ? "StrippedLayerResource" : "RawResource";
                                if (data is not null && data.AsSpan().StartsWith("ucsh"u8))
                                {
                                    var value = converter.Convert(tag.Identity.Group + "/resource", new TagDocument(data, resource: true)); data = value.Bytes; method = value.Method;
                                }
                                Add(child, data, method);
                                foreach (var item in Children(child)) pending.Enqueue((item, child.Index));
                            }
                        }
                        progress.Report(new("Converting campaign assets", tags + writer.TagCount, plan.Tags.Length, current, reused));
                    }
                    var after = new FileInfo(path);
                    if (after.Length != metadata.FileLength || after.LastWriteTimeUtc.Ticks != metadata.Ticks) throw new CacheException("DUMP_CHANGED", "The source changed during conversion. Let extraction finish before resuming.");
                    batch = writer.Complete(key, group.Key, metadata.Digest, cancellation);
                    InputFiles.Write(cache.Root, checkpoint, JsonSerializer.SerializeToUtf8Bytes(batch));
                }
                tags += batch.Assets.Count(x => BinaryPrimitives.ReadInt32LittleEndian(x.Entry.AsSpan(4)) == -1);
                resources += batch.Assets.Count(x => BinaryPrimitives.ReadInt32LittleEndian(x.Entry.AsSpan(4)) != -1); bytes += batch.PackBytes;
                batches.Add(InputFiles.Save(cache.Root, "asset-batches", batch));
                progress.Report(new("Converting campaign assets", tags, plan.Tags.Length, group.Key, reused));
            }
            var manifest = new ConvertedAssetManifest(1, Rules, request.EffectivePlanId, batches.ToArray(), tags, resources, bytes);
            var id = InputFiles.Save(cache.Root, "asset-manifests", manifest);
            CacheLog.Write(cache.Root, $"Converted campaign assets {id}: {tags} tags, {resources} resources, {bytes} bytes; {reused} module packs reused ({shared} from neighbouring caches); {clearedReferences} references to missing resources cleared. Shader program conversion and module assembly remain required.");
            return new("Converted", id, tags, resources, reused, Message: "Campaign tags and resources converted. Shader programs and game modules still need preparation.");
        }
        catch (OperationCanceledException) { return new("Paused", Tags: tags, Resources: resources, ReusedModules: reused, Message: "Asset conversion paused. Completed module packs were kept."); }
        catch (Exception e) { return new("Failed", Tags: tags, Resources: resources, ReusedModules: reused, Code: e is CacheException known ? known.Code : "ASSET_CONVERSION_FAILED", Message: e.Message, Details: current + Environment.NewLine + e); }
    }

    internal sealed record NeighbourPlan(string Root, string PlanId);

    /// <summary>
    /// Texture references (as requested by the lightmap) of every selected structure lightmap ('stlm') whose own
    /// resources and whose referenced textures store no data in the dump.
    /// </summary>
    internal static HashSet<AssetReference> EmptyLightmapTextures(string sourceRoot, EffectivePlan plan, CancellationToken cancellation)
    {
        var metadata = new Dictionary<string, FileMetadata>(StringComparer.Ordinal);
        FileMetadata Module(string file)
        {
            if (!metadata.TryGetValue(file, out var value)) metadata[file] = value = FileMetadata.Read(SafePaths.Child(sourceRoot, file), "Module", cancellation);
            return value;
        }
        bool EmptyEntry(FileMetadata module, int index)
        {
            var entry = module.Entry(index);
            if (entry.StoredSize != 0 || entry.LogicalSize != 0) return false;
            for (var i = 0; i < entry.ResourceCount; i++) if (!EmptyEntry(module, module.Resource(entry.ResourceIndex + i))) return false;
            return true;
        }
        bool EmptyTag(string file, int item)
        {
            var module = Module(file); var entry = module.Entry(item);
            return entry.ResourceCount > 0 && Enumerable.Range(entry.ResourceIndex, entry.ResourceCount).All(i => EmptyEntry(module, module.Resource(i)));
        }
        var selected = plan.Tags.GroupBy(x => x.Identity).ToDictionary(x => x.Key, x => x.First());
        var redirected = plan.SourceDependencies.GroupBy(x => x.Requested).ToDictionary(x => x.Key, x => x.First());
        HashSet<AssetReference> result = [];
        foreach (var lightmap in plan.Tags.Where(x => x.Identity.Group == "stlm" && x.Resources.Length > 0))
        {
            cancellation.ThrowIfCancellationRequested();
            if (!EmptyTag(lightmap.File, lightmap.Item)) continue;
            foreach (var dependency in lightmap.Metadata.Dependencies.Where(x => x.Identity.Group == "bitm"))
            {
                (string File, int Item)? target = selected.TryGetValue(dependency.Identity, out var tag) ? (tag.File, tag.Item) :
                    redirected.TryGetValue(dependency.Identity, out var source) ? (source.File, source.Item) : null;
                if (target is { } found && EmptyTag(found.File, found.Item)) result.Add(dependency.Identity);
            }
        }
        return result;
    }

    /// <summary>Neighbouring caches whose effective plan equals this one except for the voice language and its source plan ID.</summary>
    internal static List<NeighbourPlan> NeighbourPlans(string root, EffectivePlan plan)
    {
        List<NeighbourPlan> result = [];
        try
        {
            var mine = LanguageNeutralId(plan, NativeContent(root, plan.NativeManifestId));
            foreach (var other in NeighbourCaches.Roots(root))
            {
                var folder = SafePaths.Child(other, "inputs/effective-plans"); if (!Directory.Exists(folder)) continue;
                foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
                {
                    try
                    {
                        var id = Path.GetFileNameWithoutExtension(file).ToUpperInvariant();
                        if (id.Length != 64 || new FileInfo(file).Length > 128L * 1024 * 1024) continue;
                        var candidate = InputFiles.Read<EffectivePlan>(other, InputFiles.PathFor("effective-plans", id), 128L * 1024 * 1024, id);
                        if (candidate.Rules == plan.Rules && candidate.InputFingerprint == plan.InputFingerprint && mine is not null &&
                            LanguageNeutralId(candidate, NativeContent(other, candidate.NativeManifestId)) == mine) { result.Add(new(other, id)); break; }
                    }
                    catch (Exception e) when (e is IOException or CacheException or JsonException or UnauthorizedAccessException) { }
                }
            }
        }
        catch (Exception e) when (e is IOException or CacheException or UnauthorizedAccessException) { }
        return result;
    }
    public static string LanguageNeutralId(EffectivePlan plan) => InputFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(plan with { Language = "", SourcePlanId = "" }));
    /// <summary>
    /// As above, but with the native manifest ID replaced by its content. The ID also covers each cache's private
    /// file name for its copy of Forge's modules (it changed when Forge was moved to another drive), while the
    /// module paths, SHA-256, table digests and lengths are what conversion actually depends on.
    /// </summary>
    internal static string? LanguageNeutralId(EffectivePlan plan, string? nativeContent) =>
        nativeContent is null ? null : InputFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(plan with { Language = "", SourcePlanId = "", NativeManifestId = nativeContent }));
    internal static string? NativeContent(string root, string manifestId)
    {
        try
        {
            var manifest = InputFiles.Read<NativeModuleManifest>(root, InputFiles.PathFor("native-manifests", manifestId), 1024 * 1024, manifestId);
            return InputFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(new { manifest.Format, manifest.Rules, manifest.PackageFullName, manifest.CatalogId,
                Modules = manifest.Modules.Select(x => new { x.Path, x.Sha256, x.TableDigest, x.Length }).ToArray() }));
        }
        catch (Exception e) when (e is IOException or CacheException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static ConvertedAssetBatch? Borrow(string root, string otherRoot, string otherKey, string key, string file, string digest, CancellationToken cancellation)
    {
        string? placed = null;
        try
        {
            var checkpoint = InputFiles.PathFor("asset-checkpoints", otherKey);
            if (!File.Exists(SafePaths.Child(otherRoot, checkpoint))) return null;
            var old = InputFiles.Read<ConvertedAssetBatch>(otherRoot, checkpoint, 32 * 1024 * 1024);
            if (old.Rules != Rules || old.Key != otherKey || old.SourceFile != file || old.SourceDigest != digest) return null;
            var pack = InputFiles.PathFor("asset-packs", old.PackId, ".pack"); var target = SafePaths.Child(root, pack); var source = SafePaths.Child(otherRoot, pack);
            if (!File.Exists(target)) { if (!File.Exists(source)) return null; NeighbourCaches.LinkOrCopy(source, target); placed = target; }
            var batch = old with { Key = key };
            Verify(root, batch, cancellation); // full per-asset SHA-256 of the file now in this cache
            return batch;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) when (e is IOException or CacheException or JsonException or UnauthorizedAccessException)
        {
            if (placed is not null) try { File.Delete(placed); } catch (IOException) { }
            return null;
        }
    }

    public static byte[] Read(string root, ConvertedAssetBatch batch, ConvertedAsset asset, CancellationToken cancellation = default)
    {
        if (batch.Rules != Rules || !batch.Assets.Contains(asset) || asset.Length <= 0) throw InputFiles.Damaged();
        using var stream = File.OpenRead(SafePaths.Child(root, InputFiles.PathFor("asset-packs", batch.PackId, ".pack")));
        CheckHeader(stream);
        return ReadRecord(stream, batch.PackBytes, asset, cancellation);
    }
    internal static void Verify(string root, ConvertedAssetBatch batch, CancellationToken cancellation)
    {
        using var stream = File.OpenRead(SafePaths.Child(root, InputFiles.PathFor("asset-packs", batch.PackId, ".pack")));
        VerifyStream(stream, batch, cancellation);
    }
    internal static void VerifyStream(FileStream stream, ConvertedAssetBatch batch, CancellationToken cancellation)
    {
        if (stream.Length != batch.PackBytes) throw InputFiles.Damaged();
        CheckHeader(stream);
        long cursor = Header.Length;
        foreach (var asset in batch.Assets)
        {
            cancellation.ThrowIfCancellationRequested();
            if (asset.Length == 0) { if (asset.Offset != 0 || asset.Sha256 is not null) throw InputFiles.Damaged(); continue; }
            if (asset.Offset != cursor + 36) throw InputFiles.Damaged();
            ReadRecord(stream, batch.PackBytes, asset, cancellation); cursor = asset.Offset + asset.Length;
        }
        if (cursor != stream.Length) throw InputFiles.Damaged();
        stream.Position = 0; if (InputFiles.Digest(stream, cancellation) != batch.PackId) throw InputFiles.Damaged();
    }
    private static byte[] ReadRecord(FileStream stream, long length, ConvertedAsset asset, CancellationToken cancellation)
    {
        if (stream.Length != length || asset.Length <= 0 || asset.Length > ModulePayloadReader.MaximumResourceBytes || asset.Offset < 44 || asset.Offset > length - asset.Length || asset.Sha256 is null) throw InputFiles.Damaged();
        stream.Position = asset.Offset - 36; Span<byte> record = stackalloc byte[36]; stream.ReadExactly(record);
        if (BinaryPrimitives.ReadInt32LittleEndian(record) != asset.Length || System.Convert.ToHexString(record[4..]) != asset.Sha256) throw InputFiles.Damaged();
        var bytes = new byte[asset.Length];
        for (var at = 0; at < bytes.Length;)
        { cancellation.ThrowIfCancellationRequested(); var take = Math.Min(256 * 1024, bytes.Length - at); stream.ReadExactly(bytes.AsSpan(at, take)); at += take; }
        if (InputFiles.Hash(bytes) != asset.Sha256) throw InputFiles.Damaged(); return bytes;
    }
    private static void CheckHeader(FileStream stream)
    { stream.Position = 0; Span<byte> header = stackalloc byte[8]; stream.ReadExactly(header); if (!header.SequenceEqual(Header)) throw InputFiles.Damaged(); }
    private static CacheException Parent() => new("RESOURCE_PARENT", "A resource belongs to a different tag or has an unsupported child graph.");
}

internal sealed class ConvertedAssetWriter : IDisposable
{
    private readonly string root, temporary;
    private readonly FileStream stream;
    private readonly List<ConvertedAsset> assets = [];
    public int TagCount { get; private set; }
    public ConvertedAssetWriter(string root)
    {
        this.root = root; Directory.CreateDirectory(SafePaths.Child(root, "inputs/work"));
        temporary = SafePaths.Child(root, "inputs/work/" + Guid.NewGuid().ToString("N") + ".tmp");
        stream = new(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None); stream.Write(ConvertedAssets.Header);
    }
    public void Add(ModuleEntry entry, int[] resources, byte[]? bytes, string method)
    {
        if (entry.Parent == -1) TagCount++;
        if (bytes is null) { assets.Add(new(entry.Index, entry.Name, entry.Raw, resources, 0, 0, null, method)); return; }
        Span<byte> header = stackalloc byte[36]; BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length); SHA256.HashData(bytes, header[4..]); stream.Write(header);
        assets.Add(new(entry.Index, entry.Name, entry.Raw, resources, stream.Position, bytes.Length, Convert.ToHexString(header[4..]), method)); stream.Write(bytes);
    }
    public ConvertedAssetBatch Complete(string key, string source, string digest, CancellationToken cancellation)
    {
        stream.Flush(true); var length = stream.Length; stream.Position = 0; var id = InputFiles.Digest(stream, cancellation);
        var batch = new ConvertedAssetBatch(ConvertedAssets.Rules, key, source, digest, id, length, assets.ToArray());
        ConvertedAssets.VerifyStream(stream, batch, cancellation); stream.Dispose();
        var destination = SafePaths.Child(root, InputFiles.PathFor("asset-packs", id, ".pack")); Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        cancellation.ThrowIfCancellationRequested(); File.Move(temporary, destination, overwrite: true); return batch;
    }
    public void Dispose() { stream.Dispose(); if (File.Exists(temporary)) File.Delete(temporary); }
}
