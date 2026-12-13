using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Phase 5A surface generator for isolated tests and the streamed pilot chunk.
/// Positions are world-space metres and the caller owns the returned root.
/// </summary>
public static class NeonPhase5ARoadMeshes
{
    private const float PavementWidth = 2f;
    private const float PavementHeight = .10f;
    private const float EndClearance = 4f;
    private const float PaintHeight = .003f;

    private sealed class Arm
    {
        public NeonPhase5ARoadNetwork.Road Road;
        public bool Start;
        public Vector3 Direction;
        public float Cut;
        public Vector3 Left, Right;
        public readonly List<Vector3> Envelope = new List<Vector3>();
    }

    private sealed class Surface
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector2> UV = new List<Vector2>();
        public readonly List<int> Triangles = new List<int>();

        public void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            int n = Vertices.Count;
            Vertices.Add(a); Vertices.Add(b); Vertices.Add(c);
            UV.Add(new Vector2(a.x / 8f, a.z / 8f));
            UV.Add(new Vector2(b.x / 8f, b.z / 8f));
            UV.Add(new Vector2(c.x / 8f, c.z / 8f));
            Triangles.Add(n); Triangles.Add(n + 1); Triangles.Add(n + 2);
        }
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Triangle(a, b, c); Triangle(c, b, d);
        }
        // Clip triangles rather than clamping vertices: the resulting mesh and
        // MeshCollider share exact edges with the four existing 14 m roads.
        public void ClipPilotInterior()
        {
            var result = new Surface();
            for (int i = 0; i < Triangles.Count; i += 3)
            {
                var polygon = new List<Vector3> { Vertices[Triangles[i]], Vertices[Triangles[i + 1]], Vertices[Triangles[i + 2]] };
                polygon = Clip(polygon, 1007f, true, true);
                polygon = Clip(polygon, 1993f, true, false);
                polygon = Clip(polygon, 7f, false, true);
                polygon = Clip(polygon, 993f, false, false);
                for (int j = 1; j + 1 < polygon.Count; j++)
                    if (Vector3.Cross(polygon[j] - polygon[0], polygon[j + 1] - polygon[0]).sqrMagnitude > 1e-10f)
                        result.Triangle(polygon[0], polygon[j], polygon[j + 1]);
            }
            Vertices.Clear(); Vertices.AddRange(result.Vertices);
            UV.Clear(); UV.AddRange(result.UV);
            Triangles.Clear(); Triangles.AddRange(result.Triangles);
        }
        private static List<Vector3> Clip(List<Vector3> points, float edge, bool xAxis, bool keepGreater)
        {
            var result = new List<Vector3>();
            if (points.Count == 0) return result;
            Vector3 previous = points[points.Count - 1];
            float pv = xAxis ? previous.x : previous.z;
            foreach (Vector3 current in points)
            {
                float cv = xAxis ? current.x : current.z;
                bool pin = keepGreater ? pv >= edge : pv <= edge;
                bool cin = keepGreater ? cv >= edge : cv <= edge;
                if (pin != cin)
                {
                    Vector3 hit = Vector3.Lerp(previous, current, (edge - pv) / (cv - pv));
                    if (xAxis) hit.x = edge; else hit.z = edge;
                    result.Add(hit);
                }
                if (cin) result.Add(current);
                previous = current; pv = cv;
            }
            return result;
        }
        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = Vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(Vertices); mesh.SetUVs(0, UV); mesh.SetTriangles(Triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>
    /// Builds one combined road collider, one combined pavement collider and
    /// optional paint. Destroy the returned root to release its generated meshes.
    /// Requires an untransformed parent. Clipping joins the pilot network to the
    /// existing boundary roads; without clipping, border ports remain open ends.
    /// </summary>
    public static GameObject Build(NeonPhase5ARoadNetwork.Network network, Transform parent,
        Material asphalt, Material pavement, Material marking, bool clipToLegacyRoads = false)
    {
        asphalt = NeonRoadSurface.Shared;
        if (network == null || parent == null || pavement == null)
            throw new ArgumentNullException("A network, parent, asphalt and pavement are required.");
        if (parent.position != Vector3.zero || parent.rotation != Quaternion.identity || parent.lossyScale != Vector3.one)
            throw new ArgumentException("The isolated road parent must have an identity world transform.");

        var armsByNode = new Dictionary<string, List<Arm>>();
        foreach (var node in network.Nodes) armsByNode.Add(node.Id, new List<Arm>());
        foreach (var road in network.Roads)
        {
            if (road.Centerline.Count < 2) throw new InvalidOperationException("Road has fewer than two samples: " + road.Id);
            var first = road.Centerline[1] - road.Centerline[0];
            var last = road.Centerline[road.Centerline.Count - 2] - road.Centerline[road.Centerline.Count - 1];
            first.y = last.y = 0f;
            if (first.sqrMagnitude < .0001f || last.sqrMagnitude < .0001f)
                throw new InvalidOperationException("Road has a degenerate endpoint: " + road.Id);
            armsByNode[road.StartNodeId].Add(new Arm { Road = road, Start = true, Direction = first.normalized });
            armsByNode[road.EndNodeId].Add(new Arm { Road = road, Start = false, Direction = last.normalized });
        }

        // A sufficiently long cut separates adjacent arm cross-sections even
        // at acute intersections. Reject unfit networks rather than silently
        // constructing a visibly disconnected or overlapping junction.
        foreach (var pair in armsByNode)
        {
            List<Arm> arms = pair.Value;
            if (arms.Count < 2) continue;
            float cut = 0f;
            for (int i = 0; i < arms.Count; i++) for (int j = i + 1; j < arms.Count; j++)
            {
                float angle = Vector3.Angle(arms[i].Direction, arms[j].Direction) * Mathf.Deg2Rad;
                if (angle < .08f) throw new InvalidOperationException("Nearly parallel arms at " + pair.Key);
                float needed = Mathf.Max(arms[i].Road.Width, arms[j].Road.Width) * .5f / Mathf.Tan(angle * .5f);
                cut = Mathf.Max(cut, needed * 1.2f + 1f);
            }
            foreach (Arm arm in arms) cut = Mathf.Max(cut, arm.Road.Width * 1.35f);
            foreach (Arm arm in arms) arm.Cut = cut;
        }

        var roadSurface = new Surface();
        var pavementSurface = new Surface();
        var paintSurface = new Surface();
        foreach (var road in network.Roads)
        {
            Arm start = FindArm(armsByNode[road.StartNodeId], road, true);
            Arm end = FindArm(armsByNode[road.EndNodeId], road, false);
            if (start.Cut + end.Cut >= road.Length - 2f)
                throw new InvalidOperationException("Junctions leave no road between endpoints: " + road.Id);
            List<Vector3> path = Slice(road.Centerline, start.Cut, road.Length - end.Cut);
            AddRoad(roadSurface, path, road.Width, out start.Left, out start.Right, out end.Left, out end.Right);
            if (start.Cut > 0f) AddEnvelope(start, Slice(road.Centerline, 0f, start.Cut));
            if (end.Cut > 0f) AddEnvelope(end, Slice(road.Centerline, road.Length - end.Cut, road.Length));

            // Leave the junction area open to traffic and pedestrians. These
            // are disconnected sidewalk pieces, not a pedestrian routing graph.
            if (road.Kind != NeonPhase5ARoadNetwork.RoadKind.Roundabout && road.Length - start.Cut - end.Cut > EndClearance * 2f + 1f)
            {
                List<Vector3> walk = Slice(road.Centerline, start.Cut + EndClearance, road.Length - end.Cut - EndClearance);
                AddPavement(pavementSurface, walk, road.Width);
            }
            if (marking != null && road.Kind != NeonPhase5ARoadNetwork.RoadKind.Roundabout)
                AddPaint(paintSurface, path, road.LanesPerDirection, clipToLegacyRoads);
        }
        foreach (var node in network.Nodes)
        {
            var arms = armsByNode[node.Id];
            if (arms.Count < 2) continue;
            AddJunction(roadSurface, node.Position, arms, node.Id);
        }

        if (clipToLegacyRoads)
        {
            roadSurface.ClipPilotInterior();
            pavementSurface.ClipPilotInterior();
            paintSurface.ClipPilotInterior();
        }
        var root = new GameObject(clipToLegacyRoads ? "Phase 5A streamed road network" : "Phase 5A isolated road network");
        root.transform.SetParent(parent, false);
        var owner = root.AddComponent<NeonPhase5ARoadMeshOwner>();
        try
        {
            Create(root.transform, "Phase 5A road surface", roadSurface.Build("Phase 5A roads"), asphalt, true, owner);
            Create(root.transform, "Phase 5A sidewalks", pavementSurface.Build("Phase 5A sidewalks"), pavement, true, owner);
            if (marking != null) Create(root.transform, "Phase 5A markings", paintSurface.Build("Phase 5A markings"), marking, false, owner);
            return root;
        }
        catch { if (Application.isPlaying) UnityEngine.Object.Destroy(root); else UnityEngine.Object.DestroyImmediate(root); throw; }
    }

    private static Arm FindArm(List<Arm> arms, NeonPhase5ARoadNetwork.Road road, bool start)
    {
        foreach (Arm arm in arms) if (arm.Road == road && arm.Start == start) return arm;
        throw new InvalidOperationException("Missing road endpoint: " + road.Id);
    }

    private static List<Vector3> Slice(IReadOnlyList<Vector3> points, float from, float to)
    {
        var result = new List<Vector3>();
        float length = 0f;
        for (int i = 1; i < points.Count; i++)
        {
            float segment = Vector3.Distance(points[i - 1], points[i]);
            if (segment < .0001f) throw new InvalidOperationException("Degenerate centerline segment.");
            float next = length + segment;
            if (result.Count == 0 && length <= from && from <= next) result.Add(Vector3.Lerp(points[i - 1], points[i], (from - length) / segment));
            if (next > from + .0001f && next < to - .0001f) result.Add(points[i]);
            if (length < to && to <= next + .0001f)
            {
                result.Add(Vector3.Lerp(points[i - 1], points[i], Mathf.Clamp01((to - length) / segment)));
                break;
            }
            length = next;
        }
        if (result.Count < 2) throw new InvalidOperationException("Unable to trim road centerline.");
        return result;
    }

    private static Vector3 Right(List<Vector3> path, int i)
    {
        Vector3 delta = path[Mathf.Min(path.Count - 1, i + 1)] - path[Mathf.Max(0, i - 1)];
        delta.y = 0f;
        delta.Normalize();
        return new Vector3(delta.z, 0f, -delta.x);
    }

    private static void AddRoad(Surface surface, List<Vector3> path, float width,
        out Vector3 startLeft, out Vector3 startRight, out Vector3 endLeft, out Vector3 endRight)
    {
        Vector3[] left = new Vector3[path.Count], right = new Vector3[path.Count];
        for (int i = 0; i < path.Count; i++)
        {
            Vector3 side = Right(path, i) * (width * .5f);
            left[i] = path[i] - side; right[i] = path[i] + side;
        }
        for (int i = 1; i < path.Count; i++) surface.Quad(left[i - 1], left[i], right[i - 1], right[i]);
        startLeft = left[0]; startRight = right[0]; endLeft = left[path.Count - 1]; endRight = right[path.Count - 1];
    }

    private static void AddEnvelope(Arm arm, List<Vector3> path)
    {
        for (int i = 0; i < path.Count; i++)
        {
            // The exact mouth belongs to the adjoining road and is inserted
            // separately; use only interior corridor samples here.
            if ((arm.Start && i == path.Count - 1) || (!arm.Start && i == 0)) continue;
            Vector3 side = Right(path, i) * (arm.Road.Width * .5f);
            arm.Envelope.Add(path[i] - side); arm.Envelope.Add(path[i] + side);
        }
    }

    private static float Cross(Vector3 a, Vector3 b, Vector3 c) =>
        (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);

    private static List<Vector3> ConvexHull(List<Vector3> points)
    {
        points.Sort((a, b) => { int x = a.x.CompareTo(b.x); return x != 0 ? x : a.z.CompareTo(b.z); });
        var hull = new List<Vector3>();
        foreach (Vector3 p in points)
        {
            while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= .0001f) hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }
        int lower = hull.Count;
        for (int i = points.Count - 2; i >= 0; i--)
        {
            Vector3 p = points[i];
            while (hull.Count > lower && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= .0001f) hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }
        if (hull.Count > 1) hull.RemoveAt(hull.Count - 1);
        return hull;
    }

    private static void AddJunction(Surface surface, Vector3 center, List<Arm> arms, string id)
    {
        var points = new List<Vector3>();
        float cornerRadius = 0f;
        foreach (Arm arm in arms)
        {
            points.Add(arm.Left); points.Add(arm.Right);
            points.AddRange(arm.Envelope);
            cornerRadius = Mathf.Max(cornerRadius, arm.Road.Width * .5f);
        }
        // Fill the entire cut-away carriageway, including the full width at
        // the node. The convex envelope avoids an uncovered inside bend.
        for (int i = 0; i < 24; i++)
        {
            float angle = i * Mathf.PI * 2f / 24f;
            points.Add(center + new Vector3(Mathf.Cos(angle) * cornerRadius, 0f, Mathf.Sin(angle) * cornerRadius));
        }
        List<Vector3> rim = ConvexHull(points);
        if (rim.Count < 3) throw new InvalidOperationException("Degenerate junction polygon: " + id);
        // Each road cross-section must appear as one edge of the fan polygon.
        foreach (Arm arm in arms)
        {
            int a = rim.IndexOf(arm.Left), b = rim.IndexOf(arm.Right);
            if ((a + 1) % rim.Count != b && (b + 1) % rim.Count != a)
                throw new InvalidOperationException("Road mouths overlap at junction: " + id);
        }
        for (int i = 0; i < rim.Count; i++)
        {
            Vector3 a = rim[i], b = rim[(i + 1) % rim.Count];
            float cross = (a.x - center.x) * (b.z - center.z) - (a.z - center.z) * (b.x - center.x);
            if (cross <= .0001f) throw new InvalidOperationException("Invalid junction polygon: " + id);
            surface.Triangle(center, b, a);
        }
    }

    private static void AddPavement(Surface surface, List<Vector3> path, float width)
    {
        for (int i = 1; i < path.Count; i++)
        {
            Vector3 r0 = Right(path, i - 1), r1 = Right(path, i);
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 a = path[i - 1] + r0 * side * (width * .5f);
                Vector3 b = path[i] + r1 * side * (width * .5f);
                Vector3 c = a + r0 * side * PavementWidth;
                Vector3 d = b + r1 * side * PavementWidth;
                Vector3 up = Vector3.up * PavementHeight;
                if (side > 0) surface.Quad(a + up, b + up, c + up, d + up);
                else surface.Quad(c + up, d + up, a + up, b + up);
                // Vertical curb edge; reverse winding on the opposite side.
                if (side > 0) surface.Quad(a, b, a + up, b + up);
                else surface.Quad(b, a, b + up, a + up);
            }
        }
    }

    private static void AddPaint(Surface surface, List<Vector3> path, int lanesPerDirection, bool clipToLegacyRoads)
    {
        float total = 0f;
        for (int i = 1; i < path.Count; i++) total += Vector3.Distance(path[i - 1], path[i]);
        for (float d = 4f; d + 4f < total - 4f; d += 12f)
        {
            var dash = Slice(path, d, d + 4f);
            if (clipToLegacyRoads && (NeonPhase5AIntegration.NearPort(dash[0], 20f) ||
                NeonPhase5AIntegration.NearPort(dash[dash.Count - 1], 20f))) continue;
            for (int line = -(lanesPerDirection - 1); line <= lanesPerDirection - 1; line++)
            {
                float offset = line * NeonPhase5ARoadNetwork.LaneWidth;
                for (int i = 1; i < dash.Count; i++)
                {
                    Vector3 r0 = Right(dash, i - 1), r1 = Right(dash, i);
                    Vector3 a = dash[i - 1] + Vector3.up * PaintHeight + r0 * (offset - .075f);
                    Vector3 b = dash[i] + Vector3.up * PaintHeight + r1 * (offset - .075f);
                    Vector3 c = dash[i - 1] + Vector3.up * PaintHeight + r0 * (offset + .075f);
                    Vector3 e = dash[i] + Vector3.up * PaintHeight + r1 * (offset + .075f);
                    surface.Quad(a, b, c, e);
                }
            }
        }
    }

    private static void Create(Transform root, string name, Mesh mesh, Material material, bool collider, NeonPhase5ARoadMeshOwner owner)
    {
        owner.Own(mesh);
        var child = new GameObject(name); child.transform.SetParent(root, false);
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        child.AddComponent<MeshRenderer>().sharedMaterial = material;
        if (collider && mesh.vertexCount > 0) child.AddComponent<MeshCollider>().sharedMesh = mesh;
    }
}

public sealed class NeonPhase5ARoadMeshOwner : MonoBehaviour
{
    private readonly List<Mesh> meshes = new List<Mesh>();
    public void Own(Mesh mesh) { meshes.Add(mesh); }
    private void OnDestroy()
    {
        foreach (Mesh mesh in meshes)
            if (mesh != null) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
        meshes.Clear();
    }
}
