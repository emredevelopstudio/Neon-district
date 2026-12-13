#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in, isolated editor validation. The empty scene and generated objects are
// never saved; no gameplay scene, player preferences or build settings are changed.
public static class NeonPhase5AValidation
{
    private static readonly List<string> Errors = new List<string>();
    private static int roadProbes, sidewalkProbes, legacyProbes;
    private static void Check(bool ok, string message) { if (!ok && Errors.Count < 100) Errors.Add(message); }
    private static bool Near(Vector3 a, Vector3 b, float tolerance = .01f) => Vector3.Distance(a, b) <= tolerance;
    private static bool Finite(Vector3 p) => !float.IsNaN(p.x) && !float.IsNaN(p.y) && !float.IsNaN(p.z) && !float.IsInfinity(p.x) && !float.IsInfinity(p.y) && !float.IsInfinity(p.z);

    public static void Run()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Save or close dirty scenes before Phase 5A validation.");
        if (!Application.isBatchMode)
            throw new InvalidOperationException("Phase 5A validation uses an unsaved empty scene and must be run in batch mode.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Errors.Clear(); roadProbes = sidewalkProbes = legacyProbes = 0;
        var net = NeonPhase5ARoadNetwork.BuildPilot();
        var asphalt = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/asphalt_02.mat");
        var pavement = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/concrete_wall_001.mat");
        var paint = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/Materials/EnvRoadWhite.mat");
        if (asphalt == null || pavement == null || paint == null) throw new InvalidOperationException("Phase 5A shared materials missing.");
        var parent = new GameObject("TEMP Phase 5A validation");
        try
        {
            CheckData(net);
            GameObject root = NeonPhase5ARoadMeshes.Build(net, parent.transform, asphalt, pavement, paint);
            Transform roadObject = root.transform.Find("Phase 5A road surface");
            Transform walkObject = root.transform.Find("Phase 5A sidewalks");
            var road = roadObject != null ? roadObject.GetComponent<MeshCollider>() : null;
            var walk = walkObject != null ? walkObject.GetComponent<MeshCollider>() : null;
            Check(road != null && road.sharedMesh != null && road.sharedMesh.vertexCount > 0, "Road collider missing");
            Check(walk != null && walk.sharedMesh != null && walk.sharedMesh.vertexCount > 0, "Sidewalk collider missing");
            Check(root.transform.Find("Phase 5A markings") != null, "Marking mesh missing");
            Physics.SyncTransforms();
            if (road != null && walk != null) CheckGeometry(net, road, walk);
            CheckLegacyPorts(net, parent.transform, asphalt, paint, road);
            Debug.Log($"PHASE5A VALIDATION {(Errors.Count == 0 ? "PASS" : "FAIL")}: roads={net.Roads.Count}; nodes={net.Nodes.Count}; lanes={net.Lanes.Count}; movements={net.Movements.Count}; kilometres={net.TotalRoadLength / 1000f:F3}; roadProbes={roadProbes}; sidewalkProbes={sidewalkProbes}; legacyProbes={legacyProbes}; errors={Errors.Count}; movement pairs are candidates, not validated traffic rules; legacy ports overlap and require integration; no vehicle drive");
            foreach (string error in Errors) Debug.LogError("PHASE5A VALIDATION: " + error);
            if (Errors.Count != 0) throw new InvalidOperationException("Phase 5A validation failed; inspect log.");
        }
        finally { UnityEngine.Object.DestroyImmediate(parent); }
    }

