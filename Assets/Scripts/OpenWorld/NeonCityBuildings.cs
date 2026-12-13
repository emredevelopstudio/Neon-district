using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Deterministic 250 m city blocks for the four chunks around the workshop.
/// Shared materials and combined meshes keep object and collider counts bounded.
/// All generated geometry is transient and belongs exclusively to its chunk.
/// </summary>
public static class NeonCityBuildings
{
    public enum BuildingKind { Apartments, Office, Tower, Shop, Workshop, Warehouse, ParkingGarage, FuelStation, Commercial }
    [Serializable] public struct BuildingSite
    {
        public Vector2 center;
        public float width, depth, height;
        public BuildingKind kind;
        public Vector2 front;
        public bool districtFrontage;
        // Position can change for the map corridor. Style/asset identity cannot.
        [NonSerialized] public string sourceId;
        [NonSerialized] public Vector2 styleCenter, styleFront, styleSize;
    }
    public static Vector2 StyleCenter(BuildingSite site)=>string.IsNullOrEmpty(site.sourceId)?site.center:site.styleCenter;
    public static Vector2 StyleFront(BuildingSite site)=>string.IsNullOrEmpty(site.sourceId)?site.front:site.styleFront;
    public static Vector2 StyleSize(BuildingSite site)=>string.IsNullOrEmpty(site.sourceId)?new Vector2(site.width,site.depth):site.styleSize;

    public static bool IsCityChunk(int x, int z) => (x == 4 || x == 5) && (z == 4 || z == 5);

    private static bool IsDistrictBlock(float x, float z) =>
        x >= -500f && x <= 500f && z >= -500f && z <= 500f;
    private static readonly Rect WorkshopReserve = Rect.MinMaxRect(-150f, -150f, 150f, 150f);

    // Each 250 m block gets eight street-facing lots. The nearest building edge
    // is at least 20 m from its perimeter road and at least 15 m from the four
    // short roads down the middle of selected blocks. The garage's local block
    // is protected by the central 300 x 300 m exclusion zone.
    public static List<BuildingSite> GetSites(int chunkX, int chunkZ)
    {
        if(NeonMapRebuildMode.Enabled)return new List<BuildingSite>();
        var sites=NeonExactBuildingLayout.CitySites(chunkX,chunkZ,GetBaseSites(chunkX,chunkZ));
        if(IsCityChunk(chunkX,chunkZ)&&NeonDowntownPlan.Enabled)
            NeonDowntownPlan.AddSites(sites,chunkX,chunkZ);
        return sites;
    }

