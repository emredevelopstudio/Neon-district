using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Deterministic, metre-scale prototype road network. Chunks own only the geometry
/// inside their bounds; adjacent meshes share identical vertices at their boundary.
/// The original garage road fills the deliberately reserved opening at the origin.
/// </summary>
public static class NeonOpenWorldRoads
{
    public const int GridSize = 10;
    public const float ChunkSize = 1000f;
    public const float WorldMin = -5000f;
    public const float RoadWidth = 14f;
    public const float RoadHeight = 0.025f;

    public struct LaneSegment
    {
        public Vector3 start, end;
        public int direction;
        public LaneSegment(Vector3 start, Vector3 end, int direction)
        { this.start = start; this.end = end; this.direction = direction; }
    }

    private struct RectXZ
    {
        public float x0, z0, x1, z1;
        public RectXZ(float x0, float z0, float x1, float z1)
        { this.x0 = x0; this.z0 = z0; this.x1 = x1; this.z1 = z1; }
        public bool Contains(float x, float z) { return x > x0 && x < x1 && z > z0 && z < z1; }
    }

    /// <summary>Builds a chunk under parent and returns its root. Call once per loaded chunk.</summary>
    public static GameObject BuildChunk(Transform parent, int chunkX, int chunkZ, Material asphalt, Material marking)
    {
        GameObject result = null;
        IEnumerator work = BuildChunkCore(parent, chunkX, chunkZ, asphalt, marking, value => result = value);
        try { while (work.MoveNext()) { } }
        finally { (work as System.IDisposable)?.Dispose(); }
        return result;
    }

    // Each yield names the completed substep. Both callers retain exactly the
    // same mesh generation order; the streamer can hide the root between steps.
    public static IEnumerator BuildChunkIncremental(Transform parent, int chunkX, int chunkZ, Material asphalt, Material marking) =>
        BuildChunkCore(parent, chunkX, chunkZ, asphalt, marking, null);

