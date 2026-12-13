#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Temporary integrated ground/legacy/residential collision test.</summary>
public static class NeonPhase5A3ResidentialValidation
{
    private static readonly List<string> errors=new List<string>();
    private static int probes,duplicates,missing,blocked,seams;
    private static void Check(bool ok,string text){if(!ok&&errors.Count<100)errors.Add(text);}
    private static Material Mat(string p){var m=AssetDatabase.LoadAssetAtPath<Material>(p);if(m==null)throw new InvalidOperationException("Missing material "+p);return m;}
    public static void Run()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch mode required");
        for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Dirty scene would be discarded");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        errors.Clear();probes=duplicates=missing=blocked=seams=0;
        var road=Mat("Assets/NeonDistrictPrototype/MaterialsV4/asphalt_02.mat");
        var grass=Mat("Assets/NeonDistrictPrototype/MaterialsV4/grass005.mat");
        var bark=Mat("Assets/NeonDistrictPrototype/Materials/EnvTreeBark.mat");
        var leaves=Mat("Assets/NeonDistrictPrototype/Materials/EnvFoliage.mat");
        var brick=Mat("Assets/NeonDistrictPrototype/MaterialsV4/brick_wall_001.mat");
        var window=Mat("Assets/NeonDistrictPrototype/Materials/EnvWindow.mat");
        var pavement=Mat("Assets/NeonDistrictPrototype/MaterialsV4/concrete_wall_001.mat");
        var mark=Mat("Assets/NeonDistrictPrototype/Materials/EnvRoadWhite.mat");
        var root=new GameObject("TEMP residential geometry");
        var grounds=new Dictionary<Vector2Int,MeshFilter>();
        GameObject residential=null;
        try
        {
            for(int z=5;z<=7;z++)for(int x=2;x<=4;x++)
            {
                var chunk=new GameObject($"Chunk {x:D2}-{z:D2}");chunk.transform.SetParent(root.transform,false);
                var land=OpenWorldLandscape.Generate(chunk.transform,x,z,grass,bark,leaves,brick,window);
                var g=land.transform.Find("Ground");if(g!=null)grounds.Add(new Vector2Int(x,z),g.GetComponent<MeshFilter>());
                NeonOpenWorldRoads.BuildChunk(chunk.transform,x,z,road,mark);
                GameObject candidate=NeonPhase5A3ResidentialRoads.BuildChunk(chunk.transform,x,z,road,pavement,mark);
                if(candidate!=null)residential=candidate;
            }
            Physics.SyncTransforms();
            Check(residential!=null,"Missing residential road root");
            var net=NeonPhase5A3ResidentialRoads.Network;
            Check(net.Roads.Count==7,"Expected seven roads");
            Check(Path(net,"p5a3:res:w","p5a3:res:e",null),"Primary W-E route missing");
            Check(Path(net,"p5a3:res:w","p5a3:res:e","p5a3:res:upper"),"Alternative W-E route missing");
            foreach(var r in net.Roads)for(int i=1;i<r.Centerline.Count;i++)
            {
                Vector3 a=r.Centerline[i-1],b=r.Centerline[i],dir=(b-a).normalized,right=new Vector3(dir.z,0,-dir.x);
                foreach(float t in new[]{.25f,.5f,.75f})foreach(float side in new[]{-3.3f,0f,3.3f})
                    Probe(Vector3.Lerp(a,b,t)+right*side,r.Id);
            }
            foreach(var n in net.Nodes)if(n.Kind!=NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort)
            {
                Probe(n.Position,n.Id);foreach(var d in new[]{Vector3.right*1.5f,Vector3.left*1.5f,Vector3.forward*1.5f,Vector3.back*1.5f})Probe(n.Position+d,n.Id);
            }
            // Sample both sides of the exact shared edge, across lane width.
            Port(new Vector3(-1993f,0,1400f),Vector3.right,Vector3.forward,"west");
            Port(new Vector3(-1007f,0,1600f),Vector3.left,Vector3.forward,"east");
            Port(new Vector3(-1620f,0,1007f),Vector3.forward,Vector3.right,"south");
            Port(new Vector3(-1380f,0,1993f),Vector3.back,Vector3.right,"north");
            foreach(var pair in grounds)
            {
                if(grounds.TryGetValue(pair.Key+Vector2Int.right,out MeshFilter east))Compare(pair.Value,east,true,pair.Key);
                if(grounds.TryGetValue(pair.Key+Vector2Int.up,out MeshFilter north))Compare(pair.Value,north,false,pair.Key);
            }
            Debug.Log($"PHASE5A3 RESIDENTIAL {(errors.Count==0?"PASS":"FAIL")}: roads={net.Roads.Count}; lengthM={net.TotalRoadLength:F1}; probes={probes}; missing={missing}; duplicate={duplicates}; obstacles={blocked}; terrainSeams={seams}; errors={errors.Count}; graph paths topological; no vehicle drive");
            foreach(string e in errors)Debug.LogError("PHASE5A3 RESIDENTIAL: "+e);
            if(errors.Count!=0)throw new InvalidOperationException("Residential validation failed");
        }
        finally
        {
            // Generated meshes of the validation-only network must not leak in editor mode.
            if(residential!=null)foreach(var f in residential.GetComponentsInChildren<MeshFilter>(true))
                if(f.sharedMesh!=null&&!AssetDatabase.Contains(f.sharedMesh))UnityEngine.Object.DestroyImmediate(f.sharedMesh);
            UnityEngine.Object.DestroyImmediate(root);
        }
    }
    private static bool Path(NeonPhase5ARoadNetwork.Network net,string start,string end,string omit)
    {
        var seen=new HashSet<string>();var q=new Queue<string>();q.Enqueue(start);seen.Add(start);
        while(q.Count>0){string n=q.Dequeue();if(n==end)return true;foreach(var r in net.Roads){if(r.Id==omit)continue;string o=r.StartNodeId==n?r.EndNodeId:r.EndNodeId==n?r.StartNodeId:null;if(o!=null&&seen.Add(o))q.Enqueue(o);}}return false;
    }
    private static void Probe(Vector3 p,string label)
    {
        probes++;var surfaces=new HashSet<Collider>();bool obstruction=false;
        foreach(var h in Physics.RaycastAll(new Vector3(p.x,100f,p.z),Vector3.down,200f))
        {
            if(h.collider==null)continue;string name=h.collider.name;
            bool roadway=name.StartsWith("Roads ",StringComparison.Ordinal)||name=="Phase 5A road surface";
            if(roadway&&Mathf.Abs(h.point.y-NeonOpenWorldRoads.RoadHeight)<.04f)surfaces.Add(h.collider);
            else if(!roadway&&h.point.y>NeonOpenWorldRoads.RoadHeight+.06f)obstruction=true;
        }
        if(surfaces.Count==0){missing++;Check(false,"Missing road "+label+" "+p);}
        if(surfaces.Count>1){duplicates++;Check(false,"Overlapping road "+label+" "+p);}
        if(obstruction){blocked++;Check(false,"Obstacle above road "+label+" "+p);}
    }
    private static void Port(Vector3 p,Vector3 into,Vector3 across,string label)
    {
        foreach(float offset in new[]{-3.3f,0f,3.3f})foreach(float depth in new[]{-1f,-.1f,.1f,1f})Probe(p+across*offset+into*depth,label);
    }
    private static void Compare(MeshFilter a,MeshFilter b,bool xEdge,Vector2Int cell)
    {
        if(a==null||b==null||a.sharedMesh==null||b.sharedMesh==null){Check(false,"Missing terrain "+cell);return;}
        Vector3[] av=a.sharedMesh.vertices,bv=b.sharedMesh.vertices,an=a.sharedMesh.normals,bn=b.sharedMesh.normals;int side=Mathf.RoundToInt(Mathf.Sqrt(av.Length));
        if(side*side!=av.Length||bv.Length!=av.Length){Check(false,"Terrain shape "+cell);return;}
        for(int i=0;i<side;i++)
        {
            int ia=xEdge?i*side+side-1:(side-1)*side+i,ib=xEdge?i*side:i;seams++;
            Check(Vector3.Distance(a.transform.TransformPoint(av[ia]),b.transform.TransformPoint(bv[ib]))<.003f&&Vector3.Distance(an[ia],bn[ib])<.003f,"Terrain edge "+cell+" vertex "+i);
        }
    }
}
#endif
