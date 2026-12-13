using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// Explicit road-inventory PARTIAL graph in world metres. This is not an AI
/// traffic graph: no lane movement, priority, route clearance or turn is
/// certified. City infill, workshop original surface/bypass and other authored
/// roads are deliberately omitted. The two workshop gaps remain disconnected.
/// </summary>
public static class NeonPhase5A2WorldRoadGraph
{
    public enum Source { LegacyAxis, LegacyCurve, Pilot, Regional }

    public sealed class Node
    {
        public readonly string Id;
        public readonly Vector3 Position;
        internal Node(string id, Vector3 position) { Id = id; Position = position; }
    }

    public sealed class Road
    {
        public readonly string Id, StartNodeId, EndNodeId;
        public readonly Source Origin;
        public readonly float Width, CenterlineLength, UniqueContribution;
        public readonly bool OneWay;
        public readonly IReadOnlyList<Vector3> Centerline;
        internal Road(string id, string a, string b, Source origin, float width,
            bool oneWay, Vector3[] points, float contribution)
        {
            Id = id; StartNodeId = a; EndNodeId = b; Origin = origin; Width = width;
            OneWay = oneWay; Centerline = Array.AsReadOnly(points);
            float length = 0f;
            for (int i = 1; i < points.Length; i++) length += Vector3.Distance(points[i - 1], points[i]);
            CenterlineLength = length; UniqueContribution = contribution < 0f ? length : contribution;
        }
    }

    public sealed class Lane
    {
        public readonly string Id, RoadId, StartNodeId, EndNodeId;
        public readonly float Width;
        public readonly IReadOnlyList<Vector3> Centerline;
        internal Lane(string id, string road, string a, string b, Vector3[] points)
        { Id = id; RoadId = road; StartNodeId = a; EndNodeId = b; Width = 3.4f; Centerline = Array.AsReadOnly(points); }
    }

    public sealed class Gap
    {
        public readonly string Id, Reason;
        public readonly Vector3 Start, End;
        internal Gap(string id, Vector3 start, Vector3 end, string reason)
        { Id = id; Start = start; End = end; Reason = reason; }
    }

    public sealed class Graph
    {
        public readonly IReadOnlyList<Node> Nodes;
        public readonly IReadOnlyList<Road> Roads;
        public readonly IReadOnlyList<Lane> Lanes;
        public readonly IReadOnlyList<Gap> KnownGaps;
        public readonly float LegacyAxisMetres, LegacyCurveMetres, PilotMetres, RegionalMetres;
        // The geometric arc-length estimates exclude shared legacy-road ends.
        // The workshop omissions mean this is NOT a complete-world road total.
        public float PartialUniqueMetres => LegacyAxisMetres + LegacyCurveMetres + PilotMetres + RegionalMetres;
        public bool HasValidatedTrafficRules => false;
        public string Coverage => "Kilometre axes excluding workshop gaps; legacy connector; pilot and four regional connectors. City infill, workshop road and bypass omitted. Reachability ignores turn rules and collider/terrain state.";
        internal Graph(List<Node> nodes, List<Road> roads, List<Lane> lanes, List<Gap> gaps)
        {
            Nodes = nodes.AsReadOnly(); Roads = roads.AsReadOnly(); Lanes = lanes.AsReadOnly(); KnownGaps = gaps.AsReadOnly();
            float axis = 0f, curve = 0f, pilot = 0f, regional = 0f;
            foreach (Road road in roads)
            {
                if (road.Origin == Source.LegacyAxis) axis += road.UniqueContribution;
                else if (road.Origin == Source.LegacyCurve) curve += road.UniqueContribution;
                else if (road.Origin == Source.Pilot) pilot += road.UniqueContribution;
                else regional += road.UniqueContribution;
            }
            LegacyAxisMetres = axis; LegacyCurveMetres = curve; PilotMetres = pilot; RegionalMetres = regional;
        }

