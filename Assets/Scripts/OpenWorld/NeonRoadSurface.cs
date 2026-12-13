using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>One shared PBR asphalt asset for public roads; world projection belongs to its shader.</summary>
public static class NeonRoadSurface
{
    public const string ResourcePath = "NeonAutobahn20/Asphalt";
    public const string ShaderName = "NeonDistrict/Road Asphalt World";
    // Original Poly Haven Asphalt Pit Lane scan: one repeat covers 2 x 2 metres.
    public const float MetresPerTile = 2f;
    private static Material shared;
    private static Material whitePaint, yellowPaint;
    public static Material WhitePaint => whitePaint != null ? whitePaint :
        (whitePaint = Resources.Load<Material>("NeonRoads/WhitePaint"));
    public static Material YellowPaint => yellowPaint != null ? yellowPaint :
        (yellowPaint = Resources.Load<Material>("NeonRoads/YellowPaint"));
    public static Material Shared
    {
        get
        {
            if (shared == null) shared = Resources.Load<Material>(ResourcePath);
            if (shared == null) throw new InvalidOperationException("Central public-road asphalt missing: " + ResourcePath);
            return shared;
        }
    }

    public static bool IsLegacyAsphalt(Material material)
    {
        if (material == null || material == Shared) return false;
        // Exact legacy asset names, never general renderer-name heuristics: roofs,
        // paint, paving, terrain, barriers and the private circuit stay separate.
        return material.name == "asphalt_02" || material.name == "EnvAsphalt" || material.name == "Asphalt" || material.name == "AsphaltPatch";
    }

    public static int BindLegacyScene(Scene scene)
    {
        int replaced = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            // The authored outdoor garage apron was formerly assigned concrete.
            // Match this exact scene identity, never replace indoor concrete floors.
            if (renderer.name == "Garage driveway" && materials.Length == 1)
            { renderer.sharedMaterial = Shared; replaced++; continue; }
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
                if (materials[i] != Shared && IsLegacyAsphalt(materials[i]))
                { materials[i] = Shared; changed = true; replaced++; }
            if (changed) renderer.sharedMaterials = materials;
        }
        return replaced;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        BindLegacyScene(scene);
    }
}
