#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

// Separate Playmode streaming diagnostic; explicit teleports are not a drive.
[InitializeOnLoad]
public static class NeonPhase5A1StreamingValidation
{
    private const string Running = "NeonPhase5A1StreamingValidation.Running";
    static NeonPhase5A1StreamingValidation() { EditorApplication.playModeStateChanged += State; }
    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode required.");
        for (int i=0; i<SceneManager.sceneCount; i++) if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene.");
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false)) throw new InvalidOperationException("Other isolated validation active.");
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Running,true); EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }
    private static void State(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running,false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("TEMP Phase5A1 streaming test").AddComponent<NeonPhase5A1StreamingRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Finish(bool pass, string detail)
    {
        Debug.Log("PHASE5A1 STREAM " + (pass ? "PASS: " : "FAIL: ") + detail + "; teleports, not vehicle driving");
        Cleanup(); EditorApplication.Exit(pass ? 0 : 1);
    }
    private static void Cleanup()
    { SessionState.SetBool(Running,false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false); NeonEditorTestPlayerPrefs.ClearMemory(); }
}

public sealed class NeonPhase5A1StreamingRunner : MonoBehaviour
{
    private static void Move(Rigidbody body, Vector3 p)
    { body.position=p; body.transform.position=p; Physics.SyncTransforms(); }
    private static bool RoadAt(Vector3 p)
    {
        foreach (var h in Physics.RaycastAll(new Vector3(p.x,100,p.z),Vector3.down,200f))
            if (h.collider != null && h.collider.name == "Phase 5A road surface" && Mathf.Abs(h.point.y-NeonOpenWorldRoads.RoadHeight)<.04f) return true;
        return false;
    }
    private IEnumerator Start()
    {
        yield return null;
        var streamer=FindFirstObjectByType<NeonWorldStreamer>();
        var car=FindFirstObjectByType<PrototypeCarController>();
        var body=car == null ? null : car.GetComponent<Rigidbody>();
        if (streamer == null || !streamer.enabled || car == null || body == null || streamer.player != car.transform)
        { NeonPhase5A1StreamingValidation.Finish(false,"missing active streamer or original car"); yield break; }
        car.enabled=false; body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero; body.isKinematic=true;
        long first=0,last=0; int meshes=0;
        for (int cycle=1; cycle<=3; cycle++)
        {
            Move(body,new Vector3(1500f,2f,500f));
            float deadline=Time.realtimeSinceStartup+120f;
            Transform chunk=null, network=null;
            while (Time.realtimeSinceStartup<deadline)
            {
                chunk=streamer.transform.Find("Chunk 06-05");
                network=chunk == null ? null : chunk.Find("Phase 5A streamed road network");
                if (network != null && network.Find("Phase 5A road surface") != null) break;
                yield return null;
            }
            if (network == null) { NeonPhase5A1StreamingValidation.Finish(false,"pilot load timed out cycle="+cycle); yield break; }
            Physics.SyncTransforms();
            if (!RoadAt(new Vector3(1535f,0,500f))) { NeonPhase5A1StreamingValidation.Finish(false,"ring collider missing after load cycle="+cycle); yield break; }
            var oldMeshes=new List<Mesh>();
            foreach (var f in network.GetComponentsInChildren<MeshFilter>(true)) if (f.sharedMesh != null) oldMeshes.Add(f.sharedMesh);
            if (oldMeshes.Count < 2) { NeonPhase5A1StreamingValidation.Finish(false,"pilot-owned meshes missing"); yield break; }
            meshes=oldMeshes.Count;
            Move(body,new Vector3(-4500f,3f,-4500f));
            deadline=Time.realtimeSinceStartup+120f;
            while (chunk != null && Time.realtimeSinceStartup<deadline) yield return null;
            if (chunk != null) { NeonPhase5A1StreamingValidation.Finish(false,"pilot unload timed out cycle="+cycle); yield break; }
            yield return null; yield return null;
            foreach (Mesh m in oldMeshes) if (m != null) { NeonPhase5A1StreamingValidation.Finish(false,"owned pilot mesh survived unload cycle="+cycle); yield break; }
            yield return new WaitForSecondsRealtime(1f);
            long allocated=Profiler.GetTotalAllocatedMemoryLong(); if(cycle==1) first=allocated; last=allocated;
            Debug.Log($"PHASE5A1 STREAM CYCLE {cycle}: ownedMeshes={meshes}; allocatedMiB={allocated/1048576f:F2}; loaded={streamer.LoadedCount}");
        }
        Move(body,new Vector3(1500f,2f,500f));
        float finalDeadline=Time.realtimeSinceStartup+120f;
        while (Time.realtimeSinceStartup<finalDeadline && !RoadAt(new Vector3(1535f,0,500f))) yield return null;
        if (!RoadAt(new Vector3(1535f,0,500f))) { NeonPhase5A1StreamingValidation.Finish(false,"final reload collider missing"); yield break; }
        NeonPhase5A1StreamingValidation.Finish(true,$"three unload/reload cycles and final reload; {meshes} owned meshes released; Unity allocated first={first/1048576f:F2} MiB last={last/1048576f:F2} MiB; not long-soak or FPS");
    }
}
#endif
