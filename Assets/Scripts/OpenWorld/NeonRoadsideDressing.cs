using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Frames the open roads: guardrails on the outside of bends, hedge rows and shrub
// groups along the property line, bollards, delineator posts, utility poles, service
// boxes and the odd parked car on the verge. Everything stands beyond the sidewalk on
// ground the meadow mask reports as free (no road corridor, paving, building, water or
// reserved place) and is drawn with GPU instancing from meshes the game already ships.
// Scene objects are only a small pool of box colliders near the player and the few
// parked cars, which are the street-parking models the parcels already use.
internal static class NeonRoadsideDressing
{
    internal static bool Enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-no-roadside") < 0;
    internal static float DrawRange = 170f, ShrubRange = 115f, SmallRange = 120f;
    internal static long TriangleBudget = 340000;
    internal static bool CastShadows = true, Solid = true;
    // District character from the world map (NeonMasterPlan areas): city centre, homes,
    // industry and the open land around. -neon-roadside-flat restores one mix everywhere.
    internal enum Profile { City, Homes, Industry, Outskirts }
    internal static bool DistrictProfiles = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-roadside-flat") < 0;
    // Extra lamps where the street-lamp plan leaves a main road dark: one every GapSpacing
    // metres when no planned lamp stands within GapReach.
    internal static float GapSpacing = 34f, GapReach = 27f, GapLampRange = 150f;
    internal static float GapPoolNight = .30f, GapPoolEvening = .22f, GapPoolRange = 90f, GapPoolSize = 4f, NightLampDetail = 25f;
    internal static int GapPoolMaximum = 24;
    // Start lines and gates of the city sprints stay free.
    const float EventClear = 16f;
    const float CellSize = 96f, RunLength = 60f, Step = 2f;
    public static int GapLamps { get; private set; }

    public static int VisibleInstances { get; private set; }
    public static int DrawCalls { get; private set; }
    public static long SubmittedTriangles { get; private set; }
    public static int ReadyCells => cells.Count;
    public static bool Busy => building != null;
    public static int PlacedItems { get; private set; }

    sealed class Batch
    {
        public Mesh mesh; public int submesh; public Material material; public long triangles; public bool shadow;
        public readonly List<Matrix4x4> poses = new List<Matrix4x4>(256);
    }
    sealed class Level { public float range; public Batch[] parts; public Matrix4x4[] local; public long triangles; }
    sealed class Model { public Level[] levels; public float radius; }
    struct Item { public int model; public Matrix4x4 matrix; public Vector3 centre; }
    struct SolidBox { public Vector3 centre, size; public Quaternion rotation; }
    struct Parked { public int which; public Vector3 ground; public Quaternion rotation; }
    const int ParkedCar = int.MaxValue;
    sealed class Cell
    {
        public readonly List<Item> items = new List<Item>(64);
        public readonly List<SolidBox> solids = new List<SolidBox>(32);
        public List<Parked> parked; public GameObject carRoot;
        public Bounds bounds; public bool hasBounds;
    }

    static bool installed, failed;
    static NeonExactRoadLayout roads; static NeonMapGrassMask mask;
    static readonly Dictionary<Vector2Int, List<NeonExactRoadLayout.Segment>> segments = new Dictionary<Vector2Int, List<NeonExactRoadLayout.Segment>>();
    static readonly Dictionary<Vector2Int, Cell> cells = new Dictionary<Vector2Int, Cell>();
    static readonly Dictionary<Vector2Int, float> postponed = new Dictionary<Vector2Int, float>();
    static readonly Dictionary<Vector2Int, List<Vector2>> planted = new Dictionary<Vector2Int, List<Vector2>>();
    // Ground patches of the hand-built exterior places (yards, paving, forest floor).
    struct Face { public Vector2 a, b, c; }
    static readonly Dictionary<Vector2Int, List<Face>> authored = new Dictionary<Vector2Int, List<Face>>();
    public static int AuthoredFaces { get; private set; }
    static readonly List<Batch> batches = new List<Batch>();
    static readonly List<Model> models = new List<Model>();
    static readonly List<Vector2Int> order = new List<Vector2Int>();
    static readonly List<NeonMapStreetFurniturePlan.Fixture> lamps = new List<NeonMapStreetFurniturePlan.Fixture>(32);
    static readonly Matrix4x4[] buffer = new Matrix4x4[1023];
    static readonly Plane[] planes = new Plane[6];
    static readonly List<SolidBox> nearSolids = new List<SolidBox>(64);
    static BoxCollider[] pool; static GameObject poolRoot;
    static IEnumerator building; static Vector2Int buildingKey;
    static Transform player; static float nextPlayerSearch, nextSolids;
    static int rail, marker, bollard, pole, box, shrub, sapling;
    static int tree = -1, gapLamp = -1, container = -1, crate = -1, barrel = -1, generator = -1, cabinet2 = -1, bench = -1, bin = -1, planter = -1;
    // Models of the exterior pack (already warmed for instanced drawing by the world warm-up).
    static int shipContainer = -1, pallet = -1, fence = -1, clippedHedge = -1, steelBollard = -1, seating = -1;
    // Grafik-Paket 2 Teil B: a second, wide-crowned street tree for a share of the avenues, hedge ends and pocket
    // parks. Its places show the jacaranda of NeonGrafikJacaranda while that is active, otherwise the tree above.
    // The crown (about 5.5 m from the trunk) keeps WideCrownRoom metres to every map building; a share of the
    // wide trees is in bloom (lilac jacaranda, as the jacarandas of Forza Horizon 5).
    // Grafik 04.12.2026: lower shares (were .4/.5/.45) now that the other places get the street species below.
    internal static float WideAvenueShare = .25f, WideHedgeShare = .3f, WideParkShare = .3f, WideTreeRadius = 6.4f, WideCrownRoom = 5.3f, WideBloomShare = .35f;
    static readonly Vector3 WideTrunk = new Vector3(.75f, 3f, .75f), SmallTrunk = new Vector3(.45f, 3f, .45f);
    static int wideTree = -1, bloomTree = -1; static Level[] jacarandaLevels, bloomLevels; static bool wideJacaranda;
    // Grafik 04.12.2026: the street species of NeonGrafikStrassenbaeume (model, crown room in metres, narrow crown).
    static int[] streetModels; static float[] streetRooms; static bool[] streetNarrow;
    struct Footprint { public Vector2 centre, right, front, half; }
    static readonly Dictionary<Vector2Int, List<Footprint>> footprints = new Dictionary<Vector2Int, List<Footprint>>();
    public static int VisibleWideTrees { get; private set; }
    sealed class PackInfo { public float length, width, height; public bool alongX; }
    static readonly Dictionary<int, PackInfo> packInfo = new Dictionary<int, PackInfo>();
    internal static long TriangleBudgetCity = 380000;
    static NeonMasterPlan plan; static NeonMapStreetLampBank lampBank;
    static readonly List<Vector2> eventPoints = new List<Vector2>();
    static readonly List<Vector3> gapBulbs = new List<Vector3>(256);
    static Mesh poolMesh; static readonly List<Vector3> poolVertices = new List<Vector3>(512); static readonly List<Color> poolColours = new List<Color>(512);
    static readonly List<Vector2> poolUvs = new List<Vector2>(512); static readonly List<int> poolIndices = new List<int>(768);
    static readonly List<NeonStreetParking> cars = new List<NeonStreetParking>();
    static readonly List<Vector2> carFootprints = new List<Vector2>();
    static GameObject carContact;
    static readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();

    // Called every frame from the presentation update of the open world.
    internal static void Tick()
    {
        if (!Enabled || failed) return;
        if (!installed)
        {
            var main = Camera.main;
            if (!NeonMapRebuildMode.Enabled || !NeonMapUrbanLayout.Ready || main == null || NeonWorldLoading.SuppressCameraRendering(main)) return;
            try { Install(); }
            catch (Exception error) { failed = true; Debug.LogWarning("Roadside dressing is not available: " + error.Message); return; }
        }
        var view = Camera.main;
        if (view == null) return;
        // A scene change (main menu -> world, reload) destroys the collider pool and the
        // parked cars of every built cell: start over with empty cells in the new scene.
        if (Solid && (poolRoot == null || pool == null))
        {
            foreach (var old in cells.Values) if (old.carRoot != null) UnityEngine.Object.Destroy(old.carRoot);
            cells.Clear(); postponed.Clear(); lampSets.Clear(); building = null; PlacedItems = 0; GapLamps = 0; player = null;
            poolRoot = new GameObject("Roadside prop physics");
            pool = new BoxCollider[28];
            for (int i = 0; i < pool.Length; i++)
            {
                var go = new GameObject("Roadside prop body " + i); go.transform.SetParent(poolRoot.transform, false);
                pool[i] = go.AddComponent<BoxCollider>(); go.SetActive(false);
            }
        }
        if (player == null && Time.unscaledTime >= nextPlayerSearch)
        {
            nextPlayerSearch = Time.unscaledTime + 2f;
            var car = UnityEngine.Object.FindAnyObjectByType<PrototypeCarController>();
            if (car != null) player = car.transform;
        }
        Vector3 focus = player != null ? player.position : view.transform.position;
        Generate(focus);
        if (Solid && Time.unscaledTime >= nextSolids) { nextSolids = Time.unscaledTime + .25f; PlaceSolids(focus); }
    }

