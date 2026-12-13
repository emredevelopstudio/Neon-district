"""Applies the world-map edits to one source tree. python patch_map.py <src OpenWorld dir> <out dir> <main|deployed>"""
import sys, pathlib, re
src = pathlib.Path(sys.argv[1]); out = pathlib.Path(sys.argv[2]); variant = sys.argv[3]
out.mkdir(parents=True, exist_ok=True)
main = variant == 'main'

def patch(name, edits):
    raw = (src / name).read_bytes().decode('utf-8-sig')
    crlf = '\r\n' in raw
    text = raw.replace('\r\n', '\n')
    for k, (old, new) in enumerate(edits):
        n = text.count(old)
        if n != 1: raise SystemExit(f'{name} edit {k}: found {n}x\n{old[:200]}')
        text = text.replace(old, new)
    if crlf: text = text.replace('\n', '\r\n')
    (out / name).write_bytes(text.encode('utf-8'))
    print('patched', name)

# ---------------------------------------------------------------- NeonWorldMap.cs
heat = "            DrawNightHeatMarkers(viewport);\n" if main else ""
patch('NeonWorldMap.cs', [
 ("""        RestoreMapSceneRendering();
        if (!IsOpen) return;
        IsOpen = false; ClosedFrame = Time.frameCount;
""", """        RestoreMapSceneRendering();
        ReleaseMapPicture();
        if (!IsOpen) return;
        IsOpen = false; ClosedFrame = Time.frameCount;
"""),
 ("""    private void DrawMap(Rect viewport, Vector2 mapCenter, float span, bool large)
    {
        if (!large) EnsureMiniTextures();
""", """    private void DrawMap(Rect viewport, Vector2 mapCenter, float span, bool large)
    {
        if (large && DrawMapLook(viewport, mapCenter, span))
        {
            // Markers always follow the cartography, the route and the names.
            DrawUnifiedMarkers(viewport);
""" + heat + """            DrawVehicle(viewport, mapCenter, span, true);
            DrawMarkerHover(viewport);
            return;
        }
        if (!large) EnsureMiniTextures();
"""),
 ("""                GL.Color(RouteMapColor);
                if (planned) DrawPlanRoute""", """                GL.Color(MapStyle.routeColor);
                if (planned) DrawPlanRoute"""),
 ("""        float size = large ? 45 * MapScale : 27;
        Vector3 heading""", """        float size = large ? MapStyle.playerSize * MapScale : 30;
        if (large) DrawIcon(p, size * 2.1f, "HALO", new Color(MapStyle.playerColor.r, MapStyle.playerColor.g, MapStyle.playerColor.b, .42f));
        Vector3 heading"""),
 ("private void OnDestroy() { DisposeCartography();", "private void OnDestroy() { DisposeMapLook(); DisposeCartography();"),
])