    // Main's base-inventory API stays free of downtown additions. The original
    // source records remain available for stable-ID/palette replay.
    public static List<BuildingSite> GetBaseSites(int chunkX,int chunkZ)=>GetOriginalSites(chunkX,chunkZ);
    public static List<BuildingSite> GetOriginalSites(int chunkX,int chunkZ)
    {
        var result = new List<BuildingSite>();
        if (!IsCityChunk(chunkX, chunkZ)) return result;
        float tileX = -5000f + 1000f * chunkX;
        float tileZ = -5000f + 1000f * chunkZ;
        var roads = NeonOpenWorldRoads.GetMapRoadSurfaces();
        for (int bz = 0; bz < 4; bz++) for (int bx = 0; bx < 4; bx++)
        {
            float x = tileX + bx * 250f, z = tileZ + bz * 250f;
            int blockX = Mathf.FloorToInt(x / 250f), blockZ = Mathf.FloorToInt(z / 250f);
            for (int lot = 0; lot < 8; lot++)
            {
                float cx, cz, width, depth; Vector2 front;
                if (lot < 2) { cx = x + (lot == 0 ? 75f : 175f); cz = z + 45f; width = 60f; depth = 28f; front = Vector2.down; }
                else if (lot < 4) { cx = x + (lot == 2 ? 75f : 175f); cz = z + 205f; width = 60f; depth = 28f; front = Vector2.up; }
                else if (lot < 6) { cx = x + 45f; cz = z + (lot == 4 ? 90f : 160f); width = 28f; depth = 36f; front = Vector2.left; }
                else { cx = x + 205f; cz = z + (lot == 6 ? 90f : 160f); width = 28f; depth = 36f; front = Vector2.right; }
                // Bring only the four showcase blocks closer to their streets.
                // Their nearest facade remains at least 20 m from the road
                // center, clear of the 20 m avenues and their sidewalks.
                if (x >= 0f && x < 500f && z >= 0f && z < 500f)
                {
                    if (lot < 2) cz = z + 34f;
                    else if (lot < 4) cz = z + 216f;
                    else if (lot < 6) cx = x + 34f;
                    else cx = x + 216f;
                }
                if (cx - width * .5f < 150f && cx + width * .5f > -150f &&
                    cz - depth * .5f < 150f && cz + depth * .5f > -150f) continue;
                // Stable selection avoids altering other blocks during regeneration.
                int seed = unchecked((blockX + 9) * 73856093 ^ (blockZ + 9) * 19349663 ^ (lot + 1) * 83492791);
                var random = new System.Random(seed);
                BuildingKind kind = (BuildingKind)random.Next(0, 9);
                float height;
                switch (kind)
                {
                    case BuildingKind.Apartments: height = 15f + random.Next(4) * 3f; break;
                    case BuildingKind.Office: height = 27f + random.Next(5) * 5f; break;
                    case BuildingKind.Tower: height = 62f + random.Next(5) * 9f; break;
                    case BuildingKind.Shop: height = 8f + random.Next(2) * 3f; break;
                    case BuildingKind.Workshop: height = 7f + random.Next(2) * 3f; break;
                    case BuildingKind.Warehouse: height = 10f + random.Next(2) * 3f; break;
                    case BuildingKind.ParkingGarage: height = 18f + random.Next(3) * 4f; break;
                    case BuildingKind.FuelStation: height = 7f; break;
                    default: height = 12f + random.Next(4) * 3f; break;
                }
                bool districtFrontage = IsDistrictBlock(x, z) &&
                    lot == (x < 0f ? 6 : 4) && kind != BuildingKind.FuelStation;
                result.Add(new BuildingSite
                {
                    center = new Vector2(cx, cz), width = width, depth = depth, height = height,
                    kind = kind, front = front, districtFrontage = districtFrontage
                });
            }
            if (IsDistrictBlock(x, z)) AddCourtyardBuilding(result, roads, x, z, blockX, blockZ);
        }
        result.RemoveAll(site => NeonFontanellesHouse.OriginalReservedPlot.Overlaps(new Rect(site.center - new Vector2(site.width, site.depth) * .5f, new Vector2(site.width, site.depth))));
        for(int i=0;i<result.Count;i++)
        {
            var s=result[i];s.sourceId="city:"+chunkX+":"+chunkZ+":site:"+i;
            s.styleCenter=s.center;s.styleFront=s.front;s.styleSize=new Vector2(s.width,s.depth);result[i]=s;
        }
        return result;
    }

    private static void AddCourtyardBuilding(List<BuildingSite> sites, List<Rect> roads,
        float x, float z, int blockX, int blockZ)
    {
        int variant = (blockX * 13 + blockZ * 7) & 3;
        float width = variant % 2 == 0 ? 32f : 38f;
        float depth = variant < 2 ? 23f : 26f;
        var position = new Vector2(x + (variant % 2 == 0 ? 86f : 164f), z + 125f);
        var size = new Vector2(width, depth);
        var lot = new Rect(position - size * .5f, size);
        if (!ClearDistrictPlot(lot, roads, 6f)) return;
        foreach (BuildingSite other in sites)
        {
            var reserved = new Vector2(other.width + 12f, other.depth + 12f);
            if (lot.Overlaps(new Rect(other.center - reserved * .5f, reserved))) return;
        }
        sites.Add(new BuildingSite
        {
            center = position, width = width, depth = depth, height = 9.5f + 3f * variant,
            kind = variant == 1 ? BuildingKind.Commercial : BuildingKind.Apartments,
            front = variant % 2 == 0 ? Vector2.right : Vector2.left
        });
    }

    internal static bool ClearDistrictPlot(Rect plot, List<Rect> roads, float setback)
    {
        if (plot.Overlaps(WorkshopReserve)) return false;
        Rect buffer = Rect.MinMaxRect(plot.xMin - setback, plot.yMin - setback, plot.xMax + setback, plot.yMax + setback);
        foreach (Rect road in roads)
            if (buffer.Overlaps(road)) return false;
        return true;
    }

    public static GameObject Build(Transform parent, int chunkX, int chunkZ, Material brick, Material concrete, Material glass, Material dark, Material accent)
    {
        GameObject result = null;
        IEnumerator work = BuildCore(parent, chunkX, chunkZ, brick, concrete, glass, dark, accent, value => result = value);
        try { while (work.MoveNext()) { } }
        finally { (work as IDisposable)?.Dispose(); }
        return result;
    }

