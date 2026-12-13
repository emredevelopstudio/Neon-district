using System;
using System.Collections.Generic;
using UnityEngine;

// 2021 G82 ROAD instrument artwork is private to the selected car. Dynamic
// speed, gear and scale markers are drawn from real vehicle telemetry.
public sealed class G82DashboardVisuals : MonoBehaviour
{
    private const int Width = 1024, Height = 512;
    private const int CellWidth = 64, CellHeight = 96, GlyphWidth = 1024;
    private const string GlyphCharacters = "0123456789NRD-";
    private const string ModelMarker = "BMW_M4CompetitionCoupe_2021_Modified_CSB.obj.cleaner.materialmerger.gles";
    // The zero-to-maximum path follows the artwork's outer scale, in top-down pixels.
    private static readonly Vector2[] LeftScale = {
        new Vector2(341,414), new Vector2(250,414), new Vector2(207,399),
        new Vector2(174,357), new Vector2(143,303), new Vector2(117,250),
        new Vector2(121,213), new Vector2(145,178), new Vector2(184,139),
        new Vector2(235,109), new Vector2(284,96), new Vector2(335,88), new Vector2(404,84)
    };

    private PrototypeCarController car;
    private Texture2D texture;
    private Material material;
    private Mesh mesh;
    private Color32[] background, pixels, glyphs;
    private readonly Color32[] speedUnitPixels = new Color32[44 * 24];
    private float nextUpdate;
    private int previousSpeed = -1, previousRpm = -1;
    private string previousGear;
    private const int MapLeft = 390, MapTop = 150, MapWidth = 230, MapHeight = 230;
    private const float MapPixelsPerMetre = .65f;
    private const float MapAnchorX = 505f, MapAnchorY = 280f;
    private static readonly Color32 MapBackground = new Color32(4, 8, 12, 255);
    private static readonly Color32 MapRoad = new Color32(19, 27, 33, 255);
    private static readonly Color32 MapRoadEdge = new Color32(112, 128, 139, 255);
    private static readonly float[] MapHighwayJunctions = { -2000f, 1000f };
    private readonly bool[] mapRoads = new bool[MapWidth * MapHeight];
    private NeonWorldMapGeometry mapGeometry;
    private NeonWorldMap worldMap;
    private NeonRidgeCircuit ridge;
    private Vector2 lastMapPosition, lastMapHeading, lastWaypoint;
    private float nextMapUpdate, nextMapRetry, nextRidgeSearch;
    private bool mapDrawn, lastHasWaypoint, lastRidgeAvailable;
    public bool MapAvailable => mapGeometry != null && mapDrawn;
    public int MapRevision { get; private set; }
    public Vector2 MapWorldPosition => lastMapPosition;
    public Vector2 MapHeading => lastMapHeading;
    public bool Ready => texture != null && material != null && mesh != null && background != null && glyphs != null;
    public float DisplaySpeed { get; private set; }
    public float DisplayRpm { get; private set; }

