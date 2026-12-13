using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// Opt-in downtown 1.1 geometry snapshot in world metres. Existing city1 IDs
/// and source objects remain intact. Stations refer to positions on existing
/// roads; they do not rename/split the source graph or register traffic routes.
/// No scene, collider, building, physics, or legacy graph is changed.
/// </summary>
public static class NeonDowntown11Graph
{
    public enum Evidence { CityInventory, GeneratorSurface, AuthoredSceneSurface }
    public enum Movement { Straight, Left, Right }
    public const float PositionTolerance = .001f;

    public sealed class Node
    {
        public readonly string Id;
        public readonly Vector3 Position;
        public readonly bool AtInventoryBoundary;
        internal Node(string id, Vector3 position, bool boundary)
        { Id = id; Position = position; AtInventoryBoundary = boundary; }
    }

    public sealed class Road
    {
        public readonly string Id, StartNodeId, EndNodeId, EvidenceSource;
        public readonly Vector3 Start, End;
        public readonly float Width;
        public readonly Evidence GeometryEvidence;
        public readonly NeonCityRoadInventory.Road CitySource;
        internal Road(string id, Node a, Node b, float width, Evidence evidence,
            string source, NeonCityRoadInventory.Road citySource = null)
        {
            Id = id; StartNodeId = a.Id; EndNodeId = b.Id;
            Start = a.Position; End = b.Position; Width = width;
            GeometryEvidence = evidence; EvidenceSource = source; CitySource = citySource;
        }
    }

    public sealed class Lane
    {
        public readonly string Id, RoadId;
        public readonly Vector3 Start, End;
        public readonly float Width;
        public readonly int IndexFromCenter;
        public readonly bool FollowsRoadDirection;
        public readonly NeonCityRoadInventory.Lane CitySource;
        // Supplemental lane layouts are hypotheses inside measured surfaces.
        // Generator GetLaneSegments has an opposite horizontal convention.
        public bool IsDerivedLayout => CitySource == null;
        public bool IsValidatedTrafficRule => false;
        internal Lane(string id, Road road, Vector3 start, Vector3 end, float width,
            int index, bool forward, NeonCityRoadInventory.Lane source = null)
        {
            Id = id; RoadId = road.Id; Start = start; End = end; Width = width;
            IndexFromCenter = index; FollowsRoadDirection = forward; CitySource = source;
        }
    }

    /// <summary>Geometric subdivision referring to an unchanged source lane.</summary>
    public sealed class LaneRun
    {
        public readonly string Id, LaneId, RoadId, FromNodeId, ToNodeId;
        public readonly float LaneFrom, LaneTo;
        public readonly Vector3 Start, End;
        internal LaneRun(Lane lane, Node from, Node to, float a, float b)
        {
            Id = lane.Id + ":run:" + from.Id + ">" + to.Id;
            LaneId = lane.Id; RoadId = lane.RoadId; FromNodeId = from.Id; ToNodeId = to.Id;
            LaneFrom = a; LaneTo = b;
            Start = Vector3.Lerp(lane.Start, lane.End, a); End = Vector3.Lerp(lane.Start, lane.End, b);
        }
    }

    /// <summary>
    /// Trimmed curve proposal and endpoint relation, never a legal turn. All
    /// lane pairs follow non-weaving geometry: outer lanes right, inner lanes left.
    /// Straight continuation keeps lane index; lane changes are not modelled.
    /// </summary>
    public sealed class TurnCandidate
    {
        public readonly string Id, NodeId, FromRunId, ToRunId, FromLaneId, ToLaneId;
        public readonly Vector3 IncomingLaneEnd, OutgoingLaneStart;
        public readonly Movement Kind;
        public readonly NeonDowntown11GraphTurns.Curve Geometry;
        public bool IsValidatedTrafficRule => false;
        public bool IsPermitted => false;
        internal TurnCandidate(Node node, LaneRun from, LaneRun to, Movement movement, NeonDowntown11GraphTurns.Curve geometry)
        {
            Id = "city11:turn:" + from.Id + ">" + to.Id; NodeId = node.Id;
            FromRunId = from.Id; ToRunId = to.Id; FromLaneId = from.LaneId; ToLaneId = to.LaneId;
            IncomingLaneEnd = from.End; OutgoingLaneStart = to.Start; Kind = movement; Geometry = geometry;
        }
    }

