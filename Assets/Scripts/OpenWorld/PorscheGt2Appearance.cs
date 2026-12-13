using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Presentation-only correction for the supplied 2018 GT2 RS glTF. Keep its
// palette atlas, PBR maps, surface geometry and light controls intact.
[DisallowMultipleComponent]
public sealed class PorscheGt2Appearance : MonoBehaviour
{
    readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
    bool configured;

    public void Configure()
    {
        if (configured) return;
        configured = true;
        var redLensTemplate = Resources.Load<Material>("M8RearLampLens");
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            var slots = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < slots.Length; ++i)
            {
                var original = slots[i];
                if (original == null) continue;
                string name = original.name;
                bool paint = name.Equals("phong4", StringComparison.OrdinalIgnoreCase);
                bool palette = name.Equals("coloured", StringComparison.OrdinalIgnoreCase);
                bool carbon = name.Equals("carbon", StringComparison.OrdinalIgnoreCase) || name.Equals("standardSurface1", StringComparison.OrdinalIgnoreCase);
                bool glass = name.Equals("glass", StringComparison.OrdinalIgnoreCase);
                bool lens = name.Equals("red_glass", StringComparison.OrdinalIgnoreCase);
                bool lights = name.Equals("lights", StringComparison.OrdinalIgnoreCase);
                if (!paint && !palette && !carbon && !glass && !lens && !lights) continue;

                // Those textures are unique to this GLB. No resampling or
                // reimport: trilinear/anisotropy improves oblique viewing.
                ImproveTexture(original, "baseColorTexture", !palette);
                ImproveTexture(original, "metallicRoughnessTexture", true);
                ImproveTexture(original, "normalTexture", true);
                if (lights) continue; // preserve source and exact lamp-extraction material name

                if (!copies.TryGetValue(original, out var corrected))
                {
                    if (lens && redLensTemplate != null)
                    {
                        // The source requests BLEND but its glTF material arrives
                        // opaque in URP; restore a transparent red optical cover.
                        corrected = new Material(redLensTemplate) { name = "red_glass" };
                        corrected.SetColor("_BaseColor", new Color(.48f, .012f, .008f, .55f));
                        corrected.SetColor("_Color", new Color(.48f, .012f, .008f, .55f));
                        corrected.SetColor("_EmissionColor", Color.black);
                        corrected.SetFloat("_Smoothness", .88f);
                        corrected.SetFloat("_Cull", (float)CullMode.Off);
                    }
                    else
                    {
                        corrected = new Material(original) { name = original.name };
                        if (paint && corrected.HasProperty("roughnessFactor")) corrected.SetFloat("roughnessFactor", .17f);
                        if (palette && corrected.HasProperty("roughnessFactor")) corrected.SetFloat("roughnessFactor", .23f);
                        if (carbon && corrected.HasProperty("roughnessFactor")) corrected.SetFloat("roughnessFactor", .40f);
                        if (glass && corrected.HasProperty("_Smoothness")) corrected.SetFloat("_Smoothness", .86f);
                    }
                    copies.Add(original, corrected);
                }
                slots[i] = corrected;
                changed = true;
            }
            if (changed) renderer.sharedMaterials = slots;
        }
    }

    static void ImproveTexture(Material material, string property, bool oblique)
    {
        if (!material.HasProperty(property)) return;
        var texture = material.GetTexture(property);
        if (texture == null) return;
        if (oblique && texture.mipmapCount > 1)
        {
            texture.filterMode = FilterMode.Trilinear;
            texture.anisoLevel = Mathf.Max(texture.anisoLevel, 8);
            texture.mipMapBias = -.25f;
        }
    }

    void OnDestroy()
    {
        foreach (var material in copies.Values) if (material != null) Destroy(material);
        copies.Clear();
    }
}