    // The streamer advances one step while its unpublished chunk is active,
    // then hides it between steps. The synchronous path consumes this same
    // iterator so site order, material batches and collision meshes agree.
    public static IEnumerator BuildIncremental(Transform parent, int chunkX, int chunkZ, Material brick, Material concrete, Material glass, Material dark, Material accent) =>
        BuildCore(parent, chunkX, chunkZ, brick, concrete, glass, dark, accent, null, true);

    private static IEnumerator BuildCore(Transform parent, int chunkX, int chunkZ, Material brick, Material concrete, Material glass, Material dark, Material accent, Action<GameObject> completed, bool deferVisualSwap = false)
    {
        if (!IsCityChunk(chunkX, chunkZ)) yield break;
        if (parent == null || brick == null || concrete == null || glass == null || dark == null || accent == null)
            throw new ArgumentNullException("City building parent and shared materials are required.");
        float x0 = -5000f + 1000f * chunkX, z0 = -5000f + 1000f * chunkZ;
        var root = new GameObject("City blocks " + chunkX + "," + chunkZ);
        root.transform.SetParent(parent, false);
        root.transform.position = new Vector3(x0, 0f, z0);
        Material brickFinish = NeonCity50.Enabled ? NeonCity40.Material("BrickRed") : null;
        Material stoneFinish = NeonCity50.Enabled ? NeonCity40.Material("PlasterCream") : null;
        float brickMetres = brickFinish != null ? 1f : 3f, stoneMetres = stoneFinish != null ? 1f : 3f;
        var masonry = new MeshBuilder(); var plaster = new MeshBuilder(); var window = new MeshBuilder();
        var trim = new MeshBuilder(); var highlights = new MeshBuilder();
        var detailedBrick = new MeshBuilder(brickMetres); var detailedConcrete = new MeshBuilder(stoneMetres);
        var detailedCollision = new MeshBuilder();
        List<BuildingSite> sites = GetSites(chunkX, chunkZ);
        int preparedSites = 0, featuredSites = 0;
        bool detailedArchitecture = NeonCity40.Enabled && NeonCity40.ArchitectureReady;
        foreach (BuildingSite site in sites)
        {
            bool replaceVisual = detailedArchitecture && NeonCity40Architecture.IsPilot(site);
            var visuals = new[] { masonry, plaster, window, trim, highlights, detailedBrick, detailedConcrete };
            foreach (var builder in visuals) builder.BeginSite();
            float x = site.center.x - x0, z = site.center.y - z0;
            float ground = OpenWorldLandscape.GroundHeight(site.center.x, site.center.y) - .08f;
            float h = site.height;
            bool stone = site.kind == BuildingKind.Office || site.kind == BuildingKind.Tower ||
                         site.kind == BuildingKind.ParkingGarage || site.kind == BuildingKind.FuelStation;
            var shell = stone ? plaster : masonry;
            if (IsDetailedSite(site))
            {
                // Preserve the original full-volume collider exactly; the visible
                // street-facing wall has actual apertures and recessed glazing.
                detailedCollision.Box(new Vector3(x, ground + h * .5f, z), new Vector3(site.width, h, site.depth));
                AddDetailedShell(stone ? detailedConcrete : detailedBrick, x, z, ground, site);
            }
            else shell.Box(new Vector3(x, ground + h * .5f, z), new Vector3(site.width, h, site.depth));
            // Distinct rooflines: broad cornices, equipment and recessed tower crowns.
            trim.Box(new Vector3(x, ground + h + .15f, z), new Vector3(site.width + .35f, .3f, site.depth + .35f));
            if (site.kind == BuildingKind.Tower || site.kind == BuildingKind.Office)
            {
                shell.Box(new Vector3(x, ground + h + 2f, z), new Vector3(site.width * .65f, 4f, site.depth * .65f));
                highlights.Box(new Vector3(x, ground + h + 4.05f, z), new Vector3(site.width * .65f, .1f, site.depth * .65f));
            }
            if (site.kind == BuildingKind.Warehouse || site.kind == BuildingKind.Workshop)
                trim.Box(new Vector3(x, ground + h + 1.5f, z), new Vector3(site.width * .25f, 3f, site.depth * .4f));
            AddWindows(window, x, z, ground, site);
            AddFrontDetails(trim, window, highlights, x, z, ground, site);
            AddApartmentBalconies(trim, x, z, ground, site);
            if (site.kind == BuildingKind.FuelStation)
                AddFuelCanopy(shell, trim, highlights, x, z, ground, site);
            if (replaceVisual)
            {
                foreach (var builder in visuals) builder.HideSiteVisual();
                NeonCity40Architecture.BuildSite(root.transform, site);
                featuredSites++;
            }
            preparedSites++;
            if (replaceVisual || preparedSites % 4 == 0) yield return null;
        }
        if (preparedSites % 4 != 0) yield return null;
        // Two batched collision meshes contain exactly the building shells, not
        // windows/trim or props; no collider is generated on any carriageway.
        Create(root.transform, "City brick buildings", masonry, brick, true);
        yield return null;
        Create(root.transform, "City concrete buildings", plaster, concrete, true);
        yield return null;
        CreateCollider(root.transform, "City detailed buildings collision", detailedCollision);
        yield return null;
        Create(root.transform, "City detailed brick facades", detailedBrick, brickFinish ?? brick, false, true);
        yield return null;
        Create(root.transform, "City detailed concrete facades", detailedConcrete, stoneFinish ?? concrete, false, true);
        yield return null;
        Create(root.transform, "City window glazing", window, NeonFacadeWindows.Get(glass), false, framedWindows: true);
        yield return null;
        Create(root.transform, "City roofs and entrances", trim, dark, false);
        yield return null;
        Create(root.transform, "City storefront accents", highlights, accent, false);
        yield return null;
        if (chunkX == 5 && chunkZ == 5)
        {
            NeonShowcaseDistrict.Build(root.transform, sites, concrete, dark, accent);
            yield return null;
            NeonPhase4StreetBlock.Build(root.transform, deferVisualSwap);
            yield return null;
        }
        if (detailedArchitecture && featuredSites > 0)
        {
            NeonCity40BuildingMesh.Combine(root.transform);
            yield return null;
            NeonShowcaseDistrict.BuildDistrictCourts(root.transform, sites);
        }
        if (NeonDowntownPlan.Enabled)
        {
            var downtown = NeonDowntownRealm.BuildIncremental(root.transform, chunkX, chunkZ, sites);
            try { while (downtown.MoveNext()) yield return downtown.Current; }
            finally { (downtown as IDisposable)?.Dispose(); }
        }
        Debug.Log($"CITY DISTRICTS: chunk {chunkX},{chunkZ}; buildings={sites.Count}; detailed facades={featuredSites}");
        completed?.Invoke(root);
    }

