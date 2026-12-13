#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Grafik 04.12.2026: brings tevy.dev CC0 plants (street trees for NeonGrafikStrassenbaeume) into the project.
// Tools/Grafik20261204/tevy_ndmodel.mjs decodes the meshopt/KTX2 glTF files into an .ndmodel (same conventions as the
// 2026-11 exterior pack, checked vertex by vertex against silver-birch), PNG textures and materials.json. This step
//  - copies the textures to Assets/Art/Grafik20261204/Pflanzen/<slug>/ with the pack's import settings
//    (2048, aniso 16, mip bias -0.15, alpha coverage kept in the mips of cut-out leaves, normal maps as NormalMap),
//  - creates instanced URP Lit materials there (cut-out and two-sided where the glTF says MASK / doubleSided),
//  - copies the .ndmodel to Assets/Resources/NeonGrafik/Pflanzen/<slug>.ndmodel (NeonExteriorModelImporter builds
//    the three-level LODGroup prefab the game loads), and the original glTF files with their licence record to
//    Assets/Art/Grafik20261204/Pflanzen/Sources~/<slug>/ (not imported by Unity).
// The models are not part of ExteriorPack/Models (NeonExteriorPackBuild expects exactly 19 there).
// Batch mode: -executeMethod NeonGrafikPflanzenImport.Run [-neon-pflanzen slug,slug,...]
public static class NeonGrafikPflanzenImport
{
    public const string ArtFolder = "Assets/Art/Grafik20261204/Pflanzen", ModelFolder = "Assets/Resources/NeonGrafik/Pflanzen";
    public const string ConvertedFolder = "../Downloads-Grafik20261204/tevy-konvertiert", SourceFolder = "../Downloads-Grafik20261204/tevy";
    public static readonly string[] Default = { "plane-tree", "european-beech", "rowan", "aspen", "ginkgo-tree" };

    [Serializable] sealed class Record { public string name, alphaMode, @base, normal, asset; public bool doubleSided; public float cutoff, roughness, metallic; public float[] color; }
    [Serializable] sealed class RecordList { public Record[] items; }