    /// <summary>3D correspondence to a legacy ground axis, never an approved merge.</summary>
    public sealed class BoundaryReference
    {
        public readonly string Id, CityNodeId, LegacyRoadId;
        public readonly Vector3 Position;
        public readonly float LegacyFraction;
        public bool IsValidatedTrafficRule => false;
        internal BoundaryReference(NeonCityWorldRoadOverlay.AttachmentCandidate candidate)
        {
            CityNodeId = candidate.CityNodeId; LegacyRoadId = candidate.LegacyRoadId;
            Id = "city11:boundary:" + CityNodeId + ":" + LegacyRoadId;
            Position = candidate.Position; LegacyFraction = candidate.LegacyFraction;
        }
    }

    /// <summary>
    /// Survey reference to the separate tuning workshop. This does not create
    /// a driveway edge: the generated 14 m road ends at x=-7 and the apron at
    /// x=-8. Shared driveable connector geometry and clearance remain required.
    /// </summary>
    public sealed class WorkshopAccessReference
    {
        public string Id => "city11:access:tuning-survey";
        public string RoadId => "city1:v:0:-250:-60";
        public float RoadFraction => 175f / 190f;
        public Vector3 RoadCenter => new Vector3(0f, NeonOpenWorldRoads.RoadHeight, -75f);
        public Vector3 RoadEdge => NeonExactPoiLayout.Enabled?NeonExactPoiLayout.WorkshopRoadAnchor:new Vector3(-7f, NeonOpenWorldRoads.RoadHeight, -75f);
        public Vector3 ApronEdge => NeonExactPoiLayout.Workshop(new Vector3(-8f, .1f, -75f));
        public Vector3 Opening => NeonExactPoiLayout.Workshop(new Vector3(-14f, .1f, -75f));
        public Vector3 Bay => NeonTuningWorkshop.BayCenter;
        public bool HasConnectedDriveway => false;
        public bool IsValidatedTrafficRule => false;
    }