    private static IEnumerator BuildChunkCore(Transform parent, int chunkX, int chunkZ, Material asphalt, Material marking, System.Action<GameObject> completed)
    {
        if (chunkX < 0 || chunkX >= GridSize || chunkZ < 0 || chunkZ >= GridSize)
            throw new System.ArgumentOutOfRangeException("Chunk index must be between 0 and 9.");

        if(NeonMapRebuildMode.Enabled)
        {
            // A fresh world uses only the supplied map's original lines.
            // The standalone original Ring/Suzuka builders own their tracks.
            var mapped=new GameObject("Roads "+chunkX+","+chunkZ);
            mapped.transform.SetParent(parent,false);
            var exact=Application.isPlaying?NeonExactRoadWorld.BuildStreamed(mapped.transform,chunkX,chunkZ):NeonExactRoadWorld.Build(mapped.transform,chunkX,chunkZ);
            try{while(exact.MoveNext())yield return exact.Current;}
            finally{(exact as System.IDisposable)?.Dispose();}
            completed?.Invoke(mapped);
            yield break;
        }

        asphalt = NeonRoadSurface.Shared;
        if (marking != null) marking = NeonRoadSurface.WhitePaint;
        float minX = WorldMin + chunkX * ChunkSize;
        float minZ = WorldMin + chunkZ * ChunkSize;
        var includes = GetRoadRects();
        var excludes = GetReservedRects();
        var root = new GameObject("Roads " + chunkX + "," + chunkZ);
        root.transform.SetParent(parent, false);
        root.transform.position = new Vector3(minX, 0f, minZ);
        Mesh mesh = MakeUnionMesh(includes, excludes, minX, minZ, RoadHeight, "Road surface", true);
        var filter = root.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        root.AddComponent<MeshRenderer>().sharedMaterial = asphalt;
        root.AddComponent<MeshCollider>().sharedMesh = mesh;
        root.AddComponent<NeonRoadMeshLifetime>().surface = mesh;
        yield return "Base road surface";

        NeonMasterPlanRoundabouts.BuildChunk(root.transform, chunkX, chunkZ);
        yield return "Master plan roundabout";

        NeonPhase5A2RegionalRoads.BuildChunk(root.transform, chunkX, chunkZ, asphalt, marking);
        NeonEastLink.BuildSigns(root.transform, chunkX, chunkZ);
        yield return "Regional roads";
        IEnumerator highway = NeonPhase5A3Highway.BuildChunkIncremental(root.transform, chunkX, chunkZ, asphalt, marking, asphalt);
        try { while (highway.MoveNext()) yield return highway.Current; }
        finally { (highway as System.IDisposable)?.Dispose(); }
        NeonPhase5A3MountainRoad.BuildChunk(root.transform, chunkX, chunkZ, asphalt, marking);
        yield return "Mountain roads";

        // One representative curved connector, owned entirely by chunk (6,6).
        // Clip it to the interior of the square so it meets, but never overlaps,
        // the grid strips on the neighbouring chunk borders.
        if (chunkX == 6 && chunkZ == 6)
        {
            var curveObject = new GameObject("Roads curved connector");
            curveObject.transform.SetParent(root.transform, false);
            Mesh curve = MakeConnector(minX, minZ);
            curveObject.AddComponent<MeshFilter>().sharedMesh = curve;
            curveObject.AddComponent<MeshRenderer>().sharedMaterial = asphalt;
            curveObject.AddComponent<MeshCollider>().sharedMesh = curve;
            curveObject.AddComponent<NeonRoadMeshLifetime>().surface = curve;
            if (marking != null)
            {
                Mesh curvePaint=MakeConnectorMarkings(minX,minZ);
                var paintObject=new GameObject("Curved connector markings");
                paintObject.transform.SetParent(curveObject.transform,false);
                paintObject.AddComponent<MeshFilter>().sharedMesh=curvePaint;
                var paintRenderer=paintObject.AddComponent<MeshRenderer>();
                paintRenderer.sharedMaterial=marking;paintRenderer.shadowCastingMode=ShadowCastingMode.Off;
                curveObject.GetComponent<NeonRoadMeshLifetime>().paint=curvePaint;
            }
            yield return "Curved connector";
        }

        if (marking != null)
        {
            var markingRects = GetMarkingRects(minX, minZ);
            Mesh paint = MakeUnionMesh(markingRects, excludes, minX, minZ, RoadHeight + .003f, "Road markings");
            var paintObject = new GameObject("Lane markings");
            paintObject.transform.SetParent(root.transform, false);
            paintObject.AddComponent<MeshFilter>().sharedMesh = paint;
            var paintRenderer = paintObject.AddComponent<MeshRenderer>();
            paintRenderer.sharedMaterial = marking;
            paintRenderer.shadowCastingMode = ShadowCastingMode.Off;
            root.GetComponent<NeonRoadMeshLifetime>().paint = paint;
            yield return "White road markings";
            Mesh yellow = MakeUnionMesh(GetYellowMarkingRects(), excludes, minX, minZ, RoadHeight + .003f, "Central double yellow");
            if (yellow.vertexCount > 0)
            {
                var yellowObject = new GameObject("Central arterial double yellow");
                yellowObject.transform.SetParent(root.transform, false);
                yellowObject.AddComponent<MeshFilter>().sharedMesh = yellow;
                var yellowRenderer = yellowObject.AddComponent<MeshRenderer>();
                yellowRenderer.sharedMaterial = NeonRoadSurface.YellowPaint;
                yellowRenderer.shadowCastingMode = ShadowCastingMode.Off;
                yellowObject.AddComponent<NeonRoadMeshLifetime>().paint = yellow;
            }
            else if (Application.isPlaying) Object.Destroy(yellow); else Object.DestroyImmediate(yellow);
            yield return "Yellow road markings";
        }
        if ((chunkX == 4 || chunkX == 5) && (chunkZ == 4 || chunkZ == 5))
        {
            NeonCityRoadDetails.Generate(root.transform, minX, minZ, marking);
            yield return "City road details";
        }
        // The workshop crossing straddles x=0: each chunk owns only its half.
        if ((chunkX == 4 || chunkX == 5) && chunkZ == 5)
        {
            NeonWorkshopIntersection.Generate(root.transform, chunkX == 4 ? -1 : 1, asphalt, marking);
            yield return "Workshop intersection";
        }
        if (marking != null)
        {
            NeonEuropeanRoadMarkings.BuildChunk(root.transform, chunkX, chunkZ, marking);
            yield return "European road markings";
        }
        completed?.Invoke(root);
    }

