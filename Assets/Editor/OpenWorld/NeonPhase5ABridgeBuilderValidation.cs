#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in batch test in an unsaved empty scene; no project scene is modified.
public static class NeonPhase5ABridgeBuilderValidation
{
    private static readonly List<string> Errors = new List<string>();
    private static int probes, rejected;
    private static void Check(bool ok, string message) { if (!ok && Errors.Count < 80) Errors.Add(message); }
    private static bool Close(float a, float b, float tolerance = .015f) => Mathf.Abs(a-b) <= tolerance;
    private static void Reject(Action action, string label)
    {
        try { action(); Check(false, "Accepted invalid " + label); }
        catch (ArgumentException) { rejected++; }
    }
    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run the bridge test in batch mode.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("A scene has unsaved changes.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Errors.Clear(); probes = rejected = 0;
        TestBuilder();
        TestBadParameters();
        var asphalt = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/asphalt_02.mat");
        var pavement = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/concrete_wall_001.mat");
        var marking = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvRoadWhite.mat");
        if (asphalt == null || pavement == null || marking == null) throw new InvalidOperationException("Missing existing shared road materials");
        var parent = new GameObject("TEMP isolated bridge test");
        try
        {
            Vector3 crossing = new Vector3(100f, 2f, 200f);
            var built = NeonPhase5AGradeSeparation.Build(parent.transform, asphalt, pavement, marking, crossing);
            var net = built.Network;
            Check(net.Nodes.Count == 4 && net.Roads.Count == 2 && net.Lanes.Count == 4 && net.Movements.Count == 0, "Crossing should have two disconnected, bidirectional roads");
            Check(net.Roads[0].StartNodeId != net.Roads[1].StartNodeId && net.Roads[0].StartNodeId != net.Roads[1].EndNodeId && net.Roads[0].EndNodeId != net.Roads[1].StartNodeId && net.Roads[0].EndNodeId != net.Roads[1].EndNodeId, "Bridge and lower road must not share graph nodes");
            Check(built.ClearHeight >= NeonPhase5AGradeSeparation.MinimumClearance, "Bridge clearance is too low");
            var surface = built.Root.transform.Find("Phase 5A road surface");
            var slab = built.Root.transform.Find("Bridge slab");
            var surfaceCollider = surface != null ? surface.GetComponent<MeshCollider>() : null;
            var slabCollider = slab != null ? slab.GetComponent<BoxCollider>() : null;
            Check(surfaceCollider != null && surfaceCollider.sharedMesh != null, "Road collider missing");
            Check(slabCollider != null, "Bridge slab box collider missing");
            Physics.SyncTransforms();
            if (surfaceCollider != null && slabCollider != null) TestColliders(net, surfaceCollider, slabCollider, crossing, built.ClearHeight);
            Debug.Log($"PHASE5A BRIDGE BUILDER {(Errors.Count == 0 ? "PASS" : "FAIL")}: roadProbes={probes}; invalidInputsRejected={rejected}; clearance={built.ClearHeight:F2}m; separatedGraphRoads={net.Roads.Count}; errors={Errors.Count}; isolated meshes and builder only, no live-world integration or vehicle drive");
            foreach (string e in Errors) Debug.LogError("PHASE5A BRIDGE BUILDER: " + e);
            if (Errors.Count > 0) throw new InvalidOperationException("Phase 5A bridge/builder validation failed; see log.");
        }
        finally { UnityEngine.Object.DestroyImmediate(parent); }
    }
    private static void TestBuilder()
    {
        var samples = new List<Vector3> { new Vector3(0,0,0), new Vector3(0,1,25), new Vector3(0,2,50) };
        var builder = new NeonPhase5ARoadNetwork.Builder();
        builder.AddNode("a", samples[0]).AddNode("b", samples[2]);
        builder.AddRoad("road", "a", "b", NeonPhase5ARoadNetwork.RoadKind.Local, 11f, 1, false, samples);
        var first = builder.Build();
        Check(first.Nodes.Count == 2 && first.Roads.Count == 1 && first.Lanes.Count == 2, "Unexpected first builder snapshot");
        samples[1] = new Vector3(500,500,500);
        Check(first.Roads[0].Centerline[1] == new Vector3(0,1,25), "Input sample mutation affected snapshot");
        Check(first.Lanes[0].Centerline[1].x > 0f && first.Lanes[1].Centerline[1].x < 0f, "Right-hand traffic offsets or lane directions wrong");
        Check(Close(first.Roads[0].Centerline[1].y, 1f), "Height did not survive data and lane generation");
        builder.AddNode("c", new Vector3(0,2,80)).AddRoad("road2", "b", "c", NeonPhase5ARoadNetwork.RoadKind.Local, 11f, 1, false, new [] { new Vector3(0,2,50), new Vector3(0,2,80) });
        var second = builder.Build();
        Check(first.Nodes.Count == 2 && first.Roads.Count == 1 && second.Nodes.Count == 3 && second.Roads.Count == 2, "Subsequent builder edits affected earlier snapshot");
        Check(second.Movements.Count > 0, "No topological movements at the connected node");
        foreach (var m in second.Movements) Check(!m.IsValidatedTrafficRule, "Movement must not claim validation as traffic rule");
        var writable = first.Roads[0].Centerline as IList<Vector3>;
        if (writable != null)
        {
            try { writable[1] = Vector3.zero; Check(false, "Snapshot centerline writable"); }
            catch (NotSupportedException) { }
        }
        Reject(() => builder.AddNode("a", Vector3.zero), "duplicate node ID");
        Reject(() => builder.AddNode("nan", new Vector3(float.NaN,0,0)), "nonfinite node");
        Reject(() => builder.AddRoad("missing", "a", "unknown", NeonPhase5ARoadNetwork.RoadKind.Local, 11, 1, false, new [] { Vector3.zero, Vector3.forward }), "unknown endpoint");
        Reject(() => builder.AddRoad("badwidth", "a", "b", NeonPhase5ARoadNetwork.RoadKind.Local, 2, 1, false, new [] { Vector3.zero, new Vector3(0,2,50) }), "road width");
        Reject(() => builder.AddRoad("badlane", "a", "b", NeonPhase5ARoadNetwork.RoadKind.Local, 11, 0, false, new [] { Vector3.zero, new Vector3(0,2,50) }), "lane count");
        Reject(() => builder.AddRoad("badpoint", "a", "b", NeonPhase5ARoadNetwork.RoadKind.Local, 11, 1, false, new [] { Vector3.zero, new Vector3(0,2,45) }), "endpoint mismatch");
        Reject(() => builder.AddRoad("degenerate", "a", "b", NeonPhase5ARoadNetwork.RoadKind.Local, 11, 1, false, new [] { Vector3.zero, Vector3.zero, new Vector3(0,2,50) }), "degenerate samples");
    }
    private static void TestBadParameters()
    {
        Reject(() => NeonPhase5AGradeSeparation.BuildNetwork(new Vector3(float.NaN,0,0)), "nonfinite crossing");
        Reject(() => NeonPhase5AGradeSeparation.BuildNetwork(Vector3.zero, elevation: 4f), "low clearance");
        Reject(() => NeonPhase5AGradeSeparation.BuildNetwork(Vector3.zero, rampLength: 20f), "steep ramp");
        Reject(() => NeonPhase5AGradeSeparation.BuildNetwork(Vector3.zero, rampLength: 0f), "zero ramp");
        Reject(() => NeonPhase5AGradeSeparation.BuildNetwork(Vector3.zero, upperWidth: 3f), "narrow upper road");
        Reject(() => NeonPhase5AGradeSeparation.BuildNetwork(Vector3.zero, deckLength: 10f), "short deck");
        Reject(() => NeonPhase5AGradeSeparation.BuildNetwork(Vector3.zero, lowerHalfLength: 2f), "short underpass");
    }
    private static void TestColliders(NeonPhase5ARoadNetwork.Network net, MeshCollider road, BoxCollider slab, Vector3 crossing, float clearHeight)
    {
        RaycastHit hit;
        foreach (float dx in new [] { -3f, 0f, 3f }) foreach (float dz in new [] { -3f, 0f, 3f })
        {
            Vector3 xy = crossing + new Vector3(dx,0,dz);
            probes++; Check(road.Raycast(new Ray(xy + Vector3.up * 10f, Vector3.down), out hit, 20f) && Close(hit.point.y, crossing.y + 5.2f), "Upper road collider missing/height wrong " + xy);
            probes++; Check(road.Raycast(new Ray(xy + Vector3.up * 2f, Vector3.down), out hit, 4f) && Close(hit.point.y, crossing.y), "Lower road collider missing/height wrong " + xy);
            probes++; Check(slab.Raycast(new Ray(xy + Vector3.up, Vector3.up), out hit, 10f) && Close(hit.point.y - crossing.y, clearHeight), "Bridge underside clearance/collider wrong " + xy);
        }
        float maxGrade = 0f;
        var upper = net.Roads[0];
        for (int i = 1; i < upper.Centerline.Count; i++)
        {
            Vector3 a = upper.Centerline[i-1], b = upper.Centerline[i], d = b-a;
            float horizontal = Mathf.Sqrt(d.x*d.x + d.z*d.z);
            Check(horizontal > .001f, "Degenerate bridge sample");
            if (horizontal > .001f) maxGrade = Mathf.Max(maxGrade, Mathf.Abs(d.y) / horizontal);
            Vector3 p = (a+b)*.5f;
            probes++; Check(road.Raycast(new Ray(p + Vector3.up*2f, Vector3.down), out hit, 4f) && Close(hit.point.y,p.y), "Ramp collider gap or incorrect height at " + p);
        }
        Check(maxGrade <= NeonPhase5AGradeSeparation.MaximumRampGrade + .0001f, "Ramp grade exceeds declared limit: " + maxGrade);
        Check(maxGrade > .01f, "Bridge ramp has no measurable incline");
    }
}
#endif