    public sealed class Snapshot
    {
        public readonly NeonCityRoadInventory.Inventory City;
        public readonly NeonCityWorldRoadOverlay.Snapshot WorldOverlay;
        public readonly IReadOnlyList<Node> Nodes;
        public readonly IReadOnlyList<Road> Roads;
        public readonly IReadOnlyList<Lane> Lanes;
        public readonly IReadOnlyList<LaneRun> LaneRuns;
        public readonly IReadOnlyList<TurnCandidate> TurnCandidates;
        public readonly IReadOnlyList<BoundaryReference> BoundaryReferences;
        public readonly WorkshopAccessReference WorkshopAccess = new WorkshopAccessReference();
        public readonly IReadOnlyList<string> Blockers;
        private readonly Dictionary<string, Road> roads;
        private readonly Dictionary<string, Lane> lanes;
        private readonly Dictionary<string, LaneRun> runs;
        private readonly Dictionary<string, List<TurnCandidate>> turns;
        public bool HasValidatedTrafficRules => false;
        public string Coverage => "156 unchanged city roads plus original workshop surface, bypass and local street; geometric lane stations/turn candidates and 3D boundary references. Horizontal workshop reserve stays closed. No traffic, driveway, collision or vehicle approval.";
        internal Snapshot(Composer c, NeonCityWorldRoadOverlay.Snapshot overlay)
        {
            City = c.City; WorldOverlay = overlay;
            Nodes = c.Nodes.AsReadOnly(); Roads = c.Roads.AsReadOnly(); Lanes = c.Lanes.AsReadOnly();
            LaneRuns = c.Runs.AsReadOnly(); TurnCandidates = c.Turns.AsReadOnly();
            BoundaryReferences = c.Boundaries.AsReadOnly();
            roads = new Dictionary<string, Road>(StringComparer.Ordinal);
            lanes = new Dictionary<string, Lane>(StringComparer.Ordinal);
            runs = new Dictionary<string, LaneRun>(StringComparer.Ordinal);
            turns = new Dictionary<string, List<TurnCandidate>>(StringComparer.Ordinal);
            foreach (Road road in Roads) roads.Add(road.Id, road);
            foreach (Lane lane in Lanes) lanes.Add(lane.Id, lane);
            foreach (LaneRun run in LaneRuns) runs.Add(run.Id, run);
            foreach (TurnCandidate turn in TurnCandidates)
            {
                if (!turns.TryGetValue(turn.FromRunId, out List<TurnCandidate> list))
                    turns.Add(turn.FromRunId, list = new List<TurnCandidate>());
                list.Add(turn);
            }
            Blockers = Array.AsReadOnly(new[] {
                "No authoritative lane/turn permissions, priority, signals or speed policy is supplied for downtown; all turn candidates remain unapproved.",
                "NeonOpenWorldRoads.GetLaneSegments offsets horizontal +X lanes toward +Z; NeonCityRoadInventory offsets them toward -Z. Shared direction semantics must be reconciled before traffic registration.",
                "Supplemental workshop/bypass/local lane centres are derived right-hand layouts, not approved source lanes.",
                "The tuning apron stops at X=-8 while the generator road edge is X=-7 at Z=-75; no shared driveway connector or vehicle clearance contract exists. Original villa garage access is also outside this graph.",
                "The horizontal workshop reserve (-93,0)..(93,0) has no through-road; the bypass is the geometric alternative. Do not close that gap with a straight edge."
            });
        }
        public bool TryGetRoad(string id, out Road road)
        { road = null; return id != null && roads.TryGetValue(id, out road); }
        public bool TryGetLane(string id, out Lane lane)
        { lane = null; return id != null && lanes.TryGetValue(id, out lane); }
        public bool TryGetLaneRun(string id, out LaneRun run)
        { run = null; return id != null && runs.TryGetValue(id, out run); }
        public IReadOnlyList<TurnCandidate> GetUnapprovedTurns(string incomingRunId)
        {
            if (incomingRunId != null && turns.TryGetValue(incomingRunId, out List<TurnCandidate> list)) return list.AsReadOnly();
            return Array.Empty<TurnCandidate>();
        }
        /// <summary>
        /// Kinematically supported proposals only. Does not certify asphalt,
        /// collision, right-of-way or permission. Short unsupported stub turns
        /// stay visible in GetUnapprovedTurns for diagnostics, not in this query.
        /// </summary>
        public IReadOnlyList<TurnCandidate> GetUnapprovedTurnsWithSupportedKinematics(string incomingRunId)
        {
            var result = new List<TurnCandidate>();
            foreach (var candidate in GetUnapprovedTurns(incomingRunId))
                if (candidate.Geometry.HasSupportedKinematics) result.Add(candidate);
            return result.AsReadOnly();
        }
        // Fail closed: geometric adjacency is never implicitly legal adjacency.
        public bool IsTurnPermitted(string incomingRunId, string outgoingRunId) => false;
    }