    private static void CheckData(NeonPhase5ARoadNetwork.Network net)
    {
        var nodes = new Dictionary<string, NeonPhase5ARoadNetwork.Node>();
        var roads = new Dictionary<string, NeonPhase5ARoadNetwork.Road>();
        var lanes = new Dictionary<string, NeonPhase5ARoadNetwork.Lane>();
        var degree = new Dictionary<string, int>();
        foreach (var n in net.Nodes)
        {
            Check(!string.IsNullOrEmpty(n.Id) && !nodes.ContainsKey(n.Id), "Duplicate/empty node ID " + n.Id);
            if (!nodes.ContainsKey(n.Id)) { nodes.Add(n.Id, n); degree.Add(n.Id, 0); }
            Check(Finite(n.Position), "Non-finite node " + n.Id);
        }
        float length = 0f;
        foreach (var r in net.Roads)
        {
            Check(!string.IsNullOrEmpty(r.Id) && !roads.ContainsKey(r.Id), "Duplicate/empty road ID " + r.Id);
            if (!roads.ContainsKey(r.Id)) roads.Add(r.Id, r);
            if (!nodes.ContainsKey(r.StartNodeId) || !nodes.ContainsKey(r.EndNodeId)) { Check(false, "Missing endpoint " + r.Id); continue; }
            degree[r.StartNodeId]++; degree[r.EndNodeId]++;
            Check(r.Width >= 2f * NeonPhase5ARoadNetwork.LaneWidth * (r.OneWay ? .5f : r.LanesPerDirection), "Road too narrow " + r.Id);
            Check(r.Centerline.Count >= 2, "No geometry " + r.Id);
            if (r.Centerline.Count < 2) continue;
            Check(Near(r.Centerline[0], nodes[r.StartNodeId].Position) && Near(r.Centerline[r.Centerline.Count - 1], nodes[r.EndNodeId].Position), "Centerline disconnected from node " + r.Id);
            float measured = 0;
            for (int i = 1; i < r.Centerline.Count; i++)
            {
                Vector3 a = r.Centerline[i - 1], b = r.Centerline[i];
                Check(Finite(a) && Finite(b) && Vector3.Distance(a, b) > .001f, "Invalid sample " + r.Id);
                Check(Mathf.Abs(a.y - NeonPhase5ARoadNetwork.SurfaceHeight) < .001f && Mathf.Abs(b.y - NeonPhase5ARoadNetwork.SurfaceHeight) < .001f, "Unexpected height " + r.Id);
                measured += Vector3.Distance(a, b);
            }
            Check(Mathf.Abs(measured - r.Length) < .02f, "Road length mismatch " + r.Id);
            length += measured;
        }
        Check(Mathf.Abs(length - net.TotalRoadLength) < .1f, "Total length mismatch");
        Check(length >= 8000f && length <= 12000f, "Pilot length outside 8–12 km: " + length);
        int junctions = 0, ports = 0;
        foreach (var n in net.Nodes) { if (degree[n.Id] >= 3) junctions++; if (n.Kind == NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort) ports++; }
        Check(junctions >= 10, "Fewer than 10 graph junctions: " + junctions);
        Check(ports >= 2, "Fewer than two existing network ports");
        foreach (var lane in net.Lanes)
        {
            Check(!string.IsNullOrEmpty(lane.Id) && !lanes.ContainsKey(lane.Id), "Duplicate/empty lane ID " + lane.Id);
            if (!lanes.ContainsKey(lane.Id)) lanes.Add(lane.Id, lane);
            Check(roads.ContainsKey(lane.RoadId) && nodes.ContainsKey(lane.StartNodeId) && nodes.ContainsKey(lane.EndNodeId), "Lane references missing " + lane.Id);
            if (!roads.ContainsKey(lane.RoadId)) continue;
            var r = roads[lane.RoadId];
            bool forward = lane.StartNodeId == r.StartNodeId && lane.EndNodeId == r.EndNodeId;
            bool reverse = lane.StartNodeId == r.EndNodeId && lane.EndNodeId == r.StartNodeId;
            Check(forward || (!r.OneWay && reverse), "Wrong lane direction " + lane.Id);
            Check(lane.Centerline.Count == r.Centerline.Count, "Lane sample count mismatch " + lane.Id);
            foreach (var p in lane.Centerline) Check(Finite(p), "Non-finite lane " + lane.Id);
        }
        var transitions = new HashSet<string>();
        foreach (var m in net.Movements)
        {
            string key = m.NodeId + "|" + m.IncomingLaneId + "|" + m.OutgoingLaneId;
            Check(transitions.Add(key), "Duplicate movement candidate " + key);
            if (!lanes.ContainsKey(m.IncomingLaneId) || !lanes.ContainsKey(m.OutgoingLaneId)) { Check(false, "Movement lane missing " + key); continue; }
            var a = lanes[m.IncomingLaneId]; var b = lanes[m.OutgoingLaneId];
            Check(a.EndNodeId == m.NodeId && b.StartNodeId == m.NodeId && a.RoadId != b.RoadId, "Movement endpoints/direction invalid " + key);
        }
        foreach (var n in net.Nodes)
        {
            if (n.Kind != NeonPhase5ARoadNetwork.NodeKind.Roundabout) continue;
            int incoming = 0, outgoing = 0;
            foreach (var r in net.Roads) if (r.Kind == NeonPhase5ARoadNetwork.RoadKind.Roundabout)
            { if (r.EndNodeId == n.Id) incoming++; if (r.StartNodeId == n.Id) outgoing++; Check(r.OneWay, "Roundabout road not one-way " + r.Id); }
            Check(incoming == 1 && outgoing == 1, "Roundabout ring direction invalid " + n.Id);
        }
        CheckDirectedRoutes(net, nodes);
        CheckCrossings(net);
    }

