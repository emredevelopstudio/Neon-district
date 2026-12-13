#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

/// <summary>Batch-only unsaved production-geometry check; no vehicle is driven.</summary>
public static class NeonPhase5A2RegionalValidation
{
    private static readonly List<string> failures = new List<string>();
    private static int probes, missing, duplicates, obstacles, trees, seams, freed;
    private static Material Mat(string p)
    { var m = AssetDatabase.LoadAssetAtPath<Material>(p); if (m == null) throw new InvalidOperationException("Missing material " + p); return m; }
    private static void Check(bool ok, string problem) { if (!ok && failures.Count < 100) failures.Add(problem); }
    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode required.");
        for (int i=0;i<SceneManager.sceneCount;i++) if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Refusing to discard a dirty scene.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        failures.Clear(); probes=missing=duplicates=obstacles=trees=seams=freed=0;
        var asphalt=Mat("Assets/NeonDistrictPrototype/MaterialsV4/asphalt_02.mat");
        var grass=Mat("Assets/NeonDistrictPrototype/MaterialsV4/grass005.mat");
        var bark=Mat("Assets/NeonDistrictPrototype/Materials/EnvTreeBark.mat");
        var leaves=Mat("Assets/NeonDistrictPrototype/Materials/EnvFoliage.mat");
        var brick=Mat("Assets/NeonDistrictPrototype/MaterialsV4/brick_wall_001.mat");
        var window=Mat("Assets/NeonDistrictPrototype/Materials/EnvWindow.mat");
        var paint=Mat("Assets/NeonDistrictPrototype/Materials/EnvRoadWhite.mat");
        var ids = new HashSet<string>();
        foreach(var road in NeonPhase5A2RegionalRoads.Roads)
        {
            Check(ids.Add(road.Id), "Duplicate regional road id " + road.Id);
            Check(road.Centerline.Count == NeonPhase5A2RegionalRoads.Segments + 1, "Invalid sample count " + road.Id);
            var parent = new GameObject("TEMP regional geometry " + road.Id);
            var grounds = new Dictionary<Vector2Int, MeshFilter>();
            var watch = Stopwatch.StartNew();
            Mesh ownedRoad = null, ownedPaint = null;
            try
            {
                for(int z=Mathf.Max(0,road.ChunkZ-1);z<=Mathf.Min(9,road.ChunkZ+1);z++)
                for(int x=Mathf.Max(0,road.ChunkX-1);x<=Mathf.Min(9,road.ChunkX+1);x++)
                {
                    var chunk=new GameObject($"Chunk {x:D2}-{z:D2}"); chunk.transform.SetParent(parent.transform,false);
                    var land=OpenWorldLandscape.Generate(chunk.transform,x,z,grass,bark,leaves,brick,window);
                    var ground=land.transform.Find("Ground"); if(ground!=null) grounds.Add(new Vector2Int(x,z),ground.GetComponent<MeshFilter>());
                    var existing=NeonOpenWorldRoads.BuildChunk(chunk.transform,x,z,asphalt,paint);
                    if(x==road.ChunkX && z==road.ChunkZ)
                    {
                        var regional=existing.transform.Find("Regional road " + road.Region);
                        Check(regional!=null, "Missing regional road " + road.Id);
                        if(regional!=null)
                        {
                            var owner=regional.GetComponent<NeonPhase5A2RegionalMeshOwner>();
                            var collider=regional.GetComponent<MeshCollider>();
                            Check(owner!=null && collider!=null && collider.sharedMesh==owner.surface, "Collider mismatch " + road.Id);
                            if(owner!=null) { ownedRoad=owner.surface; ownedPaint=owner.paint; }
                        }
                    }
                }
                watch.Stop(); Physics.SyncTransforms();
                Debug.Log($"PHASE5A2 REGIONAL CHUNK BUILD: {road.Id}; neighborhood={grounds.Count}; ms={watch.Elapsed.TotalMilliseconds:F1}; allocatedMiB={Profiler.GetTotalAllocatedMemoryLong()/1048576f:F2}; newCenterlineM={road.NewCenterlineLength:F2}; geometry-only, no FPS claim");
                // Sample all turns and both entry/exit overlap sections. Avoid exact
                // mesh edges so neighbouring chunks are not double-counted at seams.
                for(int i=0;i<NeonPhase5A2RegionalRoads.Segments;i++)
                {
                    float t=(i+.37f)/NeonPhase5A2RegionalRoads.Segments;
                    foreach(float offset in new[]{-6f,-3.5f,0f,3.5f,6f}) Probe(road.Point(t,NeonPhase5A2RegionalRoads.Radius+offset),road.Id);
                }
                // Sample original axes on both sides of each tangential connection,
                // just either side of the ownership edge (never exactly on it).
                foreach(float t in new[]{0f,1f})
                {
                    Vector3 p=road.Point(t); bool vertical=Mathf.Abs(p.x/1000f-Mathf.Round(p.x/1000f))<.0001f;
                    foreach(float along in new[]{-115f,-85f,-30f,30f,85f,115f})
                    foreach(float side in new[]{-6.8f,-3.5f,.2f,3.5f,6.8f})
                        Probe(p+(vertical?new Vector3(side,0,along):new Vector3(along,0,side)),road.Id+" port");
                }
                foreach(var pair in grounds)
                {
                    if(grounds.TryGetValue(pair.Key+Vector2Int.right,out MeshFilter east)) CompareEdge(pair.Value,east,true,pair.Key);
                    if(grounds.TryGetValue(pair.Key+Vector2Int.up,out MeshFilter north)) CompareEdge(pair.Value,north,false,pair.Key);
                }
                foreach(var f in parent.GetComponentsInChildren<MeshFilter>(true))
                {
                    if(f.name!="Tree trunks" || f.sharedMesh==null) continue;
                    Vector3[] vertices=f.sharedMesh.vertices;
                    for(int i=0;i+8<vertices.Length;i+=18)
                    {
                        Vector3 p=f.transform.TransformPoint((vertices[i]+vertices[i+8])*.5f);
                        float distance=NeonPhase5A2RegionalRoads.Distance(p.x,p.z);
                        if(distance<170f) { trees++; Check(distance>=23.9f,"Tree in regional road: "+p); }
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(parent); }
            if(ownedRoad!=null || ownedPaint!=null) Check(false,"Regional generated meshes not released: "+road.Id); else freed++;
        }
        Debug.Log($"PHASE5A2 REGIONAL {(failures.Count==0?"PASS":"FAIL")}: roads={NeonPhase5A2RegionalRoads.Roads.Count}; probes={probes}; missing={missing}; duplicates={duplicates}; obstacles={obstacles}; seams={seams}; trees={trees}; freed={freed}; errors={failures.Count}; geometry only, no vehicle drive");
        foreach(string error in failures) Debug.LogError("PHASE5A2 REGIONAL: " + error);
        if(failures.Count!=0) throw new InvalidOperationException("Regional roads validation failed.");
    }
    private static void Probe(Vector3 p,string label)
    {
        probes++; var surfaces=new HashSet<Collider>(); bool blocked=false;
        foreach(var hit in Physics.RaycastAll(new Vector3(p.x,300f,p.z),Vector3.down,600f))
        {
            if(hit.collider==null) continue;
            string name=hit.collider.name;
            bool road=name.StartsWith("Roads ",StringComparison.Ordinal)||name.StartsWith("Regional road ",StringComparison.Ordinal);
            if(road && Mathf.Abs(hit.point.y-NeonOpenWorldRoads.RoadHeight)<.04f) surfaces.Add(hit.collider);
            else if(!road && hit.point.y>NeonOpenWorldRoads.RoadHeight+.06f) blocked=true;
        }
        if(surfaces.Count==0){missing++;Check(false,"No road: "+label+" "+p);}
        if(surfaces.Count>1){duplicates++;Check(false,"Overlapping road colliders: "+label+" "+p);}
        if(blocked){obstacles++;Check(false,"Obstacle or terrain above road: "+label+" "+p);}
    }
    private static void CompareEdge(MeshFilter a,MeshFilter b,bool xEdge,Vector2Int cell)
    {
        if(a==null||b==null||a.sharedMesh==null||b.sharedMesh==null){Check(false,"Missing terrain at "+cell);return;}
        Vector3[] av=a.sharedMesh.vertices,bv=b.sharedMesh.vertices,an=a.sharedMesh.normals,bn=b.sharedMesh.normals;
        int side=Mathf.RoundToInt(Mathf.Sqrt(av.Length));
        if(side*side!=av.Length||bv.Length!=av.Length){Check(false,"Terrain grid mismatch at "+cell);return;}
        for(int i=0;i<side;i++)
        {
            int ia=xEdge?i*side+side-1:(side-1)*side+i,ib=xEdge?i*side:i;
            seams++; Check(Vector3.Distance(a.transform.TransformPoint(av[ia]),b.transform.TransformPoint(bv[ib]))<.003f && Vector3.Distance(an[ia],bn[ib])<.003f,"Terrain seam mismatch at "+cell+" vertex "+i);
        }
    }
}
#endif
