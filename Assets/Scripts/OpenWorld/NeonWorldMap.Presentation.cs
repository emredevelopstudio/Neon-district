using System.Collections.Generic;
using UnityEngine;

public sealed partial class NeonWorldMap
{
    private sealed class MapPlace
    {
        internal string id, name, description, area;
        internal NeonMapCategory kind;
        internal Vector2 position, target;
        internal Vector3? circuit;
        internal NeonFastTravelPoints.Point travel;
        internal NeonVehicleClassRecommendation recommendation;
        internal bool Available => travel == null || travel.Unlocked;
    }
    private sealed class MapGroup
    {
        internal Vector2 screen;
        internal readonly List<int> items = new List<int>(8);
    }
    private readonly List<MapPlace> mapPlaces = new List<MapPlace>(32);
    private readonly List<MapGroup> markerGroups = new List<MapGroup>(32);
    private readonly Dictionary<Vector2Int, int> markerGrid = new Dictionary<Vector2Int, int>(64);
    private readonly bool[] visibleCategories = { true, true, true, true, true, true, true, true, true, true, true };
    private readonly int[] categoryCounts = new int[11];
    private int activeGroups, selectedPlace = -1, selectedGroup = -1;
    private Vector2 placesScroll;
    private NeonMapMarkerView markerView;
    private NeonMapMarkerConfig markerConfig;
    private GUIStyle cardTitle, cardBody, eyebrow, countStyle, filterStyle;
    private int stylesWidth, stylesHeight;
    private bool zoomAnimating;
    private float zoomTarget, zoomSpeed;
    private Vector2 zoomCenter, zoomCenterSpeed;
    private static float MapScale => Mathf.Max(.4f, Mathf.Min(Screen.width / 1920f, Screen.height / 1080f));

    // The map is opaque. Keep the gameplay camera and streaming view alive,
    // while avoiding a hidden 3D world render. Never change quality settings.
    private Camera mapSceneCamera;
    private int mapSceneMask;
    private readonly bool keepMapSceneRendering = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-map-keep-world-rendering") >= 0;
    private void SyncMapSceneRendering()
    {
        if (!IsOpen || traveling || drawFailed || geometry == null || keepMapSceneRendering)
        { RestoreMapSceneRendering(); return; }
        Camera current = Camera.main;
        if (mapSceneCamera != null && mapSceneCamera != current) RestoreMapSceneRendering();
        if (mapSceneCamera == null && current != null)
        { mapSceneCamera = current; mapSceneMask = current.cullingMask; current.cullingMask = 0; }
    }
    private void RestoreMapSceneRendering()
    {
        if (mapSceneCamera != null) mapSceneCamera.cullingMask = mapSceneMask;
        mapSceneCamera = null;
    }
    // Used by the infocard and acceptance fixture. Road points inherit the
    // selected bridge/deck level; authored places use their ground entrance.
    private void PlanMapPlaceRoute(MapPlace place, NeonFastTravelPoints.Point roadPoint)
    {
        if (place == null && roadPoint == null) return;
        if ((roadPoint ?? place?.travel)?.Id == NeonFastTravelPoints.SuzukaId) RouteToCircuit(NeonSuzukaCircuit.Entrance);
        else if (place != null && place.circuit.HasValue) RouteToCircuit(place.circuit.Value);
        else
        {
            if (roadPoint == null) WaypointLevel = NeonGpsRoute.TargetLevel.Ground;
            SetWaypoint(roadPoint != null ? MapTravelGpsTarget(roadPoint) : place.target);
            fastTravelMode = false; selectedTravelPoint = -1; selectedRoadTravelPoint = null; roadTravelClick = null; travelNotice = null;
        }
    }

    internal void PrepareDrivingOverlay()
    {
        if (geometry == null || material == null || (miniDisc != null && markerConfig != null)) return;
        var started = Time.realtimeSinceStartupAsDouble;
        EnsureMiniTextures();
        EnsurePresentation();
        PrepareMapLook();
        Debug.Log($"DRIVING MAP READY: places={mapPlaces.Count}; categories={markerConfig.categories.Length}; ms={(Time.realtimeSinceStartupAsDouble - started) * 1000:F1}");
    }