    public static void Run()
    {
        try
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-neon-pflanzen");
            string[] slugs = index >= 0 && index + 1 < args.Length ? args[index + 1].Split(',') : Default;
            foreach (string slug in slugs) Import(slug.Trim());
            AssetDatabase.SaveAssets();
            foreach (string slug in slugs) Check(slug.Trim());
            Debug.Log("PFLANZEN IMPORT PASS: " + string.Join(", ", slugs));
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError("PFLANZEN IMPORT FAILED: " + e);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    static void Import(string slug)
    {
        string converted = Path.Combine(ConvertedFolder, slug), art = ArtFolder + "/" + slug;
        if (!File.Exists(Path.Combine(converted, slug + ".ndmodel"))) throw new FileNotFoundException("Not converted: " + converted);
        Directory.CreateDirectory(art);
        var records = JsonUtility.FromJson<RecordList>("{\"items\":" + File.ReadAllText(Path.Combine(converted, "materials.json")) + "}").items;
        // Textures first, all in one import pass.
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var r in records)
                foreach (string file in new[] { r.@base, r.normal })
                    if (!string.IsNullOrEmpty(file)) File.Copy(Path.Combine(converted, file), Path.Combine(art, file), true);
        }
        finally { AssetDatabase.StopAssetEditing(); }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        foreach (var r in records)
        {
            if (!string.IsNullOrEmpty(r.@base)) Texture(art + "/" + r.@base, false, r.alphaMode == "MASK", r.cutoff);
            if (!string.IsNullOrEmpty(r.normal)) Texture(art + "/" + r.normal, true, false, 0f);
        }
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) throw new InvalidOperationException("URP Lit shader missing");
        foreach (var r in records)
        {
            if (r.asset != art + "/" + r.name + ".mat") throw new InvalidDataException("Material path " + r.asset + " does not match " + art);
            var m = AssetDatabase.LoadAssetAtPath<Material>(r.asset);
            bool create = m == null;
            if (create) m = new Material(shader);
            m.shader = shader; m.name = r.name; m.enableInstancing = true;
            var colour = r.color != null && r.color.Length >= 3 ? new Color(r.color[0], r.color[1], r.color[2], r.color.Length > 3 ? r.color[3] : 1f) : Color.white;
            m.SetColor("_BaseColor", colour); m.SetColor("_Color", colour);
            var albedo = string.IsNullOrEmpty(r.@base) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(art + "/" + r.@base);
            m.SetTexture("_BaseMap", albedo); m.SetTexture("_MainTex", albedo);
            var normal = string.IsNullOrEmpty(r.normal) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(art + "/" + r.normal);
            m.SetTexture("_BumpMap", normal);
            if (normal != null) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            m.SetFloat("_Smoothness", Mathf.Clamp01(1f - r.roughness)); m.SetFloat("_Metallic", Mathf.Clamp01(r.metallic));
            bool cut = r.alphaMode == "MASK";
            m.SetFloat("_AlphaClip", cut ? 1f : 0f); m.SetFloat("_Cutoff", cut ? r.cutoff : .5f);
            if (cut) { m.EnableKeyword("_ALPHATEST_ON"); m.SetOverrideTag("RenderType", "TransparentCutout"); m.renderQueue = (int)RenderQueue.AlphaTest; }
            else { m.DisableKeyword("_ALPHATEST_ON"); m.SetOverrideTag("RenderType", "Opaque"); m.renderQueue = -1; }
            m.SetFloat("_Cull", r.doubleSided ? 0f : 2f); m.doubleSidedGI = r.doubleSided;
            if (create) AssetDatabase.CreateAsset(m, r.asset); else EditorUtility.SetDirty(m);
        }
        AssetDatabase.SaveAssets();
        // Licence record and original files (Sources~ is not imported).
        string sources = Path.Combine(ArtFolder, "Sources~", slug), original = Path.Combine(SourceFolder, slug);
        Directory.CreateDirectory(sources);
        if (Directory.Exists(original))
            foreach (string file in Directory.GetFiles(original)) File.Copy(file, Path.Combine(sources, Path.GetFileName(file)), true);
        Directory.CreateDirectory(ModelFolder);
        string model = ModelFolder + "/" + slug + ".ndmodel";
        File.Copy(Path.Combine(converted, slug + ".ndmodel"), model, true);
        AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
    }

    static void Texture(string path, bool normal, bool cutout, float cutoff)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer == null) throw new FileNotFoundException("Texture not imported: " + path);
        importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.sRGBTexture = !normal;
        importer.mipmapEnabled = true;
        importer.maxTextureSize = 2048;
        importer.anisoLevel = 16;
        importer.mipMapBias = -.15f;
        importer.filterMode = FilterMode.Trilinear;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.alphaIsTransparency = cutout;
        importer.mipMapsPreserveCoverage = cutout;
        if (cutout) importer.alphaTestReferenceValue = cutoff;
        importer.alphaSource = normal ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
        importer.textureCompression = TextureImporterCompression.Compressed;
        importer.SaveAndReimport();
    }

    static void Check(string slug)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + "/" + slug + ".ndmodel");
        if (prefab == null) throw new InvalidDataException("Import failed: " + slug);
        var group = prefab.GetComponent<LODGroup>();
        if (group == null || group.GetLODs().Length != 3) throw new InvalidDataException("No three-level LODGroup: " + slug);
        var text = new List<string>();
        foreach (var lod in group.GetLODs())
        {
            var r = lod.renderers[0]; var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            if (mesh == null || mesh.subMeshCount != r.sharedMaterials.Length) throw new InvalidDataException("Mesh/material mismatch: " + slug);
            foreach (var m in r.sharedMaterials)
                if (m == null || !m.enableInstancing || m.GetTexture("_BaseMap") == null) throw new InvalidDataException("Material incomplete: " + slug);
            long triangles = 0; for (int s = 0; s < mesh.subMeshCount; s++) triangles += mesh.GetIndexCount(s) / 3;
            text.Add(triangles + " tris " + mesh.subMeshCount + " mats size " + mesh.bounds.size.ToString("F1"));
        }
        Debug.Log("PFLANZE " + slug + ": " + string.Join(" | ", text));
    }
}
#endif