    // A shallow forecourt fits inside the road setback. The two posts are
    // part of the collidable shell; roof and pump-colour cues remain visual.
    private static void AddFuelCanopy(MeshBuilder shell, MeshBuilder trim, MeshBuilder accent,
        float x, float z, float ground, BuildingSite site)
    {
        bool frontOnX = Mathf.Abs(site.front.x) > .5f;
        float fx = x + site.front.x * (site.width * .5f + 3f);
        float fz = z + site.front.y * (site.depth * .5f + 3f);
        trim.Box(new Vector3(fx, ground + 5.5f, fz),
            frontOnX ? new Vector3(6f, .35f, 23f) : new Vector3(23f, .35f, 6f));
        accent.Box(new Vector3(fx + site.front.x * 2.9f, ground + 5.35f, fz + site.front.y * 2.9f),
            frontOnX ? new Vector3(.2f, .45f, 23f) : new Vector3(23f, .45f, .2f));
        for (int side = -1; side <= 1; side += 2)
        {
            float px = fx + site.front.x * 2.3f + (frontOnX ? 0f : side * 8f);
            float pz = fz + site.front.y * 2.3f + (frontOnX ? side * 8f : 0f);
            shell.Box(new Vector3(px, ground + 2.7f, pz), new Vector3(.45f, 5.4f, .45f));
            accent.Box(new Vector3(px - site.front.x * .6f, ground + .9f, pz - site.front.y * .6f),
                frontOnX ? new Vector3(.8f, 1.8f, 1.1f) : new Vector3(1.1f, 1.8f, .8f));
        }
    }

    // Focus the intervention on the workshop-side blocks and the 250 m crossing.
    private static bool IsDetailedSite(BuildingSite site) =>
        StyleCenter(site).x >= 0f && StyleCenter(site).x <= 350f && StyleCenter(site).y >= 0f && StyleCenter(site).y <= 350f;

