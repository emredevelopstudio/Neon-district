using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Grafik-Paket 2 Teil B (03.12.2026): the Poly Haven jacaranda (CC0) as a second street tree.
// Until now almost every tree along the roads was the same Poly Haven tree_small_02. The roadside dressing
// (NeonRoadsideDressing) plants a wide-crowned tree in a share of the avenues, at hedge ends and in pocket parks;
// while Grafik-Paket 2 is on (always in the game) these places show the jacaranda, otherwise the old tree.
//  - Asset bundle StreamingAssets/NeonStreet/neonjacaranda (Buildkopien/Grafik-20261203/BundleProjekt,
//    Paket2Build.RunJacaranda): three levels made from the 3.86 million triangle scan by
//    Tools/Grafik20261203/jacaranda_lods.py and blender_decimate.py (41,000 / 13,000 / 2,900 triangles,
//    crown lifted to about 2.7 m for the traffic, about 8 m tall), and its 1k textures.
//  - Materials are copies of the game's own street tree materials (shader NeonDistrict/Instanced Meadow Wind:
//    wind, distance fade, wet bark, night tint); only textures and the leaf tint change.
//  - In bloom: a share of the wide trees (NeonRoadsideDressing.WideBloomShare) wears the lilac leaf texture
//    BloomRGBA (the scan is green-leaved; recoloured by jacaranda_lods.py bloom, as the jacarandas of Forza Horizon 5).
// Off from the start: -neon-paket2-aus (whole package) or TreesOn = 0.
internal static class NeonGrafikJacaranda
{
    internal static bool TreesOn = true;
    // Level ranges in metres (the last level reaches the roadside draw range); levels below ShadowLevels cast shadows.
    internal static float NearRange = 16f, MiddleRange = 48f;
    internal static int ShadowLevels = 2;
    // Baum-B: .72 without fresh lift read dark against the sky; .84 + .15 fresh, more backlight.
    // Bluete-A: the bloom tint (acts at 30 % on the lilac) warmer, so the crown reads lilac instead of blue-violet.
    internal static Color LeafTint = new Color(.84f, .84f, .84f), BloomTint = new Color(1.35f, 1.05f, .8f);
    internal static float LeafTransmission = .09f, LeafFreshness = .15f, LeafSmoothness = .28f, BloomTransmission = .08f;

    internal static bool Ready => levelMeshes != null;
    internal static bool Active => TreesOn && NeonGrafikPaket2.On && Ready;
    internal static Mesh[][] LevelMeshes => levelMeshes;
    internal static Material[][] LevelMaterials => levelMaterials;
    // The same levels with the bloom leaves (null when the bundle has no bloom texture).
    internal static Material[][] BloomMaterials => bloomMaterials;
    internal static float[] Ranges => new[] { NearRange, MiddleRange, 0f };
    internal static string State => failed ? "fehlt" : !Ready ? "laedt" : Active ? "jacaranda" : "alt";

    static AssetBundleCreateRequest bundleRequest;
    static AssetBundleRequest assetsRequest;
    static AssetBundle bundle;
    static bool started, failed;
    static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
    static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
    static Mesh[][] levelMeshes;
    static Material[][] levelMaterials, bloomMaterials;
    static Material bark, branches, leaves, bloom;
    static float nextTemplateLog, nextConfigure;

    // Ticked by NeonGrafikPaket2.Tick (once per frame).
    internal static void Tick()
    {
        if (failed) return;
        if (Ready)
        {
            if (Time.unscaledTime >= nextConfigure) { nextConfigure = Time.unscaledTime + 1f; Configure(); }
            return;
        }
        if (!started) Begin();
        else Collect();
    }

    static void Begin()
    {
        started = true;
        string path = Path.Combine(Application.streamingAssetsPath, "NeonStreet", "neonjacaranda");
        if (!File.Exists(path)) { failed = true; Debug.LogWarning("GRAFIK-JACARANDA: bundle missing " + path); return; }
        bundleRequest = AssetBundle.LoadFromFileAsync(path);
    }

