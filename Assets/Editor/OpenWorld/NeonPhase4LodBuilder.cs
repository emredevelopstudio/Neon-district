#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Experimental offline LOD candidate. The original Phase4Baked prefab is
/// never modified or replaced, and runtime does not use this candidate unless
/// a separate, explicit evaluation selects it. Visual and performance approval
/// are required before adopting it.
/// </summary>
public static class NeonPhase4LodBuilder
{
    private const string SourcePath = "Assets/Resources/Phase4Baked/ShowcaseBuildings.prefab";
    private const string Output = "Assets/Resources/Phase4BakedLod";

    [MenuItem("Neon District/City Phase 4/Create experimental LOD candidate")]
    public static void Run()
    {
        if (AssetDatabase.IsValidFolder(Output))
            throw new InvalidOperationException("Candidate output already exists; refusing to overwrite: " + Output);
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);
        var glass = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvWindow.mat");
        var trim = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvWindowFrame.mat");
        if (source == null || glass == null || trim == null)
            throw new InvalidOperationException("Original prefab or shared proxy materials are missing.");
        var root = UnityEngine.Object.Instantiate(source);
        root.name = "Phase 4 experimental LOD candidate";
        try
        {
            // Validate everything before creating the output folder.
            for (int i = 1; i <= 3; i++)
            {
                var house = root.transform.Find("Modular house " + i);
                if (house == null || house.GetComponent<LODGroup>() == null)
                    throw new InvalidOperationException("Expected original house or LOD group not found: " + i);
                if (FindPlaster(house) == null)
                    throw new InvalidOperationException("Original imported plaster material missing: " + i);
            }
            AssetDatabase.CreateFolder("Assets/Resources", "Phase4BakedLod");
            int[] floors = { 3, 4, 3 };
            float[] centers = { 21f, 41f, 61f };
            for (int i = 0; i < 3; i++)
                BuildHouse(root.transform.Find("Modular house " + (i + 1)), i + 1, floors[i], centers[i], glass, trim);
            string prefabPath = Output + "/ShowcaseBuildingsLOD.prefab";
            if (PrefabUtility.SaveAsPrefabAsset(root, prefabPath) == null)
                throw new IOException("Failed to save candidate prefab: " + prefabPath);
            AssetDatabase.SaveAssets();
            Debug.Log("PHASE4 LOD CANDIDATE: saved separate prefab; original and runtime selection untouched; thresholds require screenshot/FPS validation: " + prefabPath);
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    private static Material FindPlaster(Transform house)
    {
        foreach (var renderer in house.GetComponentsInChildren<Renderer>(true))
            foreach (var material in renderer.sharedMaterials)
                if (material != null && material.name.IndexOf("plaster", StringComparison.OrdinalIgnoreCase) >= 0)
                    return material;
        return null;
    }

    private static void BuildHouse(Transform house, int number, int floors, float centerZ, Material glass, Material trim)
    {
        var group = house.GetComponent<LODGroup>();
        var oldLevels = group.GetLODs();
        if (oldLevels.Length != 1 || oldLevels[0].renderers.Length == 0)
            throw new InvalidOperationException("Unexpected original LOD structure for house " + number);
        var plaster = FindPlaster(house);
        var midFace = new Surface(); var midGlass = new Surface(); var midFrames = new Surface();
        var farFace = new Surface(); var farGlass = new Surface();
        float z0 = centerZ - 7.5f, height = floors * 3f;
        // Keep the module plane in front of the unchanged always-visible shell.
        midFace.Quad(10.64f, .04f, height + .04f, z0, z0 + 15f, 5f, floors);
        farFace.Quad(10.64f, .04f, height + .04f, z0, z0 + 15f, 5f, floors);
        for (int row = 0; row < floors; row++) for (int col = 0; col < 5; col++)
        {
            float z = z0 + 1.5f + col * 3f;
            bool door = row == 0 && col == 2;
            float lower = .08f + row * 3f + (door ? 0f : .58f);
            float upper = .08f + row * 3f + (door ? 2.7f : 2.45f);
            float half = door ? .63f : ((col + row + number) % 3 == 0 ? .9f : .52f);
            midGlass.Quad(10.57f, lower, upper, z - half, z + half, 1f, 1f);
            farGlass.Quad(10.57f, lower, upper, z - half, z + half, 1f, 1f);
            const float edge = .09f;
            midFrames.Quad(10.54f, lower - edge, lower, z - half - edge, z + half + edge, 1f, 1f);
            midFrames.Quad(10.54f, upper, upper + edge, z - half - edge, z + half + edge, 1f, 1f);
            midFrames.Quad(10.54f, lower, upper, z - half - edge, z - half, 1f, 1f);
            midFrames.Quad(10.54f, lower, upper, z + half, z + half + edge, 1f, 1f);
        }
        for (int row = 1; row <= floors; row++)
            midFrames.Quad(10.54f, row * 3f - .08f, row * 3f + .08f, z0, z0 + 15f, 5f, 1f);

        var level1 = new List<Renderer>();
        var level2 = new List<Renderer>();
        Add(level1, house, number, "MidFace", midFace, plaster);
        Add(level1, house, number, "MidGlass", midGlass, glass);
        Add(level1, house, number, "MidFrames", midFrames, trim);
        Add(level2, house, number, "FarFace", farFace, plaster);
        Add(level2, house, number, "FarGlass", farGlass, glass);
        // Screen-relative thresholds are experimental, not hardware-calibrated.
        // The original shell stays enabled, and renderers at each LOD are disjoint.
        group.SetLODs(new[] { new LOD(.08f, oldLevels[0].renderers), new LOD(.025f, level1.ToArray()), new LOD(.006f, level2.ToArray()) });
        group.RecalculateBounds();
        Debug.Log($"PHASE4 LOD HOUSE {number}: original details={Triangles(oldLevels[0].renderers)} triangles, mid={Triangles(level1)} triangles, far={Triangles(level2)} triangles; shell excluded; thresholds .08/.025/.006 are unvalidated");
    }

    private static int Triangles(IEnumerable<Renderer> renderers)
    {
        int total = 0;
        foreach (var renderer in renderers)
        {
            var filter = renderer == null ? null : renderer.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null)
                for (int i = 0; i < filter.sharedMesh.subMeshCount; i++) total += (int)filter.sharedMesh.GetIndexCount(i) / 3;
        }
        return total;
    }

    private static void Add(List<Renderer> list, Transform parent, int house, string label, Surface surface, Material material)
    {
        Mesh mesh = surface.Build($"LOD {house} {label}");
        AssetDatabase.CreateAsset(mesh, $"{Output}/House{house}_{label}.asset");
        var go = new GameObject("Candidate " + label);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        list.Add(renderer);
    }

    private sealed class Surface
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<int> indices = new List<int>();
        public void Quad(float x, float y0, float y1, float z0, float z1, float u, float v)
        {
            int n = vertices.Count;
            vertices.Add(new Vector3(x, y0, z0)); vertices.Add(new Vector3(x, y1, z0));
            vertices.Add(new Vector3(x, y1, z1)); vertices.Add(new Vector3(x, y0, z1));
            uv.Add(Vector2.zero); uv.Add(new Vector2(0f,v)); uv.Add(new Vector2(u,v)); uv.Add(new Vector2(u,0f));
            indices.Add(n); indices.Add(n+2); indices.Add(n+1); indices.Add(n); indices.Add(n+3); indices.Add(n+2);
        }
        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
#endif
