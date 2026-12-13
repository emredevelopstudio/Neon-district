"""Extends the existing map picture test. python patch_shots.py <src PlanShots.cs> <out>"""
import sys, pathlib
raw = pathlib.Path(sys.argv[1]).read_bytes().decode('utf-8-sig')
crlf = '\r\n' in raw
t = raw.replace('\r\n', '\n')
def sub(old, new):
    global t
    assert t.count(old) == 1, (t.count(old), old[:120])
    t = t.replace(old, new)

sub("""        View(new Vector2(0f, 0f), 2600f);
        yield return Shot("5-Innenstadt");
""", """        View(new Vector2(0f, 0f), 2600f);
        yield return Shot("5-Innenstadt");
        View(Position(car.transform.position), 700f);
        yield return Shot("5b-Nahzoom");
        View(new Vector2(-900f, -3300f), 3200f);
        yield return Shot("5c-Hafen");
        View(new Vector2(5200f, 900f), 5200f);
        yield return Shot("5d-Huegel");

        // Hover card and the marker states outside and inside fast travel.
        View(new Vector2(0f, 300f), 5200f);
        yield return null;
        int ridgeGroup = -1;
        for (int g = 0; g < activeGroups; g++) foreach (int item in markerGroups[g].items) if (mapPlaces[item].id == "ridge") ridgeGroup = g;
        if (ridgeGroup >= 0) pointerOverride = markerGroups[ridgeGroup].screen;
        yield return Shot("5e-Hover");
        Report(hoveredGroup >= 0 && hoveredGroup == ridgeGroup, "Marker below the pointer is highlighted");
        pointerOverride = null;
        FitWorld(viewport);
        yield return null;
        int shown = 0;
        for (int g = 0; g < activeGroups; g++) shown += markerGroups[g].items.Count;
        fastTravelMode = true; selectedPlace = -1;
        yield return Shot("5f-Schnellreise");
        int shownTravel = 0, targets = 0;
        for (int g = 0; g < activeGroups; g++) { shownTravel += markerGroups[g].items.Count; if (GroupHasTarget(markerGroups[g])) targets++; }
        Report(shownTravel == shown && shown > 0, "Fast travel keeps every place on the map: " + shownTravel + "/" + shown);
        Report(targets > 0, "Reachable fast-travel markers are highlighted: " + targets);
        bool everyTargetSelectable = true;
        for (int g = 0; g < activeGroups; g++)
        {
            if (!GroupHasTarget(markerGroups[g])) continue;
            selectedPlace = -1; selectedTravelPoint = -1;
            everyTargetSelectable &= SelectUnifiedMarker(markerGroups[g].screen, viewport) && SelectedTravelPoint != null;
        }
        Report(everyTargetSelectable, "Every highlighted marker selects its destination when clicked");
        selectedPlace = -1; selectedTravelPoint = -1;
        View(new Vector2(0f, 100f), 1300f);
        yield return Shot("5g-Schnellreise-Nah");
        fastTravelMode = false;
""")
# Missing routes are recorded, but the remaining pictures are still taken.
sub("""        IEnumerator Shot(string name)
        {
            for (int i = 0; i < 12; i++) yield return null;""", """        bool complete = true;
        void Report(bool ok, string message) { report.Add((ok ? "PASS " : "FAIL ") + message); complete &= ok; }
        IEnumerator Shot(string name)
        {
            for (int i = 0; i < 12; i++) yield return null;""")
sub("""            Check(HasWaypoint && routeAvailable, "GPS route to " + site.Name""", """            Report(HasWaypoint && routeAvailable, "GPS route to " + site.Name""")
sub("""        Check(HasWaypoint && routeAvailable, "GPS route to Neon Ring""", """        Report(HasWaypoint && routeAvailable, "GPS route to Neon Ring""")
sub("""        Check(HasWaypoint && routeAvailable, "GPS route to Suzuka""", """        Report(HasWaypoint && routeAvailable, "GPS route to Suzuka""")
sub("""        yield return Shot("7-Route-Westbogen");
        ClearWaypoint();
        CloseMap();
        for (int i = 0; i < 30; i++) yield return null;
        yield return Shot("8-Minimap-nach-Karte");
""", """        yield return Shot("7-Route-Westbogen");
        View(Position(car.transform.position), 900f);
        yield return Shot("7b-Route-Nahzoom");
        if (routeAvailable) { View(gps.Points[gps.Points.Count - 1], 1400f); yield return Shot("7c-Route-Ziel"); }
        // A freely set waypoint gets its own pin.
        Vector2 free = new Vector2(1200f, -1450f);
        if (NeonRoadFastTravel.TrySelect(free, NeonGpsRoute.TargetLevel.Ground, 150f, out var freeRoad, out _)) free = Position(freeRoad.Position);
        SetWaypoint(free);
        View((Position(car.transform.position) + Waypoint) * .5f, 3600f);
        yield return Shot("7d-Freier-Wegpunkt");
        RouteToDestination(westbogen);
        // Cost while the view really moves every frame, new against plain drawing.
        var cached = canvas;
        for (int arm = 0; arm < 2; arm++)
            foreach (float span in new[] { 12000f, 2600f })
            {
                canvas = arm == 0 ? cached : null;
                for (int i = 0; i < 20; i++) yield return null;
                using (var memory = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame"))
                {
                    int frames = 0; long bytes = 0; float started = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - started < 4f)
                    { View(new Vector2(Mathf.Sin(frames * .05f) * span * .08f, Mathf.Cos(frames * .05f) * span * .08f), span); frames++; yield return null; if (memory.Valid) bytes += memory.LastValue; }
                    report.Add("PAN " + (arm == 0 ? "cached cartography" : "plain drawing") + " span=" + span + " fps=" + (frames / 4f).ToString("F1") +
                        " GC/frame=" + (memory.Valid ? (bytes / Mathf.Max(1, frames)).ToString() : "n/a"));
                }
            }
        canvas = cached;
        CloseMap();
        for (int i = 0; i < 30; i++) yield return null;
        yield return Shot("8-Minimap-mit-Route");
        ClearWaypoint();
        if (!complete) throw new InvalidOperationException("Map check found problems, see FAIL lines above");
""")
if crlf: t = t.replace('\n', '\r\n')
pathlib.Path(sys.argv[2]).write_bytes(t.encode('utf-8'))
