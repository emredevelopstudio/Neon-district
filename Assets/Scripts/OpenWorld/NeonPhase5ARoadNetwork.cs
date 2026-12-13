using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Phase 5A pilot network data, deliberately independent of scene, streaming and
/// rendering. Coordinates are world metres. BuildPilot creates fresh, deterministic
/// data for the isolated pilot; it does not modify the existing world.
///
/// Consumers must construct junction surfaces and lane transitions at each node;
/// road strips must be trimmed to a non-overlapping junction boundary. Road and
/// lane samples describe centrelines, not drivable intersection meshes. Boundary
/// ports indicate an intended legacy road connection, not an integrated connection.
/// </summary>
public static class NeonPhase5ARoadNetwork
{
    public const int ChunkX = 6, ChunkZ = 5;
    public const float SurfaceHeight = 0.025f;
    public const float LaneWidth = 3.4f;
    public enum NodeKind { Junction, Roundabout, ExistingNetworkPort }
    public enum RoadKind { Local, Arterial, Roundabout }

    public sealed class Node
    {
        public readonly string Id;
        public readonly Vector3 Position;
        public readonly NodeKind Kind;
        internal Node(string id, Vector3 position, NodeKind kind) { Id = id; Position = position; Kind = kind; }
    }

    public sealed class Road
    {
        public readonly string Id, StartNodeId, EndNodeId;
        public readonly RoadKind Kind;
        public readonly float Width;
        public readonly int LanesPerDirection;
        public readonly bool OneWay;
        public readonly IReadOnlyList<Vector3> Centerline;
        public readonly float Length;
        internal Road(string id, Node start, Node end, RoadKind kind, float width,
            int lanes, bool oneWay, Vector3[] samples)
        {
            Id = id; StartNodeId = start.Id; EndNodeId = end.Id; Kind = kind;
            Width = width; LanesPerDirection = lanes; OneWay = oneWay;
            Centerline = Array.AsReadOnly(samples);
            float distance = 0f;
            for (int i = 1; i < samples.Length; i++) distance += Vector3.Distance(samples[i - 1], samples[i]);
            Length = distance;
        }
    }

    public sealed class Lane
    {
        public readonly string Id, RoadId, StartNodeId, EndNodeId;
        public readonly int IndexFromCenter;
        public readonly IReadOnlyList<Vector3> Centerline;
        internal Lane(string id, Road road, bool forward, int index, Vector3[] points)
        {
            Id = id; RoadId = road.Id; IndexFromCenter = index;
            StartNodeId = forward ? road.StartNodeId : road.EndNodeId;
            EndNodeId = forward ? road.EndNodeId : road.StartNodeId;
            Centerline = Array.AsReadOnly(points);
        }
    }

    /// <summary>
    /// A topological transition candidate, not a permitted traffic manoeuvre.
    /// Lane rules, right of way and a drivable trajectory must be authored and
    /// validated by the traffic system before this candidate can be used.
    /// </summary>
    public sealed class Movement
    {
        public readonly string NodeId, IncomingLaneId, OutgoingLaneId;
        public bool IsValidatedTrafficRule => false;
        internal Movement(string node, string incoming, string outgoing)
        { NodeId = node; IncomingLaneId = incoming; OutgoingLaneId = outgoing; }
    }

    public sealed class Network
    {
        public readonly IReadOnlyList<Node> Nodes;
        public readonly IReadOnlyList<Road> Roads;
        public readonly IReadOnlyList<Lane> Lanes;
        public readonly IReadOnlyList<Movement> Movements;
        public readonly float TotalRoadLength;
        internal Network(List<Node> nodes, List<Road> roads, List<Lane> lanes, List<Movement> movements)
        {
            Nodes = nodes.AsReadOnly(); Roads = roads.AsReadOnly();
            Lanes = lanes.AsReadOnly(); Movements = movements.AsReadOnly();
            float total = 0f; foreach (Road road in roads) total += road.Length;
            TotalRoadLength = total;
        }
    }

    /// <summary>
    /// Author a network independently of the pilot. All sample points are in
    /// world metres, including their individual heights. This validates the
    /// data shape, not curvature, clearance, geometry, or traffic rules.
    /// Each Build returns an independent immutable snapshot.
    /// </summary>
    public sealed class Builder
    {
        private readonly List<Node> nodes = new List<Node>();
        private readonly List<Road> roads = new List<Road>();
        private readonly List<Lane> lanes = new List<Lane>();
        private readonly Dictionary<string, Node> byNodeId = new Dictionary<string, Node>(StringComparer.Ordinal);
        private readonly HashSet<string> roadIds = new HashSet<string>(StringComparer.Ordinal);

