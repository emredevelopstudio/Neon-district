#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

// Batch Playmode test. Teleports deliberately exercise streaming, not driving.
[InitializeOnLoad]
public static class NeonPhase5A2RegionalStreamingValidation
{
    private const string Running = "NeonPhase5A2RegionalStreaming.Running";
    private const string Started = "NeonPhase5A2RegionalStreaming.Started";
    static NeonPhase5A2RegionalStreamingValidation()
    { EditorApplication.playModeStateChanged += State; EditorApplication.update += CheckEntry; }
    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode required.");
        for (int i=0; i<SceneManager.sceneCount; i++) if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene; refusing to discard.");
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false)) throw new InvalidOperationException("Another isolated validation is active.");
        // Same conservative save-safety preflight as the regional drive test.
        foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
        {
            string normalized=path.Replace('\\','/');
            if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
            string source=File.ReadAllText(path);
            if (!Regex.IsMatch(source,@"\bPlayerPrefs\s*\.")) continue;
            if (source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") && !source.Contains("UnityEngine.PlayerPrefs")) continue;
            throw new InvalidOperationException("Unisolated PlayerPrefs in " + path);
        }
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);
            SessionState.SetBool(Running,true);
            SessionState.SetFloat(Started,(float)EditorApplication.timeSinceStartup);
            EditorApplication.isPlaying=true;
        }
        catch { Cleanup(); throw; }
    }
    private static void CheckEntry()
    {
        if (SessionState.GetBool(Running,false) && !EditorApplication.isPlaying &&
            EditorApplication.timeSinceStartup - SessionState.GetFloat(Started,0f) > 120f)
            Finish(false,"timed out entering Playmode");
    }
    private static void State(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running,false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP Phase5A2 regional streaming").AddComponent<NeonPhase5A2RegionalStreamingRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Finish(bool pass,string details)
    {
        Debug.Log("PHASE5A2 REGIONAL STREAM " + (pass ? "PASS: " : "FAIL: ") + details +
                  "; teleports, not driving; no FPS or long-soak claim");
        Cleanup(); EditorApplication.Exit(pass ? 0 : 1);
    }
    private static void Cleanup()
    {
        SessionState.SetBool(Running,false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonPhase5A2RegionalStreamingRunner : MonoBehaviour
{
    private const double TimeoutSeconds=120.0;
    private static void Move(Rigidbody body,Vector3 p)
    {
        body.position=p; body.transform.position=p; Physics.SyncTransforms();
    }
    private static Transform Chunk(NeonWorldStreamer streamer,NeonPhase5A2RegionalRoads.Road road)
    { return streamer.transform.Find($"Chunk {road.ChunkX:D2}-{road.ChunkZ:D2}"); }
    private static NeonPhase5A2RegionalMeshOwner Owner(Transform chunk,NeonPhase5A2RegionalRoads.Road road)
    {
        if (chunk==null) return null;
        Transform roads=chunk.Find($"Roads {road.ChunkX},{road.ChunkZ}");
        Transform regional=roads==null ? null : roads.Find("Regional road " + road.Region);
        return regional==null ? null : regional.GetComponent<NeonPhase5A2RegionalMeshOwner>();
    }
    private static bool ColliderReady(NeonPhase5A2RegionalMeshOwner owner,NeonPhase5A2RegionalRoads.Road road)
    {
        if (owner==null || owner.surface==null || owner.paint==null) return false;
        var collider=owner.GetComponent<MeshCollider>();
        if (collider==null || collider.sharedMesh!=owner.surface) return false;
        Physics.SyncTransforms();
        foreach(float offset in new[]{-3.5f,0f,3.5f})
        {
            Vector3 p=road.Point(.5f,NeonPhase5A2RegionalRoads.Radius+offset);
            if (!collider.Raycast(new Ray(new Vector3(p.x,100f,p.z),Vector3.down),out RaycastHit hit,200f) ||
                Mathf.Abs(hit.point.y-NeonOpenWorldRoads.RoadHeight)>.04f) return false;
        }
        return true;
    }
    private IEnumerator Start()
    {
        yield return null;
        var streamer=FindFirstObjectByType<NeonWorldStreamer>();
        var car=FindFirstObjectByType<PrototypeCarController>();
        var body=car==null ? null : car.GetComponent<Rigidbody>();
        if (streamer==null || !streamer.enabled || car==null || body==null || streamer.player!=car.transform)
        { NeonPhase5A2RegionalStreamingValidation.Finish(false,"missing original car or active streamer"); yield break; }
        // With these original scene settings, all four chunks are outside the
        // unload ring around (5,5). Refuse silently changing player settings.
        if (streamer.loadRadius!=1 || streamer.unloadRadius!=2)
        { NeonPhase5A2RegionalStreamingValidation.Finish(false,"unexpected scene radii; unload point is no longer guaranteed"); yield break; }
        car.enabled=false; body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero; body.isKinematic=true;
        int count=0,meshCount=0;
        long memoryFirst=0,memoryLast=0,memoryPeak=Profiler.GetTotalAllocatedMemoryLong();
        foreach(var road in NeonPhase5A2RegionalRoads.Roads)
        {
            Vector3 position=road.Point(.5f)+Vector3.up*3f;
            double begin=Time.realtimeSinceStartupAsDouble; Move(body,position);
            double deadline=begin+TimeoutSeconds;
            Transform chunk=null; NeonPhase5A2RegionalMeshOwner owner=null;
            while(Time.realtimeSinceStartupAsDouble<deadline)
            {
                chunk=Chunk(streamer,road); owner=Owner(chunk,road);
                if(ColliderReady(owner,road)) break;
                yield return null;
            }
            if(!ColliderReady(owner,road)) { NeonPhase5A2RegionalStreamingValidation.Finish(false,"load/collider timeout: "+road.Id); yield break; }
            double loadMs=(Time.realtimeSinceStartupAsDouble-begin)*1000.0;
            Mesh oldRoad=owner.surface, oldPaint=owner.paint;
            if(oldRoad==null || oldPaint==null || ReferenceEquals(oldRoad,oldPaint))
            { NeonPhase5A2RegionalStreamingValidation.Finish(false,"mesh ownership invalid: "+road.Id); yield break; }
            Move(body,new Vector3(0f,3f,0f)); deadline=Time.realtimeSinceStartupAsDouble+TimeoutSeconds;
            while(chunk!=null && Time.realtimeSinceStartupAsDouble<deadline) yield return null;
            if(chunk!=null) { NeonPhase5A2RegionalStreamingValidation.Finish(false,"unload timeout: "+road.Id); yield break; }
            // OnDestroy schedules Destroy on the two meshes in Playmode.
            yield return null; yield return null;
            if(oldRoad!=null || oldPaint!=null)
            { NeonPhase5A2RegionalStreamingValidation.Finish(false,"old generated meshes survived delayed Destroy: "+road.Id); yield break; }
            meshCount+=2;
            yield return new WaitForSecondsRealtime(.25f);
            long memory=Profiler.GetTotalAllocatedMemoryLong();
            if(count==0) memoryFirst=memory; memoryLast=memory; memoryPeak=Math.Max(memoryPeak,memory);
            begin=Time.realtimeSinceStartupAsDouble; Move(body,position); deadline=begin+TimeoutSeconds;
            chunk=null; owner=null;
            while(Time.realtimeSinceStartupAsDouble<deadline)
            {
                chunk=Chunk(streamer,road); owner=Owner(chunk,road);
                if(ColliderReady(owner,road)) break;
                yield return null;
            }
            if(!ColliderReady(owner,road)) { NeonPhase5A2RegionalStreamingValidation.Finish(false,"reload/collider timeout: "+road.Id); yield break; }
            double reloadMs=(Time.realtimeSinceStartupAsDouble-begin)*1000.0;
            if(ReferenceEquals(owner.surface,oldRoad) || ReferenceEquals(owner.paint,oldPaint))
            { NeonPhase5A2RegionalStreamingValidation.Finish(false,"reload reused destroyed meshes: "+road.Id); yield break; }
            count++;
            Debug.Log($"PHASE5A2 REGIONAL STREAM CYCLE: road={road.Id}; loadMs={loadMs:F1}; reloadMs={reloadMs:F1}; releasedMeshes=2; allocatedMiB={memory/1048576f:F2}; loaded={streamer.LoadedCount}");
        }
        NeonPhase5A2RegionalStreamingValidation.Finish(count==NeonPhase5A2RegionalRoads.Roads.Count,
            $"regions={count}; releasedMeshes={meshCount}; allocatedFirstMiB={memoryFirst/1048576f:F2}; allocatedLastMiB={memoryLast/1048576f:F2}; allocatedSamplePeakMiB={memoryPeak/1048576f:F2}; one unload/reload per region");
    }
}
#endif