    internal sealed class Composer
    {
        internal readonly NeonCityRoadInventory.Inventory City;
        internal readonly List<Node> Nodes = new List<Node>();
        internal readonly List<Road> Roads = new List<Road>();
        internal readonly List<Lane> Lanes = new List<Lane>();
        internal readonly List<LaneRun> Runs = new List<LaneRun>();
        internal readonly List<TurnCandidate> Turns = new List<TurnCandidate>();
        internal readonly List<BoundaryReference> Boundaries = new List<BoundaryReference>();
        private readonly Dictionary<string, Node> nodes = new Dictionary<string, Node>(StringComparer.Ordinal);
        private readonly Dictionary<string, Road> roads = new Dictionary<string, Road>(StringComparer.Ordinal);
        internal Composer(NeonCityRoadInventory.Inventory city)
        {
            City = city;
            foreach (var node in city.Nodes) AddNode(new Node(node.Id, node.Position, node.AtInventoryBoundary));
            foreach (var road in city.Roads)
                AddRoad(new Road(road.Id, nodes[road.StartNodeId], nodes[road.EndNodeId], road.Width,
                    Evidence.CityInventory, "NeonCityRoadInventory.Build", road));
            foreach (var lane in city.Lanes)
                Lanes.Add(new Lane(lane.Id, roads[lane.RoadId], lane.Start, lane.End, lane.Width,
                    lane.IndexFromCenter, lane.FollowsRoadDirection, lane));
        }
        private void AddNode(Node node) { nodes.Add(node.Id, node); Nodes.Add(node); }
        private void AddRoad(Road road) { roads.Add(road.Id, road); Roads.Add(road); }
        private Node At(int x, int z)
        {
            Vector3 p = new Vector3(x, NeonOpenWorldRoads.RoadHeight, z);
            foreach (Node node in Nodes) if (Vector3.Distance(node.Position, p) < PositionTolerance) return node;
            var added = new Node("city11:n:" + x.ToString(CultureInfo.InvariantCulture) + ":" + z.ToString(CultureInfo.InvariantCulture), p, false);
            AddNode(added); return added;
        }
        internal void Supplement(string id, int ax, int az, int bx, int bz, float width, Evidence evidence, string source)
        {
            var road = new Road("city11:" + id, At(ax, az), At(bx, bz), width, evidence, source);
            AddRoad(road);
            foreach (bool forward in new[] { true, false })
            {
                Vector3 from = forward ? road.Start : road.End, to = forward ? road.End : road.Start;
                Vector3 direction = (to - from).normalized;
                float offset = width == 8f ? 2f : 3.5f;
                Vector3 shift = new Vector3(direction.z, 0f, -direction.x) * offset;
                Lanes.Add(new Lane(road.Id + (forward ? ":f:0" : ":r:0"), road,
                    from + shift, to + shift, 3.4f, 0, forward));
            }
        }
        internal void ConnectGeometry()
        {
            foreach (Lane lane in Lanes)
            {
                Road road = roads[lane.RoadId];
                Vector3 start = lane.FollowsRoadDirection ? road.Start : road.End;
                Vector3 end = lane.FollowsRoadDirection ? road.End : road.Start, delta = end - start;
                var stations = new List<KeyValuePair<float, Node>>();
                foreach (Node node in Nodes)
                {
                    float t = Vector3.Dot(node.Position - start, delta) / delta.sqrMagnitude;
                    if (t < -.000001f || t > 1.000001f) continue;
                    if (Vector3.Distance(node.Position, start + delta * t) > PositionTolerance) continue;
                    stations.Add(new KeyValuePair<float, Node>(Mathf.Clamp01(t), node));
                }
                stations.Sort((a, b) => a.Key.CompareTo(b.Key));
                for (int i = 1; i < stations.Count; i++)
                    Runs.Add(new LaneRun(lane, stations[i - 1].Value, stations[i].Value, stations[i - 1].Key, stations[i].Key));
            }
            var byLane = new Dictionary<string, Lane>(StringComparer.Ordinal);
            foreach (Lane lane in Lanes) byLane.Add(lane.Id, lane);
            var incoming = new Dictionary<string, List<LaneRun>>(StringComparer.Ordinal);
            var outgoing = new Dictionary<string, List<LaneRun>>(StringComparer.Ordinal);
            foreach (LaneRun run in Runs) { Index(incoming, run.ToNodeId, run); Index(outgoing, run.FromNodeId, run); }
            foreach (Node node in Nodes)
            {
                if (!incoming.TryGetValue(node.Id, out List<LaneRun> ins) || !outgoing.TryGetValue(node.Id, out List<LaneRun> outs)) continue;
                foreach (LaneRun from in ins) foreach (LaneRun to in outs)
                {
                    Vector3 a = (from.End - from.Start).normalized, b = (to.End - to.Start).normalized;
                    float dot = Vector3.Dot(a, b);
                    if (dot < -.99f) continue; // U-turn geometry is deliberately unspecified.
                    Movement movement = dot > .99f ? Movement.Straight : (Vector3.Cross(a, b).y > 0f ? Movement.Right : Movement.Left);
                    if (movement == Movement.Straight && byLane[from.LaneId].IndexFromCenter != byLane[to.LaneId].IndexFromCenter) continue;
                    // Geometry selection avoids weaving across parallel lanes;
                    // this does not establish legal lane-use or turn permission.
                    if (movement == Movement.Left && (byLane[from.LaneId].IndexFromCenter != 0 || byLane[to.LaneId].IndexFromCenter != 0)) continue;
                    if (movement == Movement.Right && (byLane[from.LaneId].IndexFromCenter != (roads[from.RoadId].Width == 20f ? 1 : 0) ||
                        byLane[to.LaneId].IndexFromCenter != (roads[to.RoadId].Width == 20f ? 1 : 0))) continue;
                    var curve = NeonDowntown11GraphTurns.Build(from, to, byLane[from.LaneId], byLane[to.LaneId], roads[from.RoadId].Width, roads[to.RoadId].Width);
                    Turns.Add(new TurnCandidate(node, from, to, movement, curve));
                }
            }
        }
        private static void Index(Dictionary<string, List<LaneRun>> index, string node, LaneRun run)
        {
            if (!index.TryGetValue(node, out List<LaneRun> list)) index.Add(node, list = new List<LaneRun>());
            list.Add(run);
        }
    }