    private static void CheckDirectedRoutes(NeonPhase5ARoadNetwork.Network net, Dictionary<string, NeonPhase5ARoadNetwork.Node> nodes)
    {
        var ports = new List<string>();
        foreach (var n in net.Nodes) if (n.Kind == NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort) ports.Add(n.Id);
        if (ports.Count < 2) return;
        // Find one path, then require a second path that uses no physical road
        // from the first. This independently demonstrates alternative routes.
        string start = PortNeighbour(net, ports[0]);
        string end = PortNeighbour(net, ports[1]);
        if (start == null || end == null) { Check(false, "A port has no adjacent road"); return; }
        var first = FindPath(net, start, end, new HashSet<string>());
        Check(first != null, "No directed route between first two ports");
        if (first != null) Check(FindPath(net, start, end, new HashSet<string>(first)) != null, "No road-disjoint alternative between the two port junctions");
        foreach (string port in ports) Check(FindPath(net, ports[0], port, new HashSet<string>()) != null && FindPath(net, port, ports[0], new HashSet<string>()) != null, "Port is not reachable in both directions: " + port);
    }
    private static string PortNeighbour(NeonPhase5ARoadNetwork.Network net, string port)
    {
        foreach (var r in net.Roads)
        {
            if (r.StartNodeId == port) return r.EndNodeId;
            if (r.EndNodeId == port) return r.StartNodeId;
        }
        return null;
    }
    private static List<string> FindPath(NeonPhase5ARoadNetwork.Network net, string from, string to, HashSet<string> excluded)
    {
        var queue = new Queue<string>(); var seen = new HashSet<string>();
        var previous = new Dictionary<string, string>(); var via = new Dictionary<string, string>();
        queue.Enqueue(from); seen.Add(from);
        while (queue.Count > 0)
        {
            string node = queue.Dequeue(); if (node == to) break;
            foreach (var r in net.Roads)
            {
                if (excluded.Contains(r.Id)) continue;
                string next = r.StartNodeId == node ? r.EndNodeId : (!r.OneWay && r.EndNodeId == node ? r.StartNodeId : null);
                if (next == null || !seen.Add(next)) continue;
                previous[next] = node; via[next] = r.Id; queue.Enqueue(next);
            }
        }
        if (!seen.Contains(to)) return null;
        var path = new List<string>(); for (string n = to; n != from; n = previous[n]) path.Add(via[n]);
        return path;
    }
    private static float Cross(Vector3 a, Vector3 b) => a.x * b.z - a.z * b.x;
    private static void CheckCrossings(NeonPhase5ARoadNetwork.Network net)
    {
        for (int i = 0; i < net.Roads.Count; i++) for (int j = i + 1; j < net.Roads.Count; j++)
        {
            var a = net.Roads[i]; var b = net.Roads[j];
            bool shares = a.StartNodeId == b.StartNodeId || a.StartNodeId == b.EndNodeId || a.EndNodeId == b.StartNodeId || a.EndNodeId == b.EndNodeId;
            if (shares) continue;
            for (int x = 1; x < a.Centerline.Count; x++) for (int y = 1; y < b.Centerline.Count; y++)
            {
                Vector3 p = a.Centerline[x-1], r = a.Centerline[x] - p, q = b.Centerline[y-1], s = b.Centerline[y] - q;
                float den = Cross(r, s); if (Mathf.Abs(den) < 1e-5f) continue;
                float t = Cross(q-p, s) / den, u = Cross(q-p, r) / den;
                Check(!(t >= -.00001f && t <= 1.00001f && u >= -.00001f && u <= 1.00001f), "Unregistered road crossing: " + a.Id + " / " + b.Id);
            }
        }
    }

