using System.Collections.Generic;
using UnityEngine;

// Cached cartography behind the large world map. Land, water, zones, real
// building footprints and the built road network are static meshes; only the
// line widths are rebuilt, once per zoom step. The result is kept in one
// antialiased render texture and redrawn solely when the view, the route or
// the style changes. Nothing is allocated or uploaded while panning.
internal sealed class NeonWorldMapCanvas
{
    private sealed class RoadLine
    {
        internal NeonMasterPlan.RoadClass cls;
        internal Vector2[] points;
        internal int count;
        internal bool closed;
        internal float width;
    }
    private struct CoastEdge { internal Vector2 a, b; }
    internal enum FillKind { Park, Hills, Urban, Water, Pier, Other }

    private const float ZoomStepsPerE = 12f;      // one rebuild per ~8.5 % zoom
    private const float ReliefStep = 100f;
    private const float CloseMetresPerPixel = .6f, OverviewMetresPerPixel = 10f;

    private readonly NeonMasterPlan plan;
    private readonly IReadOnlyList<Vector2> asphalt;
    private readonly List<FillKind> groundKinds = new List<FillKind>(), waterKinds = new List<FillKind>();
    private readonly List<RoadLine> roads = new List<RoadLine>(384);
    private readonly List<Vector2> contours = new List<Vector2>(2048);   // point pairs
    private readonly List<CoastEdge> coast = new List<CoastEdge>(1024);
    private readonly NeonMapMeshBuilder low = new NeonMapMeshBuilder(16384), casing = new NeonMapMeshBuilder(32768),
        fill = new NeonMapMeshBuilder(32768), route = new NeonMapMeshBuilder(8192);
    private Mesh groundMesh, shadowMesh, buildingMesh, asphaltMesh, lowMesh, casingMesh, fillMesh, routeMesh;
    private float[,] relief;
    private RenderTexture target;
    private Material paint;
    private bool prepared, sourcesReady;
    private int preparedRevision = -1, strokeBucket = int.MinValue, routeBucket = int.MinValue;
    private long routeRevision = long.MinValue;
    private Vector2[] routeLine;
    private int routeCount;
    // Last rendered view.
    private Vector2 shownCenter;
    private float shownSpan = -1f, shownScale;
    private long shownRoute = long.MinValue;
    private int shownRevision = -1;

    internal static NeonWorldMapStyleConfig Style => NeonWorldMapStyleConfig.Active;

    // Pixel comparisons of the existing presentation test need a still picture.
    private static readonly bool still = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-map-presentation-qa") >= 0;
    internal static float Clock => still ? 0f : Time.unscaledTime;

    // Vertex colour, texture and alpha blending without any keyword variant that
    // a player build could strip. Always part of the build (always-included list).
    private Material Paint
    {
        get
        {
            if (paint != null) return paint;
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null || !shader.isSupported) throw new System.InvalidOperationException("Map paint shader Sprites/Default unavailable");
            return paint = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
    }

    internal NeonWorldMapCanvas(NeonMasterPlan plan, IReadOnlyList<Vector2> asphaltTriangles)
    {
        this.plan = plan; asphalt = asphaltTriangles;
        // The authored colours identify the surface kinds before they are replaced by the style.
        foreach (var item in plan.Ground) groundKinds.Add(Kind(item.color));
        foreach (var item in plan.Waters) waterKinds.Add(Kind(item.color));
        ApplyPlanColors();
    }

    private static FillKind Kind(Color color) =>
        color == NeonMasterPlan.Park ? FillKind.Park : color == NeonMasterPlan.Hills ? FillKind.Hills :
        color == NeonMasterPlan.Urban ? FillKind.Urban : color == NeonMasterPlan.Water ? FillKind.Water :
        color == NeonMasterPlan.Pier ? FillKind.Pier : FillKind.Other;

    // The minimap draws the same plan surfaces directly, so it shares the palette.
    private void ApplyPlanColors()
    {
        var style = Style;
        for (int i = 0; i < plan.Ground.Count; i++) plan.Ground[i].color = SurfaceColor(style, plan.Ground[i], groundKinds[i]);
        for (int i = 0; i < plan.Waters.Count; i++) plan.Waters[i].color = SurfaceColor(style, plan.Waters[i], waterKinds[i]);
    }

    private Color SurfaceColor(NeonWorldMapStyleConfig style, NeonMasterPlan.Fill item, FillKind kind)
    {
        switch (kind)
        {
            case FillKind.Park: return style.forest;
            case FillKind.Hills: return style.hills;
            case FillKind.Urban: return style.Zone(plan.AreaName(item.bounds.center)).ground;
            case FillKind.Water: return style.water;
            case FillKind.Pier: return style.pier;
            default: return item.color;
        }
    }

