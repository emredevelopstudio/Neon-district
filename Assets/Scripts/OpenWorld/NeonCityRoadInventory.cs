using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// Read-only inventory of the existing city carriageway axes in [-1000,1000]^2.
/// These data describe the already-generated asphalt; this class generates no
/// geometry and does not modify the live world or the Phase 5A traffic graph.
/// Original workshop road, bypass and local workshop street are intentionally
/// omitted. A shared endpoint is a topological relation, not a traffic permit.
/// </summary>
public static class NeonCityRoadInventory
{
    public enum RoadClass { MainAxis, CityStreet, Infill }

    public sealed class Node
    {
        public readonly string Id;
        public readonly Vector3 Position;
        public readonly bool AtInventoryBoundary;
        internal Node(string id, Vector3 position)
        {
            Id = id; Position = position;
            AtInventoryBoundary = Mathf.Abs(position.x) == 1000f || Mathf.Abs(position.z) == 1000f;
        }
    }

    public sealed class Road
    {
        public readonly string Id, StartNodeId, EndNodeId;
        public readonly Vector3 Start, End;
        public readonly float Width;
        public readonly RoadClass Class;
        public float CenterlineLength => Vector3.Distance(Start, End);
        internal Road(string id, Node a, Node b, float width, RoadClass kind)
        { Id = id; StartNodeId = a.Id; EndNodeId = b.Id; Start = a.Position; End = b.Position; Width = width; Class = kind; }
    }

    /// <summary>
    /// One directed geometric lane. Endpoints refer to the road segment's
    /// centreline nodes for identification only: no turn or next-lane connection
    /// has been validated. Coordinates and width are metres in world space.
    /// </summary>
    public sealed class Lane
    {
        public readonly string Id, RoadId, StartNodeId, EndNodeId;
        public readonly Vector3 Start, End;
        public readonly float Width;
        public readonly int IndexFromCenter;
        public readonly bool FollowsRoadDirection;
        internal Lane(string id, Road road, bool forward, int index, float offset)
        {
            Id = id; RoadId = road.Id; FollowsRoadDirection = forward; IndexFromCenter = index;
            StartNodeId = forward ? road.StartNodeId : road.EndNodeId;
            EndNodeId = forward ? road.EndNodeId : road.StartNodeId;
            Vector3 from = forward ? road.Start : road.End, to = forward ? road.End : road.Start;
            Vector3 tangent = (to - from).normalized;
            Vector3 right = new Vector3(tangent.z, 0f, -tangent.x);
            Start = from + right * offset; End = to + right * offset;
            Width = 3.4f;
        }
    }

    public sealed class Gap
    {
        public readonly string Id, Description;
        public readonly Vector3 Start, End;
        internal Gap(string id, string description, Vector3 start, Vector3 end)
        { Id = id; Description = description; Start = start; End = end; }
    }

    public sealed class Inventory
    {
        public readonly IReadOnlyList<Node> Nodes;
        public readonly IReadOnlyList<Road> Roads;
        public readonly IReadOnlyList<Lane> Lanes;
        public readonly IReadOnlyList<Gap> Gaps;
        public bool HasValidatedTrafficRules => false;
        public string Coverage => "Partial city road and directed lane geometry for city axes and four infill streets. Lane ends are not connected across intersections. Workshop road, bypass, local workshop street, and off-boundary continuations are not modelled; no traffic manoeuvre or driveability is certified.";
        internal Inventory(List<Node> nodes, List<Road> roads, List<Lane> lanes, List<Gap> gaps)
        { Nodes = nodes.AsReadOnly(); Roads = roads.AsReadOnly(); Lanes = lanes.AsReadOnly(); Gaps = gaps.AsReadOnly(); }
    }

    private static readonly int[] Axes = { -1000, -750, -500, -250, 0, 250, 500, 750, 1000 };
    private static readonly int[] InfillNorth = { -375, 375 };
    private static readonly int[] InfillSouth = { -625, 625 };
    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static Vector3 P(int x, int z) => new Vector3(x, NeonOpenWorldRoads.RoadHeight, z);
    private static string NodeId(int x, int z) => "city1:n:" + N(x) + ":" + N(z);
    private static float AxisWidth(int axis) => Mathf.Abs(axis) == 500 ? 20f : (axis == 0 || Mathf.Abs(axis) == 1000 ? 14f : 10f);

