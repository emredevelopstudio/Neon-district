#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonLandscapeValidation
{
    static bool bake;
    public static void BakeAndBuild()
    {
        try
        {
            AssetDatabase.Refresh();NeonLandscapeAssets.Prepare();
            var meadow=AssetDatabase.LoadAssetAtPath<Material>(NeonLandscapeAssets.Root+"Meadow.mat");
            meadow.SetColor("_BaseColor",new Color(.52f,.68f,.46f));meadow.SetFloat("_DryAmount",.35f);EditorUtility.SetDirty(meadow);
            bake=true;Check();bake=false;AssetDatabase.SaveAssets();
            NeonRoadSurfaceAssets.RefreshIdenticalTerrainManifest();
            BuildWindows();
        }
        catch(Exception error){Debug.LogError(error);EditorApplication.Exit(1);}
    }
    [Serializable] public class Report
    {
        public bool passed; public int chunks,gradedVertices,roadSamples,terrainVertices,verges;
        public float maxTerrainAboveRoad,maxSeamDifference;public double seconds;public string failure;
    }
    public static void Run()
    {try{Check();EditorApplication.Exit(0);}catch(Exception e){Debug.LogError(e);EditorApplication.Exit(1);}}
    public static void Check()
    {
        Directory.CreateDirectory(NeonLandscapeQa.Folder);
        var report=new Report();var clock=System.Diagnostics.Stopwatch.StartNew();
        try
        {
            EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
            NeonLandscapeAssets.Validate();NeonRoadSurfaceAssets.ValidateMaterial();
            var streamer=UnityEngine.Object.FindAnyObjectByType<NeonWorldStreamer>();
            var edges=new Dictionary<Vector2Int,float>();
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)
            {
                var root=new GameObject("Landscape world audit");
                root.transform.SetParent(streamer.transform,false);
                try
                {
                    OpenWorldLandscape.Generate(root.transform,x,z,streamer.groundMaterial,streamer.treeBarkMaterial,streamer.treeFoliageMaterial,streamer.buildingMaterial,streamer.windowMaterial);
                    NeonOpenWorldRoads.BuildChunk(root.transform,x,z,NeonRoadSurface.Shared,streamer.markingMaterial);
                    NeonPhase5A3ResidentialRoads.BuildChunk(root.transform,x,z,NeonRoadSurface.Shared,streamer.cityConcreteMaterial,streamer.markingMaterial);
                    if(x==NeonPhase5AIntegration.ChunkX&&z==NeonPhase5AIntegration.ChunkZ)NeonPhase5ARoadMeshes.Build(NeonPhase5AIntegration.PilotNetwork,root.transform,NeonRoadSurface.Shared,streamer.cityConcreteMaterial,streamer.markingMaterial,true);
                    if(OpenWorldLandscape.IsCityChunk(x,z))NeonCityBuildings.Build(root.transform,x,z,streamer.buildingMaterial,streamer.cityConcreteMaterial,streamer.windowMaterial,streamer.cityDarkMaterial,streamer.cityAccentMaterial);
                    var old=new Dictionary<Mesh,string>();
                    foreach(var f in root.GetComponentsInChildren<MeshFilter>())if(NeonLandscapeSurface.IsRoad(f.name))old[f.sharedMesh]=EditorJsonUtility.ToJson(f.sharedMesh);
                    NeonLandscapeSurface.Build(root.transform,x,z);NeonRoadGrounding.Build(root.transform);
                    foreach(var pair in old)if(pair.Value!=EditorJsonUtility.ToJson(pair.Key))throw new Exception("Driving mesh changed");
                    var surface=root.GetComponent<NeonLandscapeTerrain>();if(surface!=null)report.gradedVertices+=surface.GradedVertices;
                    foreach(var f in root.GetComponentsInChildren<MeshFilter>())
                    {
                        if(f.name=="Constructed verge")report.verges++;
                        if(f.name=="Ground")report.terrainVertices+=f.sharedMesh.vertexCount;
                        if(!NeonLandscapeSurface.IsRoad(f.name))continue;
                        var collider=f.GetComponent<MeshCollider>();if(collider==null||collider.sharedMesh!=f.sharedMesh)throw new Exception("Road collision mismatch "+f.name);
                        var v=f.sharedMesh.vertices;var tri=f.sharedMesh.triangles;
                        for(int i=0;i<tri.Length;i+=3)
                        {
                            var a=f.transform.TransformPoint(v[tri[i]]);var b=f.transform.TransformPoint(v[tri[i+1]]);var c=f.transform.TransformPoint(v[tri[i+2]]);
                            if(Mathf.Abs(Vector3.Cross(b-a,c-a).y)<.0001f)continue;
                            for(int sample=0;sample<4;sample++)
                            {
                                Vector3 p=sample==0?(a+b+c)/3:sample==1?Vector3.Lerp(a,b,.5f):sample==2?Vector3.Lerp(b,c,.5f):Vector3.Lerp(c,a,.5f);
                                float delta=OpenWorldLandscape.GroundSurfaceHeight(p.x,p.z)-p.y;
                                report.maxTerrainAboveRoad=Mathf.Max(report.maxTerrainAboveRoad,delta);report.roadSamples++;
                                if(delta>.015f)throw new Exception($"Terrain penetrates {f.name} at {p}: {delta} m");
                            }
                        }
                    }
                    for(int i=0;i<=1000;i+=4)foreach(var point in new[]{new Vector2Int(-5000+x*1000,-5000+z*1000+i),new Vector2Int(-4000+x*1000,-5000+z*1000+i),new Vector2Int(-5000+x*1000+i,-5000+z*1000),new Vector2Int(-5000+x*1000+i,-4000+z*1000)})
                    {
                        // Query this chunk directly just inside the seam so either ownership is checked.
                        float qx=Mathf.Clamp(point.x,-5000+x*1000+.001f,-4000+x*1000-.001f),qz=Mathf.Clamp(point.y,-5000+z*1000+.001f,-4000+z*1000-.001f);
                        float h=OpenWorldLandscape.GroundSurfaceHeight(qx,qz);
                        if(edges.TryGetValue(point,out float other))report.maxSeamDifference=Mathf.Max(report.maxSeamDifference,Mathf.Abs(h-other));else edges[point]=h;
                    }
                    report.chunks++;
                    if(bake)BakeTile(root.transform,x,z);
                    Debug.Log($"LANDSCAPE AUDIT chunk={x},{z} graded={surface?.GradedVertices??0}");
                }
                finally{UnityEngine.Object.DestroyImmediate(root);}
            }
            if(report.maxSeamDifference>.02f)throw new Exception("Chunk terrain seam exceeds 2 cm: "+report.maxSeamDifference);
            report.passed=true;
        }
        catch(Exception e){report.failure=e.ToString();throw;}
        finally{report.seconds=clock.Elapsed.TotalSeconds;File.WriteAllText(NeonLandscapeQa.Folder+"/Weltpruefung.json",JsonUtility.ToJson(report,true));Debug.Log("LANDSCAPE WORLD "+JsonUtility.ToJson(report));}
    }
    static void BakeTile(Transform root,int x,int z)
    {
        const string folder="Assets/Resources/NeonLandscapeCache";Directory.CreateDirectory(folder);
        string path=$"{folder}/Chunk{x}_{z}.asset";
        var tile=AssetDatabase.LoadAssetAtPath<NeonLandscapeTile>(path);
        if(tile==null){tile=ScriptableObject.CreateInstance<NeonLandscapeTile>();AssetDatabase.CreateAsset(tile,path);}
        tile.version=NeonLandscapeTile.Format;tile.x=x;tile.z=z;
        tile.roadSignature=NeonLandscapeTile.Signature(root);
        var surface=root.GetComponent<NeonLandscapeTerrain>();
        if(surface!=null)
        {
            surface.Export(tile);
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>())if(filter.name=="Ground")tile.terrain=Store(filter.sharedMesh,"Graded terrain");
        }
        var meshes=new List<Mesh>();var paths=new List<string>();var paving=new List<bool>();
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>())if(filter.name=="Constructed verge")
        {
            meshes.Add(Store(filter.sharedMesh,"Verge "+meshes.Count));
            paths.Add(AnimationUtility.CalculateTransformPath(filter.transform.parent,root));
            paving.Add(filter.GetComponent<Renderer>().sharedMaterial==NeonLandscapeSurface.Paving);
        }
        tile.edges=meshes.ToArray();tile.edgeOwners=paths.ToArray();tile.paving=paving.ToArray();EditorUtility.SetDirty(tile);
        Mesh Store(Mesh source,string name)
        {
            Mesh target=null;foreach(var obj in AssetDatabase.LoadAllAssetsAtPath(path))if(obj is Mesh m&&m.name==name)target=m;
            if(target==null){target=UnityEngine.Object.Instantiate(source);target.name=name;AssetDatabase.AddObjectToAsset(target,tile);}
            else{EditorUtility.CopySerialized(source,target);target.name=name;EditorUtility.SetDirty(target);}
            return target;
        }
    }
    public static void BuildWindows()
    {
        try
        {
            NeonLandscapeAssets.Validate();NeonRoadSurfaceAssets.ValidateMaterial();
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},locationPathName="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
            File.WriteAllText(NeonLandscapeQa.Folder+"/Windows-Build.txt",$"Result={report.summary.result}\nErrors={report.summary.totalErrors}\nWarnings={report.summary.totalWarnings}\nSeconds={report.summary.totalTime.TotalSeconds}\nUnity={Application.unityVersion}\n");
            if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Build failed");
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogError(e);EditorApplication.Exit(1);}
    }
}
#endif
