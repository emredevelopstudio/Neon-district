using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

/// <summary>
/// Canonical, immutable XZ view of the actual native master-plan polylines.
/// This class reserves corridors; it does not generate or move road points,
/// invent junction levels, call the old expansion planner or certify colliders.
/// ExactRoadBindings contains identity/provenance only. Geometry always comes
/// from NeonMasterPlan.Load().Lines and must match every binding bit-for-bit.
/// </summary>
public sealed class NeonExactRoadLayout
{
    public const string BindingResource = "NeonMap/ExactRoadBindings";
    const float IndexCellMetres = 128f;
    static NeonExactRoadLayout shared;
    public static NeonExactRoadLayout Shared => shared ?? (shared = Load());

    [Serializable] public sealed class PointBits { public int xBits, zBits; }
    [Serializable] public sealed class BindingLine
    {
        public string id, featureId, sourceKind, component, @class;
        public PointBits[] worldPointBits;
    }
    [Serializable] public sealed class BindingDocument
    {
        public int format;
        public string mapSha256, parserSha256;
        public BindingLine[] lines;
    }

    public sealed class Line
    {
        public readonly string Id, FeatureId, SourceKind, Component;
        public readonly NeonMasterPlan.RoadClass Class;
        public readonly int SourcePlanIndex;
        public readonly bool IsClosed;
        public readonly double LengthMetres;
        readonly ReadOnlyCollection<Vector2> points, normals;
        readonly double[] stations;
        public IReadOnlyList<Vector2> PointsXZ => points;
        public IReadOnlyList<Vector2> Points => points;
        public IReadOnlyList<Vector2> NormalsXZ => normals;
        public IReadOnlyList<Vector2> Normals => normals;
        public float Width => NeonExactRoadLayout.Width(Class);
        public int PointCount => points.Count;
        public double StationAtPoint(int index) => stations[index];
        public Vector3 GroundPointAt(int index) => GroundPoint(points[index]);

        internal Line(BindingLine binding, NeonMasterPlan.Line source, int planIndex)
        {
            Id = binding.id; FeatureId = binding.featureId; SourceKind = binding.sourceKind; Component = binding.component;
            Class = source.cls; SourcePlanIndex = planIndex;
            // Copies prevent a later consumer of the public mutable MasterPlan
            // arrays from silently changing canonical layout geometry.
            var p = (Vector2[])source.points.Clone();
            var n = (Vector2[])source.normals.Clone();
            points = Array.AsReadOnly(p); normals = Array.AsReadOnly(n);
            stations = new double[p.Length];
            for (int i = 1; i < p.Length; i++)
            {
                double dx = (double)p[i].x - p[i - 1].x, dz = (double)p[i].y - p[i - 1].y;
                stations[i] = stations[i - 1] + Math.Sqrt(dx * dx + dz * dz);
            }
            LengthMetres = stations[stations.Length - 1];
            IsClosed = Bits(p[0].x) == Bits(p[p.Length - 1].x) && Bits(p[0].y) == Bits(p[p.Length - 1].y);
        }
    }

    public sealed class Segment
    {
        public readonly Line Line;
        public readonly int SourceSegmentIndex;
        public readonly string Id;
        public readonly Vector2 A, B, NativeNormalA, NativeNormalB;
        public readonly double StationStart, StationEnd;
        public readonly float Width, SidewalkWidth, HalfCorridorWidth, AsphaltHalfWidth;
        public readonly Rect Bounds;
        public readonly int Index;
        public float HalfWidth => Width * .5f;

        internal Segment(Line line, int pointIndex, int index, float sidewalk)
        {
            Line = line; SourceSegmentIndex = pointIndex; Index = index;
            Id = line.Id + "/segment/" + pointIndex.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
            A = line.PointsXZ[pointIndex]; B = line.PointsXZ[pointIndex + 1];
            NativeNormalA = line.NormalsXZ[pointIndex]; NativeNormalB = line.NormalsXZ[pointIndex + 1];
            StationStart = line.StationAtPoint(pointIndex); StationEnd = line.StationAtPoint(pointIndex + 1);
            Width = line.Width; SidewalkWidth = sidewalk;
            // A capsule containing the native mitered strip is deliberately
            // conservative at corners. It must never under-reserve a bend.
            float miter = Mathf.Max(1f, Mathf.Max(line.NormalsXZ[pointIndex].magnitude, line.NormalsXZ[pointIndex + 1].magnitude));
            AsphaltHalfWidth = miter * Width * .5f;
            HalfCorridorWidth = miter * (Width * .5f + sidewalk);
            Bounds = Rect.MinMaxRect(Mathf.Min(A.x, B.x) - HalfCorridorWidth, Mathf.Min(A.y, B.y) - HalfCorridorWidth,
                Mathf.Max(A.x, B.x) + HalfCorridorWidth, Mathf.Max(A.y, B.y) + HalfCorridorWidth);
        }
    }

