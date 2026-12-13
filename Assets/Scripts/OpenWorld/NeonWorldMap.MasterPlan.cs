using System.Collections.Generic;
using UnityEngine;

// Draws the authored district plan (NeonMasterPlan) for the world map and the
// minimap as one continuous landscape: the 7 x 7 km world, the Suzuka site to
// the east and the Neon Ring precinct to the south share one frame, one land
// surface and one road and track style. Both circuits keep their real geometry.
public sealed partial class NeonWorldMap
{
    private NeonMasterPlan plan;
    private bool PlanReady => plan != null;

    private static readonly Color PlanCasing = new Color(.025f, .06f, .075f);
    private static readonly Color PlanMotorwayCasing = new Color(.10f, .26f, .38f);
    private static readonly Color PlanBlockDark = new Color(.17f, .235f, .265f);
    private static readonly Color PlanBlockLight = new Color(.25f, .32f, .35f);
    private static readonly Color PlanTrack = new Color(.94f, .96f, .96f);
    private static readonly Color[] PlanRoadColors =
    {
        new Color(.34f, .42f, .45f),   // Residential
        new Color(.40f, .55f, .54f),   // Service
        new Color(.62f, .69f, .72f),   // Minor
        new Color(.85f, .89f, .91f),   // Main
        new Color(.95f, .98f, 1f),     // Motorway
        new Color(.94f, .96f, .96f)    // Track
    };
    private static readonly float[] PlanRoadMetres = { 8f, 7f, 13f, 20f, 34f, 14f };
    private static readonly float[] PlanRoadPixels = { 1.1f, 1.2f, 2f, 3.4f, 5.5f, 2.6f };

    // Only these four original circuit/link arrays are immutable surveyed
    // sources. Never cache the mutable two-point corridorDrawLine buffer.
    private readonly Dictionary<object, Vector4> planReferenceBounds = new Dictionary<object, Vector4>();
    private void CachePlanReferenceBounds(IReadOnlyList<Vector3> points)
    {
        if (points == null || points.Count < 2) return;
        float x0 = points[0].x, z0 = points[0].z, x1 = x0, z1 = z0;
        for (int i = 1; i < points.Count; i++)
        { var p = points[i]; x0 = Mathf.Min(x0, p.x); z0 = Mathf.Min(z0, p.z); x1 = Mathf.Max(x1, p.x); z1 = Mathf.Max(z1, p.z); }
        // Raw extrema avoid Rect width/subtraction/addition round-trip error.
        planReferenceBounds[points] = new Vector4(x0, z0, x1, z1);
    }

    private bool CullPlanReference(IReadOnlyList<Vector3> points, float width, Rect world)
    {
        if (!planReferenceBounds.TryGetValue(points, out var bounds)) return false;
        float half = width * .5f;
        return bounds.z + half < world.xMin || bounds.x - half > world.xMax ||
            bounds.w + half < world.yMin || bounds.y - half > world.yMax;
    }

    private void InitializeMasterPlan()
    {
        plan = NeonMasterPlan.Load();
        planReferenceBounds.Clear();
        if (plan != null)
        {
            CachePlanReferenceBounds(NeonRingCircuit.Centerline);
            CachePlanReferenceBounds(NeonRingCircuit.AccessLine);
            CachePlanReferenceBounds(NeonSuzukaCircuit.Centerline);
            CachePlanReferenceBounds(NeonSuzukaCircuit.AccessLine);
        }
        if (plan == null) Debug.LogWarning("Master plan unavailable; previous map rendering retained.");
        InitializeMapLook();
    }

    private static float PlanRoadWidth(NeonMasterPlan.RoadClass cls, float metresPerPixel) =>
        Mathf.Max(PlanRoadMetres[(int)cls], PlanRoadPixels[(int)cls] * metresPerPixel);

