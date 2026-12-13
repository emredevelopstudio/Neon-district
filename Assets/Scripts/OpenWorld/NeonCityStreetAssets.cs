using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal static class NeonCityStreetAssets
{
    private const string ResourceFolder = "NeonStreetAssets/";
    private static readonly Dictionary<string, GameObject> Models = new Dictionary<string, GameObject>();
    private static Material brick;

    public static Material Brick
    {
        get
        {
            if (brick == null) brick = Resources.Load<Material>(ResourceFolder + "Bricks029");
            return brick;
        }
    }

    public static bool Place(string name, Transform parent, Vector3 position, Quaternion rotation,
        float cutoff, float scale = 1f)
    {
        var model = Model(name);
        if (model == null) return false;
        var instance = Object.Instantiate(model, position, rotation, parent);
        instance.name = "Street asset " + name;
        instance.transform.localScale = Vector3.one * scale;
        var lod = instance.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(cutoff, instance.GetComponentsInChildren<Renderer>()) });
        lod.RecalculateBounds();
        return true;
    }

    public static bool PlaceMaple(Transform parent, Vector3 position, Quaternion rotation, float scale)
    {
        var near = Model("MapleNear");
        var far = Model("MapleFar");
        if (near == null || far == null) return false;
        var tree = new GameObject("Street asset Maple");
        tree.transform.SetParent(parent, false);
        tree.transform.SetPositionAndRotation(position, rotation);
        tree.transform.localScale = Vector3.one * scale;
        var nearby = Object.Instantiate(near, tree.transform, false).GetComponentsInChildren<Renderer>();
        var distant = Object.Instantiate(far, tree.transform, false).GetComponentsInChildren<Renderer>();
        foreach (Renderer renderer in distant) renderer.shadowCastingMode = ShadowCastingMode.Off;
        var lod = tree.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(.24f, nearby), new LOD(.05f, distant) });
        lod.RecalculateBounds();
        return true;
    }

    public static IEnumerable<GameObject> WarmupModels()
    {
        foreach (string name in new[] { "StreetBench", "MetalBin", "GatedFence", "FireEscape", "MapleNear", "MapleFar" })
            yield return Model(name);
    }

    private static GameObject Model(string name)
    {
        if (Models.TryGetValue(name, out GameObject model)) return model;
        model = Resources.Load<GameObject>(ResourceFolder + name);
        if (model == null) return null;
        foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
        foreach (Material material in renderer.sharedMaterials)
            if (material != null) material.enableInstancing = true;
        Models.Add(name, model);
        return model;
    }
}
