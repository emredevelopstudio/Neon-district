using System;
using System.Collections.Generic;
using UnityEngine;

// Grafik 04.12.2026 (step 3, plants): street trees of five CC0 species from tevy.dev instead of the same Poly Haven
// tree_small_02 along every road. NeonRoadsideDressing gives every street (road line) one species, as real avenues
// are planted; where the crown of that species would reach into a map building a narrow species stands instead.
// The wide-crowned jacaranda places (NeonGrafikJacaranda) stay.
//  - Models: Assets/Resources/NeonGrafik/Pflanzen/<slug>.ndmodel (three levels each; decoded by
//    Tools/Grafik20261204/tevy_ndmodel.mjs, imported by NeonGrafikPflanzenImport; licence record in
//    Assets/Art/Grafik20261204/Pflanzen/Sources~/<slug>/meta.json).
//  - Materials are copies of the game's own street tree materials (shader NeonDistrict/Instanced Meadow Wind: wind,
//    distance fade, wet bark, night tint), as for the jacaranda; only textures, colour and roughness change. The iron
//    grate of the ginkgo keeps its instanced URP Lit material.
// Off from the start (old tree everywhere): -neon-strassenbaeume-aus.
internal static class NeonGrafikStrassenbaeume
{
    internal static bool On = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-strassenbaeume-aus") < 0;
    // Level ranges in metres like the jacaranda (the last level reaches the roadside draw range); levels below
    // ShadowLevels cast shadows.
    internal static float NearRange = 16f, MiddleRange = 46f;
    internal static int ShadowLevels = 2;
    internal static Color LeafTint = new Color(.86f, .86f, .86f);
    internal static float LeafTransmission = .09f, LeafFreshness = .10f, LeafSmoothness = .55f, BarkSmoothness = .45f;

    internal sealed class Art
    {
        public string slug; public float height, scale, crown; public bool narrow;
        public Mesh[] meshes; public Material[][] materials;
    }
    // Height in the game (metres) and whether the crown is narrow enough for tight streets.
    static readonly (string slug, float height, bool narrow)[] Table =
    {
        ("plane-tree", 11.5f, false), ("european-beech", 11f, false), ("rowan", 8f, true), ("aspen", 11f, true), ("ginkgo-tree", 10f, true)
    };

    internal static readonly List<Art> Arten = new List<Art>();
    internal static string State { get; private set; } = "laedt";
    static readonly List<(Material copy, Color colour)> leaves = new List<(Material, Color)>();
    static readonly Dictionary<int, Texture2D> roughness = new Dictionary<int, Texture2D>();