    private void EnsurePresentation()
    {
        if (markerConfig != null) return;
        var config = Resources.Load<NeonMapMarkerConfig>("NeonMap/MarkerConfig");
        GameObject prefab = Resources.Load<GameObject>("NeonMap/MapMarker");
        if (prefab == null || config == null) throw new System.InvalidOperationException("Map marker prefab/catalogue missing");
        BuildMapPlaces();
        foreach (var entry in config.categories) icons.Get(entry.icon);
        markerView = Instantiate(prefab, transform).GetComponent<NeonMapMarkerView>();
        markerView.name = "Shared IMGUI map marker renderer";
        markerConfig = config;
    }
    // Use the authored doorway/driveway and the existing directed lane data.
    // Building centres can be beyond GPS's deliberately strict 12 m snap radius.
    private static Vector2 MapTravelGpsTarget(NeonFastTravelPoints.Point point)
    {
        // Navigation uses the existing public access, while Travel keeps its authored arrival pose.
        if (point.Id == "workshop") return Position(NeonTuningWorkshop.BayCenter);
        if (point.Id == NeonFastTravelPoints.SuzukaId) return Position(NeonSuzukaCircuit.Entrance);
        return Position(point.Position);
    }
    private static Vector2 MapRoadEntrance(Vector3 entrance)
    {
        Vector2 point = Position(entrance);
        return NeonRoadFastTravel.TrySelect(point, NeonGpsRoute.TargetLevel.Ground, 40, out var arrival, out _)
            ? Position(arrival.Position) : point;
    }
    private void BuildMapPlaces()
    {
        mapPlaces.Clear();
        var identities = new Dictionary<string, MapPlace>(32);
        Vector2 villaEntrance = MapRoadEntrance(NeonVillaExterior.EntranceCenter);
        Add("home", "Villa / Spielerhaus", "Dein Spielerhaus mit direktem Zugang zur Garage.", NeonMapCategory.Home,
            Position(NeonVillaExterior.EntranceCenter), villaEntrance);
        Add("meditation", "Meditation Villa", "Zweites Spielerhaus mit Aquarium und eigener Garage.", NeonMapCategory.Home,
            Position(NeonMeditationVilla.Origin), MapRoadEntrance(NeonMeditationVilla.Point(new Vector3(0, .8f, -21))));
        Add("stadtblick-immobilien", "Stadtblick Immobilien", "Besichtigung und Hauskauf bei Lea am Vorplatz der Villa.",
            NeonMapCategory.Home, Position(NeonPropertyBroker.Position), MapRoadEntrance(NeonPropertyBroker.Position));
        Add(NeonFontanellesHouse.PropertyId, "Fontanelles House", "Apartment mit zwei Fahrzeugplätzen. Zufahrt über die westliche Wohnstraße.", NeonMapCategory.Home,
            Position(NeonFontanellesHouse.Origin), Position(NeonFontanellesHouse.GpsEntrance));
        Add("fontanelles-terrasse", NeonFontanellesLookout.PlaceName, "Aussichtspunkt zu Fuß. Das GPS führt zum Halteplatz am Boulevard.", NeonMapCategory.Place,
            Position(NeonFontanellesLookout.Lookout), Position(NeonFontanellesLookout.ReturnBay));
        Add("garage", "Spielergarage", "Deine Fahrzeuge und die Ausfahrt in die offene Welt.", NeonMapCategory.Garage, geometry.Garage, villaEntrance);
        Add("tuning", "Tuningwerkstatt", "Werkstatt für die vorhandenen Fahrzeug-Upgrades und die Abstimmung deines Autos.", NeonMapCategory.Tuning, geometry.Workshop, geometry.Workshop);
        Race("ridge", "Neon Ridge Raceway", NeonRidgeEntrance.Center, "Zufahrt zur Neon Ridge Raceway. Die Rennwahl bleibt am bestehenden Streckeneingang verfügbar.");
        Race("ring", "Neon Ring Circuit", NeonRingCircuit.Entrance, "Grand-Prix-Rennstrecke mit eigener Zufahrt. Route zum vorhandenen Streckeneingang planen.");
        Race("suzuka", "Suzuka Circuit", NeonSuzukaCircuit.Entrance, "Vorhandene Rennstrecke mit GPS-Zufahrt und Schnellreise zur Startaufstellung.");
        var market = NeonUsedCarMarket.Lot;
        if (market != null) Add(market.id, market.name, market.description, NeonMapCategory.Dealer,
            Position(market.At(0, 18)), Position(market.road));
        foreach (var site in NeonDestinations.All)
        {
            NeonMapCategory kind = site.Use == NeonDestinations.Purpose.Dealer ? NeonMapCategory.Dealer :
                site.Use == NeonDestinations.Purpose.Drift ? NeonMapCategory.Harbor : NeonMapCategory.Event;
            Add(site.Id, NeonMeetingPresentation.TitleFor(site), site.Use == NeonDestinations.Purpose.Dealer ? "Fahrzeughändler mit dem vorhandenen Fahrzeugangebot. Verkäufer: " + site.Seller + "." :
                site.Use == NeonDestinations.Purpose.Drift ? "90-Sekunden-Driftlauf und freies Üben. In der Driftfläche anhalten und das Menü per Interaktion öffnen." :
                "Treffpunkt am Midnight Yard für Fahrzeuge und freie Fahrt.", kind, site.GpsTarget, site.GpsTarget);
        }
        foreach (var point in NeonFastTravelPoints.All)
        {
            var place = Add("travel:" + point.Id, point.Name, "Schnellreisepunkt. Neue Punkte werden beim Besuch entdeckt.",
                NeonMapCategory.FastTravel, TravelMarkerPosition(point), MapTravelGpsTarget(point));
            place.travel = point;
        }
        var sprints = NeonCitySprintData.Current?.routes;
        if (sprints != null)
            foreach (var route in sprints)
                Add("sprint:" + route.id, route.name,
                    $"{route.description} {(route.Length / 1000f):0.00} km · Bronze {route.bronze.seconds:0} s · Silber {route.silver.seconds:0} s · Gold {route.gold.seconds:0} s. Am Start anhalten und interagieren.",
                    NeonMapCategory.Event, route.Staging, route.Staging).recommendation = new NeonVehicleClassRecommendation(route.recommendedClass);
        for (int i = 0; i < categoryCounts.Length; i++) categoryCounts[i] = 0;
        foreach (var place in mapPlaces) { categoryCounts[(int)place.kind]++; place.area = PlanAreaName(place.position); }
        MapPlace Add(string id, string name, string description, NeonMapCategory kind, Vector2 position, Vector2 target)
        {
            if (identities.TryGetValue(id, out MapPlace existing)) return existing;
            var place = new MapPlace { id = id, name = name, description = description, kind = kind, position = position, target = target };
            identities.Add(id, place); mapPlaces.Add(place); return place;
        }
        void Race(string id, string name, Vector3 entrance, string description)
        {
            Add(id, name, description, NeonMapCategory.Race, Position(entrance), Position(entrance)).circuit = entrance;
        }
    }
    private static Rect PresentationViewport(Rect panel, out float rightWidth)
    {
        float s = MapScale;
        rightWidth = 322 * s;
        // Leaves room for the kilometre scales left of and below the map.
        // Whole pixels keep the cached map picture and the markers in register.
        return new Rect(Mathf.Round(panel.x + 312 * s), Mathf.Round(panel.y + 112 * s), Mathf.Round(panel.width - 656 * s), Mathf.Round(panel.height - 214 * s));
    }
    private void EnsurePresentationStyles()
    {
        if (cardTitle != null && stylesWidth == Screen.width && stylesHeight == Screen.height) return;
        NeonGarageMenuTheme.Initialize();
        stylesWidth = Screen.width; stylesHeight = Screen.height;
        float s = MapScale;
        cardTitle = new GUIStyle(NeonGarageMenuTheme.Heading) { fontSize = Mathf.RoundToInt(27 * s), wordWrap = true, alignment = TextAnchor.UpperLeft };
        cardBody = new GUIStyle(NeonGarageMenuTheme.Body) { fontSize = Mathf.RoundToInt(16 * s), wordWrap = true, alignment = TextAnchor.UpperLeft };
        eyebrow = new GUIStyle(NeonGarageMenuTheme.Small) { fontSize = Mathf.RoundToInt(13 * s), normal = { textColor = NeonGarageMenuTheme.Accent } };
        filterStyle = new GUIStyle(NeonGarageMenuTheme.Body) { fontSize = Mathf.RoundToInt(16 * s) };
        countStyle = new GUIStyle(filterStyle) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { textColor = NeonGarageMenuTheme.Paper } };
        mapButton.font = NeonGarageMenuTheme.Body.font; mapButton.fontSize = Mathf.RoundToInt(15 * s);
        mapTitle.font = NeonGarageMenuTheme.Heading.font; mapTitle.fontSize = Mathf.RoundToInt(32 * s);
        mapTitle.normal.textColor = NeonGarageMenuTheme.Ink;
        label.font = small.font = NeonGarageMenuTheme.Body.font;
        label.padding = new RectOffset(0, 0, 0, 0); small.padding = new RectOffset(0, 0, 0, 0);
        label.fontSize = Mathf.RoundToInt(17 * s); small.fontSize = Mathf.RoundToInt(14 * s);
        label.normal.textColor = NeonGarageMenuTheme.Ink; small.normal.textColor = NeonGarageMenuTheme.Muted;
        overviewLabel.font = planMajorLabel.font = NeonGarageMenuTheme.Body.font;
        overviewLabel.fontSize = Mathf.RoundToInt(13 * s); planMajorLabel.fontSize = Mathf.RoundToInt(17 * s);
    }
    private void DrawPresentation()
    {
        EnsurePresentation(); EnsurePresentationStyles();
        float s = MapScale;
        Rect panel = LargeMapPanel(), map = LargeMapViewport(panel, out _);
        NeonGarageMenuTheme.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(.016f, .032f, .040f, 1));
        NeonGarageMenuTheme.Fill(panel, NeonGarageMenuTheme.Paper);
        Rect R(float x, float y, float w, float h) => new Rect(panel.x + x * s, panel.y + y * s, w * s, h * s);
        NeonGarageMenuTheme.Fill(R(22, 20, 4, 23), NeonGarageMenuTheme.Accent);
        GUI.Label(R(40, 14, 300, 30), "N E O N   D I S T R I C T", eyebrow);
        GUI.Label(R(22, 49, 330, 44), "WELTKARTE", mapTitle);
        GUI.Label(R(280, 59, 400, 28), "OPEN WORLD   /   GPS & REISEZIELE", small);
        float topY = panel.y + 43 * s;
        if (MapButton(new Rect(panel.xMax - 558 * s, topY, 150 * s, 38 * s), "Gesamte Karte")) FitWorld(map);
        if (MapButton(new Rect(panel.xMax - 398 * s, topY, 162 * s, 38 * s), "Spieler  [C]")) { center = Position(car.transform.position); zoomAnimating = false; }
        if (MapButton(new Rect(panel.xMax - 226 * s, topY, 152 * s, 38 * s), "Schnellreise", fastTravelMode))
        { fastTravelMode = !fastTravelMode; selectedPlace = -1; selectedTravelPoint = -1; selectedRoadTravelPoint = null; roadTravelClick = null; travelNotice = null; }
        if (MapButton(new Rect(panel.xMax - 64 * s, topY, 42 * s, 38 * s), "×")) CloseMap();
        NeonGarageMenuTheme.Rule(panel.x + 22 * s, panel.y + 98 * s, panel.width - 44 * s);
        LayoutMarkerGroups(map);
        Rect zoomIn = new Rect(map.xMax - 50 * s, map.y + 16 * s, 34 * s, 34 * s);
        Rect zoomOut = new Rect(zoomIn.x, zoomIn.yMax + 6 * s, 34 * s, 34 * s);
        bool onControls = zoomIn.Contains(Event.current.mousePosition) || zoomOut.Contains(Event.current.mousePosition);
        if (!onControls || dragging) HandleMapInput(map);
        DrawMap(map, center, worldSpan, true);
        if (PlanReady) DrawPlanAxes(map);
        if (MapButton(zoomIn, "+")) ZoomAt(map.center, map, .72f);
        if (MapButton(zoomOut, "−")) ZoomAt(map.center, map, 1.38f);
        DrawFilters(panel, map);
        DrawPlaceCard(panel, map);
        DrawMapStatus(panel, map);
    }
    private void DrawFilters(Rect panel, Rect map)
    {
        float s = MapScale, x = panel.x + 22 * s, width = 232 * s, y = map.y;
        GUI.Label(new Rect(x, y, width, 26 * s), "KARTENFILTER", label);
        if (MapButton(new Rect(x, y + 36 * s, 111 * s, 30 * s), "Alle ein")) SetFilters(true);
        if (MapButton(new Rect(x + 121 * s, y + 36 * s, 111 * s, 30 * s), "Alle aus")) SetFilters(false);
        y += 82 * s;
        for (int k = 0; k <= (int)NeonMapCategory.Place; k++)
        {
            var entry = markerConfig.Get((NeonMapCategory)k);
            Rect row = new Rect(x, y, width, 38 * s);
            bool active = visibleCategories[k];
            if (GUI.Button(row, GUIContent.none, GUIStyle.none))
            { visibleCategories[k] = !active; selectedGroup = -1; if (selectedPlace >= 0 && !visibleCategories[(int)mapPlaces[selectedPlace].kind]) selectedPlace = -1; }
            if (active) NeonGarageMenuTheme.Fill(row, new Color(.085f, .155f, .17f));
            GUI.color = active ? Color.white : new Color(1, 1, 1, .34f);
            GUI.DrawTexture(new Rect(x + 5 * s, y + 3 * s, 32 * s, 32 * s), icons.Get(entry.icon)); GUI.color = Color.white;
            GUI.Label(new Rect(x + 47 * s, y, 164 * s, 38 * s), entry.title, filterStyle);
            NeonGarageMenuTheme.Fill(new Rect(row.xMax - 14 * s, y + 15 * s, 7 * s, 7 * s), active ? NeonGarageMenuTheme.Accent : NeonGarageMenuTheme.Line);
            y += 41 * s;
        }
        y += 8 * s;
        GUI.Label(new Rect(x, y, width, 26 * s), "LEGENDE", label); y += 30 * s;
        Legend("PLAYER", "Deine Position / Fahrtrichtung");
        Legend("W", "Dein Wegpunkt");
        if (PlanReady)
        {
            var look = MapStyle;
            RoadKey(look.motorway, "A7 · Autobahn", 5);
            RoadKey(look.main, "Hauptstraße", 4);
            RoadKey(look.minor, "Nebenstraße", 3);
            RoadKey(look.residential, "Wohn- / Servicestraße", 2);
            RoadKey(look.track, "Rennstrecke", 4);
            LineKey(look.routeColor, "Aktive GPS-Route", 5, false);
            PairKey(look.land, look.forest, "Wiese / Wald, Park");
            PairKey(look.hills, look.hillTop, "Hügel / Höhenlagen");
            PairKey(look.shallowWater, look.water, "Küste / Wasser");
            PairKey(look.Zone("Innenstadt").ground, look.Zone("Innenstadt").building, "Innenstadt, Bebauung");
            PairKey(look.Zone("Industrie").ground, look.Zone("Industrie").building, "Hafen / Industrie");
        }
        else
        {
            LineKey(cartography != null && cartography.Ready ? new Color(.64f, .65f, .63f) : HighwayMapColor, "A7 · Autobahn", 3, false);
            LineKey(cartography != null && cartography.Ready ? new Color(.54f, .56f, .53f) : EastLinkMapColor, "Verbindungsstraßen", 3, false);
            LineKey(cartography != null && cartography.Ready ? new Color(.80f, .80f, .76f) : CircuitMapColor, "Rennstrecken / Kurbs", 3, false);
            LineKey(RouteMapColor, "Aktive GPS-Route", 3, false);
        }
        void Legend(string icon, string text)
        { GUI.DrawTexture(new Rect(x + 4 * s, y, 22 * s, 22 * s), icons.Get(icon)); GUI.Label(new Rect(x + 40 * s, y, width - 40 * s, 24 * s), text, small); y += 26 * s; }
        void LineKey(Color color, string text, float weight, bool dashed)
        {
            float h = Mathf.Max(1, weight * s), top = y + 12 * s - h * .5f;
            if (!dashed) NeonGarageMenuTheme.Fill(new Rect(x + 2 * s, top, 26 * s, h), color);
            else for (int d = 0; d < 3; d++) NeonGarageMenuTheme.Fill(new Rect(x + (2 + d * 9.5f) * s, top, 6 * s, h), color);
            GUI.Label(new Rect(x + 40 * s, y, width - 40 * s, 24 * s), text, small); y += 24 * s;
        }
        void RoadKey(NeonWorldMapStyleConfig.RoadStyle road, string text, float weight)
        {
            float h = Mathf.Max(1, weight * s), edge = Mathf.Max(1, 1.5f * s), top = y + 11 * s - h * .5f;
            NeonGarageMenuTheme.Fill(new Rect(x + 2 * s, top - edge, 26 * s, h + edge * 2), road.casing);
            NeonGarageMenuTheme.Fill(new Rect(x + 2 * s, top, 26 * s, h), road.fill);
            GUI.Label(new Rect(x + 40 * s, y, width - 40 * s, 22 * s), text, small); y += 22 * s;
        }
        void PairKey(Color first, Color second, string text)
        {
            NeonGarageMenuTheme.Fill(new Rect(x + 2 * s, y + 4 * s, 13 * s, 14 * s), first);
            NeonGarageMenuTheme.Fill(new Rect(x + 15 * s, y + 4 * s, 13 * s, 14 * s), second);
            GUI.Label(new Rect(x + 40 * s, y, width - 40 * s, 22 * s), text, small); y += 22 * s;
        }
    }
    private void SetFilters(bool value)
    { for (int k = 0; k <= (int)NeonMapCategory.Place; k++) visibleCategories[k] = value; selectedGroup = selectedPlace = -1; }
    private void LayoutMarkerGroups(Rect map)
    {
        EnsurePresentation(); RefreshPlaceOpen(); activeGroups = 0; markerGrid.Clear();
        var style = MapStyle;
        float s = MapScale, icon = IconPixels(map, worldSpan), distance = icon + style.iconSpacing * s;
        // A cell's diagonal is at most the grouping distance, so each cell
        // can contain only one representative without overwriting a neighbour.
        float cellSize = distance * .7071067f;
        Vector2 player = Project(Position(car.transform.position), map, center, worldSpan, true);
        Rect inset = new Rect(map.x + 24 * s, map.y + 24 * s, map.width - 48 * s, map.height - 48 * s);
        // While choosing a destination every place stays visible; reachable
        // points are laid out first, so they lead any group they share.
        for (int pass = fastTravelMode ? 0 : 1; pass < 2; pass++)
        for (int i = 0; i < mapPlaces.Count; i++)
        {
            var place = mapPlaces[i];
            if (fastTravelMode && IsTravelTarget(i) != (pass == 0)) continue;
            if (!PlaceShown(i)) continue;
            Vector2 p = Project(place.position, map, center, worldSpan, true);
            if (!inset.Contains(p)) continue;
            // Keep the player readable; a leader line still identifies the exact location.
            Vector2 away = p - player;
            if (away.magnitude < distance * 1.1f)
                p = player + (away.sqrMagnitude < 4f ? new Vector2(.97f, -.25f) : away.normalized) * distance * 1.1f;
            p.x = Mathf.Clamp(p.x, inset.xMin, inset.xMax); p.y = Mathf.Clamp(p.y, inset.yMin, inset.yMax);
            var cell = new Vector2Int(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.y / cellSize));
            int group = -1;
            for (int gx = -2; gx <= 2 && group < 0; gx++) for (int gy = -2; gy <= 2; gy++)
                if (markerGrid.TryGetValue(cell + new Vector2Int(gx, gy), out int candidate) && Vector2.Distance(markerGroups[candidate].screen, p) < distance)
                { group = candidate; break; }
            if (group < 0)
            {
                group = activeGroups++;
                if (markerGroups.Count <= group) markerGroups.Add(new MapGroup());
                markerGroups[group].items.Clear(); markerGroups[group].screen = p; markerGrid[cell] = group;
            }
            markerGroups[group].items.Add(i);
        }
        if (worldSpan < style.spreadBelowMetres) SpreadMarkerGroups(inset, distance);
    }
    private void DrawUnifiedMarkers(Rect map)
    {
        LayoutMarkerGroups(map);
        DrawStyledMarkers(map);
    }

    private void DrawNightHeatMarkers(Rect map)
    {
        if (NeonSaveSystem.LocalGarage == null || NeonCitySprintData.Current == null) return;
        NeonGarageMenuTheme.Initialize();
        float size = Mathf.Max(12f, 17f * MapScale);
        if (visibleCategories[(int)NeonMapCategory.Place])
        {
            foreach (var radar in NeonCitySprintData.Current.radars)
                Draw(radar.Position, "R", $"{radar.name} · über {radar.limit:0} km/h", new Color(.94f, .57f, .30f, .87f));
            foreach (var control in NeonCitySprintData.Current.controls)
                Draw(control.Position, "K", control.name, new Color(.91f, .47f, .35f, .87f));
        }
        if (visibleCategories[(int)NeonMapCategory.Home])
            foreach (var shelter in NeonCityHeatSystem.Shelters)
                Draw(Position(shelter.Position), "U", $"{shelter.Name} · Abkühlung ×{shelter.Rate:0}", new Color(.43f, .88f, .74f, .90f));

        void Draw(Vector2 position, string glyph, string title, Color tint)
        {
            Vector2 at = Project(position, map, center, worldSpan, true);
            at += new Vector2(size * .46f, -size * .65f);
            if (!MarkerInset(map).Contains(at)) return;
            var rect = new Rect(at.x - size * .5f, at.y - size * .5f, size, size);
            NeonGarageMenuTheme.Fill(rect, new Color(.034f, .066f, .083f, .86f));
            NeonGarageMenuTheme.Label(new Rect(rect.x + 3f, rect.y, rect.width - 3f, rect.height), glyph, NeonGarageMenuTheme.Small, tint);
            if (!rect.Contains(Event.current.mousePosition)) return;
            float width = Mathf.Min(245f, map.width - 10f);
            var tooltip = new Rect(Mathf.Clamp(rect.x, map.x + 5, map.xMax - width - 5), rect.y - 22f, width, 20f);
            NeonGarageMenuTheme.Fill(tooltip, new Color(.027f, .057f, .075f, .93f));
            NeonGarageMenuTheme.Label(new Rect(tooltip.x + 4f, tooltip.y, width - 8f, 20f), title, NeonGarageMenuTheme.Small, tint);
        }
    }
    // The minimap uses the same catalogue and prefab as the full map. Keep
    // nearby symbols apart and reserve the centre for the player's arrow.
    private readonly List<Vector2> miniMarkerPositions = new List<Vector2>(32);
    private void DrawMiniPlaces(Rect map, Vector2 mapCenter, float span)
    {
        EnsurePresentation();
        miniMarkerPositions.Clear();
        Vector2 player = Project(Position(car.transform.position), map, mapCenter, span, false);
        miniMarkerPositions.Add(player);
        float scale = Mathf.Clamp(map.width / 350f, .42f, .66f);
        float spacing = markerConfig.markerSize * scale * .9f;
        foreach (var place in mapPlaces)
        {
            if (!visibleCategories[(int)place.kind]) continue;
            Vector2 p = Project(place.position, map, mapCenter, span, false);
            if ((p - map.center).sqrMagnitude > map.width * map.width * .16f) continue;
            bool overlaps = false;
            foreach (var existing in miniMarkerPositions)
                if ((existing - p).sqrMagnitude < spacing * spacing) { overlaps = true; break; }
            if (overlaps) continue;
            miniMarkerPositions.Add(p);
            Color previous = GUI.color;
            if (!place.Available) GUI.color = new Color(1, 1, 1, .43f);
            markerView.Draw(p, place.kind, icons, scale, false, 1, null);
            GUI.color = previous;
        }
        if (HasWaypoint)
        {
            Vector2 p = Project(Waypoint, map, mapCenter, span, false);
            Vector2 d = p - map.center;
            float limit = map.width * .40f;
            if (d.magnitude > limit) p = map.center + d.normalized * limit;
            markerView.Draw(p, NeonMapCategory.Waypoint, icons, scale, true, 1, null);
        }
    }
    private bool SelectUnifiedMarker(Vector2 mouse, Rect map)
    {
        LayoutMarkerGroups(map);
        int hit = MarkerGroupAt(mouse, map);
        if (hit < 0) { selectedPlace = selectedGroup = -1; return false; }
        var group = markerGroups[hit];
        // A second click on the same group moves on to its next place.
        int member = group.items.IndexOf(selectedPlace);
        selectedGroup = hit; selectedPlace = group.items[member < 0 ? 0 : (member + 1) % group.items.Count]; placesScroll = Vector2.zero;
        if (fastTravelMode) SelectPlaceTravel(mapPlaces[selectedPlace]);
        return true;
    }
    private void SelectPlaceTravel(MapPlace place)
    {
        selectedRoadTravelPoint = null; roadTravelClick = null; travelNotice = null; selectedTravelPoint = -1;
        if (place.travel == null || !place.travel.Unlocked) return;
        for (int i = 0; i < NeonFastTravelPoints.All.Length; i++)
            if (NeonFastTravelPoints.All[i] == place.travel) { selectedTravelPoint = i; break; }
    }
    private void DrawPlaceCard(Rect panel, Rect map)
    {
        float s = MapScale, x = map.xMax + 22 * s, width = panel.xMax - x - 22 * s, y = map.y;
        var place = selectedPlace >= 0 ? mapPlaces[selectedPlace] : null;
        var roadPoint = fastTravelMode ? SelectedTravelPoint : null;
        var recommendation = roadPoint == null && place != null ? place.recommendation : default;
        float adviceHeight = recommendation.Visible ? 43 * s : 0f;
        Rect card = new Rect(x, y, width, 358 * s + adviceHeight);
        NeonGarageMenuTheme.Fill(card, new Color(.035f, .073f, .086f));
        NeonGarageMenuTheme.Fill(new Rect(x, y, width, 2 * s), NeonGarageMenuTheme.Accent);
        string title = roadPoint != null ? roadPoint.Name : place != null ? place.name : "Deine nächste Fahrt";
        NeonMapCategory kind = roadPoint != null ? NeonMapCategory.FastTravel : place != null ? place.kind : NeonMapCategory.Player;
        GUI.DrawTexture(new Rect(x + 16 * s, y + 20 * s, 40 * s, 40 * s), icons.Get(markerConfig.Get(kind).icon));
        GUI.Label(new Rect(x + 69 * s, y + 19 * s, width - 80 * s, 38 * s), roadPoint != null ? "SCHNELLREISE" : place != null ? markerConfig.Get(kind).title.ToUpperInvariant() : "NEON DISTRICT", eyebrow);
        GUI.Label(new Rect(x + 16 * s, y + 77 * s, width - 32 * s, 78 * s), title, cardTitle);
        string description = roadPoint != null ? "Vorhandener Zielpunkt auf dem Straßennetz. Die sichere Ankunft wird vor der Reise geprüft." :
            place != null ? place.description : "Wähle einen Marker oder einen Ort aus der Liste. Plane deine Route oder reise zu einem entdeckten Schnellreisepunkt.";
        GUI.Label(new Rect(x + 16 * s, y + 159 * s, width - 32 * s, 86 * s), description, cardBody);
        if (recommendation.Visible)
        {
            string vehicleClass = NeonVehicleClassRecommendation.ActiveClass(car);
            NeonGarageMenuTheme.Label(new Rect(x + 16 * s, y + 245 * s, width - 32 * s, adviceHeight),
                recommendation.Text(vehicleClass), cardBody, recommendation.StatusTint(vehicleClass));
        }
        if (roadPoint != null || place != null)
        {
            Vector2 target = roadPoint != null ? Position(roadPoint.Position) : place.target;
            bool routed = HasWaypoint && routeAvailable && Vector2.Distance(Waypoint, target) < 3f;
            string summary = routed
                ? FormatDistance(gps.Distance) + "   ·   ≈ " + Mathf.Max(1, Mathf.RoundToInt(gps.EstimatedSeconds / 60)) + " min"
                : FormatDistance(Vector2.Distance(Position(car.transform.position), target)) + " Luftlinie";
            GUI.Label(new Rect(x + 16 * s, y + 251 * s + adviceHeight, width - 32 * s, 25 * s),
                summary + "   ·   " + (place != null && !place.Available ? "Noch nicht entdeckt" : PlanAreaName(target)), small);
            if (MapButton(new Rect(x + 16 * s, y + 288 * s + adviceHeight, width - 32 * s, 45 * s), "Route planen   ›", false, true))
            {
                PlanMapPlaceRoute(place, roadPoint);
            }
        }
        else if (HasWaypoint)
        {
            NeonGarageMenuTheme.Rule(x + 16 * s, y + 252 * s, width - 32 * s);
            GUI.DrawTexture(new Rect(x + 16 * s, y + 264 * s, 30 * s, 30 * s), icons.Get(markerConfig.Get(NeonMapCategory.Waypoint).icon));
            GUI.Label(new Rect(x + 56 * s, y + 262 * s, width - 72 * s, 26 * s), "Ziel: " + PlanAreaName(Waypoint), label);
            GUI.Label(new Rect(x + 56 * s, y + 292 * s, width - 72 * s, 24 * s), routeAvailable
                ? FormatDistance(gps.Distance) + "   ·   ≈ " + Mathf.Max(1, Mathf.RoundToInt(gps.EstimatedSeconds / 60)) + " min"
                : "Route nicht verfügbar", small);
        }
        y = card.yMax + 12 * s;
        // A grouped point always exposes all its members without moving the map.
        MapGroup selection = null;
        if (place != null) for (int i = 0; i < activeGroups; i++)
            if (markerGroups[i].items.Contains(selectedPlace) && markerGroups[i].items.Count > 1) { selection = markerGroups[i]; break; }
        if (selection != null)
        {
            int member = selection.items.IndexOf(selectedPlace);
            if (MapButton(new Rect(x, y, width, 34 * s), "Ort " + (member + 1) + " / " + selection.items.Count + "  ·  Nächster →"))
            { selectedPlace = selection.items[(member + 1) % selection.items.Count]; if (fastTravelMode) SelectPlaceTravel(mapPlaces[selectedPlace]); }
            y += 44 * s;
        }
        if (place != null && roadPoint == null && MapButton(new Rect(x, y, width, 38 * s), "Ort auf der Karte anzeigen"))
        { center = place.position; worldSpan = Mathf.Min(worldSpan, 1400f); zoomAnimating = false; }
        if (place != null && roadPoint == null) y += 48 * s;
        if (roadPoint != null)
        {
            string blocked = FastTravelBlockedReason;
            bool old = GUI.enabled; GUI.enabled = blocked == null;
            if (MapButton(new Rect(x, y, width, 42 * s), roadPoint.Id == NeonFastTravelPoints.SuzukaId ? "Zur Startaufstellung reisen" : "Schnellreise starten")) StartCoroutine(Travel(roadPoint));
            GUI.enabled = old; y += 49 * s;
            if (blocked != null) { GUI.Label(new Rect(x, y, width, 45 * s), blocked, cardBody); y += 50 * s; }
        }
        else if (place != null && place.travel != null)
        {
            bool old = GUI.enabled; GUI.enabled = place.travel.Unlocked;
            if (MapButton(new Rect(x, y, width, 38 * s), place.Available ? "Schnellreise auswählen" : "Beim Besuch freischalten"))
            { fastTravelMode = true; SelectPlaceTravel(place); }
            GUI.enabled = old; y += 48 * s;
        }
        GUI.Label(new Rect(x, y, width, 27 * s), "ORTE & ZIELE", label); y += 36 * s;
        Rect list = new Rect(x, y, width, Mathf.Max(70 * s, map.yMax - y));
        int count = 0;
        foreach (var p in mapPlaces) if (visibleCategories[(int)p.kind] && (!fastTravelMode || p.travel != null)) count++;
        if (count == 0) GUI.Label(list, "Keine Ziele für die aktiven Filter.", cardBody);
        // IMGUI scrollbar width is in pixels, so reserve it independently of UI scale.
        float scrollbarWidth = Mathf.Max(20, GUI.skin.verticalScrollbar.fixedWidth + GUI.skin.verticalScrollbar.margin.horizontal + 4);
        float rowWidth = Mathf.Max(1, width - scrollbarWidth);
        placesScroll.x = 0;
        placesScroll = GUI.BeginScrollView(list, placesScroll, new Rect(0, 0, rowWidth, count * 58 * s), false, false);
        float rowY = 0;
        for (int i = 0; i < mapPlaces.Count; i++)
        {
            var p = mapPlaces[i]; if (!visibleCategories[(int)p.kind] || (fastTravelMode && p.travel == null)) continue;
            Rect row = new Rect(0, rowY, rowWidth, 52 * s);
            if (GUI.Button(row, GUIContent.none, GUIStyle.none))
            { selectedPlace = i; selectedGroup = -1; if (fastTravelMode) SelectPlaceTravel(p); }
            NeonGarageMenuTheme.Fill(row, selectedPlace == i ? new Color(.10f, .21f, .23f) : NeonGarageMenuTheme.Paper);
            GUI.DrawTexture(new Rect(5 * s, rowY + 10 * s, 30 * s, 30 * s), icons.Get(markerConfig.Get(p.kind).icon));
            float badgeWidth = p.recommendation.Visible ? 42 * s : 0f;
            GUI.Label(new Rect(46 * s, rowY + 1 * s, row.width - 48 * s - badgeWidth, 29 * s), p.name, small);
            if (p.recommendation.Visible)
                NeonVehiclePiBadge.DrawClass(new Rect(row.xMax - badgeWidth, rowY + 5 * s, 37 * s, 20 * s), p.recommendation, s);
            GUI.Label(new Rect(46 * s, rowY + 27 * s, row.width - 48 * s, 22 * s),
                p.Available ? p.area : "Noch nicht entdeckt", eyebrow);
            rowY += 58 * s;
        }
        GUI.EndScrollView();
    }
    private void DrawMapStatus(Rect panel, Rect map)
    {
        float s = MapScale;
        Rect strip = new Rect(map.x, map.yMax + 36 * s, map.width, 44 * s);
        NeonGarageMenuTheme.Fill(strip, new Color(.035f, .073f, .086f));
        string level = WaypointLevel == NeonGpsRoute.TargetLevel.Automatic ? "Auto" : WaypointLevel == NeonGpsRoute.TargetLevel.Ground ? "Unten" : "Oben";
        if (MapButton(new Rect(strip.x + 8 * s, strip.y + 7 * s, 110 * s, 30 * s), "Ebene: " + level))
        { WaypointLevel = (NeonGpsRoute.TargetLevel)(((int)WaypointLevel + 1) % 3); if (fastTravelMode && roadTravelClick.HasValue) SelectRoadTravel(roadTravelClick.Value, roadTravelSnap); RefreshRoute(); NeonSaveSystem.RequestAutosave(); }
        string status = MapStatusText();
        GUI.Label(new Rect(strip.x + 134 * s, strip.y, strip.width - 264 * s, strip.height), status, small);
        if (MapButton(new Rect(strip.xMax - 122 * s, strip.y + 7 * s, 114 * s, 30 * s), "Ziel entfernen")) ClearWaypoint();
        GUI.Label(new Rect(map.x, panel.yMax - 18 * s, map.width, 20 * s), "Ziehen: Verschieben   ·   Mausrad: Zoom   ·   Klick: Auswahl / Wegpunkt   ·   Rechtsklick: Entfernen   ·   ESC: Zurück", small);
        Color plate = new Color(.02f, .045f, .055f, .72f);
        NeonGarageMenuTheme.Fill(new Rect(map.x + 8 * s, map.y + 8 * s, 58 * s, 30 * s), plate);
        GUI.Label(new Rect(map.x + 18 * s, map.y + 12 * s, 120 * s, 24 * s), "N  ↑", label);
        float metres = worldSpan > 3500 ? 1000 : worldSpan > 800 ? 200 : 50;
        float length = metres * map.width / worldSpan;
        float scaleY = map.yMax - 20 * s;
        NeonGarageMenuTheme.Fill(new Rect(map.x + 8 * s, scaleY - 26 * s, Mathf.Max(length, 70 * s) + 16 * s, 38 * s), plate);
        NeonGarageMenuTheme.Fill(new Rect(map.x + 16 * s, scaleY, length, 3 * s), NeonGarageMenuTheme.Ink);
        GUI.Label(new Rect(map.x + 16 * s, scaleY - 24 * s, 120 * s, 22 * s), FormatDistance(metres), label);
    }
    private void FitWorld(Rect map)
    {
        Rect bounds = PlanReady ? NeonMasterPlan.Frame : NeonSuzukaSite.MapBounds;
        center = bounds.center;
        worldSpan = Mathf.Max(bounds.width * map.width / (map.width - 80 * MapScale), bounds.height * map.width / (map.height - 80 * MapScale));
        zoomAnimating = false;
    }
    private void ZoomAt(Vector2 mouse, Rect map, float factor)
    {
        Rect bounds = NeonSuzukaSite.MapBounds;
        Rect frame = PlanReady ? NeonMasterPlan.Frame : bounds;
        float maximum = Mathf.Max(frame.width, frame.height * map.width / map.height) * 1.15f;
        Vector2 fromCenter = zoomAnimating ? zoomCenter : center;
        float fromSpan = zoomAnimating ? zoomTarget : worldSpan;
        Vector2 anchor = ScreenToWorld(mouse, map, fromCenter, fromSpan);
        zoomTarget = Mathf.Clamp(fromSpan * factor, 160f, maximum);
        zoomCenter = fromCenter + anchor - ScreenToWorld(mouse, map, fromCenter, zoomTarget);
        zoomCenter.x = Mathf.Clamp(zoomCenter.x, bounds.xMin, bounds.xMax); zoomCenter.y = Mathf.Clamp(zoomCenter.y, bounds.yMin, bounds.yMax);
        zoomAnimating = true;
    }
    private void AnimateMapView()
    {
        if (!IsOpen || !zoomAnimating || dragging) return;
        float seconds = markerConfig != null ? markerConfig.zoomSeconds : .13f;
        worldSpan = Mathf.SmoothDamp(worldSpan, zoomTarget, ref zoomSpeed, seconds, Mathf.Infinity, Time.unscaledDeltaTime);
        center = Vector2.SmoothDamp(center, zoomCenter, ref zoomCenterSpeed, seconds, Mathf.Infinity, Time.unscaledDeltaTime);
        if (Mathf.Abs(worldSpan - zoomTarget) < .05f && Vector2.Distance(center, zoomCenter) < .05f)
        { worldSpan = zoomTarget; center = zoomCenter; zoomAnimating = false; }
    }
}
