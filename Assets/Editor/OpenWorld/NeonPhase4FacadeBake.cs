#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Offline assembly of the original Poly Haven modules. Runtime loads only the
// resulting combined meshes, not the catalogue of 147 source objects.
public static class NeonPhase4FacadeBake
{
    private const string CataloguePath = "Phase4Facade/modular_urban_apartments_facade_1k";
    private const string OutputFolder = "Assets/Resources/Phase4Baked";

    [MenuItem("Neon District/City Phase 4/Bake modular street")]
    public static void Run()
    {
        if (AssetDatabase.IsValidFolder(OutputFolder))
            throw new InvalidOperationException("Phase 4 output folder already exists; refusing to overwrite it: " + OutputFolder);
        var source = Resources.Load<GameObject>(CataloguePath);
        if (source == null) throw new InvalidOperationException("Poly Haven glTF prefab not available in Resources: " + CataloguePath);
        var catalogue = UnityEngine.Object.Instantiate(source);
        catalogue.name = "Temporary facade catalogue";
        var modules = new Dictionary<string, Transform>(StringComparer.Ordinal);
        foreach (var t in catalogue.GetComponentsInChildren<Transform>(true))
            if (!modules.ContainsKey(t.name)) modules.Add(t.name, t);
        string[] required = { "wall_standard_standard_01", "wall_door_centered_small_01", "door_centered_small_01",
            "wall_window_centered_small_01", "window_centered_small_01", "wall_window_centered_large_01", "window_centered_large_01",
            "wall_window_centered_double_01", "window_centered_double_01", "cornice_standard_standard_01", "crown_standard_standard_01" };
        foreach (string n in required) if (!modules.ContainsKey(n))
        {
            UnityEngine.Object.DestroyImmediate(catalogue);
            throw new InvalidOperationException("Missing facade module " + n);
        }
        foreach (string n in required)
        {
            var partFilters = modules[n].GetComponentsInChildren<MeshFilter>(true);
            if (partFilters.Length == 0) throw new InvalidOperationException("No mesh filters on module " + n);
            foreach (var filter in partFilters)
                if (filter.sharedMesh == null || !filter.sharedMesh.isReadable || filter.GetComponent<Renderer>() == null)
                    throw new InvalidOperationException("Module mesh is missing, unreadable or has no renderer: " + n);
        }
        var refFilter = modules["wall_standard_standard_01"].GetComponentInChildren<MeshFilter>(true);
        if (refFilter == null || refFilter.sharedMesh == null)
            throw new InvalidOperationException("Missing wall mesh in source catalogue.");
        // glTFast may mirror glTF's X axis on import. Align every module's
        // shared three-metre cell by the imported wall's right-hand edge.
        float moduleOffset = -refFilter.sharedMesh.bounds.max.x;
        Debug.Log("PHASE4 BAKE: source wall mesh bounds " + refFilter.sharedMesh.bounds + "; moduleOffset=" + moduleOffset);
        AssetDatabase.CreateFolder("Assets/Resources", "Phase4Baked");
        var root = new GameObject("Phase4 baked street houses");
        var brick = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/brick_wall_001.mat");
        var concrete = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/concrete_wall_001.mat");
        if (brick == null || concrete == null) throw new InvalidOperationException("Existing wall materials missing.");
        try
        {
            float[] centers = { 21f, 41f, 61f };
            int[] floors = { 3, 4, 3 };
            for (int house = 0; house < centers.Length; house++)
                BakeHouse(root.transform, house, centers[house], floors[house], house == 1 ? brick : concrete, modules, moduleOffset);
            var path = OutputFolder + "/ShowcaseBuildings.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            if (prefab == null) throw new IOException("Could not save " + path);
            AssetDatabase.SaveAssets();
            Debug.Log("PHASE4 BAKE PASS: three houses, original Poly Haven modules, combined meshes and existing wall materials; prefab=" + path);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(catalogue);
        }
    }