    internal static float ZoomBlend(float metresPerPixel) =>
        Mathf.InverseLerp(Mathf.Log(CloseMetresPerPixel), Mathf.Log(OverviewMetresPerPixel), Mathf.Log(Mathf.Max(.01f, metresPerPixel)));

    internal void Prepare()
    {
        if (prepared && preparedRevision == Style.revision) return;
        var started = Time.realtimeSinceStartupAsDouble;
        if (!sourcesReady)
        {
            ReadRoads();
            BuildRelief();
            FindCoast();
            sourcesReady = true;
        }
        ApplyPlanColors();
        BuildGround();
        BuildBuildings();
        BuildAsphalt();
        prepared = true; preparedRevision = Style.revision;
        strokeBucket = routeBucket = int.MinValue; shownSpan = -1f;
        Debug.Log($"WORLD MAP CANVAS READY: roads={roads.Count}; coast={coast.Count}; contours={contours.Count / 2}; asphaltTriangles={asphalt.Count / 3}; " +
            $"ms={(Time.realtimeSinceStartupAsDouble - started) * 1000:F1}");
    }

    private void ReadRoads()
    {
        roads.Clear();
        var buffer = new List<Vector2>(2048);
        foreach (var line in NeonExactRoadLayout.Shared.Lines)
        {
            buffer.Clear();
            for (int i = 0; i < line.PointCount; i++) buffer.Add(line.PointsXZ[i]);
            AddRoad(line.Class, buffer, line.Width);
        }
        // The preserved circuits, their approaches and the east link use their own surveyed lines.
        foreach (var reference in NeonMapRoadReferences.Visible)
        {
            var cls = reference.Kind == NeonMapRoadReferences.ReferenceKind.Circuit ? NeonMasterPlan.RoadClass.Track :
                reference.Kind == NeonMapRoadReferences.ReferenceKind.Link ? NeonMasterPlan.RoadClass.Main : NeonMasterPlan.RoadClass.Minor;
            buffer.Clear();
            for (int i = 0; i + 1 < reference.Points.Count; i++)
            {
                if (!reference.SegmentVisible(i)) { AddRoad(cls, buffer, reference.RoadWidth); buffer.Clear(); continue; }
                if (buffer.Count == 0) buffer.Add(new Vector2(reference.Points[i].x, reference.Points[i].z));
                buffer.Add(new Vector2(reference.Points[i + 1].x, reference.Points[i + 1].z));
            }
            AddRoad(cls, buffer, reference.RoadWidth);
        }
        AddAccess(buffer, NeonExactPoiLayout.HomeAccessPoints, 8f); AddAccess(buffer, NeonExactPoiLayout.WorkshopAccessPoints, 9f);
        AddAccess(buffer, NeonExactPoiLayout.FontanellesAccessPoints, 8f); AddAccess(buffer, NeonExactPoiLayout.MeditationAccessPoints, 7.8f);
        // Important classes are laid over less important ones; circuits stay on top.
        roads.Sort((a, b) => ((int)a.cls).CompareTo((int)b.cls));
    }

    private void AddAccess(List<Vector2> buffer, Vector3[] points, float width)
    {
        buffer.Clear();
        foreach (Vector3 p in points) buffer.Add(new Vector2(p.x, p.z));
        AddRoad(NeonMasterPlan.RoadClass.Service, buffer, width);
    }

    private void AddRoad(NeonMasterPlan.RoadClass cls, List<Vector2> points, float width)
    {
        if (points.Count < 2) return;
        bool closed = points.Count > 3 && (points[0] - points[points.Count - 1]).sqrMagnitude < 4f;
        if (closed) points[points.Count - 1] = points[0];
        Vector2[] simplified = null;
        int count = NeonMapMeshBuilder.Simplify(points, .35f, ref simplified);
        if (count < 2) return;
        System.Array.Resize(ref simplified, count);
        roads.Add(new RoadLine { cls = cls, points = simplified, count = count, closed = closed && count > 3, width = width });
    }

    // Heights of the same terrain function the world is built from.
    private void BuildRelief()
    {
        Rect frame = NeonMasterPlan.Frame;
        int columns = Mathf.RoundToInt(frame.width / ReliefStep) + 1, rows = Mathf.RoundToInt(frame.height / ReliefStep) + 1;
        relief = new float[columns, rows];
        for (int y = 0; y < rows; y++) for (int x = 0; x < columns; x++)
            relief[x, y] = Mathf.Max(0f, NeonExactMapTerrain.GroundHeight(frame.xMin + x * ReliefStep, frame.yMin + y * ReliefStep) - NeonExactMapTerrain.LandY);
        contours.Clear();
        for (float level = 12f; level < NeonExactMapTerrain.HillMaximum; level += 12f)
            for (int y = 0; y + 1 < rows; y++) for (int x = 0; x + 1 < columns; x++) Contour(x, y, level);
    }

    private Vector2 ReliefPoint(int x, int y) => new Vector2(NeonMasterPlan.Frame.xMin + x * ReliefStep, NeonMasterPlan.Frame.yMin + y * ReliefStep);