    // Window rows are cut into the front wall; the other three walls and roof
    // are retained. Panels are combined by material, not one object per window.
    private static void AddDetailedShell(MeshBuilder shell, float x, float z, float ground, BuildingSite site)
    {
        const float thickness = .36f;
        float w = site.width, d = site.depth, h = site.height;
        bool xFace = Mathf.Abs(site.front.x) > .5f;
        float normal = xFace ? site.front.x : site.front.y;
        if (xFace)
        {
            shell.Box(new Vector3(x-normal*(w-thickness)*.5f, ground+h*.5f, z), new Vector3(thickness,h,d));
            shell.Box(new Vector3(x,ground+h*.5f,z-(d-thickness)*.5f),new Vector3(w,h,thickness));
            shell.Box(new Vector3(x,ground+h*.5f,z+(d-thickness)*.5f),new Vector3(w,h,thickness));
        }
        else
        {
            shell.Box(new Vector3(x,ground+h*.5f,z-normal*(d-thickness)*.5f),new Vector3(w,h,thickness));
            shell.Box(new Vector3(x-(w-thickness)*.5f,ground+h*.5f,z),new Vector3(thickness,h,d));
            shell.Box(new Vector3(x+(w-thickness)*.5f,ground+h*.5f,z),new Vector3(thickness,h,d));
        }
        shell.Box(new Vector3(x,ground+h-.08f,z),new Vector3(w,.16f,d));
        int floors = Mathf.Clamp(Mathf.FloorToInt((h - 2f) / 4f), 1, 12);
        if (site.kind == BuildingKind.Warehouse || site.kind == BuildingKind.FuelStation) floors = 1;
        Vector2 styleOrigin=StyleCenter(site);
        int style = (Mathf.RoundToInt(styleOrigin.x / 5f) + Mathf.RoundToInt(styleOrigin.y / 5f)) & 3;
        int cols = xFace ? Mathf.Clamp(Mathf.FloorToInt(d / 7f), 2, 5) : Mathf.Clamp(Mathf.FloorToInt(w / 7f), 2, 7);
        cols = xFace ? Mathf.Clamp(cols + (style == 2 ? -1 : style == 3 ? 1 : 0), 2, 6)
                     : Mathf.Clamp(cols + (style == 0 ? -2 : style == 1 ? 1 : 0), 2, 8);
        float span = xFace ? d : w, step = span / (cols + 1f);
        float floorStep = h / (floors + 1f), half = Mathf.Min(1.6f, step * .31f);
        float wh = Mathf.Min(2.6f, floorStep * .5f), previous = 0f;
        for (int row = 1; row <= floors; row++)
        {
            float low = row * floorStep - wh * .5f, high = row * floorStep + wh * .5f;
            FrontPanel(shell,x,z,ground,site,-span*.5f,span*.5f,previous,low,thickness);
            float edge = -span*.5f;
            for (int col = 1; col <= cols; col++)
            {
                float middle = -span*.5f + col * step;
                bool skipped = style == 2 && row > 1 && (col + row) % 5 == 0;
                if (skipped) continue;
                FrontPanel(shell,x,z,ground,site,edge,middle-half,low,high,thickness);
                edge = middle+half;
            }
            FrontPanel(shell,x,z,ground,site,edge,span*.5f,low,high,thickness);
            previous = high;
        }
        FrontPanel(shell,x,z,ground,site,-span*.5f,span*.5f,previous,h,thickness);
    }

    private static void FrontPanel(MeshBuilder shell,float x,float z,float ground,BuildingSite site,
        float start,float end,float bottom,float top,float thickness)
    {
        if (end <= start || top <= bottom) return;
        bool xFace = Mathf.Abs(site.front.x) > .5f;
        float along = (start + end) * .5f;
        Vector3 center = xFace
            ? new Vector3(x + site.front.x * (site.width-thickness)*.5f, ground+(bottom+top)*.5f,z+along)
            : new Vector3(x+along,ground+(bottom+top)*.5f,z+site.front.y*(site.depth-thickness)*.5f);
        shell.Box(center,xFace ? new Vector3(thickness,top-bottom,end-start) : new Vector3(end-start,top-bottom,thickness));
    }

