using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Neon on the shop fronts of the town districts from dusk on: glowing tube lettering,
// frames, underlines, arrows and bar glasses flush on ground-floor facades that face a
// street, a soft wash of the same colour on the wall around each sign and a faint pool on
// the pavement in front. Placed per 128 m cell from the urban building list once the
// chunk's colliders stand (rays find the real wall); every building decides by its id, so
// the same shop always carries the same sign. Drawn as two additive meshes per cell with
// copies of the lamp-glare particle material (same shader and keywords: no new GPU
// program), no colliders, no real lights. Also drawn into the wet-road mirror and the
// car's own reflection probe. By day nothing is drawn.
internal static class NeonStorefrontNeon
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-neon") < 0;
    internal static float TubeLevel = 3.2f, WashLevel = .20f, PoolLevel = .14f, EveningScale = .75f;
    internal static float Reach = 230f, TubeHalfWidth = .14f;
    // Share of street-facing buildings that carry a sign, by district.
    internal static float NeonShare = .9f, CityShare = .68f, IndustryShare = .34f, HomesShare = .14f;
    public static int Signs { get; private set; }
    public static int VisibleCells { get; private set; }
    public static int DrawCalls { get; private set; }
    public static int ReadyCells => cells.Count;
    public static bool Busy { get; private set; }

    const float CellSize = 128f;
    struct Anchor { public Vector3 centre, normal; public float width; public string word; }
    sealed class Cell { public Mesh tubes, glow; public Bounds bounds; public int signs; public readonly List<Anchor> anchors = new List<Anchor>(); }
    static readonly Dictionary<Vector2Int, Cell> cells = new Dictionary<Vector2Int, Cell>();
    static readonly Dictionary<Vector2Int, float> retryAt = new Dictionary<Vector2Int, float>();
    static readonly Dictionary<Vector2Int, int> retries = new Dictionary<Vector2Int, int>();
    static Dictionary<Vector2Int, List<NeonMapUrbanLayout.Building>> bins;
    static Dictionary<string, List<NeonMapFacadeBank.Sign>> printed;
    static NeonMasterPlan plan;
    static NeonWorldStreamer streamer; static float nextStreamerSearch, nextScan;
    static Material tubeMaterial, glowMaterial;
    static bool installed;
    static readonly Plane[] planes = new Plane[6];
    static readonly List<Vector2Int> drop = new List<Vector2Int>();

    static readonly List<Vector3> tv = new List<Vector3>(8192), gv = new List<Vector3>(512);
    static readonly List<Color> tc = new List<Color>(8192), gc = new List<Color>(512);
    static readonly List<Vector2> tu = new List<Vector2>(8192), gu = new List<Vector2>(512);
    static readonly List<int> ti = new List<int>(12288), gi = new List<int>(768);

    internal static void Tick()
    {
        if (!Enabled) return;
        if (!installed) { installed = true; RenderPipelineManager.beginCameraRendering -= Draw; RenderPipelineManager.beginCameraRendering += Draw; }
        if (!NeonMapRebuildMode.Enabled || !NeonMapUrbanLayout.Ready) return;
        if (streamer == null && Time.unscaledTime >= nextStreamerSearch)
        {
            nextStreamerSearch = Time.unscaledTime + 2f;
            streamer = UnityEngine.Object.FindAnyObjectByType<NeonWorldStreamer>();
        }
        var view = Camera.main;
        if (streamer == null || view == null || Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + .25f;
        if (bins == null && !Index()) return;
        Vector3 eye = view.transform.position;
        drop.Clear();
        foreach (var pair in cells)
            if (Distance(pair.Key, eye) > Reach + 2.5f * CellSize) drop.Add(pair.Key);
        foreach (var key in drop) { Release(cells[key]); cells.Remove(key); }
        // The nearest missing cell with buildings, one per scan.
        var centre = CellOf(eye); int radius = Mathf.CeilToInt(Reach / CellSize) + 1;
        Vector2Int best = default; float bestDistance = float.MaxValue; bool found = false;
        for (int z = centre.y - radius; z <= centre.y + radius; z++)
            for (int x = centre.x - radius; x <= centre.x + radius; x++)
            {
                var key = new Vector2Int(x, z);
                if (cells.ContainsKey(key) || !bins.ContainsKey(key)) continue;
                if (retryAt.TryGetValue(key, out float at) && Time.unscaledTime < at) continue;
                float d = Distance(key, eye);
                if (d > Reach + .75f * CellSize || d >= bestDistance) continue;
                best = key; bestDistance = d; found = true;
            }
        Busy = found;
        if (!found) return;
        var cell = Build(best, out bool complete);
        if (cell != null && (complete || (retries.TryGetValue(best, out int tried) && tried >= 6)))
        {
            cells[best] = cell; retryAt.Remove(best); retries.Remove(best);
        }
        else
        {
            if (cell != null) Release(cell);
            retries[best] = (retries.TryGetValue(best, out int n) ? n : 0) + 1;
            retryAt[best] = Time.unscaledTime + 1.5f;
        }
    }

    static Vector2Int CellOf(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.z / CellSize));
    static float Distance(Vector2Int key, Vector3 eye)
    {
        float dx = Mathf.Max(0f, Mathf.Abs((key.x + .5f) * CellSize - eye.x) - CellSize * .5f);
        float dz = Mathf.Max(0f, Mathf.Abs((key.y + .5f) * CellSize - eye.z) - CellSize * .5f);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
    static void Release(Cell cell)
    {
        if (cell.tubes != null) UnityEngine.Object.Destroy(cell.tubes);
        if (cell.glow != null) UnityEngine.Object.Destroy(cell.glow);
        Signs -= cell.signs;
    }

    static bool Index()
    {
        plan = NeonMasterPlan.Load();
        if (plan == null) return false;
        bins = new Dictionary<Vector2Int, List<NeonMapUrbanLayout.Building>>();
        foreach (var b in NeonMapUrbanLayout.Shared.Buildings)
        {
            if (b == null || !b.Placed) continue;
            var key = CellOf(new Vector3(b.Center.x, 0f, b.Center.y));
            if (!bins.TryGetValue(key, out var list)) bins.Add(key, list = new List<NeonMapUrbanLayout.Building>());
            list.Add(b);
        }
        printed = new Dictionary<string, List<NeonMapFacadeBank.Sign>>(StringComparer.Ordinal);
        var bank = NeonMapFacadeTreatment.ActiveBank;
        if (bank != null)
            foreach (var s in bank.signs)
            {
                if (s == null || string.IsNullOrEmpty(s.buildingId)) continue;
                if (!printed.TryGetValue(s.buildingId, out var list)) printed.Add(s.buildingId, list = new List<NeonMapFacadeBank.Sign>());
                list.Add(s);
            }
        return true;
    }

    // ---------- placement ----------
    enum Kind { Neon, City, Industry, Homes, None }
    static Kind KindOf(string name) =>
        name.StartsWith("Neon-", StringComparison.Ordinal) ? Kind.Neon :
        name.Contains("Innenstadt") || name.Contains("Westend") || name.StartsWith("Neon ", StringComparison.Ordinal) ? Kind.City :
        name.Contains("Gewerbe") || name.Contains("Industrie") || name.Contains("Logistik") || name.Contains("Hafen") || name.Contains("Rennsport") ? Kind.Industry :
        name.Contains("Südstadt") || name.Contains("Sonnenhöhe") || name.Contains("Seelandschaft") ? Kind.Homes : Kind.None;
    static readonly string[] CityWords = { "BAR", "HOTEL", "CLUB", "SUSHI", "PIZZA", "DINER", "OPEN", "24/7", "LIVE", "KARAOKE", "TATTOO", "CAFE", "RAMEN",
        "LOUNGE", "BURGER", "ARCADE", "KINO", "KIOSK", "IMBISS", "MOTEL", "DISCO", "JAZZ", "GRILL", "BISTRO", "NOODLES", "TACOS", "NEON", "POOL" };
    static readonly string[] IndustryWords = { "GARAGE", "TUNING", "REIFEN", "WASH", "AUTO", "MOTOR", "PARTS", "24/7", "DINER", "BAR", "OPEN", "LACK", "SERVICE" };
    static readonly string[] HomesWords = { "OPEN", "KIOSK", "CAFE", "PIZZA", "24/7", "BAR", "IMBISS", "BISTRO" };
    // Linear tube colours; pairs are (lettering, frame).
    static readonly Color[] Palette =
    {
        new Color(1f, .10f, .45f), new Color(.05f, .80f, 1f), new Color(.45f, .12f, 1f), new Color(1f, .06f, .08f), new Color(1f, .78f, .10f),
        new Color(1f, .38f, .05f), new Color(.10f, .30f, 1f), new Color(.25f, 1f, .22f), new Color(.85f, .08f, 1f), new Color(.05f, 1f, .65f), new Color(.85f, .85f, 1f)
    };
    static readonly int[,] Pairs = { { 0, 1 }, { 1, 0 }, { 2, 1 }, { 3, 4 }, { 5, 6 }, { 7, 10 }, { 6, 0 }, { 8, 9 }, { 4, 3 }, { 10, 0 }, { 1, 2 }, { 0, 4 } };

    static uint Hash(string id)
    {
        uint h = 2166136261u;
        foreach (char ch in id) { h ^= ch; h *= 16777619u; }
        return h;
    }
    static float Unit(uint h, int salt)
    {
        uint x = h ^ (uint)(salt * 0x9E3779B9u); x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16;
        return (x & 0xFFFFFF) / 16777216f;
    }

    static Cell Build(Vector2Int key, out bool complete)
    {
        complete = true;
        var list = bins[key];
        foreach (var b in list)
            if (!streamer.IsChunkLoaded(new Vector2Int(b.ChunkX, b.ChunkZ))) { complete = false; return null; }
        tv.Clear(); tc.Clear(); tu.Clear(); ti.Clear(); gv.Clear(); gc.Clear(); gu.Clear(); gi.Clear();
        var cell = new Cell();
        foreach (var b in list)
        {
            int placed = Place(b, cell);
            if (placed < 0) complete = false;
            else cell.signs += placed;
        }
        if (ti.Count > 0)
        {
            cell.tubes = MakeMesh("Storefront neon tubes", tv, tc, tu, ti);
            cell.glow = MakeMesh("Storefront neon wash", gv, gc, gu, gi);
            cell.bounds = cell.tubes.bounds;
            if (cell.glow != null) cell.bounds.Encapsulate(cell.glow.bounds);
        }
        Signs += cell.signs;
        return cell;
    }

    static Mesh MakeMesh(string name, List<Vector3> v, List<Color> c, List<Vector2> u, List<int> i)
    {
        if (i.Count == 0) return null;
        var mesh = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, hideFlags = HideFlags.DontUnloadUnusedAsset };
        mesh.SetVertices(v); mesh.SetColors(c); mesh.SetUVs(0, u); mesh.SetTriangles(i, 0, true);
        mesh.UploadMeshData(true);
        return mesh;
    }

    // Returns the number of signs placed, or -1 when the wall was not there yet.
    static int Place(NeonMapUrbanLayout.Building b, Cell cell)
    {
        var kind = KindOf(plan.AreaName(b.Center));
        float share = kind == Kind.Neon ? NeonShare : kind == Kind.City ? CityShare : kind == Kind.Industry ? IndustryShare : kind == Kind.Homes ? HomesShare : 0f;
        // Halls carry workshop words; pure housing blocks in town get fewer shops.
        if (b.DistrictProfile == "industry-hall" && kind != Kind.Homes) kind = Kind.Industry;
        else if (b.DistrictProfile == "residential" && (kind == Kind.Neon || kind == Kind.City)) share *= .5f;
        uint h = Hash(b.Id ?? "");
        if (share <= 0f || Unit(h, 1) >= share) return 0;
        var shape = NeonMapBuildingPhysicalEnvelope.For(b);
        if (shape.Height < 5f) return 0;
        float ground = NeonMapBuildingPhysicalEnvelope.Ground(b, shape, out _);
        Vector2 n2 = shape.Front.normalized, r2 = shape.Right.normalized;
        // A printed shop sign on this building gets a neon frame instead of new lettering.
        if (printed.TryGetValue(b.Id ?? "", out var own) && own.Count > 0)
            return Faces(shape, n2, shape.Size.y * .5f, 30f) ? (Frame(own[0], h, new Vector3(n2.x, 0f, n2.y), ground, cell) ? 1 : 0) : 0;
        int placed = 0; bool waiting = false;
        // The front, and in town the side walls of corner buildings that face a street too.
        for (int side = 0; side < 3; side++)
        {
            if (side > 0 && (kind == Kind.Industry || kind == Kind.Homes || Unit(h, 20 + side) >= .55f)) continue;
            Vector2 n = side == 0 ? n2 : side == 1 ? r2 : -r2;
            float width = side == 0 ? shape.Size.x : shape.Size.y, depth = side == 0 ? shape.Size.y * .5f : shape.Size.x * .5f;
            if (width < 5.5f || !Faces(shape, n, depth, side == 0 ? 30f : 22f)) continue;
            Vector2 face = shape.Center + n * depth;
            // Lettering runs left to right for someone on the street facing the wall.
            var normal = new Vector3(n.x, 0f, n.y); var right = Vector3.Cross(Vector3.up, -normal).normalized;
            uint hs = h ^ (uint)(side * 0x2545F491);
            int count = width > 20f && Unit(hs, 9) < .6f ? 2 : 1;
            for (int k = 0; k < count; k++)
            {
                uint hk = hs ^ (uint)(k * 0x5bd1e995);
                float along = count == 1 ? (Unit(hk, 2) - .5f) * width * .28f : (k == 0 ? -.27f : .27f) * width;
                int result = Sign(b, shape, hk, kind, ground, face, normal, right, along, width, count == 1 ? .62f : .38f, cell);
                if (result < 0) waiting = true; else placed += result;
            }
        }
        return waiting && placed == 0 ? -1 : placed;
    }

    // A street lies in front of this wall (not behind it).
    static bool Faces(NeonMapBuildingPhysicalEnvelope.Shape shape, Vector2 n, float depth, float reach)
    {
        Vector2 face = shape.Center + n * depth;
        var foot = NeonExactRoadLayout.Shared.Nearest(face + n * 3f);
        Vector2 toRoad = foot.PositionXZ - face;
        return toRoad.magnitude <= reach && Vector2.Dot(toRoad, n) >= 1f;
    }

    static int Sign(NeonMapUrbanLayout.Building b, NeonMapBuildingPhysicalEnvelope.Shape shape, uint h, Kind kind, float ground, Vector2 face,
        Vector3 normal, Vector3 right, float along, float faceWidth, float widthShare, Cell cell)
    {
        var words = kind == Kind.Industry ? IndustryWords : kind == Kind.Homes ? HomesWords : CityWords;
        string word = words[(int)(Unit(h, 3) * words.Length) % words.Length];
        float letter = Mathf.Clamp(faceWidth * .085f, .46f, kind == Kind.Homes ? .6f : .82f);
        bool vertical = (kind == Kind.Neon || kind == Kind.City) && shape.Height >= 10f && word.Length >= 3 && word.Length <= 6 && Unit(h, 4) < .16f;
        float maxWidth = Mathf.Min(faceWidth * widthShare, 7.5f);
        strokes.Clear(); accents.Clear();
        float pick = Unit(h, 5);
        int style = vertical ? 4 : pick < .34f ? 1 : pick < .58f ? 2 : pick < .72f ? 3 : 0;   // 0 plain, 1 frame, 2 underline, 3 icon, 4 vertical
        if (!vertical)
        {
            float width = TextWidth(word, letter);
            if (width > maxWidth) { letter *= maxWidth / width; }
            if (letter < .36f) { word = word.Length > 4 ? "BAR" : word; letter = Mathf.Min(.5f, maxWidth / TextWidth(word, 1f)); if (letter < .3f) return 0; }
            Text(word, letter, 0f, 0f, strokes);
        }
        else
        {
            float step = letter * 1.32f;
            for (int i = 0; i < word.Length; i++) Text(word[i].ToString(), letter, 0f, -i * step, strokes);
        }
        // Lettering bounds (sign-local metres, centred later).
        Rect box = Bounds(strokes);
        if (style == 3)
        {
            bool glass = word == "BAR" || word == "LOUNGE" || word == "CLUB" || word == "JAZZ" || word == "DISCO" || word == "LIVE";
            var icon = glass ? Glass : Arrow;
            float s = box.height / 6f;
            Shape(icon, s, box.xMin - 5.6f * s, box.yMin, accents);
        }
        else if (style == 1) Rounded(box, letter * .34f, letter * .22f, accents);
        else if (style == 2)
        {
            float y = box.yMin - letter * .32f;
            accents.Add(new[] { new Vector2(box.xMin, y), new Vector2(box.xMax, y) });
            if (Unit(h, 6) < .5f) accents.Add(new[] { new Vector2(box.xMax - letter * .3f, y + letter * .22f), new Vector2(box.xMax + letter * .05f, y), new Vector2(box.xMax - letter * .3f, y - letter * .22f) });
        }
        else if (style == 4) Rounded(box, letter * .28f, letter * .2f, accents);
        Rect all = Bounds(strokes, accents);
        if (all.width > Mathf.Max(maxWidth, letter * 1.6f) * 1.25f) return 0;
        // Sign centre on the facade: bottom edge above the shop windows.
        float bottom = ground + (vertical ? 3.4f : 3.15f + Unit(h, 7) * .45f);
        float top = bottom + all.height;
        if (top > ground + shape.Height - .4f) return 0;
        Vector2 at = face + new Vector2(right.x, right.z) * along;
        float midY = (bottom + top) * .5f;
        // The real wall: five rays from the street side (centre, ends, top, bottom).
        if (!Wall(shape, at, midY, normal, out float depth, out bool missing)) return missing ? -1 : 0;
        float half = all.width * .5f;
        float d1, d2, d3, d4;
        if (!Wall(shape, at - new Vector2(right.x, right.z) * half, midY, normal, out d1, out _) || !Wall(shape, at + new Vector2(right.x, right.z) * half, midY, normal, out d2, out _) ||
            !Wall(shape, at, top - .1f, normal, out d3, out _) || !Wall(shape, at, bottom + .1f, normal, out d4, out _)) return 0;
        float front = Mathf.Min(Mathf.Min(depth, d1), Mathf.Min(Mathf.Min(d2, d3), d4)), back = Mathf.Max(Mathf.Max(depth, d1), Mathf.Max(Mathf.Max(d2, d3), d4));
        if (back - front > .4f) return 0;
        // depth is measured from the envelope front plane; positive = behind it.
        Vector3 origin = new Vector3(at.x, midY, at.y) - normal * (front - .05f);
        Vector2 offset = all.center;
        int pair = (int)(Unit(h, 8) * Pairs.GetLength(0)) % Pairs.GetLength(0);
        if (kind == Kind.Industry && Unit(h, 10) < .5f) pair = 4;
        Color main = Palette[Pairs[pair, 0]], accent = Palette[Pairs[pair, 1]];
        if (style == 3) accent = main;
        foreach (var line in strokes) Polyline(line, offset, origin, right, normal, main);
        foreach (var line in accents) Polyline(line, offset, origin, right, normal, accent);
        Wash(origin, right, normal, all.width, all.height, main, ground);
        cell.anchors.Add(new Anchor { centre = origin, normal = normal, width = all.width, word = word });
        return 1;
    }

    // A neon frame around a printed facade sign of the bank.
    static bool Frame(NeonMapFacadeBank.Sign sign, uint h, Vector3 front, float ground, Cell cell)
    {
        Vector3 right = sign.matrix.GetColumn(0), up = sign.matrix.GetColumn(1);
        float width = right.magnitude, height = up.magnitude;
        if (width < .4f || height < .2f) return false;
        right /= width; up /= height;
        // Outward is the side of the building front.
        var normal = Vector3.Cross(right, up).normalized;
        if (Vector3.Dot(normal, front) < 0f) normal = -normal;
        if (Mathf.Abs(normal.y) > .3f || Vector3.Dot(normal, front) < .7f) return false;
        strokes.Clear(); accents.Clear();
        var box = new Rect(-width * .5f, -height * .5f, width, height);
        Rounded(box, .2f, .12f, accents);
        if (Unit(h, 11) < .5f) accents.Add(new[] { new Vector2(box.xMin - .2f, box.yMin - .36f), new Vector2(box.xMax + .2f, box.yMin - .36f) });
        int pair = (int)(Unit(h, 8) * Pairs.GetLength(0)) % Pairs.GetLength(0);
        Color colour = Palette[Pairs[pair, Unit(h, 12) < .5f ? 0 : 1]];
        Vector3 origin = sign.center + normal * .04f;
        foreach (var line in accents) Polyline(line, Vector2.zero, origin, right, normal, colour, up);
        Wash(origin, right, normal, width + .4f, height + .4f, colour, ground);
        cell.anchors.Add(new Anchor { centre = origin, normal = normal, width = width, word = "[frame]" });
        return true;
    }

    static bool Wall(NeonMapBuildingPhysicalEnvelope.Shape shape, Vector2 at, float y, Vector3 normal, out float depth, out bool missing)
    {
        depth = 0f; missing = false;
        var origin = new Vector3(at.x, y, at.y) + normal * 4f;
        if (!Physics.Raycast(origin, -normal, out var hit, 9f, ~((1 << 2) | (1 << 5)), QueryTriggerInteraction.Ignore)) { missing = true; return false; }
        if (Vector3.Dot(hit.normal, normal) < .85f || !shape.Contains(new Vector2(hit.point.x, hit.point.z), .9f)) return false;
        depth = hit.distance - 4f;
        return depth > -1.2f && depth < 3f;
    }

    // ---------- geometry ----------
    static readonly List<Vector2[]> strokes = new List<Vector2[]>(64), accents = new List<Vector2[]>(16);

    static void Polyline(Vector2[] line, Vector2 offset, Vector3 origin, Vector3 right, Vector3 normal, Color colour, Vector3 up = default)
    {
        if (up == default) up = Vector3.up;
        for (int i = 0; i + 1 < line.Length; i++)
        {
            Vector2 a = line[i] - offset, b = line[i + 1] - offset;
            Vector3 A = origin + right * a.x + up * a.y, B = origin + right * b.x + up * b.y;
            Vector3 dir = B - A; float length = dir.magnitude;
            if (length < .001f) continue;
            dir /= length;
            Vector3 across = Vector3.Cross(normal, dir).normalized * TubeHalfWidth;
            Vector3 cap = dir * (TubeHalfWidth * .3f);
            A -= cap; B += cap;
            int v = tv.Count;
            tv.Add(A - across); tv.Add(A + across); tv.Add(B + across); tv.Add(B - across);
            tu.Add(new Vector2(0f, 0f)); tu.Add(new Vector2(0f, 1f)); tu.Add(new Vector2(1f, 1f)); tu.Add(new Vector2(1f, 0f));
            tc.Add(colour); tc.Add(colour); tc.Add(colour); tc.Add(colour);
            // Wound to face the street: from behind (inside the building) the tubes are culled.
            ti.Add(v); ti.Add(v + 2); ti.Add(v + 1); ti.Add(v); ti.Add(v + 3); ti.Add(v + 2);
        }
    }

    // Colour on the wall around the sign and a pool on the pavement in front of it.
    static void Wash(Vector3 centre, Vector3 right, Vector3 normal, float width, float height, Color colour, float ground)
    {
        GlowQuad(centre - normal * .02f, right * (width * .5f + 1.1f), Vector3.up * (height * .5f + 1f), colour * WashLevel);
        var pool = centre + normal * 2.1f; pool.y = ground + 2f;
        if (Physics.Raycast(pool, Vector3.down, out var hit, 4f, ~((1 << 2) | (1 << 5)), QueryTriggerInteraction.Ignore) && hit.normal.y > .8f)
            GlowQuad(hit.point + Vector3.up * .04f, right * (width * .5f + 1.3f), normal * 1.9f, colour * PoolLevel);
    }

    static void GlowQuad(Vector3 c, Vector3 rx, Vector3 ry, Color colour)
    {
        int v = gv.Count;
        gv.Add(c - rx - ry); gv.Add(c - rx + ry); gv.Add(c + rx + ry); gv.Add(c + rx - ry);
        gu.Add(new Vector2(0f, 0f)); gu.Add(new Vector2(0f, 1f)); gu.Add(new Vector2(1f, 1f)); gu.Add(new Vector2(1f, 0f));
        gc.Add(colour); gc.Add(colour); gc.Add(colour); gc.Add(colour);
        gi.Add(v); gi.Add(v + 1); gi.Add(v + 2); gi.Add(v); gi.Add(v + 2); gi.Add(v + 3);
    }

    static Rect Bounds(List<Vector2[]> a, List<Vector2[]> b = null)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        foreach (var list in b == null ? new[] { a } : new[] { a, b })
            foreach (var line in list) foreach (var p in line) { x0 = Mathf.Min(x0, p.x); y0 = Mathf.Min(y0, p.y); x1 = Mathf.Max(x1, p.x); y1 = Mathf.Max(y1, p.y); }
        return x0 > x1 ? new Rect(0, 0, 0, 0) : Rect.MinMaxRect(x0, y0, x1, y1);
    }

    static void Rounded(Rect box, float margin, float corner, List<Vector2[]> into)
    {
        float x0 = box.xMin - margin, x1 = box.xMax + margin, y0 = box.yMin - margin, y1 = box.yMax + margin;
        into.Add(new[]
        {
            new Vector2(x0 + corner, y0), new Vector2(x1 - corner, y0), new Vector2(x1, y0 + corner), new Vector2(x1, y1 - corner),
            new Vector2(x1 - corner, y1), new Vector2(x0 + corner, y1), new Vector2(x0, y1 - corner), new Vector2(x0, y0 + corner), new Vector2(x0 + corner, y0)
        });
    }

    // ---------- stroke font: 4 x 6 grid, letters advance 5.6 units ----------
    const float Advance = 5.6f, GlyphWidth = 4f;
    static readonly Dictionary<char, Vector2[][]> glyphs = new Dictionary<char, Vector2[][]>();
    static readonly Vector2[][] Glass = Parse("0,6 4,6 2,3.2 0,6|2,3.2 2,.4|.8,.4 3.2,.4|2.9,5.3 3.6,6.6");
    static readonly Vector2[][] Arrow = Parse("0,3 3.6,3|2,4.6 3.6,3 2,1.4");
    static readonly string Font =
        "A=0,0 0,4 2,6 4,4 4,0|0,2.6 4,2.6;B=0,0 0,6 3,6 4,5 4,4 3,3 0,3|3,3 4,2 4,1 3,0 0,0;C=4,5 3,6 1,6 0,5 0,1 1,0 3,0 4,1;" +
        "D=0,0 0,6 2.6,6 4,4.6 4,1.4 2.6,0 0,0;E=4,6 0,6 0,0 4,0|0,3 3,3;F=4,6 0,6 0,0|0,3 3,3;G=4,5 3,6 1,6 0,5 0,1 1,0 3,0 4,1 4,2.8 2.2,2.8;" +
        "H=0,0 0,6|4,0 4,6|0,3 4,3;I=2,0 2,6|1,6 3,6|1,0 3,0;J=4,6 4,1 3,0 1,0 0,1;K=0,0 0,6|4,6 0,2|1.35,3.35 4,0;L=0,6 0,0 4,0;" +
        "M=0,0 0,6 2,3 4,6 4,0;N=0,0 0,6 4,0 4,6;O=1,0 0,1 0,5 1,6 3,6 4,5 4,1 3,0 1,0;P=0,0 0,6 3,6 4,5 4,4 3,3 0,3;" +
        "Q=1,0 0,1 0,5 1,6 3,6 4,5 4,1 3,0 1,0|2.6,1.4 4,-.2;R=0,0 0,6 3,6 4,5 4,4 3,3 0,3|2,3 4,0;" +
        "S=4,5 3,6 1,6 0,5 0,4 1,3 3,3 4,2 4,1 3,0 1,0 0,1;T=0,6 4,6|2,6 2,0;U=0,6 0,1 1,0 3,0 4,1 4,6;V=0,6 2,0 4,6;" +
        "W=0,6 1,0 2,3.4 3,0 4,6;X=0,0 4,6|0,6 4,0;Y=0,6 2,3 4,6|2,3 2,0;Z=0,6 4,6 0,0 4,0;" +
        "0=1,0 0,1 0,5 1,6 3,6 4,5 4,1 3,0 1,0;1=1,4.8 2.2,6 2.2,0|1,0 3.4,0;2=0,5 1,6 3,6 4,5 4,4 0,0 4,0;" +
        "3=0,5 1,6 3,6 4,5 4,4 3,3 1.6,3|3,3 4,2 4,1 3,0 1,0 0,1;4=3,0 3,6 0,2 4,2;5=4,6 0,6 0,3.4 3,3.4 4,2.4 4,1 3,0 1,0 0,1;" +
        "6=4,5 3,6 1,6 0,5 0,1 1,0 3,0 4,1 4,2.4 3,3.4 0,3.4;7=0,6 4,6 1.4,0;" +
        "8=1,3 0,4 0,5 1,6 3,6 4,5 4,4 3,3 1,3 0,2 0,1 1,0 3,0 4,1 4,2 3,3;9=0,1 1,0 3,0 4,1 4,5 3,6 1,6 0,5 0,3.6 1,2.6 4,2.6;" +
        "/=0,0 4,6;-=.6,3 3.4,3;.=1.6,0 2.4,0 2.4,.8 1.6,.8 1.6,0";

    static Vector2[][] Parse(string text)
    {
        var lines = text.Split('|'); var result = new Vector2[lines.Length][];
        for (int i = 0; i < lines.Length; i++)
        {
            var points = lines[i].Trim().Split(' '); result[i] = new Vector2[points.Length];
            for (int j = 0; j < points.Length; j++)
            {
                var xy = points[j].Split(',');
                result[i][j] = new Vector2(float.Parse(xy[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(xy[1], System.Globalization.CultureInfo.InvariantCulture));
            }
        }
        return result;
    }
    // For the poster lettering of NeonShopfronts (a new name: grafting keeps the old access of Glyph).
    internal static Vector2[][] FontGlyph(char ch) => Glyph(ch);
    static Vector2[][] Glyph(char ch)
    {
        if (glyphs.Count == 0)
            foreach (var entry in Font.Split(';'))
            {
                int eq = entry.IndexOf('=');
                if (eq == 1) glyphs[entry[0]] = Parse(entry.Substring(2));
            }
        return glyphs.TryGetValue(ch, out var g) ? g : null;
    }
    static float TextWidth(string text, float letter) => (text.Length * Advance - (Advance - GlyphWidth)) * letter / 6f;
    static void Text(string text, float letter, float x, float y, List<Vector2[]> into)
    {
        float s = letter / 6f;
        for (int i = 0; i < text.Length; i++)
        {
            var g = Glyph(text[i]);
            if (g != null) Shape(g, s, x + i * Advance * s, y, into);
        }
    }
    static void Shape(Vector2[][] shape, float s, float x, float y, List<Vector2[]> into)
    {
        foreach (var line in shape)
        {
            var copy = new Vector2[line.Length];
            for (int j = 0; j < line.Length; j++) copy[j] = new Vector2(x + line[j].x * s, y + line[j].y * s);
            into.Add(copy);
        }
    }

    // ---------- drawing ----------
    static bool Materials()
    {
        if (tubeMaterial != null && glowMaterial != null) return true;
        var soft = NeonLampGlare.SharedSoftMaterial;
        if (soft == null) return false;
        glowMaterial = new Material(soft) { name = "Storefront neon wash", hideFlags = HideFlags.DontUnloadUnusedAsset };
        tubeMaterial = new Material(soft) { name = "Storefront neon tubes", hideFlags = HideFlags.DontUnloadUnusedAsset };
        tubeMaterial.SetTexture("_BaseMap", TubeProfile());
        // Wash and pools both sides, tubes front only (render states, not shader keywords).
        glowMaterial.SetFloat("_Cull", 0f); tubeMaterial.SetFloat("_Cull", 2f);
        return true;
    }

    // Across the tube: a bright core of about 4 cm and a soft glow to the quad edge.
    static Texture2D TubeProfile()
    {
        const int size = 64;
        var texture = new Texture2D(4, size, TextureFormat.RGBAHalf, false, true)
            { name = "Neon tube profile", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontUnloadUnusedAsset };
        var pixels = new Color[4 * size];
        for (int y = 0; y < size; y++)
        {
            float d = Mathf.Abs((y + .5f) / size - .5f) * 2f;
            float core = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.12f, .24f, d));
            float halo = .30f * Mathf.Exp(-d * d / (.32f * .32f)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.7f, 1f, d)));
            float v = core + halo * (1f - core);
            for (int x = 0; x < 4; x++) pixels[y * 4 + x] = new Color(v, v, v, v);
        }
        texture.SetPixels(pixels); texture.Apply(false, true);
        return texture;
    }

    static void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (camera == null) return;
        bool main = camera.cameraType == CameraType.Game && camera.CompareTag("MainCamera");
        bool mirror = camera == NeonRoadMirror.Current;
        bool probe = NeonCarReflection.IsOwnCamera(camera);
        if (main) { DrawCalls = 0; VisibleCells = 0; }
        // No world streamer (main menu, other scenes): nothing to draw.
        if (!Enabled || (!main && !mirror && !probe) || !NeonCityLighting.NightActive || cells.Count == 0 || streamer == null) return;
        if (main && NeonWorldLoading.SuppressCameraRendering(camera)) return;
        if (!Materials()) return;
        float level = NeonCityLighting.EveningActive ? EveningScale : 1f;
        tubeMaterial.SetColor("_BaseColor", new Color(TubeLevel * level, TubeLevel * level, TubeLevel * level, 1f));
        glowMaterial.SetColor("_BaseColor", new Color(level, level, level, 1f));
        GeometryUtility.CalculateFrustumPlanes(camera, planes);
        Vector3 eye = camera.transform.position;
        float reach = probe ? 90f : Reach;
        var tubes = new RenderParams(tubeMaterial) { camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off, layer = 0 };
        var glow = new RenderParams(glowMaterial) { camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off, layer = 0 };
        foreach (var cell in cells.Values)
        {
            if (cell.tubes == null || cell.bounds.SqrDistance(eye) > reach * reach || !GeometryUtility.TestPlanesAABB(planes, cell.bounds)) continue;
            tubes.worldBounds = cell.bounds; glow.worldBounds = cell.bounds;
            Graphics.RenderMesh(tubes, cell.tubes, 0, Matrix4x4.identity);
            if (cell.glow != null) Graphics.RenderMesh(glow, cell.glow, 0, Matrix4x4.identity);
            if (main) { VisibleCells++; DrawCalls += cell.glow != null ? 2 : 1; }
        }
    }

    // ---------- probes ----------
    internal static string Census()
    {
        var census = new Dictionary<string, int>();
        foreach (var cell in cells.Values) foreach (var a in cell.anchors) census[a.word] = (census.TryGetValue(a.word, out int n) ? n : 0) + 1;
        var parts = new List<string>();
        foreach (var pair in census) parts.Add(pair.Key + "=" + pair.Value);
        parts.Sort(StringComparer.Ordinal);
        return "signs=" + Signs + " cells=" + cells.Count + " " + string.Join(" ", parts);
    }
    // The sign with the most other signs within 45 m, inside radius of a point (for photos).
    internal static bool Cluster(Vector3 point, float radius, out Vector3 centre, out Vector3 normal, out int neighbours)
    {
        centre = normal = default; neighbours = -1;
        var all = new List<Anchor>();
        foreach (var cell in cells.Values) all.AddRange(cell.anchors);
        foreach (var a in all)
        {
            if ((a.centre - point).sqrMagnitude > radius * radius) continue;
            int n = 0;
            foreach (var b in all) if ((b.centre - a.centre).sqrMagnitude < 45f * 45f && Vector3.Dot(b.normal, a.normal) > .7f) n++;
            if (n > neighbours) { neighbours = n; centre = a.centre; normal = a.normal; }
        }
        return neighbours >= 0;
    }
    // The placed sign nearest to a point (for photos).
    internal static bool Nearest(Vector3 point, out Vector3 centre, out Vector3 normal, out float width, out string word)
    {
        centre = normal = default; width = 0f; word = null; float best = float.MaxValue;
        foreach (var cell in cells.Values)
            foreach (var a in cell.anchors)
            {
                float d = (a.centre - point).sqrMagnitude;
                if (d < best) { best = d; centre = a.centre; normal = a.normal; width = a.width; word = a.word; }
            }
        return word != null;
    }
}
