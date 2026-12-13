using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Opt-in building block for an offline or diagnostic LOD bake. Nothing calls
// this automatically and it never changes the source mesh. It only accepts a
// planar, axis-aligned, single-material mesh with affine UVs and rectangular
// boundaries. On any unsupported input it returns false, so the caller can
// keep the exact original geometry rather than silently damaging a facade.
public static class NeonPhase44PlanarWallReducer
{
    private const float Snap = 10000f;
    private const float Epsilon = .0002f;

    private struct Edge : IEquatable<Edge>
    {
        public readonly int a, b;
        public Edge(int x, int y) { a = Math.Min(x, y); b = Math.Max(x, y); }
        public bool Equals(Edge other) => a == other.a && b == other.b;
        public override bool Equals(object value) => value is Edge other && Equals(other);
        public override int GetHashCode() => unchecked((a * 397) ^ b);
    }

    private struct PositionKey : IEquatable<PositionKey>
    {
        public readonly int x, y;
        public PositionKey(Vector3 v) { x = Mathf.RoundToInt(v.x * Snap); y = Mathf.RoundToInt(v.y * Snap); }
        public Vector2 Position => new Vector2(x / Snap, y / Snap);
        public bool Equals(PositionKey other) => x == other.x && y == other.y;
        public override bool Equals(object value) => value is PositionKey other && Equals(other);
        public override int GetHashCode() => unchecked((x * 397) ^ y);
    }

    public static bool TryReduce(Mesh source, out Mesh reduced, out string reason)
    {
        reduced = null;
        reason = "unsupported mesh";
        if (source == null || !source.isReadable || source.subMeshCount != 1 ||
            source.GetTopology(0) != MeshTopology.Triangles)
        { reason = "missing, unreadable or non-single-triangle-submesh"; return false; }
        Vector3[] vertices = source.vertices, normals = source.normals;
        Vector2[] uv = source.uv;
        int[] triangles = source.GetTriangles(0);
        if (vertices.Length < 4 || vertices.Length != normals.Length || vertices.Length != uv.Length ||
            triangles.Length < 6 || triangles.Length % 3 != 0)
        { reason = "incomplete vertex attributes or triangles"; return false; }
        if (source.colors.Length != 0 || source.boneWeights.Length != 0 || source.uv2.Length != 0)
        { reason = "extra vertex attributes would be lost"; return false; }
        float plane = vertices[0].z;
        Vector3 normal = normals[0].normalized;
        if (Mathf.Abs(normal.z) < .999f)
        { reason = "not an XY-plane wall"; return false; }
        for (int i = 0; i < vertices.Length; i++)
            if (Mathf.Abs(vertices[i].z - plane) > Epsilon || normals[i].sqrMagnitude < .9f ||
                Vector3.Dot(normals[i].normalized, normal) < .999f)
            { reason = "nonplanar or mixed normals"; return false; }

        // One nondegenerate triangle defines the candidate affine UV mapping.
        int ia = -1, ib = -1, ic = -1;
        float determinant = 0f;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            ia = triangles[i]; ib = triangles[i + 1]; ic = triangles[i + 2];
            if (ia < 0 || ib < 0 || ic < 0 || ia >= vertices.Length || ib >= vertices.Length || ic >= vertices.Length)
            { reason = "triangle index outside vertex array"; return false; }
            Vector3 a = vertices[ia], b = vertices[ib], c = vertices[ic];
            determinant = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
            if (Mathf.Abs(determinant) > 1e-8f) break;
        }
        if (Mathf.Abs(determinant) <= 1e-8f)
        { reason = "degenerate planar geometry"; return false; }
        Vector2 origin = new Vector2(vertices[ia].x, vertices[ia].y);
        Vector2 db = new Vector2(vertices[ib].x, vertices[ib].y) - origin;
        Vector2 dc = new Vector2(vertices[ic].x, vertices[ic].y) - origin;
        Vector2 baseUV = uv[ia], ub = uv[ib] - baseUV, uc = uv[ic] - baseUV;
        Vector2 Map(Vector2 point)
        {
            Vector2 d = point - origin;
            float b = (d.x * dc.y - d.y * dc.x) / determinant;
            float c = (db.x * d.y - db.y * d.x) / determinant;
            return baseUV + b * ub + c * uc;
        }
        for (int i = 0; i < vertices.Length; i++)
            if ((Map(new Vector2(vertices[i].x, vertices[i].y)) - uv[i]).sqrMagnitude > 1e-6f)
            { reason = "UVs are not globally affine"; return false; }

