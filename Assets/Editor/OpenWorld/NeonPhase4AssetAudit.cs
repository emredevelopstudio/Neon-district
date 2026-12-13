#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>Read-only import audit for the selected Phase 4 glTF assets.
/// Execute in batch mode with -quit -executeMethod NeonPhase4AssetAudit.Run.
/// It instantiates temporary in-memory objects and does not save a scene or asset.</summary>
public static class NeonPhase4AssetAudit
{
    public static void Run()
    {
        string[] resources = {
            "Phase4Facade/modular_urban_apartments_facade_1k",
            "Phase4GarageDoor/rollershutter_door_1k",
            "Phase4StreetLamp/street_lamp_01_1k"
        };
        int errors = 0;
        foreach (string path in resources) errors += Audit(path);
        if (errors != 0) throw new InvalidOperationException("PHASE4 ASSET AUDIT FAIL: " + errors + " missing assets, meshes or material shaders; see previous diagnostics.");
        Debug.Log("PHASE4 ASSET AUDIT PASS: resource assets, mesh and material references loaded; this is not a player rendering or performance test.");
    }

    private static int Audit(string path)
    {
        var asset = Resources.Load<GameObject>(path);
        if (asset == null) { Debug.LogError("PHASE4 ASSET AUDIT: missing GameObject at Resources/" + path); return 1; }
        GameObject instance = UnityEngine.Object.Instantiate(asset);
        instance.name = "TEMP asset import audit";
        try
        {
            var filters = instance.GetComponentsInChildren<MeshFilter>(true);
            var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
            var materials = new HashSet<Material>();
            int errors = 0, unreadable = 0, meshes = 0;
            ulong indices = 0;
            bool boundsSet = false;
            Bounds bounds = default;
            foreach (var filter in filters)
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) { errors++; continue; }
                meshes++;
                if (!mesh.isReadable) unreadable++;
                for (int i = 0; i < mesh.subMeshCount; i++) indices += mesh.GetIndexCount(i);
            }
            foreach (var renderer in renderers)
            {
                if (!boundsSet) { bounds = renderer.bounds; boundsSet = true; }
                else bounds.Encapsulate(renderer.bounds);
                foreach (Material mat in renderer.sharedMaterials)
                {
                    if (mat == null || mat.shader == null) { errors++; continue; }
                    materials.Add(mat);
                }
            }
            if (meshes == 0 || renderers.Length == 0 || !boundsSet) errors++;
            Debug.Log($"PHASE4 ASSET AUDIT: {path}; meshFilters={filters.Length}; meshes={meshes}; renderers={renderers.Length}; unreadableMeshes={unreadable}; triangles={indices / 3}; materials={materials.Count}; worldBoundsCenter={bounds.center.ToString("F3")}; worldBoundsSize={bounds.size.ToString("F3")}; errors={errors}");
            foreach (Material mat in materials)
                Debug.Log($"PHASE4 MATERIAL: {path}; name={mat.name}; shader={mat.shader.name}; supported={mat.shader.isSupported}; renderQueue={mat.renderQueue}");
            if (path.StartsWith("Phase4Facade/", StringComparison.Ordinal))
            {
                string[] sampleNames = { "wall_standard_standard_01", "wall_window_centered_large_01", "window_centered_large_01", "window_centered_small_01", "wall_door_centered_small_01", "door_centered_small_01", "crown_standard_standard_01" };
                Transform[] transforms = instance.GetComponentsInChildren<Transform>(true);
                foreach (string name in sampleNames)
                {
                    Transform found = Array.Find(transforms, item => item.name == name);
                    if (found == null) { Debug.LogWarning("PHASE4 MODULE: missing node " + name); continue; }
                    var filter = found.GetComponent<MeshFilter>();
                    var mesh = filter == null ? null : filter.sharedMesh;
                    Debug.Log($"PHASE4 MODULE: {name}; localPosition={found.localPosition.ToString("F3")}; localRotation={found.localEulerAngles.ToString("F2")}; localScale={found.localScale.ToString("F3")}; meshBounds={(mesh == null ? "none" : mesh.bounds.ToString())}; readable={(mesh != null && mesh.isReadable)}");
                }
            }
            return errors;
        }
        finally { UnityEngine.Object.DestroyImmediate(instance); }
    }
}
#endif
