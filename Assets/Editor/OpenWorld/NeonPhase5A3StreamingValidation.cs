#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

// Explicit load/unload/reload of streamed Phase 5A3 chunks. Teleports are for
// this lifecycle diagnostic only; no scene or persistent preferences are saved.
[InitializeOnLoad]
public static class NeonPhase5A3StreamingValidation
{
    private const string Running="NeonPhase5A3Streaming.Running",Started="NeonPhase5A3Streaming.Started";
    static NeonPhase5A3StreamingValidation(){EditorApplication.playModeStateChanged+=State;EditorApplication.update+=Watch;}
    public static void Run()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch mode required");
        for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Dirty scene");
        if(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false))throw new InvalidOperationException("Another isolated validation active");
        foreach(string path in Directory.GetFiles("Assets","*.cs",SearchOption.AllDirectories))
        {
            string n=path.Replace('\\','/');if(n.Contains("/Editor/")||n.EndsWith("/NeonEditorTestPlayerPrefs.cs"))continue;
            string source=File.ReadAllText(path);if(!Regex.IsMatch(source,@"\bPlayerPrefs\s*\."))continue;
            if(source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;")&&!source.Contains("UnityEngine.PlayerPrefs"))continue;
            throw new InvalidOperationException("Unisolated PlayerPrefs in "+path);
        }
        NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
        try{EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);SessionState.SetBool(Running,true);SessionState.SetFloat(Started,(float)EditorApplication.timeSinceStartup);EditorApplication.isPlaying=true;}
        catch{Cleanup();throw;}
    }
    private static void Watch(){if(SessionState.GetBool(Running,false)&&!EditorApplication.isPlaying&&EditorApplication.timeSinceStartup-SessionState.GetFloat(Started,0f)>120f)Finish(false,"playmode entry timeout");}
    private static void State(PlayModeStateChange state){if(!SessionState.GetBool(Running,false))return;if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("TEMP Phase5A3 streaming").AddComponent<NeonPhase5A3StreamingRunner>();else if(state==PlayModeStateChange.EnteredEditMode)Cleanup();}
    public static void Finish(bool pass,string detail){Debug.Log("PHASE5A3 STREAM "+(pass?"PASS: ":"FAIL: ")+detail+"; teleport lifecycle diagnostic, not vehicle driving or player FPS");Cleanup();EditorApplication.Exit(pass?0:1);}
    private static void Cleanup(){SessionState.SetBool(Running,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();}
}
public sealed class NeonPhase5A3StreamingRunner:MonoBehaviour
{
    private struct Target{public string Name,Root,Collider;public int X,Z;public Vector3 Point;}
    private static void Move(Rigidbody b,Vector3 p){b.position=p;b.transform.position=p;Physics.SyncTransforms();}
    private static Transform Chunk(NeonWorldStreamer s,Target t)=>s.transform.Find($"Chunk {t.X:D2}-{t.Z:D2}");
    private static Transform Root(Transform chunk,Target t)
    {
        if(chunk==null)return null;
        if(t.Name=="residential")return chunk.Find("Phase 5A3 residential roads");
        Transform roads=chunk.Find($"Roads {t.X},{t.Z}");return roads==null?null:roads.Find(t.Root);
    }
    private static MeshCollider Road(Transform root,Target t){if(root==null)return null;var child=root.Find(t.Collider);return child==null?null:child.GetComponent<MeshCollider>();}
    private static bool Ready(Transform root,Target t)
    {
        var c=Road(root,t);if(c==null||c.sharedMesh==null)return false;Physics.SyncTransforms();
        return c.Raycast(new Ray(t.Point+Vector3.up*10f,Vector3.down),out RaycastHit hit,20f)&&Mathf.Abs(hit.point.y-t.Point.y)<.15f;
    }
    private static List<Mesh> Owned(Transform root,Target t)
    {
        var list=new List<Mesh>();foreach(var f in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if(f.sharedMesh==null)continue;string n=f.name;
            bool generated=t.Name=="highway"?(n.StartsWith("Motorway ",StringComparison.Ordinal)):
                t.Name=="mountain"?(n.StartsWith("Mountain ",StringComparison.Ordinal)):
                n.StartsWith("Phase 5A ",StringComparison.Ordinal);
            if(generated&&!list.Contains(f.sharedMesh))list.Add(f.sharedMesh);
        }
        return list;
    }
    private IEnumerator Start()
    {
        yield return null;var streamer=FindFirstObjectByType<NeonWorldStreamer>();var car=FindFirstObjectByType<PrototypeCarController>();var body=car==null?null:car.GetComponent<Rigidbody>();
        if(streamer==null||!streamer.enabled||car==null||body==null||streamer.player!=car.transform){NeonPhase5A3StreamingValidation.Finish(false,"missing original car or active streamer");yield break;}
        if(streamer.loadRadius!=1||streamer.unloadRadius!=2){NeonPhase5A3StreamingValidation.Finish(false,"unexpected streaming radii");yield break;}
        Vector3[] mountain=NeonPhase5A3MountainRoad.GetLane(true);
        var targets=new[]{
            new Target{Name="highway",X=4,Z=7,Root="Phase 5A3 motorway 4,7",Collider="Motorway carriageways and ramps",Point=NeonPhase5A3Highway.LanePoint(-500f,-1,0)},
            new Target{Name="mountain",X=8,Z=8,Root="Phase 5A3 Mountain Road",Collider="Mountain roadway",Point=mountain[mountain.Length/2]},
            new Target{Name="residential",X=3,Z=6,Root="Phase 5A3 residential roads",Collider="Phase 5A road surface",Point=NeonPhase5A3ResidentialRoads.Network.Roads[0].Centerline[8]}
        };
        car.enabled=false;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.isKinematic=true;
        int targetCount=0,released=0;long first=0,last=0,peak=Profiler.GetTotalAllocatedMemoryLong();
        foreach(Target t in targets)
        {
            double start=Time.realtimeSinceStartupAsDouble;Move(body,t.Point+Vector3.up*3);double deadline=start+120;
            Transform chunk=null,root=null;while(Time.realtimeSinceStartupAsDouble<deadline){chunk=Chunk(streamer,t);root=Root(chunk,t);if(Ready(root,t))break;yield return null;}
            if(!Ready(root,t)){NeonPhase5A3StreamingValidation.Finish(false,"load/collider timeout: "+t.Name);yield break;}
            double loadMs=(Time.realtimeSinceStartupAsDouble-start)*1000;var old=Owned(root,t);
            if(old.Count<2){NeonPhase5A3StreamingValidation.Finish(false,"insufficient owned generated meshes: "+t.Name);yield break;}
            Move(body,new Vector3(-4500f,5f,-4500f));deadline=Time.realtimeSinceStartupAsDouble+120;
            while(chunk!=null&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            if(chunk!=null){NeonPhase5A3StreamingValidation.Finish(false,"unload timeout: "+t.Name);yield break;}
            yield return null;yield return null;foreach(Mesh m in old)if(m!=null){NeonPhase5A3StreamingValidation.Finish(false,"generated mesh survived delayed Destroy: "+t.Name);yield break;}
            released+=old.Count;yield return new WaitForSecondsRealtime(.25f);long memory=Profiler.GetTotalAllocatedMemoryLong();if(targetCount==0)first=memory;last=memory;peak=Math.Max(peak,memory);
            start=Time.realtimeSinceStartupAsDouble;Move(body,t.Point+Vector3.up*3);deadline=start+120;chunk=null;root=null;
            while(Time.realtimeSinceStartupAsDouble<deadline){chunk=Chunk(streamer,t);root=Root(chunk,t);if(Ready(root,t))break;yield return null;}
            if(!Ready(root,t)){NeonPhase5A3StreamingValidation.Finish(false,"reload/collider timeout: "+t.Name);yield break;}
            var fresh=Owned(root,t);if(fresh.Count!=old.Count){NeonPhase5A3StreamingValidation.Finish(false,"reload mesh count changed: "+t.Name);yield break;}
            foreach(Mesh m in fresh)foreach(Mesh previous in old)if(ReferenceEquals(m,previous)){NeonPhase5A3StreamingValidation.Finish(false,"reused released mesh: "+t.Name);yield break;}
            targetCount++;Debug.Log($"PHASE5A3 STREAM CYCLE: {t.Name}; loadMs={loadMs:F2}; reloadMs={(Time.realtimeSinceStartupAsDouble-start)*1000:F2}; released={old.Count}; allocatedMiB={memory/1048576f:F2}");
        }
        NeonPhase5A3StreamingValidation.Finish(targetCount==targets.Length,$"targets={targetCount}; releasedMeshes={released}; allocatedFirstMiB={first/1048576f:F2}; allocatedLastMiB={last/1048576f:F2}; allocatedPeakMiB={peak/1048576f:F2}; one unload/reload per target");
    }
}
#endif
