using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Optional player check for the plan-based map. Only runs with
//   -neon-skip-menu -neon-plan-map-shots <absolute folder>
// It opens the minimap and world map, captures fixed views and two GPS routes,
// writes Plan-Map-QA.txt and quits. Saving is never touched.
// Adding -neon-fasttravel-timing instead times a fixed series of fast travels
// (Fast-Travel-Timing.txt); -neon-fasttravel-sliced replays the old streaming.
public sealed class NeonPlanMapShots : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-plan-map-shots") < 0) return;
        if (FindFirstObjectByType<NeonPlanMapShots>() != null) return;
        var owner = new GameObject("Plan map shots (QA)");
        DontDestroyOnLoad(owner);
        owner.AddComponent<NeonPlanMapShots>();
    }

    private IEnumerator Start()
    {
        string[] args = Environment.GetCommandLineArgs();
        string output = null;
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-neon-plan-map-shots") output = args[i + 1];
        if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output)) { Debug.LogError("PLAN MAP QA: absolute output folder required"); Application.Quit(2); yield break; }
        Directory.CreateDirectory(output);
        var report = new List<string>();
        NeonWorldMap map = null;
        float deadline = Time.realtimeSinceStartup + 240f;
        while (Time.realtimeSinceStartup < deadline)
        {
            if (map == null) map = FindFirstObjectByType<NeonWorldMap>();
            if (map != null && map.CanOpenMap && Time.timeScale > 0f && !NeonWorldLoading.IsLoading) break;
            yield return null;
        }
        if (map == null || !map.CanOpenMap)
        {
            report.Add("FAIL map never became available");
            File.WriteAllLines(Path.Combine(output, "Plan-Map-QA.txt"), report);
            Application.Quit(1); yield break;
        }
        bool timing = Array.IndexOf(args, "-neon-fasttravel-timing") >= 0;
        bool roads = Array.IndexOf(args, "-neon-plan-roads-qa") >= 0;
        bool fps = Array.IndexOf(args, "-neon-plan-fps-ab") >= 0;
        IEnumerator inner = fps ? map.RunFpsComparison(output, report) : roads ? map.RunPlanRoadQa(output, report) : timing ? map.RunTravelTiming(report) : map.RunPlanShots(output, report);
        bool failed = false;
        while (true)
        {
            object current;
            try { if (!inner.MoveNext()) break; current = inner.Current; }
            catch (Exception e) { report.Add("FAIL " + e.Message); Debug.LogException(e); failed = true; break; }
            yield return current;
        }
        File.WriteAllLines(Path.Combine(output, fps ? "FPS-Vergleich.txt" : roads ? "Plan-Roads-QA.txt" : timing ? "Fast-Travel-Timing.txt" : "Plan-Map-QA.txt"), report);
        Debug.Log("PLAN MAP QA: " + (failed ? "FAIL" : "DONE") + " " + output);
        yield return null;
        Application.Quit(failed ? 1 : 0);
    }
}