    private void Contour(int x, int y, float level)
    {
        float a = relief[x, y] - level, b = relief[x + 1, y] - level, c = relief[x + 1, y + 1] - level, d = relief[x, y + 1] - level;
        bool ab = a < 0f != b < 0f, bc = b < 0f != c < 0f, cd = c < 0f != d < 0f, da = d < 0f != a < 0f;
        if (!ab && !bc && !cd && !da) return;
        Vector2 pa = ReliefPoint(x, y), pb = ReliefPoint(x + 1, y), pc = ReliefPoint(x + 1, y + 1), pd = ReliefPoint(x, y + 1);
        Vector2 first = default; bool open = false;
        void Cross(bool crossed, Vector2 p, Vector2 q, float u, float v)
        {
            if (!crossed) return;
            Vector2 at = Vector2.Lerp(p, q, u / (u - v));
            if (!open) { first = at; open = true; return; }
            contours.Add(first); contours.Add(at); open = false;
        }
        Cross(ab, pa, pb, a, b); Cross(bc, pb, pc, b, c); Cross(cd, pc, pd, c, d); Cross(da, pd, pa, d, a);
    }

    private readonly Dictionary<Vector2, Vector4> shore = new Dictionary<Vector2, Vector4>(); // inward normal sum, shallow width, edge count

    private void FindCoast()
    {
        coast.Clear(); shore.Clear();
        var edges = new Dictionary<(Vector2, Vector2), (int count, Vector2 inner)>();
        Rect frame = NeonMasterPlan.Frame;
        for (int f = 0; f < plan.Waters.Count; f++)
        {
            if (waterKinds[f] != FillKind.Water) continue;
            edges.Clear();
            Vector2[] t = plan.Waters[f].triangles;
            for (int i = 0; i + 2 < t.Length; i += 3)
            { Edge(t[i], t[i + 1], t[i + 2]); Edge(t[i + 1], t[i + 2], t[i]); Edge(t[i + 2], t[i], t[i + 1]); }
            foreach (var pair in edges)
            {
                if (pair.Value.count != 1) continue;
                Vector2 a = pair.Key.Item1, b = pair.Key.Item2, d = b - a;
                float length = d.magnitude;
                if (length < .01f || OnFrame(a, frame) && OnFrame(b, frame)) continue;
                Vector2 middle = (a + b) * .5f, inward = new Vector2(-d.y, d.x) / length;
                if (Vector2.Dot(inward, pair.Value.inner - middle) < 0f) inward = -inward;
                Vector2 outside = middle - inward * 2.5f, inside = middle + inward * 1.5f;
                // Shared borders of two water areas and piers are not a coast.
                if (NeonExactMapTerrain.WaterAt(outside.x, outside.y, out _) || !NeonExactMapTerrain.WaterAt(inside.x, inside.y, out _)) continue;
                coast.Add(new CoastEdge { a = a, b = b });
                float reach = Style.shallowMetres;
                while (reach > 6f && !Open(middle, inward, reach)) reach *= .72f;
                Shore(a, inward, reach); Shore(b, inward, reach);
            }
        }

        void Edge(Vector2 a, Vector2 b, Vector2 inner)
        {
            bool swap = a.x > b.x || a.x == b.x && a.y > b.y;
            var key = swap ? (b, a) : (a, b);
            edges.TryGetValue(key, out var value);
            edges[key] = (value.count + 1, inner);
        }
        void Shore(Vector2 p, Vector2 inward, float reach)
        {
            shore[p] = shore.TryGetValue(p, out var v)
                ? new Vector4(v.x + inward.x, v.y + inward.y, Mathf.Min(v.z, reach), v.w + 1f) : new Vector4(inward.x, inward.y, reach, 1f);
        }
        bool Open(Vector2 p, Vector2 inward, float reach)
        {
            // Keep clear of the opposite bank, so rivers never spill a band over land.
            Vector2 far = p + inward * reach * 1.5f, half = p + inward * reach * .75f;
            return (NeonExactMapTerrain.WaterAt(far.x, far.y, out _) || !frame.Contains(far)) && NeonExactMapTerrain.WaterAt(half.x, half.y, out _);
        }
    }

    private static bool OnFrame(Vector2 p, Rect frame) =>
        Mathf.Abs(p.x - frame.xMin) < 1f || Mathf.Abs(p.x - frame.xMax) < 1f || Mathf.Abs(p.y - frame.yMin) < 1f || Mathf.Abs(p.y - frame.yMax) < 1f;

    private static Mesh NewMesh(string name, bool dynamic = false)
    {
        var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
        if (dynamic) mesh.MarkDynamic();
        return mesh;
    }