        /// <summary>Directed topological reachability only; not traffic-permitted routing.</summary>
        public bool CanReachIgnoringTurnRules(string startNodeId, string endNodeId)
        {
            if (string.IsNullOrEmpty(startNodeId) || string.IsNullOrEmpty(endNodeId)) return false;
            var nodeIds = new HashSet<string>(); foreach (Node n in Nodes) nodeIds.Add(n.Id);
            if (!nodeIds.Contains(startNodeId) || !nodeIds.Contains(endNodeId)) return false;
            var outgoing = new Dictionary<string, List<string>>();
            foreach (Lane lane in Lanes)
            {
                if (!outgoing.TryGetValue(lane.StartNodeId, out List<string> next))
                    outgoing.Add(lane.StartNodeId, next = new List<string>());
                next.Add(lane.EndNodeId);
            }
            var pending = new Queue<string>(); var seen = new HashSet<string>();
            pending.Enqueue(startNodeId); seen.Add(startNodeId);
            while (pending.Count != 0)
            {
                string current = pending.Dequeue(); if (current == endNodeId) return true;
                if (!outgoing.TryGetValue(current, out List<string> next)) continue;
                foreach (string id in next) if (seen.Add(id)) pending.Enqueue(id);
            }
            return false;
        }
    }

    private sealed class Composer
    {
        private readonly Dictionary<string, Node> nodesById = new Dictionary<string, Node>(StringComparer.Ordinal);
        private readonly HashSet<string> roadIds = new HashSet<string>(StringComparer.Ordinal);
        public readonly List<Node> Nodes = new List<Node>();
        public readonly List<Road> Roads = new List<Road>();
        public readonly List<Lane> Lanes = new List<Lane>();

        public Node GetNode(Vector3 point)
        {
            point = Canonical(point);
            string id = NodeId(point);
            if (nodesById.TryGetValue(id, out Node node)) return node;
            node = new Node(id, point); nodesById.Add(id, node); Nodes.Add(node); return node;
        }
        public void Add(string id, Source source, float width, bool oneWay, int lanesPerDirection,
            IReadOnlyList<Vector3> samples, float uniqueContribution = -1f)
        {
            if (!roadIds.Add(id) || samples == null || samples.Count < 2) throw new InvalidOperationException("Invalid or duplicate graph road " + id);
            var points = new Vector3[samples.Count]; for (int i = 0; i < points.Length; i++) points[i] = samples[i];
            Node a = GetNode(points[0]), b = GetNode(points[points.Length - 1]);
            points[0] = a.Position; points[points.Length - 1] = b.Position;
            var road = new Road(id, a.Id, b.Id, source, width, oneWay, points, uniqueContribution);
            Roads.Add(road);
            for (int lane = 0; lane < lanesPerDirection; lane++)
            {
                float offset = source == Source.LegacyAxis || source == Source.LegacyCurve || source == Source.Regional
                    ? 3.5f + lane * 3.4f : (lane + .5f) * 3.4f;
                Lanes.Add(new Lane(id + ":f:" + lane, id, a.Id, b.Id, Offset(points, true, offset)));
                if (!oneWay) Lanes.Add(new Lane(id + ":r:" + lane, id, b.Id, a.Id, Offset(points, false, offset)));
            }
        }
    }

    private static string Number(float value) => (value == 0f ? 0f : value).ToString("R", CultureInfo.InvariantCulture);
    public static string NodeId(Vector3 point)
    {
        point = Canonical(point);
        return "p5a2:node:" + Number(point.x) + ":" + Number(point.z);
    }
    private static Vector3 Canonical(Vector3 p)
    {
        float x = Mathf.Round(p.x / 1000f) * 1000f, z = Mathf.Round(p.z / 1000f) * 1000f;
        if (Mathf.Abs(p.x - x) < .001f) p.x = x;
        if (Mathf.Abs(p.z - z) < .001f) p.z = z;
        p.y = NeonOpenWorldRoads.RoadHeight;
        return p;
    }
    private static Vector3[] Offset(Vector3[] points, bool forward, float offset)
    {
        var result = new Vector3[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            int a = Mathf.Max(0, i - 1), b = Mathf.Min(points.Length - 1, i + 1);
            Vector3 before = points[forward ? a : points.Length - 1 - a];
            Vector3 after = points[forward ? b : points.Length - 1 - b];
            Vector3 tangent = after - before; tangent.y = 0f; tangent.Normalize();
            Vector3 right = new Vector3(tangent.z, 0f, -tangent.x);
            result[i] = points[forward ? i : points.Length - 1 - i] + right * offset;
        }
        return result;
    }
    private static Vector3 Position(float x, float z) => new Vector3(x, NeonOpenWorldRoads.RoadHeight, z);