public sealed partial class NeonWorldMap
{
    internal IEnumerator RunPlanShots(string output, List<string> report)
    {
        void Check(bool ok, string message)
        {
            report.Add((ok ? "PASS " : "FAIL ") + message);
            if (!ok) throw new InvalidOperationException(message);
        }
        bool complete = true;
        void Report(bool ok, string message) { report.Add((ok ? "PASS " : "FAIL ") + message); complete &= ok; }
        IEnumerator Shot(string name)
        {
            for (int i = 0; i < 12; i++) yield return null;
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return null; yield return null; yield return null;
            report.Add("SHOT " + name + ".png");
        }
        void View(Vector2 at, float span) { center = at; worldSpan = span; zoomAnimating = false; }

        report.Add("Screen=" + Screen.width + "x" + Screen.height + " car=" + car.transform.position.ToString("F0"));
        Check(PlanReady, "Master plan loaded: " + plan.Lines.Count + " lines, " + plan.Labels.Count + " labels");
        Check(NeonWorldBounds.Playable(car.transform.position), "Vehicle starts inside the playable world");
        for (int i = 0; i < 90; i++) yield return null;
        yield return Shot("1-Minimap");

        Check(TryOpenMap(), "World map opens");
        Rect viewport = LargeMapViewport(LargeMapPanel(), out _);
        FitWorld(viewport);
        yield return Shot("2-Gesamtkarte");
        View(NeonSuzukaSite.Bounds.center + new Vector2(-600f, 0f), 4200f);
        yield return Shot("3-Suzuka");
        View(new Vector2(4300f, -3300f), 3600f);
        yield return Shot("4-NeonRing");
        View(new Vector2(0f, 0f), 2600f);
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

        // Every POI sits inside the drawn frame and in playable ground.
        foreach (var place in mapPlaces)
        {
            bool inside = NeonMasterPlan.Frame.Contains(place.position) && NeonWorldBounds.Playable(place.target, 30f);
            report.Add((inside ? "PASS " : "FAIL ") + "POI " + place.id + " at " + place.position.ToString("F0") + " area=" + place.area);
        }

        foreach (var site in NeonDestinations.All)
        {
            RouteToDestination(site);
            Report(HasWaypoint && routeAvailable, "GPS route to " + site.Name + " (" + FormatDistance(gps.Distance) + ")");
        }
        // Every catalogue place must be reachable by GPS, close to its target.
        foreach (var place in mapPlaces)
        {
            PlanMapPlaceRoute(place, null);
            float gap = routeAvailable ? Vector2.Distance(gps.Points[gps.Points.Count - 1], Waypoint) : float.NaN;
            Report(HasWaypoint && routeAvailable && gap < 13f, "GPS route to place " + place.id + " (" + (routeAvailable ? FormatDistance(gps.Distance) + ", ends " + gap.ToString("F1") + " m away" : "none") + ")");
        }
        int meeting = mapPlaces.FindIndex(p => p.id == "motortreff");
        if (meeting >= 0)
        {
            PlanMapPlaceRoute(mapPlaces[meeting], null);
            View(mapPlaces[meeting].position + new Vector2(0f, 90f), 1500f);
            yield return Shot("6a-Route-Gleis7");
        }
        RouteToCircuit(NeonRingCircuit.Entrance);
        Report(HasWaypoint && routeAvailable, "GPS route to Neon Ring (" + FormatDistance(gps.Distance) + ")");
        RouteToCircuit(NeonSuzukaCircuit.Entrance);
        Report(HasWaypoint && routeAvailable, "GPS route to Suzuka (" + FormatDistance(gps.Distance) + ")");
        FitWorld(viewport);
        yield return Shot("6-Route-Suzuka");
        var westbogen = NeonDestinations.All[2];
        RouteToDestination(westbogen);
        View((Position(car.transform.position) + westbogen.GpsTarget) * .5f, 4200f);
        yield return Shot("7-Route-Westbogen");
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
    }