    private void BuildGround()
    {
        var style = Style;
        Rect frame = NeonMasterPlan.Frame;
        var b = new NeonMapMeshBuilder(32768);
        b.color = style.outside; b.Rectangle(new Rect(-30000f, -30000f, 60000f, 60000f));
        b.color = style.land; b.Rectangle(frame);
        AddMeadow(b, style, frame);
        for (int i = 0; i < plan.Ground.Count; i++)
            if (groundKinds[i] != FillKind.Urban) { b.color = plan.Ground[i].color; b.Triangles(plan.Ground[i].triangles); }
        AddRelief(b, style);
        AddTrees(b, style, frame);
        for (int i = 0; i < plan.Ground.Count; i++)
            if (groundKinds[i] == FillKind.Urban) { b.color = plan.Ground[i].color; b.Triangles(plan.Ground[i].triangles); }
        AddLots(b, style);
        for (int i = 0; i < plan.Waters.Count; i++)
            if (waterKinds[i] != FillKind.Pier) { b.color = plan.Waters[i].color; b.Triangles(plan.Waters[i].triangles); }
        Color32 near = style.shallowWater, far = new Color(style.shallowWater.r, style.shallowWater.g, style.shallowWater.b, 0f);
        foreach (var edge in coast)
        {
            // Open ends of a shore taper off instead of stopping in a hard edge.
            Vector4 sa = shore[edge.a], sb = shore[edge.b];
            Vector2 ia = sa.w < 1.5f && !OnFrame(edge.a, frame) ? Vector2.zero : new Vector2(sa.x, sa.y).normalized * sa.z;
            Vector2 ib = sb.w < 1.5f && !OnFrame(edge.b, frame) ? Vector2.zero : new Vector2(sb.x, sb.y).normalized * sb.z;
            b.Quad(edge.a, edge.b, edge.b + ib, edge.a + ia, near, near, far, far);
        }
        for (int i = 0; i < plan.Waters.Count; i++)
            if (waterKinds[i] == FillKind.Pier) { b.color = plan.Waters[i].color; b.Triangles(plan.Waters[i].triangles); }
        // Everything outside the authored frame stays calm, including shore bands crossing its edge.
        b.color = style.outside;
        b.Rectangle(Rect.MinMaxRect(-30000f, -30000f, frame.xMin, 30000f)); b.Rectangle(Rect.MinMaxRect(frame.xMax, -30000f, 30000f, 30000f));
        b.Rectangle(Rect.MinMaxRect(frame.xMin, -30000f, frame.xMax, frame.yMin)); b.Rectangle(Rect.MinMaxRect(frame.xMin, frame.yMax, frame.xMax, 30000f));
        if (groundMesh == null) groundMesh = NewMesh("World map ground");
        b.Upload(groundMesh);
    }

    // Height tint plus light from the north-west, both from the real relief.
    private void AddRelief(NeonMapMeshBuilder b, NeonWorldMapStyleConfig style)
    {
        int columns = relief.GetLength(0), rows = relief.GetLength(1);
        var light = new Vector3(-.55f, .58f, .6f).normalized;
        Color32 Tint(int x, int y)
        {
            float t = Mathf.Clamp01(relief[x, y] / NeonExactMapTerrain.HillMaximum);
            return new Color(style.hillTop.r, style.hillTop.g, style.hillTop.b, t * t * .85f);
        }
        Color32 Shade(int x, int y)
        {
            float west = relief[Mathf.Max(0, x - 1), y], east = relief[Mathf.Min(columns - 1, x + 1), y];
            float south = relief[x, Mathf.Max(0, y - 1)], north = relief[x, Mathf.Min(rows - 1, y + 1)];
            const float exaggeration = 5f / (2f * ReliefStep);
            var normal = new Vector3((west - east) * exaggeration, (south - north) * exaggeration, 1f).normalized;
            float lit = Vector3.Dot(normal, light) - light.z;
            // Fades out towards flat ground, so the relief never ends in a hard edge.
            float strength = Mathf.Clamp01(Mathf.Abs(lit) * 2.2f) * style.hillShade * Mathf.SmoothStep(0f, 1f, relief[x, y] / 7f);
            return lit > 0f ? new Color(1f, .97f, .80f, strength * .75f) : new Color(.05f, .10f, .10f, strength);
        }
        for (int pass = 0; pass < 2; pass++)
            for (int y = 0; y + 1 < rows; y++) for (int x = 0; x + 1 < columns; x++)
            {
                if (Mathf.Max(Mathf.Max(relief[x, y], relief[x + 1, y]), Mathf.Max(relief[x, y + 1], relief[x + 1, y + 1])) < .5f) continue;
                Vector2 p0 = ReliefPoint(x, y), p1 = ReliefPoint(x, y + 1), p2 = ReliefPoint(x + 1, y + 1), p3 = ReliefPoint(x + 1, y);
                if (pass == 0) b.Quad(p0, p1, p2, p3, Tint(x, y), Tint(x, y + 1), Tint(x + 1, y + 1), Tint(x + 1, y));
                else b.Quad(p0, p1, p2, p3, Shade(x, y), Shade(x, y + 1), Shade(x + 1, y + 1), Shade(x + 1, y));
            }
    }

