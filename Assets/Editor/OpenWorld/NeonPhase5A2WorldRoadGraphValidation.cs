#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

// Pure, unsaved data test. A topological path is not a vehicle or traffic test.
public static class NeonPhase5A2WorldRoadGraphValidation
{
    private static void Require(bool condition, string detail)
    { if (!condition) throw new InvalidOperationException("PHASE5A2 GRAPH: " + detail); }
    private static Vector3 P(float x, float z) => new Vector3(x, NeonOpenWorldRoads.RoadHeight, z);
    public static void Run()
    {
        var g = NeonPhase5A2WorldRoadGraph.Build();
        var nodes = new Dictionary<string, NeonPhase5A2WorldRoadGraph.Node>();
        var roads = new Dictionary<string, NeonPhase5A2WorldRoadGraph.Road>();
        var laneIds = new HashSet<string>();
        foreach (var n in g.Nodes) { Require(!nodes.ContainsKey(n.Id), "duplicate node " + n.Id); nodes.Add(n.Id, n); }
        float axis = 0f, pilot = 0f, regional = 0f, oldCurve = 0f;
        foreach (var r in g.Roads)
        {
            Require(!roads.ContainsKey(r.Id), "duplicate road " + r.Id); roads.Add(r.Id, r);
            Require(nodes.ContainsKey(r.StartNodeId) && nodes.ContainsKey(r.EndNodeId), "missing endpoints " + r.Id);
            Require(r.Width > 0f && r.Centerline.Count >= 2 && r.UniqueContribution >= 0f && r.UniqueContribution <= r.CenterlineLength + .05f, "invalid dimensions " + r.Id);
            Require(Vector3.Distance(r.Centerline[0], nodes[r.StartNodeId].Position) < .001f && Vector3.Distance(r.Centerline[r.Centerline.Count-1], nodes[r.EndNodeId].Position) < .001f, "shape/node mismatch " + r.Id);
            if (r.Origin == NeonPhase5A2WorldRoadGraph.Source.LegacyAxis)
            {
                axis += r.UniqueContribution;
                Vector3 a = r.Centerline[0], b = r.Centerline[r.Centerline.Count-1];
                Require(!(a.x == 0f && b.x == 0f && a.z < 70f && b.z > -60f), "legacy vertical crosses omitted workshop gap");
                Require(!(a.z == 0f && b.z == 0f && a.x < 93f && b.x > -93f), "legacy horizontal crosses omitted workshop gap");
            }
            else if (r.Origin == NeonPhase5A2WorldRoadGraph.Source.Pilot) pilot += r.UniqueContribution;
            else if (r.Origin == NeonPhase5A2WorldRoadGraph.Source.Regional) regional += r.UniqueContribution;
            else oldCurve += r.UniqueContribution;
        }
        Require(Mathf.Abs(axis - 179684f) < 1f && Mathf.Abs(axis - g.LegacyAxisMetres) < .1f, "wrong unique axis metres " + axis);
        Require(Mathf.Abs(pilot - (NeonPhase5AIntegration.PilotNetwork.TotalRoadLength - 28f)) < .5f, "pilot end overlaps not subtracted " + pilot);
        float expectedRegional = 0f; foreach (var r in NeonPhase5A2RegionalRoads.Roads) expectedRegional += r.NewCenterlineLength;
        Require(Mathf.Abs(regional - expectedRegional) < .1f && oldCurve > 0f && g.KnownGaps.Count == 2 && !g.HasValidatedTrafficRules, "partial totals / limitations incorrect");
        foreach (var lane in g.Lanes)
        {
            Require(laneIds.Add(lane.Id) && roads.ContainsKey(lane.RoadId), "duplicate lane or missing road " + lane.Id);
            var r = roads[lane.RoadId];
            bool forward = lane.StartNodeId == r.StartNodeId && lane.EndNodeId == r.EndNodeId;
            bool reverse = lane.StartNodeId == r.EndNodeId && lane.EndNodeId == r.StartNodeId;
            Require(forward || (!r.OneWay && reverse), "invalid lane direction " + lane.Id);
            Require(lane.Centerline.Count == r.Centerline.Count && lane.Width > 0f, "invalid lane samples " + lane.Id);
            int middle = lane.Centerline.Count / 2;
            int before = Mathf.Max(0, middle-1), after = Mathf.Min(lane.Centerline.Count-1, middle+1);
            Vector3 tangent = lane.Centerline[after] - lane.Centerline[before]; tangent.y = 0f; tangent.Normalize();
            int roadIndex = forward ? middle : r.Centerline.Count-1-middle;
            Vector3 relative = lane.Centerline[middle] - r.Centerline[roadIndex];
            Vector3 right = new Vector3(tangent.z, 0f, -tangent.x);
            Require(Vector3.Dot(relative, right) > 1f, "lane not on right of travel " + lane.Id);
        }
        string anchor = NeonPhase5A2WorldRoadGraph.NodeId(P(-4000f,-4000f));
        Require(nodes.ContainsKey(anchor), "backbone anchor missing");
        foreach (var regionalRoad in NeonPhase5A2RegionalRoads.Roads)
        {
            Require(roads.ContainsKey(regionalRoad.Id), "regional road missing " + regionalRoad.Id);
            var r = roads[regionalRoad.Id];
            Require(g.CanReachIgnoringTurnRules(anchor, r.StartNodeId) && g.CanReachIgnoringTurnRules(r.EndNodeId, anchor), "regional connector not on backbone " + regionalRoad.Id);
            Require(Vector3.Distance(nodes[r.StartNodeId].Position, regionalRoad.Centerline[0]) < .002f && Vector3.Distance(nodes[r.EndNodeId].Position, regionalRoad.Centerline[regionalRoad.Centerline.Count-1]) < .002f, "regional port moved " + regionalRoad.Id);
        }
        foreach (var pilotNode in NeonPhase5AIntegration.PilotNetwork.Nodes)
        {
            if (pilotNode.Kind != NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort) continue;
            string id = NeonPhase5A2WorldRoadGraph.NodeId(pilotNode.Position);
            Require(nodes.ContainsKey(id) && g.CanReachIgnoringTurnRules(anchor,id) && g.CanReachIgnoringTurnRules(id,anchor), "pilot port not on backbone " + pilotNode.Id);
        }
        foreach (Vector3 p in new[] { P(1500f,1000f), P(1000f,1500f) })
            Require(nodes.ContainsKey(NeonPhase5A2WorldRoadGraph.NodeId(p)), "legacy curve port missing " + p);
        Debug.Log($"PHASE5A2 GRAPH PASS: nodes={g.Nodes.Count}; roads={g.Roads.Count}; directedLanes={g.Lanes.Count}; axisKm={axis/1000f:F3}; pilotUniqueKm={pilot/1000f:F3}; regionalUniqueKm={regional/1000f:F3}; oldCurveUniqueKm={oldCurve/1000f:F3}; partialKm={g.PartialUniqueMetres/1000f:F3}; workshopGaps={g.KnownGaps.Count}; 4 regional roads and pilot ports topologically reachable; partial centerline estimates, no traffic-rule validation, no vehicle drive");
    }
}
#endif