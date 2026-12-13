using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Street detail as screen-space decals (the renderers already carry URP's decal feature for
// the street weathering): manhole covers on the lanes, gully grates at the kerb, repair
// patches, cracks, oil stains, tyre skid marks at junctions, lane arrows before junctions,
// chewing gum on wide pavements and grime at the base of town facades. Textures come from
// one 4 x 4 atlas in StreamingAssets/NeonStreet/decals.png (ambientCG CC0 + generated);
// the material is a copy of the street weathering decal (same shader and keywords).
// Spots are placed per 128 m cell along the road network (deterministic per line and
// station, height from a ray onto the road), a pool of projectors shows the nearest ones.
internal static class NeonRoadDecals
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-roaddecals") < 0;
    internal static int Pool = 230;
    internal static float Reach = 85f, Depth = 1f;
    static double heightSum; static int heightCount; static float heightMin = float.MaxValue, heightMax = float.MinValue;
    public static int Spots { get; private set; }
    public static int Shown { get; private set; }
    public static bool Ready => material != null;
    public static bool Busy { get; private set; }

    const float CellSize = 128f, Slot = 6f;
    // Atlas tiles, see Tools/Strassenbild20261201/decal_atlas.py.
    const int ManholeA = 0, Grate = 1, ManholeB = 2, ManholeC = 3, ManholeD = 4, Patch = 5, ArrowStraight = 6, ArrowLeftStraight = 7, ArrowLeft = 8,
        Gum = 9, OilRound = 10, OilTrail = 11, Skid = 12, Cracks = 13, WallGrime = 14, WallDrip = 15;
    struct Spot { public Vector3 position; public Quaternion rotation; public Vector3 size; public int tile; public float opacity; public int id; }
    sealed class Cell
    {
        public readonly List<Spot> spots = new List<Spot>();
        public readonly List<NeonExactRoadLayout.Segment> roads = new List<NeonExactRoadLayout.Segment>();
        public readonly List<NeonMapUrbanLayout.Building> walls = new List<NeonMapUrbanLayout.Building>();
        public float retry;
    }
    static readonly Dictionary<Vector2Int, Cell> cells = new Dictionary<Vector2Int, Cell>();
    static Dictionary<Vector2Int, List<NeonExactRoadLayout.Segment>> segmentBins;
    static Dictionary<Vector2Int, List<NeonMapUrbanLayout.Building>> buildingBins;
    static NeonMasterPlan plan;
    static NeonWorldStreamer streamer; static float nextStreamerSearch, nextScan, nextRefresh;
    static Material material; static bool atlasTried;
    static Transform root; static DecalProjector[] projectors; static int[] showing;
    static readonly List<(float distance, Spot spot)> candidates = new List<(float, Spot)>(2048);
    static readonly HashSet<int> wanted = new HashSet<int>();
    static int nextId;

    internal static void Tick()
    {
        if (!Enabled) { Hide(); return; }
        if (!NeonMapRebuildMode.Enabled || !NeonMapUrbanLayout.Ready) return;
        if (streamer == null && Time.unscaledTime >= nextStreamerSearch)
        {
            nextStreamerSearch = Time.unscaledTime + 2f;
            streamer = UnityEngine.Object.FindAnyObjectByType<NeonWorldStreamer>();
        }
        var view = Camera.main;
        if (streamer == null || view == null) { Hide(); return; }
        if (material == null && !LoadMaterial()) return;
        if (segmentBins == null) Index();
        Vector3 eye = view.transform.position;
        if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + .2f; BuildNearest(eye); }
        if (Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + .3f; Refresh(eye); }
    }

    // ---------- material ----------
    static bool LoadMaterial()
    {
        if (atlasTried) return false;
        atlasTried = true;
        var template = Resources.Load<Material>("NeonDistrictAtmosphere/StreetWeathering");
        string path = Path.Combine(Application.streamingAssetsPath, "NeonStreet", "decals.png");
        if (template == null || !File.Exists(path)) { Debug.LogWarning("NEON ROAD DECALS: template or atlas missing (" + path + ")"); return false; }
        var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, true, false) { name = "Neon street decal atlas", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = HideFlags.DontUnloadUnusedAsset };
        if (!atlas.LoadImage(File.ReadAllBytes(path), false)) { Debug.LogWarning("NEON ROAD DECALS: atlas unreadable"); return false; }
        atlas.Compress(true);
        atlas.Apply(true, true);
        material = new Material(template) { name = "Neon street decals", hideFlags = HideFlags.DontUnloadUnusedAsset };
        material.SetTexture("Base_Map", atlas);
        Debug.Log("NEON ROAD DECALS: atlas " + atlas.width + "x" + atlas.height + " " + atlas.format + " mips=" + atlas.mipmapCount);
        return true;
    }

    // ---------- placement ----------
    static Vector2Int CellOf(Vector2 p) => new Vector2Int(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.y / CellSize));
    static void Index()
    {
        plan = NeonMasterPlan.Load();
        segmentBins = new Dictionary<Vector2Int, List<NeonExactRoadLayout.Segment>>();
        foreach (var s in NeonExactRoadLayout.Shared.Segments)
        {
            if (s.Line.Class == NeonMasterPlan.RoadClass.Track) continue;
            var key = CellOf((s.A + s.B) * .5f);
            if (!segmentBins.TryGetValue(key, out var list)) segmentBins.Add(key, list = new List<NeonExactRoadLayout.Segment>());
            list.Add(s);
        }
        buildingBins = new Dictionary<Vector2Int, List<NeonMapUrbanLayout.Building>>();
        foreach (var b in NeonMapUrbanLayout.Shared.Buildings)
        {
            if (b == null || !b.Placed) continue;
            var key = CellOf(b.Center);
            if (!buildingBins.TryGetValue(key, out var list)) buildingBins.Add(key, list = new List<NeonMapUrbanLayout.Building>());
            list.Add(b);
        }
    }

    // Cells are filled piecewise: a road or wall is placed once the world chunk under it is
    // loaded (its colliders stand), the rest waits for a later scan.
    static void BuildNearest(Vector3 eye)
    {
        var centre = CellOf(new Vector2(eye.x, eye.z));
        Cell best = null; float bestDistance = float.MaxValue;
        for (int z = centre.y - 2; z <= centre.y + 2; z++)
            for (int x = centre.x - 2; x <= centre.x + 2; x++)
            {
                var key = new Vector2Int(x, z);
                float dx = Mathf.Max(0f, Mathf.Abs((x + .5f) * CellSize - eye.x) - CellSize * .5f), dz = Mathf.Max(0f, Mathf.Abs((z + .5f) * CellSize - eye.z) - CellSize * .5f);
                float d = dx * dx + dz * dz;
                if (d > (Reach + 40f) * (Reach + 40f)) continue;
                if (!cells.TryGetValue(key, out var cell))
                {
                    bool roads = segmentBins.TryGetValue(key, out var segments), walls = buildingBins.TryGetValue(key, out var buildings);
                    if (!roads && !walls) continue;
                    cells[key] = cell = new Cell();
                    if (roads) cell.roads.AddRange(segments);
                    if (walls) cell.walls.AddRange(buildings);
                }
                if ((cell.roads.Count == 0 && cell.walls.Count == 0) || Time.unscaledTime < cell.retry || d >= bestDistance) continue;
                best = cell; bestDistance = d;
            }
        Busy = best != null;
        if (best != null)
        {
            int before = best.spots.Count;
            for (int i = best.roads.Count - 1; i >= 0; i--)
            {
                var s = best.roads[i];
                if (!streamer.IsChunkLoaded(NeonWorldStreamer.Cell(new Vector3((s.A.x + s.B.x) * .5f, 0f, (s.A.y + s.B.y) * .5f)))) continue;
                Road(s, best); best.roads.RemoveAt(i);
            }
            for (int i = best.walls.Count - 1; i >= 0; i--)
            {
                var b = best.walls[i];
                if (!streamer.IsChunkLoaded(new Vector2Int(b.ChunkX, b.ChunkZ))) continue;
                Facade(b, best); best.walls.RemoveAt(i);
            }
            Spots += best.spots.Count - before;
            best.retry = Time.unscaledTime + 1f;
        }
        // Forget far cells.
        var drop = new List<Vector2Int>();
        foreach (var key in cells.Keys) if (Mathf.Abs(key.x - centre.x) > 4 || Mathf.Abs(key.y - centre.y) > 4) drop.Add(key);
        foreach (var key in drop) { Spots -= cells[key].spots.Count; cells.Remove(key); }
    }

    static uint Hash(int a, int b, int salt)
    {
        uint x = (uint)a * 0x9E3779B1u ^ (uint)b * 0x85EBCA77u ^ (uint)salt * 0xC2B2AE3Du;
        x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16;
        return x;
    }
    static float Unit(uint h) => (h & 0xFFFFFF) / 16777216f;

    static bool Ground(Vector2 at, out Vector3 point, out Vector3 normal)
    {
        point = normal = default;
        float reference = NeonExactMapTerrain.RoadReferenceHeight(at.x, at.y);
        if (!Physics.Raycast(new Vector3(at.x, reference + 2.5f, at.y), Vector3.down, out var hit, 5f, ~((1 << 2) | (1 << 5)), QueryTriggerInteraction.Ignore)) return false;
        if (hit.normal.y < .9f || Mathf.Abs(hit.point.y - reference) > .7f || hit.rigidbody != null) return false;
        point = hit.point; normal = hit.normal;
        float dy = hit.point.y - reference; heightSum += dy; heightCount++; heightMin = Mathf.Min(heightMin, dy); heightMax = Mathf.Max(heightMax, dy);
        return true;
    }

    static void Add(Cell cell, Vector2 at, Vector2 along, float across, float length, int tile, float opacity, float turn = 0f)
    {
        if (!Ground(at, out var point, out var normal)) return;
        var forward = new Vector3(along.x, 0f, along.y);
        if (turn != 0f) forward = Quaternion.AngleAxis(turn, Vector3.up) * forward;
        var rotation = Quaternion.LookRotation(-normal, Vector3.ProjectOnPlane(forward, normal).normalized);
        cell.spots.Add(new Spot { position = point, rotation = rotation, size = new Vector3(across, length, Depth), tile = tile, opacity = opacity, id = nextId++ });
    }

    static void Road(NeonExactRoadLayout.Segment s, Cell cell)
    {
        Vector2 delta = s.B - s.A; float length = delta.magnitude;
        if (length < 1f) return;
        Vector2 t = delta / length, side = new Vector2(t.y, -t.x);    // right of the travel direction A -> B
        var cls = s.Line.Class;
        bool motorway = cls == NeonMasterPlan.RoadClass.Motorway, street = cls == NeonMasterPlan.RoadClass.Main || cls == NeonMasterPlan.RoadClass.Minor || cls == NeonMasterPlan.RoadClass.Residential;
        float half = s.AsphaltHalfWidth > .5f ? s.AsphaltHalfWidth : s.Width * .5f;
        int line = s.Line.SourcePlanIndex;
        int first = Mathf.CeilToInt((float)(s.StationStart / Slot));
        for (int j = first; j * Slot < s.StationEnd; j++)
        {
            float f = (float)((j * Slot - s.StationStart) / Math.Max(.001, s.StationEnd - s.StationStart));
            Vector2 c = Vector2.Lerp(s.A, s.B, f);
            uint h = Hash(line, j, 1); float u = Unit(h), v = Unit(Hash(line, j, 2)), w = Unit(Hash(line, j, 3));
            float lane = half * .5f * (v < .5f ? 1f : -1f);
            if (street && u < .05f) Add(cell, c + side * lane, t, 1f, 1f, v < .33f ? ManholeA : v < .66f ? ManholeC : ManholeD, 1f, w * 360f);
            else if (street && u < .11f) Add(cell, c + side * ((half - .38f) * (v < .5f ? 1f : -1f)), t, .62f, .9f, Grate, 1f);
            else if (u < .20f) Add(cell, c + side * ((w - .5f) * half), t, 2f + 3f * v, 1.6f + 2.4f * w, Patch, .9f, (v - .5f) * 40f);
            else if (u < .31f) Add(cell, c + side * ((w - .5f) * half * 1.4f), t, 3.2f + 2.6f * v, 3.2f + 2.6f * v, Cracks, 1f, v * 360f);
            else if (!motorway && u < .47f) Add(cell, c + side * (lane + (w - .5f) * .6f), t, .9f + 1.1f * v, .9f + 1.3f * w, v < .6f ? OilRound : OilTrail, .9f, w * 180f);
            else if (u < .55f) Add(cell, c + side * lane, t, 1.75f, 9f + 5f * v, Skid, .3f + .1f * w);      // worn wheel tracks
            else if (u > .975f) Add(cell, c + side * lane, t, 1.7f, 4.8f, Skid, .85f, (v - .5f) * 30f);
            // Chewing gum on wide pavements of town streets.
            if (street && s.SidewalkWidth > 1.6f && Unit(Hash(line, j, 4)) < .12f)
                Add(cell, c + side * ((s.Width * .5f + s.SidewalkWidth * .5f) * (w < .5f ? 1f : -1f)), t, 1.3f, 1.3f, Gum, .8f, v * 360f);
        }
        // Junction approaches: lane arrows and skid marks near both ends of longer streets.
        if (!street || s.Line.LengthMetres < 70.0) return;
        foreach (bool atEnd in new[] { true, false })
        {
            double station = atEnd ? s.Line.LengthMetres - 19.0 : 19.0;
            if (station < s.StationStart || station >= s.StationEnd) continue;
            float f = (float)((station - s.StationStart) / Math.Max(.001, s.StationEnd - s.StationStart));
            Vector2 c = Vector2.Lerp(s.A, s.B, f), dir = atEnd ? t : -t, right = new Vector2(dir.y, -dir.x);
            uint h = Hash(line, atEnd ? 1 : 0, 7); float u = Unit(h);
            if (cls != NeonMasterPlan.RoadClass.Residential && u < .7f)
                Add(cell, c + right * (half * .5f), dir, 1.25f, 5f, u < .45f ? ArrowStraight : u < .6f ? ArrowLeftStraight : ArrowLeft, .92f);
            if (Unit(Hash(line, atEnd ? 1 : 0, 8)) < .6f)
                Add(cell, c + dir * 12f + right * (half * .45f), dir, 1.7f, 4.8f, Skid, .8f, (Unit(Hash(line, 3, 9)) - .5f) * 50f);
        }
    }

    // Grime along the base of town facades that face a street, now and then a drip streak.
    static void Facade(NeonMapUrbanLayout.Building b, Cell cell)
    {
        string area = plan != null ? plan.AreaName(b.Center) : "";
        bool town = area.StartsWith("Neon", StringComparison.Ordinal) || area.Contains("Innenstadt") || area.Contains("Westend") || area.Contains("Gewerbe") || area.Contains("Industrie") || area.Contains("Hafen");
        if (!town) return;
        var shape = NeonMapBuildingPhysicalEnvelope.For(b);
        float ground = NeonMapBuildingPhysicalEnvelope.Ground(b, shape, out _);
        uint h = 2166136261u;
        foreach (char ch in b.Id ?? "") { h ^= ch; h *= 16777619u; }
        Vector2 n2 = shape.Front.normalized;
        Vector2 face = shape.Center + n2 * (shape.Size.y * .5f);
        var foot = NeonExactRoadLayout.Shared.Nearest(face + n2 * 3f);
        if ((foot.PositionXZ - face).magnitude > 30f || Vector2.Dot(foot.PositionXZ - face, n2) < 1f) return;
        var normal = new Vector3(n2.x, 0f, n2.y);
        var origin = new Vector3(face.x, ground + .55f, face.y) + normal * 4f;
        if (!Physics.Raycast(origin, -normal, out var hit, 9f, ~((1 << 2) | (1 << 5)), QueryTriggerInteraction.Ignore) || Vector3.Dot(hit.normal, normal) < .85f) return;
        var wallRotation = Quaternion.LookRotation(-normal, Vector3.up);
        // The grime band is drawn upside down: dirt rises from the pavement.
        if (Unit(h) < .75f)
            cell.spots.Add(new Spot { position = hit.point, rotation = Quaternion.LookRotation(-normal, Vector3.down), size = new Vector3(shape.Size.x * .92f, 1.3f, .5f), tile = WallGrime, opacity = .75f, id = nextId++ });
        int drips = (int)(Unit(Hash((int)h, 1, 12)) * 3f);
        Vector3 rightW = Vector3.Cross(Vector3.up, -normal).normalized;
        for (int i = 0; i < drips; i++)
        {
            float x = (Unit(Hash((int)h, i, 13)) - .5f) * shape.Size.x * .8f, y = 3.2f + Unit(Hash((int)h, i, 14)) * Mathf.Max(0f, shape.Height - 6f);
            var at = hit.point + rightW * x + Vector3.up * (y - .55f);
            cell.spots.Add(new Spot { position = at, rotation = wallRotation, size = new Vector3(.45f, 1.7f, .5f), tile = WallDrip, opacity = .7f, id = nextId++ });
        }
    }

    // ---------- the projector pool ----------
    static void Hide()
    {
        if (projectors == null) return;
        for (int i = 0; i < projectors.Length; i++) { if (projectors[i] != null && projectors[i].enabled) projectors[i].enabled = false; showing[i] = -1; }
        Shown = 0;
    }

    static void Refresh(Vector3 eye)
    {
        if (root == null)
        {
            var go = new GameObject("Neon road decals") { hideFlags = HideFlags.DontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            root = go.transform;
            projectors = new DecalProjector[Pool]; showing = new int[Pool];
            for (int i = 0; i < Pool; i++)
            {
                var child = new GameObject("decal " + i); child.transform.SetParent(root, false);
                var p = child.AddComponent<DecalProjector>();
                p.material = material; p.pivot = Vector3.zero; p.drawDistance = Reach; p.fadeScale = .85f;
                p.startAngleFade = 35f; p.endAngleFade = 65f; p.enabled = false;
                projectors[i] = p; showing[i] = -1;
            }
        }
        candidates.Clear();
        float reach2 = Reach * Reach;
        foreach (var cell in cells.Values)
            foreach (var spot in cell.spots)
            {
                float d = (spot.position - eye).sqrMagnitude;
                if (d < reach2) candidates.Add((d, spot));
            }
        candidates.Sort((a, b) => a.distance.CompareTo(b.distance));
        int count = Mathf.Min(Pool, candidates.Count);
        wanted.Clear();
        for (int i = 0; i < count; i++) wanted.Add(candidates[i].spot.id);
        // Free projectors whose spot is no longer wanted, then fill them with new spots.
        var free = new Stack<int>();
        var placed = new HashSet<int>();
        for (int i = 0; i < Pool; i++)
        {
            if (showing[i] >= 0 && wanted.Contains(showing[i])) { placed.Add(showing[i]); continue; }
            showing[i] = -1; free.Push(i);
        }
        for (int i = 0; i < count; i++)
        {
            var spot = candidates[i].spot;
            if (placed.Contains(spot.id) || free.Count == 0) continue;
            int slot = free.Pop(); var p = projectors[slot];
            p.transform.SetPositionAndRotation(spot.position, spot.rotation);
            p.size = spot.size;
            int col = spot.tile % 4, row = spot.tile / 4;
            p.uvScale = new Vector2(.25f, .25f);
            p.uvBias = new Vector2(col * .25f, (3 - row) * .25f);
            p.fadeFactor = spot.opacity;
            if (!p.enabled) p.enabled = true;
            showing[slot] = spot.id;
        }
        foreach (int slot in free) if (projectors[slot].enabled) projectors[slot].enabled = false;
        Shown = count;
    }

    internal static string Census()
    {
        var tiles = new int[16];
        foreach (var cell in cells.Values) foreach (var s in cell.spots) tiles[s.tile]++;
        return "spots=" + Spots + " cells=" + cells.Count + " shown=" + Shown + " tiles=" + string.Join(",", tiles) +
            " hitMinusRoadRef=" + (heightCount > 0 ? (heightSum / heightCount).ToString("F3") + "[" + heightMin.ToString("F2") + ".." + heightMax.ToString("F2") + "]" : "-");
    }
}