    // Drives the plan-road expansion through the real game: GPS reachability of
    // every built piece, then fast travel to a spread of pieces with a surface
    // audit (asphalt under every sample, nothing solid in the driving space),
    // standing FPS and a screenshot.
    internal IEnumerator RunPlanRoadQa(string output, List<string> report)
    {
        nextDiscovery = float.PositiveInfinity;
        report.Add("Summary: " + NeonWorldExpansionPlan.MasterPlanSummary);
        var pieces = new List<NeonWorldExpansionPlan.Road>();
        foreach (var r in NeonWorldExpansionPlan.Roads) if (r.masterPlan) pieces.Add(r);
        report.Add("Plan pieces: " + pieces.Count);
        // 1) GPS network contains every piece and reaches it from the villa.
        var router = new NeonGpsRoute();
        Vector3 home = new Vector3(0f, .8f, 40f);
        int inNetwork = 0, reachable = 0; var unreachable = new List<string>();
        foreach (var r in pieces)
        {
            Vector3 mid = r.points[r.points.Length / 2];
            bool selected = NeonRoadFastTravel.TrySelect(new Vector2(mid.x, mid.z), NeonGpsRoute.TargetLevel.Ground, 6f, out var point, out _);
            if (selected && point != null && point.Id.Contains("plan:")) inNetwork++;
            if (router.Calculate(home, new Vector2(mid.x, mid.z), NeonGpsRoute.TargetLevel.Ground) && router.Distance > 0f) reachable++;
            else if (unreachable.Count < 12) unreachable.Add(r.id);
        }
        report.Add((inNetwork == pieces.Count ? "PASS " : "WARN ") + "GPS lanes on plan pieces: " + inNetwork + "/" + pieces.Count);
        report.Add((reachable == pieces.Count ? "PASS " : "WARN ") + "GPS route villa -> piece: " + reachable + "/" + pieces.Count + (unreachable.Count > 0 ? " missing e.g. " + string.Join(", ", unreachable) : ""));
        yield return null;
        // 2) Visit the longest piece of each cell (at most 16 stops).
        var best = new Dictionary<Vector2Int, NeonWorldExpansionPlan.Road>();
        foreach (var r in pieces)
        {
            var key = new Vector2Int(r.cellX, r.cellZ);
            if (!best.TryGetValue(key, out var other) || other.length < r.length) best[key] = r;
        }
        var stops = new List<NeonWorldExpansionPlan.Road>(best.Values);
        stops.Sort((a, b) => b.length.CompareTo(a.length));
        if (stops.Count > 16) stops.RemoveRange(16, stops.Count - 16);
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        var audited = new HashSet<string>(); var obstacles = new Dictionary<string, int>();
        int samples = 0, onRoad = 0, holes = 0, blocked = 0, shot = 0;
        float fpsSum = 0f, fpsMin = float.PositiveInfinity; int fpsCount = 0;
        foreach (var stop in stops)
        {
            Vector3 mid = stop.points[stop.points.Length / 2];
            if (!NeonRoadFastTravel.TrySelect(new Vector2(mid.x, mid.z), NeonGpsRoute.TargetLevel.Ground, 6f, out var point, out string reason) || point == null)
            { report.Add("WARN no fast-travel target on " + stop.id + ": " + reason); continue; }
            float ready = Time.realtimeSinceStartup + 60f;
            while ((traveling || !CanFastTravel || Time.timeScale <= 0f || IsOpen || NeonWorldLoading.IsLoading) && Time.realtimeSinceStartup < ready) yield return null;
            for (int i = 0; i < 20; i++) yield return null;
            if (!OpenFastTravel()) { report.Add("FAIL fast travel unavailable before " + stop.id + ": " + FastTravelBlockedReason); yield break; }
            yield return null;
            StartCoroutine(Travel(point));
            yield return null;
            float limit = Time.realtimeSinceStartup + 120f;
            while (traveling && Time.realtimeSinceStartup < limit) yield return null;
            Vector3 at = car.transform.position;
            bool arrived = !traveling && Vector2.Distance(new Vector2(at.x, at.z), new Vector2(point.Position.x, point.Position.z)) < 25f;
            RaycastHit under = default; bool hitUnder = false; float nearestHit = float.PositiveInfinity;
            foreach (var h in Physics.RaycastAll(at + Vector3.up * 2f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
                if (!h.collider.transform.IsChildOf(car.transform) && h.distance < nearestHit) { nearestHit = h.distance; under = h; hitUnder = true; }
            bool grounded = hitUnder && under.collider.GetComponent<NeonExpansionSurface>() != null;
            if (traveling) report.Add("FAIL travel still loading after 120 s: " + travelNotice);
            report.Add((arrived ? "PASS " : "FAIL ") + "arrive " + stop.id + " (" + stop.planClass + ", " + stop.length.ToString("F0") + " m) at " + at.ToString("F0") +
                " in " + LastTravelSeconds.ToString("F1") + " s, surface=" + (hitUnder ? under.collider.name : "none") + (grounded ? "" : " (not infill)"));
            if (!arrived) continue;
            // Standing FPS for three seconds.
            for (int i = 0; i < 30; i++) yield return null;
            int frames = 0; float started = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - started < 3f) { frames++; yield return null; }
            float fps = frames / (Time.realtimeSinceStartup - started);
            fpsSum += fps; fpsCount++; fpsMin = Mathf.Min(fpsMin, fps);
            report.Add("  fps=" + fps.ToString("F1"));
            if (shot < 8) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(output, "Strasse-" + (++shot) + ".png")); yield return null; }
            // Audit every plan piece whose chunk is loaded.
            foreach (var r in pieces)
            {
                if (audited.Contains(r.id) || streamer == null || streamer.transform.Find($"Chunk {r.cellX:D2}-{r.cellZ:D2}") == null) continue;
                audited.Add(r.id);
                float run = 0f, next = 10f;
                for (int i = 1; i < r.points.Length; i++)
                {
                    run += Vector3.Distance(r.points[i - 1], r.points[i]);
                    if (run < next || run > r.length - 10f) continue;
                    next = run + 6f;
                    Vector3 c = r.points[i], d = r.points[i] - r.points[i - 1]; d.y = 0f;
                    Vector3 right = new Vector3(d.z, 0f, -d.x).normalized;
                    foreach (float off in new[] { -r.width * .5f + 1f, 0f, r.width * .5f - 1f })
                    {
                        samples++;
                        Vector3 o = c + right * off;
                        if (!Physics.Raycast(o + Vector3.up * 6f, Vector3.down, out var hit, 9f, ~0, QueryTriggerInteraction.Ignore)) { holes++; Count(obstacles, "no hit @" + r.id); continue; }
                        if (NeonRoadFastTravel.IsRoadSurface(hit.collider) && Mathf.Abs(hit.point.y - o.y) < .35f) { onRoad++; continue; }
                        if (hit.point.y < o.y - .3f) { holes++; Count(obstacles, "hole over " + hit.collider.name); continue; }
                        blocked++; Count(obstacles, hit.collider.name + " @" + r.id);
                    }
                    // Driving space: a 1.2 m sphere at roof height along the centreline.
                    foreach (var col in Physics.OverlapSphere(c + Vector3.up * 1.4f, 1.2f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (col.attachedRigidbody != null || NeonRoadFastTravel.IsRoadSurface(col) || col.GetComponent<NeonExpansionSurface>() != null) continue;
                        if (col.transform.IsChildOf(car.transform) || col is TerrainCollider) continue;
                        Count(obstacles, "solid " + col.name + " @" + r.id);
                    }
                }
                if (audited.Count % 20 == 0) yield return null;
            }
        }
        report.Add("Audited pieces: " + audited.Count + "/" + pieces.Count + "; surface samples=" + samples + " on asphalt=" + onRoad + " holes=" + holes + " covered=" + blocked);
        var list = new List<KeyValuePair<string, int>>(obstacles);
        list.Sort((a, b) => b.Value.CompareTo(a.Value));
        for (int i = 0; i < Mathf.Min(40, list.Count); i++) report.Add("  issue x" + list[i].Value + ": " + list[i].Key);
        if (fpsCount > 0) report.Add("FPS standing on plan roads: average " + (fpsSum / fpsCount).ToString("F1") + ", lowest " + fpsMin.ToString("F1") + " over " + fpsCount + " stops");
        report.Add((samples > 0 && onRoad >= samples * .97f ? "PASS " : "WARN ") + "drivable surface " + (samples > 0 ? (100f * onRoad / samples).ToString("F1") : "0") + "%");
    }
    static void Count(Dictionary<string, int> map, string key) { map.TryGetValue(key, out int v); map[key] = v + 1; }