# ---------------------------------------------------------------- Presentation
p = (src / 'NeonWorldMap.Presentation.cs').read_bytes().decode('utf-8-sig').replace('\r\n', '\n')
missing = 'MissingRouteText' if not main else '"Route nicht verfügbar"'
start = p.index("    private void LayoutMarkerGroups(Rect map)")
stop = p.index("    private void DrawUnifiedMarkers(Rect map)")
old_layout = p[start:stop]
new_layout = """    private void LayoutMarkerGroups(Rect map)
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
"""
start2 = stop
stop2 = p.index("\n    private void DrawNightHeatMarkers") if main else p.index("\n    // The minimap uses the same catalogue and prefab as the full map.")
old_draw = p[start2:stop2]
new_draw = """    private void DrawUnifiedMarkers(Rect map)
    {
        LayoutMarkerGroups(map);
        DrawStyledMarkers(map);
    }
"""
s1 = p.index("    private bool SelectUnifiedMarker(Vector2 mouse, Rect map)")
s2 = p.index("    private void SelectPlaceTravel(MapPlace place)")
old_select = p[s1:s2]
new_select = """    private bool SelectUnifiedMarker(Vector2 mouse, Rect map)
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
"""
legend_old = p[p.index("            LineKey(PlanRoadColors[(int)NeonMasterPlan.RoadClass.Motorway], \"A7 · Autobahn\""):p.index("            Swatch(NeonMasterPlan.Water, \"Wasser\");\n")+len("            Swatch(NeonMasterPlan.Water, \"Wasser\");\n")]
legend_new = """            var look = MapStyle;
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
"""
local_old = """        void Swatch(Color color, string text)
        {
            NeonGarageMenuTheme.Fill(new Rect(x + 2 * s, y + 5 * s, 26 * s, 14 * s), color);
            GUI.Label(new Rect(x + 40 * s, y, width - 40 * s, 24 * s), text, small); y += 24 * s;
        }
"""
local_new = """        void RoadKey(NeonWorldMapStyleConfig.RoadStyle road, string text, float weight)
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
"""
ds = p.index("        string status = travelNotice ?? (HasWaypoint")
de = p.index("\n", ds) + 1
edits = [
 ('''        GUI.Label(new Rect(map.x + 16 * s, map.y + 12 * s, 120 * s, 24 * s), "N  ↑", label);
''', '''        Color plate = new Color(.02f, .045f, .055f, .72f);
        NeonGarageMenuTheme.Fill(new Rect(map.x + 8 * s, map.y + 8 * s, 58 * s, 30 * s), plate);
        GUI.Label(new Rect(map.x + 18 * s, map.y + 12 * s, 120 * s, 24 * s), "N  ↑", label);
'''),
 ('''        float scaleY = map.yMax - 20 * s;
        NeonGarageMenuTheme.Fill(new Rect(map.x + 16 * s, scaleY, length, 2 * s), NeonGarageMenuTheme.Ink);
        GUI.Label(new Rect(map.x + 16 * s, scaleY - 27 * s, 120 * s, 25 * s), FormatDistance(metres), small);
''', '''        float scaleY = map.yMax - 20 * s;
        NeonGarageMenuTheme.Fill(new Rect(map.x + 8 * s, scaleY - 26 * s, Mathf.Max(length, 70 * s) + 16 * s, 38 * s), plate);
        NeonGarageMenuTheme.Fill(new Rect(map.x + 16 * s, scaleY, length, 3 * s), NeonGarageMenuTheme.Ink);
        GUI.Label(new Rect(map.x + 16 * s, scaleY - 24 * s, 120 * s, 22 * s), FormatDistance(metres), label);
'''),
 (old_layout, new_layout), (old_draw, new_draw), (old_select, new_select), (legend_old, legend_new), (local_old, local_new),
 (p[ds:de], "        string status = MapStatusText();\n"),
 ("""        EnsureMiniTextures();
        EnsurePresentation();
        Debug.Log($"DRIVING MAP READY""", """        EnsureMiniTextures();
        EnsurePresentation();
        PrepareMapLook();
        Debug.Log($"DRIVING MAP READY"""),
 ("""        return new Rect(panel.x + 312 * s, panel.y + 112 * s, panel.width - 656 * s, panel.height - 214 * s);""",
  """        // Whole pixels keep the cached map picture and the markers in register.
        return new Rect(Mathf.Round(panel.x + 312 * s), Mathf.Round(panel.y + 112 * s), Mathf.Round(panel.width - 656 * s), Mathf.Round(panel.height - 214 * s));"""),
 # slightly tighter rows, so the longer legend fits
 ("            Rect row = new Rect(x, y, width, 42 * s);", "            Rect row = new Rect(x, y, width, 38 * s);"),
 ("GUI.DrawTexture(new Rect(x + 7 * s, y + 7 * s, 28 * s, 28 * s), icons.Get(entry.icon)); GUI.color = Color.white;",
  "GUI.DrawTexture(new Rect(x + 5 * s, y + 3 * s, 32 * s, 32 * s), icons.Get(entry.icon)); GUI.color = Color.white;"),
 ("            GUI.Label(new Rect(x + 45 * s, y, 166 * s, 42 * s), entry.title, filterStyle);", "            GUI.Label(new Rect(x + 47 * s, y, 164 * s, 38 * s), entry.title, filterStyle);"),
 ("new Rect(row.xMax - 14 * s, y + 17 * s, 7 * s, 7 * s)", "new Rect(row.xMax - 14 * s, y + 15 * s, 7 * s, 7 * s)"),
 ("            y += 46 * s;\n        }\n        y += 14 * s;", "            y += 41 * s;\n        }\n        y += 8 * s;"),
 ("new Color(1, 1, 1, .34f);\n            GUI.DrawTexture(new Rect(x + 5", "new Color(1, 1, 1, .34f);\n            GUI.DrawTexture(new Rect(x + 5") if False else ("GUI.Label(new Rect(x, y, width, 26 * s), \"LEGENDE\", label); y += 32 * s;", "GUI.Label(new Rect(x, y, width, 26 * s), \"LEGENDE\", label); y += 30 * s;"),
]
l0 = p.index("    private static void MapLeader(Vector2 a, Vector2 b)"); l1 = p.index("    private void FitWorld(Rect map)")
edits.append((p[l0:l1], ""))
patch('NeonWorldMap.Presentation.cs', edits)