    private static bool Hit(MeshCollider collider, Vector3 p, float height)
    {
        RaycastHit hit;
        return collider != null && collider.Raycast(new Ray(new Vector3(p.x, height + 10f, p.z), Vector3.down), out hit, 20f) && Mathf.Abs(hit.point.y - height) < .01f;
    }
    private static void CheckGeometry(NeonPhase5ARoadNetwork.Network net, MeshCollider road, MeshCollider walk)
    {
        foreach (var r in net.Roads)
        {
            for (int i = 1; i < r.Centerline.Count; i++)
            {
                Vector3 a = r.Centerline[i - 1], b = r.Centerline[i], tangent = (b - a).normalized;
                Vector3 right = new Vector3(tangent.z, 0, -tangent.x);
                foreach (float t in new[] { .2f, .5f, .8f })
                foreach (float offset in new[] { -.35f, 0f, .35f })
                {
                    Vector3 p = Vector3.Lerp(a, b, t) + right * (r.Width * offset);
                    roadProbes++; Check(Hit(road, p, NeonPhase5ARoadNetwork.SurfaceHeight), "Road gap/height at " + r.Id + " / " + p);
                }
            }
            if (r.Kind != NeonPhase5ARoadNetwork.RoadKind.Roundabout && r.Length > 100f)
            {
                int i = r.Centerline.Count / 2;
                Vector3 tangent = (r.Centerline[i + 1] - r.Centerline[i - 1]).normalized;
                Vector3 right = new Vector3(tangent.z, 0, -tangent.x);
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3 p = r.Centerline[i] + right * side * (r.Width * .5f + 1f);
                    sidewalkProbes++; Check(Hit(walk, p, NeonPhase5ARoadNetwork.SurfaceHeight + .10f), "Sidewalk missing at " + r.Id + " / " + p);
                }
            }
        }
        foreach (var n in net.Nodes)
        {
            roadProbes++; Check(Hit(road, n.Position, NeonPhase5ARoadNetwork.SurfaceHeight), "Road missing at junction/port " + n.Id);
        }
        Check(!Hit(road, new Vector3(1500f, NeonPhase5ARoadNetwork.SurfaceHeight, 500f), NeonPhase5ARoadNetwork.SurfaceHeight), "Roundabout centre should remain free of asphalt");
    }
    private static void CheckLegacyPorts(NeonPhase5ARoadNetwork.Network net, Transform parent, Material asphalt, Material paint, MeshCollider pilot)
    {
        var legacy = new List<MeshCollider>();
        foreach (var cell in new[] { new Vector2Int(5,5), new Vector2Int(6,5), new Vector2Int(7,5), new Vector2Int(6,4), new Vector2Int(6,6) })
        {
            GameObject chunk = NeonOpenWorldRoads.BuildChunk(parent, cell.x, cell.y, asphalt, paint);
            legacy.Add(chunk.GetComponent<MeshCollider>());
        }
        Physics.SyncTransforms();
        foreach (var n in net.Nodes)
        {
            if (n.Kind != NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort) continue;
            bool existing = false;
            Vector3 insideLegacy = n.Position;
            // Avoid testing exactly on a triangle or chunk border.
            if (Mathf.Abs(n.Position.x - 1000f) < .01f || Mathf.Abs(n.Position.x - 2000f) < .01f) insideLegacy.x += .1f;
            else insideLegacy.z += .1f;
            foreach (var c in legacy) if (Hit(c, insideLegacy, NeonOpenWorldRoads.RoadHeight)) { existing = true; break; }
            legacyProbes++; Check(existing, "No existing axis road at proposed port " + n.Id);
            legacyProbes++; Check(Hit(pilot, n.Position, NeonPhase5ARoadNetwork.SurfaceHeight), "No pilot road at proposed port " + n.Id);
        }
    }
}
#endif