    /// <summary>Construct a fresh deterministic snapshot, with stable IDs in world coordinates.</summary>
    public static Inventory Build()
    {
        var nodes = new List<Node>();
        var byId = new Dictionary<string, Node>(StringComparer.Ordinal);
        var roads = new List<Road>();
        Action<string, int, int, int, int, float, RoadClass> add = (id, ax, az, bx, bz, width, kind) =>
        {
            string aId = NodeId(ax, az), bId = NodeId(bx, bz);
            if (!byId.TryGetValue(aId, out Node a)) { a = new Node(aId, P(ax, az)); byId.Add(aId, a); nodes.Add(a); }
            if (!byId.TryGetValue(bId, out Node b)) { b = new Node(bId, P(bx, bz)); byId.Add(bId, b); nodes.Add(b); }
            roads.Add(new Road(id, a, b, width, kind));
        };
        foreach (int axis in Axes)
        {
            // Long north/south axes are split at the actual crossing axes.
            var vertical = new List<int>(Axes);
            if (axis == 0) { vertical.Add(-60); vertical.Add(70); }
            vertical.Sort();
            for (int i = 1; i < vertical.Count; i++)
            {
                int a = vertical[i - 1], b = vertical[i];
                if (axis == 0 && a >= -60 && b <= 70) continue;
                add("city1:v:" + N(axis) + ":" + N(a) + ":" + N(b), axis, a, axis, b,
                    AxisWidth(axis), Mathf.Abs(axis) == 500 || Mathf.Abs(axis) == 1000 || axis == 0 ? RoadClass.MainAxis : RoadClass.CityStreet);
            }
            // Horizontal roads are additionally split at the four short streets.
            var horizontal = new List<int>(Axes);
            if (axis == 250 || axis == 500) horizontal.AddRange(InfillNorth);
            if (axis == -250 || axis == -500) horizontal.AddRange(InfillSouth);
            if (axis == 0) { horizontal.Add(-93); horizontal.Add(93); }
            horizontal.Sort();
            for (int i = 1; i < horizontal.Count; i++)
            {
                int a = horizontal[i - 1], b = horizontal[i];
                if (axis == 0 && a >= -93 && b <= 93) continue;
                add("city1:h:" + N(axis) + ":" + N(a) + ":" + N(b), a, axis, b, axis,
                    AxisWidth(axis), Mathf.Abs(axis) == 500 || Mathf.Abs(axis) == 1000 || axis == 0 ? RoadClass.MainAxis : RoadClass.CityStreet);
            }
        }
        foreach (int x in InfillNorth)
            add("city1:infill:n:" + N(x), x, 250, x, 500, 10f, RoadClass.Infill);
        foreach (int x in InfillSouth)
            add("city1:infill:s:" + N(x), x, -500, x, -250, 10f, RoadClass.Infill);
        var gaps = new List<Gap> {
            new Gap("city1:gap:workshop-v", "Original workshop road is not represented; do not infer a connection.", P(0,-60), P(0,70)),
            new Gap("city1:gap:workshop-h", "Workshop reserve is excluded; the original road and bypass are not represented.", P(-93,0), P(93,0))
        };
        var lanes = new List<Lane>();
        foreach (Road road in roads)
        {
            // 20 m avenues have two 3.4 m lanes per direction; 10 m and
            // 14 m streets have one. Lane centres follow the actual city's
            // divider positions at 0 and, for avenues, +/-5 m.
            int perDirection = road.Width == 20f ? 2 : 1;
            for (int index = 0; index < perDirection; index++)
            {
                float offset = road.Width == 14f ? 3.5f : 2.5f + index * 5f;
                lanes.Add(new Lane(road.Id + ":f:" + N(index), road, true, index, offset));
                lanes.Add(new Lane(road.Id + ":r:" + N(index), road, false, index, offset));
            }
        }
        return new Inventory(nodes, roads, lanes, gaps);
    }
}
