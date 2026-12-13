#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Rebakes only the rolling mountain footprint, including its runtime height/collision cache.</summary>
public static class NeonMountainMeadowBake
{
    const string Cache="Assets/Resources/NeonLandscapeCache";
    const string Output="Projektmaterial/MeadowReference/MountainGeometryValidation.json";
    [Serializable] public sealed class Report
    {
        public bool passed;
        public int chunks,terrainVertices,terrainSamples,roadSamples,lockedRoadbedSamples,seamSamples,changedHeightSamples;
        public float maxTerrainAboveRoad=-1000000f,maxMountainRoadGap,maxHeightLookupError,maxSeamDifference,maxRoadbedChange,maxHillLowering;
        public double seconds;
        public string failure;
        public List<string> tiles=new List<string>();
    }
    sealed class Staged
    {
        public NeonLandscapeTile data;
        public Dictionary<Vector2Int,float> heights;
    }

    // Called by the main meadow build BEFORE RefreshIdenticalTerrainManifest.
    // Nothing is saved until all generated tiles, road clearances and old/new
    // neighbour seams pass. The road meshes are never edited by this routine.
    [MenuItem("Neon District/Landscape/Bake rolling mountain meadows")]
    public static void Bake()
    {
        if(Application.isPlaying)throw new InvalidOperationException("Mountain terrain must be baked outside Play mode.");
        var report=new Report();var watch=System.Diagnostics.Stopwatch.StartNew();
        var staged=new Dictionary<Vector2Int,Staged>();
        try
        {
            EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
            var streamer=UnityEngine.Object.FindAnyObjectByType<NeonWorldStreamer>();
            if(streamer==null||NeonLandscapeSurface.Ground==null)throw new InvalidOperationException("Missing world streamer or shared meadow.");
            ValidateProtectedRoadbeds(report);
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)
            {
                if(!OpenWorldLandscape.IsMeadowHillChunk(x,z))continue;
                var root=new GameObject("Mountain meadow cache audit");root.transform.SetParent(streamer.transform,false);
                try
                {
                    // Match the actual streamer's road-generation and grading order.
                    OpenWorldLandscape.Generate(root.transform,x,z,streamer.groundMaterial,streamer.treeBarkMaterial,streamer.treeFoliageMaterial,streamer.buildingMaterial,streamer.windowMaterial);
                    NeonOpenWorldRoads.BuildChunk(root.transform,x,z,NeonRoadSurface.Shared,streamer.markingMaterial);
                    NeonPhase5A3ResidentialRoads.BuildChunk(root.transform,x,z,NeonRoadSurface.Shared,streamer.cityConcreteMaterial,streamer.markingMaterial);
                    if(x==NeonPhase5AIntegration.ChunkX&&z==NeonPhase5AIntegration.ChunkZ)
                        NeonPhase5ARoadMeshes.Build(NeonPhase5AIntegration.PilotNetwork,root.transform,NeonRoadSurface.Shared,streamer.cityConcreteMaterial,streamer.markingMaterial,true);
                    if(OpenWorldLandscape.IsCityChunk(x,z))NeonCityBuildings.Build(root.transform,x,z,streamer.buildingMaterial,streamer.cityConcreteMaterial,streamer.windowMaterial,streamer.cityDarkMaterial,streamer.cityAccentMaterial);
                    string roads=NeonLandscapeTile.Signature(root.transform);
                    NeonLandscapeSurface.Build(root.transform,x,z);NeonRoadGrounding.Build(root.transform);
                    if(roads!=NeonLandscapeTile.Signature(root.transform))throw new InvalidOperationException($"Driving mesh changed while grading {x},{z}");
                    ValidateGeometry(root.transform,report);
                    var tile=Capture(root.transform,x,z,roads);
                    staged.Add(new Vector2Int(x,z),new Staged{data=tile,heights=HeightMap(tile)});
                    report.chunks++;report.tiles.Add($"Chunk{x}_{z}");
                    Debug.Log($"MOUNTAIN MEADOW staged {x},{z}: {tile.terrain.vertexCount} vertices");
                }
                finally{UnityEngine.Object.DestroyImmediate(root);}
            }
            ValidateSeams(staged,report);
            foreach(var tile in staged.Values)Save(tile.data);
            AssetDatabase.SaveAssets();report.passed=true;
        }
        catch(Exception e){report.failure=e.ToString();throw;}
        finally
        {
            foreach(var tile in staged.Values)
            {
                if(tile.data.terrain!=null)UnityEngine.Object.DestroyImmediate(tile.data.terrain);
                foreach(var mesh in tile.data.edges)UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(tile.data);
            }
            report.seconds=watch.Elapsed.TotalSeconds;Directory.CreateDirectory(Path.GetDirectoryName(Output));
            File.WriteAllText(Output,JsonUtility.ToJson(report,true));Debug.Log("MOUNTAIN MEADOW "+JsonUtility.ToJson(report));
        }
    }

    static void ValidateProtectedRoadbeds(Report report)
    {
        // The full 20 m terrain lattice, including both sides of every flat
        // road band, must retain the former road-support height exactly.
        for(int z=700;z<=5000;z+=20)for(int x=800;x<=5000;x+=20)
        {
            float old=OpenWorldLandscape.GroundHeightBeforeMeadowHillsForValidation(x,z),now=OpenWorldLandscape.GroundHeight(x,z);
            float lowering=old-now;report.maxHillLowering=Mathf.Max(report.maxHillLowering,lowering);
            if(Mathf.Abs(lowering)>.001f)report.changedHeightSamples++;
            float axis=Mathf.Min(Mathf.Abs(x-Mathf.Round(x/1000f)*1000f),Mathf.Abs(z-Mathf.Round(z/1000f)*1000f));
            bool locked=axis<=25f||NeonOpenWorldRoads.ConnectorDistance(x,z)<=40f||NeonPhase5A2RegionalRoads.Distance(x,z)<=40f||NeonPhase5A3MountainRoad.Distance(x,z)<=45f;
            if(!locked)continue;
            report.lockedRoadbedSamples++;float change=Mathf.Abs(now-old);report.maxRoadbedChange=Mathf.Max(report.maxRoadbedChange,change);
            if(change>.00001f)throw new InvalidOperationException($"Protected road bed moved at {x},{z}: {change} m");
        }
        if(report.changedHeightSamples<100||report.maxHillLowering<10f)throw new InvalidOperationException("Mountain profile did not change meaningfully.");
        // Independent probes outside the footprint also guard the cache selection.
        for(int z=-5000;z<=5000;z+=100)for(int x=-5000;x<=5000;x+=100)
            if(Vector2.Distance(new Vector2(x,z),new Vector2(3600,3500))>=2800f &&
                OpenWorldLandscape.GroundHeight(x,z)!=OpenWorldLandscape.GroundHeightBeforeMeadowHillsForValidation(x,z))
                throw new InvalidOperationException($"Unaffected terrain changed at {x},{z}");
    }

    static void ValidateGeometry(Transform root,Report report)
    {
        var surface=root.GetComponent<NeonLandscapeTerrain>();
        if(surface==null)throw new InvalidOperationException("Mountain terrain has no graded runtime height cache.");
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            bool ground=filter.name=="Ground",road=NeonLandscapeSurface.IsRoad(filter.name);
            if(!ground&&!road)continue;
            var collider=filter.GetComponent<MeshCollider>();
            if(collider==null||collider.sharedMesh!=filter.sharedMesh)throw new InvalidOperationException("Render/collision mesh mismatch: "+filter.name);
            var vertices=filter.sharedMesh.vertices;var triangles=filter.sharedMesh.triangles;
            if(ground)report.terrainVertices+=vertices.Length;
            for(int i=0;i<triangles.Length;i+=3)
            {
                var a=filter.transform.TransformPoint(vertices[triangles[i]]);
                var b=filter.transform.TransformPoint(vertices[triangles[i+1]]);
                var c=filter.transform.TransformPoint(vertices[triangles[i+2]]);
                if(Mathf.Abs(Vector3.Cross(b-a,c-a).y)<.0001f)continue;
                int count=road?4:1;
                for(int n=0;n<count;n++)
                {
                    var p=n==0?(a+b+c)/3f:n==1?(a+b)*.5f:n==2?(b+c)*.5f:(c+a)*.5f;
                    float delta=OpenWorldLandscape.GroundSurfaceHeight(p.x,p.z)-p.y;
                    if(ground)
                    {
                        report.terrainSamples++;report.maxHeightLookupError=Mathf.Max(report.maxHeightLookupError,Mathf.Abs(delta));
                        if(Mathf.Abs(delta)>.006f)throw new InvalidOperationException($"Terrain mesh/cache interpolation mismatch at {p}: {delta} m");
                    }
                    else
                    {
                        report.roadSamples++;report.maxTerrainAboveRoad=Mathf.Max(report.maxTerrainAboveRoad,delta);
                        if(delta>.015f)throw new InvalidOperationException($"Terrain penetrates {filter.name} at {p}: {delta} m");
                        if(filter.name=="Mountain roadway")
                        {
                            report.maxMountainRoadGap=Mathf.Max(report.maxMountainRoadGap,-delta);
                            if(delta< -1.1f)throw new InvalidOperationException($"Mountain road lost ground support at {p}: {-delta} m");
                        }
                    }
                }
            }
        }
    }

    static NeonLandscapeTile Capture(Transform root,int x,int z,string signature)
    {
        var tile=ScriptableObject.CreateInstance<NeonLandscapeTile>();tile.x=x;tile.z=z;tile.roadSignature=signature;
        root.GetComponent<NeonLandscapeTerrain>().Export(tile);
        var edges=new List<Mesh>();var paths=new List<string>();var paving=new List<bool>();
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            if(filter.name=="Ground")tile.terrain=UnityEngine.Object.Instantiate(filter.sharedMesh);
            if(filter.name!="Constructed verge")continue;
            edges.Add(UnityEngine.Object.Instantiate(filter.sharedMesh));paths.Add(AnimationUtility.CalculateTransformPath(filter.transform.parent,root));
            paving.Add(filter.GetComponent<Renderer>().sharedMaterial==NeonLandscapeSurface.Paving);
        }
        if(tile.terrain==null)throw new InvalidOperationException("Missing mountain mesh.");
        tile.edges=edges.ToArray();tile.edgeOwners=paths.ToArray();tile.paving=paving.ToArray();return tile;
    }
    static Dictionary<Vector2Int,float> HeightMap(NeonLandscapeTile tile)
    {
        if(tile==null||tile.heightKeys==null||tile.heights==null||tile.heightKeys.Length!=tile.heights.Length)
            throw new InvalidOperationException("Missing or invalid neighbouring terrain height cache.");
        var result=new Dictionary<Vector2Int,float>();for(int i=0;i<tile.heightKeys.Length;i++)result[tile.heightKeys[i]]=tile.heights[i];return result;
    }
    static float EdgeHeight(Dictionary<Vector2Int,float> heights,int x,int z)
    {
        if(heights.TryGetValue(new Vector2Int(x,z),out float h))return h;
        int ax=x/20*20,az=z/20*20,bx=x==ax?ax:ax+20,bz=z==az?az:az+20;
        if(!heights.TryGetValue(new Vector2Int(ax,az),out float a)||!heights.TryGetValue(new Vector2Int(bx,bz),out float b))
            throw new InvalidOperationException($"Missing terrain seam vertex {x},{z}");
        return Mathf.Lerp(a,b,x==ax?(z-az)/20f:(x-ax)/20f);
    }
    static void ValidateSeams(Dictionary<Vector2Int,Staged> staged,Report report)
    {
        var unchanged=new Dictionary<Vector2Int,Dictionary<Vector2Int,float>>();
        foreach(var pair in staged)foreach(var direction in new[]{Vector2Int.left,Vector2Int.right,Vector2Int.down,Vector2Int.up})
        {
            var next=pair.Key+direction;if(next.x<0||next.y<0||next.x>=10||next.y>=10)continue;
            Dictionary<Vector2Int,float> other;
            if(staged.TryGetValue(next,out var fresh))other=fresh.heights;
            else if(!unchanged.TryGetValue(next,out other))
            {other=HeightMap(AssetDatabase.LoadAssetAtPath<NeonLandscapeTile>($"{Cache}/Chunk{next.x}_{next.y}.asset"));unchanged.Add(next,other);}
            for(int i=0;i<=1000;i+=4)
            {
                int x=direction.x<0?0:direction.x>0?1000:i,z=direction.y<0?0:direction.y>0?1000:i;
                float a=EdgeHeight(pair.Value.heights,x,z),b=EdgeHeight(other,x-direction.x*1000,z-direction.y*1000);
                float delta=Mathf.Abs(a-b);report.seamSamples++;report.maxSeamDifference=Mathf.Max(report.maxSeamDifference,delta);
                if(delta>.02f)throw new InvalidOperationException($"Terrain seam {pair.Key} / {next} at {i}: {delta} m");
            }
        }
    }
    static void Save(NeonLandscapeTile source)
    {
        string path=$"{Cache}/Chunk{source.x}_{source.z}.asset";
        var target=AssetDatabase.LoadAssetAtPath<NeonLandscapeTile>(path);
        if(target==null)throw new InvalidOperationException("Expected existing mountain tile: "+path);
        target.version=NeonLandscapeTile.Format;target.x=source.x;target.z=source.z;target.roadSignature=source.roadSignature;
        target.heightKeys=source.heightKeys;target.heights=source.heights;target.refinedCells=source.refinedCells;
        target.terrain=Store(source.terrain,"Graded terrain");target.edgeOwners=source.edgeOwners;target.paving=source.paving;
        target.edges=new Mesh[source.edges.Length];for(int i=0;i<source.edges.Length;i++)target.edges[i]=Store(source.edges[i],"Verge "+i);
        EditorUtility.SetDirty(target);
        Mesh Store(Mesh mesh,string name)
        {
            Mesh asset=null;foreach(var item in AssetDatabase.LoadAllAssetsAtPath(path))if(item is Mesh found&&found.name==name){asset=found;break;}
            if(asset==null){asset=UnityEngine.Object.Instantiate(mesh);asset.name=name;AssetDatabase.AddObjectToAsset(asset,target);}
            else{EditorUtility.CopySerialized(mesh,asset);asset.name=name;EditorUtility.SetDirty(asset);}return asset;
        }
    }
}
#endif
