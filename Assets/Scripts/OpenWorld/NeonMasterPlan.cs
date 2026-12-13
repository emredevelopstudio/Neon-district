using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// The authored district plan behind the world map and minimap. It is read
// from Resources/NeonMap/MasterPlan.txt, whose kilometre coordinates map
// directly onto the 7 x 7 km world: x = u * 1000 - 2000, z = v * 1000 - 4000.
// The road expansion reads these same lines to build missing, protected-site
// checked corridors; GPS and traffic consume the resulting physical roads.
public sealed class NeonMasterPlan
{
    public enum RoadClass { Residential, Service, Minor, Main, Motorway, Track }
    public enum LabelStyle { District, Major, Road, Shield }

    public sealed class Line
    {
        public RoadClass cls;
        public Vector2[] points, normals;
        public Rect bounds;
    }
    public sealed class Fill
    {
        public Color color;
        public Vector2[] triangles;
        public Rect bounds;
    }
    public sealed class Outline
    {
        public Vector2[] points;
        public Rect bounds;
        public Color color;
        public bool dashed;
    }
    public sealed class Label
    {
        public string text;
        public Vector2 position;
        public LabelStyle style;
    }
    public struct Block { public Rect rect; public float shade; }
    private sealed class Area { public string name; public Vector2[] polygon; }

    public const float MinX = NeonWorldBounds.MinX, MinZ = NeonWorldBounds.MinZ, WorldSize = NeonWorldBounds.Size;
    public const int BlockCells = 14;
    public static readonly Rect Bounds = new Rect(MinX, MinZ, WorldSize, WorldSize);
    // The drawn map: the 7 x 7 km world plus its circuit extensions (Suzuka to
    // the east, the Neon Ring precinct and the coast to the south) as one area.
    // Kilometre axes count from its south-west corner (x 0..10 km, z 0..8 km).
    public static readonly Rect Frame = Rect.MinMaxRect(-2000f, -5000f, 8000f, 3000f);

    public static readonly Color Land = new Color(.075f, .19f, .16f);
    public static readonly Color Park = new Color(.058f, .155f, .135f);
    public static readonly Color Hills = new Color(.105f, .235f, .175f);
    public static readonly Color Contour = new Color(.17f, .34f, .26f);
    public static readonly Color Urban = new Color(.082f, .13f, .16f);
    public static readonly Color Water = new Color(.045f, .285f, .345f);
    public static readonly Color Pier = new Color(.15f, .20f, .23f);
    public static readonly Color District = new Color(.18f, .72f, .66f, .85f);
    public static readonly Color Outside = new Color(.03f, .055f, .07f);

    public readonly List<Fill> Ground = new List<Fill>();   // parks, hills, built-up areas
    public readonly List<Fill> Waters = new List<Fill>();   // lakes, sea, rivers, then piers
    public readonly List<Outline> Outlines = new List<Outline>();
    public readonly List<Line> Lines = new List<Line>();
    public readonly List<Label> Labels = new List<Label>();
    public readonly List<Block>[] Blocks = new List<Block>[BlockCells * BlockCells];
    private readonly List<Area> areas = new List<Area>();

    public static NeonMasterPlan Load()
    {
        var asset = Resources.Load<TextAsset>("NeonMap/MasterPlan");
        if (asset == null) return null;
        try
        {
            var plan = new NeonMasterPlan();
            plan.Parse(asset.text);
            return plan.Lines.Count > 0 ? plan : null;
        }
        catch (System.Exception e)
        {
            Debug.LogError("Master plan could not be read: " + e.Message);
            return null;
        }
    }

    // Names the plan district containing a world X/Z position.
    public string AreaName(Vector2 world)
    {
        if (world.x > MinX + WorldSize && NeonSuzukaSite.Contains(new Vector3(world.x, 0f, world.y))) return "Suzuka Circuit";
        foreach (var area in areas) if (Contains(area.polygon, world)) return area.name;
        string best = "Neon District"; float distance = float.MaxValue;
        foreach (var label in Labels)
        {
            if (label.style != LabelStyle.District && label.style != LabelStyle.Major) continue;
            float d = (label.position - world).sqrMagnitude;
            if (d < distance) { distance = d; best = label.text; }
        }
        return best;
    }

    private NeonMasterPlan()
    {
        for (int i = 0; i < Blocks.Length; i++) Blocks[i] = new List<Block>();
    }

