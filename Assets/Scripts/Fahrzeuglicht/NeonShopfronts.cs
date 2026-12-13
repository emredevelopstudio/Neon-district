using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Shop fronts and advertising for the town districts: striped awnings over ground-floor
// shops, roof billboards facing the main roads and LED video walls on the towers. Posters
// and screen content are generated once at start (fictional brands, the neon stroke font),
// glowing at night and the screens also by day. Placed per 128 m cell from the urban
// building list once the chunk's colliders stand (a ray finds the real wall); merged
// meshes per cell, URP Lit copies (plain, or the existing _EMISSION template), so no new
// shader programs. Drawn for the main camera, the wet-road mirror and the car reflection.
internal static class NeonShopfronts
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-shopfronts") < 0;
    internal static float Reach = 280f;
    internal static float PosterDay = .10f, PosterNight = 1.45f, ScreenDay = .85f, ScreenNight = 2.1f, ScreenSeconds = 7f;
    internal static float AwningShare = .5f, BillboardShare = .2f, ScreenShare = .32f;
    public static int Awnings { get; private set; }
    public static int Billboards { get; private set; }
    public static int Screens { get; private set; }
    public static bool Busy { get; private set; }

    const float CellSize = 128f;
    const int Channels = 4, PosterColumns = 4, PosterRows = 2;
    sealed class Builder
    {
        public readonly List<Vector3> v = new List<Vector3>(); public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> i = new List<int>();
        public void Clear() { v.Clear(); n.Clear(); uv.Clear(); i.Clear(); }
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            var normal = Vector3.Cross(b - a, c - a).normalized; int k = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d); n.Add(normal); n.Add(normal); n.Add(normal); n.Add(normal);
            uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
            i.Add(k); i.Add(k + 1); i.Add(k + 2); i.Add(k); i.Add(k + 2); i.Add(k + 3);
        }
        public void Double(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            Quad(a, b, c, d, ua, ub, uc, ud); Quad(d, c, b, a, ud, uc, ub, ua);
        }
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector2 uv0)
        {
            var normal = Vector3.Cross(b - a, c - a).normalized; int k = v.Count;
            v.Add(a); v.Add(b); v.Add(c); n.Add(normal); n.Add(normal); n.Add(normal); uv.Add(uv0); uv.Add(uv0); uv.Add(uv0);
            i.Add(k); i.Add(k + 1); i.Add(k + 2);
            k = v.Count; v.Add(c); v.Add(b); v.Add(a); n.Add(-normal); n.Add(-normal); n.Add(-normal); uv.Add(uv0); uv.Add(uv0); uv.Add(uv0);
            i.Add(k); i.Add(k + 1); i.Add(k + 2);
        }
        // Axis box from a centre, three half axes; uv covers a small solid patch of the atlas.
        public void Box(Vector3 c, Vector3 x, Vector3 y, Vector3 z, Vector2 at)
        {
            Vector3[] p = { c - x - y - z, c + x - y - z, c + x + y - z, c - x + y - z, c - x - y + z, c + x - y + z, c + x + y + z, c - x + y + z };
            int[][] faces = { new[] { 0, 3, 2, 1 }, new[] { 4, 5, 6, 7 }, new[] { 0, 4, 7, 3 }, new[] { 1, 2, 6, 5 }, new[] { 3, 7, 6, 2 }, new[] { 0, 1, 5, 4 } };
            foreach (var f in faces) Quad(p[f[0]], p[f[1]], p[f[2]], p[f[3]], at, at, at, at);
        }
        public Mesh Build(string name)
        {
            if (i.Count == 0) return null;
            var mesh = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, hideFlags = HideFlags.DontUnloadUnusedAsset };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(i, 0, true);
            mesh.RecalculateTangents(); mesh.UploadMeshData(true);
            return mesh;
        }
    }
    struct Anchor { public int kind; public Vector3 centre, normal; }
    sealed class Cell { public Mesh awnings, frames, posters; public readonly Mesh[] screens = new Mesh[Channels]; public Bounds bounds; public bool any; public readonly List<Anchor> anchors = new List<Anchor>(); }
    static readonly List<Anchor> anchors = new List<Anchor>();
    static readonly Dictionary<Vector2Int, Cell> cells = new Dictionary<Vector2Int, Cell>();
    static readonly Dictionary<Vector2Int, float> retryAt = new Dictionary<Vector2Int, float>();
    static readonly Dictionary<Vector2Int, int> retries = new Dictionary<Vector2Int, int>();
    static Dictionary<Vector2Int, List<NeonMapUrbanLayout.Building>> bins;
    static NeonMasterPlan plan;
    static NeonWorldStreamer streamer; static float nextStreamerSearch, nextScan;
    static Material awningMaterial, frameMaterial, posterMaterial; static readonly Material[] screenMaterials = new Material[Channels];
    static bool installed, failed;
    static readonly Plane[] planes = new Plane[6];
    static readonly Builder awning = new Builder(), frame = new Builder(), poster = new Builder();
    static readonly Builder[] screen = { new Builder(), new Builder(), new Builder(), new Builder() };

    internal static void Tick()
    {
        if (!Enabled) return;
        if (!installed) { installed = true; RenderPipelineManager.beginCameraRendering -= Draw; RenderPipelineManager.beginCameraRendering += Draw; }
        if (failed || !NeonMapRebuildMode.Enabled || !NeonMapUrbanLayout.Ready) return;
        if (streamer == null && Time.unscaledTime >= nextStreamerSearch)
        {
            nextStreamerSearch = Time.unscaledTime + 2f;
            streamer = UnityEngine.Object.FindAnyObjectByType<NeonWorldStreamer>();
        }
        var view = Camera.main;
        if (streamer == null || view == null) return;
        if (awningMaterial == null && !Materials()) { failed = true; return; }
        if (bins == null) Index();
        Animate();
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + .25f;
        Vector3 eye = view.transform.position;
        var drop = new List<Vector2Int>();
        foreach (var pair in cells) if (Distance(pair.Key, eye) > Reach + 2.5f * CellSize) drop.Add(pair.Key);
        foreach (var key in drop) { Release(cells[key]); cells.Remove(key); }
        var centre = new Vector2Int(Mathf.FloorToInt(eye.x / CellSize), Mathf.FloorToInt(eye.z / CellSize));
        int radius = Mathf.CeilToInt(Reach / CellSize) + 1;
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
        if (cell != null && (complete || (retries.TryGetValue(best, out int tried) && tried >= 6))) { cells[best] = cell; retryAt.Remove(best); retries.Remove(best); }
        else
        {
            if (cell != null) Release(cell);
            retries[best] = (retries.TryGetValue(best, out int n) ? n : 0) + 1;
            retryAt[best] = Time.unscaledTime + 1.5f;
        }
    }

    static float Distance(Vector2Int key, Vector3 eye)
    {
        float dx = Mathf.Max(0f, Mathf.Abs((key.x + .5f) * CellSize - eye.x) - CellSize * .5f);
        float dz = Mathf.Max(0f, Mathf.Abs((key.y + .5f) * CellSize - eye.z) - CellSize * .5f);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
    static void Release(Cell cell)
    {
        foreach (var m in new[] { cell.awnings, cell.frames, cell.posters }) if (m != null) UnityEngine.Object.Destroy(m);
        foreach (var m in cell.screens) if (m != null) UnityEngine.Object.Destroy(m);
    }
    static void Index()
    {
        plan = NeonMasterPlan.Load();
        bins = new Dictionary<Vector2Int, List<NeonMapUrbanLayout.Building>>();
        foreach (var b in NeonMapUrbanLayout.Shared.Buildings)
        {
            if (b == null || !b.Placed) continue;
            var key = new Vector2Int(Mathf.FloorToInt(b.Center.x / CellSize), Mathf.FloorToInt(b.Center.y / CellSize));
            if (!bins.TryGetValue(key, out var list)) bins.Add(key, list = new List<NeonMapUrbanLayout.Building>());
            list.Add(b);
        }
    }

    // ---------- placement ----------
    enum Kind { Neon, City, Industry, Homes, None }
    static Kind KindOf(string name) =>
        name.StartsWith("Neon-", StringComparison.Ordinal) ? Kind.Neon :
        name.Contains("Innenstadt") || name.Contains("Westend") || name.StartsWith("Neon ", StringComparison.Ordinal) ? Kind.City :
        name.Contains("Gewerbe") || name.Contains("Industrie") || name.Contains("Logistik") || name.Contains("Hafen") || name.Contains("Rennsport") ? Kind.Industry :
        name.Contains("Südstadt") || name.Contains("Sonnenhöhe") || name.Contains("Seelandschaft") ? Kind.Homes : Kind.None;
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
        foreach (var b in bins[key]) if (!streamer.IsChunkLoaded(new Vector2Int(b.ChunkX, b.ChunkZ))) { complete = false; return null; }
        awning.Clear(); frame.Clear(); poster.Clear(); foreach (var s in screen) s.Clear(); anchors.Clear();
        foreach (var b in bins[key]) if (!Place(b)) complete = false;
        var cell = new Cell
        {
            awnings = awning.Build("Shop awnings"), frames = frame.Build("Billboard frames"), posters = poster.Build("Billboard posters")
        };
        for (int c = 0; c < Channels; c++) cell.screens[c] = screen[c].Build("LED screens " + c);
        bool first = true;
        foreach (var m in new[] { cell.awnings, cell.frames, cell.posters, cell.screens[0], cell.screens[1], cell.screens[2], cell.screens[3] })
        {
            if (m == null) continue;
            if (first) { cell.bounds = m.bounds; first = false; } else cell.bounds.Encapsulate(m.bounds);
        }
        cell.any = !first; cell.anchors.AddRange(anchors);
        return cell;
    }

    static bool Wall(NeonMapBuildingPhysicalEnvelope.Shape shape, Vector3 at, Vector3 normal, out Vector3 point, out bool missing)
    {
        point = default; missing = false;
        if (!Physics.Raycast(at + normal * 4f, -normal, out var hit, 9f, ~((1 << 2) | (1 << 5)), QueryTriggerInteraction.Ignore)) { missing = true; return false; }
        if (Vector3.Dot(hit.normal, normal) < .85f || !shape.Contains(new Vector2(hit.point.x, hit.point.z), .9f)) return false;
        point = hit.point;
        return true;
    }

    // False while a wall ray found nothing yet (colliders still coming).
    static bool Place(NeonMapUrbanLayout.Building b)
    {
        var kind = KindOf(plan.AreaName(b.Center));
        if (kind == Kind.None) return true;
        uint h = Hash(b.Id ?? "");
        var shape = NeonMapBuildingPhysicalEnvelope.For(b);
        float ground = NeonMapBuildingPhysicalEnvelope.Ground(b, shape, out _);
        Vector2 n2 = shape.Front.normalized;
        Vector2 face = shape.Center + n2 * (shape.Size.y * .5f);
        var foot = NeonExactRoadLayout.Shared.Nearest(face + n2 * 3f);
        Vector2 toRoad = foot.PositionXZ - face;
        if (toRoad.magnitude > 32f || Vector2.Dot(toRoad, n2) < 1f) return true;
        bool mainRoad = foot.Line != null && (foot.Line.Class == NeonMasterPlan.RoadClass.Main || foot.Line.Class == NeonMasterPlan.RoadClass.Minor);
        var normal = new Vector3(n2.x, 0f, n2.y); var right = Vector3.Cross(Vector3.up, -normal).normalized;
        float width = shape.Size.x, height = shape.Height;
        var faceCentre = new Vector3(face.x, ground, face.y);
        bool ok = true;
        // Awnings over ground-floor shops (town and housing streets).
        float awningShare = kind == Kind.Industry ? AwningShare * .3f : kind == Kind.Homes ? AwningShare * .45f : AwningShare;
        if (b.DistrictProfile != "industry-hall" && width > 5f && Unit(h, 31) < awningShare)
        {
            int count = width > 16f && Unit(h, 32) < .55f ? 2 : 1;
            for (int k = 0; k < count; k++)
            {
                float w = Mathf.Clamp(width * (count == 1 ? .42f : .3f), 3f, 6.5f);
                float along = count == 1 ? (Unit(h, 33) - .5f) * (width - w) * .6f : (k == 0 ? -.25f : .25f) * width;
                var at = faceCentre + right * along + Vector3.up * 2.8f;
                if (!Wall(shape, at, normal, out var point, out bool missing)) { ok &= !missing; continue; }
                Awning(point + normal * .02f, right, normal, w, 1.35f, (int)(Unit(h, 34 + k) * 8f) % 8);
                anchors.Add(new Anchor { kind = 0, centre = point, normal = normal });
                Awnings++;
            }
        }
        // A billboard on the roof of low buildings that face a main road.
        if (mainRoad && kind != Kind.Homes && height > 6f && height < 19f && width > 8f && Unit(h, 41) < BillboardShare)
        {
            var at = faceCentre + Vector3.up * (height - .5f);
            if (Wall(shape, at, normal, out var point, out bool missing))
            {
                Billboard(new Vector3(point.x, ground + height, point.z) - normal * 1.2f, right, normal, Mathf.Min(8f, width * .7f), (int)(Unit(h, 42) * 8f) % 8);
                anchors.Add(new Anchor { kind = 1, centre = new Vector3(point.x, ground + height + 3f, point.z), normal = normal });
                Billboards++;
            }
            else ok &= !missing;
        }
        // LED video walls on towers in the centre.
        if ((kind == Kind.Neon || kind == Kind.City) && height > 22f && width > 9f && Unit(h, 51) < ScreenShare)
        {
            float y = Mathf.Min(height - 4f, 10f + Unit(h, 52) * 6f);
            var at = faceCentre + right * ((Unit(h, 53) - .5f) * width * .3f) + Vector3.up * y;
            if (Wall(shape, at, normal, out var point, out bool missing))
            {
                Screen(point + normal * .14f, right, normal, Mathf.Min(7.2f, width * .55f), (int)(Unit(h, 54) * 8f) % 8, (int)(Unit(h, 55) * Channels) % Channels);
                anchors.Add(new Anchor { kind = 2, centre = point, normal = normal });
                Screens++;
            }
            else ok &= !missing;
        }
        return ok;
    }

    // Sloped striped fabric with a front valance and side cheeks. The atlas holds one colour
    // scheme per row; u repeats two stripes per unit across the width.
    static void Awning(Vector3 wall, Vector3 right, Vector3 normal, float width, float depth, int scheme)
    {
        float vRow = (scheme + .5f) / 8f, u = Mathf.Max(1f, Mathf.Round(width / .55f)) * .5f;
        Vector3 hw = right * (width * .5f), drop = Vector3.down * .5f, valance = Vector3.down * .28f;
        Vector3 backL = wall - hw, backR = wall + hw, frontL = backL + normal * depth + drop, frontR = backR + normal * depth + drop;
        awning.Double(backL, frontL, frontR, backR, new Vector2(0, vRow), new Vector2(0, vRow), new Vector2(u, vRow), new Vector2(u, vRow));
        awning.Double(frontL, frontL + valance, frontR + valance, frontR, new Vector2(0, vRow), new Vector2(0, vRow), new Vector2(u, vRow), new Vector2(u, vRow));
        awning.Tri(backL, frontL + valance, frontL, new Vector2(.12f, vRow));
        awning.Tri(backR, frontR, frontR + valance, new Vector2(.12f, vRow));
    }

    static void Billboard(Vector3 roof, Vector3 right, Vector3 normal, float width, int design)
    {
        float height = width * .42f, lift = 1.4f;
        Vector3 centre = roof + Vector3.up * (lift + height * .5f);
        Vector2 metal = new Vector2(.5f, .5f);
        // Panel back box and two posts.
        frame.Box(centre - normal * .12f, right * (width * .5f + .12f), Vector3.up * (height * .5f + .12f), normal * .1f, metal);
        foreach (float s in new[] { -.32f, .32f })
            frame.Box(roof + right * (s * width) + Vector3.up * ((lift + height * .5f) * .5f) - normal * .3f, right * .12f, Vector3.up * ((lift + height * .5f) * .5f), normal * .12f, metal);
        Poster(poster, centre - normal * .01f, right, normal, width, height, design);
    }

    static void Screen(Vector3 centre, Vector3 right, Vector3 normal, float width, int design, int channel)
    {
        float height = width * .5f;
        frame.Box(centre - normal * .09f, right * (width * .5f + .2f), Vector3.up * (height * .5f + .2f), normal * .07f, new Vector2(.5f, .5f));
        Poster(screen[channel], centre, right, normal, width, height, design);
    }

    static void Poster(Builder b, Vector3 centre, Vector3 right, Vector3 normal, float width, float height, int design)
    {
        int col = design % PosterColumns, row = design / PosterColumns;
        float u0 = col / (float)PosterColumns, u1 = (col + 1) / (float)PosterColumns, v1 = 1f - row / (float)PosterRows, v0 = 1f - (row + 1) / (float)PosterRows;
        Vector3 hw = right * (width * .5f), hh = Vector3.up * (height * .5f), c = centre + normal * .005f;
        b.Quad(c - hw - hh, c - hw + hh, c + hw + hh, c + hw - hh, new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0));
    }

    // ---------- materials and generated textures ----------
    static bool Materials()
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var glow = Resources.Load<Material>("NeonPhase2Glow");
        if (lit == null || glow == null) { Debug.LogWarning("NEON SHOPFRONTS: URP Lit or glow template missing"); return false; }
        awningMaterial = new Material(lit) { name = "Shop awnings", hideFlags = HideFlags.DontUnloadUnusedAsset };
        awningMaterial.SetTexture("_BaseMap", AwningAtlas()); awningMaterial.SetFloat("_Smoothness", .18f);
        frameMaterial = new Material(lit) { name = "Billboard frames", hideFlags = HideFlags.DontUnloadUnusedAsset };
        frameMaterial.SetColor("_BaseColor", new Color(.12f, .125f, .13f)); frameMaterial.SetFloat("_Metallic", .6f); frameMaterial.SetFloat("_Smoothness", .45f); frameMaterial.SetFloat("_Cull", 0f);
        var posters = PosterAtlas();
        posterMaterial = new Material(glow) { name = "Billboard posters", hideFlags = HideFlags.DontUnloadUnusedAsset };
        Emissive(posterMaterial, posters, .3f);
        for (int c = 0; c < Channels; c++) { screenMaterials[c] = new Material(glow) { name = "LED screen " + c, hideFlags = HideFlags.DontUnloadUnusedAsset }; Emissive(screenMaterials[c], posters, .55f); }
        Debug.Log("NEON SHOPFRONTS: materials ready");
        return true;
    }
    static void Emissive(Material m, Texture2D texture, float smoothness)
    {
        m.SetTexture("_BaseMap", texture); m.SetTexture("_EmissionMap", texture);
        m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", smoothness);
        m.EnableKeyword("_EMISSION");
    }

    static void Animate()
    {
        bool night = NeonCityLighting.NightActive;
        float poster = night ? PosterNight : PosterDay, screenLevel = night ? ScreenNight : ScreenDay;
        posterMaterial.SetColor("_EmissionColor", new Color(poster, poster, poster));
        int step = Mathf.FloorToInt(Time.time / ScreenSeconds);
        for (int c = 0; c < Channels; c++)
        {
            var m = screenMaterials[c];
            m.SetColor("_EmissionColor", new Color(screenLevel, screenLevel, screenLevel));
            // Each channel steps through the designs on its own rhythm.
            int shift = (step + c * 3) % (PosterColumns * PosterRows);
            int col = shift % PosterColumns, row = shift / PosterColumns;
            m.SetTextureOffset("_BaseMap", new Vector2(col / (float)PosterColumns, -row / (float)PosterRows));
        }
    }

    static Texture2D AwningAtlas()
    {
        const int w = 64, h = 256;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Awning stripes", wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontUnloadUnusedAsset };
        Color[][] schemes =
        {
            new[] { new Color(.62f, .07f, .07f), new Color(.92f, .9f, .85f) }, new[] { new Color(.06f, .3f, .17f), new Color(.92f, .9f, .85f) },
            new[] { new Color(.08f, .16f, .38f), new Color(.92f, .9f, .85f) }, new[] { new Color(.12f, .12f, .13f), new Color(.12f, .12f, .13f) },
            new[] { new Color(.72f, .36f, .05f), new Color(.92f, .82f, .55f) }, new[] { new Color(.35f, .07f, .3f), new Color(.35f, .07f, .3f) },
            new[] { new Color(.05f, .34f, .36f), new Color(.88f, .88f, .82f) }, new[] { new Color(.55f, .52f, .45f), new Color(.75f, .72f, .62f) }
        };
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int scheme = y / 32;
                var c = schemes[scheme][x < 32 ? 0 : 1];
                float weave = .94f + .06f * ((x + y) % 3 == 0 ? 1f : 0f);
                px[y * w + x] = c * weave;
            }
        t.SetPixels(px); t.Apply(true, true);
        return t;
    }

    static readonly string[] Brands = { "NITRO", "VOLTA", "APEX", "NEON COLA", "DRIFTKING", "KAIZEN", "RAPIDO", "SKYLINE FM" };
    static readonly string[] Lines = { "FUEL YOUR NIGHT", "ELECTRIC 0-100 IN 2.9", "TYRES FOR THE EDGE", "ICE COLD", "TUNING PARTS", "MOTORS", "24/7 DELIVERY", "102.4 RADIO" };
    static readonly Color[][] Palettes =
    {
        new[] { new Color(.05f, .02f, .02f), new Color(.65f, .12f, .02f), new Color(1f, .62f, .1f) }, new[] { new Color(.01f, .05f, .14f), new Color(.02f, .3f, .42f), new Color(.3f, .95f, 1f) },
        new[] { new Color(.04f, .04f, .03f), new Color(.2f, .18f, .03f), new Color(1f, .85f, .1f) }, new[] { new Color(.5f, .02f, .04f), new Color(.85f, .05f, .08f), new Color(1f, 1f, 1f) },
        new[] { new Color(.1f, .01f, .16f), new Color(.45f, .04f, .5f), new Color(1f, .4f, .9f) }, new[] { new Color(.9f, .9f, .9f), new Color(.75f, .75f, .78f), new Color(.75f, .03f, .05f) },
        new[] { new Color(.01f, .08f, .03f), new Color(.05f, .35f, .12f), new Color(.6f, 1f, .4f) }, new[] { new Color(.03f, .02f, .12f), new Color(.2f, .1f, .5f), new Color(.5f, .75f, 1f) }
    };

    // Eight fictional adverts, 512 x 256 each, 4 x 2 in one texture.
    static Texture2D PosterAtlas()
    {
        const int pw = 512, ph = 256, w = pw * PosterColumns, h = ph * PosterRows;
        var px = new Color32[w * h];
        for (int d = 0; d < PosterColumns * PosterRows; d++)
        {
            int ox = (d % PosterColumns) * pw, oy = (PosterRows - 1 - d / PosterColumns) * ph;
            var pal = Palettes[d];
            for (int y = 0; y < ph; y++)
                for (int x = 0; x < pw; x++)
                {
                    float gy = y / (float)ph, stripe = ((x + y * 2) / 22) % 2 == 0 ? 1f : .9f;
                    var c = Color.Lerp(pal[0], pal[1], gy * .8f + .1f * Mathf.Sin(x * .01f + d)) * stripe;
                    if (x < 6 || x >= pw - 6 || y < 6 || y >= ph - 6) c = pal[2] * .8f;
                    px[(oy + y) * w + ox + x] = c;
                }
            // A ring logo, the brand and the line under it.
            Ring(px, w, ox + 70, oy + 150, 44, 9, pal[2]);
            Text(px, w, Brands[d], ox + 132, oy + 120, 70, 11f, pal[2], pw - 150);
            Text(px, w, Lines[d], ox + 136, oy + 52, 34, 5.5f, Color.Lerp(pal[2], Color.white, .5f), pw - 160);
        }
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Billboard posters", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontUnloadUnusedAsset };
        t.SetPixels32(px); t.Apply(true, true);
        return t;
    }
    static void Ring(Color32[] px, int w, int cx, int cy, float r, float thickness, Color colour)
    {
        for (int y = (int)(cy - r - thickness); y <= cy + r + thickness; y++)
            for (int x = (int)(cx - r - thickness); x <= cx + r + thickness; x++)
            {
                float d = Mathf.Abs(Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r);
                float a = Mathf.Clamp01(thickness * .5f - d + .5f);
                if (a > 0f) Blend(px, w, x, y, colour, a);
            }
    }
    static void Text(Color32[] px, int w, string text, int x0, int y0, float letter, float stroke, Color colour, int maxWidth)
    {
        float s = letter / 6f, advance = 5.6f * s, total = text.Length * advance;
        if (total > maxWidth) { s *= maxWidth / total; advance = 5.6f * s; stroke *= Mathf.Max(.6f, maxWidth / total); }
        for (int i = 0; i < text.Length; i++)
        {
            var g = NeonStorefrontNeon.FontGlyph(text[i]);
            if (g == null) continue;
            foreach (var line in g)
                for (int k = 0; k + 1 < line.Length; k++)
                    Segment(px, w, new Vector2(x0 + i * advance + line[k].x * s, y0 + line[k].y * s), new Vector2(x0 + i * advance + line[k + 1].x * s, y0 + line[k + 1].y * s), stroke, colour);
        }
    }
    static void Segment(Color32[] px, int w, Vector2 a, Vector2 b, float stroke, Color colour)
    {
        float r = stroke * .5f;
        int xMin = (int)(Mathf.Min(a.x, b.x) - r - 1), xMax = (int)(Mathf.Max(a.x, b.x) + r + 1), yMin = (int)(Mathf.Min(a.y, b.y) - r - 1), yMax = (int)(Mathf.Max(a.y, b.y) + r + 1);
        Vector2 ab = b - a; float len2 = Mathf.Max(ab.sqrMagnitude, 1e-4f);
        for (int y = yMin; y <= yMax; y++)
            for (int x = xMin; x <= xMax; x++)
            {
                var p = new Vector2(x, y); float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                float d = (p - (a + ab * t)).magnitude;
                float alpha = Mathf.Clamp01(r - d + .5f);
                if (alpha > 0f) Blend(px, w, x, y, colour, alpha);
            }
    }
    static void Blend(Color32[] px, int w, int x, int y, Color colour, float alpha)
    {
        if (x < 0 || y < 0 || x >= w || y * w + x >= px.Length) return;
        int k = y * w + x; Color c = px[k];
        px[k] = Color.Lerp(c, colour, alpha);
    }

    // ---------- drawing ----------
    static void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (!Enabled || camera == null || awningMaterial == null || cells.Count == 0 || streamer == null) return;
        bool main = camera.cameraType == CameraType.Game && camera.CompareTag("MainCamera");
        bool mirror = camera == NeonRoadMirror.Current;
        bool probe = NeonCarReflection.IsOwnCamera(camera);
        if (!main && !mirror && !probe) return;
        if (main && NeonWorldLoading.SuppressCameraRendering(camera)) return;
        GeometryUtility.CalculateFrustumPlanes(camera, planes);
        Vector3 eye = camera.transform.position;
        float reach = probe ? 110f : Reach;
        var shadows = main ? ShadowCastingMode.On : ShadowCastingMode.Off;
        foreach (var cell in cells.Values)
        {
            if (!cell.any || cell.bounds.SqrDistance(eye) > reach * reach || !GeometryUtility.TestPlanesAABB(planes, cell.bounds)) continue;
            Render(cell.awnings, awningMaterial, camera, shadows, cell.bounds);
            Render(cell.frames, frameMaterial, camera, shadows, cell.bounds);
            Render(cell.posters, posterMaterial, camera, ShadowCastingMode.Off, cell.bounds);
            for (int c = 0; c < Channels; c++) Render(cell.screens[c], screenMaterials[c], camera, ShadowCastingMode.Off, cell.bounds);
        }
    }
    static void Render(Mesh mesh, Material material, Camera camera, ShadowCastingMode shadows, Bounds bounds)
    {
        if (mesh == null) return;
        var rp = new RenderParams(material) { camera = camera, shadowCastingMode = shadows, receiveShadows = true, worldBounds = bounds, layer = 0,
            lightProbeUsage = LightProbeUsage.BlendProbes, reflectionProbeUsage = ReflectionProbeUsage.BlendProbes };
        Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.identity);
    }

    // Nearest awning (0), billboard (1) or LED screen (2) to a point (for photos).
    internal static bool Nearest(int kind, Vector3 point, out Vector3 centre, out Vector3 normal)
    {
        centre = normal = default; float best = float.MaxValue;
        foreach (var cell in cells.Values)
            foreach (var a in cell.anchors)
            {
                if (a.kind != kind) continue;
                float d = (a.centre - point).sqrMagnitude;
                if (d < best) { best = d; centre = a.centre; normal = a.normal; }
            }
        return best < float.MaxValue;
    }
    internal static string Census() => "awnings=" + Awnings + " billboards=" + Billboards + " screens=" + Screens + " cells=" + cells.Count;
}
