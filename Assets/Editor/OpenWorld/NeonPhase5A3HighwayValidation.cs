#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Isolated unsaved motorway, legacy-axis and terrain collision test.</summary>
public static class NeonPhase5A3HighwayValidation
{
    private static readonly List<string> errors=new List<string>();
    private static int probes,ramps,bridges,seams,mergeProbes,barrierProbes,signs,obstacleProbes;
    private static void Check(bool good,string msg){if(!good&&errors.Count<100)errors.Add(msg);}
    private static Material Mat(string path){var m=AssetDatabase.LoadAssetAtPath<Material>(path);if(m==null)throw new InvalidOperationException("Missing material "+path);return m;}
    private static bool Hit(Vector3 p,string prefix,float height)
    {
        foreach(var h in Physics.RaycastAll(new Vector3(p.x,100f,p.z),Vector3.down,200f))
            if(h.collider!=null&&h.collider.name.StartsWith(prefix,StringComparison.Ordinal)&&Mathf.Abs(h.point.y-height)<.08f)return true;
        return false;
    }
    private static float S(float t){t=Mathf.Clamp01(t);return t*t*(3f-2f*t);}
    public static void Run()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch mode required");
        for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Dirty scene would be discarded");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        errors.Clear();probes=ramps=bridges=seams=mergeProbes=barrierProbes=signs=obstacleProbes=0;
        var asphalt=Mat("Assets/NeonDistrictPrototype/MaterialsV4/asphalt_02.mat");
        var paint=Mat("Assets/NeonDistrictPrototype/Materials/EnvRoadWhite.mat");
        var grass=Mat("Assets/NeonDistrictPrototype/MaterialsV4/grass005.mat");
        var bark=Mat("Assets/NeonDistrictPrototype/Materials/EnvTreeBark.mat");
        var foliage=Mat("Assets/NeonDistrictPrototype/Materials/EnvFoliage.mat");
        var brick=Mat("Assets/NeonDistrictPrototype/MaterialsV4/brick_wall_001.mat");
        var window=Mat("Assets/NeonDistrictPrototype/Materials/EnvWindow.mat");
        var root=new GameObject("TEMP Phase 5A3 motorway test");
        try
        {
            for(int x=1;x<=7;x++)for(int z=6;z<=8;z++)
            {
                var c=new GameObject($"Chunk {x:D2}-{z:D2}");c.transform.SetParent(root.transform,false);
                OpenWorldLandscape.Generate(c.transform,x,z,grass,bark,foliage,brick,window);
                NeonOpenWorldRoads.BuildChunk(c.transform,x,z,asphalt,paint);
            }
            Physics.SyncTransforms();
            foreach(Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if(!t.name.StartsWith("Motorway exit sign ",StringComparison.Ordinal))continue;
                signs++;
                var board=t.Find("Motorway sign board");var pole=t.Find("Motorway sign post");
                Check(board!=null&&board.GetComponent<Renderer>()!=null&&pole!=null&&pole.GetComponent<Collider>()!=null,"Incomplete motorway exit sign "+t.name);
                Check(t.GetComponentsInChildren<TextMesh>(true).Length==2,"Exit sign text missing "+t.name);
                Check(NeonPhase5A3Highway.Clearance(t.position.x,t.position.z)>3f,"Exit sign intrudes into roadway "+t.name);
            }
            Check(signs==4,"Expected four motorway exit signs, got "+signs);
            for(float x=-2890f;x<=1890f;x+=10f)
            foreach(float offset in new[]{-8f,-6.25f,-2.75f,2.75f,6.25f,8f})
            {
                Vector3 p=new Vector3(x,NeonPhase5A3Highway.HighwayY(x),NeonPhase5A3Highway.CenterZ(x)+offset);
                probes++;Check(Hit(p,"Motorway carriageways",p.y),"Missing motorway collider at "+p);
                Check(OpenWorldLandscape.GroundSurfaceHeight(p.x,p.z)<p.y-.05f,"Terrain above motorway at "+p);
                if(Mathf.Abs(offset)<7f)
                {
                    obstacleProbes++;
                    foreach(var obstacle in Physics.OverlapBox(p+Vector3.up, new Vector3(.25f,.5f,.25f)))
                        Check(obstacle.name!="Motorway barriers"&&obstacle.name!="Motorway sign board"&&obstacle.name!="Motorway sign post","Obstacle in motorway lane at "+p+": "+obstacle.name);
                }
            }
            foreach(float axis in new[]{-2000f,-1000f,0f,1000f})
            {
                // Outside barriers are present at both sides of each raised crossing.
                foreach(float lateral in new[]{-1f,1f})
                {
                    float x=axis+5f,y=NeonPhase5A3Highway.HighwayY(x);
                    var q=new Vector3(x,y,NeonPhase5A3Highway.CenterZ(x)+lateral*(NeonPhase5A3Highway.Edge+.25f));barrierProbes++;
                    Check(Hit(q,"Motorway barriers",y+.64f),"Missing outside bridge barrier "+q);
                }
                foreach(float side in new[]{-3.5f,3.5f})
                {
                    var p=new Vector3(axis,0f,NeonPhase5A3Highway.CenterZ(axis)+side);
                    bridges++;
                    Check(Hit(p,"Roads ",NeonOpenWorldRoads.RoadHeight),"Legacy road missing beneath bridge "+p);
                    Check(Hit(p,"Motorway carriageways",NeonPhase5A3Highway.HighwayY(axis)),"Bridge road missing "+p);
                    Check(NeonPhase5A3Highway.HighwayY(axis)-.35f-NeonOpenWorldRoads.RoadHeight>=4.5f,"Insufficient bridge clearance "+p);
                }
                if(axis==-2000f||axis==1000f) foreach(int side in new[]{-1,1})foreach(bool before in new[]{true,false})
                {
                    float a=before?axis-400f:axis+7f,b=before?axis-7f:axis+400f;
                    for(int i=1;i<20;i++)
                    {
                        float t=i/20f,x=Mathf.Lerp(a,b,t),away=before?S((t-.4f)/.6f):1f-S(t/.6f);
                        float width=before?7f*S(t*4f):7f*S((1f-t)*4f);
                        float z=NeonPhase5A3Highway.CenterZ(x)+side*(NeonPhase5A3Highway.Edge+160f*away+width*.5f);
                        Vector3 p=new Vector3(x,NeonOpenWorldRoads.RoadHeight,z);ramps++;
                        Check(Hit(p,"Motorway carriageways",p.y),"Missing access ramp "+p);
                        Check(OpenWorldLandscape.GroundSurfaceHeight(p.x,p.z)<p.y-.05f,"Terrain above access ramp "+p);
                        obstacleProbes++;
                        foreach(var obstacle in Physics.OverlapBox(p+Vector3.up,new Vector3(.25f,.5f,.25f)))
                            Check(obstacle.name!="Motorway barriers"&&obstacle.name!="Motorway sign board"&&obstacle.name!="Motorway sign post","Obstacle on ramp at "+p+": "+obstacle.name);
                    }
                    // The ramp must share an edge with the highway over a real
                    // parallel lane, not touch it at a single tapered point.
                    for(int k=0;k<6;k++)
                    {
                        float t=before ? .1f+k*.05f : .65f+k*.05f;
                        float x=Mathf.Lerp(a,b,t)+.23f;
                        float edge=NeonPhase5A3Highway.CenterZ(x)+side*NeonPhase5A3Highway.Edge;
                        foreach(float lateral in new[]{-.15f,.15f})
                        {
                            Vector3 q=new Vector3(x,RoadHeight(),edge+side*lateral);mergeProbes++;
                            Check(Hit(q,"Motorway carriageways",q.y),"Gap across parallel merge lane "+q);
                            Check(CoveringTriangles(root.transform,q)==1,"Overlapping road triangles or gap across merge lane "+q);
                        }
                    }
                    // On the legacy boundary, probe both sides of each common edge.
                    float xPort=before?axis-7f:axis+7f;
                    float zPort=NeonPhase5A3Highway.CenterZ(xPort)+side*(NeonPhase5A3Highway.Edge+163.5f);
                    var oldP=new Vector3(xPort+(before ? .1f : -.1f),RoadHeight(),zPort);
                    var newP=new Vector3(xPort+(before ? -.1f : .1f),RoadHeight(),zPort);
                    Check(Hit(oldP,"Roads ",RoadHeight()),"Missing old road at ramp port "+oldP);
                    Check(Hit(newP,"Motorway carriageways",RoadHeight()),"Missing ramp at port "+newP);
                }
                foreach(float side in new[]{-6.25f,-2.75f,2.75f,6.25f})foreach(float x in new[]{axis-.1f,axis+.1f})
                {
                    var p=new Vector3(x,NeonPhase5A3Highway.HighwayY(x),NeonPhase5A3Highway.CenterZ(x)+side);seams++;
                    Check(Hit(p,"Motorway carriageways",p.y),"Chunk-edge motorway gap "+p);
                }
            }
            Debug.Log($"PHASE5A3 MOTORWAY {(errors.Count==0?"PASS":"FAIL")}: laneProbes={probes}; rampProbes={ramps}; bridgeProbes={bridges}; seamProbes={seams}; mergeProbes={mergeProbes}; bridgeBarrierProbes={barrierProbes}; signs={signs}; obstacleProbes={obstacleProbes}; errors={errors.Count}; no vehicle drive");
            foreach(string e in errors)Debug.LogError("PHASE5A3 MOTORWAY: "+e);
            if(errors.Count>0)throw new InvalidOperationException("Motorway validation failed");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
    private static int CoveringTriangles(Transform root,Vector3 point)
    {
        int count=0;
        foreach(var f in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if(f.name!="Motorway carriageways and ramps"||f.sharedMesh==null)continue;
            Vector3[] v=f.sharedMesh.vertices;int[] tris=f.sharedMesh.triangles;
            for(int i=0;i<tris.Length;i+=3)
            {
                Vector3 a=f.transform.TransformPoint(v[tris[i]]),b=f.transform.TransformPoint(v[tris[i+1]]),c=f.transform.TransformPoint(v[tris[i+2]]);
                if(Mathf.Abs(a.y-point.y)>.01f||Mathf.Abs(b.y-point.y)>.01f||Mathf.Abs(c.y-point.y)>.01f)continue;
                float den=(b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z);
                if(Mathf.Abs(den)<.000001f)continue;
                float u=((b.z-c.z)*(point.x-c.x)+(c.x-b.x)*(point.z-c.z))/den;
                float w=((c.z-a.z)*(point.x-c.x)+(a.x-c.x)*(point.z-c.z))/den;
                float v3=1f-u-w;
                if(u>.00001f&&w>.00001f&&v3>.00001f)count++;
            }
        }
        return count;
    }
    private static float RoadHeight()=>NeonOpenWorldRoads.RoadHeight;
}
#endif
