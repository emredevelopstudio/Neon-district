using System.Collections.Generic;
using UnityEngine;

// Collects flat, vertex-coloured map geometry in world X/Z metres. All lists
// are reused, so a rebuild after a zoom step does not allocate once warmed up.
internal sealed class NeonMapMeshBuilder
{
    private readonly List<Vector3> vertices;
    private readonly List<Color32> colors;
    private readonly List<int> indices;
    internal Color32 color = new Color32(255, 255, 255, 255);

    private const int MaximumSides = 32;
    private static readonly Vector2[][] circles = new Vector2[MaximumSides + 1][];

    internal NeonMapMeshBuilder(int capacity)
    {
        vertices = new List<Vector3>(capacity);
        colors = new List<Color32>(capacity);
        indices = new List<int>(capacity * 3);
    }

    internal int VertexCount => vertices.Count;
    internal void Clear() { vertices.Clear(); colors.Clear(); indices.Clear(); }

    internal void Upload(Mesh mesh)
    {
        mesh.Clear(true);
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(indices, 0, false);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 40000f);
    }

    private int Vertex(Vector2 p) => Vertex(p, color);
    private int Vertex(Vector2 p, Color32 tint)
    { vertices.Add(new Vector3(p.x, p.y, 0f)); colors.Add(tint); return vertices.Count - 1; }

    private void Index(int a, int b, int c) { indices.Add(a); indices.Add(b); indices.Add(c); }

    internal void Triangle(Vector2 a, Vector2 b, Vector2 c) { Index(Vertex(a), Vertex(b), Vertex(c)); }
    internal void Triangle(Vector2 a, Vector2 b, Vector2 c, Color32 ca, Color32 cb, Color32 cc)
    { Index(Vertex(a, ca), Vertex(b, cb), Vertex(c, cc)); }
    internal void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    { int i = Vertex(a); Vertex(b); Vertex(c); Vertex(d); Index(i, i + 1, i + 2); Index(i, i + 2, i + 3); }
    internal void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 ca, Color32 cb, Color32 cc, Color32 cd)
    { int i = Vertex(a, ca); Vertex(b, cb); Vertex(c, cc); Vertex(d, cd); Index(i, i + 1, i + 2); Index(i, i + 2, i + 3); }
    internal void Rectangle(Rect r)
    { Quad(new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMin)); }
    internal void Triangles(IReadOnlyList<Vector2> triangles)
    { for (int i = 0; i + 2 < triangles.Count; i += 3) Triangle(triangles[i], triangles[i + 1], triangles[i + 2]); }

    private static Vector2[] Circle(int sides)
    {
        if (circles[sides] != null) return circles[sides];
        var points = new Vector2[sides];
        for (int i = 0; i < sides; i++)
        { float angle = i * Mathf.PI * 2f / sides; points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)); }
        return circles[sides] = points;
    }

    internal void Disc(Vector2 centre, float radius, int sides)
    {
        Vector2[] circle = Circle(Mathf.Clamp(sides, 6, MaximumSides));
        int first = Vertex(centre + circle[0] * radius);
        for (int i = 1; i < circle.Length; i++)
        {
            Vertex(centre + circle[i] * radius);
            if (i > 1) Index(first, first + i - 1, first + i);
        }
    }

    // Enough corners that a round join or cap still looks round on screen.
    internal static int SidesFor(float radiusPixels) => Mathf.Clamp(Mathf.CeilToInt(6f + radiusPixels * 1.6f), 8, 28);

    internal void Segment(Vector2 a, Vector2 b, float half)
    {
        Vector2 direction = b - a;
        float length = direction.magnitude;
        if (length < .0001f) return;
        Vector2 n = new Vector2(-direction.y, direction.x) * (half / length);
        Quad(a + n, b + n, b - n, a - n);
    }

    // Continuous strip: gentle bends share mitred vertices, sharp corners and
    // both ends are closed by a disc. Colours must be opaque (discs overlap).
    internal void Stroke(Vector2[] p, int count, bool closed, float half, int sides)
    {
        if (count < 2 || half <= 0f) return;
        int previousLeft = -1, previousRight = -1;
        Vector2 incoming = closed ? Direction(p[count - 2], p[count - 1]) : Vector2.zero;
        for (int i = 0; i < count; i++)
        {
            Vector2 outgoing = i + 1 < count ? Direction(p[i], p[i + 1]) : closed ? Direction(p[0], p[1]) : incoming;
            if (incoming == Vector2.zero) incoming = outgoing;
            if (outgoing == Vector2.zero) outgoing = incoming;
            float cosine = Vector2.Dot(incoming, outgoing);
            if (cosine > .82f)
            {
                Vector2 tangent = (incoming + outgoing).normalized;
                Vector2 offset = new Vector2(-tangent.y, tangent.x) * (half / Mathf.Max(.5f, Vector2.Dot(tangent, outgoing)));
                int left = Vertex(p[i] + offset), right = Vertex(p[i] - offset);
                if (previousLeft >= 0) { Index(previousLeft, left, right); Index(previousLeft, right, previousRight); }
                previousLeft = left; previousRight = right;
            }
            else
            {
                Vector2 before = new Vector2(-incoming.y, incoming.x) * half, after = new Vector2(-outgoing.y, outgoing.x) * half;
                if (previousLeft >= 0)
                {
                    int left = Vertex(p[i] + before), right = Vertex(p[i] - before);
                    Index(previousLeft, left, right); Index(previousLeft, right, previousRight);
                }
                Disc(p[i], half, sides);
                previousLeft = Vertex(p[i] + after); previousRight = Vertex(p[i] - after);
            }
            incoming = outgoing;
        }
        if (closed) return;
        Disc(p[0], half, sides); Disc(p[count - 1], half, sides);
    }

    // The pattern continues across the vertices of the line.
    internal void Dashes(Vector2[] p, int count, float half, float dash, float gap)
    {
        float period = dash + gap, travelled = 0f;
        if (period < .01f) return;
        for (int i = 1; i < count; i++)
        {
            Vector2 a = p[i - 1], b = p[i];
            float length = Vector2.Distance(a, b);
            if (length < .001f) continue;
            Vector2 direction = (b - a) / length;
            for (float t = -(travelled % period); t < length; t += period)
            {
                float from = Mathf.Max(0f, t), to = Mathf.Min(length, t + dash);
                if (to > from) Segment(a + direction * from, a + direction * to, half);
            }
            travelled += length;
        }
    }

    internal static Vector2 Direction(Vector2 a, Vector2 b)
    {
        Vector2 d = b - a;
        float length = d.magnitude;
        return length < .0001f ? Vector2.zero : d / length;
    }

    // Douglas-Peucker without recursion; keeps every real bend within tolerance.
    private static bool[] keep = new bool[1024];
    private static readonly Stack<Vector2Int> ranges = new Stack<Vector2Int>(64);
    internal static int Simplify(IReadOnlyList<Vector2> source, float tolerance, ref Vector2[] result)
    {
        int count = source.Count;
        if (result == null || result.Length < count) result = new Vector2[Mathf.Max(count, 64)];
        if (count < 3) { for (int i = 0; i < count; i++) result[i] = source[i]; return count; }
        if (keep.Length < count) keep = new bool[count * 2];
        System.Array.Clear(keep, 0, count);
        keep[0] = keep[count - 1] = true;
        float limit = tolerance * tolerance;
        ranges.Clear(); ranges.Push(new Vector2Int(0, count - 1));
        while (ranges.Count > 0)
        {
            Vector2Int range = ranges.Pop();
            Vector2 a = source[range.x], d = source[range.y] - a;
            float squared = d.sqrMagnitude, worst = limit; int split = -1;
            for (int i = range.x + 1; i < range.y; i++)
            {
                Vector2 q = source[i] - a;
                float t = squared > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q, d) / squared) : 0f;
                float distance = (q - d * t).sqrMagnitude;
                if (distance > worst) { worst = distance; split = i; }
            }
            if (split < 0) continue;
            keep[split] = true;
            ranges.Push(new Vector2Int(range.x, split)); ranges.Push(new Vector2Int(split, range.y));
        }
        int n = 0;
        for (int i = 0; i < count; i++)
        {
            if (!keep[i]) continue;
            Vector2 point = source[i];
            if (n > 0 && i < count - 1 && (point - result[n - 1]).sqrMagnitude < .0004f) continue;
            result[n++] = point;
        }
        return n;
    }
}