    public void Configure(PrototypeCarController controller)
    {
        if (controller == null || car != null) return;
        Transform marker = null;
        foreach (Transform item in GetComponentsInChildren<Transform>(true))
        {
            if (item.name != ModelMarker) continue;
            if (marker != null) return;
            marker = item;
        }
        if (marker == null || marker.Find("Object_31") == null) return;
        TextAsset backgroundAsset = Resources.Load<TextAsset>("G82Cockpit/cluster_background");
        TextAsset glyphAsset = Resources.Load<TextAsset>("G82Cockpit/cluster_glyphs");
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (backgroundAsset == null || glyphAsset == null || shader == null)
        { Debug.LogWarning("G82 instrument screen unavailable: artwork or shader missing"); return; }

        texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false)
            { name = "G82 live instrument texture", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var glyphTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        bool backgroundLoaded = ImageConversion.LoadImage(texture, backgroundAsset.bytes, false);
        bool glyphsLoaded = ImageConversion.LoadImage(glyphTexture, glyphAsset.bytes, false);
        if (!backgroundLoaded || texture.width != Width || texture.height != Height ||
            !glyphsLoaded || glyphTexture.width != GlyphWidth || glyphTexture.height != CellHeight)
        {
            Debug.LogWarning("G82 instrument screen unavailable: invalid artwork dimensions");
            Destroy(glyphTexture); Destroy(texture); texture = null; return;
        }
        background = texture.GetPixels32();
        // Preserve the separate speed unit before erasing the illustrative map.
        for (int y = 0; y < 24; y++) for (int x = 0; x < 44; x++)
        {
            Color32 original = background[(Height - 1 - (237 + y)) * Width + 373 + x];
            if (original.r >= 105 && original.g >= 105 && original.b >= 105)
                speedUnitPixels[y * 44 + x] = original;
        }
        // The source artwork contains a schematic map, not the game's roads.
        // Remove it even while real geometry is unavailable or initializing.
        for (int y = 145; y < 384; y++)
            for (int x = 385; x < 624; x++)
                background[(Height - 1 - y) * Width + x] = MapBackground;
        glyphs = glyphTexture.GetPixels32();
        Destroy(glyphTexture);
        pixels = new Color32[background.Length];
        car = controller;
        material = new Material(shader) { name = "G82 luminous instrument screen", mainTexture = texture };
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (material.HasProperty("_EmissionMap")) material.SetTexture("_EmissionMap", texture);
        if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", Color.white);
        material.EnableKeyword("_EMISSION");
        var screen = new GameObject("G82 digital instrument screen");
        screen.transform.SetParent(transform, false);
        mesh = new Mesh { name = "G82 instrument screen mesh" };
        mesh.vertices = new[] {
            new Vector3(-.515f, .190f, .405f), new Vector3(-.460f, .310f, .465f),
            new Vector3(-.260f, .310f, .465f), new Vector3(-.205f, .190f, .405f)
        };
        mesh.uv = new[] { new Vector2(0,0), new Vector2(0,1), new Vector2(1,1), new Vector2(1,0) };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateBounds(); mesh.RecalculateNormals();
        screen.AddComponent<MeshFilter>().sharedMesh = mesh;
        screen.AddComponent<MeshRenderer>().sharedMaterial = material;
        UpdateReadings(car.SpeedKmh, car.EngineRpm);
    }

    private void LateUpdate()
    {
        if (!Ready || car == null || Time.unscaledTime < nextUpdate) return;
        nextUpdate = Time.unscaledTime + .05f;
        UpdateReadings(car.SpeedKmh, car.EngineRpm);
    }

    public void UpdateReadings(float speedKmh, float rpm)
    {
        if (!Ready) return;
        DisplaySpeed = Mathf.Clamp(float.IsNaN(speedKmh) ? 0f : speedKmh, 0f, 999f);
        DisplayRpm = Mathf.Clamp(float.IsNaN(rpm) ? 0f : rpm, 0f, 9000f);
        int speed = Mathf.RoundToInt(DisplaySpeed);
        int revs = Mathf.RoundToInt(DisplayRpm / 50f) * 50;
        string gear = car != null ? car.GearLabel : "N";
        bool mapChanged = RefreshMapIfDue();
        if (speed == previousSpeed && revs == previousRpm && gear == previousGear && !mapChanged) return;
        previousSpeed = speed; previousRpm = revs; previousGear = gear;
        Array.Copy(background, pixels, background.Length);
        // Right aligned digital speed, and a compact gear in the original position.
        string speedText = speed.ToString();
        DrawText(speedText, 378 - speedText.Length * 40, 212, 40, 60);
        for (int y = 0; y < 24; y++) for (int x = 0; x < 44; x++)
        {
            Color32 c = speedUnitPixels[y * 44 + x];
            if (c.a != 0) pixels[(Height - 1 - (237 + y)) * Width + 373 + x] = c;
        }
        DrawText(gear, 735, 432, 22, 33);
        DrawMarker(DisplaySpeed / 330f, false);
        DrawMarker(DisplayRpm / 8000f, true);
        texture.SetPixels32(pixels);
        texture.Apply(false, false);
    }

