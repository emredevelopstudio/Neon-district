using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Builds the chase-camera level of the F82 wheels with Unity's own mesh LOD generator
// (the decimator keeps original vertices, so spokes, UVs and side-wall print stay on
// authored positions) and packs those meshes into one small asset bundle.
// Batch mode: -executeMethod NeonWheelLodBuild.Run
public static class NeonWheelLodBuild
{
    public const string Folder = "Assets/NeonDistrictPrototype/WheelLods";
    public const string BundleName = "f82-wheel-lods";
    public const string StreamingFolder = "Assets/StreamingAssets/NeonVehicleLods";
    const float Target = .20f;

    public static string Key(Mesh mesh, long indices)
    {
        string name = mesh.name;
        int cut = name.IndexOf(" Instance", StringComparison.Ordinal); if (cut > 0) name = name.Substring(0, cut);
        cut = name.IndexOf("(Clone)", StringComparison.Ordinal); if (cut > 0) name = name.Substring(0, cut);
        var b = mesh.bounds;
        return name.Trim() + "_" + mesh.vertexCount + "_" + indices + "_" +
            Mathf.RoundToInt(b.center.x * 1000) + "_" + Mathf.RoundToInt(b.center.y * 1000) + "_" + Mathf.RoundToInt(b.center.z * 1000);
    }

    public static void Run()
    {
        try
        {
            var model = Resources.Load<GameObject>("F82GraphicsPhase2/f82_lod0");
            if (model == null) throw new InvalidOperationException("F82 phase 2 model missing");
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            var paths = new List<string>();
            var seen = new HashSet<Mesh>();
            long before = 0, after = 0;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                bool wheel = false;
                for (var t = filter.transform; t != null; t = t.parent)
                    if (t.name.StartsWith("F82_Vorsteiner_Wheel_", StringComparison.Ordinal)) { wheel = true; break; }
                var source = filter.sharedMesh;
                if (!wheel || source == null || !seen.Add(source)) continue;
                long total = 0;
                for (int sub = 0; sub < source.subMeshCount; sub++) total += (long)source.GetIndexCount(sub);
                if (total < 1500 * 3) continue;
                var work = UnityEngine.Object.Instantiate(source);
                work.name = source.name;
                MeshLodUtility.GenerateMeshLods(work, 8);
                int levels = work.lodCount;
                int chosen = -1; float chosenRatio = 1;
                for (int level = 1; level < levels; level++)
                {
                    long count = 0;
                    for (int sub = 0; sub < work.subMeshCount; sub++) count += work.GetLod(sub, level).indexCount;
                    float ratio = count / (float)total;
                    if (count >= 300 && (chosen < 0 || Mathf.Abs(ratio - Target) < Mathf.Abs(chosenRatio - Target))) { chosen = level; chosenRatio = ratio; }
                }
                if (chosen < 0 || chosenRatio > .6f)
                {
                    Debug.Log("WHEEL LOD SKIP " + source.name + " triangles=" + total / 3 + " levels=" + levels);
                    UnityEngine.Object.DestroyImmediate(work);
                    continue;
                }
                var coarse = Rebuild(work, chosen);
                coarse.name = Key(source, total);
                string path = Folder + "/" + coarse.name.Replace('.', '-').Replace(' ', '-') + ".asset";
                AssetDatabase.CreateAsset(coarse, path);
                paths.Add(path);
                long kept = 0;
                for (int sub = 0; sub < coarse.subMeshCount; sub++) kept += (long)coarse.GetIndexCount(sub);
                before += total / 3; after += kept / 3;
                Debug.Log("WHEEL LOD " + coarse.name + " triangles " + total / 3 + " -> " + kept / 3 + " (" + (chosenRatio * 100).ToString("F1", CultureInfo.InvariantCulture) + " %, level " + chosen + " of " + levels + ") owner=" + filter.transform.parent.name);
                UnityEngine.Object.DestroyImmediate(work);
            }
            if (paths.Count == 0) throw new InvalidOperationException("No wheel mesh could be reduced");
            AssetDatabase.SaveAssets();
            string output = "Temp/NeonWheelLods";
            Directory.CreateDirectory(output);
            var manifest = BuildPipeline.BuildAssetBundles(output, new[] { new AssetBundleBuild { assetBundleName = BundleName, assetNames = paths.ToArray() } },
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64);
            if (manifest == null || !File.Exists(output + "/" + BundleName)) throw new InvalidOperationException("Bundle build failed");
            Directory.CreateDirectory(StreamingFolder);
            File.Copy(output + "/" + BundleName, StreamingFolder + "/" + BundleName, true);
            AssetDatabase.Refresh();
            Debug.Log("WHEEL LOD BUILD PASS: meshes=" + paths.Count + " triangles " + before + " -> " + after + " bytes=" + new FileInfo(StreamingFolder + "/" + BundleName).Length);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError("WHEEL LOD BUILD FAILED: " + e);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    // A plain mesh with the vertex streams of the source and only the indices of one level.
    static Mesh Rebuild(Mesh work, int level)
    {
        var coarse = new Mesh { indexFormat = work.vertexCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        coarse.SetVertices(work.vertices);
        if (work.normals.Length == work.vertexCount) coarse.SetNormals(work.normals);
        if (work.tangents.Length == work.vertexCount) coarse.SetTangents(work.tangents);
        if (work.colors32.Length == work.vertexCount) coarse.SetColors(work.colors32);
        for (int channel = 0; channel < 4; channel++)
        {
            var attribute = VertexAttribute.TexCoord0 + channel;
            if (!work.HasVertexAttribute(attribute)) continue;
            if (work.GetVertexAttributeDimension(attribute) <= 2) { var uv = new List<Vector2>(); work.GetUVs(channel, uv); coarse.SetUVs(channel, uv); }
            else { var uv = new List<Vector4>(); work.GetUVs(channel, uv); coarse.SetUVs(channel, uv); }
        }
        int[] all;
        using (var data = Mesh.AcquireReadOnlyMeshData(work))
        {
            var mesh = data[0];
            if (mesh.indexFormat == IndexFormat.UInt16) { var raw = mesh.GetIndexData<ushort>(); all = new int[raw.Length]; for (int i = 0; i < all.Length; i++) all[i] = raw[i]; }
            else { var raw = mesh.GetIndexData<uint>(); all = new int[raw.Length]; for (int i = 0; i < all.Length; i++) all[i] = (int)raw[i]; }
        }
        coarse.subMeshCount = work.subMeshCount;
        for (int sub = 0; sub < work.subMeshCount; sub++)
        {
            var descriptor = work.GetSubMesh(sub);
            var first = work.GetLod(sub, 0);
            var range = work.GetLod(sub, level);
            // Level ranges are reported either in the whole index buffer or inside the sub-mesh.
            long start = first.indexStart == descriptor.indexStart ? range.indexStart : descriptor.indexStart + range.indexStart;
            if (start + range.indexCount > all.Length) throw new InvalidOperationException("Level range outside the index buffer of " + work.name);
            var indices = new int[range.indexCount];
            for (int i = 0; i < indices.Length; i++) indices[i] = all[start + i] + descriptor.baseVertex;
            coarse.SetTriangles(indices, sub, false);
        }
        coarse.bounds = work.bounds;
        return coarse;
    }
}