    // Called between GL.Begin(TRIANGLES) and GL.End with the untextured material.
    private void DrawMasterPlan(Rect viewport, Vector2 mapCenter, float span, bool large, Rect world)
    {
        if(NeonReferenceWorldRevision.Enabled)
        {DrawReferenceWorld(viewport,mapCenter,span,large,world);return;}
        float mpp = span / viewport.width;
        Rect square = NeonMasterPlan.Bounds;
        if (large)
        {
            GL.Color(NeonMasterPlan.Outside);
            DrawWorldRect(Rect.MinMaxRect(world.xMin, world.yMin, world.xMax, world.yMax), viewport, mapCenter, span, true, world);
        }
        // One land surface under the whole frame; sea, forest and hills of the
        // plan continue across the 7 km edge into both circuit extensions.
        GL.Color(NeonMasterPlan.Land);
        DrawWorldRect(NeonMasterPlan.Frame, viewport, mapCenter, span, large, world);

        foreach (var fill in plan.Ground) PlanFill(fill, viewport, mapCenter, span, large, world);
        // The large map shows the plan's districts; the minimap shows the real
        // buildings and roads under the car, so its position is exact.
        if (!large) DrawMiniCityBlocks(viewport, mapCenter, span, world);
        else if (mpp < 16f)
        {
            int x0 = PlanCell(world.xMin, NeonMasterPlan.MinX), x1 = PlanCell(world.xMax, NeonMasterPlan.MinX);
            int y0 = PlanCell(world.yMin, NeonMasterPlan.MinZ), y1 = PlanCell(world.yMax, NeonMasterPlan.MinZ);
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                foreach (var block in plan.Blocks[y * NeonMasterPlan.BlockCells + x])
                {
                    GL.Color(Color.Lerp(PlanBlockDark, PlanBlockLight, block.shade));
                    DrawWorldRect(block.rect, viewport, mapCenter, span, large, world);
                }
        }
        foreach (var fill in plan.Waters) PlanFill(fill, viewport, mapCenter, span, large, world);

        foreach (var outline in plan.Outlines)
        {
            if (!outline.bounds.Overlaps(world)) continue;
            GL.Color(outline.color);
            float half = Mathf.Max(1.5f, (outline.dashed ? .75f : .5f) * mpp);
            if (outline.dashed) PlanDashes(outline.points, half, 9f * mpp, 6f * mpp, viewport, mapCenter, span, large, world);
            else for (int i = 1; i < outline.points.Length; i++) PlanSegment(outline.points[i - 1], outline.points[i], half, viewport, mapCenter, span, large, world);
        }

        if (!large) DrawMiniRealRoads(viewport, mapCenter, span, world);
        // Lines are sorted by class, so each class is cased and filled before
        // the next more important one is laid over it.
        int start = 0;
        while (large && start < plan.Lines.Count)
        {
            NeonMasterPlan.RoadClass cls = plan.Lines[start].cls;
            int end = start;
            while (end < plan.Lines.Count && plan.Lines[end].cls == cls) end++;
            float width = PlanRoadWidth(cls, mpp);
            bool service = cls == NeonMasterPlan.RoadClass.Service;
            bool minorDetail = cls == NeonMasterPlan.RoadClass.Residential || service;
            if (!(minorDetail && mpp > 22f))
            {
                if (!minorDetail)
                {
                    GL.Color(cls == NeonMasterPlan.RoadClass.Motorway ? PlanMotorwayCasing : PlanCasing);
                    float casing = width * .5f + Mathf.Max(2f, (cls == NeonMasterPlan.RoadClass.Track ? 2.2f : 1.2f) * mpp);
                    for (int i = start; i < end; i++) PlanStrip(plan.Lines[i], casing, viewport, mapCenter, span, large, world);
                }
                GL.Color(PlanRoadColors[(int)cls]);
                for (int i = start; i < end; i++)
                {
                    var line = plan.Lines[i];
                    if (service) { if (line.bounds.Overlaps(world)) PlanDashes(line.points, width * .5f, 7f * mpp, 5f * mpp, viewport, mapCenter, span, large, world); }
                    else PlanStrip(line, width * .5f, viewport, mapCenter, span, large, world);
                }
            }
            start = end;
        }

        // The real circuits and their link roads, in exactly the plan's style:
        // main-road and minor-road widths, casing and colours; both circuits
        // like the planned Rennsport-Ost track.
        float main = PlanRoadWidth(NeonMasterPlan.RoadClass.Main, mpp), minor = PlanRoadWidth(NeonMasterPlan.RoadClass.Minor, mpp);
        float track = PlanRoadWidth(NeonMasterPlan.RoadClass.Track, mpp), linkCasing = Mathf.Max(2f, 1.2f * mpp), trackCasing = Mathf.Max(2f, 2.2f * mpp);
        for (int pass = 0; pass < 2; pass++)
        {
            float grow = pass == 0 ? linkCasing * 2f : 0f;
            GL.Color(pass == 0 ? PlanCasing : PlanRoadColors[(int)NeonMasterPlan.RoadClass.Main]);
            foreach (var leg in NeonEastLink.Straights)
            {
                corridorDrawLine[0] = leg.Point(leg.Start);
                corridorDrawLine[1] = leg.Point(leg.End);
                PlanEastLine(corridorDrawLine, main + grow, square.xMax, viewport, mapCenter, span, large, world);
            }
            foreach (var road in NeonPhase5A2RegionalRoads.Roads)
                if (NeonEastLink.IsConnector(road.Id)) PlanEastLine(road.Centerline, main + grow, square.xMax, viewport, mapCenter, span, large, world);
            if (pass == 1) GL.Color(PlanRoadColors[(int)NeonMasterPlan.RoadClass.Minor]);
            PlanEastLine(NeonRingCircuit.AccessLine, minor + grow, float.NegativeInfinity, viewport, mapCenter, span, large, world);
            PlanEastLine(NeonSuzukaCircuit.AccessLine, minor + grow, float.NegativeInfinity, viewport, mapCenter, span, large, world);
        }
        GL.Color(PlanCasing);
        PlanEastLine(NeonRingCircuit.Centerline, track + trackCasing * 2f, float.NegativeInfinity, viewport, mapCenter, span, large, world);
        PlanEastLine(NeonSuzukaCircuit.Centerline, track + trackCasing * 2f, float.NegativeInfinity, viewport, mapCenter, span, large, world);
        GL.Color(PlanTrack);
        PlanEastLine(NeonRingCircuit.Centerline, track, float.NegativeInfinity, viewport, mapCenter, span, large, world);
        PlanEastLine(NeonSuzukaCircuit.Centerline, track, float.NegativeInfinity, viewport, mapCenter, span, large, world);
    }