    private static void AddWindows(MeshBuilder windows, float x, float z, float ground, BuildingSite site)
    {
        int floors = Mathf.Clamp(Mathf.FloorToInt((site.height - 2f) / 4f), 1, 12);
        if (site.kind == BuildingKind.Warehouse || site.kind == BuildingKind.FuelStation) floors = 1;
        int nx = Mathf.Clamp(Mathf.FloorToInt(site.width / 7f), 2, 7);
        int nz = Mathf.Clamp(Mathf.FloorToInt(site.depth / 7f), 2, 5);
        // Vary only the 500 m showcase facades; no building footprints or
        // neighbouring districts change. Window patterns stay deterministic.
        Vector2 styleOrigin=StyleCenter(site);
        bool showcase = styleOrigin.x >= 0f && styleOrigin.x < 500f && styleOrigin.y >= 0f && styleOrigin.y < 500f;
        int facadeStyle = (Mathf.RoundToInt(styleOrigin.x / 5f) + Mathf.RoundToInt(styleOrigin.y / 5f)) & 3;
        if (showcase)
        {
            nx = Mathf.Clamp(nx + (facadeStyle == 0 ? -2 : facadeStyle == 1 ? 1 : 0), 2, 8);
            nz = Mathf.Clamp(nz + (facadeStyle == 2 ? -1 : facadeStyle == 3 ? 1 : 0), 2, 6);
        }
        float floorStep = site.height / (floors + 1f);
        float wh = Mathf.Min(2.6f, floorStep * .5f);
        for (int f = 1; f <= floors; f++)
        {
            float y = ground + f * floorStep;
            for (int col = 1; col <= nx; col++)
            {
                if (showcase && facadeStyle == 2 && f > 1 && (col + f) % 5 == 0) continue;
                float step = site.width / (nx + 1f), cx = x - site.width * .5f + col * step;
                float half = Mathf.Min(1.6f, step * .31f);
                windows.WindowSouth(cx, y, z - site.depth * .5f + (IsDetailedSite(site) && site.front.y < 0 ? .14f : -.055f), half, wh * .5f);
                windows.WindowNorth(cx, y, z + site.depth * .5f - (IsDetailedSite(site) && site.front.y > 0 ? .14f : -.055f), half, wh * .5f);
            }
            for (int col = 1; col <= nz; col++)
            {
                if (showcase && facadeStyle == 2 && f > 1 && (col + f) % 5 == 0) continue;
                float step = site.depth / (nz + 1f), cz = z - site.depth * .5f + col * step;
                float half = Mathf.Min(1.6f, step * .31f);
                windows.WindowWest(x - site.width * .5f + (IsDetailedSite(site) && site.front.x < 0 ? .14f : -.055f), y, cz, half, wh * .5f);
                windows.WindowEast(x + site.width * .5f - (IsDetailedSite(site) && site.front.x > 0 ? .14f : -.055f), y, cz, half, wh * .5f);
            }
        }
    }

    private static void AddFrontDetails(MeshBuilder trim, MeshBuilder windows, MeshBuilder accent, float x, float z, float ground, BuildingSite site)
    {
        float px = x + site.front.x * (site.width * .5f + .07f);
        float pz = z + site.front.y * (site.depth * .5f + .07f);
        bool frontOnX = Mathf.Abs(site.front.x) > .5f;
        bool commercial = site.kind == BuildingKind.Shop || site.kind == BuildingKind.FuelStation || site.kind == BuildingKind.Commercial;
        // Entrance and substantial shop windows face the street. Canopies and
        // signs stay inside the lot's 31-m road setback; no collider is added.
        Vector3 doorCenter = new Vector3(px, ground + 1.5f, pz);
        trim.Box(doorCenter, frontOnX ? new Vector3(.12f, 3f, 2.6f) : new Vector3(2.6f, 3f, .12f));
        float facadeSpan = frontOnX ? site.depth : site.width;
        if (commercial)
        {
            float half = Mathf.Min(9f, facadeSpan * .25f);
            float lateral = facadeSpan * .22f;
            if (!frontOnX)
            {
                float face = pz + site.front.y * .02f;
                if (site.front.y < 0) { windows.WindowSouth(x - lateral, ground + 2.2f, face, half * .5f, 1.5f); windows.WindowSouth(x + lateral, ground + 2.2f, face, half * .5f, 1.5f); }
                else { windows.WindowNorth(x - lateral, ground + 2.2f, face, half * .5f, 1.5f); windows.WindowNorth(x + lateral, ground + 2.2f, face, half * .5f, 1.5f); }
            }
            else
            {
                float face = px + site.front.x * .02f;
                if (site.front.x < 0) { windows.WindowWest(face, ground + 2.2f, z - lateral, half * .5f, 1.5f); windows.WindowWest(face, ground + 2.2f, z + lateral, half * .5f, 1.5f); }
                else { windows.WindowEast(face, ground + 2.2f, z - lateral, half * .5f, 1.5f); windows.WindowEast(face, ground + 2.2f, z + lateral, half * .5f, 1.5f); }
            }
            Vector3 canopy = new Vector3(px + site.front.x * .8f, ground + 4.3f, pz + site.front.y * .8f);
            trim.Box(canopy, frontOnX ? new Vector3(1.8f, .25f, facadeSpan * .75f) : new Vector3(facadeSpan * .75f, .25f, 1.8f));
            Vector3 sign = new Vector3(px + site.front.x * .12f, ground + 5.1f, pz + site.front.y * .12f);
            accent.Box(sign, frontOnX ? new Vector3(.12f, .55f, facadeSpan * .4f) : new Vector3(facadeSpan * .4f, .55f, .12f));
        }
        else if (site.kind == BuildingKind.ParkingGarage)
        {
            for (float y = 4f; y < site.height - 2f; y += 4f)
            {
                Vector3 stripe = new Vector3(px + site.front.x * .08f, ground + y, pz + site.front.y * .08f);
                trim.Box(stripe, frontOnX ? new Vector3(.12f, .25f, facadeSpan * .9f) : new Vector3(facadeSpan * .9f, .25f, .12f));
            }
        }
        else if (site.kind == BuildingKind.Workshop || site.kind == BuildingKind.Warehouse)
        {
            Vector3 bay = new Vector3(px + site.front.x * .04f, ground + 2.5f, pz + site.front.y * .04f);
            trim.Box(bay, frontOnX ? new Vector3(.15f, 5f, 8f) : new Vector3(8f, 5f, .15f));
        }
    }