    static void Install()
    {
        roads = NeonExactRoadLayout.Shared;
        mask = NeonMapGrassMask.Prepare();
        foreach (var s in roads.Segments)
        {
            if (s.Line.Class == NeonMasterPlan.RoadClass.Motorway || s.Line.Class == NeonMasterPlan.RoadClass.Track) continue;
            float reach = s.HalfCorridorWidth + 4f;
            var low = Key(new Vector2(s.Bounds.xMin - reach, s.Bounds.yMin - reach)); var high = Key(new Vector2(s.Bounds.xMax + reach, s.Bounds.yMax + reach));
            for (int z = low.y; z <= high.y; z++) for (int x = low.x; x <= high.x; x++)
            {
                var key = new Vector2Int(x, z);
                if (!segments.TryGetValue(key, out var list)) segments.Add(key, list = new List<NeonExactRoadLayout.Segment>());
                list.Add(s);
            }
        }
        var greenery = Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);
        if (greenery != null)
            foreach (var p in greenery.placements)
            {
                var key = new Vector2Int(Mathf.FloorToInt(p.position.x / 32f), Mathf.FloorToInt(p.position.z / 32f));
                if (!planted.TryGetValue(key, out var list)) planted.Add(key, list = new List<Vector2>());
                list.Add(new Vector2(p.position.x, p.position.z));
            }
        foreach (var site in Resources.LoadAll<TextAsset>("ExteriorPack/Sites"))
        {
            try { ReadSite(site.bytes); }
            catch (Exception) { /* not a site table (the street extension list is JSON) */ }
        }
        plan = NeonMasterPlan.Load();
        var sprints = NeonCitySprintData.Current?.routes;
        if (sprints != null)
            foreach (var route in sprints)
            {
                if (route?.path == null || route.path.Length < 2) continue;
                eventPoints.Add(route.Staging);
                for (int g = 0; g < route.GateCount; g++) eventPoints.Add(route.At(route.GateDistance(g), out _));
            }
        BuildModels(greenery);
        int ring = Mathf.CeilToInt((DrawRange + CellSize) / CellSize);
        for (int z = -ring; z <= ring; z++) for (int x = -ring; x <= ring; x++) order.Add(new Vector2Int(x, z));
        order.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
        RenderPipelineManager.beginCameraRendering -= Draw; RenderPipelineManager.beginCameraRendering += Draw;
        installed = true;
        var pack = new System.Text.StringBuilder();
        foreach (var pair in packInfo) pack.Append(' ').Append(pair.Key).Append(':').Append(pair.Value.length.ToString("F1")).Append('x').Append(pair.Value.width.ToString("F1")).Append('x').Append(pair.Value.height.ToString("F1"))
            .Append(" levels ").Append(models[pair.Key].levels.Length).Append(" tris ").Append(models[pair.Key].levels[0].triangles);
        Debug.Log("ROADSIDE DRESSING: " + models.Count + " models, " + segments.Count + " road cells, " + AuthoredFaces + " authored ground faces kept free; pack" + pack +
            "; tree " + (tree >= 0 ? models[tree].levels[0].triangles : -1) + " lamp " + (gapLamp >= 0 ? models[gapLamp].levels[0].triangles : -1) + " wide tree " + (wideTree >= 0 ? "on" : "off") + " bloom " + (bloomTree >= 0 ? "on" : "off"));
    }

    // The hand-built places bring their own furniture and ground: every model position
    // counts like a planted tree, every ground patch stays free of roadside props.
    static void ReadSite(byte[] bytes)
    {
        using var reader = new System.IO.BinaryReader(new System.IO.MemoryStream(bytes, false));
        if (reader.ReadInt32() != 1) return;
        int count = reader.ReadInt32();
        if (count < 0 || count > 100000) return;
        for (int i = 0; i < count; i++)
        {
            reader.ReadBytes(reader.ReadInt32());
            float x = reader.ReadSingle(), z = reader.ReadSingle();
            reader.ReadSingle(); reader.ReadSingle(); reader.ReadSingle();
            var key = new Vector2Int(Mathf.FloorToInt(x / 32f), Mathf.FloorToInt(z / 32f));
            if (!planted.TryGetValue(key, out var list)) planted.Add(key, list = new List<Vector2>());
            list.Add(new Vector2(x, z));
        }
        int patches = reader.ReadInt32();
        for (int p = 0; p < patches; p++)
        {
            reader.ReadBytes(reader.ReadInt32()); reader.ReadSingle(); reader.ReadSingle();
            int n = reader.ReadInt32(), indexCount = reader.ReadInt32();
            var points = new Vector2[n];
            for (int v = 0; v < n; v++) points[v] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            for (int t = 0; t + 2 < indexCount; t += 3)
            {
                var face = new Face { a = points[reader.ReadInt32()], b = points[reader.ReadInt32()], c = points[reader.ReadInt32()] };
                var low = Vector2.Min(face.a, Vector2.Min(face.b, face.c)); var high = Vector2.Max(face.a, Vector2.Max(face.b, face.c));
                for (int z = Mathf.FloorToInt((low.y - 2f) / 32f); z <= Mathf.FloorToInt((high.y + 2f) / 32f); z++)
                    for (int x = Mathf.FloorToInt((low.x - 2f) / 32f); x <= Mathf.FloorToInt((high.x + 2f) / 32f); x++)
                    {
                        var key = new Vector2Int(x, z);
                        if (!authored.TryGetValue(key, out var faces)) authored.Add(key, faces = new List<Face>());
                        faces.Add(face);
                    }
                AuthoredFaces++;
            }
        }
    }
    static float EdgeDistanceSquared(Vector2 p, Vector2 a, Vector2 b)
    {
        var d = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(d.sqrMagnitude, 1e-12f));
        return (p - a - d * t).sqrMagnitude;
    }
    static bool OnAuthoredGround(Vector2 p, float radius)
    {
        if (!authored.TryGetValue(new Vector2Int(Mathf.FloorToInt(p.x / 32f), Mathf.FloorToInt(p.y / 32f)), out var faces)) return false;
        float reach = (radius + .35f) * (radius + .35f);
        foreach (var f in faces)
        {
            float x = (f.b.x - f.a.x) * (p.y - f.a.y) - (f.b.y - f.a.y) * (p.x - f.a.x);
            float y = (f.c.x - f.b.x) * (p.y - f.b.y) - (f.c.y - f.b.y) * (p.x - f.b.x);
            float z = (f.a.x - f.c.x) * (p.y - f.c.y) - (f.a.y - f.c.y) * (p.x - f.c.x);
            if (x >= 0 && y >= 0 && z >= 0 || x <= 0 && y <= 0 && z <= 0) return true;
            if (EdgeDistanceSquared(p, f.a, f.b) <= reach || EdgeDistanceSquared(p, f.b, f.c) <= reach || EdgeDistanceSquared(p, f.c, f.a) <= reach) return true;
        }
        return false;
    }

    // ---------- models ----------
    static Batch Part(Mesh mesh, int submesh, Material material, bool shadow)
    {
        foreach (var b in batches) if (b.mesh == mesh && b.submesh == submesh && b.material == material) return b;
        var batch = new Batch { mesh = mesh, submesh = submesh, material = material, shadow = shadow, triangles = (long)mesh.GetIndexCount(submesh) / 3 };
        batches.Add(batch); return batch;
    }
    static int Add(float radius, params Level[] levels)
    {
        foreach (var level in levels) { level.triangles = 0; foreach (var part in level.parts) level.triangles += part.triangles; }
        models.Add(new Model { levels = levels, radius = radius }); return models.Count - 1;
    }
    static Level Simple(float range, params (Batch part, Matrix4x4 local)[] parts)
    {
        var level = new Level { range = range, parts = new Batch[parts.Length], local = new Matrix4x4[parts.Length] };
        for (int i = 0; i < parts.Length; i++) { level.parts[i] = parts[i].part; level.local[i] = parts[i].local; }
        return level;
    }
    static Material Tinted(Material source, string name, Color colour, float metallic, float smoothness)
    {
        var m = new Material(source) { name = name, hideFlags = HideFlags.DontUnloadUnusedAsset, enableInstancing = true };
        m.SetColor("_BaseColor", colour); m.SetFloat("_Metallic", metallic); m.SetFloat("_Smoothness", smoothness);
        return m;
    }
    static void BuildModels(NeonMapNaturalAssetBank greenery)
    {
        var beam = Resources.Load<Mesh>("NeonAutobahn20/WBeam"); var steel = Resources.Load<Material>("NeonAutobahn20/Steel");
        if (beam == null || steel == null || !steel.enableInstancing) throw new InvalidOperationException("guardrail mesh or instanced steel material missing");
        var white = Tinted(steel, "Roadside white plastic", new Color(.86f, .87f, .85f), 0f, .38f);
        var black = Tinted(steel, "Roadside black plastic", new Color(.035f, .035f, .04f), 0f, .30f);
        var anthracite = Tinted(steel, "Roadside coated steel", new Color(.13f, .14f, .15f), .35f, .42f);
        var timber = Tinted(steel, "Roadside weathered timber", new Color(.20f, .15f, .11f), 0f, .16f);
        var unit = Prism(4, 1f, 1f, 1f, "Roadside box");
        var round = Prism(10, 1f, 1f, 1f, "Roadside round post");
        var tapered = Prism(8, 1f, .62f, 1f, "Roadside tapered pole");
        Matrix4x4 M(Vector3 p, Vector3 s) => Matrix4x4.TRS(p, Quaternion.identity, s);
        // The W-beam is four metres long along X with its face toward -Z.
        rail = Add(2.1f, Simple(DrawRange, (Part(beam, 0, steel, true), Matrix4x4.identity),
            (Part(unit, 0, steel, true), M(new Vector3(-1f, 0f, .09f), new Vector3(.11f, .72f, .07f))),
            (Part(unit, 0, steel, true), M(new Vector3(1f, 0f, .09f), new Vector3(.11f, .72f, .07f)))));
        marker = Add(.6f, Simple(SmallRange, (Part(unit, 0, white, true), M(Vector3.zero, new Vector3(.12f, 1.02f, .05f))),
            (Part(unit, 0, black, false), M(new Vector3(0f, .72f, 0f), new Vector3(.125f, .22f, .054f)))));
        bollard = Add(.5f, Simple(SmallRange, (Part(round, 0, anthracite, true), M(Vector3.zero, new Vector3(.17f, .92f, .17f))),
            (Part(round, 0, white, false), M(new Vector3(0f, .72f, 0f), new Vector3(.178f, .09f, .178f)))));
        pole = Add(4.6f, Simple(DrawRange, (Part(tapered, 0, timber, true), M(Vector3.zero, new Vector3(.30f, 8.6f, .30f))),
            (Part(unit, 0, timber, true), M(new Vector3(0f, 7.7f, 0f), new Vector3(1.9f, .11f, .11f))),
            (Part(round, 0, anthracite, false), M(new Vector3(-.8f, 7.81f, 0f), new Vector3(.07f, .16f, .07f))),
            (Part(round, 0, anthracite, false), M(new Vector3(.8f, 7.81f, 0f), new Vector3(.07f, .16f, .07f)))));
        box = -1;
        var cabinet = Resources.Load<Mesh>("NeonDowntown/Props/UtilityBox_Mesh0"); var cabinetPaint = Resources.Load<Material>("NeonDowntown/Props/UtilityBox_Material0");
        if (cabinet != null && cabinetPaint != null && cabinetPaint.enableInstancing)
        {
            var b = cabinet.bounds; float scale = Mathf.Clamp(1.25f / Mathf.Max(.05f, b.size.y), .01f, 100f);
            box = Add(.9f, Simple(SmallRange, (Part(cabinet, 0, cabinetPaint, true), Matrix4x4.TRS(new Vector3(-b.center.x, -b.min.y, -b.center.z) * scale, Quaternion.identity, Vector3.one * scale))));
        }
        // The saplings of the plant bank are far too detailed for a verge (25,000 triangles
        // in their middle level); the shrub alone carries hedges and groups.
        shrub = Plant(greenery, "shrub_04", 1.55f); sapling = -1;
        // Street trees: the park tree of the plant bank at avenue size, middle level close up.
        tree = Plant(greenery, "tree_small_02-round-existing", 7.2f, 34f, DrawRange);
        // Grafik-Paket 2 Teil B: the wide-crowned trees (in leaf, in bloom) start as the same tree; SyncWideTree swaps their levels.
        wideTree = tree >= 0 ? Add(Mathf.Max(models[tree].radius, WideTreeRadius), models[tree].levels) : -1;
        bloomTree = tree >= 0 ? Add(Mathf.Max(models[tree].radius, WideTreeRadius), models[tree].levels) : -1;
        BuildStreetSpecies();
        IndexFootprints();
        // Street furniture and yard goods the parcels already draw instanced.
        var props = Resources.Load<NeonMapParcelPropsBank>(NeonMapParcelPropsBank.ResourcePath);
        if (props != null)
        {
            container = Prop(props, "industrial_pastic_container"); crate = Prop(props, "wooden_crate_01"); barrel = Prop(props, "barrel_03");
            generator = Prop(props, "portable_generator"); cabinet2 = Prop(props, "utility_box_01"); bench = Prop(props, "painted_wooden_bench");
            bin = Prop(props, "metal_trash_can"); planter = Prop(props, "planter_box_02");
        }
        shipContainer = PackModel("shipping-container-20ft", true); pallet = PackModel("wooden-pallet", false);
        fence = PackModel("modular_chainlink_fence", true, 60f); clippedHedge = PackModel("clipped-hedge-straight", true);
        steelBollard = PackModel("folding-steel-bollard", false); seating = PackModel("modular_street_seating", true, 60f);
        TriangleBudget = Math.Max(TriangleBudget, TriangleBudgetCity);
        // The game's own street lamp, day and night materials, for dark stretches of main roads.
        lampBank = Resources.Load<NeonMapStreetLampBank>(NeonMapStreetLampBank.ResourcePath);
        if (lampBank != null && lampBank.approvedForRuntime && lampBank.parts.Length > 0)
        {
            var levelParts = new List<(Batch, Matrix4x4)>[3]; for (int l = 0; l < 3; l++) levelParts[l] = new List<(Batch, Matrix4x4)>();
            var lift = Matrix4x4.Translate(Vector3.up * -lampBank.rootBounds.min.y);
            foreach (var part in lampBank.parts)
                for (int l = 0; l < 3; l++)
                {
                    var mesh = l == 0 ? part.near : l == 1 ? part.middle : part.far; if (mesh == null) continue;
                    for (int sub = 0; sub < mesh.subMeshCount; sub++)
                    {
                        if (sub >= part.day.Length || part.day[sub] == null || !part.day[sub].enableInstancing || mesh.GetIndexCount(sub) == 0) continue;
                        var batch = Part(mesh, sub, part.day[sub], l < 2);
                        if (sub < part.night.Length && part.night[sub] != null && part.night[sub].enableInstancing) nightMaterials[batch] = part.night[sub];
                        levelParts[l].Add((batch, lift * part.rootFromMesh));
                    }
                }
            if (levelParts[0].Count > 0 && levelParts[2].Count > 0)
                gapLamp = Add(4.5f, Simple(NeonMapStreetLighting.NearDistance, levelParts[0].ToArray()), Simple(NeonMapStreetLighting.MiddleDistance, levelParts[1].ToArray()),
                    Simple(DrawRange, levelParts[2].ToArray()));
        }
        // Parked cars are the street-parking models of the parcels (two levels, seated
        // tyres, contact shadow), placed the same way.
        carContact = Resources.Load<GameObject>("ExteriorPack/StreetFurniture/park-contact");
        if (carContact != null)
            foreach (var car in Resources.LoadAll<NeonStreetParking>("ExteriorPack/Parking"))
            {
                if (car == null || car.nearMesh == null || car.farMesh == null) continue;
                cars.Add(car);
                carFootprints.Add(car.footprint.x > .5f && car.footprint.y > 1f ? car.footprint : new Vector2(1.8f, 4.2f));
            }
    }
    // A model of the exterior pack: root with LOD0..LOD2 children, LODGroup transitions as on the
    // parcels. Used only when every material is instancing capable.
    static int PackModel(string key, bool shadows, float singleRange = -1f)
    {
        var prefab = Resources.Load<GameObject>("ExteriorPack/Models/" + key);
        if (prefab == null) return -1;
        var group = prefab.GetComponent<LODGroup>();
        var sets = new List<Renderer[]>();
        if (group != null) foreach (var lod in group.GetLODs()) sets.Add(lod.renderers);
        else sets.Add(prefab.GetComponentsInChildren<MeshRenderer>(true));
        float size = group != null ? Mathf.Max(.5f, group.size) : 4f;
        var transitions = group != null ? Array.ConvertAll(group.GetLODs(), l => l.screenRelativeTransitionHeight) : new[] { .013f };
        var root = prefab.transform.worldToLocalMatrix;
        var levels = new List<Level>(); Bounds box = default; bool boxed = false;
        for (int l = 0; l < sets.Count; l++)
        {
            var parts = new List<(Batch, Matrix4x4)>();
            foreach (var renderer in sets[l])
            {
                if (!(renderer is MeshRenderer meshRenderer)) continue;
                var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh; if (mesh == null) continue;
                var materials = meshRenderer.sharedMaterials; var local = root * renderer.transform.localToWorldMatrix;
                for (int sub = 0; sub < Mathf.Min(mesh.subMeshCount, materials.Length); sub++)
                {
                    if (materials[sub] == null || mesh.GetIndexCount(sub) == 0) continue;
                    if (!materials[sub].enableInstancing) return -1;
                    parts.Add((Part(mesh, sub, materials[sub], shadows && l == 0 && renderer.shadowCastingMode != ShadowCastingMode.Off), local));
                }
                if (l == 0) { var b = mesh.bounds; var c = local.MultiplyPoint3x4(b.center); var e = Vector3.Scale(b.extents, local.lossyScale); var wb = new Bounds(c, e * 2f); if (boxed) box.Encapsulate(wb); else { box = wb; boxed = true; } }
            }
            if (parts.Count == 0) continue;
            // Distance where the LOD group switches: size / (2 tan(fov/2) * relative height), fov about 60 degrees.
            float range = l == sets.Count - 1 ? (sets.Count == 1 && singleRange > 0f ? singleRange : DrawRange) : Mathf.Clamp(size / (1.155f * Mathf.Max(.01f, transitions[l])), 6f, DrawRange);
            levels.Add(Simple(range, parts.ToArray()));
        }
        if (levels.Count == 0 || !boxed) return -1;
        // Pivot on the ground.
        var lift = Matrix4x4.Translate(Vector3.up * -box.min.y);
        foreach (var level in levels) for (int i = 0; i < level.local.Length; i++) level.local[i] = lift * level.local[i];
        int index = Add(Mathf.Max(box.extents.x, Mathf.Max(box.extents.y, box.extents.z)), levels.ToArray());
        bool alongX = box.size.x >= box.size.z;
        packInfo[index] = new PackInfo { length = alongX ? box.size.x : box.size.z, width = alongX ? box.size.z : box.size.x, height = box.size.y, alongX = alongX };
        return index;
    }
    // One item off the road edge; false when the ground is taken or unsuitable.
    static bool Place(Cell cell, int model, Vector2 spot, float radius, float flat, Quaternion rotation, Vector3 scale, Vector3 solid, float lift = 0f, bool free = true)
    {
        if (model < 0 || free && !Free(spot, radius) || !Ground(spot, flat, out var ground)) return false;
        ground.y += lift;
        var item = new Item { model = model, matrix = Matrix4x4.TRS(ground - Vector3.up * .03f, rotation, scale) };
        float r = models[model].radius * Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z)); item.centre = ground + Vector3.up * (r * .6f);
        cell.items.Add(item);
        var bounds = new Bounds(item.centre, Vector3.one * (r * 2f + 1f));
        if (cell.hasBounds) cell.bounds.Encapsulate(bounds); else { cell.bounds = bounds; cell.hasBounds = true; }
        if (solid.sqrMagnitude > 0f) cell.solids.Add(new SolidBox { centre = ground + rotation * new Vector3(0f, solid.y * .5f, 0f), size = solid, rotation = rotation });
        return true;
    }
    // Fence and hedge lines: whole segments, stretched a little so they join on the 2 m grid.
    static void Linear(Cell cell, int model, long slot, Vector2 edge, Vector2 across, Vector2 along, float offset, float yaw, float flat, bool solid)
    {
        if (model < 0 || !packInfo.TryGetValue(model, out var info)) return;
        int k = Mathf.Max(1, Mathf.RoundToInt(info.length / Step));
        if (slot % k != 0) return;
        float span = k * Step, fit = span / info.length;
        var centre = edge + across * offset + along * (span * .5f);
        float r = info.width * .5f + .1f;
        if (!Free(centre - along * (span * .5f - .3f), r) || !Free(centre + along * (span * .5f - .3f), r)) return;
        var rotation = Quaternion.Euler(0f, yaw + (info.alongX ? -90f : 0f), 0f);
        var scale = info.alongX ? new Vector3(fit, 1f, 1f) : new Vector3(1f, 1f, fit);
        var box = solid ? (info.alongX ? new Vector3(span, info.height, info.width) : new Vector3(info.width, info.height, span)) : Vector3.zero;
        Place(cell, model, centre, r, flat, rotation, scale, box);
    }
    static void Container(Cell cell, Vector2 spot, float yaw, uint h)
    {
        if (shipContainer < 0 || !packInfo.TryGetValue(shipContainer, out var info)) return;
        var rotation = Quaternion.Euler(0f, yaw + (info.alongX ? -90f : 0f) + ((h >> 3 & 1u) == 0u ? 0f : 180f), 0f);
        var box = info.alongX ? new Vector3(info.length, info.height, info.width) : new Vector3(info.width, info.height, info.length);
        if (!Place(cell, shipContainer, spot, info.length * .5f + .2f, .93f, rotation, Vector3.one, box)) return;
        // Every third one carries a second container.
        if ((h >> 6) % 3u == 0u) Place(cell, shipContainer, spot, 0f, .93f, rotation * Quaternion.Euler(0f, (h >> 9 & 1u) == 0u ? 0f : 180f, 0f), Vector3.one, Vector3.zero, info.height, false);
    }
    static void Pallets(Cell cell, Vector2 spot, float yaw, uint h)
    {
        if (pallet < 0 || !packInfo.TryGetValue(pallet, out var info)) return;
        int count = 1 + (int)(h % 5u); var rotation = Quaternion.Euler(0f, yaw + (Unit(h >> 4) - .5f) * 20f, 0f);
        if (!Place(cell, pallet, spot, info.length * .5f + .1f, .9f, rotation, Vector3.one, Vector3.zero)) return;
        for (int i = 1; i < count; i++) Place(cell, pallet, spot, 0f, .9f, rotation * Quaternion.Euler(0f, (Unit(h >> (6 + i)) - .5f) * 8f, 0f), Vector3.one, Vector3.zero, info.height * i, false);
    }
    static int Prop(NeonMapParcelPropsBank bank, string id)
    {
        var entry = Array.Find(bank.entries, e => e != null && e.id == id);
        if (entry == null || entry.levels == null || entry.levels.Length == 0) return -1;
        var levels = new List<Level>();
        for (int l = 0; l < entry.levels.Length; l++)
        {
            var source = entry.levels[l]; var parts = new List<(Batch, Matrix4x4)>();
            foreach (var part in source.parts)
                if (part?.mesh != null && part.material != null && part.material.enableInstancing && part.submesh < part.mesh.subMeshCount)
                    parts.Add((Part(part.mesh, part.submesh, part.material, l == 0), part.localMatrix));
            if (parts.Count == 0) continue;
            // The last level stays until the general prop range.
            levels.Add(Simple(l == entry.levels.Length - 1 ? Mathf.Max(source.maximumDistance, SmallRange) : source.maximumDistance, parts.ToArray()));
        }
        if (levels.Count == 0) return -1;
        var size = entry.actualLocalBounds.size;
        return Add(Mathf.Max(.4f, Mathf.Max(size.x, Mathf.Max(size.y, size.z)) * .6f), levels.ToArray());
    }
    static int Plant(NeonMapNaturalAssetBank bank, string id, float height, float nearRange = 11f, float farRange = -1f)
    {
        if (bank == null) return -1;
        var species = Array.Find(bank.species, s => s != null && s.id == id);
        if (species == null || species.near == null || species.middle == null || species.far == null || species.bounds.size.y < .05f) return -1;
        float scale = height / species.bounds.size.y;
        var levels = new List<Level>();
        // The nearest level of the bank (27,000 triangles for the shrub) is made for a park
        // bed at walking pace; the verge uses the middle and far levels.
        var sources = new[] { species.middle, species.far }; var ranges = new[] { nearRange, farRange > 0f ? farRange : ShrubRange };
        for (int i = 0; i < sources.Length; i++)
        {
            var parts = new List<(Batch, Matrix4x4)>();
            foreach (var part in sources[i])
            {
                if (part == null || part.mesh == null || part.materials == null) continue;
                for (int sub = 0; sub < Mathf.Min(part.mesh.subMeshCount, part.materials.Length); sub++)
                    if (part.materials[sub] != null && part.materials[sub].enableInstancing && part.mesh.GetIndexCount(sub) > 0)
                        parts.Add((Part(part.mesh, sub, part.materials[sub], false), Matrix4x4.Scale(Vector3.one * scale)));
            }
            if (parts.Count == 0) return -1;
            levels.Add(Simple(ranges[i], parts.ToArray()));
        }
        return Add(height * .8f, levels.ToArray());
    }
    // Upright prism from y = 0 to y = 1 with the given cross-section (1 = unit square or circle).
    static Mesh Prism(int sides, float width, float top, float depth, string name)
    {
        var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var indices = new List<int>();
        float turn = sides == 4 ? Mathf.PI * .25f : 0f, radius = sides == 4 ? .70710678f : .5f;
        for (int i = 0; i < sides; i++)
        {
            float a = turn + i * Mathf.PI * 2f / sides, b = turn + (i + 1) * Mathf.PI * 2f / sides;
            var p = new Vector3(Mathf.Cos(a) * radius * width, 0f, Mathf.Sin(a) * radius * depth); var q = new Vector3(Mathf.Cos(b) * radius * width, 0f, Mathf.Sin(b) * radius * depth);
            var normal = sides == 4 ? Vector3.Cross(q - p, Vector3.up).normalized * -1f : Vector3.zero;
            int at = vertices.Count;
            vertices.Add(p); vertices.Add(q); vertices.Add(new Vector3(q.x * top, 1f, q.z * top)); vertices.Add(new Vector3(p.x * top, 1f, p.z * top));
            if (sides == 4) for (int n = 0; n < 4; n++) normals.Add(normal);
            else { normals.Add(new Vector3(p.x, 0, p.z).normalized); normals.Add(new Vector3(q.x, 0, q.z).normalized); normals.Add(new Vector3(q.x, 0, q.z).normalized); normals.Add(new Vector3(p.x, 0, p.z).normalized); }
            indices.Add(at); indices.Add(at + 3); indices.Add(at + 2); indices.Add(at); indices.Add(at + 2); indices.Add(at + 1);
        }
        int centre = vertices.Count; vertices.Add(new Vector3(0f, 1f, 0f)); normals.Add(Vector3.up);
        for (int i = 0; i < sides; i++)
        {
            float a = turn + i * Mathf.PI * 2f / sides, b = turn + (i + 1) * Mathf.PI * 2f / sides;
            int at = vertices.Count;
            vertices.Add(new Vector3(Mathf.Cos(a) * radius * width * top, 1f, Mathf.Sin(a) * radius * depth * top)); normals.Add(Vector3.up);
            vertices.Add(new Vector3(Mathf.Cos(b) * radius * width * top, 1f, Mathf.Sin(b) * radius * depth * top)); normals.Add(Vector3.up);
            indices.Add(centre); indices.Add(at + 1); indices.Add(at);
        }
        var mesh = new Mesh { name = name, hideFlags = HideFlags.DontUnloadUnusedAsset };
        mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, new Vector2[vertices.Count]); mesh.SetTriangles(indices, 0);
        mesh.RecalculateTangents(); mesh.RecalculateBounds(); mesh.UploadMeshData(true);
        return mesh;
    }

    // ---------- placement ----------
    static Vector2Int Key(Vector2 p) => new Vector2Int(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.y / CellSize));
    static uint Hash(uint a, uint b, uint c)
    {
        uint h = 2166136261u; h = (h ^ a) * 16777619u; h = (h ^ b) * 16777619u; h = (h ^ c) * 16777619u;
        h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16; return h;
    }
    static uint Hash(string text) { uint h = 2166136261u; foreach (char c in text) h = (h ^ c) * 16777619u; return h; }
    static float Unit(uint h) => (h & 0xFFFFFF) / 16777216f;
    // Grafik-Paket 2 Teil B: the wide crown for a share of the runs where no map building stands within the crown;
    // a share of those runs is in bloom (one street blooms together).
    static int TreeFor(uint seed, uint street, float share, Vector2 trunk)
    {
        if (wideTree < 0 || Unit(Hash(seed, 23u, 5u)) >= share || !CrownClear(trunk, WideCrownRoom)) return StreetTree(street, trunk);
        return bloomTree >= 0 && Unit(Hash(seed, 29u, 3u)) < WideBloomShare ? bloomTree : wideTree;
    }
    // Grafik 04.12.2026: the species of the street (one per road line); a narrow species where the crown of that one
    // would reach a map building; the old tree without the species.
    static int StreetTree(uint street, Vector2 trunk)
    {
        if (streetModels == null) return tree;
        int n = streetModels.Length, pick = (int)(Hash(street, 41u, 7u) % (uint)n);
        if (CrownClear(trunk, streetRooms[pick])) return streetModels[pick];
        int narrowest = -1;
        for (int k = 1; k <= n; k++)
        {
            int i = (pick + k) % n;
            if (!streetNarrow[i]) continue;
            if (CrownClear(trunk, streetRooms[i])) return streetModels[i];
            if (narrowest < 0 || streetRooms[i] < streetRooms[narrowest]) narrowest = i;
        }
        return narrowest >= 0 ? streetModels[narrowest] : streetModels[pick];
    }
    static void BuildStreetSpecies()
    {
        streetModels = null;
        if (!FindTemplates(out var bark, out var branches, out var leaves)) return;
        NeonGrafikStrassenbaeume.Prepare(bark, branches, leaves);
        var arten = NeonGrafikStrassenbaeume.Arten;
        if (arten.Count == 0) return;
        var kinds = new int[arten.Count]; var rooms = new float[arten.Count]; var narrow = new bool[arten.Count];
        float[] ranges = { NeonGrafikStrassenbaeume.NearRange, NeonGrafikStrassenbaeume.MiddleRange, DrawRange };
        var text = new System.Text.StringBuilder("ROADSIDE DRESSING: street species, triangles");
        for (int a = 0; a < arten.Count; a++)
        {
            var art = arten[a]; var levels = new Level[3]; var local = Matrix4x4.Scale(Vector3.one * art.scale);
            for (int l = 0; l < 3; l++)
            {
                var parts = new List<(Batch, Matrix4x4)>(); var mesh = art.meshes[l];
                for (int sub = 0; sub < Mathf.Min(mesh.subMeshCount, art.materials[l].Length); sub++)
                    if (art.materials[l][sub] != null && art.materials[l][sub].enableInstancing && mesh.GetIndexCount(sub) > 0)
                        parts.Add((Part(mesh, sub, art.materials[l][sub], l < NeonGrafikStrassenbaeume.ShadowLevels), local));
                levels[l] = Simple(ranges[l], parts.ToArray());
            }
            kinds[a] = Add(Mathf.Max(art.crown, art.height * .6f), levels);
            rooms[a] = art.crown * .9f; narrow[a] = art.narrow;
            text.Append(' ').Append(art.slug);
            foreach (var level in levels) text.Append(' ').Append(level.triangles);
        }
        streetModels = kinds; streetRooms = rooms; streetNarrow = narrow;
        Debug.Log(text.ToString());
    }
    static bool Wide(int model) => model >= 0 && (model == wideTree || model == bloomTree);
    // Footprints of the placed map buildings (their physical envelopes) in 32 m cells, for CrownClear.
    static void IndexFootprints()
    {
        footprints.Clear();
        if (wideTree < 0 || NeonMapUrbanLayout.Shared == null) return;
        int count = 0;
        foreach (var b in NeonMapUrbanLayout.Shared.Buildings)
        {
            if (!b.Placed) continue;
            var shape = NeonMapBuildingPhysicalEnvelope.For(b);
            var f = new Footprint { centre = shape.Center, right = shape.Right.normalized, front = shape.Front.normalized, half = shape.Size * .5f };
            float reach = f.half.magnitude;
            var low = new Vector2Int(Mathf.FloorToInt((f.centre.x - reach) / 32f), Mathf.FloorToInt((f.centre.y - reach) / 32f));
            var high = new Vector2Int(Mathf.FloorToInt((f.centre.x + reach) / 32f), Mathf.FloorToInt((f.centre.y + reach) / 32f));
            for (int z = low.y; z <= high.y; z++) for (int x = low.x; x <= high.x; x++)
            {
                var key = new Vector2Int(x, z);
                if (!footprints.TryGetValue(key, out var list)) footprints[key] = list = new List<Footprint>(4);
                list.Add(f);
            }
            count++;
        }
        // The boulevard shop block (NeonBoulevardFrontage builds a NeonStreetSet at the road nearest -922/610, not a
        // map building): three shops of 13 m, 4.2 to 7.5 m behind the kerb, at 14/33/52 m along the road, the middle one
        // on the left (Baum-B: a jacaranda crown stood in the "RADIO NORD" fascia).
        var foot = NeonExactRoadLayout.Shared.Nearest(new Vector2(-922f, 610f));
        if (foot.Line != null)
        {
            var along = foot.TangentXZ.normalized; var right = new Vector2(along.y, -along.x);
            var origin = new Vector2(foot.Position3D.x, foot.Position3D.z); float kerb = foot.Line.Width * .5f;
            for (int i = 0; i < 3; i++)
            {
                float side = i == 1 ? -1f : 1f;
                var f = new Footprint { centre = origin + right * (side * (kerb + 5.55f)) + along * (14f + i * 19f), right = right, front = along, half = new Vector2(1.95f, 6.6f) };
                var key = new Vector2Int(Mathf.FloorToInt(f.centre.x / 32f), Mathf.FloorToInt(f.centre.y / 32f));
                for (int z = key.y - 1; z <= key.y + 1; z++) for (int x = key.x - 1; x <= key.x + 1; x++)
                {
                    var near = new Vector2Int(x, z);
                    if (!footprints.TryGetValue(near, out var list)) footprints[near] = list = new List<Footprint>(4);
                    list.Add(f);
                }
                count++;
            }
        }
        Debug.Log("ROADSIDE DRESSING: crown check over " + count + " building footprints in " + footprints.Count + " cells");
    }
    // True when no building footprint comes within radius metres of p.
    static bool CrownClear(Vector2 p, float radius)
    {
        var low = new Vector2Int(Mathf.FloorToInt((p.x - radius) / 32f), Mathf.FloorToInt((p.y - radius) / 32f));
        var high = new Vector2Int(Mathf.FloorToInt((p.x + radius) / 32f), Mathf.FloorToInt((p.y + radius) / 32f));
        for (int z = low.y; z <= high.y; z++) for (int x = low.x; x <= high.x; x++)
        {
            if (!footprints.TryGetValue(new Vector2Int(x, z), out var list)) continue;
            foreach (var f in list)
            {
                var d = p - f.centre;
                float a = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(d, f.right)) - f.half.x), b = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(d, f.front)) - f.half.y);
                if (a * a + b * b < radius * radius) return false;
            }
        }
        return true;
    }
    // The game's own tree materials (bark, branches, leaves of the street tree), copied by NeonGrafikJacaranda.
    internal static bool TreeTemplates(out Material bark, out Material branches, out Material leaves)
    {
        bark = branches = leaves = null;
        return installed && FindTemplates(out bark, out branches, out leaves);
    }
    static bool FindTemplates(out Material bark, out Material branches, out Material leaves)
    {
        bark = branches = leaves = null;
        if (tree < 0) return false;
        foreach (var part in models[tree].levels[0].parts)
        {
            var m = part.material; if (m == null) continue;
            if (m.HasProperty("_Wind") && m.GetFloat("_Wind") > 0f) leaves = m;
            else if (m.name.IndexOf("Bark", StringComparison.OrdinalIgnoreCase) >= 0) bark = m;
            else branches = m;
        }
        return bark != null && branches != null && leaves != null;
    }
    // The wide-crowned trees show the jacaranda (in leaf, in bloom) while it is active (Grafik-Paket 2),
    // otherwise the street tree.
    static void SyncWideTree()
    {
        if (wideTree < 0) return;
        bool want = NeonGrafikJacaranda.Active;
        if (want && jacarandaLevels == null)
        {
            jacarandaLevels = JacarandaLevels(NeonGrafikJacaranda.LevelMaterials);
            bloomLevels = NeonGrafikJacaranda.BloomMaterials != null ? JacarandaLevels(NeonGrafikJacaranda.BloomMaterials) : jacarandaLevels;
            var text = new System.Text.StringBuilder("ROADSIDE DRESSING: wide trees use the jacaranda, triangles");
            foreach (var level in jacarandaLevels) text.Append(' ').Append(level.triangles).Append(" to ").Append(level.range.ToString("0")).Append(" m");
            text.Append(bloomLevels != jacarandaLevels ? ", bloom share " : ", no bloom texture, share ").Append(WideBloomShare.ToString("0.00"));
            Debug.Log(text.ToString());
        }
        if (want == wideJacaranda) return;
        models[wideTree].levels = want ? jacarandaLevels : models[tree].levels;
        if (bloomTree >= 0) models[bloomTree].levels = want ? bloomLevels : models[tree].levels;
        wideJacaranda = want;
    }
    static Level[] JacarandaLevels(Material[][] materials)
    {
        var meshes = NeonGrafikJacaranda.LevelMeshes;
        var levels = new Level[meshes.Length];
        for (int l = 0; l < meshes.Length; l++)
        {
            var parts = new List<(Batch, Matrix4x4)>();
            for (int p = 0; p < meshes[l].Length; p++)
                if (meshes[l][p] != null && materials[l][p] != null)
                    parts.Add((Part(meshes[l][p], 0, materials[l][p], l < NeonGrafikJacaranda.ShadowLevels), Matrix4x4.identity));
            levels[l] = Simple(l == meshes.Length - 1 ? DrawRange : NeonGrafikJacaranda.Ranges[l], parts.ToArray());
            levels[l].triangles = 0; foreach (var part in levels[l].parts) levels[l].triangles += part.triangles;
        }
        return levels;
    }

    static void Generate(Vector3 focus)
    {
        watch.Restart();
        var centre = Key(new Vector2(focus.x, focus.z));
        for (int guard = 0; guard < 4; guard++)
        {
            if (building == null)
            {
                bool found = false; float now = Time.unscaledTime;
                foreach (var offset in order)
                {
                    var key = centre + offset;
                    if (cells.ContainsKey(key) || postponed.TryGetValue(key, out float until) && now < until) continue;
                    if (!segments.ContainsKey(key)) { cells.Add(key, new Cell()); continue; }
                    var middle = new Vector2((key.x + .5f) * CellSize, (key.y + .5f) * CellSize);
                    // Ground heights come from the loaded terrain collider.
                    if (!NeonMapGrassSurface.TryOwner(middle, out _)) { postponed[key] = now + 1.5f; continue; }
                    buildingKey = key; building = Build(key, new Cell()); found = true; break;
                }
                if (!found) break;
            }
            // The cells around the car fill quickly (arrival, fast travel); the ring far
            // ahead is prepared in thin slices while driving.
            double budget = (buildingKey - centre).sqrMagnitude <= 2 ? 3.0 : .7;
            bool more = true;
            while (more && watch.Elapsed.TotalMilliseconds < budget) more = building.MoveNext();
            if (more) break;
            building = null;
        }
        // Forget cells far behind the player.
        if (cells.Count > 420)
        {
            var remove = new List<Vector2Int>();
            foreach (var pair in cells) if ((pair.Key - centre).sqrMagnitude > 7 * 7) remove.Add(pair.Key);
            foreach (var key in remove)
            {
                var old = cells[key]; PlacedItems -= old.items.Count; if (lampSets.TryGetValue(key, out var gone)) { GapLamps -= gone.bulbs.Count; lampSets.Remove(key); }
                if (old.carRoot != null) UnityEngine.Object.Destroy(old.carRoot);
                cells.Remove(key);
            }
        }
    }

    sealed class Run { public int type; public bool urban, outer, lineSide; public uint seed; }
    static readonly Dictionary<Run, Profile> runProfiles = new Dictionary<Run, Profile>();
    static readonly Dictionary<Batch, Material> nightMaterials = new Dictionary<Batch, Material>();
    sealed class LampSet { public readonly List<Vector3> bulbs = new List<Vector3>(4), feet = new List<Vector3>(4); }
    static readonly Dictionary<Vector2Int, LampSet> lampSets = new Dictionary<Vector2Int, LampSet>();
    static readonly Dictionary<long, Run> runs = new Dictionary<long, Run>();

    static Vector2 TangentAt(NeonExactRoadLayout.Line line, double station)
    {
        int low = 0, high = line.PointCount - 1;
        while (high - low > 1) { int mid = (low + high) / 2; if (line.StationAtPoint(mid) <= station) low = mid; else high = mid; }
        var d = line.PointsXZ[Mathf.Min(low + 1, line.PointCount - 1)] - line.PointsXZ[low];
        return d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.right;
    }

    static Run Describe(NeonExactRoadLayout.Segment s, uint lineHash, int index, int side, Vector2 point)
    {
        long id = ((long)lineHash << 24) ^ ((long)(index & 0xFFFFF) << 2) ^ (side > 0 ? 1L : 0L);
        if (runs.TryGetValue(id, out var run)) return run;
        var line = s.Line; double start = index * (double)RunLength, end = Math.Min(line.LengthMetres, start + RunLength);
        var a = TangentAt(line, start + .5); var b = TangentAt(line, Math.Max(start + .5, end - .5));
        float bend = Mathf.Atan2(a.x * b.y - a.y * b.x, Vector2.Dot(a, b)) * Mathf.Rad2Deg;
        uint seed = Hash(lineHash, (uint)index, (uint)(side + 2));
        run = new Run { seed = seed, urban = roads.IsUrban(point), lineSide = (lineHash % 3u == 0u) == (side > 0) };
        // The outside of a bend carries the guardrail (left bend -> right side).
        run.outer = Mathf.Abs(bend) >= 9f && (bend > 0f) == (side < 0);
        bool arterial = s.Line.Class == NeonMasterPlan.RoadClass.Main || s.Line.Class == NeonMasterPlan.RoadClass.Minor;
        var profile = ProfileAt(point, run.urban || arterial); runProfiles[run] = profile;
        int pick = (int)(seed % 10u);
        // 0 hedge row, 1 shrub groups (+ service box), 2 bollards, 3 parked car, 4 guardrail, 5 open,
        // 6 tree avenue with benches, 7 furniture (planters, bench and bin), 8 container yard, 9 parked row,
        // 10 fenced lot, 11 pocket park in an empty lot, 12 clipped hedge line
        if (run.outer) run.type = profile == Profile.City || profile == Profile.Homes ? (pick <= 5 ? 6 : 12) : 4;
        else if (!DistrictProfiles) run.type = run.urban ? (pick <= 4 ? 0 : pick <= 7 ? 1 : pick == 8 ? 2 : (seed >> 20 & 1u) == 0u ? 3 : 1) : (pick <= 2 ? 1 : pick <= 4 ? 4 : pick == 5 ? 0 : 5);
        else switch (profile)
        {
            case Profile.City: run.type = pick <= 1 ? 6 : pick == 2 ? 12 : pick <= 4 ? 11 : pick == 5 ? 9 : pick == 6 ? 7 : pick == 7 ? 6 : pick == 8 ? 11 : 2; break;
            case Profile.Homes: run.type = pick <= 1 ? 12 : pick == 2 ? 6 : pick <= 4 ? 11 : pick == 5 ? 9 : pick == 6 ? 3 : pick == 7 ? 0 : pick == 8 ? 6 : 12; break;
            case Profile.Industry: run.type = pick <= 2 ? 8 : pick == 3 ? 10 : pick == 4 ? 9 : pick == 5 ? 8 : pick == 6 ? 10 : pick == 7 ? 0 : pick == 8 ? 1 : 4; break;
            default: run.type = pick <= 2 ? 1 : pick <= 4 ? 4 : pick == 5 ? 0 : 5; break;
        }
        runs[id] = run; return run;
    }

    static readonly Dictionary<string, Profile> profiles = new Dictionary<string, Profile>();
    internal static Profile ProfileAt(Vector2 point, bool urban)
    {
        string name = plan != null ? plan.AreaName(point) : "";
        if (!profiles.TryGetValue(name, out var profile))
        {
            profile = name.Contains("Gewerbe") || name.Contains("Industrie") || name.Contains("Logistik") || name.Contains("Hafen") ? Profile.Industry :
                name.Contains("Innenstadt") || name.StartsWith("Neon-", StringComparison.Ordinal) || name.Contains("Westend") ? Profile.City :
                name.Contains("Südstadt") || name.Contains("Sonnenhöhe") || name.Contains("Seelandschaft") ? Profile.Homes : Profile.Outskirts;
            profiles[name] = profile;
        }
        return profile;
    }
    static bool Free(Vector2 p, float radius)
    {
        foreach (var e in eventPoints) if ((p - e).sqrMagnitude < EventClear * EventClear) return false;
        if (!mask.Clear(p, radius) || NeonDestinations.Reserves(p.x, p.y, radius + 1f) || NeonMasterPlanRoundabouts.Reserves(p.x, p.y, radius + 1f)) return false;
        if (OnAuthoredGround(p, radius)) return false;
        var low = new Vector2Int(Mathf.FloorToInt((p.x - radius - 1.6f) / 32f), Mathf.FloorToInt((p.y - radius - 1.6f) / 32f));
        var high = new Vector2Int(Mathf.FloorToInt((p.x + radius + 1.6f) / 32f), Mathf.FloorToInt((p.y + radius + 1.6f) / 32f));
        for (int z = low.y; z <= high.y; z++) for (int x = low.x; x <= high.x; x++)
            if (planted.TryGetValue(new Vector2Int(x, z), out var list))
                foreach (var q in list) if ((q - p).sqrMagnitude < (radius + 1.4f) * (radius + 1.4f)) return false;
        foreach (var lamp in lamps) { var f = new Vector2(lamp.Foot.x, lamp.Foot.z); if ((f - p).sqrMagnitude < (radius + .7f) * (radius + .7f)) return false; }
        return true;
    }
    static bool Ground(Vector2 p, float flat, out Vector3 point)
    {
        point = default;
        float guess = OpenWorldLandscape.GroundHeight(p.x, p.y);
        if (!Physics.Raycast(new Vector3(p.x, guess + 7f, p.y), Vector3.down, out var hit, 16f, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (!NeonMapGrassSurface.IsGroundHit(hit, out byte cover) || cover == (byte)NeonExactMapTerrain.Cover.Water || hit.normal.y < flat) return false;
        point = hit.point; return true;
    }

    static IEnumerator Build(Vector2Int key, Cell cell)
    {
        var area = new Rect(key.x * CellSize, key.y * CellSize, CellSize, CellSize);
        lamps.Clear(); if (NeonMapStreetFurniturePlan.Ready) NeonMapStreetFurniturePlan.Query(area.center, CellSize, lamps);
        if (runs.Count > 20000) { runs.Clear(); runProfiles.Clear(); }
        int missed = 0, tried = 0;
        foreach (var s in segments[key])
        {
            uint lineHash = Hash(s.Line.Id); var along = s.B - s.A; float length = along.magnitude;
            if (length < .05f) continue;
            along /= length; var left = new Vector2(-along.y, along.x); double span = s.StationEnd - s.StationStart;
            if (span < .05) continue;
            // Dark stretches of main and minor roads in town get a lamp of the game's own model.
            if (gapLamp >= 0 && DistrictProfiles && (s.Line.Class == NeonMasterPlan.RoadClass.Main || s.Line.Class == NeonMasterPlan.RoadClass.Minor))
                for (long n = (long)Math.Ceiling(s.StationStart / GapSpacing); n * (double)GapSpacing < s.StationEnd; n++)
                {
                    double station = n * (double)GapSpacing; var on = s.A + along * (float)((station - s.StationStart) / span * length);
                    int side = (n & 1) == 0 ? -1 : 1; var across = left * side;
                    var foot2 = on + across * (s.HalfCorridorWidth + .65f);
                    if (!area.Contains(foot2)) continue;
                    var profile = ProfileAt(foot2, true);
                    if (profile == Profile.Outskirts) continue;
                    bool lit = false;
                    foreach (var lamp in lamps) { var f = new Vector2(lamp.Foot.x, lamp.Foot.z); if ((f - on).sqrMagnitude < GapReach * GapReach) { lit = true; break; } }
                    if (lit || !Free(foot2, .4f) || !Ground(foot2, .9f, out var lampGround)) continue;
                    float lampScale = s.Line.Class == NeonMasterPlan.RoadClass.Main ? 1.45f : 1.3f;
                    var facing = Quaternion.LookRotation(new Vector3(-across.x, 0f, -across.y));
                    var lampItem = new Item { model = gapLamp, matrix = Matrix4x4.TRS(lampGround, facing, Vector3.one * lampScale) };
                    lampItem.centre = lampGround + Vector3.up * 3f; cell.items.Add(lampItem);
                    var lampBounds = new Bounds(lampItem.centre, new Vector3(4f, 9f, 4f));
                    if (cell.hasBounds) cell.bounds.Encapsulate(lampBounds); else { cell.bounds = lampBounds; cell.hasBounds = true; }
                    cell.solids.Add(new SolidBox { centre = lampGround + Vector3.up * 2f, size = new Vector3(.25f, 4f, .25f), rotation = facing });
                    if (!lampSets.TryGetValue(key, out var set)) lampSets[key] = set = new LampSet();
                    set.feet.Add(lampGround + new Vector3(-across.x, 0f, -across.y) * 2.2f);
                    set.bulbs.Add(lampItem.matrix.MultiplyPoint3x4(lampBank.bulbInRoot + Vector3.up * -lampBank.rootBounds.min.y));
                    GapLamps++;
                }
            for (int side = -1; side <= 1; side += 2)
            {
                for (long slot = (long)Math.Ceiling(s.StationStart / Step); slot * (double)Step < s.StationEnd; slot++)
                {
                    double station = slot * (double)Step; var on = s.A + along * (float)((station - s.StationStart) / span * length);
                    var across = left * side; var edge = on + across * s.HalfCorridorWidth;
                    if (!area.Contains(edge + across * 1.2f)) continue;
                    int index = (int)Math.Floor(station / RunLength); float u = (float)(station - index * (double)RunLength);
                    var run = Describe(s, lineHash, index, side, edge + across * 2f);
                    uint h = Hash(run.seed, (uint)slot, 7u);
                    float yaw = Mathf.Atan2(along.x, along.y) * Mathf.Rad2Deg;
                    int wanted = -1; float offset = 0f, radius = .3f, flat = .86f, turn = yaw + (side > 0 ? 180f : 0f), scale = 1f; Vector3 solid = Vector3.zero;
                    int iu = Mathf.RoundToInt(u);
                    switch (run.type)
                    {
                        case 4: if (iu % 4 == 2 && iu >= 6 && iu <= 54) { wanted = rail; offset = 1.05f; radius = .28f; flat = .9f; solid = new Vector3(4f, .75f, .16f); } break;
                        case 0: if (shrub >= 0 && iu >= 6 && iu <= 6 + 12 + (int)(run.seed >> 8 & 31u)) { wanted = shrub; offset = 1.25f + Unit(h) * .25f; radius = .45f; flat = .72f; turn = Unit(h >> 3) * 360f; scale = .85f + Unit(h >> 6) * .35f; } break;
                        case 1:
                            int phase = (iu + (int)(run.seed >> 5 & 7u) * 2) % 16;
                            if (iu == 8 && box >= 0 && (run.seed >> 12 & 1u) == 0u && run.urban) { wanted = box; offset = .95f; radius = .5f; flat = .9f; solid = new Vector3(.9f, 1.25f, .5f); }
                            else if (phase <= 6) { wanted = (h >> 9 & 3u) == 0u && sapling >= 0 && !run.urban ? sapling : shrub; offset = 1.3f + Unit(h) * (run.urban ? 3.4f : 1.9f); radius = .5f; flat = .72f; turn = Unit(h >> 3) * 360f; scale = .8f + Unit(h >> 6) * .55f; }
                            break;
                        case 2: if (iu % 4 == 0 && iu >= 12 && iu <= 40) { wanted = steelBollard >= 0 && run.urban ? steelBollard : bollard; offset = .45f; radius = .2f; flat = .9f; solid = new Vector3(.2f, .92f, .2f); } break;
                        case 8:
                            // Container yard behind a chain-link fence: rows of containers, pallet stacks, a light mast.
                            Linear(cell, fence, slot, edge, across, along, 2.4f, yaw, .9f, true);
                            if (iu % 8 == 4 && iu <= 52)
                                foreach (float depth in new[] { 7.2f, 13.8f, 20.4f })
                                    if (Unit(Hash(h, (uint)(depth * 10f), 3u)) < .72f) Container(cell, edge + across * depth + along * ((Unit(Hash(h, (uint)depth, 5u)) - .5f) * 1.5f), yaw, Hash(h, (uint)depth, 9u));
                            if (iu % 8 == 0 && iu >= 8 && iu <= 48) Pallets(cell, edge + across * 4.4f, yaw, h);
                            if (iu == 30) { wanted = pole; offset = 3.4f; radius = .35f; flat = .8f; turn = yaw; solid = new Vector3(.3f, 8.6f, .3f); }
                            break;
                        case 10:
                            // Fenced lot with a few containers and pallets further back.
                            Linear(cell, fence, slot, edge, across, along, 2.4f, yaw, .9f, true);
                            if (iu % 12 == 6 && Unit(h >> 5) < .55f) Container(cell, edge + across * (9f + Unit(h >> 9) * 6f), yaw, h);
                            if (iu % 12 == 0 && iu >= 12 && Unit(h >> 7) < .6f) Pallets(cell, edge + across * 5f, yaw, h >> 2);
                            break;
                        case 11:
                            // Pocket park in an empty lot: clipped hedge along the road, trees deeper in, a bench.
                            Linear(cell, clippedHedge, slot, edge, across, along, 2.0f, yaw, .8f, true);
                            // Grafik-Paket 2 Teil B: a share of the columns carries two wide crowns instead of up to five small trees.
                            if (tree >= 0 && iu % 8 == 4 && wideTree >= 0 && Unit(Hash(h, 7u, 13u)) < WideParkShare)
                                foreach (float depth in new[] { 9f, 21f })
                                {
                                    uint t = Hash(h, (uint)depth, 17u);
                                    var trunk = edge + across * (depth + (Unit(t >> 4) - .5f) * 2f) + along * ((Unit(t >> 9) - .5f) * 2f);
                                    int kind = Unit(t >> 21) < WideBloomShare && bloomTree >= 0 ? bloomTree : wideTree;
                                    if (Unit(t) < .8f && CrownClear(trunk, WideCrownRoom)) Place(cell, kind, trunk, 2.4f, .8f,
                                        Quaternion.Euler(0f, Unit(t >> 13) * 360f, 0f), Vector3.one * (.85f + Unit(t >> 17) * .15f), WideTrunk);
                                }
                            else if (tree >= 0 && iu % 8 == 4)
                                foreach (float depth in new[] { 7f, 13f, 19f, 25f, 31f })
                                {
                                    uint t = Hash(h, (uint)depth, 11u);
                                    // Grafik 04.12.2026: a pocket park mixes the species (one per tree).
                                    var trunk = edge + across * (depth + (Unit(t >> 4) - .5f) * 3f) + along * ((Unit(t >> 9) - .5f) * 3f);
                                    if (Unit(t) < .66f) Place(cell, StreetTree(t >> 2, trunk), trunk, .9f, .8f,
                                        Quaternion.Euler(0f, Unit(t >> 13) * 360f, 0f), Vector3.one * (.85f + Unit(t >> 17) * .35f), new Vector3(.45f, 3f, .45f));
                                }
                            if (iu == 30 && seating >= 0) { wanted = seating; offset = 4.2f; radius = 1.2f; flat = .9f; turn = yaw + (side > 0 ? 0f : 180f); }
                            break;
                        case 12:
                            // Clipped hedge along the front, a tree at each end.
                            if (iu >= 4 && iu <= 54) Linear(cell, clippedHedge, slot, edge, across, along, 1.7f, yaw, .8f, true);
                            if (tree >= 0 && (iu == 2 || iu == 58)) { wanted = TreeFor(run.seed, lineHash, WideHedgeShare, edge + across * 3.2f); offset = 3.2f; radius = .7f; flat = .8f; turn = Unit(h >> 3) * 360f; scale = Wide(wanted) ? .85f + Unit(h >> 6) * .15f : .9f + Unit(h >> 6) * .25f; solid = Wide(wanted) ? WideTrunk : SmallTrunk; }
                            break;
                        case 6:
                            // Avenue: a tree every 12 m, a bench and a bin between two of them.
                            if (tree >= 0 && iu % 12 == 6) { wanted = TreeFor(run.seed, lineHash, WideAvenueShare, edge + across * 2.1f); offset = 2.1f; radius = .7f; flat = .8f; turn = Unit(h >> 3) * 360f; scale = Wide(wanted) ? .85f + Unit(h >> 6) * .15f : .9f + Unit(h >> 6) * .25f; solid = Wide(wanted) ? WideTrunk : SmallTrunk; }
                            else if ((seating >= 0 || bench >= 0) && iu == 24) { wanted = seating >= 0 ? seating : bench; offset = 1.4f; radius = 1.1f; flat = .9f; turn = yaw + (side > 0 ? 0f : 180f); }
                            else if (bin >= 0 && iu == 28) { wanted = bin; offset = .9f; radius = .35f; flat = .9f; }
                            break;
                        case 7:
                            if (planter >= 0 && iu % 10 == 4 && iu <= 54) { wanted = planter; offset = 1.0f; radius = .7f; flat = .9f; turn = yaw; }
                            else if ((seating >= 0 || bench >= 0) && iu == 31) { wanted = seating >= 0 ? seating : bench; offset = 1.4f; radius = 1.1f; flat = .9f; turn = yaw + (side > 0 ? 0f : 180f); }
                            else if (bin >= 0 && iu == 36) { wanted = bin; offset = .9f; radius = .35f; flat = .9f; }
                            break;
                        case 9:
                            if ((iu == 14 || iu == 26 || iu == 38) && cars.Count > 0)
                            {
                                int which = (int)((run.seed >> 9) + (uint)iu) % cars.Count; var foot = carFootprints[which];
                                wanted = ParkedCar; scale = which; offset = foot.x * .5f + .55f; radius = foot.x * .5f + .2f; flat = .965f; turn = yaw + ((run.seed >> 14 & 1u) == 0u ? 0f : 180f);
                                solid = new Vector3(foot.x, 1.35f, foot.y);
                            }
                            else if (tree >= 0 && (iu == 4 || iu == 52)) { wanted = StreetTree(lineHash, edge + across * 2.1f); offset = 2.1f; radius = .7f; flat = .8f; turn = Unit(h >> 3) * 360f; scale = .9f + Unit(h >> 6) * .25f; solid = new Vector3(.45f, 3f, .45f); }
                            break;
                        case 3:
                            if (iu == 30 && cars.Count > 0)
                            {
                                int which = (int)(run.seed >> 9) % cars.Count; var foot = carFootprints[which];
                                wanted = ParkedCar; scale = which; offset = foot.x * .5f + .55f; radius = foot.x * .5f + .2f; flat = .965f; turn = yaw + ((run.seed >> 14 & 1u) == 0u ? 0f : 180f);
                                solid = new Vector3(foot.x, 1.35f, foot.y);
                            }
                            else if (shrub >= 0 && (iu <= 12 || iu >= 48) && iu % 4 == 0) { wanted = shrub; offset = 1.4f; radius = .45f; flat = .72f; turn = Unit(h >> 3) * 360f; scale = .9f + Unit(h >> 6) * .3f; }
                            break;
                    }
                    // Outside town every road carries delineator posts, one side also a pole line.
                    // Industry: tall light masts along the fences (the pole model, more often).
                    if (wanted < 0 && run.type == 10 && DistrictProfiles && slot % 18 == 9 && run.lineSide) { wanted = pole; offset = 2.8f; radius = .35f; flat = .8f; turn = yaw; solid = new Vector3(.3f, 8.6f, .3f); }
                    if (wanted < 0 && !run.urban)
                    {
                        if (slot % 24 == 0 && run.lineSide && s.Line.Class != NeonMasterPlan.RoadClass.Service) { wanted = pole; offset = 2.6f; radius = .35f; flat = .8f; turn = yaw; solid = new Vector3(.3f, 8.6f, .3f); }
                        else if (slot % 12 == 6 && run.type != 4) { wanted = marker; offset = .55f; radius = .15f; flat = .8f; }
                    }
                    if (wanted < 0) continue;
                    tried++;
                    var spot = edge + across * offset;
                    if (!Free(spot, radius)) continue;
                    if (wanted == rail && (!Free(spot + along * 1.9f, radius) || !Free(spot - along * 1.9f, radius))) continue;
                    if (solid.z > 3f && wanted != rail && (!Free(spot + along * (solid.z * .5f - radius), radius) || !Free(spot - along * (solid.z * .5f - radius), radius))) continue;
                    if (!Ground(spot, flat, out var ground)) { missed++; continue; }
                    var rotation = Quaternion.Euler(0f, turn, 0f);
                    if (wanted == rail)
                    {
                        // Follow the grade over the four metres of a beam.
                        if (!Ground(spot + along * 2f, flat, out var ahead) || !Ground(spot - along * 2f, flat, out var behind) || Mathf.Abs(ahead.y - behind.y) > 1f) { missed++; continue; }
                        // Beam face (-Z) toward the road, posts behind it, length along the grade.
                        var direction = (ahead - behind).normalized; ground = (ahead + behind) * .5f;
                        var outward = new Vector3(across.x, 0f, across.y);
                        var forward = (outward - direction * Vector3.Dot(outward, direction)).normalized;
                        var upright = Vector3.Cross(forward, direction); if (upright.y < 0f) upright = -upright;
                        rotation = Quaternion.LookRotation(forward, upright);
                    }
                    if (wanted == ParkedCar)
                    {
                        (cell.parked ?? (cell.parked = new List<Parked>(2))).Add(new Parked { which = (int)scale, ground = ground, rotation = rotation });
                        var body = new Bounds(ground + Vector3.up, Vector3.one * 6f);
                        if (cell.hasBounds) cell.bounds.Encapsulate(body); else { cell.bounds = body; cell.hasBounds = true; }
                    }
                    else Put(cell, wanted, ground, rotation, scale);
                    if (run.type == 0 && wanted == shrub)
                    {
                        var twin = spot + along * 1f + across * ((Unit(h >> 11) - .5f) * .3f);
                        if (Free(twin, radius) && Ground(twin, flat, out var second))
                            Put(cell, wanted, second, Quaternion.Euler(0f, Unit(h >> 14) * 360f, 0f), .85f + Unit(h >> 17) * .35f);
                    }
                    if (solid.sqrMagnitude > 0f) cell.solids.Add(new SolidBox { centre = ground + rotation * new Vector3(0f, solid.y * .5f, 0f), size = solid, rotation = rotation });
                    if ((tried & 15) == 0) yield return null;
                }
                yield return null;
            }
        }
        // Terrain that had not finished loading: try this cell again shortly.
        if (missed > 0 && cell.items.Count == 0 && !NeonMapGrassSurface.TryOwner(area.center, out _)) { postponed[key] = Time.unscaledTime + 2f; yield break; }
        if (cell.parked != null)
        {
            cell.carRoot = new GameObject("Roadside parked cars");
            foreach (var car in cell.parked) cars[car.which].Place(cell.carRoot.transform, car.ground, car.rotation, carContact);
            // Only the detailed level of a car close by casts a real shadow; the far level
            // keeps its contact shadow.
            foreach (var renderer in cell.carRoot.GetComponentsInChildren<MeshRenderer>(true))
                if (renderer.name == "Fernmodell") renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        cells[key] = cell; PlacedItems += cell.items.Count;
    }

    internal static string Audit()
    {
        int items = 0, corridor = 0, events = 0;
        foreach (var pair in cells)
        {
            segments.TryGetValue(pair.Key, out var near);
            foreach (var item in pair.Value.items)
            {
                items++; Vector3 at = item.matrix.GetColumn(3); var p = new Vector2(at.x, at.z);
                if (near != null) foreach (var s in near) { var d = s.B - s.A; float t = Mathf.Clamp01(Vector2.Dot(p - s.A, d) / Mathf.Max(d.sqrMagnitude, 1e-9f)); if ((p - s.A - d * t).magnitude < s.HalfCorridorWidth - .05f) { corridor++; break; } }
                foreach (var e in eventPoints) if ((p - e).sqrMagnitude < EventClear * EventClear) { events++; break; }
            }
        }
        return "items=" + items + " inRoadCorridor=" + corridor + " onSprintLines=" + events + " gapLamps=" + GapLamps;
    }
    static void Put(Cell cell, int model, Vector3 ground, Quaternion rotation, float scale)
    {
        var item = new Item { model = model, matrix = Matrix4x4.TRS(ground - Vector3.up * .03f, rotation, Vector3.one * scale) };
        float r = models[model].radius * scale; item.centre = ground + Vector3.up * (r * .6f);
        cell.items.Add(item);
        var bounds = new Bounds(item.centre, Vector3.one * (r * 2f + 1f));
        if (cell.hasBounds) cell.bounds.Encapsulate(bounds); else { cell.bounds = bounds; cell.hasBounds = true; }
    }
    // Acceptance photos: the nearest placed prop of a kind (0 guardrail, 1 parked car, 2 pole, 3 delineator, 4 bollard).
    internal static bool Nearest(int kind, Vector3 from, out Vector3 position, out Vector3 forward)
    {
        position = forward = default; float best = float.PositiveInfinity;
        foreach (var cell in cells.Values)
        {
            if (kind == 1 && cell.parked != null)
                foreach (var car in cell.parked) { float gap = (car.ground - from).sqrMagnitude; if (gap < best) { best = gap; position = car.ground; forward = car.rotation * Vector3.forward; } }
            if (kind == 1) continue;
            foreach (var item in cell.items)
            {
                bool match = kind == 0 ? item.model == rail : kind == 2 ? item.model == pole : kind == 3 ? item.model == marker : item.model == bollard;
                if (!match) continue;
                Vector3 p = item.matrix.GetColumn(3); float d = (p - from).sqrMagnitude;
                if (d < best) { best = d; position = p; forward = item.matrix.GetColumn(2); }
            }
        }
        return best < float.PositiveInfinity;
    }
    internal static string Census()
    {
        var counts = new int[models.Count]; int parkedCars = 0;
        foreach (var cell in cells.Values) { foreach (var item in cell.items) counts[item.model]++; if (cell.parked != null) parkedCars += cell.parked.Count; }
        return "rail=" + counts[rail] + " marker=" + counts[marker] + " bollard=" + counts[bollard] + " pole=" + counts[pole] + (box >= 0 ? " box=" + counts[box] : "") +
            (shrub >= 0 ? " shrub=" + counts[shrub] : "") + (sapling >= 0 ? " sapling=" + counts[sapling] : "") + " parkedCars=" + parkedCars + " (" + cars.Count + " models)";
    }

    // ---------- physics ----------
    static void PlaceSolids(Vector3 focus)
    {
        if (pool == null || poolRoot == null) return;
        nearSolids.Clear();
        var centre = Key(new Vector2(focus.x, focus.z));
        for (int z = -1; z <= 1; z++) for (int x = -1; x <= 1; x++)
            if (cells.TryGetValue(centre + new Vector2Int(x, z), out var cell))
                foreach (var solid in cell.solids) if ((solid.centre - focus).sqrMagnitude < 34f * 34f) nearSolids.Add(solid);
        if (nearSolids.Count > pool.Length) nearSolids.Sort((a, b) => (a.centre - focus).sqrMagnitude.CompareTo((b.centre - focus).sqrMagnitude));
        for (int i = 0; i < pool.Length; i++)
        {
            var body = pool[i];
            if (i >= nearSolids.Count) { if (body.gameObject.activeSelf) body.gameObject.SetActive(false); continue; }
            var solid = nearSolids[i]; var t = body.transform;
            if (!body.gameObject.activeSelf || (t.position - solid.centre).sqrMagnitude > 1e-4f || body.size != solid.size)
            {
                t.SetPositionAndRotation(solid.centre, solid.rotation); body.size = solid.size;
                if (!body.gameObject.activeSelf) body.gameObject.SetActive(true);
            }
        }
    }

    // ---------- drawing ----------
    static void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (!installed || !Enabled || camera == null || camera.cameraType != CameraType.Game || !camera.CompareTag("MainCamera") || NeonWorldLoading.SuppressCameraRendering(camera)) return;
        VisibleInstances = DrawCalls = VisibleWideTrees = 0; SubmittedTriangles = 0;
        SyncWideTree();
        Vector3 eye = camera.transform.position; GeometryUtility.CalculateFrustumPlanes(camera, planes);
        var centre = Key(new Vector2(eye.x, eye.z)); float limit = DrawRange * DrawRange;
        foreach (var offset in order)
        {
            if (!cells.TryGetValue(centre + offset, out var cell) || !cell.hasBounds || !GeometryUtility.TestPlanesAABB(planes, cell.bounds)) continue;
            var items = cell.items;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i]; float d = (item.centre - eye).sqrMagnitude;
                if (d > limit) continue;
                var model = models[item.model]; var levels = model.levels; int level = -1;
                int first = item.model == gapLamp && NeonCityLighting.NightActive && d > NightLampDetail * NightLampDetail ? 1 : 0;
                for (int l = first; l < levels.Length; l++) if (d <= levels[l].range * levels[l].range) { level = l; break; }
                if (level < 0) continue;
                bool outside = false;
                for (int p = 0; p < 6; p++) if (planes[p].GetDistanceToPoint(item.centre) < -model.radius - .6f) { outside = true; break; }
                if (outside) continue;
                var chosen = levels[level];
                while (SubmittedTriangles + chosen.triangles > TriangleBudget && level + 1 < levels.Length) chosen = levels[++level];
                if (SubmittedTriangles + chosen.triangles > TriangleBudget) continue;
                for (int p = 0; p < chosen.parts.Length; p++) chosen.parts[p].poses.Add(item.matrix * chosen.local[p]);
                SubmittedTriangles += chosen.triangles; VisibleInstances++; if (Wide(item.model)) VisibleWideTrees++;
            }
        }
        bool shadows = CastShadows && !NeonCityLighting.NightActive, lampsLit = NeonCityLighting.NightActive;
        foreach (var batch in batches)
        {
            var poses = batch.poses; int total = poses.Count;
            var material = lampsLit && nightMaterials.TryGetValue(batch, out var lit) ? lit : batch.material;
            for (int from = 0; from < total; from += buffer.Length)
            {
                int count = Mathf.Min(buffer.Length, total - from); poses.CopyTo(from, buffer, 0, count);
                Graphics.DrawMeshInstanced(batch.mesh, batch.submesh, material, buffer, count, null,
                    shadows && batch.shadow ? ShadowCastingMode.On : ShadowCastingMode.Off, true, 0, camera, LightProbeUsage.Off);
                DrawCalls++;
            }
            poses.Clear();
        }
        Pools(camera, eye, centre);
    }

    // Evening and night: a soft warm pool on the ground under each extra lamp and a small
    // glow on its head (additive, shadowless; the lamp glare material, no new program).
    static void Pools(Camera camera, Vector3 eye, Vector2Int centre)
    {
        if (!NeonCityLighting.NightActive || GapLamps == 0) return;
        var material = NeonLampGlare.SharedSoftMaterial; if (material == null) return;
        float level = NeonCityLighting.EveningActive ? GapPoolEvening : GapPoolNight;
        poolVertices.Clear(); poolColours.Clear(); poolUvs.Clear(); poolIndices.Clear();
        var right = camera.transform.right; var up = camera.transform.up; var warm = new Color(1f, .78f, .52f);
        int drawn = 0;
        foreach (var offset in order)
        {
            if (drawn >= GapPoolMaximum) break;
            if (!lampSets.TryGetValue(centre + offset, out var set)) continue;
            for (int i = 0; i < set.bulbs.Count && drawn < GapPoolMaximum; i++)
            {
                var bulb = set.bulbs[i]; var foot = set.feet[i];
                float distance = (bulb - eye).magnitude;
                if (distance > GapPoolRange || distance < 1f) continue;
                if (!GeometryUtility.TestPlanesAABB(planes, new Bounds((bulb + foot) * .5f, new Vector3(GapPoolSize * 2f, 9f, GapPoolSize * 2f)))) continue;
                drawn++;
                float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(GapPoolRange * .65f, GapPoolRange, distance));
                Quad(foot + Vector3.up * .04f, Vector3.right * GapPoolSize, Vector3.forward * GapPoolSize, warm * (level * 1.2f * fade), level * fade);
                var toEye = (eye - bulb) / distance; float size = 1.6f * Mathf.Pow(Mathf.Max(1f, distance / 14f), .55f);
                Quad(bulb + toEye * .3f, right * size, up * size, warm * (level * 1.4f * fade), level * fade);
            }
        }
        if (poolIndices.Count == 0) return;
        if (poolMesh == null) { poolMesh = new Mesh { name = "Roadside lamp pools", indexFormat = IndexFormat.UInt32 }; poolMesh.MarkDynamic(); }
        poolMesh.Clear(); poolMesh.SetVertices(poolVertices); poolMesh.SetColors(poolColours); poolMesh.SetUVs(0, poolUvs); poolMesh.SetTriangles(poolIndices, 0, false);
        poolMesh.bounds = new Bounds(eye, Vector3.one * 600f);
        var rp = new RenderParams(material)
        {
            camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
            lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off, worldBounds = poolMesh.bounds, layer = 0
        };
        Graphics.RenderMesh(rp, poolMesh, 0, Matrix4x4.identity);
    }
    static void Quad(Vector3 centre, Vector3 rx, Vector3 ry, Color colour, float alpha)
    {
        int b = poolVertices.Count; colour.a = Mathf.Clamp01(alpha);
        poolVertices.Add(centre - rx - ry); poolVertices.Add(centre - rx + ry); poolVertices.Add(centre + rx + ry); poolVertices.Add(centre + rx - ry);
        for (int i = 0; i < 4; i++) poolColours.Add(colour);
        poolUvs.Add(new Vector2(0, 0)); poolUvs.Add(new Vector2(0, 1)); poolUvs.Add(new Vector2(1, 1)); poolUvs.Add(new Vector2(1, 0));
        poolIndices.Add(b); poolIndices.Add(b + 1); poolIndices.Add(b + 2); poolIndices.Add(b); poolIndices.Add(b + 2); poolIndices.Add(b + 3);
    }
}
