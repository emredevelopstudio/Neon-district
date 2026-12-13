#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class NeonNativeVehicleLodBake
{
    const string Output = "Assets/Resources/NeonF82NativeMeshLods.asset";
    [MenuItem("Neon District/Tests/Bake native F82 shadow LOD candidate")]
    public static void Run()
    {
        if (File.Exists(Output)) throw new InvalidOperationException("Existing diagnostic LOD bank retained; inspect it before rebaking");
        string resource = VillaVehicleSelection.ResourcePath("bmw_m4_f82");
        var prefab = Resources.Load<GameObject>(resource);
        if (prefab == null) throw new InvalidOperationException("F82 original prefab unavailable");
        string sourcePath = AssetDatabase.GetAssetPath(prefab);
        if (!File.Exists(sourcePath)) throw new InvalidOperationException("Resolved F82 source unavailable: " + sourcePath);
        var bank = ScriptableObject.CreateInstance<NeonVehicleMeshLodBank>();
        bank.unityVersion = Application.unityVersion; bank.sourceResource = resource;
        bank.sourceSha = Hash(File.ReadAllBytes(sourcePath));
        var entries = new List<NeonVehicleMeshLodBank.Entry>();
        var seen = new HashSet<Mesh>();
        // Publish only after all meshes pass validation; a failed bake must not
        // leave an empty Resources asset blocking a corrected retry.
        foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            var source = filter.sharedMesh; var renderer = filter.GetComponent<MeshRenderer>();
            if (source == null || !seen.Add(source) || !source.isReadable || source.vertexCount < 800 ||
                source.blendShapeCount > 0 || source.subMeshCount != 1 || renderer == null || source.name.IndexOf("needle", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            bool opaque = true;
            foreach (var material in renderer.sharedMaterials)
                opaque &= material != null && material.renderQueue < 2450 && !material.IsKeywordEnabled("_ALPHATEST_ON") &&
                    !material.IsKeywordEnabled("_ALPHATEST") && !material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT");
            if (!opaque) continue;
            if(source.lodCount>1)throw new InvalidOperationException("F82 source already contains native LODs; inspect its cache path before generating another bank: "+source.name);
            var mesh = NeonF82GeometryCache.Compact(source);
            if (mesh == null) continue;
            mesh.name = source.name; mesh.OptimizeIndexBuffers(); mesh.OptimizeReorderVertexBuffer();
            string vertexHash = VertexHash(mesh);
            var baseIndices = new int[mesh.subMeshCount][];
            for (int sub = 0; sub < baseIndices.Length; sub++) baseIndices[sub] = mesh.GetIndices(sub, false);
            MeshLodUtility.GenerateMeshLods(mesh, 2);
            if (mesh.lodCount < 2) { UnityEngine.Object.DestroyImmediate(mesh); continue; }
            if (VertexHash(mesh) != vertexHash) throw new InvalidOperationException("Native LOD generator changed original vertex streams: " + source.name);
            long originalTriangles = 0, shadowTriangles = 0;
            using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
            {
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    var lods = new List<MeshLodRange>(); mesh.GetLods(lods, sub);
                    if (lods.Count < 2 || lods[0].indexCount != baseIndices[sub].Length)
                        throw new InvalidOperationException("Native LOD0 index count changed: " + source.name);
                    int offset = checked(mesh.GetSubMesh(sub).indexStart + (int)lods[0].indexStart);
                    var generatedBase = new int[baseIndices[sub].Length];
                    if (mesh.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32)
                    {
                        var indices = data[0].GetIndexData<uint>();
                        for (int i = 0; i < generatedBase.Length; i++) generatedBase[i] = checked((int)indices[offset + i]);
                    }
                    else
                    {
                        var indices = data[0].GetIndexData<ushort>();
                        for (int i = 0; i < generatedBase.Length; i++) generatedBase[i] = indices[offset + i];
                    }
                    // Unity can reorder triangles for its index cache. Compare
                    // the exact oriented triangle multiset, retaining duplicate
                    // counts and winding, rather than requiring draw order.
                    if (!baseIndices[sub].SequenceEqual(generatedBase))
                    {
                        if (!SameOrientedTriangles(baseIndices[sub], generatedBase))
                            throw new InvalidOperationException("Native LOD0 surface or winding changed: " + source.name);
                        Debug.Log("NATIVE F82 LOD0 reordered only; exact oriented triangles retained: " + source.name);
                    }
                    originalTriangles += lods[0].indexCount / 3; shadowTriangles += lods[1].indexCount / 3;
                }
            }
            entries.Add(new NeonVehicleMeshLodBank.Entry { sourceName = source.name, vertexHash = vertexHash,
                vertexCount = mesh.vertexCount, subMeshes = mesh.subMeshCount,
                originalTriangles = originalTriangles, shadowTriangles = shadowTriangles, lod = mesh });
            Debug.Log($"NATIVE F82 LOD BAKE mesh={source.name}; unchangedVertices={mesh.vertexCount}; LOD0={originalTriangles}; shadowLOD1={shadowTriangles}; vertexHash={vertexHash}");
        }
        if (entries.Count == 0) throw new InvalidOperationException("No native LOD meshes generated");
        bank.entries = entries.ToArray();
        AssetDatabase.CreateAsset(bank, Output);
        foreach(var entry in entries)AssetDatabase.AddObjectToAsset(entry.lod,bank);
        EditorUtility.SetDirty(bank); AssetDatabase.SaveAssets();
        Directory.CreateDirectory("Projektmaterial/Grafik2");
        File.WriteAllText("Projektmaterial/Grafik2/Native-F82-Lod-Bank.json", JsonUtility.ToJson(bank, true));
        Debug.Log($"NATIVE F82 LOD BANK PASS meshes={entries.Count}; originalTriangles={entries.Sum(e=>e.originalTriangles)}; shadowTriangles={entries.Sum(e=>e.shadowTriangles)}; original glTF and visible runtime meshes unchanged; opt-in diagnostic only");
    }
    static bool SameOrientedTriangles(int[] original, int[] generated)
    {
        if (original.Length != generated.Length || original.Length % 3 != 0) return false;
        var first = CanonicalTriangles(original); var second = CanonicalTriangles(generated);
        Array.Sort(first); Array.Sort(second);
        for (int i = 0; i < first.Length; i++) if (first[i] != second[i]) return false;
        return true;
    }
    static (int, int, int)[] CanonicalTriangles(int[] indices)
    {
        var result = new (int, int, int)[indices.Length / 3];
        for (int i = 0; i < result.Length; i++)
        {
            int a = indices[i * 3], b = indices[i * 3 + 1], c = indices[i * 3 + 2];
            result[i] = a <= b && a <= c ? (a, b, c) : b <= c ? (b, c, a) : (c, a, b);
        }
        return result;
    }
    static string Hash(byte[] bytes) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    static string VertexHash(Mesh mesh)
    {
        using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
        using (var sha = SHA256.Create())
        {
            for (int stream = 0; stream < data[0].vertexBufferCount; stream++)
            {
                byte[] bytes = data[0].GetVertexData<byte>(stream).ToArray();
                sha.TransformBlock(bytes, 0, bytes.Length, bytes, 0);
            }
            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
        }
    }
}
#endif
