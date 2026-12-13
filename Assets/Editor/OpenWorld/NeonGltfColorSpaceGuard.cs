#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

// glTFast chooses embedded texture color spaces from activeColorSpace while
// importing, but its importer does not register that setting as a dependency.
// Invalidate cached model artifacts when the project color space changes.
[InitializeOnLoad]
public sealed class NeonGltfColorSpaceGuard : AssetPostprocessor
{
    const string Dependency = "NeonDistrict/glTF-data-color-space-v1";
    static ColorSpace? registeredSpace;
    static NeonGltfColorSpaceGuard() { EditorApplication.update += RegisterWhenIdle; }
    public override uint GetVersion() => 1;
    static void RegisterWhenIdle()
    {
        if (EditorApplication.isUpdating || AssetDatabase.IsAssetImportWorkerProcess()) return;
        RegisterDependency();
    }
    static void RegisterDependency()
    {
        var space = QualitySettings.activeColorSpace;
        if (registeredSpace == space) return;
        AssetDatabase.RegisterCustomDependency(Dependency, Hash128.Compute("raw-glTF-data-v1/" + space));
        registeredSpace = space;
    }
    void OnPreprocessAsset()
    {
        if (IsGltf(assetPath)) context.DependsOnCustomDependency(Dependency);
    }
    static bool IsGltf(string path) => path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase);
    static IEnumerable<string> Models()
    {
        foreach (string path in Directory.EnumerateFiles("Assets", "*", SearchOption.AllDirectories))
            if (IsGltf(path)) yield return path.Replace('\\', '/');
    }
    [MenuItem("Neon District/Graphics/Repair glTF color-space cache")]
    public static void Repair()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode before repairing imports");
        if (PlayerSettings.colorSpace != QualitySettings.activeColorSpace)
            throw new InvalidOperationException("Restart Unity to activate the selected color space before model import");
        RegisterDependency();
        int count = 0;
        foreach (string path in Models())
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            count++;
        }
        Validate();
        Debug.Log("GLTF COLORSPACE REPAIR PASS models=" + count + " space=" + QualitySettings.activeColorSpace);
    }
    public static void RepairAndExit()
    {
        try { Repair(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogError("GLTF COLORSPACE REPAIR FAIL " + e); EditorApplication.Exit(1); }
    }
    public static void Validate()
    {
        if (PlayerSettings.colorSpace != QualitySettings.activeColorSpace)
            throw new BuildFailedException("glTF import color space does not match the selected player color space; restart Unity");
        if (QualitySettings.activeColorSpace != ColorSpace.Linear) return;
        int count = 0, colors = 0;
        foreach (string path in Models())
        {
          var assets = AssetDatabase.LoadAllAssetsAtPath(path);
          var dataTextures = new HashSet<Texture>();
          foreach (var asset in assets)
          {
            if (!(asset is Material m)) continue;
            foreach (string slot in new[] { "normalTexture", "metallicRoughnessTexture", "occlusionTexture", "clearcoatNormalTexture", "clearcoatRoughnessTexture" })
                if (m.HasProperty(slot) && m.GetTexture(slot) != null) dataTextures.Add(m.GetTexture(slot));
          }
          foreach (var asset in assets)
          {
            if (!(asset is Material material)) continue;
            foreach (string property in new[] { "baseColorTexture", "emissiveTexture" })
            {
                if (!material.HasProperty(property) || material.GetTexture(property) == null) continue;
                colors++;
                if (!GraphicsFormatUtility.IsSRGBFormat(material.GetTexture(property).graphicsFormat))
                {
                    // Some authored interiors reuse one image as both normal
                    // and albedo. glTFast currently deduplicates those views.
                    // Keep its data view linear and report this source issue;
                    // an unambiguous color texture must still stay sRGB.
                    if (!dataTextures.Contains(material.GetTexture(property)))
                        throw new BuildFailedException("glTF color texture lost its sRGB view: " + path + " / " + material.name + " / " + property);
                    Debug.LogWarning("GLTF SOURCE SHARED COLOR/DATA IMAGE: " + path + " / " + material.name + " / " + property + "; retaining the linear data view; separate source views are not supported by this importer.");
                }
            }
            foreach (string property in new[] { "normalTexture", "metallicRoughnessTexture", "occlusionTexture", "clearcoatNormalTexture", "clearcoatRoughnessTexture" })
            {
                if (!material.HasProperty(property)) continue;
                Texture texture = material.GetTexture(property);
                if (texture == null) continue;
                count++;
                if (GraphicsFormatUtility.IsSRGBFormat(texture.graphicsFormat))
                    throw new BuildFailedException("Cached glTF data texture is still sRGB: " + path + " / " + material.name + " / " + property + ". Run Neon District/Graphics/Repair glTF color-space cache.");
            }
        }
        }
        Debug.Log("GLTF COLORSPACE VALIDATION PASS linear data slots=" + count + " color slots=" + colors);
    }
}

public sealed class NeonGltfColorSpaceBuildCheck : IPreprocessBuildWithReport
{
    public int callbackOrder => -1000;
    public void OnPreprocessBuild(BuildReport report) { NeonGltfColorSpaceGuard.Validate(); }
}
#endif