    private static void BakeHouse(Transform parent, int index, float centerZ, int floors, Material shellMaterial,
        Dictionary<string, Transform> modules, float moduleOffset)
    {
        var house = new GameObject("Modular house " + (index + 1));
        house.transform.SetParent(parent, false);
        const float frontX = 10.65f;
        float startZ = centerZ - 7.5f;
        float height = floors * 3f;
        // The shell is visual only. The existing authored scene retains its
        // original box collider over the same 12 x 15 metre footprint.
        var shell = GameObject.CreatePrimitive(PrimitiveType.Cube);
        shell.name = "Building volume";
        shell.transform.SetParent(house.transform, false);
        shell.transform.localPosition = new Vector3(17.1f, height * .5f, centerZ);
        shell.transform.localScale = new Vector3(11.8f, height, 15f);
        UnityEngine.Object.DestroyImmediate(shell.GetComponent<Collider>());
        shell.GetComponent<Renderer>().sharedMaterial = shellMaterial;

        var groups = new Dictionary<Material, List<CombineInstance>>();
        Quaternion facingRoad = Quaternion.Euler(0f, -90f, 0f);
        for (int column = 0; column < 5; column++)
        {
            float along = (column + 1) * 3f + moduleOffset;
            for (int floor = 0; floor < floors; floor++)
            {
                string wall, opening;
                if (floor == 0 && column == 2)
                { wall = "wall_door_centered_small_01"; opening = "door_centered_small_01"; }
                else if ((column + index + floor) % 3 == 0)
                { wall = "wall_window_centered_double_01"; opening = "window_centered_double_01"; }
                else if ((column + index) % 2 == 0)
                { wall = "wall_window_centered_large_01"; opening = "window_centered_large_01"; }
                else
                { wall = "wall_window_centered_small_01"; opening = "window_centered_small_01"; }
                Vector3 at = new Vector3(frontX, .04f + floor * 3f, startZ) + facingRoad * new Vector3(along, 0f, 0f);
                AddPart(groups, modules[wall], at, facingRoad);
                AddPart(groups, modules[opening], at, facingRoad);
                if (floor < floors - 1)
                    AddPart(groups, modules["cornice_standard_standard_01"], at + Vector3.up * 2.94f, facingRoad);
            }
            Vector3 crown = new Vector3(frontX, .04f + height, startZ) + facingRoad * new Vector3(along, 0f, 0f);
            AddPart(groups, modules["crown_standard_standard_01"], crown, facingRoad);
        }
        var details = new List<Renderer>();
        int part = 0;
        foreach (var pair in groups)
        {
            var combined = new Mesh { name = "Phase4 House " + (index + 1) + " material " + part, indexFormat = IndexFormat.UInt32 };
            combined.CombineMeshes(pair.Value.ToArray(), true, true, false);
            combined.RecalculateBounds();
            AssetDatabase.CreateAsset(combined, $"{OutputFolder}/House{index + 1}_material{part:D2}.asset");
            var child = new GameObject("Facade material " + part++);
            child.transform.SetParent(house.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = combined;
            var renderer = child.AddComponent<MeshRenderer>(); renderer.sharedMaterial = pair.Key;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            details.Add(renderer);
        }
        if (details.Count == 0) throw new InvalidOperationException("No combined facade geometry produced for house " + (index + 1));
        if (details.Count > 0)
        {
            var lod = house.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.015f, details.ToArray()) });
            lod.RecalculateBounds();
        }
        Debug.Log($"PHASE4 BAKE HOUSE: centerZ={centerZ}; floors={floors}; materialGroups={part}; original collider remains unchanged");
    }

    private static void AddPart(Dictionary<Material, List<CombineInstance>> groups, Transform node, Vector3 at, Quaternion rotation)
    {
        Matrix4x4 place = Matrix4x4.TRS(at, rotation, Vector3.one);
        foreach (var filter in node.GetComponentsInChildren<MeshFilter>(true))
        {
            var renderer = filter.GetComponent<Renderer>();
            if (filter.sharedMesh == null || renderer == null) continue;
            var mesh = filter.sharedMesh;
            if (!mesh.isReadable) throw new InvalidOperationException("Imported module mesh is not readable for editor bake: " + node.name);
            var mats = renderer.sharedMaterials;
            for (int sub = 0; sub < mesh.subMeshCount && sub < mats.Length; sub++)
            {
                var mat = mats[sub]; if (mat == null) continue;
                if (!groups.TryGetValue(mat, out var list)) groups.Add(mat, list = new List<CombineInstance>());
                list.Add(new CombineInstance { mesh = mesh, subMeshIndex = sub,
                    transform = place * node.worldToLocalMatrix * filter.transform.localToWorldMatrix });
            }
        }
    }
}
#endif
