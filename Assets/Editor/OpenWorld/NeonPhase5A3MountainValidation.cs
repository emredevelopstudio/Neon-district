#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Independent empty-scene geometry and terrain test; does not drive a vehicle.</summary>
public static class NeonPhase5A3MountainValidation
{
    private static readonly List<string> errors=new List<string>();
    private static int roadProbes,groundProbes,portProbes,seams,treeChecks;
    private static float minGap=float.PositiveInfinity,maxGap,maxGrade,peak;
    private static void Require(bool ok,string s){if(!ok&&errors.Count<100)errors.Add(s);}
    private static Material Mat(string p){var m=AssetDatabase.LoadAssetAtPath<Material>(p);if(m==null)throw new InvalidOperationException("Missing material "+p);return m;}
    public static void Run()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch mode required.");
        for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Refusing to discard a dirty scene.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        errors.Clear();roadProbes=groundProbes=portProbes=seams=treeChecks=0;minGap=float.PositiveInfinity;maxGap=maxGrade=peak=0f;
        var asphalt=Mat("Assets/NeonDistrictPrototype/MaterialsV4/asphalt_02.mat");
        var grass=Mat("Assets/NeonDistrictPrototype/MaterialsV4/grass005.mat");
        var bark=Mat("Assets/NeonDistrictPrototype/Materials/EnvTreeBark.mat");
        var leaves=Mat("Assets/NeonDistrictPrototype/Materials/EnvFoliage.mat");
        var brick=Mat("Assets/NeonDistrictPrototype/MaterialsV4/brick_wall_001.mat");
        var windows=Mat("Assets/NeonDistrictPrototype/Materials/EnvWindow.mat");
        var mark=Mat("Assets/NeonDistrictPrototype/Materials/EnvRoadWhite.mat");
        var root=new GameObject("TEMP mountain validation");var grounds=new Dictionary<Vector2Int,MeshFilter>();
        Mesh surface=null,paint=null,rails=null;
        try
        {
            for(int z=7;z<=9;z++)for(int x=7;x<=9;x++)
            {
                var chunk=new GameObject($"Chunk {x:D2}-{z:D2}");chunk.transform.SetParent(root.transform,false);
                var land=OpenWorldLandscape.Generate(chunk.transform,x,z,grass,bark,leaves,brick,windows);
                var g=land.transform.Find("Ground");if(g!=null)grounds.Add(new Vector2Int(x,z),g.GetComponent<MeshFilter>());
                var roads=NeonOpenWorldRoads.BuildChunk(chunk.transform,x,z,asphalt,mark);
                if(x==8&&z==8)
                {
                    var mountain=roads.transform.Find("Phase 5A3 Mountain Road");Require(mountain!=null,"Mountain road missing");
                    if(mountain!=null)
                    {
                        var owner=mountain.GetComponent<NeonPhase5A3MountainMeshOwner>();var track=mountain.Find("Mountain roadway");var guard=mountain.Find("Mountain guardrails");
                        Require(owner!=null&&track!=null&&track.GetComponent<MeshCollider>()!=null,"Road mesh/collider missing");
                        Require(guard!=null&&guard.GetComponent<MeshCollider>()!=null,"Guardrail collider missing");
                        Require(mountain.Find("Aussichtspunkt West")!=null&&mountain.Find("Aussichtspunkt Ost")!=null,"Viewpoints missing");
                        if(owner!=null){surface=owner.surface;paint=owner.paint;rails=owner.rails;}
                    }
                }
            }
            Physics.SyncTransforms();
            var center=NeonPhase5A3MountainRoad.Centerline;
            for(int i=1;i<center.Count;i++)
            {
                Vector3 d=center[i]-center[i-1];float horizontal=new Vector2(d.x,d.z).magnitude;
                Require(horizontal>.001f,"Degenerate mountain section "+i);if(horizontal>.001f)maxGrade=Mathf.Max(maxGrade,Mathf.Abs(d.y)/horizontal);
                peak=Mathf.Max(peak,center[i].y);
            }
            Require(center.Count>100&&NeonPhase5A3MountainRoad.Length>4000f,"Mountain road is unexpectedly short");
            Require(peak>85f&&maxGrade<.07f,"Peak or gradient outside expected range");
            for(int i=2;i<center.Count-2;i+=2)
            {
                Vector3 p=center[i],t=center[i+1]-center[i-1];t.y=0;t.Normalize();Vector3 side=new Vector3(t.z,0,-t.x);
                if(p.x<3015f||p.x>3985f)continue;
                foreach(float offset in new[]{-6f,-3.5f,0f,3.5f,6f})
                {
                    Vector3 q=p+side*offset;roadProbes++;
                    RaycastHit[] hits=Physics.RaycastAll(new Vector3(q.x,300,q.z),Vector3.down,600f);
                    bool road=false,other=false;float actual=0f;
                    foreach(var h in hits)
                    {
                        if(h.collider.name=="Mountain roadway") {road=true;actual=h.point.y;}
                        else if(h.collider.name!="Ground"&&h.point.y>p.y+.08f)other=true;
                    }
                    Require(road,"Missing mountain road at "+q);
                    if(road)Require(Mathf.Abs(actual-p.y)<.08f,"Road sample height mismatch at "+q);
                    Require(!other,"Obstacle above road at "+q);
                    int cx=Mathf.Clamp(Mathf.FloorToInt((q.x+5000f)/1000f),0,9),cz=Mathf.Clamp(Mathf.FloorToInt((q.z+5000f)/1000f),0,9);
                    if(grounds.TryGetValue(new Vector2Int(cx,cz),out MeshFilter f)&&f!=null)
                    {
                        var col=f.GetComponent<MeshCollider>();RaycastHit g=default;groundProbes++;
                        bool found=col!=null&&col.Raycast(new Ray(new Vector3(q.x,300f,q.z),Vector3.down),out g,600f);
                        if(found&&road){float gap=actual-g.point.y;minGap=Mathf.Min(minGap,gap);maxGap=Mathf.Max(maxGap,gap);Require(gap>=.04f&&gap<.8f,"Terrain intersects or is far below road at "+q+" gap="+gap);}
                        else Require(false,"Missing terrain beneath road at "+q);
                    }
                    else Require(false,"Missing terrain chunk beneath road at "+q);
                }
            }
            // Probe both sides of each physical old/new join, avoiding exact collider seam.
            foreach(float x in new[]{2999f,3003.5f,3006.9f,3007.1f,3010f,3990f,3992.9f,3993.1f,3996.5f,4001f})
            {
                float z=x<3500f?3100f:3780f;
                foreach(float lane in new[]{-3.5f,0f,3.5f})
                {
                    var q=new Vector3(x,0,z+lane);int count=0;float height=0;portProbes++;
                    foreach(var h in Physics.RaycastAll(new Vector3(q.x,10f,q.z),Vector3.down,30f))
                        if(h.collider.name.StartsWith("Roads ",StringComparison.Ordinal)||h.collider.name=="Mountain roadway") {count++;height=h.point.y;}
                    Require(count==1&&Mathf.Abs(height-NeonOpenWorldRoads.RoadHeight)<.06f,"Port gap/overlap/height at "+q+" count="+count);
                }
            }
            foreach(var pair in grounds)
            {
                if(grounds.TryGetValue(pair.Key+Vector2Int.right,out MeshFilter b))Compare(pair.Value,b,true,pair.Key);
                if(grounds.TryGetValue(pair.Key+Vector2Int.up,out MeshFilter b2))Compare(pair.Value,b2,false,pair.Key);
            }
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if(filter.name!="Tree trunks"||filter.sharedMesh==null)continue;Vector3[] v=filter.sharedMesh.vertices;
                for(int i=0;i+8<v.Length;i+=18){Vector3 p=filter.transform.TransformPoint((v[i]+v[i+8])*.5f);float d=NeonPhase5A3MountainRoad.Distance(p.x,p.z);if(d<50){treeChecks++;Require(d>=23.9f,"Tree overlaps mountain road: "+p);}}
            }
            Debug.Log($"PHASE5A3 MOUNTAIN GEOMETRY {(errors.Count==0?"PASS":"FAIL")}: lengthM={NeonPhase5A3MountainRoad.Length:F2}; peakM={peak:F2}; maxGrade={maxGrade*100f:F2}%; roadProbes={roadProbes}; groundProbes={groundProbes}; gap={minGap:F3}..{maxGap:F3}m; portProbes={portProbes}; seams={seams}; nearbyTrees={treeChecks}; errors={errors.Count}; no vehicle drive");
            foreach(string error in errors)Debug.LogError("PHASE5A3 MOUNTAIN: "+error);
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
        if(surface!=null||paint!=null||rails!=null)errors.Add("Generated mountain meshes were not freed in edit mode");
        if(errors.Count!=0)throw new InvalidOperationException("Mountain validation failed; see log.");
    }
    private static void Compare(MeshFilter a,MeshFilter b,bool x,Vector2Int cell)
    {
        if(a==null||b==null||a.sharedMesh==null||b.sharedMesh==null){Require(false,"Missing terrain mesh "+cell);return;}
        Vector3[] av=a.sharedMesh.vertices,bv=b.sharedMesh.vertices,an=a.sharedMesh.normals,bn=b.sharedMesh.normals;int side=Mathf.RoundToInt(Mathf.Sqrt(av.Length));
        if(side*side!=av.Length||bv.Length!=av.Length){Require(false,"Invalid terrain grid "+cell);return;}
        for(int i=0;i<side;i++){int ia=x?i*side+side-1:(side-1)*side+i,ib=x?i*side:i;seams++;Require(Vector3.Distance(a.transform.TransformPoint(av[ia]),b.transform.TransformPoint(bv[ib]))<.003f&&Vector3.Distance(an[ia],bn[ib])<.003f,"Terrain seam mismatch "+cell+" vertex "+i);}
    }
}
#endif