    // The real building plots give the blocks structure where no house stands.
    private static void AddLots(NeonMapMeshBuilder b, NeonWorldMapStyleConfig style)
    {
        foreach (var parcel in NeonMapUrbanLayout.Shared.Parcels)
        {
            var zone = style.Zone(parcel.AreaName);
            b.color = Color.Lerp(zone.ground, zone.building, style.lotContrast * Mathf.Lerp(.65f, 1.25f, parcel.MapShade));
            foreach (var part in parcel.BuildableParts)
                for (int i = 1; i + 1 < part.Length; i++) b.Triangle(part[0], part[i], part[i + 1]);
        }
    }

    // Soft patches keep wide meadows from looking like one flat colour.
    private static void AddMeadow(NeonMapMeshBuilder b, NeonWorldMapStyleConfig style, Rect frame)
    {
        if (style.meadowVariation < .004f) return;
        const float step = 330f;
        for (float z = frame.yMin + step * .5f; z < frame.yMax; z += step)
            for (float x = frame.xMin + step * .5f; x < frame.xMax; x += step)
            {
                float r0 = Hash(x, z, 31), r1 = Hash(z, x, 37), r2 = Hash(x - 9f, z + 13f, 41);
                Color tint = r0 > .5f ? new Color(.98f, .95f, .55f) : new Color(.02f, .20f, .10f);
                Vector2 centre = new Vector2(x + (r1 - .5f) * step, z + (r2 - .5f) * step);
                Soft(b, centre, Mathf.Lerp(150f, 320f, r2), Mathf.Lerp(.55f, 1f, r1), r0 * 6.28f, tint, style.meadowVariation * Mathf.Lerp(.5f, 1.6f, r1));
            }
    }

    private static void Soft(NeonMapMeshBuilder b, Vector2 centre, float radius, float squash, float turn, Color tint, float alpha)
    {
        Color32 inner = new Color(tint.r, tint.g, tint.b, alpha), outer = new Color(tint.r, tint.g, tint.b, 0f);
        float sin = Mathf.Sin(turn), cos = Mathf.Cos(turn);
        Vector2 previous = default;
        for (int i = 0; i <= 14; i++)
        {
            float angle = i * Mathf.PI * 2f / 14f, u = Mathf.Cos(angle) * radius, v = Mathf.Sin(angle) * radius * squash;
            Vector2 point = centre + new Vector2(u * cos - v * sin, u * sin + v * cos);
            if (i > 0) b.Triangle(centre, previous, point, inner, outer, outer);
            previous = point;
        }
    }

    private static void AddTrees(NeonMapMeshBuilder b, NeonWorldMapStyleConfig style, Rect frame)
    {
        float step = style.treeSpacing;
        if (step < 20f) return;
        int row = 0;
        for (float z = frame.yMin + step * .5f; z < frame.yMax; z += step, row++)
            for (float x = frame.xMin + step * (row % 2 == 0 ? .25f : .75f); x < frame.xMax; x += step)
            {
                float r0 = Hash(x, z, 3), r1 = Hash(z, x, 11), r2 = Hash(x + 17f, z - 5f, 23);
                var cover = NeonExactMapTerrain.CoverAt(x, z);
                bool woods = cover == NeonExactMapTerrain.Cover.Park, slope = cover == NeonExactMapTerrain.Cover.Hills;
                if (!(woods && r0 < .86f) && !(slope && r0 < .24f)) continue;
                Vector2 p = new Vector2(x + (r1 - .5f) * step * .8f, z + (r2 - .5f) * step * .8f);
                if (NeonExactMapTerrain.CoverAt(p.x, p.y) != cover) continue;
                float radius = Mathf.Lerp(8f, 15f, r2);
                b.color = Color.Lerp(style.tree, style.forest, r1 * .55f);
                b.Disc(p, radius, 7);
            }
    }

    private static float Hash(float x, float y, int seed)
    {
        float value = Mathf.Sin(x * 12.9898f + y * 78.233f + seed * 37.719f) * 43758.5453f;
        return value - Mathf.Floor(value);
    }

