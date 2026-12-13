using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class NeonParkedVehicleLodBake
{
    static readonly string[] vehicles = { "bmw", "bugatti_chiron", "bmw_m4_g82", "bmw_m5_f90", "bmw_m8_f92", "c63_coupe",
        "audi_r8_v10_gt", "porsche_911_gt2_rs", "porsche_911_gt3_rs_992", "porsche_911_turbo_s",
        "nissan_gtr_r35_nismo", "nissan_skyline_rb26", "mercedes_amg_gt63s",
        "lamborghini_svj", "ferrari_laferrari", "toyota_supra_a80" };

    [MenuItem("Neon District/Build/Parked vehicle detail meshes")]
    public static void Run()
    {
        string temp = "Assets/NeonParkedBake_" + Guid.NewGuid().ToString("N");
        AssetDatabase.CreateFolder("Assets", Path.GetFileName(temp));
        string stage = "Library/AreaFpsBake";
        Directory.CreateDirectory(stage);
        try
        {
            var paths = new List<string>();
            var names = new List<string>();
            foreach (var id in vehicles)
            {
                var prefab = Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(id));
                if (!prefab) continue;
                var candidates = new Dictionary<string, Mesh>();
                foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    Mesh source = filter.sharedMesh;
                    if (!source || !source.isReadable || source.vertexCount < 800 || source.blendShapeCount != 0 || source.subMeshCount == 0) continue;
                    int triangles = 0;
                    for (int s = 0; s < source.subMeshCount; s++)
                    {
                        if(source.GetTopology(s) != MeshTopology.Triangles){triangles=0;break;}
                        triangles += (int)source.GetIndexCount(s) / 3;
                    }
                    if (triangles < 1400) continue;
                    var key = NeonParkedVehicleDetail.Key(source);
                    if (candidates.TryGetValue(key, out var previous) && previous != source) candidates[key] = null;
                    else candidates[key] = source;
                }
                string path = temp + "/" + id + ".asset";
                int count = 0;
                foreach (var pair in candidates)
                {
                    if (!pair.Value) continue;
                    var work = UnityEngine.Object.Instantiate(pair.Value);
                    try
                    {
                        if(work.lodCount<3) MeshLodUtility.GenerateMeshLods(work,3);
                        if(work.lodCount<2)continue;
                        int lod=Math.Min(2,work.lodCount-1);
                        long full=0,low=0;
                        for(int s=0;s<work.subMeshCount;s++){full+=work.GetLod(s,0).indexCount;low+=work.GetLod(s,lod).indexCount;}
                        if(low==0||low>full*.75)continue;
                        var mesh = NeonShadowMeshPackingQa.ExtractGeometry(work,lod);
                        mesh.name=pair.Key;
                        // Unity gives the main object the .asset filename. Keep
                        // every geometry key on a named mesh subasset.
                        if(count++==0) AssetDatabase.CreateAsset(new Mesh(),path);
                        AssetDatabase.AddObjectToAsset(mesh,path);
                    }
                    finally { UnityEngine.Object.DestroyImmediate(work); }
                }
                if(count>0){paths.Add(path);names.Add(id);}
                Debug.Log("Parked LOD bake "+id+" meshes="+count);
            }
            if(paths.Count==0)throw new InvalidOperationException("No usable vehicle meshes");
            AssetDatabase.SaveAssets();
            var build=new AssetBundleBuild{assetBundleName=NeonParkedVehicleDetail.BundleName,assetNames=paths.ToArray(),addressableNames=names.ToArray()};
            if(!BuildPipeline.BuildAssetBundles(stage,new[]{build},BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.StrictMode,BuildTarget.StandaloneWindows64))
                throw new InvalidOperationException("Parked detail bundle build failed");
            string output="Assets/StreamingAssets/GarageDetail";
            Directory.CreateDirectory(output);
            File.Copy(Path.Combine(stage,build.assetBundleName),Path.Combine(output,build.assetBundleName),true);
            Debug.Log("PARKED LOD BANK COMPLETE: "+names.Count+" vehicle banks");
        }
        finally { AssetDatabase.DeleteAsset(temp); }
    }
}