    /// <summary>Construct a fresh, read-only partial inventory on request.</summary>
    public static Graph Build()
    {
        var composer = new Composer();
        var portPoints = new List<Vector3>();
        foreach (var node in NeonPhase5AIntegration.PilotNetwork.Nodes)
            if (node.Kind == NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort) portPoints.Add(Canonical(node.Position));
        foreach (var road in NeonPhase5A2RegionalRoads.Roads)
        { portPoints.Add(Canonical(road.Centerline[0])); portPoints.Add(Canonical(road.Centerline[road.Centerline.Count - 1])); }
        portPoints.Add(Position(1500f, 1000f)); portPoints.Add(Position(1000f, 1500f));
        for (int line = -4000; line <= 4000; line += 1000)
        {
            MakeAxis(composer, line, true, portPoints);
            MakeAxis(composer, line, false, portPoints);
        }
        var pilot = NeonPhase5AIntegration.PilotNetwork;
        var pilotPorts = new HashSet<string>();
        foreach (var node in pilot.Nodes) if (node.Kind == NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort) pilotPorts.Add(node.Id);
        foreach (var road in pilot.Roads)
        {
            float trim = (pilotPorts.Contains(road.StartNodeId) ? 7f : 0f) + (pilotPorts.Contains(road.EndNodeId) ? 7f : 0f);
            composer.Add(road.Id, Source.Pilot, road.Width, road.OneWay, road.LanesPerDirection, road.Centerline, Mathf.Max(0f, road.Length - trim));
        }
        foreach (var road in NeonPhase5A2RegionalRoads.Roads)
            composer.Add(road.Id, Source.Regional, NeonPhase5A2RegionalRoads.Width, false, 1, road.Centerline, road.NewCenterlineLength);
        var curve = new Vector3[129];
        for (int i = 0; i < curve.Length; i++)
        {
            float angle = -Mathf.PI * .5f - i * (Mathf.PI * .5f / 128f);
            curve[i] = Position(1500f + Mathf.Cos(angle) * 500f, 1500f + Mathf.Sin(angle) * 500f);
        }
        curve[0] = Position(1500f, 1000f); curve[128] = Position(1000f, 1500f);
        float uniqueCurve = 500f * (Mathf.PI * .5f - 2f * Mathf.Acos((500f - 7f) / 500f));
        composer.Add("p5a2:legacy:curve:6:6", Source.LegacyCurve, 14f, false, 1, curve, uniqueCurve);
        var gaps = new List<Gap> {
            new Gap("p5a2:workshop:vertical", Position(0f,-60f), Position(0f,70f), "Original workshop road occupies excluded generator surface; not modelled in this partial graph."),
            new Gap("p5a2:workshop:horizontal", Position(-93f,0f), Position(93f,0f), "Workshop reserve excludes this generator surface; original road and bypass are not modelled.")
        };
        return new Graph(composer.Nodes, composer.Roads, composer.Lanes, gaps);
    }

    private static void MakeAxis(Composer composer, int line, bool vertical, List<Vector3> ports)
    {
        var cuts = new List<float>();
        for (int coordinate = -5000; coordinate <= 5000; coordinate += 1000) cuts.Add(coordinate);
        foreach (Vector3 p in ports)
        {
            float across = vertical ? p.x : p.z, along = vertical ? p.z : p.x;
            if (Mathf.Abs(across - line) < .001f && along >= -5000f && along <= 5000f) cuts.Add(along);
        }
        if (line == 0) { cuts.Add(vertical ? -60f : -93f); cuts.Add(vertical ? 70f : 93f); }
        cuts.Sort();
        for (int i = 1; i < cuts.Count; i++)
        {
            float a = cuts[i - 1], b = cuts[i];
            if (Mathf.Abs(b - a) < .001f) continue;
            if (line == 0 && (vertical ? a >= -60f && b <= 70f : a >= -93f && b <= 93f)) continue;
            Vector3 start = vertical ? Position(line, a) : Position(a, line);
            Vector3 end = vertical ? Position(line, b) : Position(b, line);
            string id = "p5a2:axis:" + (vertical ? "v:" : "h:") + line.ToString(CultureInfo.InvariantCulture) + ":" + Number(a) + ":" + Number(b);
            composer.Add(id, Source.LegacyAxis, NeonOpenWorldRoads.RoadWidth, false, 1, new[] { start, end });
        }
    }
}