    public static Snapshot Build() => Build(NeonCityRoadInventory.Build(), NeonPhase5A3RoadGraph.Build());

    public static Snapshot Build(NeonCityRoadInventory.Inventory city, NeonPhase5A3RoadGraph.Graph world)
    {
        if (city == null) throw new ArgumentNullException(nameof(city));
        if (world == null) throw new ArgumentNullException(nameof(world));
        var c = new Composer(city);
        // Measured source: scene object 435368896, identity parent 442542603,
        // unit BoxCollider, centre (0,-.025,5), scale (16,.1,130): top Y=.025.
        c.Supplement("workshop:original", 0, -60, 0, 70, 16f, Evidence.AuthoredSceneSurface,
            "Assets/OpenWorld/NeonDistrictOpenWorld.unity#435368896");
        const string generator = "NeonOpenWorldRoads.GetRoadRects";
        c.Supplement("bypass:west", -100, 0, -100, 100, 14f, Evidence.GeneratorSurface, generator);
        c.Supplement("bypass:east", 100, 0, 100, 100, 14f, Evidence.GeneratorSurface, generator);
        c.Supplement("bypass:north-west", -100, 100, 0, 100, 14f, Evidence.GeneratorSurface, generator);
        c.Supplement("bypass:north-east", 0, 100, 100, 100, 14f, Evidence.GeneratorSurface, generator);
        // The east return retains the existing 14 m rectangle through z=159.
        c.Supplement("local:east-return", 100, 100, 100, 155, 14f, Evidence.GeneratorSurface, generator);
        c.Supplement("local:workshop", 0, 155, 100, 155, 8f, Evidence.GeneratorSurface, generator);
        c.ConnectGeometry();
        var overlay = NeonCityWorldRoadOverlay.Build(city, world);
        var boundary = new HashSet<string>(StringComparer.Ordinal);
        foreach (Node node in c.Nodes) if (node.AtInventoryBoundary) boundary.Add(node.Id);
        foreach (var attachment in overlay.Attachments)
            if (boundary.Contains(attachment.CityNodeId)) c.Boundaries.Add(new BoundaryReference(attachment));
        c.Nodes.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        c.Roads.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        c.Lanes.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        c.Runs.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        c.Turns.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        c.Boundaries.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        return new Snapshot(c, overlay);
    }
}