    static void Collect()
    {
        if (bundleRequest != null)
        {
            if (!bundleRequest.isDone) return;
            bundle = bundleRequest.assetBundle; bundleRequest = null;
            if (bundle == null) { failed = true; Debug.LogWarning("GRAFIK-JACARANDA: bundle could not be opened"); return; }
            assetsRequest = bundle.LoadAllAssetsAsync();
            return;
        }
        if (assetsRequest != null)
        {
            if (!assetsRequest.isDone) return;
            foreach (var asset in assetsRequest.allAssets)
            {
                if (asset is Mesh m) meshes[m.name.Replace('_', ' ')] = m;
                else if (asset is Texture2D t) textures[t.name] = t;
            }
            assetsRequest = null;
            if (!meshes.ContainsKey("Jacaranda L0 leaves") || !textures.ContainsKey("LeavesRGBA")) { failed = true; Debug.LogWarning("GRAFIK-JACARANDA: bundle incomplete (" + meshes.Count + " meshes, " + textures.Count + " textures)"); return; }
        }
        // The materials copy the street tree of the roadside dressing, which exists once the world is installed.
        if (!NeonRoadsideDressing.TreeTemplates(out var barkTemplate, out var branchTemplate, out var leafTemplate))
        {
            if (Time.unscaledTime >= nextTemplateLog) { nextTemplateLog = Time.unscaledTime + 30f; Debug.Log("GRAFIK-JACARANDA: waiting for the street tree materials"); }
            return;
        }
        bark = Copy(barkTemplate, "Jacaranda trunk", "TrunkColor", "TrunkNormal", "TrunkARM");
        branches = Copy(branchTemplate, "Jacaranda branches", "BranchColor", "BranchNormal", "BranchARM");
        leaves = Copy(leafTemplate, "Jacaranda leaves", "LeavesRGBA", "LeavesNormal", "LeavesARM");
        if (textures.ContainsKey("BloomRGBA")) bloom = Copy(leafTemplate, "Jacaranda bloom", "BloomRGBA", "LeavesNormal", "LeavesARM");
        Configure();
        var lm = new Mesh[3][]; var mm = new Material[3][]; var bm = bloom != null ? new Material[3][] : null;
        for (int l = 0; l < 3; l++)
        {
            meshes.TryGetValue("Jacaranda L" + l + " trunk", out var trunk);
            meshes.TryGetValue("Jacaranda L" + l + " branches", out var limbs);
            meshes.TryGetValue("Jacaranda L" + l + " leaves", out var crown);
            lm[l] = new[] { trunk, limbs, crown };
            mm[l] = new[] { bark, branches, leaves };
            if (bm != null) bm[l] = new[] { bark, branches, bloom };
        }
        levelMaterials = mm; bloomMaterials = bm; levelMeshes = lm;
        Debug.Log("GRAFIK-JACARANDA: ready, " + meshes.Count + " meshes, " + textures.Count + " textures, bloom " + (bloom != null) + ", templates " + barkTemplate.name + "/" + branchTemplate.name + "/" + leafTemplate.name);
    }

    static Material Copy(Material template, string name, string colour, string normal, string arm)
    {
        var m = new Material(template) { name = name, hideFlags = HideFlags.DontUnloadUnusedAsset, enableInstancing = true };
        if (textures.TryGetValue(colour, out var c)) m.SetTexture("_BaseMap", c);
        if (textures.TryGetValue(normal, out var n)) m.SetTexture("_BumpMap", n);
        if (textures.TryGetValue(arm, out var r)) { m.SetTexture("_RoughnessMap", r); m.SetVector("_RoughnessChannel", new Vector4(0f, 1f, 0f, 0f)); }
        return m;
    }

    // Leaf look (tunable from the DayProbe photo harness; Configure runs again on the next ready check).
    internal static void Configure()
    {
        if (leaves == null) return;
        leaves.SetColor("_BaseColor", LeafTint);
        leaves.SetFloat("_Transmission", LeafTransmission);
        leaves.SetFloat("_Freshness", LeafFreshness);
        leaves.SetFloat("_SmoothnessScale", LeafSmoothness);
        if (bloom == null) return;
        // The lilac lies outside the shader's green foliage mask: the tint acts at 30 %, no fresh-green lift.
        bloom.SetColor("_BaseColor", BloomTint);
        bloom.SetFloat("_Transmission", BloomTransmission);
        bloom.SetFloat("_Freshness", 0f);
        bloom.SetFloat("_SmoothnessScale", LeafSmoothness);
    }
}