        public Builder AddNode(string id, Vector3 position, NodeKind kind = NodeKind.Junction)
        {
            if (String.IsNullOrWhiteSpace(id)) throw new ArgumentException("Node ID is required", nameof(id));
            if (byNodeId.ContainsKey(id)) throw new ArgumentException("Duplicate node ID: " + id, nameof(id));
            if (!Finite(position)) throw new ArgumentException("Node position must be finite", nameof(position));
            if (!Enum.IsDefined(typeof(NodeKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            var node = new Node(id, position, kind);
            nodes.Add(node); byNodeId.Add(id, node);
            return this;
        }

        /// <param name="samples">World-space samples from start to end, including height.
        /// Endpoints must be within one centimetre of their registered nodes.</param>
        /// <param name="oneWay">True permits travel only from start to end.</param>
        public Builder AddRoad(string id, string startNodeId, string endNodeId,
            RoadKind kind, float width, int lanesPerDirection, bool oneWay, IReadOnlyList<Vector3> samples)
        {
            if (String.IsNullOrWhiteSpace(id)) throw new ArgumentException("Road ID is required", nameof(id));
            if (roadIds.Contains(id)) throw new ArgumentException("Duplicate road ID: " + id, nameof(id));
            if (String.IsNullOrWhiteSpace(startNodeId) || !byNodeId.TryGetValue(startNodeId, out Node start))
                throw new ArgumentException("Unknown start node", nameof(startNodeId));
            if (String.IsNullOrWhiteSpace(endNodeId) || !byNodeId.TryGetValue(endNodeId, out Node end))
                throw new ArgumentException("Unknown end node", nameof(endNodeId));
            if (startNodeId == endNodeId) throw new ArgumentException("Road endpoints must be distinct nodes");
            if (!Enum.IsDefined(typeof(RoadKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            if (lanesPerDirection < 1 || lanesPerDirection > 8) throw new ArgumentOutOfRangeException(nameof(lanesPerDirection));
            // The current right-hand offset model places even a one-way lane
            // beside the centreline. Both sides therefore need enough width.
            if (!Finite(width) || width < 2f * lanesPerDirection * LaneWidth)
                throw new ArgumentOutOfRangeException(nameof(width), "Road width is too narrow for the lane offsets");
            if (samples == null || samples.Count < 2) throw new ArgumentException("At least two samples are required", nameof(samples));
            var points = new Vector3[samples.Count];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = samples[i];
                if (!Finite(points[i])) throw new ArgumentException("Samples must be finite", nameof(samples));
            }
            if ((points[0] - start.Position).sqrMagnitude > .0001f ||
                (points[points.Length - 1] - end.Position).sqrMagnitude > .0001f)
                throw new ArgumentException("Samples must begin and end at their nodes", nameof(samples));
            points[0] = start.Position; points[points.Length - 1] = end.Position;
            for (int i = 1; i < points.Length; i++)
            {
                Vector3 d = points[i] - points[i - 1];
                if (d.x * d.x + d.z * d.z < .0001f)
                    throw new ArgumentException("Adjacent samples need at least one centimetre of horizontal separation", nameof(samples));
                if (i + 1 < points.Length)
                {
                    Vector3 next = points[i + 1] - points[i];
                    Vector2 first = new Vector2(d.x, d.z).normalized;
                    Vector2 second = new Vector2(next.x, next.z).normalized;
                    if (Vector2.Dot(first, second) < -.999f)
                        throw new ArgumentException("A sample cannot reverse direction at a point", nameof(samples));
                }
            }
            NeonPhase5ARoadNetwork.AddRoad(roads, lanes, id, start, end, kind, width, lanesPerDirection, oneWay, points);
            roadIds.Add(id);
            return this;
        }

        public Network Build() => CreateNetwork(nodes, roads, lanes);
    }

    private static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
    private static bool Finite(Vector3 p) => Finite(p.x) && Finite(p.y) && Finite(p.z);

    private static Network CreateNetwork(List<Node> nodes, List<Road> roads, List<Lane> lanes)
    {
        var movements = new List<Movement>();
        foreach (Lane incoming in lanes) foreach (Lane outgoing in lanes)
        {
            if (incoming.EndNodeId != outgoing.StartNodeId || incoming.RoadId == outgoing.RoadId) continue;
            movements.Add(new Movement(incoming.EndNodeId, incoming.Id, outgoing.Id));
        }
        // Snapshot the collections so subsequent Builder mutations cannot alter
        // a network already handed to streaming, buildings, or traffic.
        return new Network(new List<Node>(nodes), new List<Road>(roads), new List<Lane>(lanes), movements);
    }

    // Stable IDs are part of the building/traffic interface. Do not derive them
    // from list indices or spatial ordering in consuming systems.
    public static Network BuildPilot()
    {
        var nodes = new List<Node>();
        var roads = new List<Road>();
        var lanes = new List<Lane>();
        // Each sequence has its own irregular angular spacing and distance to
        // the centre. Links connect different bearings, rather than columns.
        Node[] outer = SurveyRing(nodes, "outer",
            new float[] { 0, 40, 80, 120, 160, 200, 240, 280, 320 },
            new float[] { 430, 440, 425, 435, 420, 440, 420, 430, 440 });
        Node[] middle = SurveyRing(nodes, "middle",
            new float[] { 8, 58, 108, 156, 208, 260, 312 },
            new float[] { 275, 290, 270, 285, 270, 290, 280 });
        Node[] inner = SurveyRing(nodes, "inner",
            new float[] { 0, 72, 144, 216, 288 },
            new float[] { 150, 155, 140, 155, 145 });
        AddRingRoads(roads, lanes, "outer", outer, RoadKind.Arterial, -12f);
        AddRingRoads(roads, lanes, "middle", middle, RoadKind.Local, -10f);
        AddRingRoads(roads, lanes, "inner", inner, RoadKind.Local, -5f);
        // Offset T-junctions, with varying lengths and orientations.
        int[] outerTargets = { 0, 1, 3, 4, 5, 7, 8 };
        for (int i = 0; i < middle.Length; i++)
            AddBezierRoad(roads, lanes, $"p5a:middle-outer:{i}", middle[i], outer[outerTargets[i]], RoadKind.Local, (i % 3 - 1) * 12f);
        int[] middleTargets = { 0, 1, 3, 4, 6 };
        for (int i = 0; i < inner.Length; i++)
            AddBezierRoad(roads, lanes, $"p5a:inner-middle:{i}", inner[i], middle[middleTargets[i]], RoadKind.Local, (i % 3 - 1) * 8f);

        var ring = new Node[4];
        ring[0] = AddNode(nodes, "p5a:round:e", 1535f, 500f, NodeKind.Roundabout);
        ring[1] = AddNode(nodes, "p5a:round:n", 1500f, 535f, NodeKind.Roundabout);
        ring[2] = AddNode(nodes, "p5a:round:w", 1465f, 500f, NodeKind.Roundabout);
        ring[3] = AddNode(nodes, "p5a:round:s", 1500f, 465f, NodeKind.Roundabout);
        int[] innerTargets = { 0, 1, 2, 4 };
        for (int i = 0; i < ring.Length; i++)
        {
            int target = innerTargets[i];
            AddBezierRoad(roads, lanes, $"p5a:round-approach:{i}", ring[i], inner[target], RoadKind.Local, (target % 3 - 1) * 5f);
            Vector3[] arc = new Vector3[17];
            for (int j = 0; j < arc.Length; j++)
            {
                float angle = (i + j / 16f) * Mathf.PI * .5f;
                arc[j] = new Vector3(1500f + 35f * Mathf.Cos(angle), SurfaceHeight, 500f + 35f * Mathf.Sin(angle));
            }
            arc[0] = ring[i].Position; arc[arc.Length - 1] = ring[(i + 1) % 4].Position;
            AddRoad(roads, lanes, $"p5a:round:{i}", ring[i], ring[(i + 1) % 4], RoadKind.Roundabout, 8f, 1, true, arc);
        }
        // Endpoints are on existing 1 km road axes; physical integration must
        // trim against the existing 14 m surface and merge its junction mesh.
        Node west = AddNode(nodes, "p5a:port:w", 1000f, outer[4].Position.z, NodeKind.ExistingNetworkPort);
        Node east = AddNode(nodes, "p5a:port:e", 2000f, outer[0].Position.z, NodeKind.ExistingNetworkPort);
        Node south = AddNode(nodes, "p5a:port:s", outer[7].Position.x, 0f, NodeKind.ExistingNetworkPort);
        Node north = AddNode(nodes, "p5a:port:n", outer[2].Position.x, 1000f, NodeKind.ExistingNetworkPort);
        AddBezierRoad(roads, lanes, "p5a:link:w", west, outer[4], RoadKind.Local, 0f);
        AddBezierRoad(roads, lanes, "p5a:link:e", outer[0], east, RoadKind.Local, 0f);
        AddBezierRoad(roads, lanes, "p5a:link:s", south, outer[7], RoadKind.Local, 0f);
        AddBezierRoad(roads, lanes, "p5a:link:n", outer[2], north, RoadKind.Local, 0f);

        return CreateNetwork(nodes, roads, lanes);
    }

    private static Node[] SurveyRing(List<Node> nodes, string name, float[] angles, float[] radii)
    {
        if (angles.Length != radii.Length) throw new ArgumentException("Mismatched survey ring arrays");
        var result = new Node[angles.Length];
        for (int i = 0; i < result.Length; i++)
        {
            float angle = angles[i] * Mathf.Deg2Rad;
            result[i] = AddNode(nodes, $"p5a:{name}:{i}", 1500f + radii[i] * Mathf.Cos(angle),
                500f + radii[i] * Mathf.Sin(angle), NodeKind.Junction);
        }
        return result;
    }

    private static void AddRingRoads(List<Road> roads, List<Lane> lanes, string name,
        Node[] nodes, RoadKind kind, float bend)
    {
        for (int i = 0; i < nodes.Length; i++)
            AddBezierRoad(roads, lanes, $"p5a:{name}-road:{i}", nodes[i], nodes[(i + 1) % nodes.Length], kind, bend);
    }

    private static Node AddNode(List<Node> list, string id, float x, float z, NodeKind kind)
    {
        var node = new Node(id, new Vector3(x, SurfaceHeight, z), kind);
        list.Add(node); return node;
    }

    private static void AddBezierRoad(List<Road> roads, List<Lane> lanes, string id,
        Node start, Node end, RoadKind kind, float bend)
    {
        Vector3 delta = end.Position - start.Position;
        Vector3 normal = new Vector3(-delta.z, 0f, delta.x).normalized;
        Vector3 control = (start.Position + end.Position) * .5f + normal * bend;
        var samples = new Vector3[17];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / 16f, s = 1f - t;
            samples[i] = s * s * start.Position + 2f * s * t * control + t * t * end.Position;
        }
        samples[0] = start.Position; samples[samples.Length - 1] = end.Position;
        int count = kind == RoadKind.Arterial ? 2 : 1;
        AddRoad(roads, lanes, id, start, end, kind, count == 2 ? 18f : 11f, count, false, samples);
    }

    private static void AddRoad(List<Road> roads, List<Lane> lanes, string id, Node start, Node end,
        RoadKind kind, float width, int laneCount, bool oneWay, Vector3[] points)
    {
        var road = new Road(id, start, end, kind, width, laneCount, oneWay, points);
        roads.Add(road);
        for (int i = 0; i < laneCount; i++)
        {
            lanes.Add(new Lane(id + ":f:" + i, road, true, i, OffsetLane(points, true, i)));
            if (!oneWay) lanes.Add(new Lane(id + ":r:" + i, road, false, i, OffsetLane(points, false, i)));
        }
    }

    private static Vector3[] OffsetLane(Vector3[] center, bool forward, int laneIndex)
    {
        var points = new Vector3[center.Length];
        for (int i = 0; i < points.Length; i++)
        {
            int n = forward ? i : center.Length - 1 - i;
            int prev = Mathf.Max(0, i - 1), next = Mathf.Min(points.Length - 1, i + 1);
            Vector3 before = center[forward ? prev : center.Length - 1 - prev];
            Vector3 after = center[forward ? next : center.Length - 1 - next];
            Vector3 tangent = after - before;
            // Lateral offsets stay constant even when the centreline climbs.
            Vector3 right = new Vector3(tangent.z, 0f, -tangent.x).normalized;
            points[i] = center[n] + right * ((laneIndex + .5f) * LaneWidth);
        }
        return points;
    }
}
