using System.Collections.Generic;
using NeonDistrict.LivingCity;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class OpenWorldLandscape
{
    internal enum FrontageKind { Fuel, Housing, Workshops, Rest }

    internal readonly struct Frontage
    {
        public readonly string Name;
        public readonly float RoadX, Station, Side;
        public readonly FrontageKind Kind;
        public readonly int Layout;

        public Frontage(string name, float roadX, float station, int side, FrontageKind kind, int layout = 0)
        {
            Name = name;
            RoadX = roadX;
            Station = station;
            Side = side;
            Kind = kind;
            Layout = layout;
        }
    }

    // Each site faces a public grid road. Its owner is the chunk on the same
    // side of that road as the lot, including while a neighbour is unloading.
    private const int OriginalFrontageCount = 15;
    private static readonly bool LegacyRegionalLayout = System.Array.IndexOf(
        System.Environment.GetCommandLineArgs(), "-neon-regional-legacy") >= 0;
    internal static IReadOnlyList<Frontage> Frontages { get; } = SelectFrontages(new[]
    {
        new Frontage("Tankstelle Hafen-West", -3000, -3150, -1, FrontageKind.Fuel),
        new Frontage("Hofladen Küstenweg", -4000, -1770, 1, FrontageKind.Rest, 1),
        new Frontage("Wohnhof West", -2000, 1480, -1, FrontageKind.Housing, 1),
        new Frontage("Wohnhof Nord", -1000, 1740, 1, FrontageKind.Housing, 2),
        new Frontage("Wohnhof Süd", -1000, -1290, -1, FrontageKind.Housing),
        new Frontage("Gewerbehof Ost", 2000, -1540, 1, FrontageKind.Workshops),
        new Frontage("Gewerbehof Flugfeld", 3000, 760, 1, FrontageKind.Workshops, 1),
        new Frontage("Rastplatz Waldkante", -3000, 3710, -1, FrontageKind.Rest),
        new Frontage("Rastplatz Bergwiese", 3000, 3885, -1, FrontageKind.Rest, 2),
        new Frontage("Tankstelle Neon-West", -2000, 2050, -1, FrontageKind.Fuel),
        new Frontage("Wohnhof Heide-West", -4000, 1620, -1, FrontageKind.Housing, 3),
        new Frontage("Gewerbehof Südhafen", -2000, -4270, 1, FrontageKind.Workshops, 2),
        new Frontage("Hofladen Höhenweg", 1000, 4320, -1, FrontageKind.Rest, 3),
        new Frontage("Wohnhof Osthang", 4000, 1420, 1, FrontageKind.Housing, 4),
        new Frontage("Rastplatz Südost", 3000, -4140, 1, FrontageKind.Rest, 4),
        new Frontage("Spedition Hafen-West", -3000, -3590, 1, FrontageKind.Workshops, 3),
        new Frontage("Hafen-West Werkhöfe", -3000, -3420, -1, FrontageKind.Workshops, 4),
        new Frontage("Verteilerhalle Hafen-West", -3000, -2910, 1, FrontageKind.Workshops, 3),
        new Frontage("Lagerhöfe Südhafen", -2000, -3830, 1, FrontageKind.Workshops, 4),
        new Frontage("Kühlhaus Südhafen", -2000, -3660, 1, FrontageKind.Workshops, 3),
        new Frontage("Wohnzeile Küstenbogen", -4000, -2310, 1, FrontageKind.Housing, 3),
        new Frontage("Wohnhäuser Dünenweg", -4000, -2140, 1, FrontageKind.Housing, 4),
        new Frontage("Wohnzeile Südallee", -1000, -1750, 1, FrontageKind.Housing, 1),
        new Frontage("Wohnhöfe am Südpark", -1000, -1550, 1, FrontageKind.Housing, 2),
        new Frontage("Wohnzeile Lindenweg", -2000, 745, -1, FrontageKind.Housing, 4),
        new Frontage("Wohnhäuser Westbogen", -2000, 920, -1, FrontageKind.Housing, 2),
        new Frontage("Wohnzeile Westgärten", -2000, 1130, -1, FrontageKind.Housing, 3),
        new Frontage("Gewerbehallen Osttor", 2000, -2110, 1, FrontageKind.Workshops, 4),
        new Frontage("Handwerkerhof Ost", 2000, -1850, 1, FrontageKind.Workshops, 3),
        new Frontage("Flugfeld Geräteservice", 3000, 330, -1, FrontageKind.Workshops, 4),
        new Frontage("Flugfeld Lagerhalle", 3000, 570, -1, FrontageKind.Workshops, 3),
        new Frontage("Waldwiese am Forstweg", -3000, 3380, -1, FrontageKind.Rest, 2),
        new Frontage("Wohnhäuser Osthang", 4000, 1875, 1, FrontageKind.Housing, 4),
        new Frontage("Hofladen Am Weidezaun", 1000, 4120, 1, FrontageKind.Rest, 1),
        new Frontage("Picknickwiese Südost", 3000, -3560, -1, FrontageKind.Rest, 4)
    });

    private static IReadOnlyList<Frontage> SelectFrontages(Frontage[] sites)
    {
        if (LegacyRegionalLayout) System.Array.Resize(ref sites, OriginalFrontageCount);
        return System.Array.AsReadOnly(sites);
    }

    internal static bool RegionalFrontageOccupies(float x, float z, float margin)
    {
        if(NeonMapRebuildMode.Enabled)return false;
        foreach (Frontage site in Frontages)
        {
            float across = (x - site.RoadX) * site.Side;
            if (across >= 8f - margin && across <= 69f + margin &&
                Mathf.Abs(z - site.Station) <= 42f + margin) return true;
        }
        return false;
    }

    private static bool RegionalDrivewayAt(float x, float z)
    {
        foreach (Frontage site in Frontages)
        {
            float across = (x - site.RoadX) * site.Side;
            if (across >= 5f && across <= 11f && Mathf.Abs(z - site.Station) <= 11f) return true;
        }
        return false;
    }

    public static void BuildRegionalFrontages(Transform chunk, int chunkX, int chunkZ, Material fallback, Material glass)
    {
        if(NeonMapRebuildMode.Enabled)return;
        BuildRegionalRoadEdges(chunk, chunkX, chunkZ);
        var homes = new List<Frontage>();
        foreach (Frontage site in Frontages)
        {
            var owner = NeonWorldStreamer.Cell(new Vector3(site.RoadX + site.Side * 16f, 0, site.Station));
            if (owner.x != chunkX || owner.y != chunkZ || !ClearForFrontage(site)) continue;
            BuildFrontage(chunk, site, fallback, glass);
            if (site.Kind == FrontageKind.Housing) homes.Add(site);
        }
        if (!LegacyRegionalLayout)
        {
            BuildRegionalHousingWalks(chunk, homes);
            BuildRegionalLandscapeStrips(chunk, chunkX, chunkZ);
        }
    }

    private static bool ClearForFrontage(Frontage site)
    {
        // Check the full strip from the junction with the street to the backs
        // of the buildings, including any road crossing the centre of the lot.
        for (float across = 9; across <= 69; across += 5)
        for (float along = -40; along <= 40; along += 5)
        {
            float x = site.RoadX + across * site.Side, z = site.Station + along;
            if (NeonOpenWorldRoads.ConnectorDistance(x, z) < 12f ||
                NeonPhase5A2RegionalRoads.Distance(x, z) < 12f ||
                NeonPhase5AIntegration.RoadClearance(x, z) < 5f ||
                NeonPhase5A3Highway.Clearance(x, z) < 8f ||
                NeonPhase5A3ResidentialRoads.Clearance(x, z) < 5f ||
                NeonPhase5A3MountainRoad.Distance(x, z) < 15f ||
                NeonRingSite.Contains(new Vector3(x, 0, z), 10f)) return false;
        }
        return true;
    }

    private static void BuildFrontage(Transform chunk, Frontage site, Material fallback, Material glass)
    {
        var root = new GameObject(site.Name);
        root.transform.SetParent(chunk, false);
        root.transform.position = new Vector3(site.RoadX, 0, site.Station);
        var pavement = new RegionalBatch();
        var pedestrian = new RegionalBatch();
        var walls = new RegionalBatch();
        var paleWalls = new RegionalBatch();
        var sageWalls = new RegionalBatch();
        var roof = new RegionalBatch();
        var trim = new RegionalBatch();
        var paint = new RegionalBatch();
        var accent = new RegionalBatch();
        var windows = new RegionalBatch();
        var masonry = new RegionalBatch();
        var joinery = new RegionalBatch();
        var shutters = new RegionalBatch();
        var tiles = new RegionalBatch();
        var zinc = new RegionalBatch();
        var wood = new RegionalBatch();
        var plantedSoil = new RegionalBatch();
        var plantedKerbs = new RegionalBatch();
        var labels = new List<Renderer>();
        var trees = new List<Matrix4x4>();
        var main = new List<Renderer>(20);
        var details = new List<Renderer>(24);
        var station = site.Kind == FrontageKind.Fuel ? Resources.Load<GameObject>("NeonRegional/InnersceneStation") : null;
        bool housingPathEnabled = !LegacyRegionalLayout && site.Kind == FrontageKind.Housing;
        Rect[] fuelBeds = station == null || LegacyRegionalLayout ? System.Array.Empty<Rect>() : new[]
        {
            Rect.MinMaxRect(15f, -33f, 21f, -16.5f), Rect.MinMaxRect(15f, 16.5f, 21f, 33f),
            Rect.MinMaxRect(23f, -35f, 30.5f, -27f), Rect.MinMaxRect(23f, 28f, 30.5f, 35f)
        };

        Vector3 Position(float across, float y, float along) => new Vector3(site.Side * across, y, along);
        float Ground(float across, float along) => GroundSurfaceHeight(site.RoadX + site.Side * across, site.Station + along);
        float pad = float.MinValue;
        if (station != null)
            for (int a = 19; a <= 36; a += 2)
            for (int z = -16; z <= 16; z += 4)
                pad = Mathf.Max(pad, Ground(a, z) + .29f);

        float Paved(float across, float along)
        {
            if (across <= 7f) return NeonOpenWorldRoads.RoadHeight;
            float lift = station == null ? .10f : .24f;
            float height = Ground(across, along) + lift * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(7f, 15f, across));
            if (station == null) return height;
            float grade = Mathf.Min(Mathf.InverseLerp(15f, 20f, across), Mathf.InverseLerp(43f, 35f, across),
                Mathf.InverseLerp(25f, 15f, Mathf.Abs(along)));
            return Mathf.Lerp(height, pad, grade);
        }

        // A 4 m grid follows the graded terrain. Subdivide the road approach
        // independently so its outer row exactly matches the public pavement.
        Surface(7, 15, -8, 8, Paved, pavement);
        if (housingPathEnabled) Surface(12.75f, 15, -10, -8.2f, Paved, pedestrian);
        Forecourt();
        if (station == null) Surface(41, 45, -34, 34, Paved, pedestrian);
        else
        {
            Surface(41, 44.15f, -34, -4, Paved, pedestrian);
            Surface(41, 44.15f, 4, 34, Paved, pedestrian);
        }

        switch (site.Kind)
        {
            case FrontageKind.Housing:
                ResidentialRow();
                break;
            case FrontageKind.Workshops:
                Building(-16, site.Layout is 1 or 3 ? 20f : 18f, site.Layout is 2 or 3 ? 29f : 26f,
                    site.Layout == 3 ? 9.3f : site.Layout == 1 ? 8.4f : 7.2f, false, true,
                    site.Layout == 4 ? masonry : walls);
                Building(19, 12, site.Layout == 2 ? 14f : 17f,
                    site.Layout is 2 or 4 ? 6.5f : 4.8f, site.Layout is 2 or 4, false, site.Layout == 0 ? paleWalls : sageWalls);
                if (!LegacyRegionalLayout)
                {
                    Boundary(19, 62, -38f, -38f, 1.25f);
                    Boundary(19, 62, 38f, 38f, 1.25f);
                }
                break;
            case FrontageKind.Fuel:
                if (station == null)
                {
                    Building(0, 13, 27, 4.8f, false, false);
                    Canopy();
                }
                else
                {
                    float entrance = Paved(45f, 0);
                    float shopFloor = Mathf.Max(entrance, Ground(45f, -13f), Ground(45f, 13f));
                    var models = BuildRegionalStation(station, root.transform, site.Side, pad, shopFloor, Paved, details);
                    main.AddRange(models);
                    float bottom = Mathf.Min(Ground(44.1f, -14), Ground(44.1f, 14), Ground(58.8f, -14), Ground(58.8f, 14)) - .25f;
                    masonry.Box(Position(51.5f, (bottom + shopFloor) * .5f, 0), new Vector3(14.8f, shopFloor - bottom, 28f));
                    Surface(41, 44.15f, -4, 4, (a, z) => Mathf.Lerp(Paved(a, z), shopFloor,
                        Mathf.InverseLerp(41f, 44.15f, a) * (1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2, 4, Mathf.Abs(z))))), pedestrian);
                    Label("SHOP  ·  KAFFEE", 43.83f, shopFloor + 3.91f, 0f, .109f);
                    Label("NEON ENERGY", 19.94f, pad + 5.36f, 0f, .073f);
                    Tree(60f, -19f, .85f);
                    Tree(59f, 21f, .72f);
                    Tree(37f, -39f, .78f);
                    if (fuelBeds.Length > 0) FuelLandscape();
                }
                break;
            case FrontageKind.Rest:
                bool market = site.Name.StartsWith("Hofladen", System.StringComparison.Ordinal);
                RegionalBatch lodge = site.Layout switch { 1 => paleWalls, 2 => walls, 3 => sageWalls, _ => masonry };
                float lodgeHeight = site.Layout is 2 or 3 ? 5.4f : 4.3f;
                float lodgeSpan = site.Layout is 2 or 4 ? 12f : 15f;
                Building(-19, site.Layout == 3 ? 14f : 11f, lodgeSpan, lodgeHeight, site.Layout != 4, false, lodge);
                float signHeight = Mathf.Max(Ground(45f, -19f - lodgeSpan * .5f), Ground(45f, -19f + lodgeSpan * .5f)) + 3.37f;
                trim.Box(Position(44.93f, signHeight, -19f), new Vector3(.18f, .37f, 3.85f));
                Label(market ? "HOFLADEN" : "RASTHAUS", 44.825f, signHeight, -19f, .092f);
                PicnicShelter();
                if (market)
                {
                    Prop("CoffeeCart_01", 41.9f, -27.2f, site.Side * -90f);
                    Prop("wooden_crate_01", 43.9f, -26.1f, 9f);
                    Prop("plastic_crate_02", 43.8f, -25.4f, 41f);
                }
                else
                    Prop("painted_wooden_bench", 44.2f, -8.5f, site.Side * 90f);
                Tree(34f, -39f, .77f);
                Tree(48f, -8f, .85f);
                Tree(55f, -4f, .86f);
                Tree(50f, 14f, .92f);
                for (int i = 0; i < 3; i++)
                {
                    Prop("wooden_picnic_table", 36, -28 + i * 5.5f, 0);
                }
                break;
        }
        Prop("planter_box_02", 43, -33, 90);
        Prop("planter_box_02", 43, 33, 90);
        if (site.Kind == FrontageKind.Fuel || site.Kind == FrontageKind.Rest)
            Prop("metal_trash_can", 43, -27, 0);
        Lamp(16.6f, -23f);
        Lamp(16.6f, 23f);
        Sign();

        Material wallMaterial = NeonCity50Materials.Get(site.Kind == FrontageKind.Workshops
            ? (site.Layout == 1 ? "StoneCool" : "BrickRed") : "PlasterCream");
        Park("traffic_fox", station != null ? 19.625f : 11.375f, 2);
        if (site.Kind == FrontageKind.Workshops) Park("traffic_golf_2025", 19.625f, 1);
        Plant(11f, 28f);
        Plant(12f, -30f);
        if (site.Kind == FrontageKind.Housing)
        {
            Plant(26f, -19f);
            Plant(26f, 21f);
            Tree(26f, -24f, .69f);
            Tree(26f, 24f, .73f);
            Tree(53f, -12f, .71f);
            Tree(54f, 11f, .68f);
            Prop("painted_wooden_bench", 43.7f, -14f, site.Side * 90f);
            if (housingPathEnabled)
            {
                Boundary(18f, 51f, -38f, -38f, .85f);
                Boundary(18f, 51f, 38f, 38f, .85f);
            }
        }
        if (Application.isPlaying) NeonNaturePresentation.RegisterCityTreeInstances(root.transform, trees);
        Add(pavement, "Regional forecourt and drive", NeonRoadSurface.Shared, true, main);
        Add(pedestrian, "Regional pedestrian frontage", NeonLandscapeSurface.Paving, true, main);
        if (Application.isPlaying)
        {
            var walkway = root.transform.Find("Regional pedestrian frontage")?.GetComponent<Collider>();
            if (walkway != null)
            {
                const float pathSetback = 42.6f;
                float start = site.Kind == FrontageKind.Rest ? -24f : 6f;
                float end = start + 14f;
                root.AddComponent<NeonRegionalPedestrian>().Configure(walkway, new[]
                {
                    root.transform.position + Position(pathSetback, Paved(pathSetback, start) + .06f, start),
                    root.transform.position + Position(pathSetback, Paved(pathSetback, end) + .06f, end)
                }, Mathf.Abs(Mathf.RoundToInt(site.Station / 11f)) % 4);
            }
        }
        Add(walls, "Regional buildings", wallMaterial, true, main);
        Add(paleWalls, "Regional pale residential render", NeonCity50Materials.Get("StoneWarm"), true, main);
        Add(sageWalls, "Regional sage render", NeonCity50Materials.Get("PlasterSage"), true, main);
        Add(masonry, "Regional masonry and foundations", NeonCity50Materials.Get("BrickPale"), true, main);
        Add(roof, "Regional roof and canopy", NeonCity50Materials.Get("Roof"), true, main);
        Add(tiles, "Regional clay roof tiles", Resources.Load<Material>("NeonRegional/ClayTiles") ?? NeonCity50Materials.Get("Roof"), true, main);
        Add(zinc, "Regional standing-seam roofing", GetMaterial("zinc standing seam", new Color(.26f, .29f, .30f)), true, main);
        Add(wood, "Regional timber shelter", NeonCity50Materials.Get("Wood"), true, main);
        Add(plantedSoil, "Tankstellen-Pflanzboden", NeonCity50Materials.Get("Soil"), false, main);
        Add(plantedKerbs, "Tankstellen-Beeteinfassung", NeonCity50Materials.Get("Granite"), false, main);
        Add(trim, "Regional façade and furniture", NeonCity50Materials.Get("MetalDark"), false, details);
        Add(joinery, "Regional window trim and sills", NeonCity50Materials.Get("StoneCool"), false, details);
        Add(shutters, "Regional ribbed garage doors", Resources.Load<Material>("Workshop50/Shutter"), false, details);
        Add(paint, "Regional parking and fittings", NeonRoadSurface.WhitePaint, false, details);
        Add(accent, "Regional fuel station colours", GetMaterial("fuel station enamel", new Color(.045f, .31f, .27f)), false, details);
        Add(windows, "Regional framed glazing", NeonFacadeWindows.Get(glass), false, details, true);
        details.AddRange(labels);
        details.AddRange(main);
        var lod = root.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(.22f, details.ToArray()), new LOD(0f, main.ToArray()) });
        lod.RecalculateBounds();
        lod.size = Mathf.Min(lod.size, 19f);

        void Forecourt()
        {
            // Marking triangles occupy their own portion of the road surface.
            // This leaves one continuous collision surface without depth fighting.
            bool garden = site.Kind == FrontageKind.Housing;
            bool picnic = site.Kind == FrontageKind.Rest;
            var xCuts = Cuts(15, 41);
            xCuts.AddRange(new[] { 20f, 32f, 35f, 38f, 38.16f });
            if (garden) xCuts.AddRange(new[] { 21f, 30f });
            if (picnic) xCuts.AddRange(new[] { 23f, 40f });
            var zCuts = Cuts(-37, 37);
            int firstSpace = station == null ? 0 : 3;
            for (int space = firstSpace; space <= 7; space++)
            {
                float z = 10 + space * 2.75f;
                zCuts.Add(z);
                zCuts.Add(z + .16f);
            }
            if (garden) zCuts.AddRange(new[] { -31f, -10f, 32f });
            if (housingPathEnabled) zCuts.Add(-8.2f);
            if (picnic) zCuts.AddRange(new[] { -33f, -10f });
            if (station != null) zCuts.AddRange(new[] { -16f, 16f });
            foreach (Rect bed in fuelBeds)
            {
                xCuts.Add(bed.xMin); xCuts.Add(bed.xMax);
                zCuts.Add(bed.yMin); zCuts.Add(bed.yMax);
            }
            xCuts.Sort();
            zCuts.Sort();
            for (int x = 1; x < xCuts.Count; x++)
            for (int z = 1; z < zCuts.Count; z++)
            {
                float a = xCuts[x - 1], b = xCuts[x], c = zCuts[z - 1], d = zCuts[z];
                if (b - a < .001f || d - c < .001f) continue;
                if (garden && a >= 21f && b <= 30f && ((c >= -31f && d <= -10f) || (c >= 10f && d <= 32f)))
                    continue;
                bool planted = false;
                foreach (Rect bed in fuelBeds)
                    if (bed.Contains(new Vector2((a + b) * .5f, (c + d) * .5f))) { planted = true; break; }
                if (planted) continue;
                var p = Position(a, Paved(a, c), c);
                var q = Position(b, Paved(b, c), c);
                var r = Position(b, Paved(b, d), d);
                var s = Position(a, Paved(a, d), d);
                float along = (c + d) * .5f - 10f;
                bool stripe = a >= 32f && b <= 38.16f && along >= firstSpace * 2.75f && along <= 19.41f &&
                    (a >= 38f || Mathf.Repeat(along, 2.75f) < .16f);
                bool servicePad = station != null && a >= 20f && b <= 35f && c >= -16f && d <= 16f;
                bool picnicCourt = picnic && a >= 23f && b <= 40f && c >= -33f && d <= -10f;
                bool housingPath = housingPathEnabled && c >= -10f && d <= -8.2f;
                if (housingPath) SurfaceQuad(pedestrian, p, q, r, s);
                else SurfaceQuad(pavement, p, q, r, s, stripe ? 1 : servicePad || picnicCourt ? 2 : 0);
            }
        }

        List<float> Cuts(float from, float to)
        {
            int segments = Mathf.CeilToInt((to - from) / 4f);
            var cuts = new List<float>(segments + 1);
            for (int i = 0; i <= segments; i++) cuts.Add(Mathf.Lerp(from, to, i / (float)segments));
            return cuts;
        }

        void SurfaceQuad(RegionalBatch batch, Vector3 p, Vector3 q, Vector3 r, Vector3 s, int finish = 0)
        {
            if (site.Side < 0) batch.Quad(p, q, r, s, finish);
            else batch.Quad(s, r, q, p, finish);
        }

        void Surface(float x0, float x1, float z0, float z1, System.Func<float, float, float> height, RegionalBatch batch)
        {
            int nx = Mathf.CeilToInt((x1 - x0) / 4f), nz = Mathf.CeilToInt((z1 - z0) / 4f);
            for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                float a = Mathf.Lerp(x0, x1, i / (float)nx), b = Mathf.Lerp(x0, x1, (i + 1f) / nx);
                float c = Mathf.Lerp(z0, z1, j / (float)nz), d = Mathf.Lerp(z0, z1, (j + 1f) / nz);
                Vector3 p = Position(a, height(a, c), c), q = Position(b, height(b, c), c);
                Vector3 r = Position(b, height(b, d), d), s = Position(a, height(a, d), d);
                SurfaceQuad(batch, p, q, r, s);
            }
        }

        void Add(RegionalBatch batch, string name, Material material, bool collision, List<Renderer> renderers, bool glazing = false)
        {
            Mesh mesh = batch.Build(name, glazing, root.transform.position);
            if (mesh == null) return;
            AddMesh(root, name, mesh, material ?? fallback, collision);
            var renderer = root.transform.GetChild(root.transform.childCount - 1).GetComponent<Renderer>();
            if (mesh.subMeshCount == 2)
                renderer.sharedMaterials = new[] { material ?? fallback, NeonRoadSurface.WhitePaint };
            else if (mesh.subMeshCount == 3)
                renderer.sharedMaterials = new[] { material ?? fallback, NeonRoadSurface.WhitePaint,
                    station == null ? NeonLandscapeSurface.Paving : Resources.Load<Material>("NeonAutobahn20/Concrete") };
            if (!collision || batch == pavement || batch == pedestrian) renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderers.Add(renderer);
        }

        void Prop(string asset, float across, float along, float yaw)
        {
            var prefab = Resources.Load<GameObject>("NeonWorldLife/Prefabs/" + asset);
            if (prefab == null) return;
            var prop = Object.Instantiate(prefab, root.transform, false);
            prop.transform.localPosition = Position(across, Paved(across, along), along);
            prop.transform.localRotation = Quaternion.Euler(0, yaw, 0);
        }

        void Plant(float across, float along, float lift = 0f, float scale = 1f)
        {
            var prefab = Resources.Load<GameObject>("NeonAutobahn20/Shrub");
            if (prefab == null) return;
            var plant = Object.Instantiate(prefab, root.transform, false);
            plant.transform.localPosition = Position(across, Ground(across, along) + lift, along);
            plant.transform.localRotation = Quaternion.Euler(0, along * 7f, 0);
            plant.transform.localScale *= scale;
        }

        void FuelLandscape()
        {
            var bushes = new NeonPilotBatch(root.transform, "Tankstellensträucher", NeonCity40.Material("Leaf"));
            foreach (Rect bed in fuelBeds)
            {
                Surface(bed.xMin, bed.xMax, bed.yMin, bed.yMax, (a, z) => Paved(a, z) + .045f, plantedSoil);
                Edge(bed.xMin, bed.yMin, bed.xMax, bed.yMin);
                Edge(bed.xMin, bed.yMax, bed.xMax, bed.yMax);
                Edge(bed.xMin, bed.yMin, bed.xMin, bed.yMax);
                Edge(bed.xMax, bed.yMin, bed.xMax, bed.yMax);
                for (float z = bed.yMin + 2.8f; z < bed.yMax - 1.5f; z += 4.7f)
                {
                    float a = bed.center.x + Mathf.Sin(z * .38f) * .68f;
                    Vector3 foot = root.transform.position + Position(a, Paved(a, z) + .05f, z);
                    AddBush(foot, .58f + .16f * Mathf.Cos(z * .27f));
                }
                if (bed.height > 15f)
                {
                    Vector3 foot = root.transform.position + Position(bed.center.x, Paved(bed.center.x, bed.center.y), bed.center.y);
                    trees.Add(Matrix4x4.TRS(foot, Quaternion.Euler(0f, bed.center.y * 13f, 0f), Vector3.one * .43f));
                }
            }
            var bushRenderer = bushes.Finish(false);
            if (bushRenderer != null) main.Add(bushRenderer);
            Boundary(23, 62, -39f, -39f, .94f);
            Boundary(23, 62, 39f, 39f, .94f);
            for (int side = -1; side <= 1; side += 2)
            {
                // Expose a stone footing where the slope climbs behind the lot.
                // Each course is seated independently on the graded ground.
                for (int panel = 0; panel < 6; panel++)
                {
                    float z = side * (19.5f + panel * 3.05f);
                    float y = Ground(63f, z);
                    float top = Mathf.Clamp(Ground(65.5f, z), y + .22f, y + 1.30f);
                    float bottom = Mathf.Min(Ground(63f, z - 1.55f), Ground(63f, z + 1.55f), y) - .12f;
                    plantedKerbs.Box(Position(63f, (bottom + top) * .5f, z), new Vector3(.64f, top - bottom, 3.05f));
                    plantedKerbs.Box(Position(63f, top + .055f, z), new Vector3(.76f, .11f, 3.05f));
                }
                for (int i = 0; i < 5; i++)
                    Plant(60f + i * 1.5f, side * (25f + i * 2.6f), scale: .65f + .07f * i);
            }

            void AddBush(Vector3 foot, float radius)
            {
                var random = new System.Random(Mathf.RoundToInt(foot.x * 37f + foot.z * 17f));
                for (int leaf = 0; leaf < 48; leaf++)
                {
                    float turn = leaf * 2.399963f;
                    float ring = Mathf.Sqrt((float)random.NextDouble()) * radius;
                    float rise = radius * (.32f + .80f * (float)random.NextDouble());
                    Vector3 outward = new Vector3(Mathf.Cos(turn), .68f, Mathf.Sin(turn));
                    Vector3 offset = new Vector3(outward.x * ring, rise, outward.z * ring);
                    bushes.Leaf(foot + offset, outward, .18f + .075f * (float)random.NextDouble());
                }
            }

            void Edge(float a0, float z0, float a1, float z1)
            {
                int parts = Mathf.CeilToInt(Vector2.Distance(new Vector2(a0, z0), new Vector2(a1, z1)) / 1.8f);
                bool alongRoad = a0 == a1;
                for (int i = 0; i < parts; i++)
                {
                    float from = i / (float)parts, to = (i + 1f) / parts;
                    float left = alongRoad ? a0 - .075f : Mathf.Lerp(a0, a1, from);
                    float right = alongRoad ? a0 + .075f : Mathf.Lerp(a0, a1, to);
                    float near = alongRoad ? Mathf.Lerp(z0, z1, from) : z0 - .075f;
                    float far = alongRoad ? Mathf.Lerp(z0, z1, to) : z0 + .075f;
                    Vector3 p = Top(left, near), q = Top(right, near), r = Top(right, far), s = Top(left, far);
                    SurfaceQuad(plantedKerbs, p, q, r, s);
                    if (alongRoad) { Wall(q, r); Wall(s, p); }
                    else { Wall(p, q); Wall(r, s); }
                }

                Vector3 Top(float a, float z) => Position(a, Paved(a, z) + .105f, z);
                void Wall(Vector3 a, Vector3 b)
                {
                    if (site.Side < 0) (a, b) = (b, a);
                    plantedKerbs.Quad(a, b, b - Vector3.up * .19f, a - Vector3.up * .19f);
                }
            }
        }

        void Boundary(float from, float to, float alongStart, float alongEnd, float height)
        {
            int spans = Mathf.CeilToInt(Vector2.Distance(new Vector2(from, alongStart), new Vector2(to, alongEnd)) / 3.1f);
            for (int i = 0; i <= spans; i++)
            {
                float t = i / (float)spans;
                float a = Mathf.Lerp(from, to, t), z = Mathf.Lerp(alongStart, alongEnd, t);
                float y = Ground(a, z);
                wood.Box(Position(a, y + (height - .16f) * .5f, z), new Vector3(.15f, height + .16f, .15f));
                if (i == spans) continue;
                float nextT = (i + 1f) / spans;
                float nextA = Mathf.Lerp(from, to, nextT), nextZ = Mathf.Lerp(alongStart, alongEnd, nextT);
                float nextY = Ground(nextA, nextZ);
                for (int rail = 1; rail <= 2; rail++)
                {
                    float top = height * rail / 3f + .12f;
                    Vector3 p = Position(a, y + top, z), q = Position(nextA, nextY + top, nextZ);
                    Vector3 lip = Vector3.up * .10f;
                    wood.Quad(p, p - lip, q - lip, q);
                    wood.Quad(q, q - lip, p - lip, p);
                }
            }
        }

        void Tree(float across, float along, float scale) =>
            trees.Add(Matrix4x4.TRS(root.transform.position + Position(across, Ground(across, along), along),
                Quaternion.Euler(0, along * 13f, 0), Vector3.one * scale));

        void PicnicShelter()
        {
            float y = Mathf.Max(Paved(32f, -30f), Paved(38.7f, -17f)) + 2.9f;
            foreach (float a in new[] { 32f, 39f })
            foreach (float z in new[] { -30f, -16f })
            {
                float ground = Paved(a, z) - .09f;
                wood.Box(Position(a, (y + ground) * .5f, z), new Vector3(.22f, y - ground, .22f));
            }
            foreach (float a in new[] { 32f, 39f })
                wood.Box(Position(a, y, -23f), new Vector3(.26f, .26f, 14.5f));
            for (float z = -30f; z <= -16f; z += .7f)
                wood.Box(Position(35.5f, y + .21f, z), new Vector3(7.6f, .18f, .19f));
            Prop("metal_trash_can", 31f, -17.8f, 0);
        }

        void Park(string id, float along, int variant)
        {
            const float centre = 35f;
            var vehicle = CityTrafficVehicleCatalog.Get(id);
            if (vehicle == null || vehicle.Prefab == null || vehicle.WheelPositions == null || vehicle.WheelPositions.Length == 0) return;
            float wheelBaseY = vehicle.WheelPositions[0].y - vehicle.WheelRadius;
            var parked = Object.Instantiate(vehicle.Prefab, root.transform, false);
            parked.name = "Parked " + vehicle.DisplayName;
            parked.transform.localPosition = Position(centre, Paved(centre, along) - wheelBaseY, along);
            Vector3 forward = Position(37f, Paved(37f, along), along) - Position(33f, Paved(33f, along), along);
            parked.transform.localRotation = Quaternion.LookRotation(forward);
            var body = parked.transform.Find(vehicle.BodyRendererPath)?.GetComponent<Renderer>();
            if (body != null && vehicle.PaintVariants != null && vehicle.PaintVariants.Length > variant)
            {
                var materials = body.sharedMaterials;
                if (vehicle.PaintMaterialSlot >= 0 && vehicle.PaintMaterialSlot < materials.Length)
                {
                    materials[vehicle.PaintMaterialSlot] = vehicle.PaintVariants[variant];
                    body.sharedMaterials = materials;
                }
            }
            var collider = parked.AddComponent<BoxCollider>();
            collider.size = vehicle.Size;
            collider.center = Vector3.up * (wheelBaseY + vehicle.Size.y * .5f);
            details.AddRange(parked.GetComponentsInChildren<Renderer>());
            if (Application.isPlaying)
                root.AddComponent<NeonParkedTrafficSlot>().Configure(parked, collider);
        }

        void ResidentialRow()
        {
            switch (site.Layout)
            {
                case 1:
                    Building(-24, 12, 13, 4.6f, true, false, sageWalls);
                    Building(0, 14, 17, 6.6f, true, false, masonry);
                    Building(24, 9, 9, 5.4f, true, false, paleWalls);
                    break;
                case 2:
                    Building(-24, 10, 13, 5.8f, true, false, masonry);
                    Building(0, 10, 15, 4.5f, true, false, paleWalls);
                    Building(24, 12, 14, 6.2f, true, false, sageWalls);
                    break;
                case 3:
                    Building(-24, 12, 14, 4.2f, true, false, paleWalls);
                    Building(0, 10, 16, 5.6f, true, false, sageWalls);
                    Building(24, 13, 10, 4.5f, true, false, walls);
                    break;
                case 4:
                    Building(-24, 9, 10, 4.3f, true, false, walls);
                    Building(0, 14, 16, 5.5f, true, false, paleWalls);
                    Building(24, 12, 13, 6.4f, true, false, masonry);
                    break;
                default:
                    Building(-24, 10, 10, 5.1f, true, false, paleWalls);
                    Building(0, 12, 14, 6f, true, false, walls);
                    Building(24, 10, 11, 4.6f, true, false, masonry);
                    break;
            }
        }

        void Building(float along, float width, float depth, float height, bool pitched, bool loadingDoors, RegionalBatch facade = null)
        {
            facade ??= walls;
            const float front = 45f;
            float back = front + width;
            float ground = Mathf.Max(Ground(front, along - depth * .5f), Ground(front, along + depth * .5f));
            float baseY = Mathf.Min(Ground(back, along - depth * .5f), Ground(back, along + depth * .5f),
                Ground(front, along - depth * .5f), Ground(front, along + depth * .5f)) - .45f;
            float top = ground + height;
            if (NeonNeighbourhoodDetail.Enabled && site.Kind == FrontageKind.Housing && NeonCity40.ArchitectureReady)
            {
                // Keep the exact old footprint and its full-volume support.
                // Fine visible masonry is the same authored system as downtown.
                float finishedHeight = Mathf.Max(6.5f, height + 1.7f);
                Vector3 center = root.transform.position + Position((front + back) * .5f, 0f, along);
                var reference = new NeonCityBuildings.BuildingSite {
                    center = new Vector2(center.x, center.z), width = width, depth = depth,
                    height = finishedHeight, front = new Vector2(-site.Side, 0f),
                    kind = NeonCityBuildings.BuildingKind.Apartments };
                NeonCity40Architecture.BuildRegionalReference(root.transform, reference, ground,
                    Mathf.RoundToInt(site.Station + along * 17f + site.RoadX * 3f + site.Layout * 31));
                var support = new GameObject("Residential envelope collision");
                support.transform.SetParent(root.transform, false);
                support.transform.localPosition = Position((front + back) * .5f, (baseY + ground + finishedHeight) * .5f, along);
                support.AddComponent<BoxCollider>().size = new Vector3(width, ground + finishedHeight - baseY, depth);
                masonry.Box(Position((front + back) * .5f, (baseY + ground) * .5f, along), new Vector3(width, ground - baseY, depth));
                return;
            }
            facade.Box(Position((front + back) * .5f, (baseY + top) * .5f, along), new Vector3(width, top - baseY, depth));
            if (pitched)
            {
                bool metalRoof = facade == walls;
                Gable(front, back, along, depth, top + .12f, facade, metalRoof ? zinc : tiles, metalRoof);
                masonry.Box(Position(back - 1.9f, top + 1.65f, along - depth * .27f), new Vector3(.85f, 3.3f, 1f));
                roof.Box(Position(back - 1.9f, top + 3.38f, along - depth * .27f), new Vector3(1.08f, .16f, 1.22f));
                if (height >= 6f)
                {
                    paleWalls.Box(Position(front - .67f, ground + 1.47f, along + depth * .28f), new Vector3(1.36f, 2.94f, 3.1f));
                    zinc.Box(Position(front - .77f, ground + 2.98f, along + depth * .28f), new Vector3(1.72f, .19f, 3.48f));
                    Window(front - 1.36f, along + depth * .28f, ground + 1.62f, 1.14f, .66f);
                    Label("14", front - .16f, ground + 2.02f, along - 1.22f, .075f);
                }
            }
            else
            {
                roof.Box(Position((front + back) * .5f, top + .14f, along), new Vector3(width + .65f, .28f, depth + .65f));
                zinc.Box(Position(front - .1f, top - .51f, along), new Vector3(.24f, 1.1f, depth + .32f));
                if (loadingDoors)
                {
                    for (int bay = -1; bay <= 1; bay++)
                    {
                        float z = along + bay * 7.7f;
                        Door(front, ground, z, 5.35f, 4.05f, true);
                        Label("0" + (bay + 2), front - .28f, ground + 4.61f, z, .099f);
                    }
                    string heading = site.Layout >= 3 ? site.Name.ToUpperInvariant() :
                        site.Station < -3000f ? "SÜDHAFEN LOGISTIK" : site.Station < 0f ? "BEZIRK WERKSTATT" : "FLUGFELD SERVICE";
                    Label(heading, front - .24f, top - .53f, along, .168f);
                }
            }
            float plinthBase = Mathf.Max(baseY, ground - .8f);
            masonry.Box(Position(front - .045f, (plinthBase + ground + .48f) * .5f, along),
                new Vector3(.12f, ground + .48f - plinthBase, depth + .1f));
            if (!loadingDoors) Door(front, ground, along, 1.18f, 2.25f, false);

            int rows = pitched && height > 5f ? 2 : 1;
            for (int row = 0; row < rows; row++)
            for (int bay = -1; bay <= 1; bay += 2)
            {
                if (height >= 6f && pitched && row == 0 && bay > 0) continue;
                float z = along + bay * depth * .27f;
                float y = ground + (loadingDoors ? 5.44f : 1.54f + 2.42f * row);
                float half = pitched ? .72f : Mathf.Min(2.4f, depth * .13f);
                Window(front, z, y, half, loadingDoors ? .39f : .65f);
            }
            foreach (int end in new[] { -1, 1 })
            {
                float side = along + end * depth * .5f;
                zinc.Box(Position(front - .13f, ground + height * .5f, side - end * .28f), new Vector3(.115f, height, .115f));
                if (pitched)
                {
                    for (int row = 0; row < rows; row++)
                    {
                        float across = Mathf.Lerp(front, back, .48f);
                        float y = ground + 1.58f + row * 2.4f;
                        float z = side + end * .075f;
                        Vector3 a = Position(across + .7f * site.Side * end, y - .59f, z);
                        Vector3 b = a + Vector3.up * 1.18f;
                        Vector3 d = Position(across - .7f * site.Side * end, y - .59f, z);
                        windows.Quad(a, b, d + Vector3.up * 1.18f, d);
                        joinery.Box(Position(across, y - .64f, side + end * .11f), new Vector3(1.59f, .10f, .27f));
                    }
                }
            }
        }

        void Door(float front, float ground, float along, float width, float height, bool loading)
        {
            float y = ground + height * .5f;
            RegionalBatch door = loading ? shutters : zinc;
            door.Box(Position(front - .115f, y, along), new Vector3(.12f, height, width));
            for (int edge = -1; edge <= 1; edge += 2)
                joinery.Box(Position(front - .20f, y + .01f, along + edge * (width * .5f + .065f)),
                    new Vector3(.28f, height + .02f, .13f));
            joinery.Box(Position(front - .20f, ground + height + .09f, along), new Vector3(.28f, .18f, width + .40f));
            if (loading)
            {
                for (int slat = 1; slat <= 14; slat++)
                    trim.Box(Position(front - .181f, ground + height * slat / 15f, along), new Vector3(.022f, .028f, width));
                for (int edge = -1; edge <= 1; edge += 2)
                    trim.Box(Position(front - .92f, Ground(front - .92f, along + edge * (width * .5f + .55f)) + .53f,
                        along + edge * (width * .5f + .55f)), new Vector3(.16f, 1.06f, .16f));
            }
            else
            {
                Window(front - .175f, along, ground + 1.71f, .35f, .30f);
                joinery.Box(Position(front - .20f, ground + 1.03f, along + .38f), new Vector3(.11f, .045f, .16f));
                float stepTop = ground + .035f, stepBottom = Mathf.Min(Ground(front - .4f, along), ground) - .17f;
                masonry.Box(Position(front - .43f, (stepTop + stepBottom) * .5f, along),
                    new Vector3(.88f, stepTop - stepBottom, 1.65f));
                roof.Box(Position(front - .67f, ground + height + .25f, along), new Vector3(1.56f, .16f, 2.05f));
                trim.Box(Position(front - .20f, ground + 2.02f, along + 1.00f), new Vector3(.25f, .36f, .20f));
                paint.Box(Position(front - .34f, ground + 2.02f, along + 1.00f), new Vector3(.04f, .25f, .13f));
            }
        }

        void Window(float across, float along, float y, float half, float height)
        {
            across -= .08f;
            float left = along + site.Side * half, right = along - site.Side * half;
            windows.Quad(Position(across, y - height, left), Position(across, y + height, left),
                Position(across, y + height, right), Position(across, y - height, right));
            float frame = across - .085f;
            joinery.Box(Position(frame, y - height - .07f, along), new Vector3(.31f, .11f, half * 2 + .28f));
            joinery.Box(Position(frame, y + height + .055f, along), new Vector3(.20f, .11f, half * 2 + .21f));
            for (int edge = -1; edge <= 1; edge += 2)
                joinery.Box(Position(frame, y, along + edge * (half + .045f)), new Vector3(.16f, height * 2, .09f));
            joinery.Box(Position(frame, y, along), new Vector3(.14f, height * 2, .055f));
        }

        void Gable(float front, float back, float along, float depth, float y, RegionalBatch facade, RegionalBatch covering, bool standingSeam)
        {
            float lo = Mathf.Min(front * site.Side, back * site.Side) - .35f;
            float hi = Mathf.Max(front * site.Side, back * site.Side) + .35f;
            float ridge = (lo + hi) * .5f, a = along - depth * .5f - .35f, b = along + depth * .5f + .35f;
            float high = y + (hi - lo) * .25f;
            Vector3 p = new Vector3(lo, y, a), q = new Vector3(hi, y, a), t = new Vector3(ridge, high, a);
            Vector3 r = new Vector3(lo, y, b), s = new Vector3(hi, y, b), u = new Vector3(ridge, high, b);
            covering.Quad(p, r, u, t);
            covering.Quad(t, u, s, q);
            float wallA = a + .35f, wallB = b - .35f;
            facade.Triangle(new Vector3(lo + .35f, y - .13f, wallA), new Vector3(ridge, high - .12f, wallA),
                new Vector3(hi - .35f, y - .13f, wallA));
            facade.Triangle(new Vector3(lo + .35f, y - .13f, wallB), new Vector3(hi - .35f, y - .13f, wallB),
                new Vector3(ridge, high - .12f, wallB));
            zinc.Box(new Vector3(lo, y - .027f, along), new Vector3(.15f, .14f, b - a + .05f));
            zinc.Box(new Vector3(hi, y - .027f, along), new Vector3(.15f, .14f, b - a + .05f));
            covering.Box(new Vector3(ridge, high, along), new Vector3(.23f, .13f, b - a + .12f));
            if (standingSeam)
            {
                for (float z = a + .58f; z < b; z += .58f)
                {
                    Vector3 offset = new Vector3(0, .035f, z - a);
                    Vector3 seam = Vector3.forward * .047f;
                    covering.Quad(p + offset, p + offset + seam, t + offset + seam, t + offset);
                    covering.Quad(t + offset, t + offset + seam, q + offset + seam, q + offset);
                }
            }
        }

        void Canopy()
        {
            float y = Paved(26, 0);
            roof.Box(Position(26, y + 5.15f, 0), new Vector3(18f, .55f, 15f));
            accent.Box(Position(17, y + 5.22f, 0), new Vector3(.18f, .62f, 15.35f));
            paint.Box(Position(16.895f, y + 5.31f, 0), new Vector3(.02f, .09f, 15.1f));
            foreach (float z in new[] { -5f, 5f })
            {
                float ground = Paved(26, z);
                walls.Box(Position(26, (y + 5.1f + ground) * .5f, z), new Vector3(.34f, y + 5.1f - ground, .34f));
                trim.Box(Position(26, ground + .10f, z), new Vector3(1.75f, .2f, 2.6f));
                paint.Box(Position(26, ground + .84f, z), new Vector3(.65f, 1.35f, .85f));
                accent.Box(Position(26, ground + 1.56f, z), new Vector3(.68f, .18f, .88f));
                trim.Box(Position(25.66f, ground + 1.19f, z), new Vector3(.05f, .28f, .65f));
            }
        }

        void Lamp(float across, float along)
        {
            float y = Paved(across, along);
            trim.Box(Position(across, y + 2.85f, along), new Vector3(.17f, 5.7f, .17f));
            trim.Box(Position(across + .55f, y + 5.65f, along), new Vector3(1.25f, .12f, .24f));
            paint.Box(Position(across + .98f, y + 5.57f, along), new Vector3(.52f, .06f, .23f));
        }

        void Sign()
        {
            float y = Ground(12, -15);
            trim.Box(Position(12, y + 1.9f, -15), new Vector3(.16f, 3.8f, .16f));
            trim.Box(Position(12, y + 3.20f, -15), new Vector3(.23f, 1.0f, 5.8f));
            Label(site.Name, 11.87f, y + 3.20f, -15f, .108f);
        }

        void Label(string caption, float across, float y, float along, float size)
        {
            var face = new GameObject(caption);
            face.transform.SetParent(root.transform, false);
            face.transform.localPosition = Position(across, y, along);
            face.transform.localRotation = Quaternion.LookRotation(Vector3.right * site.Side);
            var text = face.AddComponent<TextMesh>();
            text.text = caption;
            text.fontSize = 54;
            text.characterSize = size;
            text.anchor = TextAnchor.MiddleCenter;
            text.color = new Color(.91f, .94f, .90f);
            face.AddComponent<NeonAutobahnDepthText>().Configure(text, root.GetComponent<NeonPhase5A3HighwayOwner>() ??
                root.AddComponent<NeonPhase5A3HighwayOwner>());
            labels.Add(face.GetComponent<Renderer>());
        }
    }

    private sealed class RegionalBatch
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> triangles = new List<int>();
        private readonly List<int> markings = new List<int>();
        private readonly List<int> paving = new List<int>();
        private readonly List<Vector2> uv = new List<Vector2>();
        public void Box(Vector3 center, Vector3 size) => AddBox(vertices, triangles, uv, null, center, size);

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int finish = 0)
        {
            int i = vertices.Count;
            var indices = finish == 1 ? markings : finish == 2 ? paving : triangles;
            Face(a, b, c, indices);
            AddVertex(d, Vector3.Cross(b - a, c - a).normalized);
            indices.Add(i);
            indices.Add(i + 2);
            indices.Add(i + 3);
        }

        public void Triangle(Vector3 a, Vector3 b, Vector3 c) => Face(a, b, c, triangles);

        private void Face(Vector3 a, Vector3 b, Vector3 c, List<int> indices)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            int first = vertices.Count;
            AddVertex(a, normal);
            AddVertex(b, normal);
            AddVertex(c, normal);
            indices.Add(first);
            indices.Add(first + 1);
            indices.Add(first + 2);
        }

        private void AddVertex(Vector3 vertex, Vector3 normal)
        {
            Vector3 u = Mathf.Abs(normal.x) > .65f ? Vector3.forward : Vector3.right;
            Vector3 v = Mathf.Abs(normal.y) > .45f ? Vector3.forward : Vector3.up;
            vertices.Add(vertex);
            uv.Add(new Vector2(Vector3.Dot(vertex, u), Vector3.Dot(vertex, v)) / 3f);
        }

        public Mesh Build(string name, bool glazing = false, Vector3 origin = default)
        {
            if (vertices.Count == 0) return null;
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.subMeshCount = paving.Count > 0 ? 3 : markings.Count > 0 ? 2 : 1;
            mesh.SetTriangles(triangles, 0);
            if (mesh.subMeshCount > 1) mesh.SetTriangles(markings, 1);
            if (mesh.subMeshCount > 2) mesh.SetTriangles(paving, 2);
            if (glazing) NeonFacadeWindows.ApplyCoordinates(mesh, vertices, origin);
            else mesh.SetUVs(0, uv);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