    // The showcase district has its own detailed balconies. Elsewhere add
    // simple, batched balcony plates and rails to street-facing apartments.
    // They are visual only and stay within the existing street setbacks.
    private static void AddApartmentBalconies(MeshBuilder trim, float x, float z, float ground, BuildingSite site)
    {
        if (site.kind != BuildingKind.Apartments ||
            (StyleCenter(site).x >= 0f && StyleCenter(site).x < 500f && StyleCenter(site).y >= 0f && StyleCenter(site).y < 500f)) return;
        bool frontOnX = Mathf.Abs(site.front.x) > .5f;
        float span = frontOnX ? site.depth : site.width;
        int columns = frontOnX ? Mathf.Clamp(Mathf.FloorToInt(span / 7f), 2, 5)
                               : Mathf.Clamp(Mathf.FloorToInt(span / 7f), 2, 7);
        int floors = Mathf.Clamp(Mathf.FloorToInt((site.height - 2f) / 4f), 1, 12);
        float floorStep = site.height / (floors + 1f);
        float windowHeight = Mathf.Min(2.6f, floorStep * .5f);
        float facadeX = x + site.front.x * site.width * .5f;
        float facadeZ = z + site.front.y * site.depth * .5f;
        float step = span / (columns + 1f);
        float width = Mathf.Min(3.8f, step * .72f);
        for (int floor = 1; floor <= floors; floor++)
        for (int column = 1; column <= columns; column += 2)
        {
            float along = -span * .5f + column * step;
            float bx = facadeX + (frontOnX ? 0f : along);
            float bz = facadeZ + (frontOnX ? along : 0f);
            float y = ground + floor * floorStep - windowHeight * .5f - .12f;
            trim.Box(new Vector3(bx + site.front.x * .65f, y, bz + site.front.y * .65f),
                frontOnX ? new Vector3(1.3f, .18f, width) : new Vector3(width, .18f, 1.3f));
            trim.Box(new Vector3(bx + site.front.x * 1.25f, y + .95f, bz + site.front.y * 1.25f),
                frontOnX ? new Vector3(.08f, .08f, width) : new Vector3(width, .08f, .08f));
            for (int side = -1; side <= 1; side += 2)
            {
                float px = bx + site.front.x * 1.25f + (frontOnX ? 0f : side * width * .48f);
                float pz = bz + site.front.y * 1.25f + (frontOnX ? side * width * .48f : 0f);
                trim.Box(new Vector3(px, y + .48f, pz), new Vector3(.08f, .96f, .08f));
            }
        }
    }

    private static void CreateCollider(Transform parent, string name, MeshBuilder builder)
    {
        if (builder.VertexCount == 0) return;
        Mesh mesh = builder.Build(name);
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.AddComponent<MeshCollider>().sharedMesh = mesh;
        go.AddComponent<OpenWorldGeneratedMesh>().mesh = mesh;
    }

    private static void Create(Transform parent, string name, MeshBuilder builder, Material material, bool collision, bool castShadows = false, bool framedWindows = false)
    {
        if (builder.VertexCount == 0) return;
        Mesh mesh = builder.Build(name);
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        Mesh visual = builder.HasHiddenVisuals ? builder.BuildVisual(name + " visible") : mesh;
        if (framedWindows) builder.PrepareWindows(visual, parent.position);
        go.AddComponent<MeshFilter>().sharedMesh = visual;
        var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
        if (collision) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        else if (!castShadows) renderer.shadowCastingMode = ShadowCastingMode.Off;
        go.AddComponent<OpenWorldGeneratedMesh>().mesh = mesh;
        if (visual != mesh) go.AddComponent<OpenWorldGeneratedMesh>().mesh = visual;
    }