    public readonly struct Footpoint
    {
        public readonly Line Line;
        public readonly Segment Segment;
        public readonly Vector2 PositionXZ, TangentXZ;
        public readonly float SegmentT, DistanceMetres;
        public readonly double StationMetres;
        public Vector3 Position3D => GroundPoint(PositionXZ);
        internal Footpoint(Segment segment, double t, double distance)
        {
            Segment = segment; Line = segment.Line;
            SegmentT = (float)t;
            // Endpoint cases preserve the original float values directly.
            PositionXZ = t <= 0 ? segment.A : t >= 1 ? segment.B : new Vector2(
                (float)(segment.A.x + ((double)segment.B.x - segment.A.x) * t),
                (float)(segment.A.y + ((double)segment.B.y - segment.A.y) * t));
            TangentXZ = (segment.B - segment.A).normalized;
            StationMetres = segment.StationStart + (segment.StationEnd - segment.StationStart) * t;
            DistanceMetres = (float)distance;
        }
    }

    public readonly struct CorridorHit
    {
        public readonly Footpoint Footpoint;
        public readonly float ClearanceMetres;
        public float PenetrationMetres => Mathf.Max(0f, -ClearanceMetres);
        public Line Line => Footpoint.Line;
        public Segment Segment => Footpoint.Segment;
        internal CorridorHit(Footpoint footpoint, double clearance) { Footpoint = footpoint; ClearanceMetres = (float)clearance; }
    }

    readonly ReadOnlyCollection<Line> lines;
    readonly ReadOnlyCollection<Segment> segments;
    readonly Dictionary<Vector2Int, List<Segment>> buckets = new Dictionary<Vector2Int, List<Segment>>();
    readonly List<UrbanTriangle> urban = new List<UrbanTriangle>();
    public IReadOnlyList<Line> Lines => lines;
    public IReadOnlyList<Segment> Segments => segments;
    public readonly int SourceComponentCount, ExcludedCloverComponentCount, NativeLineCount, AdditionLineCount;
    public readonly string SourceMapSha256, SourceParserSha256;

    public static NeonExactRoadLayout Load()
    {
        var plan = NeonMasterPlan.Load();
        if (plan == null) throw new InvalidOperationException("Exact road layout: master plan is unavailable.");
        var bindings = Resources.Load<TextAsset>(BindingResource);
        if (bindings == null) throw new InvalidOperationException("Exact road layout: reviewed native identity bindings are missing at " + BindingResource + ". No detour fallback is permitted.");
        return Create(plan, bindings.text);
    }

