using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Optional reference-zone colour variation on renderer-only mesh copies.
/// The original terrain and embankment colliders continue to use their original meshes.
/// </summary>
public static class NeonRidgeGroundVariation
{
    private const string TemplatePath = "NeonRidgeNature/RidgeGroundVariationTemplate";
    private static readonly string[] GroundNames =
        { "Ridge hills", "Left grassy embankment", "Right grassy embankment" };

    // Editor/Playmode harnesses can set this before Build. Command-line switches
    // remain available across a Playmode domain reload. Null selects colour.
    // "original" leaves the old renderer untouched, "white" is the shader
    // control, and "color" enables the experimental reference-zone tint.
    public static string TestModeOverride { get; set; }

    internal static bool TryApply(Transform root, NeonRidgeCircuit circuit, Material grass,
        List<Mesh> ownedMeshes, List<Material> ownedMaterials)
    {
        string mode = ResolveMode();
        if (mode == "original") return false;
        Material template = Resources.Load<Material>(TemplatePath);
        // The included template contains the normal+metallic shader variant.
        // If the source differs, keep the existing renderer rather than select
        // an unverified or potentially stripped variant in a Player build.
        if (root == null || circuit == null || grass == null || template == null ||
            template.shader == null || !template.shader.isSupported ||
            template.shader.name != "Universal Render Pipeline/Particles/Lit" ||
            !grass.IsKeywordEnabled("_NORMALMAP") || !grass.IsKeywordEnabled("_METALLICSPECGLOSSMAP") ||
            !HasTexture(grass, "_BaseMap") || !HasTexture(grass, "_BumpMap") || !HasTexture(grass, "_MetallicGlossMap"))
        {
            Debug.LogWarning("Neon Ridge ground variation unavailable; original ground retained.");
            return false;
        }

        var filters = new MeshFilter[GroundNames.Length];
        var renderers = new MeshRenderer[GroundNames.Length];
        var originals = new Mesh[GroundNames.Length];
        var originalMaterials = new Material[GroundNames.Length];
        for (int i = 0; i < GroundNames.Length; i++)
        {
            Transform child = root.Find(GroundNames[i]);
            if (child == null) return false;
            filters[i] = child.GetComponent<MeshFilter>();
            renderers[i] = child.GetComponent<MeshRenderer>();
            MeshCollider collider = child.GetComponent<MeshCollider>();
            if (filters[i] == null || renderers[i] == null || collider == null ||
                filters[i].sharedMesh == null || collider.sharedMesh != filters[i].sharedMesh ||
                filters[i].sharedMesh.subMeshCount != 1 || renderers[i].sharedMaterials.Length != 1)
                return false;
            originals[i] = filters[i].sharedMesh;
            originalMaterials[i] = renderers[i].sharedMaterial;
        }

        var clones = new Mesh[GroundNames.Length];
        Material result = null;
        int applied = 0;
        try
        {
            result = new Material(template) { name = "Ridge meadow vertex variation (local)", enableInstancing = false };
            CopyTexture(grass, result, "_BaseMap");
            CopyTexture(grass, result, "_BumpMap");
            CopyTexture(grass, result, "_MetallicGlossMap");
            CopyColor(grass, result, "_BaseColor");
            CopyFloat(grass, result, "_BumpScale");
            CopyFloat(grass, result, "_Smoothness");
            CopyFloat(grass, result, "_Metallic");
            result.EnableKeyword("_NORMALMAP");
            result.EnableKeyword("_METALLICSPECGLOSSMAP");
            Vector3 center = circuit.Point(0);
            for (int i = 0; i < filters.Length; i++)
            {
                clones[i] = UnityEngine.Object.Instantiate(originals[i]);
                clones[i].name = originals[i].name + " (render color copy)";
                Vector3[] vertices = clones[i].vertices;
                var colors = new Color32[vertices.Length];
                for (int v = 0; v < vertices.Length; v++)
                {
                    if (mode == "white") { colors[v] = new Color32(255, 255, 255, 255); continue; }
                    Vector3 point = filters[i].transform.TransformPoint(vertices[v]);
                    float dx = point.x - center.x, dz = point.z - center.z;
                    float fade = 1f - Mathf.SmoothStep(0f, 1f,
                        Mathf.InverseLerp(160f, 260f, Mathf.Sqrt(dx * dx + dz * dz)));
                    float noise = Mathf.PerlinNoise((point.x + 1731f) * .009f, (point.z + 2937f) * .009f);
                    float amount = fade * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.32f, .72f, noise)) * .38f;
                    colors[v] = (Color32)Color.Lerp(Color.white, new Color(.68f, .62f, .47f, 1f), amount);
                }
                clones[i].colors32 = colors;
            }
            for (int i = 0; i < filters.Length; i++)
            {
                filters[i].sharedMesh = clones[i];
                renderers[i].sharedMaterial = result;
                applied++;
            }
            ownedMeshes.AddRange(clones);
            ownedMaterials.Add(result);
            Debug.Log("NEON RIDGE GROUND VARIATION mode=" + mode +
                "; three render-only copies; original collider meshes preserved; start-centred radial fade");
            return true;
        }
        catch (Exception e)
        {
            for (int i = 0; i < applied; i++)
            {
                filters[i].sharedMesh = originals[i];
                renderers[i].sharedMaterial = originalMaterials[i];
            }
            foreach (Mesh mesh in clones) Dispose(mesh);
            Dispose(result);
            Debug.LogWarning("Neon Ridge ground variation failed; original ground retained: " + e.Message);
            return false;
        }
    }

    private static string ResolveMode()
    {
        string mode = TestModeOverride;
        if (string.IsNullOrEmpty(mode))
        {
            foreach (string arg in Environment.GetCommandLineArgs())
            {
                if (arg == "-neonridge-ground-original") return "original";
                if (arg == "-neonridge-ground-white") return "white";
            }
            return "color";
        }
        return mode == "original" || mode == "white" ? mode : "color";
    }
    private static bool HasTexture(Material m, string key) => m.HasProperty(key) && m.GetTexture(key) != null;
    private static void CopyTexture(Material from, Material to, string key)
    {
        if (!from.HasProperty(key) || !to.HasProperty(key)) return;
        to.SetTexture(key, from.GetTexture(key));
        to.SetTextureScale(key, from.GetTextureScale(key));
        to.SetTextureOffset(key, from.GetTextureOffset(key));
    }
    private static void CopyColor(Material from, Material to, string key)
    { if (from.HasProperty(key) && to.HasProperty(key)) to.SetColor(key, from.GetColor(key)); }
    private static void CopyFloat(Material from, Material to, string key)
    { if (from.HasProperty(key) && to.HasProperty(key)) to.SetFloat(key, from.GetFloat(key)); }
    private static void Dispose(UnityEngine.Object item)
    {
        if (item == null) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(item);
        else UnityEngine.Object.DestroyImmediate(item);
    }
}