    // Only buildings that really stand in the world, coloured by their district.
    private void BuildBuildings()
    {
        var style = Style;
        var walls = new NeonMapMeshBuilder(12288); var shadows = new NeonMapMeshBuilder(12288);
        shadows.color = style.buildingShadow;
        foreach (var building in NeonMapUrbanLayout.Shared.Buildings)
        {
            if (!building.Placed) continue;
            var shape = NeonMapBuildingPhysicalEnvelope.For(building);
            Vector2[] p = shape.Corners();
            Vector2 drop = new Vector2(.7f, -.72f) * Mathf.Clamp(shape.Height * .32f, 2.5f, 16f);
            shadows.Quad(p[0] + drop, p[1] + drop, p[2] + drop, p[3] + drop);
            Color tint = style.Zone(plan.AreaName(shape.Center)).building;
            float variation = (Hash(shape.Center.x, shape.Center.y, 7) - .5f) * .10f + Mathf.Clamp01(shape.Height / 70f) * .12f;
            tint = variation >= 0f ? Color.Lerp(tint, Color.white, variation) : Color.Lerp(tint, Color.black, -variation);
            walls.color = tint;
            walls.Quad(p[0], p[1], p[2], p[3]);
        }
        if (buildingMesh == null) { buildingMesh = NewMesh("World map buildings"); shadowMesh = NewMesh("World map building shadows"); }
        walls.Upload(buildingMesh); shadows.Upload(shadowMesh);
    }

    private void BuildAsphalt()
    {
        var b = new NeonMapMeshBuilder(Mathf.Max(64, asphalt.Count)) { color = Color.Lerp(Style.minor.fill, Style.residential.fill, .55f) };
        b.Triangles(asphalt);
        if (asphaltMesh == null) asphaltMesh = NewMesh("World map asphalt");
        b.Upload(asphaltMesh);
    }

    private float RoadHalf(RoadLine road, float mpp, float blend)
    {
        var look = Style.Road(road.cls);
        return .5f * Mathf.Max(road.width, Mathf.Lerp(look.closePixels, look.overviewPixels, blend) * mpp);
    }

    // mpp = world metres per reference pixel (1080p), so 4K keeps the same look.
    private void RebuildStrokes(float mpp)
    {
        var style = Style;
        float blend = ZoomBlend(mpp);
        low.Clear(); casing.Clear(); fill.Clear();
        Rect frame = NeonMasterPlan.Frame;
        // Wide, calm bands set the race precincts apart from open country.
        if (style.raceZoneMetres > 1f)
        {
            low.color = style.raceZone;
            foreach (var road in roads)
                if (road.cls == NeonMasterPlan.RoadClass.Track)
                    low.Stroke(road.points, road.count, road.closed, style.raceZoneMetres * .5f + road.width * .5f, 20);
        }
        if (style.contourAlpha > .004f)
        {
            low.color = new Color(.16f, .14f, .06f, style.contourAlpha);
            for (int i = 0; i + 1 < contours.Count; i += 2) low.Segment(contours[i], contours[i + 1], .55f * mpp);
        }
        if (style.gridAlpha > .004f)
        {
            low.color = new Color(1f, 1f, 1f, style.gridAlpha);
            for (float x = frame.xMin; x <= frame.xMax + 1f; x += 1000f) low.Segment(new Vector2(x, frame.yMin), new Vector2(x, frame.yMax), .5f * mpp);
            for (float z = frame.yMin; z <= frame.yMax + 1f; z += 1000f) low.Segment(new Vector2(frame.xMin, z), new Vector2(frame.xMax, z), .5f * mpp);
        }
        low.color = style.coast;
        float coastHalf = style.coastPixels * .5f * Mathf.Max(mpp, .8f);
        foreach (var edge in coast)
        { low.Segment(edge.a, edge.b, coastHalf); low.Disc(edge.a, coastHalf, 8); }
        low.color = style.districtLine;
        foreach (var outline in plan.Outlines)
            if (outline.dashed) low.Dashes(outline.points, outline.points.Length, .8f * mpp, 9f * mpp, 7f * mpp);
        low.color = style.frameBorder;
        low.Segment(new Vector2(frame.xMin, frame.yMin), new Vector2(frame.xMax, frame.yMin), mpp);
        low.Segment(new Vector2(frame.xMin, frame.yMax), new Vector2(frame.xMax, frame.yMax), mpp);
        low.Segment(new Vector2(frame.xMin, frame.yMin), new Vector2(frame.xMin, frame.yMax), mpp);
        low.Segment(new Vector2(frame.xMax, frame.yMin), new Vector2(frame.xMax, frame.yMax), mpp);

        foreach (var road in roads)
        {
            var look = style.Road(road.cls);
            float half = RoadHalf(road, mpp, blend), outer = half + look.casingPixels * mpp;
            // Circuits lie on top of the public roads that end at them.
            var edgeTarget = road.cls == NeonMasterPlan.RoadClass.Track ? fill : casing;
            edgeTarget.color = look.casing;
            if (look.casingPixels > .02f) edgeTarget.Stroke(road.points, road.count, road.closed, outer, NeonMapMeshBuilder.SidesFor(outer / mpp));
            fill.color = look.fill;
            fill.Stroke(road.points, road.count, road.closed, half, NeonMapMeshBuilder.SidesFor(half / mpp));
        }
        if (lowMesh == null) { lowMesh = NewMesh("World map lines", true); casingMesh = NewMesh("World map road casings", true); fillMesh = NewMesh("World map road fills", true); }
        low.Upload(lowMesh); casing.Upload(casingMesh); fill.Upload(fillMesh);
    }

