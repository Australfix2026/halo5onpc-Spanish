using System.Text.Json;
using H5SoloLauncher.Core.Preparation;
using H5SoloLauncher.Core.Storage;

namespace H5SoloLauncher.Core.Conversion;

/// <summary>
/// A neighbouring cache whose game modules were assembled from inputs identical in content to this cache's:
/// the same effective plan apart from voice language, asset packs with the same pack IDs and per-asset SHA-256,
/// and the same shader definitions and banks. Used only after ModuleAssembly's byte-for-byte canary.
/// </summary>
internal sealed class ModuleDonor
{
    internal sealed record Match(string Path, AssembledModule Module);
    private readonly string root; private readonly string planId, assetsId, shadersId;
    private readonly Dictionary<string, AssembledModule> modules;
    private ModuleDonor(string root, AssembledCampaign campaign)
    {
        this.root = root; planId = campaign.EffectivePlanId; assetsId = campaign.AssetsId; shadersId = campaign.ShadersId;
        modules = campaign.Modules.Where(x => !x.SharedBanks).GroupBy(x => x.OriginalPath, StringComparer.Ordinal).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single(), StringComparer.Ordinal);
    }

    public static ModuleDonor? Find(string root, EffectivePlan plan, IReadOnlyDictionary<string, ConvertedAssetBatch> batches, ShaderManifest shaders)
    {
        try
        {
            string Shaders(ShaderManifest value) => JsonSerializer.Serialize(new { value.Definitions, value.Banks });
            var mineShaders = Shaders(shaders);
            foreach (var neighbour in ConvertedAssets.NeighbourPlans(root, plan))
            {
                var folder = Path.Combine(neighbour.Root, "inputs", "game-manifests"); if (!Directory.Exists(folder)) continue;
                foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
                {
                    try
                    {
                        var id = Path.GetFileNameWithoutExtension(file).ToUpperInvariant(); if (id.Length != 64) continue;
                        var campaign = InputFiles.Read<AssembledCampaign>(neighbour.Root, InputFiles.PathFor("game-manifests", id), 4 * 1024 * 1024, id);
                        if (campaign.Rules != ModuleAssembly.Rules || campaign.EffectivePlanId != neighbour.PlanId) continue;
                        var assets = InputFiles.Read<ConvertedAssetManifest>(neighbour.Root, InputFiles.PathFor("asset-manifests", campaign.AssetsId), 8 * 1024 * 1024, campaign.AssetsId);
                        if (assets.Rules != ConvertedAssets.Rules || assets.BatchIds.Length != batches.Count) continue;
                        var same = true;
                        foreach (var batchId in assets.BatchIds)
                        {
                            var theirs = InputFiles.Read<ConvertedAssetBatch>(neighbour.Root, InputFiles.PathFor("asset-batches", batchId), 32 * 1024 * 1024, batchId);
                            if (!batches.TryGetValue(theirs.SourceFile, out var ours) || ours.PackId != theirs.PackId || ours.PackBytes != theirs.PackBytes ||
                                !ours.Assets.Select(x => (x.Item, x.Sha256, x.Length)).SequenceEqual(theirs.Assets.Select(x => (x.Item, x.Sha256, x.Length)))) { same = false; break; }
                        }
                        if (!same) continue;
                        var theirShaders = InputFiles.Read<ShaderManifest>(neighbour.Root, InputFiles.PathFor("shader-manifests", campaign.ShadersId), 32 * 1024 * 1024, campaign.ShadersId);
                        var mineNative = ConvertedAssets.NativeContent(root, shaders.NativeModulesId);
                        if (theirShaders.Rules != ShaderPreparation.Rules || mineNative is null || ConvertedAssets.NativeContent(neighbour.Root, theirShaders.NativeModulesId) != mineNative || Shaders(theirShaders) != mineShaders) continue;
                        return new ModuleDonor(neighbour.Root, campaign);
                    }
                    catch (Exception e) when (e is IOException or CacheException or JsonException or UnauthorizedAccessException) { }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>The neighbour's module built from the same layout, if its recorded input key matches.</summary>
    public Match? Candidate(string original, string rules, string[] scenarios, ModuleWriteLayout layout)
    {
        if (!modules.TryGetValue(original, out var module) || !module.Scenarios.SequenceEqual(scenarios)) return null;
        var key = InputFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(new { Rules = rules, Plan = planId, Assets = assetsId, Shaders = shadersId, Original = original,
            Header = layout.Header, Entries = layout.Entries.Select(x => x.Raw).ToArray(), layout.Strings, layout.Resources, layout.ResourceBoundary }));
        if (module.InputId != key || module.RelativePath != "game/modules/" + key.ToLowerInvariant() + "/" + Path.GetFileName(original)) return null;
        try
        {
            var path = SafePaths.Child(root, module.RelativePath);
            return File.Exists(path) ? new(path, module) : null;
        }
        catch (CacheException) { return null; }
    }
}