    // Same six points on existing kilometre axes with and without the plan
    // roads (-neon-masterplan-roads-off): average FPS and 1% low after the
    // streamer has finished, camera looking along the axis.
    internal IEnumerator RunFpsComparison(string output, List<string> report)
    {
        nextDiscovery = float.PositiveInfinity;
        report.Add("Mode=" + (NeonWorldExpansionPlan.MasterPlanRoadsEnabled ? "plan roads ON" : "plan roads OFF") + "; " + NeonWorldExpansionPlan.MasterPlanSummary);
        report.Add("GPU=" + SystemInfo.graphicsDeviceName + " Screen=" + Screen.width + "x" + Screen.height + " Quality=" + QualitySettings.names[QualitySettings.GetQualityLevel()]);
        var probes = new[] { new Vector2(-1000f, 1500f), new Vector2(1000f, -1500f), new Vector2(2000f, 500f), new Vector2(-1000f, -2500f), new Vector2(3000f, -2000f), new Vector2(0f, 2500f) };
        var streamer = FindFirstObjectByType<NeonWorldStreamer>();
        float sum = 0f, lowSum = 0f; int count = 0;
        foreach (var probe in probes)
        {
            if (!NeonRoadFastTravel.TrySelect(probe, NeonGpsRoute.TargetLevel.Ground, 12f, out var point, out string reason) || point == null)
            { report.Add("WARN no road at " + probe + ": " + reason); continue; }
            float ready = Time.realtimeSinceStartup + 60f;
            while ((traveling || !CanFastTravel || Time.timeScale <= 0f || IsOpen || NeonWorldLoading.IsLoading) && Time.realtimeSinceStartup < ready) yield return null;
            for (int i = 0; i < 20; i++) yield return null;
            if (!OpenFastTravel()) { report.Add("FAIL fast travel unavailable at " + probe); continue; }
            yield return null;
            StartCoroutine(Travel(point));
            yield return null;
            float limit = Time.realtimeSinceStartup + 120f;
            while (traveling && Time.realtimeSinceStartup < limit) yield return null;
            if (traveling) { report.Add("FAIL travel stuck at " + probe); yield break; }
            // Let the streamer finish the whole neighbourhood.
            float idleSince = -1f, settle = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < settle)
            {
                if (streamer != null && streamer.HasPendingBuild) idleSince = -1f;
                else if (idleSince < 0f) idleSince = Time.realtimeSinceStartup;
                else if (Time.realtimeSinceStartup - idleSince > 2f) break;
                yield return null;
            }
            var times = new List<float>(); float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 6f) { yield return null; times.Add(Time.unscaledDeltaTime); }
            times.Sort();
            float avg = 0f; foreach (var t in times) avg += t; avg /= Mathf.Max(1, times.Count);
            int lowCount = Mathf.Max(1, times.Count / 100); float low = 0f;
            for (int i = times.Count - lowCount; i < times.Count; i++) low += times[i]; low /= lowCount;
            float fps = 1f / avg, lowFps = 1f / low;
            sum += fps; lowSum += lowFps; count++;
            report.Add($"  probe {probe}: fps={fps:F1} 1%low={lowFps:F1} frames={times.Count}");
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, "FPS-" + count + ".png"));
            yield return null;
        }
        if (count > 0) report.Add($"AVERAGE fps={sum / count:F1} 1%low={lowSum / count:F1} over {count} probes");
    }

    internal IEnumerator RunTravelTiming(List<string> report)
    {
        // Discovery would persist PlayerPrefs; QA ids also skip race menus.
        nextDiscovery = float.PositiveInfinity;
        var trips = new[]
        {
            new NeonFastTravelPoints.Point("qa-neon-ring", "Neon Ring", NeonRingSite.FastTravelPosition, NeonRingSite.FastTravelHeading, true),
            new NeonFastTravelPoints.Point("qa-raceway", "Neon Ridge", new Vector3(2000f, .8f, 630f), 0f, true),
            new NeonFastTravelPoints.Point("qa-villa", "Villa", new Vector3(0f, .8f, 40f), 0f, true),
            new NeonFastTravelPoints.Point("qa-fontanelles", "Fontanelles", NeonFontanellesHouse.RoadArrival, 90f, true),
            new NeonFastTravelPoints.Point("qa-suzuka", "Suzuka", NeonSuzukaCircuit.StartGridPosition, NeonSuzukaCircuit.StartGridRotation.eulerAngles.y, true),
            new NeonFastTravelPoints.Point("qa-villa-2", "Villa", new Vector3(0f, .8f, 40f), 0f, true),
        };
        report.Add("Mode=" + (SlicedTravelStreaming ? "sliced (old)" : "burst (new)") + " Screen=" + Screen.width + "x" + Screen.height + " GPU=" + SystemInfo.graphicsDeviceName);
        float total = 0f;
        foreach (var trip in trips)
        {
            float ready = Time.realtimeSinceStartup + 30f;
            while ((!CanFastTravel || Time.timeScale <= 0f || IsOpen) && Time.realtimeSinceStartup < ready) yield return null;
            for (int i = 0; i < 30; i++) yield return null;
            if (!OpenFastTravel()) { report.Add("FAIL could not open fast travel before " + trip.Name + ": " + FastTravelBlockedReason); yield break; }
            yield return null;
            float started = Time.realtimeSinceStartup;
            StartCoroutine(Travel(trip));
            yield return null;
            float limit = started + 120f;
            while (traveling && Time.realtimeSinceStartup < limit) yield return null;
            float seconds = Time.realtimeSinceStartup - started;
            bool arrived = !traveling && Vector2.Distance(new Vector2(car.transform.position.x, car.transform.position.z), new Vector2(trip.Position.x, trip.Position.z)) < 40f;
            report.Add((arrived ? "PASS " : "FAIL ") + trip.Name + ": " + seconds.ToString("F2") + " s (" + travelNotice + ")");
            if (!arrived) yield break;
            total += seconds;
        }
        report.Add("TOTAL " + total.ToString("F2") + " s for " + trips.Length + " trips, average " + (total / trips.Length).ToString("F2") + " s");
    }
}