    private void DrawMiniCityBlocks(Rect viewport, Vector2 mapCenter, float span, Rect world)
    {
        GL.Color(PlanBlockDark);
        foreach (var site in citySites)
        {
            var footprint = new Rect(site.center.x - site.width * .5f, site.center.y - site.depth * .5f, site.width, site.depth);
            if (footprint.Overlaps(world)) DrawWorldRect(footprint, viewport, mapCenter, span, false, world);
        }
    }

    // The drivable network as built today (the same sources as GPS and the
    // road colliders), drawn in the plan's road style. Until the planned roads
    // are built, this keeps the arrow on the asphalt the car is really on.
    private void DrawExactRoadSurfaces(Rect viewport,Vector2 mapCenter,float span,bool large,Rect world)
    {
        GL.Color(PlanRoadColors[(int)NeonMasterPlan.RoadClass.Minor]);
        DrawIndexedMapTriangles(geometry.Triangles, viewport, mapCenter, span, large, world);
    }

    private void DrawMiniRealRoads(Rect viewport, Vector2 mapCenter, float span, Rect world)
    {
        if(NeonExactRoadWorld.Enabled){DrawExactRoadSurfaces(viewport,mapCenter,span,false,world);return;}
        float mpp = span / viewport.width, edge = Mathf.Max(1.2f, 1.2f * mpp);
        Rect inWorld = Intersect(world, NeonWorldBounds.World), inRing = Intersect(world, NeonWorldBounds.RingPrecinct);
        for (int pass = 0; pass < 2; pass++)
        {
            float grow = pass == 0 ? edge : 0f;
            GL.Color(pass == 0 ? PlanCasing : PlanRoadColors[(int)NeonMasterPlan.RoadClass.Minor]);
            foreach (Rect road in geometry.Rectangles)
            {
                if (!road.Overlaps(world)) continue;
                Rect r = Rect.MinMaxRect(road.xMin - grow, road.yMin - grow, road.xMax + grow, road.yMax + grow);
                if (inWorld.width > 0f) DrawWorldRect(r, viewport, mapCenter, span, false, inWorld);
                if (inRing.width > 0f) DrawWorldRect(r, viewport, mapCenter, span, false, inRing);
            }
            if (pass == 1)
                for (int i = 0; i + 2 < geometry.Triangles.Count; i += 3)
                {
                    Vector2 a = geometry.Triangles[i], b = geometry.Triangles[i + 1], c = geometry.Triangles[i + 2];
                    if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < world.xMin || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > world.xMax ||
                        Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < world.yMin || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > world.yMax) continue;
                    if (!NeonWorldBounds.Playable((a + b + c) / 3f)) continue;
                    DrawSurfaceTriangle(a, b, c, viewport, mapCenter, span, false);
                }
            foreach (var road in NeonPhase5AIntegration.PilotNetwork.Roads) MiniLine(road.Centerline, road.Width + grow * 2f, viewport, mapCenter, span, world);
            foreach (var road in NeonPhase5A3ResidentialRoads.Network.Roads) MiniLine(road.Centerline, road.Width + grow * 2f, viewport, mapCenter, span, world);
            foreach (var road in NeonPhase5A2RegionalRoads.Roads) MiniLine(road.Centerline, NeonPhase5A2RegionalRoads.Width + grow * 2f, viewport, mapCenter, span, world);
            foreach (var leg in NeonEastLink.Straights)
            {
                corridorDrawLine[0] = leg.Point(leg.Start); corridorDrawLine[1] = leg.Point(leg.End);
                MiniLine(corridorDrawLine, NeonOpenWorldRoads.RoadWidth + grow * 2f, viewport, mapCenter, span, world);
            }
            foreach (var site in NeonDestinations.All)
            {
                corridorDrawLine[0] = site.RoadStart; corridorDrawLine[1] = site.RoadEnd;
                MiniLine(corridorDrawLine, site.EntryHalfWidth * 2f + grow * 2f, viewport, mapCenter, span, world);
            }
            MiniLine(NeonRingCircuit.AccessLine, 10f + grow * 2f, viewport, mapCenter, span, world);
            MiniLine(NeonSuzukaCircuit.AccessLine, 10f + grow * 2f, viewport, mapCenter, span, world);
        }
        for (int pass = 0; pass < 2; pass++)
        {
            GL.Color(pass == 0 ? PlanMotorwayCasing : PlanRoadColors[(int)NeonMasterPlan.RoadClass.Motorway]);
            foreach (var road in geometry.AdditionalRoads)
                if (road.Layer == NeonPhase5A3RoadGraph.Layer.Motorway)
                    MiniLine(road.Centerline, road.Width + (pass == 0 ? edge * 2f : 0f), viewport, mapCenter, span, world);
        }
    }

    private void MiniLine(IReadOnlyList<Vector3> points, float width, Rect viewport, Vector2 mapCenter, float span, Rect world)
    {
        float half = width * .5f;
        for (int i = 1; i < points.Count; i++)
        {
            Vector2 a = Position(points[i - 1]), b = Position(points[i]);
            if (Mathf.Max(a.x, b.x) + half < world.xMin || Mathf.Min(a.x, b.x) - half > world.xMax ||
                Mathf.Max(a.y, b.y) + half < world.yMin || Mathf.Min(a.y, b.y) - half > world.yMax) continue;
            if (!NeonWorldBounds.Playable((a + b) * .5f)) continue;
            PlanSegment(a, b, half, viewport, mapCenter, span, false, world);
            // Round joint so bends stay closed at the minimap's close zoom.
            for (int k = 0; k < 6; k++)
            {
                float t0 = k * Mathf.PI / 3f, t1 = (k + 1) * Mathf.PI / 3f;
                DrawSurfaceTriangle(b, b + new Vector2(Mathf.Cos(t0), Mathf.Sin(t0)) * half, b + new Vector2(Mathf.Cos(t1), Mathf.Sin(t1)) * half, viewport, mapCenter, span, false);
            }
        }
    }

    private static Rect Intersect(Rect a, Rect b)
    {
        float x0 = Mathf.Max(a.xMin, b.xMin), y0 = Mathf.Max(a.yMin, b.yMin), x1 = Mathf.Min(a.xMax, b.xMax), y1 = Mathf.Min(a.yMax, b.yMax);
        return x1 > x0 && y1 > y0 ? Rect.MinMaxRect(x0, y0, x1, y1) : new Rect(0f, 0f, 0f, 0f);
    }

    private static int PlanCell(float world, float min) =>
        Mathf.Clamp((int)((world - min) / NeonMasterPlan.WorldSize * NeonMasterPlan.BlockCells), 0, NeonMasterPlan.BlockCells - 1);

    private void PlanFill(NeonMasterPlan.Fill fill, Rect viewport, Vector2 mapCenter, float span, bool large, Rect world)
    {
        if (!fill.bounds.Overlaps(world)) return;
        GL.Color(fill.color);
        Vector2[] t = fill.triangles;
        DrawIndexedMapTriangles(t, viewport, mapCenter, span, large, world);
    }

    private void PlanStrip(NeonMasterPlan.Line line, float half, Rect viewport, Vector2 mapCenter, float span, bool large, Rect world)
    {
        if (line.bounds.xMax + half < world.xMin || line.bounds.xMin - half > world.xMax ||
            line.bounds.yMax + half < world.yMin || line.bounds.yMin - half > world.yMax) return;
        Vector2[] p = line.points, n = line.normals;
        for (int i = 1; i < p.Length; i++)
        {
            Vector2 a = p[i - 1], b = p[i];
            if (Mathf.Max(a.x, b.x) + half * 2f < world.xMin || Mathf.Min(a.x, b.x) - half * 2f > world.xMax ||
                Mathf.Max(a.y, b.y) + half * 2f < world.yMin || Mathf.Min(a.y, b.y) - half * 2f > world.yMax) continue;
            Vector2 na = n[i - 1] * half, nb = n[i] * half;
            DrawSurfaceTriangle(a + na, b + nb, b - nb, viewport, mapCenter, span, large);
            DrawSurfaceTriangle(a + na, b - nb, a - na, viewport, mapCenter, span, large);
        }
    }

    private void PlanSegment(Vector2 a, Vector2 b, float half, Rect viewport, Vector2 mapCenter, float span, bool large, Rect world)
    {
        if (Mathf.Max(a.x, b.x) + half < world.xMin || Mathf.Min(a.x, b.x) - half > world.xMax ||
            Mathf.Max(a.y, b.y) + half < world.yMin || Mathf.Min(a.y, b.y) - half > world.yMax) return;
        Vector2 direction = b - a;
        if (direction.sqrMagnitude < .0001f) return;
        direction.Normalize();
        Vector2 n = new Vector2(-direction.y, direction.x) * half;
        DrawSurfaceTriangle(a + n, b + n, b - n, viewport, mapCenter, span, large);
        DrawSurfaceTriangle(a + n, b - n, a - n, viewport, mapCenter, span, large);
    }

    // The pattern runs continuously along the whole line, across its vertices.
    private void PlanDashes(IReadOnlyList<Vector2> points, float half, float dash, float gap, Rect viewport, Vector2 mapCenter, float span, bool large, Rect world)
    {
        float period = dash + gap, travelled = 0f;
        if (period < .01f) return;
        for (int i = 1; i < points.Count; i++)
        {
            Vector2 a = points[i - 1], b = points[i];
            float length = Vector2.Distance(a, b);
            if (length < .001f) continue;
            if (Mathf.Max(a.x, b.x) < world.xMin || Mathf.Min(a.x, b.x) > world.xMax ||
                Mathf.Max(a.y, b.y) < world.yMin || Mathf.Min(a.y, b.y) > world.yMax) { travelled += length; continue; }
            Vector2 direction = (b - a) / length;
            float t = -(travelled % period);
            for (; t < length; t += period)
            {
                float from = Mathf.Max(0f, t), to = Mathf.Min(length, t + dash);
                if (to > from) PlanSegment(a + direction * from, a + direction * to, half, viewport, mapCenter, span, large, world);
            }
            travelled += length;
        }
    }

    private void PlanEastLine(IReadOnlyList<Vector3> points, float width, float minimumX, Rect viewport, Vector2 mapCenter, float span, bool large, Rect world)
    {
        if (CullPlanReference(points, width, world)) return;
        for (int i = 1; i < points.Count; i++)
        {
            if (points[i - 1].x < minimumX && points[i].x < minimumX) continue;
            Vector2 a = Position(points[i - 1]), b = Position(points[i]);
            float half = width * .5f;
            PlanSegment(a, b, half, viewport, mapCenter, span, large, world);
            // Round joints keep curves closed once the line is wider than a few pixels.
            if (i + 1 < points.Count && half > span / viewport.width * 1.5f &&
                b.x + half >= world.xMin && b.x - half <= world.xMax && b.y + half >= world.yMin && b.y - half <= world.yMax)
                for (int k = 0; k < 6; k++)
                {
                    float t0 = k * Mathf.PI / 3f, t1 = (k + 1) * Mathf.PI / 3f;
                    DrawSurfaceTriangle(b, b + new Vector2(Mathf.Cos(t0), Mathf.Sin(t0)) * half, b + new Vector2(Mathf.Cos(t1), Mathf.Sin(t1)) * half, viewport, mapCenter, span, large);
                }
        }
    }

    // Dark casing below a solid, bright core with round joins, on both map
    // sizes. The large map draws its route from the cached cartography.
    private void DrawPlanRoute(Rect viewport, Vector2 mapCenter, float span, bool large, Rect world)
    {
        var look = MapStyle;
        var route = gps.Points;
        float mpp = span / viewport.width;
        float half = mpp * (large ? look.routeOverviewPixels : look.routeMinimapPixels) * .5f, outer = half + mpp * Mathf.Min(1.8f, look.routeCasingPixels);
        GL.Color(look.routeCasing);
        var ranges=RouteRanges();
        for(int block=0;block<ranges.BlockCount;block++)
        {
            if(!RouteBlockCullBypass&&!ranges.Visible(block,outer,world))continue;
            for (int i = Mathf.Max(1,ranges.First(block)); i < ranges.End(block); i++)
            {
                PlanSegment(route[i - 1], route[i], outer, viewport, mapCenter, span, large, world);
                if (i + 1 >= route.Count) continue;
                // Only visible corners need a joint below the rounded core.
                Vector2 before = route[i] - route[i - 1], after = route[i + 1] - route[i];
                if (Vector2.Dot(before, after) > .985f * before.magnitude * after.magnitude || !NeonMapDrawSpatialIndex.JoinOverlaps(route[i], outer, world)) continue;
                for (int side = 0; side < 8; side++)
                    DrawSurfaceTriangle(route[i], route[i] + routeJoinDirections[side] * outer, route[i] + routeJoinDirections[side + 1] * outer, viewport, mapCenter, span, large);
            }
        }
        GL.Color(look.routeColor);
        DrawRoute(viewport, mapCenter, span, large);
    }

    private void DrawPlanLabels(Rect viewport, Vector2 mapCenter, float span)
    {
        float s = MapScale;
        foreach (var item in plan.Labels)
        {
            bool major = item.style == NeonMasterPlan.LabelStyle.Major;
            bool shield = item.style == NeonMasterPlan.LabelStyle.Shield;
            Vector2 screen = Project(item.position, viewport, mapCenter, span, true);
            GUIStyle style = major ? planMajorLabel : overviewLabel;
            float width = Mathf.Ceil(style.CalcSize(new GUIContent(item.text)).x) + (shield ? 14f : 22f) * s;
            float height = (major ? 30f : shield ? 22f : 24f) * s;
            Rect rect = new Rect(screen.x - width * .5f, screen.y - height * .5f, width, height);
            if (rect.xMin < viewport.xMin || rect.xMax > viewport.xMax || rect.yMin < viewport.yMin || rect.yMax > viewport.yMax) continue;
            if (shield)
            {
                NeonGarageMenuTheme.Fill(rect, new Color(.30f, .62f, .95f));
                NeonGarageMenuTheme.Fill(new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height - 4f), new Color(.035f, .11f, .20f));
            }
            else NeonGarageMenuTheme.Fill(rect, new Color(.02f, .05f, .065f, .92f));
            Color previous = style.normal.textColor;
            style.normal.textColor = shield ? new Color(.55f, .80f, 1f)
                : item.style == NeonMasterPlan.LabelStyle.District ? new Color(.86f, .95f, .97f) : Color.white;
            GUI.Label(rect, item.text, style);
            style.normal.textColor = previous;
        }
    }

    // Kilometre scales along the left and bottom edge over the whole frame (0-10 km by 0-8 km).
    private void DrawPlanAxes(Rect map)
    {
        float s = MapScale;
        float step = worldSpan > 5000f ? 1000f : worldSpan > 2600f ? 500f : worldSpan > 1100f ? 200f : 100f;
        float halfWidth = worldSpan * .5f, halfHeight = worldSpan * map.height / map.width * .5f;
        Color tick = NeonGarageMenuTheme.Line;
        TextAnchor previous = small.alignment;
        small.alignment = TextAnchor.MiddleRight;
        Rect frame = NeonMasterPlan.Frame;
        float first = frame.yMin + Mathf.Ceil(Mathf.Max(0f, center.y - halfHeight - frame.yMin) / step) * step;
        for (float z = first; z <= Mathf.Min(frame.yMax, center.y + halfHeight) + .5f; z += step)
        {
            float y = map.center.y - (z - center.y) * map.width / worldSpan;
            NeonGarageMenuTheme.Fill(new Rect(map.x - 7f * s, y, 7f * s, 1f), tick);
            GUI.Label(new Rect(map.x - 60f * s, y - 10f * s, 49f * s, 20f * s), PlanKilometres(z - frame.yMin, step), small);
        }
        small.alignment = TextAnchor.UpperCenter;
        first = frame.xMin + Mathf.Ceil(Mathf.Max(0f, center.x - halfWidth - frame.xMin) / step) * step;
        for (float x = first; x <= Mathf.Min(frame.xMax, center.x + halfWidth) + .5f; x += step)
        {
            float px = map.center.x + (x - center.x) * map.width / worldSpan;
            NeonGarageMenuTheme.Fill(new Rect(px, map.yMax, 1f, 6f * s), tick);
            GUI.Label(new Rect(px - 40f * s, map.yMax + 7f * s, 80f * s, 20f * s), PlanKilometres(x - frame.xMin, step), small);
        }
        small.alignment = previous;
    }

    private static readonly Dictionary<int, string> kilometreTexts = new Dictionary<int, string>(64);
    private static string PlanKilometres(float metres, float step)
    {
        // Axis texts repeat every frame, so build each one only once.
        int key = Mathf.RoundToInt(metres) * 2 + (step >= 1000f ? 1 : 0);
        if (kilometreTexts.TryGetValue(key, out string text)) return text;
        float km = metres / 1000f;
        text = (step >= 1000f ? Mathf.RoundToInt(km).ToString() : km.ToString("0.0").Replace('.', ',')) + " km";
        kilometreTexts.Add(key, text);
        return text;
    }

    private string PlanAreaName(Vector2 world) => plan != null ? plan.AreaName(world) : "Neon District";
}