        var indexByPosition = new Dictionary<PositionKey, int>();
        var points = new List<PositionKey>();
        int[] welded = new int[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            var key = new PositionKey(vertices[i]);
            if (!indexByPosition.TryGetValue(key, out int index))
            { index = points.Count; points.Add(key); indexByPosition.Add(key, index); }
            welded[i] = index;
        }
        var edgeCounts = new Dictionary<Edge, int>();
        void CountEdge(int a, int b)
        {
            var edge = new Edge(a, b);
            edgeCounts.TryGetValue(edge, out int count);
            edgeCounts[edge] = count + 1;
        }
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int a = welded[triangles[i]], b = welded[triangles[i + 1]], c = welded[triangles[i + 2]];
            if (a == b || b == c || a == c) { reason = "degenerate welded triangle"; return false; }
            CountEdge(a, b); CountEdge(b, c); CountEdge(c, a);
        }
        var neighbours = new Dictionary<int, List<int>>();
        void AddNeighbour(int a, int b)
        {
            if (!neighbours.TryGetValue(a, out var list)) neighbours.Add(a, list = new List<int>());
            list.Add(b);
        }
        foreach (var pair in edgeCounts)
        {
            if (pair.Value > 2) { reason = "non-manifold overlapping edges"; return false; }
            if (pair.Value != 1) continue;
            PositionKey a = points[pair.Key.a], b = points[pair.Key.b];
            if (a.x != b.x && a.y != b.y) { reason = "non-rectangular boundary"; return false; }
            AddNeighbour(pair.Key.a, pair.Key.b); AddNeighbour(pair.Key.b, pair.Key.a);
        }
        if (neighbours.Count < 4) { reason = "missing boundary"; return false; }
        var xValues = new SortedSet<int>(); var yValues = new SortedSet<int>();
        foreach (var pair in neighbours)
        {
            if (pair.Value.Count != 2) { reason = "boundary is not closed"; return false; }
            PositionKey at = points[pair.Key], first = points[pair.Value[0]], second = points[pair.Value[1]];
            bool firstHorizontal = at.y == first.y, secondHorizontal = at.y == second.y;
            if (firstHorizontal != secondHorizontal) { xValues.Add(at.x); yValues.Add(at.y); }
        }
        if (xValues.Count < 2 || yValues.Count < 2 || xValues.Count * yValues.Count > 256)
        { reason = "unexpected boundary complexity"; return false; }
        var xs = new List<int>(xValues); var ys = new List<int>(yValues);
        var outputVertices = new List<Vector3>(); var outputNormals = new List<Vector3>();
        var outputUV = new List<Vector2>(); var outputTriangles = new List<int>();
        bool Contains(Vector2 p)
        {
            for (int t = 0; t < triangles.Length; t += 3)
            {
                Vector3 a = vertices[triangles[t]], b = vertices[triangles[t + 1]], c = vertices[triangles[t + 2]];
                float ab = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                float bc = (c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x);
                float ca = (a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x);
                if ((ab >= -1e-6f && bc >= -1e-6f && ca >= -1e-6f) ||
                    (ab <= 1e-6f && bc <= 1e-6f && ca <= 1e-6f)) return true;
            }
            return false;
        }
        void Vertex(float x, float y)
        {
            var p = new Vector2(x, y);
            outputVertices.Add(new Vector3(x, y, plane)); outputNormals.Add(normal); outputUV.Add(Map(p));
        }
        for (int y = 0; y + 1 < ys.Count; y++) for (int x = 0; x + 1 < xs.Count; x++)
        {
            float x0 = xs[x] / Snap, x1 = xs[x + 1] / Snap, y0 = ys[y] / Snap, y1 = ys[y + 1] / Snap;
            if (!Contains(new Vector2((x0 + x1) * .5f, (y0 + y1) * .5f))) continue;
            int n = outputVertices.Count;
            Vertex(x0, y0); Vertex(x1, y0); Vertex(x1, y1); Vertex(x0, y1);
            if (normal.z > 0f)
            { outputTriangles.Add(n); outputTriangles.Add(n + 1); outputTriangles.Add(n + 2); outputTriangles.Add(n); outputTriangles.Add(n + 2); outputTriangles.Add(n + 3); }
            else
            { outputTriangles.Add(n); outputTriangles.Add(n + 2); outputTriangles.Add(n + 1); outputTriangles.Add(n); outputTriangles.Add(n + 3); outputTriangles.Add(n + 2); }
        }
        if (outputTriangles.Count == 0 || outputTriangles.Count >= triangles.Length)
        { reason = "no reduction"; return false; }
        reduced = new Mesh { name = source.name + " Phase44 planar candidate", indexFormat = outputVertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        reduced.SetVertices(outputVertices); reduced.SetNormals(outputNormals); reduced.SetUVs(0, outputUV);
        reduced.SetTriangles(outputTriangles, 0); reduced.RecalculateTangents(); reduced.RecalculateBounds();
        reason = "planar walls only; preserve original if any visual test fails";
        return true;
    }
}