    // Called once by NeonRoadsideDressing.BuildModels with the game's street tree materials as templates.
    internal static void Prepare(Material barkTemplate, Material branchTemplate, Material leafTemplate)
    {
        Arten.Clear(); leaves.Clear();
        if (!On) { State = "aus"; return; }
        var copies = new Dictionary<Material, Material>();
        var text = new System.Text.StringBuilder();
        foreach (var (slug, height, narrow) in Table)
        {
            var prefab = Resources.Load<GameObject>("NeonGrafik/Pflanzen/" + slug);
            var group = prefab != null ? prefab.GetComponent<LODGroup>() : null;
            var lods = group != null ? group.GetLODs() : null;
            if (lods == null || lods.Length != 3) { Debug.LogWarning("GRAFIK-STRASSENBAEUME: " + slug + " fehlt"); continue; }
            var art = new Art { slug = slug, height = height, narrow = narrow, meshes = new Mesh[3], materials = new Material[3][] };
            for (int l = 0; l < 3 && art != null; l++)
            {
                var renderer = lods[l].renderers.Length > 0 ? lods[l].renderers[0] : null;
                var filter = renderer != null ? renderer.GetComponent<MeshFilter>() : null;
                if (filter == null || filter.sharedMesh == null) { art = null; break; }
                art.meshes[l] = filter.sharedMesh;
                var source = renderer.sharedMaterials; var list = new Material[source.Length];
                for (int s = 0; s < source.Length; s++)
                {
                    if (source[s] == null) continue;
                    if (!copies.TryGetValue(source[s], out var copy)) copies[source[s]] = copy = Copy(source[s], barkTemplate, branchTemplate, leafTemplate);
                    list[s] = copy;
                }
                art.materials[l] = list;
            }
            if (art == null) { Debug.LogWarning("GRAFIK-STRASSENBAEUME: " + slug + " unvollstaendig"); continue; }
            // The .ndmodel has its foot at y = 0 and the crown centred on x = z = 0.
            var b = art.meshes[0].bounds;
            art.scale = height / Mathf.Max(.5f, b.max.y);
            art.crown = Mathf.Max(b.extents.x, b.extents.z) * art.scale;
            Arten.Add(art);
            text.Append(' ').Append(slug).Append(' ').Append(height.ToString("0.0")).Append("m/").Append(art.crown.ToString("0.0")).Append("m");
        }
        Configure();
        State = Arten.Count == 0 ? "fehlt" : Arten.Count + "arten";
        Debug.Log("GRAFIK-STRASSENBAEUME: " + Arten.Count + " Arten (Hoehe/Kronenradius):" + text + ", Vorlagen " + barkTemplate.name + "/" + branchTemplate.name + "/" + leafTemplate.name);
    }

    static Material Copy(Material source, Material barkTemplate, Material branchTemplate, Material leafTemplate)
    {
        string name = source.name.ToLowerInvariant();
        // The ginkgo's tree grate (iron, soil) stays the imported, instanced URP Lit material.
        if (name.Contains("grate")) return source;
        bool bark = name.Contains("bark"), twig = name.Contains("twig");
        var m = new Material(bark ? barkTemplate : twig ? branchTemplate : leafTemplate)
        { name = "Strassenbaum " + source.name, hideFlags = HideFlags.DontUnloadUnusedAsset, enableInstancing = true };
        m.SetTexture("_BaseMap", source.GetTexture("_BaseMap"));
        m.SetTexture("_BumpMap", source.GetTexture("_BumpMap"));
        m.SetTexture("_RoughnessMap", Roughness(1f - source.GetFloat("_Smoothness")));
        m.SetVector("_RoughnessChannel", new Vector4(1f, 0f, 0f, 0f));
        m.SetFloat("_Cutoff", source.IsKeywordEnabled("_ALPHATEST_ON") ? source.GetFloat("_Cutoff") : .02f);
        var colour = source.GetColor("_BaseColor");
        if (bark || twig) { m.SetColor("_BaseColor", colour); m.SetFloat("_SmoothnessScale", BarkSmoothness); }
        else leaves.Add((m, colour));
        return m;
    }

    // tevy gives one roughness factor per material: a 1x1 texture read through the shader's roughness channel.
    static Texture2D Roughness(float value)
    {
        int key = Mathf.RoundToInt(Mathf.Clamp01(value) * 100f);
        if (roughness.TryGetValue(key, out var t)) return t;
        t = new Texture2D(1, 1, TextureFormat.RGBA32, false, true) { name = "Strassenbaum roughness " + key, hideFlags = HideFlags.DontUnloadUnusedAsset };
        byte v = (byte)Mathf.RoundToInt(key * 2.55f);
        t.SetPixel(0, 0, new Color32(v, v, v, 255)); t.Apply(false, true);
        roughness[key] = t;
        return t;
    }

    // Leaf look (tunable from the DayProbe photo harness).
    internal static void Configure()
    {
        foreach (var (m, colour) in leaves)
        {
            m.SetColor("_BaseColor", LeafTint * colour);
            m.SetFloat("_Transmission", LeafTransmission);
            m.SetFloat("_Freshness", LeafFreshness);
            m.SetFloat("_SmoothnessScale", LeafSmoothness);
        }
    }
}
