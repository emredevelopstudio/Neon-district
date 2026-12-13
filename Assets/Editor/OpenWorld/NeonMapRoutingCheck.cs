#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;

// Topology validation only: no player input, screenshots or audio are checked.
public static class NeonMapRoutingCheck
{
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException("Map routing: " + message); }
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
        var roads = NeonOpenWorldRoads.GetNavigationGroundLines();
        Require(roads.Count > 0, "source road lines missing");
        var nodeId = typeof(NeonGpsRoute).GetMethod("NodeId", BindingFlags.Static | BindingFlags.NonPublic);
        string intersection = (string)nodeId.Invoke(null, new object[] { new Vector2(100.000008f, 100f) });
        string exact = NeonPhase5A2WorldRoadGraph.NodeId(new Vector3(100f, NeonOpenWorldRoads.RoadHeight, 100f));
        Require(intersection == exact, "derived node ID must match stable graph ID");
        var route = new NeonGpsRoute();
        Require(route.Calculate(new Vector2(0, 0), new Vector2(100, 0)), "workshop bypass unavailable");
        Require(route.Distance > 240f && route.Distance < 360f, "workshop must route around reserved garage block: " + route.Distance);
        Require(route.Calculate(new Vector2(-747.5f, -480), new Vector2(752.5f, 520)), "city route missing");
        float before = route.Distance;
        // Drive one block away from the destination: the new route must grow.
        Require(route.Calculate(new Vector2(-747.5f, -730), new Vector2(752.5f, 520)), "route after wrong turn missing");
        Require(route.Distance > before, "route did not update after the wrong turn");
        var residential = NeonPhase5A3ResidentialRoads.Network.Roads[0];
        Vector3 sidePoint = residential.Centerline[residential.Centerline.Count / 2];
        int checkedPorts = 0;
        foreach (var port in NeonPhase5A3RoadGraph.Build().Attachments)
        {
            if (port.Kind != NeonPhase5A3RoadGraph.AttachmentKind.TwoWay ||
                !port.NewNodeId.StartsWith("p5a3:res:", StringComparison.Ordinal)) continue;
            Require(route.Calculate(new Vector2(sidePoint.x, sidePoint.z), new Vector2(port.LegacyAxisPosition.x, port.LegacyAxisPosition.z)),
                "residential route cannot reach source-defined port " + port.Id);
            Require(route.Points.Count > 2, "residential route geometry missing at " + port.Id);
            checkedPorts++;
        }
        Require(checkedPorts == 4, "residential port coverage changed");
        var mountain = NeonPhase5A3MountainRoad.Centerline;
        Vector3 mountainStart = mountain[mountain.Count / 2], mountainEnd = mountain[mountain.Count - 20];
        Require(route.Calculate(mountainStart + Vector3.up * .8f, new Vector2(mountainEnd.x, mountainEnd.z)), "mountain route unavailable at elevation");
        Vector3 highwayStart = NeonPhase5A3Highway.LanePoint(-1500f, -1, 1);
        Vector3 highwayEnd = NeonPhase5A3Highway.LanePoint(-500f, -1, 1);
        Require(route.Calculate(highwayStart + Vector3.up * .8f, new Vector2(highwayEnd.x, highwayEnd.z)), "motorway forward route unavailable");
        Require(route.Distance > 900f && route.Distance < 1150f, "motorway route follows incorrect path: " + route.Distance);
        var graph3d = NeonPhase5A3RoadGraph.Build();
        var positions3d = new System.Collections.Generic.Dictionary<string, Vector3>();
        foreach (var node in graph3d.Nodes) positions3d[node.Id] = node.Position;
        int rampEntries = 0, rampExits = 0;
        foreach (var port in graph3d.Attachments)
        {
            if (!port.NewRoadId.StartsWith("p5a3:motorway:ramp:", StringComparison.Ordinal)) continue;
            foreach (var candidate in graph3d.Candidates)
            {
                if (candidate.Id != port.NewRoadId + (port.Kind == NeonPhase5A3RoadGraph.AttachmentKind.Entrance ? ":merge" : ":diverge")) continue;
                string stationId = port.Kind == NeonPhase5A3RoadGraph.AttachmentKind.Entrance ? candidate.ToNodeId : candidate.FromNodeId;
                Vector3 station = positions3d[stationId];
                var lane = System.Array.Find(System.Linq.Enumerable.ToArray(graph3d.Lanes), l => l.Id ==
                    (port.Kind == NeonPhase5A3RoadGraph.AttachmentKind.Entrance ? candidate.ToLaneId : candidate.FromLaneId));
                Require(lane != null, "motorway lane missing");
                int nearest = 0; float best = float.PositiveInfinity;
                for (int i = 0; i < lane.Centerline.Count; i++) { float d = (lane.Centerline[i] - station).sqrMagnitude; if (d < best) { best = d; nearest = i; } }
                if (port.Kind == NeonPhase5A3RoadGraph.AttachmentKind.Entrance)
                {
                    Vector3 after = lane.Centerline[Mathf.Min(lane.Centerline.Count - 1, nearest + 10)];
                    Require(route.Calculate(port.LegacyAxisPosition + Vector3.up * .8f, new Vector2(after.x, after.z), NeonGpsRoute.TargetLevel.Upper), "motorway entry unavailable: " + port.Id);
                    rampEntries++;
                }
                else
                {
                    Vector3 beforeExit = lane.Centerline[Mathf.Max(0, nearest - 10)];
                    Require(route.Calculate(beforeExit + Vector3.up * .8f, new Vector2(port.LegacyAxisPosition.x, port.LegacyAxisPosition.z), NeonGpsRoute.TargetLevel.Ground), "motorway exit unavailable: " + port.Id);
                    rampExits++;
                }
            }
        }
        Require(rampEntries == 4 && rampExits == 4, "motorway ramp coverage changed");
        var slope = new NeonGpsRoute(new[] { new NeonGpsRoute.RoadInput("slope-a", "slope-b",
            new[] { new Vector3(0f, 0f, 0f), new Vector3(100f, 100f, 0f), new Vector3(100f, 100f, 100f) }, false) });
        Require(slope.Calculate(new Vector3(0f, .8f, 0f), new Vector2(100f, 100f)) &&
            Mathf.Abs(slope.ManeuverDistance - Mathf.Sqrt(20000f)) < .1f, "turn distance ignored elevation");
        var separateLevels = new NeonGpsRoute(new[] {
            new NeonGpsRoute.RoadInput("upper-a", "upper-b", new[] { new Vector3(-100f, 6f, 0f), new Vector3(100f, 6f, 0f) }, false),
            new NeonGpsRoute.RoadInput("lower-a", "lower-b", new[] { new Vector3(0f, 0f, -100f), new Vector3(0f, 0f, 100f) }, false)
        });
        Require(!separateLevels.Calculate(new Vector3(-50f, 6.8f, 0f), new Vector2(0f, 50f)), "overpass incorrectly joined to lower road");
        Require(!separateLevels.Calculate(new Vector3(-50f, 6.8f, 0f), Vector2.zero) && separateLevels.DestinationAmbiguous,
            "overlapping destination did not require a level choice");
        Require(separateLevels.Calculate(new Vector3(-50f, 6.8f, 0f), Vector2.zero, NeonGpsRoute.TargetLevel.Upper), "upper destination not reachable");
        Require(!separateLevels.Calculate(new Vector3(-50f, 6.8f, 0f), Vector2.zero, NeonGpsRoute.TargetLevel.Ground), "lower level was incorrectly connected to bridge");
        Vector3 ringAccess = NeonRingCircuit.AccessLine[0];
        Vector3 ringPit = NeonRingCircuit.PitPoint(120f);
        Require(route.Calculate(ringAccess + new Vector3(0f, .8f, 30f), new Vector2(ringPit.x, ringPit.z), NeonGpsRoute.TargetLevel.Upper),
            "Neon Ring access is not connected to the shared road axis");
        Require(route.Points.Count > 3, "Neon Ring route geometry missing");
        Require(!route.Calculate(new Vector2(-40, 40), new Vector2(750, 500)), "off-road destination must not be invented");
        var owner = new GameObject("Map projection check");
        try
        {
            var map = owner.AddComponent<NeonWorldMap>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var heading = typeof(NeonWorldMap).GetField("miniHeading", flags);
            var project = typeof(NeonWorldMap).GetMethod("Project", flags);
            Require(heading != null && project != null, "projection members missing");
            var viewport = new Rect(0, 0, 200, 200);
            foreach (float angle in new[] { 0f, 90f, 180f, 270f })
            {
                heading.SetValue(map, angle);
                float radians = angle * Mathf.Deg2Rad;
                var ahead = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians)) * 50f;
                var projected = (Vector2)project.Invoke(map, new object[] { ahead, viewport, Vector2.zero, 200f, false });
                Require(Mathf.Abs(projected.x - 100f) < .01f && projected.y < 100f, "heading projection " + angle);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
        Debug.Log("MAP ROUTING CHECK PASS: source lines, detour, wrong-turn recalculation, four residential ports, unavailable route and cardinal projections; no input or visual check.");
    }
}
#endif