# ---------------------------------------------------------------- MasterPlan
m = (src / 'NeonWorldMap.MasterPlan.cs').read_bytes().decode('utf-8-sig').replace('\r\n', '\n')
r0 = m.index("    // Soft halo plus a dashed core on the large map; solid on the minimap,")
r1 = m.index("    private void DrawPlanLabels(Rect viewport")
new_route = """    // Dark casing below a solid, bright core with round joins, on both map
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

"""
patch('NeonWorldMap.MasterPlan.cs', [
 (m[r0:r1], new_route),
 ("""        if (plan == null) Debug.LogWarning("Master plan unavailable; previous map rendering retained.");
""", """        if (plan == null) Debug.LogWarning("Master plan unavailable; previous map rendering retained.");
        InitializeMapLook();
"""),
 ("""    private static string PlanKilometres(float metres, float step)
    {
        float km = metres / 1000f;
        return (step >= 1000f ? Mathf.RoundToInt(km).ToString() : km.ToString("0.0").Replace('.', ',')) + " km";
    }
""", """    private static readonly Dictionary<int, string> kilometreTexts = new Dictionary<int, string>(64);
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
"""),
])

# ---------------------------------------------------------------- readable distance on the minimap
nm = (out / 'NeonWorldMap.cs').read_bytes().decode('utf-8'); crlf = '\r\n' in nm; nm = nm.replace('\r\n', '\n')
nm, n = re.subn(r"            GUI\.Label\(new Rect\(map\.x \+ size \* \.33f, map\.yMax - 24f, size \* \.55f, 18f\), (.*), small\);\n",
    lambda k: "            NeonGarageMenuTheme.Fill(new Rect(map.x + size * .28f, map.yMax - 27f, size * .44f, 23f), new Color(.02f, .045f, .055f, .86f));\n"
              "            GUI.Label(new Rect(map.x + size * .28f, map.yMax - 27f, size * .44f, 23f), " + k.group(1) + ", mapButton);\n", nm)
assert n == 1, n
(out / 'NeonWorldMap.cs').write_bytes((nm.replace('\n', '\r\n') if crlf else nm).encode('utf-8'))

# ---------------------------------------------------------------- shared DrawRoute width
nm = (out / 'NeonWorldMap.cs').read_bytes().decode('utf-8'); crlf = '\r\n' in nm; nm = nm.replace('\r\n', '\n')
old = "        float halfWidth = span / viewport.width * (large ? 2.5f : 2f);\n"
assert nm.count(old) == 1
nm = nm.replace(old, "        float halfWidth = span / viewport.width * .5f * (large ? MapStyle.routeOverviewPixels : MapStyle.routeMinimapPixels);\n")
(out / 'NeonWorldMap.cs').write_bytes((nm.replace('\n', '\r\n') if crlf else nm).encode('utf-8'))

# ---------------------------------------------------------------- ReferenceWorld (minimap palette and fallback)
patch('NeonWorldMap.ReferenceWorld.cs', [
 ("if(large){GL.Color(NeonMasterPlan.Outside);", "var look=MapStyle;\n        if(large){GL.Color(look.outside);"),
 ("GL.Color(NeonMasterPlan.Land);", "GL.Color(look.land);"),
 ("GL.Color(new Color(.39f,.46f,.47f));", "GL.Color(look.Zone(null).building);"),
 ("GL.Color(new Color(.87f,.90f,.88f));", "GL.Color(look.main.fill);"),
 ("GL.Color(new Color(1f,.79f,.10f));", "GL.Color(look.motorway.fill);"),
])
