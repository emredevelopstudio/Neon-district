using System;
using System.Collections.Generic;
using System.Linq;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Build reduced index and vertex buffers offline. Traffic keeps its original material slots.
public static class CityTrafficDistanceMeshBake
{
    [MenuItem("Neon District/Graphics/Bake distant civilian meshes")]
    public static void Run()
    {
        foreach (string id in CityTrafficVehicleCatalog.Ids)
        {
            var spec = CityTrafficVehicleCatalog.Get(id);
            if (!spec || !spec.Prefab) throw new InvalidOperationException("Missing civilian prefab " + id);
            var entries = new List<NeonVehicleMeshLodBank.Entry>();
            var seen = new HashSet<Mesh>();
            foreach (var filter in spec.Prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var source = filter.sharedMesh;
                if (!source || !source.isReadable || source.blendShapeCount > 0 || !seen.Add(source)) continue;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!renderer || renderer.sharedMaterials.Any(m => !m || m.renderQueue >= 2450)) continue;
                long triangles = 0;
                for (int sub = 0; sub < source.subMeshCount; sub++) triangles += source.GetIndexCount(sub) / 3;
                if (triangles < 300) continue;
                var reduced = Reduce(source);
                if (!reduced) continue;
                long farTriangles = 0;
                for (int sub = 0; sub < reduced.subMeshCount; sub++) farTriangles += reduced.GetIndexCount(sub) / 3;
                if (farTriangles >= triangles || entries.Any(e => e.sourceName == source.name &&
                    e.vertexCount == source.vertexCount && e.subMeshes == source.subMeshCount && e.originalTriangles == triangles))
                { Object.DestroyImmediate(reduced); continue; }
                entries.Add(new NeonVehicleMeshLodBank.Entry { sourceName = source.name, vertexCount = source.vertexCount,
                    subMeshes = source.subMeshCount, originalTriangles = triangles, shadowTriangles = farTriangles, lod = reduced });
            }
            if (entries.Count == 0) throw new InvalidOperationException("No reduced geometry for " + id);
            Publish(id, entries);
            Debug.Log($"TRAFFIC DISTANCE BAKE {id}: {entries.Count} meshes, {entries.Sum(e => e.originalTriangles)} -> {entries.Sum(e => e.shadowTriangles)} triangles");
        }
    }

    static Mesh Reduce(Mesh source)
    {
        var generated = Object.Instantiate(source);
        var singleLevel = Object.Instantiate(source);
        try
        {
            MeshLodUtility.GenerateMeshLods(generated, 4);
            if (generated.lodCount <= 1) return null;
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                var levels = new List<MeshLodRange>();
                generated.GetLods(levels, sub);
                if (levels.Count == 0) return null;
                var indices = generated.GetIndices(sub, levels.Count - 1, true);
                if (indices.Length < 3) return null;
                singleLevel.SetIndices(indices, MeshTopology.Triangles, sub, false);
            }
            var compact = NeonF82GeometryCache.Compact(singleLevel);
            if (compact)
            {
                compact.name = source.name;
                compact.bounds = source.bounds;
                compact.OptimizeIndexBuffers();
                compact.OptimizeReorderVertexBuffer();
                compact.UploadMeshData(true);
            }
            return compact;
        }
        finally { Object.DestroyImmediate(generated); Object.DestroyImmediate(singleLevel); }
    }

    static void Publish(string id, List<NeonVehicleMeshLodBank.Entry> entries)
    {
        string path = "Assets/Resources/TrafficVehicles/" + id + "_distance.asset";
        var bank = AssetDatabase.LoadAssetAtPath<NeonVehicleMeshLodBank>(path);
        if (!bank)
        {
            bank = ScriptableObject.CreateInstance<NeonVehicleMeshLodBank>();
            AssetDatabase.CreateAsset(bank, path);
        }
        var previous = bank.entries;
        bank.sourceResource = id;
        bank.unityVersion = Application.unityVersion;
        foreach (var entry in entries) AssetDatabase.AddObjectToAsset(entry.lod, bank);
        bank.entries = entries.ToArray();
        EditorUtility.SetDirty(bank);
        foreach (var entry in previous)
            if (entry.lod && AssetDatabase.GetAssetPath(entry.lod) == path) Object.DestroyImmediate(entry.lod, true);
        AssetDatabase.SaveAssets();
    }
}
