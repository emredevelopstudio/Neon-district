using System.Collections.Generic;
using UnityEngine;

// Physically plausible cabin materials. Several imported models author their
// interior (leather, carpet, plastics, rubber) as metal with near-zero
// roughness: metal takes no diffuse light, so the cabin rendered black and
// the seats looked lacquered. Non-metal cabin surfaces become dielectric with
// a roughness that suits the surface; chrome and aluminium stay metal.
public static class NeonCabinMaterials
{
    static readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
    static readonly HashSet<Material> done = new HashSet<Material>();
    public static string Report = "";

    static readonly string[] Metal = { "chrome", "metal", "alu", "steel", "titan", "silver", "nickel", "brushed", "iron", "pedal", "badge", "logo", "emblem", "satin", "speaker", "hex", "alloy" };
    static readonly string[] Skip = { "glass", "light", "lamp", "lens", "mirror", "paint", "screen", "display", "lcd", "needle", "reflect", "caliper", "calliper", "brake", "wheel", "tyre", "tire", "grille", "exhaust", "engine", "chassis", "underbody", "coloured", "carbody" };
    static readonly string[] Fabric = { "alcantara", "suede", "fabric", "cloth", "textile", "carpet", "felt", "headliner", "velour", "parchi" };
    static readonly string[] Leather = { "leather", "seat", "nappa", "upholster" };
    static readonly string[] Rubber = { "rubber", "gummi" };
    static readonly string[] Gloss = { "piano", "gloss", "lacquer" };
    static readonly string[] Carbon = { "carbon" };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { copies.Clear(); done.Clear(); Report = ""; }

    public static bool Named(string name, string[] keys)
    {
        string n = name.ToLowerInvariant();
        foreach (string k in keys) if (n.Contains(k)) return true;
        return false;
    }

    public static bool IsCorrected(Material m) => done.Contains(m) || copies.ContainsValue(m);

    // Returns null when the material stays as it is, the material itself when
    // it was corrected in place, or a corrected cabin-only copy.
    public static Material Correct(Material m, bool sharedWithExterior)
    {
        if (done.Contains(m)) return m;
        if (copies.TryGetValue(m, out var copy)) return copy;
        if (copies.ContainsValue(m)) return m;
        if (m.renderQueue >= 2500 || Named(m.name, Skip) || Named(m.name, Metal)) return null;
        bool gltf = m.HasProperty("metallicFactor") && m.HasProperty("roughnessFactor");
        bool lit = !gltf && m.HasProperty("_Metallic") && m.HasProperty("_Smoothness");
        if (!gltf && !lit) return null;
        float metal = gltf ? m.GetFloat("metallicFactor") : m.GetFloat("_Metallic");
        float rough = gltf ? m.GetFloat("roughnessFactor") : 1f - m.GetFloat("_Smoothness");
        bool mapped = gltf ? m.HasProperty("metallicRoughnessTexture") && m.GetTexture("metallicRoughnessTexture") != null
                           : m.HasProperty("_MetallicGlossMap") && m.GetTexture("_MetallicGlossMap") != null;
        bool fabric = Named(m.name, Fabric), leather = Named(m.name, Leather), gloss = Named(m.name, Gloss);
        float wantRough = fabric ? .9f : Named(m.name, Rubber) ? .8f : leather ? .58f : gloss ? .14f : Named(m.name, Carbon) ? .3f : .55f;
        // Already plausible (e.g. the AMG cabin was tuned by hand).
        if (metal <= .05f && rough >= Mathf.Min(wantRough, .35f) - .02f) return null;
        // An atlas with its own metal map keeps a little metal for the real
        // trims painted into it; everything else becomes fully dielectric.
        // (glTF roughness = factor x map, so the atlas factor is raised.)
        float newMetal = mapped && !leather && !fabric ? Mathf.Min(metal, .22f) : 0f;
        float newRough = gloss ? Mathf.Max(rough, wantRough) : mapped ? Mathf.Max(rough, Mathf.Min(wantRough + .25f, .9f)) : Mathf.Max(rough, wantRough);
        var target = m;
        if (sharedWithExterior) { target = new Material(m) { name = m.name }; copies[m] = target; }
        else done.Add(m);
        if (gltf) { target.SetFloat("metallicFactor", newMetal); target.SetFloat("roughnessFactor", Mathf.Clamp01(newRough)); }
        else { target.SetFloat("_Metallic", newMetal); target.SetFloat("_Smoothness", 1f - Mathf.Clamp01(newRough)); }
        // Untextured black: real black plastics and leathers still reflect ~4 %.
        string colour = gltf ? "baseColorFactor" : "_BaseColor";
        bool textured = gltf ? m.HasProperty("baseColorTexture") && m.GetTexture("baseColorTexture") != null : m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null;
        if (!textured && target.HasProperty(colour))
        {
            Color c = target.GetColor(colour);
            if (c.r * .3f + c.g * .59f + c.b * .11f < .035f) target.SetColor(colour, new Color(Mathf.Max(c.r, .035f), Mathf.Max(c.g, .035f), Mathf.Max(c.b, .037f), c.a));
        }
        Report += (sharedWithExterior ? "Kopie " : "direkt ") + m.name + " " + metal.ToString("F2") + "/" + rough.ToString("F2") + " -> " + newMetal.ToString("F2") + "/" + newRough.ToString("F2") + "\n";
        return target;
    }
}