    public static NeonExactRoadLayout Create(NeonMasterPlan plan, string bindingsJson)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));
        if (string.IsNullOrEmpty(bindingsJson)) throw new ArgumentException("Native identity bindings are required.", nameof(bindingsJson));
        var document = JsonUtility.FromJson<BindingDocument>(bindingsJson);
        var asset = Resources.Load<TextAsset>("NeonMap/MasterPlan");
        if (asset == null) throw new InvalidOperationException("Exact road layout: original map asset is unavailable.");
        if (document == null || document.format != 1 || document.lines == null || !IsHash(document.mapSha256) || !IsHash(document.parserSha256))
            throw new InvalidOperationException("Exact road layout: invalid binding format/provenance.");
        if (Hash(asset.bytes) != document.mapSha256)
            throw new InvalidOperationException("Exact road layout: map hash differs from native binding provenance.");
        return new NeonExactRoadLayout(plan, document);
    }

    NeonExactRoadLayout(NeonMasterPlan plan, BindingDocument document)
    {
        SourceMapSha256 = document.mapSha256; SourceParserSha256 = document.parserSha256;
        SourceComponentCount = plan.Lines.Count;
        if (document.lines.Length != SourceComponentCount) throw new InvalidOperationException("Exact road layout: incomplete native component multiset.");
        var identities = new Dictionary<string, Queue<BindingLine>>(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var sortedBindings = (BindingLine[])document.lines.Clone();
        Array.Sort(sortedBindings, (a, b) => StringComparer.Ordinal.Compare(a?.id, b?.id));
        foreach (var binding in sortedBindings)
        {
            if (binding == null || string.IsNullOrEmpty(binding.id) || string.IsNullOrEmpty(binding.featureId) ||
                string.IsNullOrEmpty(binding.component) || binding.id != binding.featureId + "/" + binding.component || !ids.Add(binding.id) ||
                !IsKind(binding.sourceKind) || binding.worldPointBits == null || binding.worldPointBits.Length < 2 ||
                !Enum.TryParse(binding.@class, false, out NeonMasterPlan.RoadClass roadClass) || !Enum.IsDefined(typeof(NeonMasterPlan.RoadClass), roadClass))
                throw new InvalidOperationException("Exact road layout: invalid or duplicate native source identity.");
            string signature = Signature(binding);
            if (!identities.TryGetValue(signature, out var queue)) identities.Add(signature, queue = new Queue<BindingLine>());
            queue.Enqueue(binding);
        }
        foreach (var fill in plan.Ground)
            if (fill.color == NeonMasterPlan.Urban)
                for (int i = 0; i + 2 < fill.triangles.Length; i += 3)
                    urban.Add(new UrbanTriangle(fill.triangles[i], fill.triangles[i + 1], fill.triangles[i + 2]));
        var builtLines = new List<Line>();
        int excluded = 0;
        for (int i = 0; i < plan.Lines.Count; i++)
        {
            var source = plan.Lines[i];
            if (source == null || source.points == null || source.normals == null || source.points.Length < 2 || source.normals.Length != source.points.Length)
                throw new InvalidOperationException("Exact road layout: invalid native polyline.");
            string signature = Signature(source);
            if (!identities.TryGetValue(signature, out var queue) || queue.Count == 0)
                throw new InvalidOperationException("Exact road layout: native point bits differ from bindings. No snapping/reparse fallback is permitted.");
            var binding = queue.Dequeue();
            // The reference screenshot includes these original Minor circles.
            // Preserve them exactly as parsed; do not substitute custom ramps.
            builtLines.Add(new Line(binding, source, i));
        }
        foreach (var queue in identities.Values) if (queue.Count != 0) throw new InvalidOperationException("Exact road layout: unmatched native binding components.");
        NativeLineCount = builtLines.Count;
        // The supplied map is binding: no independently authored completion links.
        AdditionLineCount = 0;
        builtLines.Sort((a, b) => StringComparer.Ordinal.Compare(a.Id, b.Id));
        var builtSegments = new List<Segment>();
        foreach (var line in builtLines)
            for (int i = 0; i + 1 < line.PointCount; i++)
            {
                var a = line.PointsXZ[i]; var b = line.PointsXZ[i + 1];
                // Equality here only excludes zero length; retained line arrays
                // still contain every original source point, including repeats.
                if (a.x == b.x && a.y == b.y) continue;
                float sidewalk = line.Class == NeonMasterPlan.RoadClass.Motorway || line.Class == NeonMasterPlan.RoadClass.Track ? 0f :
                    SegmentTouchesUrban(a, b) ? 2f : line.Class == NeonMasterPlan.RoadClass.Residential ? 1.5f : 0f;
                var segment = new Segment(line, i, builtSegments.Count, sidewalk);
                builtSegments.Add(segment); Index(segment);
            }
        lines = builtLines.AsReadOnly(); segments = builtSegments.AsReadOnly(); ExcludedCloverComponentCount = excluded;
        if (segments.Count == 0) throw new InvalidOperationException("Exact road layout: no drivable authored segments.");
    }

    public static float Width(NeonMasterPlan.RoadClass roadClass)
    {
        switch (roadClass)
        {
            case NeonMasterPlan.RoadClass.Main: return 11f;
            case NeonMasterPlan.RoadClass.Minor: return 9f;
            case NeonMasterPlan.RoadClass.Residential:
            case NeonMasterPlan.RoadClass.Service: return 7f;
            case NeonMasterPlan.RoadClass.Motorway: return 24f;
            case NeonMasterPlan.RoadClass.Track: return 14f;
            default: throw new ArgumentOutOfRangeException(nameof(roadClass));
        }
    }

    public bool IsUrban(Vector2 point)
    {
        foreach (var triangle in urban) if (triangle.Contains(point)) return true;
        return false;
    }

    public float SidewalkWidth(Line line, Vector2 point)
    {
        if (line == null) throw new ArgumentNullException(nameof(line));
        if (line.Class == NeonMasterPlan.RoadClass.Motorway || line.Class == NeonMasterPlan.RoadClass.Track) return 0f;
        return IsUrban(point) ? 2f : line.Class == NeonMasterPlan.RoadClass.Residential ? 1.5f : 0f;
    }

    public static Vector3 GroundPoint(Vector2 point) => new Vector3(point.x, OpenWorldLandscape.GroundHeight(point.x, point.y), point.y);

    public bool TryNearest(Vector2 point, out Footpoint footpoint)
    {
        RequireFinite(point, nameof(point));
        Segment best = null; double distanceSquared = double.PositiveInfinity, bestT = 0;
        // The full 255-line inventory is small; this global query cannot miss a
        // distant road because a fixed 10x10 index or search radius ran out.
        foreach (var segment in segments)
        {
            double t = Project(point, segment.A, segment.B);
            double distance = PointSegmentSquared(point, segment.A, segment.B, t);
            if (distance < distanceSquared) { distanceSquared = distance; best = segment; bestT = t; }
        }
        footpoint = best == null ? default : new Footpoint(best, bestT, Math.Sqrt(distanceSquared));
        return best != null;
    }

    public Footpoint Nearest(Vector2 point)
    {
        if (!TryNearest(point, out var result)) throw new InvalidOperationException("Exact road layout has no segments.");
        return result;
    }

    public float Distance(Vector2 point, out Footpoint footpoint)
    {
        return TryNearest(point, out footpoint) ? footpoint.DistanceMetres : float.PositiveInfinity;
    }

    /// <summary>Full local width/depth and Unity Y-yaw. A nonnegative margin
    /// grows the reserved corridor. Contact counts as blocked. Buildings remain
    /// oriented rectangles, not oversized world-axis bounding boxes.</summary>
    public bool CorridorClear(Vector2 center, Vector2 size, float yawDegrees, float margin, out CorridorHit hit, bool includeSidewalks = true)
    {
        ValidateBox(center, size, yawDegrees, margin);
        var bounds = BoxBounds(center, size, yawDegrees, margin);
        var visited = new HashSet<int>();
        bool clear = true; double worst = double.PositiveInfinity; hit = default;
        int x0 = Cell(bounds.xMin), x1 = Cell(bounds.xMax), z0 = Cell(bounds.yMin), z1 = Cell(bounds.yMax);
        for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
        {
            if (!buckets.TryGetValue(new Vector2Int(x, z), out var candidates)) continue;
            foreach (var segment in candidates)
            {
                if (!visited.Add(segment.Index)) continue;
                double distance = SegmentBoxDistance(segment.A, segment.B, center, size, yawDegrees, out double t);
                double clearance = distance - (includeSidewalks ? segment.HalfCorridorWidth : segment.AsphaltHalfWidth) - margin;
                if (clearance > 0) continue;
                clear = false;
                if (clearance < worst)
                {
                    worst = clearance;
                    hit = new CorridorHit(new Footpoint(segment, t, distance), clearance);
                }
            }
        }
        return clear;
    }

    /// <summary>Signed clearance of the oriented footprint to all road
    /// corridors. Unlike CorridorClear this is a global diagnostic query.</summary>
    public float Distance(Vector2 center, Vector2 size, float yawDegrees, out CorridorHit hit, bool includeSidewalks = true)
    {
        ValidateBox(center, size, yawDegrees, 0f);
        double best = double.PositiveInfinity; hit = default;
        foreach (var segment in segments)
        {
            double distance = SegmentBoxDistance(segment.A, segment.B, center, size, yawDegrees, out double t);
            double clearance = distance - (includeSidewalks ? segment.HalfCorridorWidth : segment.AsphaltHalfWidth);
            if (clearance < best) { best = clearance; hit = new CorridorHit(new Footpoint(segment, t, distance), clearance); }
        }
        return (float)best;
    }

    public static double SegmentBoxDistance(Vector2 a, Vector2 b, Vector2 center, Vector2 size, float yawDegrees, out double segmentT)
    {
        ValidateBox(center, size, yawDegrees, 0f); RequireFinite(a, nameof(a)); RequireFinite(b, nameof(b));
        double angle = yawDegrees * Math.PI / 180.0, cos = Math.Cos(angle), sin = Math.Sin(angle);
        double ax = a.x - (double)center.x, az = a.y - (double)center.y;
        double bx = b.x - (double)center.x, bz = b.y - (double)center.y;
        // Unity +Y rotation: local right=(cos,-sin), forward=(sin,cos).
        double x0 = ax * cos - az * sin, z0 = ax * sin + az * cos;
        double x1 = bx * cos - bz * sin, z1 = bx * sin + bz * cos;
        double hx = size.x * .5, hz = size.y * .5, enter = 0, exit = 1;
        if (Clip(-hx, hx, x0, x1 - x0, ref enter, ref exit) && Clip(-hz, hz, z0, z1 - z0, ref enter, ref exit))
        { segmentT = enter; return 0; }
        double best = double.PositiveInfinity, tBest = 0;
        // Minimum of a segment and rectangle is an endpoint-to-rectangle or
        // corner-to-segment distance when they do not intersect.
        for (int endpoint = 0; endpoint < 2; endpoint++)
        {
            double x = endpoint == 0 ? x0 : x1, z = endpoint == 0 ? z0 : z1;
            double dx = Math.Max(0, Math.Abs(x) - hx), dz = Math.Max(0, Math.Abs(z) - hz), squared = dx * dx + dz * dz;
            if (squared < best) { best = squared; tBest = endpoint; }
        }
        double vx = x1 - x0, vz = z1 - z0, denominator = vx * vx + vz * vz;
        foreach (int sx in Signs) foreach (int sz in Signs)
        {
            double x = sx * hx, z = sz * hz;
            double t = denominator == 0 ? 0 : Clamp01(((x - x0) * vx + (z - z0) * vz) / denominator);
            double dx = x - x0 - vx * t, dz = z - z0 - vz * t, squared = dx * dx + dz * dz;
            if (squared < best) { best = squared; tBest = t; }
        }
        segmentT = tBest; return Math.Sqrt(best);
    }

    static readonly int[] Signs = { -1, 1 };
    static bool Clip(double minimum, double maximum, double origin, double delta, ref double enter, ref double exit)
    {
        if (delta == 0) return origin >= minimum && origin <= maximum;
        double a = (minimum - origin) / delta, b = (maximum - origin) / delta;
        if (a > b) { double temporary = a; a = b; b = temporary; }
        enter = Math.Max(enter, a); exit = Math.Min(exit, b); return enter <= exit;
    }

    static Rect BoxBounds(Vector2 center, Vector2 size, float yawDegrees, float margin)
    {
        double angle = yawDegrees * Math.PI / 180.0, cos = Math.Abs(Math.Cos(angle)), sin = Math.Abs(Math.Sin(angle));
        float x = (float)(cos * size.x * .5 + sin * size.y * .5) + margin;
        float z = (float)(sin * size.x * .5 + cos * size.y * .5) + margin;
        return Rect.MinMaxRect(center.x - x, center.y - z, center.x + x, center.y + z);
    }

    void Index(Segment segment)
    {
        for (int z = Cell(segment.Bounds.yMin); z <= Cell(segment.Bounds.yMax); z++)
            for (int x = Cell(segment.Bounds.xMin); x <= Cell(segment.Bounds.xMax); x++)
            {
                var key = new Vector2Int(x, z);
                if (!buckets.TryGetValue(key, out var list)) buckets.Add(key, list = new List<Segment>());
                list.Add(segment);
            }
    }

    bool SegmentTouchesUrban(Vector2 a, Vector2 b)
    {
        foreach (var triangle in urban) if (triangle.Touches(a, b)) return true;
        return false;
    }

    readonly struct UrbanTriangle
    {
        readonly Vector2 a, b, c;
        readonly Rect bounds;
        public UrbanTriangle(Vector2 a, Vector2 b, Vector2 c)
        {
            this.a = a; this.b = b; this.c = c;
            bounds = Rect.MinMaxRect(Mathf.Min(a.x, Mathf.Min(b.x, c.x)), Mathf.Min(a.y, Mathf.Min(b.y, c.y)),
                Mathf.Max(a.x, Mathf.Max(b.x, c.x)), Mathf.Max(a.y, Mathf.Max(b.y, c.y)));
        }
        public bool Contains(Vector2 p)
        {
            if (p.x < bounds.xMin || p.x > bounds.xMax || p.y < bounds.yMin || p.y > bounds.yMax) return false;
            double ab = Orient(a, b, p), bc = Orient(b, c, p), ca = Orient(c, a, p);
            return (ab >= 0 && bc >= 0 && ca >= 0) || (ab <= 0 && bc <= 0 && ca <= 0);
        }
        public bool Touches(Vector2 p, Vector2 q)
        {
            if (Math.Max(p.x, q.x) < bounds.xMin || Math.Min(p.x, q.x) > bounds.xMax || Math.Max(p.y, q.y) < bounds.yMin || Math.Min(p.y, q.y) > bounds.yMax) return false;
            return Contains(p) || Contains(q) || Intersects(p, q, a, b) || Intersects(p, q, b, c) || Intersects(p, q, c, a);
        }
    }

    static double Orient(Vector2 a, Vector2 b, Vector2 p) => ((double)b.x - a.x) * ((double)p.y - a.y) - ((double)b.y - a.y) * ((double)p.x - a.x);
    static bool Intersects(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        if (Math.Max(a.x, b.x) < Math.Min(c.x, d.x) || Math.Max(c.x, d.x) < Math.Min(a.x, b.x) || Math.Max(a.y, b.y) < Math.Min(c.y, d.y) || Math.Max(c.y, d.y) < Math.Min(a.y, b.y)) return false;
        double x = Orient(a, b, c), y = Orient(a, b, d), z = Orient(c, d, a), w = Orient(c, d, b);
        return ((x <= 0 && y >= 0) || (x >= 0 && y <= 0)) && ((z <= 0 && w >= 0) || (z >= 0 && w <= 0));
    }

    static double Project(Vector2 point, Vector2 a, Vector2 b)
    {
        double x = (double)b.x - a.x, z = (double)b.y - a.y;
        double denominator = x * x + z * z;
        return denominator == 0 ? 0 : Clamp01((((double)point.x - a.x) * x + ((double)point.y - a.y) * z) / denominator);
    }
    static double PointSegmentSquared(Vector2 point, Vector2 a, Vector2 b, double t)
    {
        double x = point.x - (a.x + ((double)b.x - a.x) * t), z = point.y - (a.y + ((double)b.y - a.y) * t);
        return x * x + z * z;
    }
    static double Clamp01(double value) => Math.Max(0, Math.Min(1, value));
    static int Cell(float value) => Mathf.FloorToInt(value / IndexCellMetres);
    static void RequireFinite(Vector2 value, string name)
    {
        if (float.IsNaN(value.x) || float.IsInfinity(value.x) || float.IsNaN(value.y) || float.IsInfinity(value.y)) throw new ArgumentException("Finite XZ coordinates required.", name);
    }
    static void ValidateBox(Vector2 center, Vector2 size, float yaw, float margin)
    {
        RequireFinite(center, nameof(center)); RequireFinite(size, nameof(size));
        if (size.x < 0 || size.y < 0 || float.IsNaN(yaw) || float.IsInfinity(yaw) || float.IsNaN(margin) || float.IsInfinity(margin) || margin < 0)
            throw new ArgumentException("Nonnegative footprint dimensions/margin and a finite yaw are required.");
    }
    static bool IsKind(string kind) => kind == "road" || kind == "grid" || kind == "loop" || kind == "track" || kind == "round" || kind == "clover";
    static bool IsHash(string value)
    {
        if (value == null || value.Length != 64) return false;
        foreach (char c in value) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
        return true;
    }
    static string Hash(byte[] bytes)
    {
        using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
    static string Signature(NeonMasterPlan.Line line)
    {
        var text = new StringBuilder(line.cls.ToString());
        foreach (var point in line.points) { RequireFinite(point, "native point"); text.Append('|').Append(Bits(point.x)).Append(',').Append(Bits(point.y)); }
        foreach (var normal in line.normals) RequireFinite(normal, "native normal");
        return text.ToString();
    }
    static string Signature(BindingLine line)
    {
        var text = new StringBuilder(line.@class);
        foreach (var point in line.worldPointBits)
        {
            if (point == null || float.IsNaN(Float(point.xBits)) || float.IsInfinity(Float(point.xBits)) || float.IsNaN(Float(point.zBits)) || float.IsInfinity(Float(point.zBits)))
                throw new InvalidOperationException("Exact road layout: invalid native binding bits.");
            text.Append('|').Append(point.xBits).Append(',').Append(point.zBits);
        }
        return text.ToString();
    }
    [StructLayout(LayoutKind.Explicit)] struct FloatInt
    {
        [FieldOffset(0)] public float Float;
        [FieldOffset(0)] public int Int;
    }
    public static int Bits(float value) => new FloatInt { Float = value }.Int;
    static float Float(int bits) => new FloatInt { Int = bits }.Float;
}
