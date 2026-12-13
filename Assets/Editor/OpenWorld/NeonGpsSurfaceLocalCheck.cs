#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonGpsSurfaceLocalCheck
{
    private const string Running = "NeonDistrict.GpsSurfaceLocalCheck";
    static NeonGpsSurfaceLocalCheck() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity", OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (SessionState.GetBool(Running, false) && state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("GPS surface check").AddComponent<NeonGpsSurfaceLocalRunner>();
    }
    internal static void Finish(bool passed, string message)
    {
        Debug.Log("GPS SURFACE LOCAL " + (passed ? "PASS: " : "FAIL: ") + message);
        SessionState.SetBool(Running, false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory(); EditorApplication.Exit(passed ? 0 : 1);
    }
}
public sealed class NeonGpsSurfaceLocalRunner : MonoBehaviour
{
    private static bool Supported(Vector3 point)
    {
        foreach (RaycastHit hit in Physics.RaycastAll(point + Vector3.up * 3f, Vector3.down, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (hit.collider != null && Mathf.Abs(hit.point.y - point.y) < .8f && hit.normal.y > .8f &&
                (hit.collider.GetComponentInParent<NeonRoadMeshLifetime>() != null ||
                 hit.collider.GetComponentInParent<NeonPhase5A3HighwayOwner>() != null ||
                 hit.collider.GetComponentInParent<NeonPhase5A3MountainMeshOwner>() != null)) return true;
        return false;
    }
    private IEnumerator Start()
    {
        for (int i = 0; i < 8; i++) yield return null;
        var car = FindFirstObjectByType<PrototypeCarController>(); var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        if (car == null || streamer == null) { NeonGpsSurfaceLocalCheck.Finish(false, "scene systems missing"); yield break; }
        var body = car.GetComponent<Rigidbody>(); body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.isKinematic = true; car.enabled = false;
        var anchor = new GameObject("GPS test streaming anchor"); streamer.player = anchor.transform;
        var ready = typeof(NeonWorldMap).GetMethod("NeighborhoodReady", BindingFlags.Static | BindingFlags.NonPublic);
        var graph = NeonPhase5A3RoadGraph.Build(); var nodes = new Dictionary<string, Vector3>();
        foreach (var node in graph.Nodes) nodes[node.Id] = node.Position;
        int checkedLines = 0;
        foreach (var candidate in graph.Candidates)
        {
            if (!candidate.Id.StartsWith("p5a3:motorway:ramp:", StringComparison.Ordinal) || candidate.FromLaneId == null || candidate.ToLaneId == null) continue;
            Vector3 a = nodes[candidate.FromNodeId], b = nodes[candidate.ToNodeId];
            anchor.transform.position = (a + b) * .5f;
            float deadline = Time.realtimeSinceStartup + 90f;
            while (!(bool)ready.Invoke(null, new object[] { streamer, anchor.transform.position }) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!(bool)ready.Invoke(null, new object[] { streamer, anchor.transform.position })) { NeonGpsSurfaceLocalCheck.Finish(false, "streaming timeout " + candidate.Id); yield break; }
            Physics.SyncTransforms();
            int count = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / 2f));
            for (int i = 0; i <= count; i++)
            {
                Vector3 sample = Vector3.Lerp(a, b, i / (float)count);
                if (!Supported(sample)) { NeonGpsSurfaceLocalCheck.Finish(false, "no road support for " + candidate.Id + " at " + sample); yield break; }
            }
            checkedLines++;
        }
        if (checkedLines != 8) { NeonGpsSurfaceLocalCheck.Finish(false, "expected eight merges/diverges, got " + checkedLines); yield break; }
        int checkedPorts = 0;
        foreach (var port in graph.Attachments)
        {
            if (!port.NewRoadId.StartsWith("p5a3:motorway:ramp:", StringComparison.Ordinal)) continue;
            Vector3 a = port.LegacyAxisPosition, b = port.PortPosition;
            anchor.transform.position = (a + b) * .5f;
            float deadline = Time.realtimeSinceStartup + 90f;
            while (!(bool)ready.Invoke(null, new object[] { streamer, anchor.transform.position }) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!(bool)ready.Invoke(null, new object[] { streamer, anchor.transform.position })) { NeonGpsSurfaceLocalCheck.Finish(false, "port streaming timeout " + port.Id); yield break; }
            Physics.SyncTransforms();
            int count = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / 2f));
            for (int i = 0; i <= count; i++)
            {
                Vector3 sample = Vector3.Lerp(a, b, i / (float)count);
                if (!Supported(sample)) { NeonGpsSurfaceLocalCheck.Finish(false, "no road support for " + port.Id + " at " + sample); yield break; }
            }
            checkedPorts++;
        }
        if (checkedPorts != 8) { NeonGpsSurfaceLocalCheck.Finish(false, "expected eight ramp ports, got " + checkedPorts); yield break; }
        foreach (int side in new[] { -1, 1 }) foreach (float x in new[] { -2800f, -2400f, -2000f, -1500f, -1000f, -500f, 0f, 500f, 1000f, 1500f, 1800f })
        {
            Vector3 sample = NeonPhase5A3Highway.LanePoint(x, side, 1);
            anchor.transform.position = sample;
            float deadline = Time.realtimeSinceStartup + 90f;
            while (!(bool)ready.Invoke(null, new object[] { streamer, sample }) && Time.realtimeSinceStartup < deadline) yield return null;
            Physics.SyncTransforms();
            if (!Supported(sample)) { NeonGpsSurfaceLocalCheck.Finish(false, "motorway surface missing at " + sample); yield break; }
        }
        var mountain = NeonPhase5A3MountainRoad.Centerline;
        anchor.transform.position = mountain[mountain.Count / 2];
        float limit = Time.realtimeSinceStartup + 90f;
        while (!(bool)ready.Invoke(null, new object[] { streamer, anchor.transform.position }) && Time.realtimeSinceStartup < limit) yield return null;
        Physics.SyncTransforms();
        for (int i = 0; i < mountain.Count; i += Mathf.Max(1, mountain.Count / 30))
            if (!Supported(mountain[i])) { NeonGpsSurfaceLocalCheck.Finish(false, "mountain surface missing at " + mountain[i]); yield break; }
        NeonGpsSurfaceLocalCheck.Finish(true, "eight ramp merge/diverge connectors, eight ramp ports, motorway lanes and sampled mountain centerline on streamed collision surfaces; no human driving");
    }
}
#endif
