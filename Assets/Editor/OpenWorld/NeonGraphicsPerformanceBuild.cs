#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Release build of the shared player. Does not rebake unrelated world assets.
public static class NeonGraphicsPerformanceBuild
{
    const string Evidence = "Projektmaterial/Ladehaenger-20261104";
    public static void Run()
    {
        Directory.CreateDirectory(Evidence);
        try
        {
            RepairStaleModelImports();
            Validate();
            Debug.Log(NeonInstancedGrass.ValidateMeadowDistribution());
            Debug.Log("MEADOW INTERPOLATION CASES=" + NeonInstancedGrass.ValidateInterpolationGrid());
            NeonRoadUnionPerformanceValidation.Run();
            // Rebuild only when a terrain-generator source changed. The normal
            // pre-build guard still validates all stored mesh hashes on export.
            const string terrainManifest = "Assets/Resources/NeonRingTerrain/Manifest.json";
            var terrainStamp = File.Exists(terrainManifest)
                ? JsonUtility.FromJson<NeonRingTerrainCache.Manifest>(File.ReadAllText(terrainManifest)) : null;
            if (terrainStamp == null || terrainStamp.sourceHash != NeonRingTerrainCache.ComputeSourceHash())
                NeonRingTerrainBake.BakeMenu();
            AssetDatabase.SaveAssets(); WriteSourceManifest();
            const string player = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = player, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            File.WriteAllText(Evidence + "/Build.txt", $"Result={report.summary.result}\nUnity={Application.unityVersion}\nOutput={Path.GetFullPath(player)}\nErrors={report.summary.totalErrors}\nWarnings={report.summary.totalWarnings}\nSeconds={report.summary.totalTime.TotalSeconds:F3}\nBytes={report.summary.totalSize}\n");
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0) throw new InvalidOperationException("Windows graphics/performance build failed");
            Debug.Log("GRAPHICS PERFORMANCE BUILD PASS " + Path.GetFullPath(player)); EditorApplication.Exit(0);
        }
        catch (Exception error) { File.WriteAllText(Evidence + "/Build-Failed.txt", error.ToString()); Debug.LogException(error); EditorApplication.Exit(1); }
    }
    static void RepairStaleModelImports()
    {
        var repaired = new System.Collections.Generic.HashSet<string>();
        for (int attempt = 0; attempt < 64; attempt++)
        {
            try { NeonGltfColorSpaceGuard.Validate(); return; }
            catch (UnityEditor.Build.BuildFailedException error)
            {
                const string prefix = "Cached glTF data texture is still sRGB: ";
                if (!error.Message.StartsWith(prefix, StringComparison.Ordinal)) throw;
                int end = error.Message.IndexOf(" / ", prefix.Length, StringComparison.Ordinal);
                if (end < 0) throw;
                string model = error.Message.Substring(prefix.Length, end - prefix.Length);
                if (!model.StartsWith("Assets/", StringComparison.Ordinal) || !File.Exists(model) || !repaired.Add(model)) throw;
                Debug.Log("Refreshing stale model import before export: " + model);
                RepairExternalDataTextures(model);
                AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            }
        }
        throw new InvalidOperationException("Too many stale model imports; export stopped for review");
    }
    [Serializable] sealed class TextureReference { public int index = -1; }
    [Serializable] sealed class PbrTextures { public TextureReference metallicRoughnessTexture; }
    [Serializable] sealed class MaterialTextures { public TextureReference normalTexture, occlusionTexture; public PbrTextures pbrMetallicRoughness; }
    [Serializable] sealed class SourceTexture { public int source = -1; }
    [Serializable] sealed class SourceImage { public string uri; }
    [Serializable] sealed class SourceDocument { public MaterialTextures[] materials; public SourceTexture[] textures; public SourceImage[] images; }
    static void RepairExternalDataTextures(string model)
    {
        if (!model.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase)) return;
        var document = JsonUtility.FromJson<SourceDocument>(File.ReadAllText(model));
        if (document?.materials == null || document.textures == null || document.images == null) return;
        var data = new System.Collections.Generic.HashSet<int>();
        void Add(TextureReference texture) { if (texture != null && texture.index >= 0) data.Add(texture.index); }
        foreach (var material in document.materials)
        {
            Add(material.normalTexture); Add(material.occlusionTexture);
            if (material.pbrMetallicRoughness != null) Add(material.pbrMetallicRoughness.metallicRoughnessTexture);
        }
        string assets = Path.GetFullPath("Assets").Replace('\\', '/') + "/";
        foreach (int index in data)
        {
            if (index >= document.textures.Length) continue;
            int image = document.textures[index].source;
            if (image < 0 || image >= document.images.Length) continue;
            string uri = document.images[image].uri;
            if (string.IsNullOrEmpty(uri) || uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
            string full = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(model), Uri.UnescapeDataString(uri))).Replace('\\', '/');
            if (!full.StartsWith(assets, StringComparison.OrdinalIgnoreCase)) continue;
            string path = "Assets/" + full.Substring(assets.Length);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null || !importer.sRGBTexture) continue;
            importer.sRGBTexture = false;
            importer.SaveAndReimport();
            Debug.Log("Restored linear glTF data texture: " + path);
        }
    }
    public static void Validate()
    {
        if (!(GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset)) throw new InvalidOperationException("Default URP asset missing");
        if (QualitySettings.names.Length != 6) throw new InvalidOperationException("Unexpected saved graphics quality index layout");
        if (typeof(NeonGraphicsQuality).GetMethod("Apply", new[] { typeof(int) }) == null) throw new InvalidOperationException("Runtime graphics quality profiles missing");
        if (PlayerSettings.colorSpace != ColorSpace.Linear) throw new InvalidOperationException("PBR linear colour space required");
        var source = (UniversalRenderPipelineAsset)GraphicsSettings.defaultRenderPipeline;
        var originalOverride = QualitySettings.renderPipeline;
        var originalAnisotropy = QualitySettings.anisotropicFiltering;
        bool originalRealtimeProbes = QualitySettings.realtimeReflectionProbes;
        string originalJson = EditorJsonUtility.ToJson(source);
        try
        {
            float previousScale = 0, previousShadowRange = 0;
            for (int level = 0; level < QualitySettings.names.Length; level++)
            {
                NeonGraphicsQuality.Apply(level);
                if (!QualitySettings.realtimeReflectionProbes) throw new InvalidOperationException("Scheduled sky captures disabled at quality " + level);
                var profile = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
                if (profile == null || profile == source) throw new InvalidOperationException("Quality must use a private pipeline clone: " + level);
                if (profile.renderScale < previousScale || profile.shadowDistance < previousShadowRange)
                    throw new InvalidOperationException("Graphics profile cost order regressed at " + level);
                if (level == 2 && (profile.renderScale >= source.renderScale || profile.msaaSampleCount >= source.msaaSampleCount || profile.shadowCascadeCount >= source.shadowCascadeCount))
                    throw new InvalidOperationException("Medium must lower the original URP pixel, MSAA and cascade cost");
                // Ultra keeps native resolution; its edges come from SMAA (measured
                // cheaper than MSAA 4x on the target iGPU, equally sharp asphalt).
                if (level == 5 && (profile.renderScale != source.renderScale ||
                    (NeonGraphicsQuality.ProfileAntialiasing(5) == 0 && profile.msaaSampleCount != source.msaaSampleCount)))
                    throw new InvalidOperationException("Ultra must preserve original render resolution and edge quality");
                previousScale = profile.renderScale; previousShadowRange = profile.shadowDistance;
            }
            if (EditorJsonUtility.ToJson(source) != originalJson) throw new InvalidOperationException("Quality change modified the authored URP asset");
        }
        finally { QualitySettings.renderPipeline = originalOverride; QualitySettings.anisotropicFiltering = originalAnisotropy; QualitySettings.realtimeReflectionProbes = originalRealtimeProbes; }
        Debug.Log("GRAPHICS PERFORMANCE SOURCE PASS: six stable quality indexes; ordered private profiles; Medium reduces pixel/MSAA/cascade work; Ultra preserves original resolution with profile AA; authored URP unchanged; linear PBR");
    }
    static void WriteSourceManifest()
    {
        var sources = Directory.EnumerateFiles("Assets", "*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".shader", StringComparison.OrdinalIgnoreCase))
            .Concat(new[] { "ProjectSettings/QualitySettings.asset", "ProjectSettings/GraphicsSettings.asset", "Assets/NeonDistrictPrototype/Rendering/PrototypeURP.asset" })
            .OrderBy(path => path, StringComparer.Ordinal);
        var manifest = new StringBuilder();
        using (var hash = SHA256.Create()) foreach (string path in sources)
            manifest.Append(BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "")).Append("  ").AppendLine(path.Replace('\\', '/'));
        File.WriteAllText(Evidence + "/Built-Sources.sha256", manifest.ToString());
    }
}
#endif