    private sealed class MeshBuilder
    {
        private readonly List<Vector3> v = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<int> t = new List<int>();
        private readonly HashSet<int> hiddenTriangles = new HashSet<int>();
        private int siteStart;
        private readonly float metresPerTile;
        public MeshBuilder(float metresPerTile = 3f) { this.metresPerTile = metresPerTile; }
        public int VertexCount => v.Count;
        public bool HasHiddenVisuals => hiddenTriangles.Count != 0;
        public void BeginSite() => siteStart = t.Count;
        public void HideSiteVisual() { for (int i = siteStart; i < t.Count; i += 3) hiddenTriangles.Add(i); }
        public void PrepareWindows(Mesh mesh, Vector3 origin) => NeonFacadeWindows.ApplyCoordinates(mesh, v, origin);
        public Mesh BuildVisual(string name)
        {
            var indices = new List<int>();
            for (int i = 0; i < t.Count; i += 3) if (!hiddenTriangles.Contains(i))
            { indices.Add(t[i]); indices.Add(t[i+1]); indices.Add(t[i+2]); }
            var mesh = new Mesh { name = name, indexFormat = v.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds(); return mesh;
        }
        public void Box(Vector3 center, Vector3 size)
        {
            Vector3 h = size * .5f;
            Vector3[] p = { new Vector3(-h.x,-h.y,-h.z),new Vector3(h.x,-h.y,-h.z),new Vector3(h.x,-h.y,h.z),new Vector3(-h.x,-h.y,h.z),new Vector3(-h.x,h.y,-h.z),new Vector3(h.x,h.y,-h.z),new Vector3(h.x,h.y,h.z),new Vector3(-h.x,h.y,h.z) };
            int[,] faces = { {0,3,2,1}, {4,5,6,7}, {0,1,5,4}, {1,2,6,5}, {2,3,7,6}, {3,0,4,7} };
            for (int f = 0; f < 6; f++)
            {
                Vector3 a = p[faces[f,0]], b = p[faces[f,1]], c = p[faces[f,2]];
                Vector3 n = Vector3.Cross(c-a,b-a).normalized;
                Vector3 u = Mathf.Abs(n.y) > .5f || Mathf.Abs(n.z) > .5f ? Vector3.right : Vector3.forward;
                Vector3 w = Mathf.Abs(n.y) > .5f ? Vector3.forward : Vector3.up;
                int first = v.Count;
                for (int i=0; i<4; i++) { Vector3 point = center+p[faces[f,i]]; v.Add(point); uv.Add(new Vector2(Vector3.Dot(point,u), Vector3.Dot(point,w)) / metresPerTile); }
                t.Add(first); t.Add(first+2); t.Add(first+1); t.Add(first); t.Add(first+3); t.Add(first+2);
            }
        }
        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int first=v.Count; v.Add(a);v.Add(b);v.Add(c);v.Add(d);
            uv.Add(Vector2.zero); uv.Add(Vector2.up); uv.Add(Vector2.one); uv.Add(Vector2.right);
            t.Add(first);t.Add(first+1);t.Add(first+2);t.Add(first);t.Add(first+2);t.Add(first+3);
        }
        public void WindowSouth(float x,float y,float z,float hw,float hh) => Quad(new Vector3(x-hw,y-hh,z),new Vector3(x-hw,y+hh,z),new Vector3(x+hw,y+hh,z),new Vector3(x+hw,y-hh,z));
        public void WindowNorth(float x,float y,float z,float hw,float hh) => Quad(new Vector3(x+hw,y-hh,z),new Vector3(x+hw,y+hh,z),new Vector3(x-hw,y+hh,z),new Vector3(x-hw,y-hh,z));
        public void WindowEast(float x,float y,float z,float hw,float hh) => Quad(new Vector3(x,y-hh,z-hw),new Vector3(x,y+hh,z-hw),new Vector3(x,y+hh,z+hw),new Vector3(x,y-hh,z+hw));
        public void WindowWest(float x,float y,float z,float hw,float hh) => Quad(new Vector3(x,y-hh,z+hw),new Vector3(x,y+hh,z+hw),new Vector3(x,y+hh,z-hw),new Vector3(x,y-hh,z-hw));
        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = v.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetUVs(0,uv); mesh.SetTriangles(t,0); mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds(); return mesh;
        }
    }
}