    private void RebuildRoute(IReadOnlyList<Vector2> points, Vector2 from, Vector2 to, float mpp)
    {
        var style = Style;
        route.Clear(); routeCount = 0;
        if (points != null && points.Count > 1)
        {
            routeCount = NeonMapMeshBuilder.Simplify(points, Mathf.Clamp(mpp * .25f, .12f, 3f), ref routeLine);
            float half = .5f * Mathf.Lerp(style.routeClosePixels, style.routeOverviewPixels, ZoomBlend(mpp)) * mpp, outer = half + style.routeCasingPixels * mpp;
            Vector2 first = routeLine[0], last = routeLine[routeCount - 1];
            route.color = style.routeCasing;
            // Dotted ends show the stretch between the road and an off-road target.
            Dots(first, from, outer * .62f, half * 2.6f); Dots(last, to, outer * .62f, half * 2.6f);
            route.Stroke(routeLine, routeCount, false, outer, NeonMapMeshBuilder.SidesFor(outer / mpp));
            route.color = style.routeColor;
            Dots(first, from, half * .55f, half * 2.6f); Dots(last, to, half * .55f, half * 2.6f);
            route.Stroke(routeLine, routeCount, false, half, NeonMapMeshBuilder.SidesFor(half / mpp));
        }
        if (routeMesh == null) routeMesh = NewMesh("World map GPS route", true);
        route.Upload(routeMesh);

        void Dots(Vector2 a, Vector2 b, float radius, float spacing)
        {
            float length = Vector2.Distance(a, b);
            if (length < spacing * .8f || length > 1500f) return;
            int count = Mathf.Min(64, Mathf.FloorToInt(length / spacing));
            for (int i = 1; i <= count; i++) route.Disc(Vector2.Lerp(a, b, i * spacing / length), radius, 12);
        }
    }

    // Call during Repaint. Redraws the picture only when something changed.
    private Texture Render(Rect viewport, Vector2 center, float span, float uiScale,
        IReadOnlyList<Vector2> points, long revision, Vector2 from, Vector2 to)
    {
        Prepare();
        int width = Mathf.Max(8, Mathf.RoundToInt(viewport.width)), height = Mathf.Max(8, Mathf.RoundToInt(viewport.height));
        bool fresh = EnsureTarget(width, height);
        int bucket = Mathf.RoundToInt(Mathf.Log(span / viewport.width * uiScale) * ZoomStepsPerE);
        float mpp = Mathf.Exp(bucket / ZoomStepsPerE);
        if (bucket != strokeBucket) { strokeBucket = bucket; RebuildStrokes(mpp); fresh = true; }
        long routeKey = points == null ? -1 : revision;
        if (bucket != routeBucket || routeKey != routeRevision)
        { routeBucket = bucket; routeRevision = routeKey; RebuildRoute(points, from, to, mpp); fresh = true; }
        if (!fresh && shownCenter == center && shownSpan == span && shownScale == uiScale && shownRoute == routeKey && shownRevision == preparedRevision)
            return target;
        shownCenter = center; shownSpan = span; shownScale = uiScale; shownRoute = routeKey; shownRevision = preparedRevision;

        float halfWidth = span * .5f, halfHeight = halfWidth * viewport.height / viewport.width;
        RenderTexture previous = RenderTexture.active;
        Graphics.SetRenderTarget(target);
        GL.PushMatrix();
        GL.LoadPixelMatrix(center.x - halfWidth, center.x + halfWidth, center.y - halfHeight, center.y + halfHeight);
        GL.modelview = Matrix4x4.identity;
        Material material = Paint;
        material.mainTexture = Texture2D.whiteTexture;
        if (material.SetPass(0))
        {
            float exact = span / viewport.width * uiScale;
            Graphics.DrawMeshNow(groundMesh, Matrix4x4.identity);
            Graphics.DrawMeshNow(lowMesh, Matrix4x4.identity);
            if (exact < 5.5f) Graphics.DrawMeshNow(shadowMesh, Matrix4x4.identity);
            Graphics.DrawMeshNow(buildingMesh, Matrix4x4.identity);
            Graphics.DrawMeshNow(casingMesh, Matrix4x4.identity);
            if (exact < 2.4f) Graphics.DrawMeshNow(asphaltMesh, Matrix4x4.identity);
            Graphics.DrawMeshNow(fillMesh, Matrix4x4.identity);
            if (routeCount > 1) Graphics.DrawMeshNow(routeMesh, Matrix4x4.identity);
        }
        else shownSpan = -1f;
        GL.PopMatrix();
        RenderTexture.active = previous;
        return target;
    }