    private void Parse(string text)
    {
        var waterFills = new List<Fill>(); var riverFills = new List<Fill>(); var landFills = new List<Fill>();
        var parks = new List<Fill>(); var hills = new List<Fill>(); var urban = new List<Fill>();
        int seed = 1;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            int colon = line.IndexOf(':');
            if (colon < 0) continue;
            string[] head = line.Substring(0, colon).Trim().Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            string body = line.Substring(colon + 1).Trim();
            switch (head[0])
            {
                case "water":
                {
                    Vector2[] polygon = Points(body);
                    if (head.Length < 2 || !head[1].StartsWith("Hafen")) polygon = Chaikin(polygon, 2);
                    waterFills.Add(MakeFill(polygon, Water));
                    break;
                }
                case "land": landFills.Add(MakeFill(Points(body), Pier)); break;
                case "river": riverFills.Add(MakeRibbon(Smooth(Points(body), false, 6), Number(head[1]) * 1000f, Water)); break;
                case "park": parks.Add(MakeFill(Chaikin(Points(body), 2), Park)); break;
                case "hills":
                {
                    Vector2[] polygon = Chaikin(Points(body), 2);
                    hills.Add(MakeFill(polygon, Hills));
                    Vector2 centre = Vector2.zero;
                    foreach (Vector2 p in polygon) centre += p / polygon.Length;
                    foreach (float scale in new[] { .78f, .56f, .34f })
                    {
                        var ring = new Vector2[polygon.Length + 1];
                        for (int i = 0; i <= polygon.Length; i++) ring[i] = centre + (polygon[i % polygon.Length] - centre) * scale;
                        Outlines.Add(new Outline { points = ring, bounds = BoundsOf(ring), color = Contour });
                    }
                    break;
                }
                case "urban":
                {
                    Vector2[] polygon = Points(body);
                    urban.Add(MakeFill(polygon, Urban));
                    AddBlocks(polygon, Number(head[1]), seed++);
                    break;
                }
                case "district":
                {
                    Vector2[] polygon = Chaikin(Points(body), 2);
                    var ring = new Vector2[polygon.Length + 1];
                    for (int i = 0; i <= polygon.Length; i++) ring[i] = polygon[i % polygon.Length];
                    Outlines.Add(new Outline { points = ring, bounds = BoundsOf(ring), color = District, dashed = true });
                    break;
                }
                case "area": areas.Add(new Area { name = string.Join(" ", head, 1, head.Length - 1), polygon = Points(body) }); break;
                case "road": AddLine(Class(head[1]), Smooth(Points(body), false, 5)); break;
                case "loop": AddLine(Class(head[1]), Close(Chaikin(Points(body), 3))); break;
                case "track": AddLine(RoadClass.Track, Smooth(Points(body), true, 6)); break;
                case "grid":
                {
                    Vector2[] p = RawPoints(body);
                    RoadClass cls = Class(head[1]); int every = Mathf.Max(1, int.Parse(head[2], CultureInfo.InvariantCulture));
                    int index = 0;
                    for (float u = p[0].x; u <= p[1].x + .0001f; u += p[2].x, index++)
                        AddLine(index % every == 0 ? RoadClass.Minor : cls, new[] { World(u, p[0].y), World(u, p[1].y) });
                    index = 0;
                    for (float v = p[0].y; v <= p[1].y + .0001f; v += p[2].y, index++)
                        AddLine(index % every == 0 ? RoadClass.Minor : cls, new[] { World(p[0].x, v), World(p[1].x, v) });
                    break;
                }
                case "clover":
                case "round":
                {
                    string[] parts = body.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                    Vector2 centre = RawPoints(parts[0])[0]; float radius = Number(parts[1]) * 1000f;
                    Vector2 world = World(centre.x, centre.y);
                    if (head[0] == "round") AddLine(RoadClass.Main, Circle(world, Mathf.Max(radius, 26f), 20));
                    else for (int sx = -1; sx <= 1; sx += 2) for (int sy = -1; sy <= 1; sy += 2)
                        AddLine(RoadClass.Minor, Circle(world + new Vector2(sx, sy) * radius * 1.05f, radius, 24));
                    break;
                }
                case "label":
                {
                    Vector2 p = RawPoints(head[2])[0];
                    LabelStyle style = head[1] == "major" ? LabelStyle.Major : head[1] == "road" ? LabelStyle.Road : LabelStyle.District;
                    Labels.Add(new Label { text = body, position = World(p.x, p.y), style = style });
                    break;
                }
                case "shield":
                {
                    Vector2 p = RawPoints(head[1])[0];
                    Labels.Add(new Label { text = body, position = World(p.x, p.y), style = LabelStyle.Shield });
                    break;
                }
            }
        }
        Ground.AddRange(parks); Ground.AddRange(hills); Ground.AddRange(urban);
        Waters.AddRange(waterFills); Waters.AddRange(riverFills); Waters.AddRange(landFills);
        Lines.Sort((a, b) => ((int)a.cls).CompareTo((int)b.cls));
    }

    private static RoadClass Class(string code)
    {
        switch (code)
        {
            case "A": return RoadClass.Motorway;
            case "H": return RoadClass.Main;
            case "N": return RoadClass.Minor;
            case "S": return RoadClass.Service;
            default: return RoadClass.Residential;
        }
    }

    private static float Number(string text) => float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    private static Vector2 World(float u, float v) => new Vector2(u * 1000f + MinX, v * 1000f + MinZ);

    private static Vector2[] RawPoints(string body)
    {
        string[] parts = body.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
        var points = new Vector2[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            int comma = parts[i].IndexOf(',');
            points[i] = new Vector2(Number(parts[i].Substring(0, comma)), Number(parts[i].Substring(comma + 1)));
        }
        return points;
    }

    private static Vector2[] Points(string body)
    {
        Vector2[] points = RawPoints(body);
        for (int i = 0; i < points.Length; i++) points[i] = World(points[i].x, points[i].y);
        return points;
    }

    private void AddLine(RoadClass cls, Vector2[] points)
    {
        if (points.Length < 2) return;
        var normals = new Vector2[points.Length];
        bool closed = (points[0] - points[points.Length - 1]).sqrMagnitude < .01f;
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 before = i > 0 ? points[i] - points[i - 1] : closed ? points[0] - points[points.Length - 2] : points[1] - points[0];
            Vector2 after = i + 1 < points.Length ? points[i + 1] - points[i] : closed ? points[1] - points[0] : before;
            before.Normalize(); after.Normalize();
            Vector2 tangent = before + after;
            if (tangent.sqrMagnitude < .0001f) tangent = after;
            tangent.Normalize();
            // Mitre so the strip keeps its width through a bend.
            float mitre = 1f / Mathf.Max(.5f, Vector2.Dot(tangent, after));
            normals[i] = new Vector2(-tangent.y, tangent.x) * mitre;
        }
        Lines.Add(new Line { cls = cls, points = points, normals = normals, bounds = BoundsOf(points) });
    }

    private static Vector2[] Close(Vector2[] polygon)
    {
        var ring = new Vector2[polygon.Length + 1];
        for (int i = 0; i <= polygon.Length; i++) ring[i] = polygon[i % polygon.Length];
        return ring;
    }

    private static Vector2[] Circle(Vector2 centre, float radius, int sides)
    {
        var ring = new Vector2[sides + 1];
        for (int i = 0; i <= sides; i++)
        {
            float angle = i * Mathf.PI * 2f / sides;
            ring[i] = centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
        return ring;
    }

    // Catmull-Rom through the authored points.
    private static Vector2[] Smooth(Vector2[] p, bool closed, int steps)
    {
        if (p.Length < 3) return closed ? Close(p) : p;
        var result = new List<Vector2>(p.Length * steps + 1);
        int segments = closed ? p.Length : p.Length - 1;
        for (int i = 0; i < segments; i++)
        {
            Vector2 a = closed ? p[(i - 1 + p.Length) % p.Length] : p[Mathf.Max(0, i - 1)];
            Vector2 b = p[i % p.Length], c = p[(i + 1) % p.Length];
            Vector2 d = closed ? p[(i + 2) % p.Length] : p[Mathf.Min(p.Length - 1, i + 2)];
            for (int s = 0; s < steps; s++)
            {
                float t = s / (float)steps, t2 = t * t, t3 = t2 * t;
                result.Add(.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t2 + (3f * b - a - 3f * c + d) * t3));
            }
        }
        result.Add(closed ? result[0] : p[p.Length - 1]);
        return result.ToArray();
    }

    // Corner cutting for closed shapes. Vertices on the world edge stay put so
    // coastlines and hills still meet the map border.
    private static Vector2[] Chaikin(Vector2[] polygon, int iterations)
    {
        for (int pass = 0; pass < iterations; pass++)
        {
            var next = new List<Vector2>(polygon.Length * 2);
            for (int i = 0; i < polygon.Length; i++)
            {
                Vector2 a = polygon[(i - 1 + polygon.Length) % polygon.Length], b = polygon[i], c = polygon[(i + 1) % polygon.Length];
                if (OnEdge(b)) { next.Add(b); continue; }
                next.Add(Vector2.Lerp(b, a, .25f));
                next.Add(Vector2.Lerp(b, c, .25f));
            }
            polygon = next.ToArray();
        }
        return polygon;
    }

    private static bool OnEdge(Vector2 p) =>
        Mathf.Abs(p.x - Frame.xMin) < 1f || Mathf.Abs(p.x - Frame.xMax) < 1f ||
        Mathf.Abs(p.y - Frame.yMin) < 1f || Mathf.Abs(p.y - Frame.yMax) < 1f;

    private static Rect BoundsOf(Vector2[] points)
    {
        Vector2 min = points[0], max = points[0];
        foreach (Vector2 p in points) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private static Fill MakeFill(Vector2[] polygon, Color color) =>
        new Fill { color = color, triangles = Triangulate(polygon), bounds = BoundsOf(polygon) };

    private static Fill MakeRibbon(Vector2[] points, float width, Color color)
    {
        var triangles = new List<Vector2>(points.Length * 6);
        float half = width * .5f;
        Vector2 previousNormal = Vector2.zero;
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 tangent = (points[Mathf.Min(points.Length - 1, i + 1)] - points[Mathf.Max(0, i - 1)]).normalized;
            Vector2 normal = new Vector2(-tangent.y, tangent.x) * half;
            if (i > 0)
            {
                Vector2 a = points[i - 1], b = points[i];
                triangles.Add(a + previousNormal); triangles.Add(b + normal); triangles.Add(b - normal);
                triangles.Add(a + previousNormal); triangles.Add(b - normal); triangles.Add(a - previousNormal);
            }
            previousNormal = normal;
        }
        Vector2[] array = triangles.ToArray();
        return new Fill { color = color, triangles = array, bounds = BoundsOf(array) };
    }

    // Ear clipping; the authored shapes are simple polygons of modest size.
    private static Vector2[] Triangulate(Vector2[] polygon)
    {
        var indices = new List<int>(polygon.Length);
        float area = 0f;
        for (int i = 0; i < polygon.Length; i++)
        {
            Vector2 a = polygon[i], b = polygon[(i + 1) % polygon.Length];
            area += a.x * b.y - b.x * a.y;
        }
        for (int i = 0; i < polygon.Length; i++) indices.Add(area > 0f ? i : polygon.Length - 1 - i);
        var triangles = new List<Vector2>(polygon.Length * 3);
        int guard = polygon.Length * polygon.Length + 16;
        while (indices.Count > 3 && guard-- > 0)
        {
            bool clipped = false;
            for (int i = 0; i < indices.Count; i++)
            {
                Vector2 a = polygon[indices[(i - 1 + indices.Count) % indices.Count]];
                Vector2 b = polygon[indices[i]];
                Vector2 c = polygon[indices[(i + 1) % indices.Count]];
                if (Cross(b - a, c - b) <= 0f) continue;
                bool empty = true;
                for (int j = 0; j < indices.Count && empty; j++)
                {
                    Vector2 p = polygon[indices[j]];
                    if (p == a || p == b || p == c) continue;
                    if (Cross(b - a, p - a) >= 0f && Cross(c - b, p - b) >= 0f && Cross(a - c, p - c) >= 0f) empty = false;
                }
                if (!empty) continue;
                triangles.Add(a); triangles.Add(b); triangles.Add(c);
                indices.RemoveAt(i); clipped = true; break;
            }
            if (!clipped) indices.RemoveAt(0); // degenerate corner
        }
        if (indices.Count == 3) { triangles.Add(polygon[indices[0]]); triangles.Add(polygon[indices[1]]); triangles.Add(polygon[indices[2]]); }
        return triangles.ToArray();
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    private static bool Contains(Vector2[] polygon, Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            Vector2 a = polygon[i], b = polygon[j];
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
        }
        return inside;
    }

    // Decorative building blocks that give built-up districts their texture.
    private void AddBlocks(Vector2[] polygon, float density, int seed)
    {
        const float step = 88f;
        Rect bounds = BoundsOf(polygon);
        for (float x = bounds.xMin + step * .5f; x < bounds.xMax; x += step)
            for (float y = bounds.yMin + step * .5f; y < bounds.yMax; y += step)
            {
                float a = Hash(x, y, seed), b = Hash(y, x, seed + 17), c = Hash(x + 31f, y - 7f, seed + 5);
                if (a > density * .86f) continue;
                Vector2 centre = new Vector2(x + (b - .5f) * 14f, y + (c - .5f) * 14f);
                if (!Contains(polygon, centre)) continue;
                float w = Mathf.Lerp(38f, 68f, b), h = Mathf.Lerp(38f, 68f, c);
                var rect = new Rect(centre.x - w * .5f, centre.y - h * .5f, w, h);
                int cx = Mathf.Clamp((int)((centre.x - MinX) / WorldSize * BlockCells), 0, BlockCells - 1);
                int cy = Mathf.Clamp((int)((centre.y - MinZ) / WorldSize * BlockCells), 0, BlockCells - 1);
                Blocks[cy * BlockCells + cx].Add(new Block { rect = rect, shade = Hash(x * .37f, y * .61f, seed + 3) });
            }
    }

    private static float Hash(float x, float y, int seed)
    {
        float value = Mathf.Sin(x * 12.9898f + y * 78.233f + seed * 37.719f) * 43758.5453f;
        return value - Mathf.Floor(value);
    }
}