    // North rotates with the car: local +forward points to the top of the display.
    // The result uses top-down texture pixels, not Unity's bottom-up pixel indices.
    public bool WorldToInstrumentMap(Vector2 worldXZ, out Vector2 pixel)
    {
        if (!MapAvailable) { pixel = default; return false; }
        pixel = ProjectMap(worldXZ, lastMapPosition, lastMapHeading);
        return pixel.x >= MapLeft && pixel.x < MapLeft + MapWidth &&
            pixel.y >= MapTop && pixel.y < MapTop + MapHeight;
    }

    private static Vector2 ProjectMap(Vector2 world, Vector2 position, Vector2 forward)
    {
        Vector2 d = world - position;
        float right = d.x * forward.y - d.y * forward.x;
        float ahead = d.x * forward.x + d.y * forward.y;
        return new Vector2(MapAnchorX + right * MapPixelsPerMetre, MapAnchorY - ahead * MapPixelsPerMetre);
    }

    private bool RefreshMapIfDue()
    {
        if (car == null || Time.unscaledTime < nextMapUpdate) return false;
        nextMapUpdate = Time.unscaledTime + .2f;
        if (mapGeometry == null)
        {
            if (Time.unscaledTime < nextMapRetry) return false;
            nextMapRetry = Time.unscaledTime + 1f;
            if (!NeonWorldMapGeometry.TryCreate(out mapGeometry, out _)) return false;
        }
        if (worldMap == null) worldMap = UnityEngine.Object.FindFirstObjectByType<NeonWorldMap>();
        if (ridge == null && Time.unscaledTime >= nextRidgeSearch)
        {
            nextRidgeSearch = Time.unscaledTime + 1f;
            ridge = UnityEngine.Object.FindFirstObjectByType<NeonRidgeCircuit>();
        }
        var race = car.GetComponent<NeonRidgeSession>();
        bool ridgeAvailable = ridge != null && ridge.Centre != null && race != null && race.SessionActive;
        Vector3 worldPosition = car.transform.position;
        Vector3 direction = car.transform.forward;
        Vector2 position = new Vector2(worldPosition.x, worldPosition.z);
        Vector2 heading = new Vector2(direction.x, direction.z);
        if (heading.sqrMagnitude < .0001f) heading = mapDrawn ? lastMapHeading : Vector2.up;
        else heading.Normalize();
        bool hasWaypoint = !ridgeAvailable && worldMap != null && worldMap.HasWaypoint;
        Vector2 waypoint = hasWaypoint ? worldMap.Waypoint : Vector2.zero;
        bool changed = !mapDrawn || (position - lastMapPosition).sqrMagnitude >= .25f ||
            Vector2.Dot(heading, lastMapHeading) < .9993908f || hasWaypoint != lastHasWaypoint ||
            (hasWaypoint && (waypoint - lastWaypoint).sqrMagnitude > .01f) || ridgeAvailable != lastRidgeAvailable;
        if (!changed) return false;
        lastMapPosition = position; lastMapHeading = heading;
        lastHasWaypoint = hasWaypoint; lastWaypoint = waypoint; lastRidgeAvailable = ridgeAvailable;
        mapDrawn = true;
        Array.Clear(mapRoads, 0, mapRoads.Length);
        if (!ridgeAvailable)
        {
        const float worldRadius = 270f; // Includes the rotated rectangular viewport.
        foreach (Rect r in mapGeometry.Rectangles)
        {
            if (r.xMax < position.x - worldRadius || r.xMin > position.x + worldRadius ||
                r.yMax < position.y - worldRadius || r.yMin > position.y + worldRadius) continue;
            Vector2 a = ProjectMap(new Vector2(r.xMin, r.yMin), position, heading);
            Vector2 b = ProjectMap(new Vector2(r.xMin, r.yMax), position, heading);
            Vector2 c = ProjectMap(new Vector2(r.xMax, r.yMax), position, heading);
            Vector2 d = ProjectMap(new Vector2(r.xMax, r.yMin), position, heading);
            RasterMapTriangle(a, b, c); RasterMapTriangle(a, c, d);
        }
        var triangles = mapGeometry.Triangles;
        for (int i = 0; i + 2 < triangles.Count; i += 3)
        {
            Vector2 a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < position.x - worldRadius ||
                Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > position.x + worldRadius ||
                Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < position.y - worldRadius ||
                Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > position.y + worldRadius) continue;
            RasterMapTriangle(ProjectMap(a, position, heading), ProjectMap(b, position, heading), ProjectMap(c, position, heading));
        }
        // These are the actual streamed surface sources, not candidate graph edges.
        foreach (var road in NeonPhase5AIntegration.PilotNetwork.Roads)
            RasterMapCenterline(road.Centerline, road.Width, position, heading);
        foreach (var road in NeonPhase5A3ResidentialRoads.Network.Roads)
            RasterMapCenterline(road.Centerline, road.Width, position, heading);
        foreach (var road in NeonPhase5A2RegionalRoads.Roads)
            RasterMapCenterline(road.Centerline, NeonPhase5A2RegionalRoads.Width, position, heading);
        RasterMapCenterline(NeonPhase5A3MountainRoad.Centerline, NeonPhase5A3MountainRoad.Width, position, heading);
        RasterMapHighway(position, heading);
        }
        if (ridgeAvailable) RasterMapRidge(position, heading);
        for (int y = 0; y < MapHeight; y++) for (int x = 0; x < MapWidth; x++)
        {
            int i = y * MapWidth + x;
            bool road = mapRoads[i];
            bool edge = road && ((x > 0 && !mapRoads[i - 1]) || (x + 1 < MapWidth && !mapRoads[i + 1]) ||
                                 (y > 0 && !mapRoads[i - MapWidth]) || (y + 1 < MapHeight && !mapRoads[i + MapWidth]));
            SetMapPixel(MapLeft + x, MapTop + y, edge ? MapRoadEdge : road ? MapRoad : MapBackground);
        }
        if (hasWaypoint && WorldToInstrumentMap(waypoint, out Vector2 mark))
        {
            int x = Mathf.RoundToInt(mark.x), y = Mathf.RoundToInt(mark.y);
            Color32 waypointColor = new Color32(55, 190, 235, 255);
            for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++)
                if (Mathf.Abs(dx) + Mathf.Abs(dy) <= 4) SetMapPixel(x + dx, y + dy, waypointColor);
        }
        // Fixed up-facing pointer: map heading follows the actual car heading.
        Color32 carColor = new Color32(241, 46, 50, 255);
        for (int dy = -7; dy <= 5; dy++)
        {
            int half = dy <= 2 ? Mathf.Max(0, (dy + 7) / 2) : Mathf.Max(0, 6 - dy);
            for (int dx = -half; dx <= half; dx++) SetMapPixel((int)MapAnchorX + dx, (int)MapAnchorY + dy, carColor);
        }
        MapRevision++;
        return true;
    }

    private static float MapEdge(Vector2 a, Vector2 b, float x, float y) =>
        (x - a.x) * (b.y - a.y) - (y - a.y) * (b.x - a.x);

    private void RasterMapCenterline(IReadOnlyList<Vector3> points, float width, Vector2 position, Vector2 heading)
    {
        for (int i = 1; i < points.Count; i++)
        {
            Vector3 p = points[i - 1], q = points[i];
            Vector2 a = new Vector2(p.x, p.z), b = new Vector2(q.x, q.z);
            if (Mathf.Max(a.x, b.x) < position.x - 285f || Mathf.Min(a.x, b.x) > position.x + 285f ||
                Mathf.Max(a.y, b.y) < position.y - 285f || Mathf.Min(a.y, b.y) > position.y + 285f) continue;
            Vector2 tangent = b - a;
            if (tangent.sqrMagnitude < .0001f) continue;
            tangent.Normalize();
            Vector2 normal = new Vector2(-tangent.y, tangent.x) * (width * .5f);
            RasterMapWorldQuad(a + normal, b + normal, b - normal, a - normal, position, heading);
        }
    }

    private void RasterMapWorldQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Vector2 position, Vector2 heading)
    {
        Vector2 pa = ProjectMap(a, position, heading), pb = ProjectMap(b, position, heading);
        Vector2 pc = ProjectMap(c, position, heading), pd = ProjectMap(d, position, heading);
        RasterMapTriangle(pa, pb, pc); RasterMapTriangle(pa, pc, pd);
    }

    private void RasterMapRidge(Vector2 position, Vector2 heading)
    {
        for (int i = 0; i < NeonRidgeCircuit.Samples; i++)
        {
            Vector3 p = ridge.Point(i), q = ridge.Point(i + 1);
            Vector2 a = new Vector2(p.x, p.z), b = new Vector2(q.x, q.z);
            if (Mathf.Max(a.x, b.x) < position.x - 285f || Mathf.Min(a.x, b.x) > position.x + 285f ||
                Mathf.Max(a.y, b.y) < position.y - 285f || Mathf.Min(a.y, b.y) > position.y + 285f) continue;
            Vector2 tangent = b - a;
            if (tangent.sqrMagnitude < .0001f) continue;
            tangent.Normalize();
            Vector2 normal = new Vector2(-tangent.y, tangent.x) * (NeonRidgeCircuit.RoadWidth * .5f);
            RasterMapWorldQuad(a + normal, b + normal, b - normal, a - normal, position, heading);
        }
    }

    private static float MapSmooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private void RasterMapHighway(Vector2 position, Vector2 heading)
    {
        if (position.y < 2120f || position.y > 2880f) return;
        float start = Mathf.Max(NeonPhase5A3Highway.StartX, position.x - 285f);
        float end = Mathf.Min(NeonPhase5A3Highway.EndX, position.x + 285f);
        for (float x = start; x < end;)
        {
            float next = Mathf.Min(x + 10f, end);
            float z = NeonPhase5A3Highway.CenterZ(x), zn = NeonPhase5A3Highway.CenterZ(next);
            float edge = NeonPhase5A3Highway.Edge;
            RasterMapWorldQuad(new Vector2(x,z-edge),new Vector2(next,zn-edge),new Vector2(next,zn-1f),new Vector2(x,z-1f),position,heading);
            RasterMapWorldQuad(new Vector2(x,z+1f),new Vector2(next,zn+1f),new Vector2(next,zn+edge),new Vector2(x,z+edge),position,heading);
            x = next;
        }
        // Same ramp geometry and five-metre samples as the streamed motorway.
        foreach (float axis in MapHighwayJunctions)
            for (int side = -1; side <= 1; side += 2)
                for (int part = 0; part < 2; part++)
                {
                    bool before = part == 0;
                    float a = before ? axis - 400f : axis + 7f, b = before ? axis - 7f : axis + 400f;
                    float from = Mathf.Max(a, position.x - 285f), to = Mathf.Min(b, position.x + 285f);
                    for (float x = from; x < to;)
                    {
                        float next = Mathf.Min(x + 5f, to), t = (x - a) / (b - a), tn = (next - a) / (b - a);
                        float away = before ? MapSmooth((t - .4f) / .6f) : 1f - MapSmooth(t / .6f);
                        float awayN = before ? MapSmooth((tn - .4f) / .6f) : 1f - MapSmooth(tn / .6f);
                        float width = before ? 7f * MapSmooth(t * 4f) : 7f * MapSmooth((1f - t) * 4f);
                        float widthN = before ? 7f * MapSmooth(tn * 4f) : 7f * MapSmooth((1f - tn) * 4f);
                        float inner = NeonPhase5A3Highway.CenterZ(x) + side * (NeonPhase5A3Highway.Edge + 160f * away);
                        float innerN = NeonPhase5A3Highway.CenterZ(next) + side * (NeonPhase5A3Highway.Edge + 160f * awayN);
                        RasterMapWorldQuad(new Vector2(x,inner),new Vector2(next,innerN),
                            new Vector2(next,innerN+side*widthN),new Vector2(x,inner+side*width),position,heading);
                        x = next;
                    }
                }
    }

    private void RasterMapTriangle(Vector2 a, Vector2 b, Vector2 c)
    {
        float area = MapEdge(a, b, c.x, c.y);
        if (Mathf.Abs(area) < .0001f) return;
        int x0 = Mathf.Max(MapLeft, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
        int x1 = Mathf.Min(MapLeft + MapWidth - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
        int y0 = Mathf.Max(MapTop, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
        int y1 = Mathf.Min(MapTop + MapHeight - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
        {
            float e0 = MapEdge(a, b, x + .5f, y + .5f), e1 = MapEdge(b, c, x + .5f, y + .5f), e2 = MapEdge(c, a, x + .5f, y + .5f);
            if ((e0 >= 0f && e1 >= 0f && e2 >= 0f) || (e0 <= 0f && e1 <= 0f && e2 <= 0f))
                mapRoads[(y - MapTop) * MapWidth + x - MapLeft] = true;
        }
    }

    private void SetMapPixel(int x, int y, Color32 color)
    {
        if (x < MapLeft || x >= MapLeft + MapWidth || y < MapTop || y >= MapTop + MapHeight) return;
        background[(Height - 1 - y) * Width + x] = color;
    }

    private void DrawText(string text, int x, int y, int width, int height)
    {
        for (int n = 0; n < text.Length; n++)
        {
            int glyph = GlyphCharacters.IndexOf(text[n]);
            if (glyph < 0) continue;
            for (int dy = 0; dy < height; dy++) for (int dx = 0; dx < width; dx++)
            {
                int px = x + n * width + dx, py = y + dy;
                if ((uint)px >= Width || (uint)py >= Height) continue;
                int sx = dx * CellWidth / width, sy = dy * CellHeight / height;
                Color32 sample = glyphs[(CellHeight - 1 - sy) * GlyphWidth + glyph * CellWidth + sx];
                if (sample.a == 0) continue;
                int index = (Height - 1 - py) * Width + px;
                Color32 dst = pixels[index];
                int alpha = sample.a, inv = 255 - alpha;
                pixels[index] = new Color32((byte)((sample.r * alpha + dst.r * inv) / 255),
                    (byte)((sample.g * alpha + dst.g * inv) / 255), (byte)((sample.b * alpha + dst.b * inv) / 255), 255);
            }
        }
    }

    private void DrawMarker(float value, bool right)
    {
        float total = 0f;
        for (int i = 1; i < LeftScale.Length; i++) total += Vector2.Distance(LeftScale[i-1], LeftScale[i]);
        float remaining = Mathf.Clamp01(value) * total;
        int segment = 0;
        for (; segment < LeftScale.Length - 2; segment++)
        {
            float length = Vector2.Distance(LeftScale[segment], LeftScale[segment + 1]);
            if (remaining <= length) break;
            remaining -= length;
        }
        Vector2 a = LeftScale[segment], b = LeftScale[segment + 1];
        Vector2 tangent = (b - a).normalized;
        Vector2 point = Vector2.Lerp(a, b, remaining / Vector2.Distance(a, b));
        Vector2 normal = new Vector2(-tangent.y, tangent.x);
        if (normal.x < 0f) normal = -normal;
        if (point.y > 395f && Mathf.Abs(normal.x) < .3f) normal.y = -Mathf.Abs(normal.y);
        if (right) { point.x = Width - point.x; normal.x = -normal.x; }
        Vector2 end = point + normal * 17f;
        DrawLine(point, end, new Color32(244, 54, 52, 255), 4);
        DrawLine(point + tangent * 3f, end + tangent * 3f, new Color32(155, 18, 26, 255), 2);
    }

    private void DrawLine(Vector2 from, Vector2 to, Color32 color, int thickness)
    {
        int count = Mathf.CeilToInt(Vector2.Distance(from, to) * 2f);
        for (int i = 0; i <= count; i++)
        {
            Vector2 p = Vector2.Lerp(from, to, count == 0 ? 0f : i / (float)count);
            int centerX = Mathf.RoundToInt(p.x), centerY = Mathf.RoundToInt(p.y);
            for (int y = centerY - thickness / 2; y <= centerY + thickness / 2; y++)
                for (int x = centerX - thickness / 2; x <= centerX + thickness / 2; x++)
                    if ((uint)x < Width && (uint)y < Height) pixels[(Height - 1 - y) * Width + x] = color;
        }
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
        if (texture != null) Destroy(texture);
        if (mesh != null) Destroy(mesh);
    }
}