    // Copies raw display values, so every style colour appears exactly as set in the inspector.
    internal void Draw(Rect viewport, Vector2 center, float span, float uiScale, IReadOnlyList<Vector2> points, long revision, Vector2 from, Vector2 to)
    {
        Texture picture = Render(viewport, center, span, uiScale, points, revision, from, to);
        Material material = Paint;
        material.mainTexture = picture;
        if (!material.SetPass(0)) return;
        GL.PushMatrix();
        GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
        GL.modelview = Matrix4x4.identity;
        GL.Begin(GL.QUADS);
        GL.Color(Color.white);
        GL.TexCoord2(0f, 1f); GL.Vertex3(viewport.xMin, viewport.yMin, 0f);
        GL.TexCoord2(1f, 1f); GL.Vertex3(viewport.xMax, viewport.yMin, 0f);
        GL.TexCoord2(1f, 0f); GL.Vertex3(viewport.xMax, viewport.yMax, 0f);
        GL.TexCoord2(0f, 0f); GL.Vertex3(viewport.xMin, viewport.yMax, 0f);
        GL.End();
        GL.PopMatrix();
    }

    private bool EnsureTarget(int width, int height)
    {
        if (target != null && target.width == width && target.height == height && target.IsCreated()) return false;
        Release();
        // Raw display values, exactly like the immediate-mode map drawing before.
        target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
        { name = "World map picture", antiAliasing = 4, useMipMap = false, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        target.Create();
        return true;
    }

    // Small arrowheads run along the route at a constant distance on screen.
    internal void DrawRouteArrows(Texture arrow, Rect viewport, Vector2 center, float span, float uiScale)
    {
        var style = Style;
        if (routeCount < 2 || style.routeArrowSpacing < 12f) return;
        float perPixel = span / viewport.width, spacing = style.routeArrowSpacing * uiScale * perPixel;
        float blend = ZoomBlend(perPixel * uiScale);
        float size = style.routeArrowSize * uiScale * Mathf.Lerp(1.08f, .74f, blend) * .5f;
        float phase = Mathf.Repeat(Clock * style.routeArrowSpeed * uiScale * perPixel, spacing);
        Rect inner = new Rect(viewport.x + size * 1.5f, viewport.y + size * 1.5f, viewport.width - size * 3f, viewport.height - size * 3f);
        float halfWidth = span * .5f, halfHeight = halfWidth * viewport.height / viewport.width;
        Material material = Paint;
        material.mainTexture = arrow;
        if (material.SetPass(0))
        {
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
            GL.modelview = Matrix4x4.identity;
            GL.Begin(GL.QUADS);
            GL.Color(style.routeArrow);
            float travelled = 0f, next = phase + spacing * .5f;
            for (int i = 1; i < routeCount; i++)
            {
                Vector2 a = routeLine[i - 1], b = routeLine[i], d = b - a;
                float length = d.magnitude;
                if (length < .0001f) continue;
                if (Mathf.Max(a.x, b.x) < center.x - halfWidth || Mathf.Min(a.x, b.x) > center.x + halfWidth ||
                    Mathf.Max(a.y, b.y) < center.y - halfHeight || Mathf.Min(a.y, b.y) > center.y + halfHeight)
                {
                    travelled += length;
                    if (next < travelled) next += Mathf.Ceil((travelled - next) / spacing) * spacing;
                    continue;
                }
                d /= length;
                Vector2 forward = new Vector2(d.x, -d.y) * size, side = new Vector2(-forward.y, forward.x);
                for (; next < travelled + length; next += spacing)
                {
                    Vector2 world = a + d * (next - travelled);
                    Vector2 p = new Vector2(viewport.center.x + (world.x - center.x) / perPixel, viewport.center.y - (world.y - center.y) / perPixel);
                    if (!inner.Contains(p)) continue;
                    // The picture points up: its top edge leads.
                    Corner(p + forward - side, 0f, 1f); Corner(p + forward + side, 1f, 1f);
                    Corner(p - forward + side, 1f, 0f); Corner(p - forward - side, 0f, 0f);
                }
                travelled += length;
            }
            GL.End();
            GL.PopMatrix();
        }

        void Corner(Vector2 p, float u, float v) { GL.TexCoord2(u, v); GL.Vertex3(p.x, p.y, 0f); }
    }

    internal void Release()
    {
        shownSpan = -1f;
        if (target == null) return;
        target.Release(); Object.Destroy(target); target = null;
    }

    internal void Dispose()
    {
        Release();
        foreach (var mesh in new[] { groundMesh, shadowMesh, buildingMesh, asphaltMesh, lowMesh, casingMesh, fillMesh, routeMesh })
            if (mesh != null) Object.Destroy(mesh);
        groundMesh = shadowMesh = buildingMesh = asphaltMesh = lowMesh = casingMesh = fillMesh = routeMesh = null;
        if (paint != null) Object.Destroy(paint);
        paint = null; prepared = false; strokeBucket = routeBucket = int.MinValue;
    }
}