    // The curve is a quarter-circle centred at (1500,1500), radius 500 m.
    // Quad clipping against the inner edges of the grid roads is an exact union:
    // adjacent meshes share a boundary at x=1007 or z=1007 and have no overlap.
    private static Mesh MakeConnector(float minX, float minZ)
    {
        const int segments = 128;
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        for (int i = 0; i < segments; i++)
        {
            float a = -Mathf.PI * .5f - i * (Mathf.PI * .5f / segments);
            float b = -Mathf.PI * .5f - (i + 1) * (Mathf.PI * .5f / segments);
            Vector2 da = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Vector2 db = new Vector2(Mathf.Cos(b), Mathf.Sin(b));
            Vector2 center = new Vector2(1500f, 1500f);
            // Clockwise in XZ produces an upward-facing Unity triangle.
            var poly = new List<Vector2> { center + da * 507f, center + db * 507f,
                center + db * 493f, center + da * 493f };
            poly = ClipMin(poly, 1007f, true);
            poly = ClipMin(poly, 1007f, false);
            if (poly.Count < 3) continue;
            int start = vertices.Count;
            foreach (Vector2 v in poly)
            {
                vertices.Add(new Vector3(v.x - minX, RoadHeight, v.y - minZ));
                uv.Add(new Vector2(v.x / 3f, v.y / 3f));
            }
            for (int j = 1; j + 1 < poly.Count; j++)
            {
                // Avoid zero-area triangles introduced when a vertex lies on a clip plane.
                Vector2 d1 = poly[j] - poly[0], d2 = poly[j + 1] - poly[0];
                if (Mathf.Abs(d1.x * d2.y - d1.y * d2.x) < .0001f) continue;
                triangles.Add(start); triangles.Add(start + j); triangles.Add(start + j + 1);
            }
        }
        var mesh = new Mesh { name = "Curved connector road" };
        mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh MakeConnectorMarkings(float minX,float minZ)
    {
        const int segments=128;
        const float radius=500f,dashLength=4f,dashPeriod=12f;
        float segmentLength=radius*Mathf.PI*.5f/segments;
        var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
        Vector2 center=new Vector2(1500f,1500f);
        for(int i=0;i<segments;i++)
        {
            float a=-Mathf.PI*.5f-i*(Mathf.PI*.5f/segments),b=-Mathf.PI*.5f-(i+1)*(Mathf.PI*.5f/segments);
            Vector2 da=new Vector2(Mathf.Cos(a),Mathf.Sin(a)),db=new Vector2(Mathf.Cos(b),Mathf.Sin(b));
            // Same 128 straight chord sections as the original road: the lines
            // follow its polygonal surface and stop at its exact grid join.
            Strip(0f,1f,493.35f,.12f);Strip(0f,1f,506.65f,.12f);
            float start=i*segmentLength,end=(i+1)*segmentLength;
            for(float dash=Mathf.Floor(start/dashPeriod)*dashPeriod;dash<end;dash+=dashPeriod)
            {
                float from=Mathf.Max(start,dash),to=Mathf.Min(end,dash+dashLength);
                if(to>from+.0001f)Strip((from-start)/segmentLength,(to-start)/segmentLength,radius,.15f);
            }
            void Strip(float from,float to,float r,float width)
            {
                Vector2 u=Vector2.Lerp(da,db,from),v=Vector2.Lerp(da,db,to);
                var polygon=new List<Vector2>{center+u*(r+width*.5f),center+v*(r+width*.5f),center+v*(r-width*.5f),center+u*(r-width*.5f)};
                polygon=ClipMin(polygon,1007f,true);polygon=ClipMin(polygon,1007f,false);
                if(polygon.Count<3)return;
                int first=vertices.Count;
                foreach(Vector2 p in polygon)
                {
                    vertices.Add(new Vector3(p.x-minX,RoadHeight+.003f,p.y-minZ));
                    uv.Add(new Vector2(p.x,p.y));
                }
                for(int k=1;k+1<polygon.Count;k++)
                {
                    Vector2 x=polygon[k]-polygon[0],z=polygon[k+1]-polygon[0];
                    if(Mathf.Abs(x.x*z.y-x.y*z.x)<.000001f)continue;
                    triangles.Add(first);triangles.Add(first+k);triangles.Add(first+k+1);
                }
            }
        }
        var mesh=new Mesh{name="Curved connector white paint"};
        mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
        return mesh;
    }

    private static List<Vector2> ClipMin(List<Vector2> input, float min, bool xAxis)
    {
        var output = new List<Vector2>();
        if (input.Count == 0) return output;
        Vector2 previous = input[input.Count - 1];
        float prevValue = xAxis ? previous.x : previous.y;
        foreach (Vector2 current in input)
        {
            float value = xAxis ? current.x : current.y;
            bool inside = value >= min, wasInside = prevValue >= min;
            if (inside != wasInside)
            {
                float ratio = (min - prevValue) / (value - prevValue);
                Vector2 intersection = Vector2.Lerp(previous, current, ratio);
                // Force exact shared boundaries to avoid float gaps at the grid edge.
                if (xAxis) intersection.x = min; else intersection.y = min;
                output.Add(intersection);
            }
            if (inside) output.Add(current);
            previous = current; prevValue = value;
        }
        return output;
    }

    // Distance to the finite connector centreline, used by the terrain and props.
    public static float ConnectorDistance(float x, float z)
    {
        if (x < 800f || x > 1700f || z < 800f || z > 1700f) return float.MaxValue;
        float dx = x - 1500f, dz = z - 1500f;
        if (dx <= 0f && dz <= 0f) return Mathf.Abs(Mathf.Sqrt(dx * dx + dz * dz) - 500f);
        return Mathf.Min(Vector2.Distance(new Vector2(x, z), new Vector2(1500f, 1000f)),
            Vector2.Distance(new Vector2(x, z), new Vector2(1000f, 1500f)));
    }

    private static List<RectXZ> GetRoadRects()
    {
        var rectangles = new List<RectXZ>();
        float half = RoadWidth * 0.5f;
        for (int i = 1; i < GridSize; i++)
        {
            float line = WorldMin + i * ChunkSize;
            rectangles.Add(new RectXZ(line - half, WorldMin, line + half, -WorldMin));
            rectangles.Add(new RectXZ(WorldMin, line - half, -WorldMin, line + half));
        }
        // City Phase 1: a 2 x 2 km, 250 m-block network around the workshop.
        // The union operation clips each road to its owner chunk and merges
        // intersections with the pre-existing kilometre grid without overlap.
        foreach (int line in new[] { -750, -500, -250, 250, 500, 750 })
        {
            float h = Mathf.Abs(line) == 500 ? 10f : 5f;
            rectangles.Add(new RectXZ(line - h, -1000f, line + h, 1000f));
            rectangles.Add(new RectXZ(-1000f, line - h, 1000f, line + h));
        }
        // Short infill streets have a T junction at either end rather than
        // extending indefinitely across the entire district.
        foreach (int line in new[] { -375, 375 })
            rectangles.Add(new RectXZ(line - 5f, 250f, line + 5f, 500f));
        foreach (int line in new[] { -625, 625 })
            rectangles.Add(new RectXZ(line - 5f, -500f, line + 5f, -250f));
        // Detour around the preserved garage block, joining the original road at z=100.
        // The obsolete west bypass served the former home position. Its
        // replacement is the unchanged authored x=-75 map street. Reconcile
        // the same retirement in the mesh, map, paint and both lane adapters.
        // Legacy parcel replay must still see its historical source geometry.
        if(!RetireWestGarageBypass)rectangles.Add(new RectXZ(-107f, 0f, -93f, 107f));
        rectangles.Add(new RectXZ(93f, 0f, 107f, 107f));
        rectangles.Add(new RectXZ(-107f, 93f, 107f, 107f));
        // One local residential street connects the main northbound road to the
        // existing eastern bypass. It is part of the same union as the old
        // roads so the T junctions never receive coplanar duplicate colliders.
        rectangles.Add(new RectXZ(0f, 151f, 107f, 159f));
        rectangles.Add(new RectXZ(93f, 107f, 107f, 159f));
        return rectangles;
    }

    private static List<RectXZ> GetReservedRects()
    {
        var result = new List<RectXZ> {
            new RectXZ(-8f, -60f, 8f, 70f), // original road supplies surface and collider
            new RectXZ(-93f, -7f, 93f, 7f) // preserve the full 14 m bypass width while keeping the garage block clear
        };
        if (NeonMasterPlanRoundabouts.Enabled)
            foreach (var r in NeonMasterPlanRoundabouts.AsphaltExclusions)
                result.Add(new RectXZ(r.xMin,r.yMin,r.xMax,r.yMax));
        if(NeonExactRoadWorld.Enabled&&!NeonExactBuildingLayout.IsLegacyReplay)
            foreach(var definition in NeonExactRoundabouts.Definitions)
            {var r=definition.Reserve;result.Add(new RectXZ(r.xMin,r.yMin,r.xMax,r.yMax));}
        return result;
    }

    public static bool RetireWestGarageBypass => NeonExactRoadWorld.Enabled && !NeonExactBuildingLayout.IsLegacyReplay;

    // Centre lines are derived from the very rectangles and reserved areas used
    // to build the road mesh. This supplies navigation without a second road list.
    public static List<Vector2[]> GetNavigationGroundLines()
    {
        var result = new List<Vector2[]>();
        foreach (RectXZ road in GetRoadRects())
        {
            bool vertical = road.z1 - road.z0 > road.x1 - road.x0;
            float fixedCoordinate = vertical ? (road.x0 + road.x1) * .5f : (road.z0 + road.z1) * .5f;
            float start = vertical ? road.z0 : road.x0;
            float end = vertical ? road.z1 : road.x1;
            var intervals = new List<Vector2> { new Vector2(start, end) };
            foreach (RectXZ gap in GetReservedRects())
            {
                float fixedMin = vertical ? gap.x0 : gap.z0, fixedMax = vertical ? gap.x1 : gap.z1;
                if (fixedCoordinate <= fixedMin || fixedCoordinate >= fixedMax) continue;
                float gapMin = vertical ? gap.z0 : gap.x0, gapMax = vertical ? gap.z1 : gap.x1;
                var remaining = new List<Vector2>();
                foreach (Vector2 interval in intervals)
                {
                    if (gapMax <= interval.x || gapMin >= interval.y) { remaining.Add(interval); continue; }
                    if (gapMin > interval.x) remaining.Add(new Vector2(interval.x, Mathf.Min(gapMin, interval.y)));
                    if (gapMax < interval.y) remaining.Add(new Vector2(Mathf.Max(gapMax, interval.x), interval.y));
                }
                intervals = remaining;
            }
            foreach (Vector2 interval in intervals)
                if (interval.y - interval.x > .01f)
                    result.Add(vertical
                        ? new[] { new Vector2(fixedCoordinate, interval.x), new Vector2(fixedCoordinate, interval.y) }
                        : new[] { new Vector2(interval.x, fixedCoordinate), new Vector2(interval.y, fixedCoordinate) });
        }
        return result;
    }

    // The map consumes the same road and exclusion definitions as BuildChunk.
    // Overlapping rectangles remain overlapped (their union is the road);
    // no navigation or lane connectivity is implied by these surface shapes.
    public static List<Rect> GetMapRoadSurfaces()
    {
        var current = new List<Rect>();
        foreach (RectXZ road in GetRoadRects())
            current.Add(Rect.MinMaxRect(road.x0, road.z0, road.x1, road.z1));
        foreach (RectXZ gap in GetReservedRects())
        {
            var next = new List<Rect>();
            foreach (Rect area in current)
            {
                float x0 = Mathf.Max(area.xMin, gap.x0), x1 = Mathf.Min(area.xMax, gap.x1);
                float z0 = Mathf.Max(area.yMin, gap.z0), z1 = Mathf.Min(area.yMax, gap.z1);
                if (x0 >= x1 || z0 >= z1) { next.Add(area); continue; }
                AddMapRect(next, area.xMin, area.yMin, x0, area.yMax);
                AddMapRect(next, x1, area.yMin, area.xMax, area.yMax);
                AddMapRect(next, x0, area.yMin, x1, z0);
                AddMapRect(next, x0, z1, x1, area.yMax);
            }
            current = next;
        }
        return current;
    }

    private static void AddMapRect(List<Rect> result, float x0, float z0, float x1, float z1)
    {
        if (x1 > x0 && z1 > z0) result.Add(Rect.MinMaxRect(x0, z0, x1, z1));
    }

    // Extract the exact already-clipped connector triangles from the same mesh
    // generator as the physical road, independent of loaded world chunks.
    public static List<Vector2> GetMapConnectorTriangles()
    {
        const float origin = 1000f; // chunk (6,6)
        Mesh mesh = MakeConnector(origin, origin);
        try
        {
            Vector3[] vertices = mesh.vertices;
            int[] indices = mesh.triangles;
            var result = new List<Vector2>(indices.Length);
            foreach (int index in indices)
                result.Add(new Vector2(vertices[index].x + origin, vertices[index].z + origin));
            return result;
        }
        finally
        {
            if (Application.isPlaying) Object.Destroy(mesh);
            else Object.DestroyImmediate(mesh);
        }
    }

    private static List<RectXZ> GetMarkingRects(float minX, float minZ)
    {
        var result = new List<RectXZ>();
        if (minX == 0f && minZ == 0f)
        {
            // Brief centre dashes stop well before both residential T junctions.
            for (float x = 18f; x < 82f; x += 12f)
                result.Add(new RectXZ(x, 154.91f, x + 4f, 155.09f));
        }
        for (int i = 1; i < GridSize; i++)
        {
            float line = WorldMin + i * ChunkSize;
            // Stop paint at junctions; the dashed pattern is anchored in world space.
            for (float t = WorldMin + 20f; t < -WorldMin; t += 24f)
            {
                float local = Mathf.Repeat(t - WorldMin, ChunkSize);
                if (local < 16f || local > ChunkSize - 28f) continue;
                if (line >= minX - 1f && line <= minX + ChunkSize + 1f && t < minZ + ChunkSize && t + 10f > minZ &&
                    !NearCityCrossing(line, t, t + 10f) &&
                    !NeonPhase5AIntegration.LegacyPaintAtPort(line, t, t + 10f, true) &&
                    !NeonPhase5A2RegionalRoads.LegacyPaintAtPort(line, t, t + 10f, true) &&
                    !NeonPhase5A3Highway.LegacyPaintAtRamp(line, t, t + 10f, true) &&
                    !NeonPhase5A3MountainRoad.LegacyPaintAtPort(line, t, t + 10f, true) &&
                    !NeonPhase5A3ResidentialRoads.LegacyPaintAtPort(line, t, t + 10f, true) &&
                    !(line == 0f && t < 122f && t + 10f > 78f) &&
                    !IsYellowCityAxis(line, t, t + 10f))
                    result.Add(new RectXZ(line - 0.10f, t, line + 0.10f, t + 10f));
                if (line >= minZ - 1f && line <= minZ + ChunkSize + 1f && t < minX + ChunkSize && t + 10f > minX &&
                    !NearCityCrossing(line, t, t + 10f) &&
                    !NeonPhase5AIntegration.LegacyPaintAtPort(line, t, t + 10f, false) &&
                    !NeonPhase5A2RegionalRoads.LegacyPaintAtPort(line, t, t + 10f, false) &&
                    !NeonPhase5A3ResidentialRoads.LegacyPaintAtPort(line, t, t + 10f, false) &&
                    !IsYellowCityAxis(line, t, t + 10f))
                    result.Add(new RectXZ(t, line - 0.10f, t + 10f, line + 0.10f));
            }
        }
        foreach (var leg in NeonEastLink.Straights)
        {
            foreach (float offset in new[] { -5.75f, 5.75f })
            {
                float cursor = leg.Start;
                // Keep junctions and the 500 m tangential merges clear of solid edge paint.
                for (float joint = Mathf.Ceil((leg.Start - 22f) / 500f) * 500f;
                    joint < leg.End + 22f; joint += 500f)
                {
                    float gap = NeonPhase5A2RegionalRoads.LegacyPaintAtPort(leg.Axis, joint, joint, leg.Vertical) ? 110f : 22f;
                    AddEdge(cursor, Mathf.Min(leg.End, joint - gap), offset);
                    cursor = Mathf.Max(cursor, joint + gap);
                }
                AddEdge(cursor, leg.End, offset);
            }

            void AddEdge(float from, float to, float offset)
            {
                if (to <= from) return;
                float across = leg.Axis + offset;
                result.Add(leg.Vertical
                    ? new RectXZ(across - .08f, from, across + .08f, to)
                    : new RectXZ(from, across - .08f, to, across + .08f));
            }
        }
        return result;
    }

    // Reference-style opposing-traffic separation is restricted to the central
    // city corridor. Country grid roads keep their existing white centre dashes.
    private static bool IsYellowCityAxis(float axis, float start, float end) =>
        axis == 0f && start < 1000f && end > -1000f;

    private static List<RectXZ> GetYellowMarkingRects()
    {
        var result = new List<RectXZ>();
        var roads = GetRoadRects();
        AddAxis(true, 0f, -1000f, 1000f);
        AddAxis(false, 0f, -1000f, 1000f);
        // The preserved workshop block is served by its existing three-sided
        // detour. No centre paint is added to the private workshop/garage apron.
        if(!RetireWestGarageBypass)AddAxis(true, -100f, 0f, 100f);
        AddAxis(true, 100f, 0f, 100f);
        AddAxis(false, 100f, -100f, 100f);
        return result;

        void AddAxis(bool vertical, float axis, float start, float end)
        {
            var gaps = new List<Vector2>();
            foreach (RectXZ road in roads)
            {
                bool roadVertical = road.z1-road.z0 > road.x1-road.x0;
                if (roadVertical == vertical) continue;
                float from = vertical ? road.x0 : road.z0, to = vertical ? road.x1 : road.z1;
                if (axis < from || axis > to) continue;
                float lo = vertical ? road.z0 : road.x0, hi = vertical ? road.z1 : road.x1;
                // Clear the complete crossing, zebra and right-hand stop lines.
                float middle=(lo+hi)*.5f, half=Mathf.Max((hi-lo)*.5f+7.5f,14.5f);
                gaps.Add(new Vector2(middle-half,middle+half));
            }
            gaps.Sort((a,b)=>a.x.CompareTo(b.x));
            float cursor=start;
            foreach(Vector2 gap in gaps)
            {
                if(gap.y<=cursor || gap.x>=end) continue;
                AddPair(cursor,Mathf.Min(gap.x,end));
                cursor=Mathf.Max(cursor,gap.y);
                if(cursor>=end)break;
            }
            AddPair(cursor,end);

            void AddPair(float a,float b)
            {
                if(b-a<.001f)return;
                // 120 mm paint / 120 mm clear gap / 120 mm paint. Chunk clipping
                // assigns opposite halves to their owners on the x=0/z=0 seams.
                foreach(float offset in new[]{-.12f,.12f})
                    result.Add(vertical
                        ? new RectXZ(axis+offset-.06f,a,axis+offset+.06f,b)
                        : new RectXZ(a,axis+offset-.06f,b,axis+offset+.06f));
            }
        }
    }

    // The city streets intersect the kilometre grid at 250 m intervals. Keep
    // the grid dashes clear of those crossings, just like the city-road paint.
    private static bool NearCityCrossing(float line, float start, float end)
    {
        if (Mathf.Abs(line) > 1000f) return false;
        foreach (int crossing in new[] { -750, -500, -250, 250, 500, 750 })
            if (start < crossing + 18f && end > crossing - 18f) return true;
        return false;
    }

    // Partition the union into non-overlapping rectangles. This prevents coplanar
    // road surfaces and duplicate colliders at intersections and chunk edges.
    private struct UnionSpan
    {
        public RectXZ rectangle;
        public int first, end;
    }

    private static Mesh MakeUnionMesh(List<RectXZ> includes, List<RectXZ> excludes, float minX, float minZ, float height, string name, bool subdivide = false)
    {
        float maxX = minX + ChunkSize, maxZ = minZ + ChunkSize;
        var active = new List<RectXZ>();
        var activeExcludes = new List<RectXZ>();
        var cutsX = new List<float> { minX, maxX };
        var cutsZ = new List<float> { minZ, maxZ };
        // PhysX warns about mesh edges over 500 m. World-aligned 200 m cuts
        // bound even a diagonal edge to sqrt(2)*200 m, including at chunk seams.
        if (subdivide)
        {
            for (float x = minX + 200f; x < maxX; x += 200f) cutsX.Add(x);
            for (float z = minZ + 200f; z < maxZ; z += 200f) cutsZ.Add(z);
        }
        foreach (RectXZ rect in includes)
        {
            if (rect.x1 <= minX || rect.x0 >= maxX || rect.z1 <= minZ || rect.z0 >= maxZ) continue;
            active.Add(rect);
            AddCuts(rect, minX, minZ, maxX, maxZ, cutsX, cutsZ);
        }
        foreach (RectXZ rect in excludes)
            if (rect.x1 > minX && rect.x0 < maxX && rect.z1 > minZ && rect.z0 < maxZ)
            {
                activeExcludes.Add(rect);
                AddCuts(rect, minX, minZ, maxX, maxZ, cutsX, cutsZ);
            }
        cutsX.Sort(); cutsZ.Sort();
        // Keep every original cut (including duplicates), midpoint and emit
        // order. Only coverage classification changes: accumulate Z intervals
        // once per X column instead of testing every rectangle for every cell.
        var centresZ = new float[cutsZ.Count - 1];
        for (int z = 0; z < centresZ.Length; z++) centresZ[z] = (cutsZ[z] + cutsZ[z + 1]) * .5f;
        UnionSpan[] includedSpans = UnionSpans(active, centresZ), excludedSpans = UnionSpans(activeExcludes, centresZ);
        var includedChanges = new int[cutsZ.Count];
        var excludedChanges = new int[cutsZ.Count];
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        for (int x = 0; x + 1 < cutsX.Count; x++)
        {
            float x0 = cutsX[x], x1 = cutsX[x + 1];
            if (x1 - x0 < .001f) continue;
            float cx = (x0 + x1) * .5f;
            System.Array.Clear(includedChanges, 0, includedChanges.Length);
            System.Array.Clear(excludedChanges, 0, excludedChanges.Length);
            AccumulateUnionSpans(includedSpans, cx, includedChanges);
            AccumulateUnionSpans(excludedSpans, cx, excludedChanges);
            int included = 0, excluded = 0;
            for (int z = 0; z + 1 < cutsZ.Count; z++)
            {
                included += includedChanges[z]; excluded += excludedChanges[z];
                float z0 = cutsZ[z], z1 = cutsZ[z + 1];
                if (z1 - z0 < .001f || included == 0 || excluded != 0) continue;
                int index = vertices.Count;
                vertices.Add(new Vector3(x0 - minX, height, z0 - minZ));
                vertices.Add(new Vector3(x0 - minX, height, z1 - minZ));
                vertices.Add(new Vector3(x1 - minX, height, z1 - minZ));
                vertices.Add(new Vector3(x1 - minX, height, z0 - minZ));
                uv.Add(new Vector2(x0 / 3f, z0 / 3f)); uv.Add(new Vector2(x0 / 3f, z1 / 3f));
                uv.Add(new Vector2(x1 / 3f, z1 / 3f)); uv.Add(new Vector2(x1 / 3f, z0 / 3f));
                triangles.Add(index); triangles.Add(index + 1); triangles.Add(index + 2);
                triangles.Add(index); triangles.Add(index + 2); triangles.Add(index + 3);
            }
        }
        var mesh = new Mesh { name = name, indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals(); if (subdivide) mesh.RecalculateTangents(); mesh.RecalculateBounds();
        return mesh;
    }

    private static UnionSpan[] UnionSpans(List<RectXZ> rectangles, float[] centres)
    {
        var spans = new UnionSpan[rectangles.Count];
        for (int i = 0; i < rectangles.Count; i++)
        {
            RectXZ rectangle = rectangles[i];
            // Contains uses strict comparisons at both edges. Binary-search
            // the identical float midpoints, rather than deduplicating cuts.
            int first = UnionBound(centres, rectangle.z0, true);
            int end = UnionBound(centres, rectangle.z1, false);
            spans[i] = new UnionSpan { rectangle = rectangle, first = first, end = end };
        }
        return spans;
    }

    private static int UnionBound(float[] centres, float edge, bool upper)
    {
        int first = 0, end = centres.Length;
        while (first < end)
        {
            int middle = first + (end - first) / 2;
            if (upper ? centres[middle] <= edge : centres[middle] < edge) first = middle + 1;
            else end = middle;
        }
        return first;
    }

    private static void AccumulateUnionSpans(UnionSpan[] spans, float x, int[] changes)
    {
        foreach (UnionSpan span in spans)
            if (span.first < span.end && x > span.rectangle.x0 && x < span.rectangle.x1)
            { changes[span.first]++; changes[span.end]--; }
    }

    private static void AddCuts(RectXZ r, float minX, float minZ, float maxX, float maxZ, List<float> xs, List<float> zs)
    {
        xs.Add(Mathf.Clamp(r.x0, minX, maxX)); xs.Add(Mathf.Clamp(r.x1, minX, maxX));
        zs.Add(Mathf.Clamp(r.z0, minZ, maxZ)); zs.Add(Mathf.Clamp(r.z1, minZ, maxZ));
    }

    /// <summary>Directional lane centerlines owned by this chunk, for future traffic routing.</summary>
    public static List<LaneSegment> GetLaneSegments(int chunkX, int chunkZ)
    {
        var lanes = new List<LaneSegment>();
        float x = WorldMin + chunkX * ChunkSize, z = WorldMin + chunkZ * ChunkSize;
        if (chunkX > 0)
            AddLanePair(lanes, new Vector3(x, RoadHeight, z), new Vector3(x, RoadHeight, z + ChunkSize), true, x == 0f ? -60f : float.NaN, x == 0f ? 70f : float.NaN);
        if (chunkZ > 0)
            AddLanePair(lanes, new Vector3(x, RoadHeight, z), new Vector3(x + ChunkSize, RoadHeight, z), false, z == 0f ? -93f : float.NaN, z == 0f ? 93f : float.NaN);
        // Bypass segments are emitted once by the chunk whose lower corner is (0,0).
        if (chunkX == 5 && chunkZ == 5)
        {
            if(!RetireWestGarageBypass)AddLanePair(lanes, new Vector3(-100, RoadHeight, 0), new Vector3(-100, RoadHeight, 100), true, float.NaN, float.NaN);
            AddLanePair(lanes, new Vector3(100, RoadHeight, 0), new Vector3(100, RoadHeight, 100), true, float.NaN, float.NaN);
            AddLanePair(lanes, new Vector3(-100, RoadHeight, 100), new Vector3(100, RoadHeight, 100), false, float.NaN, float.NaN);
        }
        // A two-way lane pair follows the 128 subdivisions of the connector.
        // Inner lane runs west then north; outer lane runs south then east.
        if (chunkX == 6 && chunkZ == 6)
        {
            const int segments = 128;
            for (int i = 0; i < segments; i++)
            {
                float a = -Mathf.PI * .5f - i * (Mathf.PI * .5f / segments);
                float b = -Mathf.PI * .5f - (i + 1) * (Mathf.PI * .5f / segments);
                Vector3 innerA = CurveLanePoint(a, 496.5f), innerB = CurveLanePoint(b, 496.5f);
                Vector3 outerA = CurveLanePoint(a, 503.5f), outerB = CurveLanePoint(b, 503.5f);
                lanes.Add(new LaneSegment(innerA, innerB, 1));
                lanes.Add(new LaneSegment(outerB, outerA, -1));
            }
        }
        return lanes;
    }

    private static Vector3 CurveLanePoint(float angle, float radius)
    {
        return new Vector3(1500f + Mathf.Cos(angle) * radius, RoadHeight,
            1500f + Mathf.Sin(angle) * radius);
    }

    private static void AddLanePair(List<LaneSegment> lanes, Vector3 start, Vector3 end, bool vertical, float gapStart, float gapEnd)
    {
        float a = vertical ? start.z : start.x, b = vertical ? end.z : end.x;
        if (!float.IsNaN(gapStart) && gapEnd > a && gapStart < b)
        {
            if (gapStart > a) AddLanePart(lanes, start, end, vertical, a, Mathf.Min(gapStart, b));
            if (gapEnd < b) AddLanePart(lanes, start, end, vertical, Mathf.Max(gapEnd, a), b);
        }
        else AddLanePart(lanes, start, end, vertical, a, b);
    }

    private static void AddLanePart(List<LaneSegment> lanes, Vector3 start, Vector3 end, bool vertical, float a, float b)
    {
        if (vertical) { start.z = a; end.z = b; }
        else { start.x = a; end.x = b; }
        Vector3 offset = Vector3.Cross(Vector3.up, (end - start).normalized) * 3.5f;
        lanes.Add(new LaneSegment(start + offset, end + offset, 1));
        lanes.Add(new LaneSegment(end - offset, start - offset, -1));
    }
}

// Runtime-generated meshes are Unity objects and must be released when a chunk unloads.
public sealed class NeonRoadMeshLifetime : MonoBehaviour
{
    public Mesh surface, paint;
    private void OnDestroy()
    {
        if (Application.isPlaying) { if (surface != null) Destroy(surface); if (paint != null) Destroy(paint); }
        else { if (surface != null) DestroyImmediate(surface); if (paint != null) DestroyImmediate(paint); }
    }
}



