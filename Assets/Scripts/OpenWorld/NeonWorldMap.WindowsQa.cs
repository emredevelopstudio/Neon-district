#if UNITY_EDITOR
using PlayerPrefs = NeonEditorTestPlayerPrefs;
#else
using PlayerPrefs = NeonCityQaPlayerPrefs;
#endif
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Opt-in acceptance fixture, shipped inert. Uses the production map, selector,
// travel coroutine and physical wheel contacts; never changes PlayerPrefs.
public sealed class NeonWorldMapUiQa : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-worldmap-ui-qa") >= 0)
            new GameObject("World map acceptance").AddComponent<NeonWorldMapUiQa>();
    }
    IEnumerator Start()
    {
        Application.runInBackground = true;
        string[] args = Environment.GetCommandLineArgs(); string output = null;
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-neon-worldmap-output") output = args[i + 1];
        if (output == null || !Path.IsPathRooted(output)) { Debug.LogError("Map QA requires absolute output"); Application.Quit(1); yield break; }
        Directory.CreateDirectory(output);
        yield return null; yield return null;
        float deadline = Time.realtimeSinceStartup + 190;
        while (NeonWorldLoading.IsLoading && Time.realtimeSinceStartup < deadline) yield return null;
        var map = FindFirstObjectByType<NeonWorldMap>();
        if (map == null) { Application.Quit(1); yield break; }
        var pending = new Stack<IEnumerator>(); pending.Push(map.RunMapUiQa(output));
        while (pending.Count > 0)
        {
            object next = null; bool more = false; Exception error = null;
            try { more = pending.Peek().MoveNext(); if (more) next = pending.Peek().Current; } catch (Exception e) { error = e; }
            if (error != null)
            {
                File.WriteAllText(Path.Combine(output, "QA-FAILED.txt"), error.ToString()); Debug.LogException(error);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(output, "QA-Failure.png"));
                yield return null; yield return null;
                Application.Quit(1); yield break;
            }
            if (!more) { pending.Pop(); continue; }
            if (next is IEnumerator nested) { pending.Push(nested); continue; }
            yield return next;
        }
        Debug.Log("WORLD MAP UI QA AUTOMATED PASS; manual input check ready. F8 captures, F10 finishes.");
    }
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.F8))
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-neon-worldmap-output")
                ScreenCapture.CaptureScreenshot(Path.Combine(args[i + 1], "Manual-" + DateTime.Now.ToString("HHmmss") + ".png"));
        }
        if (Input.GetKeyDown(KeyCode.F10)) Application.Quit(0);
    }
}

public sealed partial class NeonWorldMap
{
    internal IEnumerator RunMapUiQa(string output)
    {
        var report = new List<string>();
        void Check(bool ok, string message)
        { if (!ok) throw new InvalidOperationException(message); report.Add("PASS " + message); Debug.Log("MAP UI " + report[report.Count - 1]); }
        IEnumerator Shot(string name)
        { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png")); yield return null; yield return null; }
        Check(NeonSaveSystem.IsDiagnosticRun, "Diagnostic save guard active");
        Check(Application.productName == "NeonDistrictUnity", "Normal main-build product profile");
        Check(!NeonWorldLoading.IsLoading, "Startup released controls");
        Check(Physics.simulationMode == SimulationMode.FixedUpdate, "Main build uses automatic physics");
        float ready = Time.realtimeSinceStartup + 35;
        while (!CanFastTravel && Time.realtimeSinceStartup < ready) yield return null;
        Check(CanFastTravel, "Grounded vehicle is eligible: " + FastTravelBlockedReason);
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        for (int i = 0; i < 12; i++) yield return null;
        var sceneCamera = Camera.main;
        Check(sceneCamera != null, "Gameplay camera exists");
        int originalSceneMask = sceneCamera.cullingMask;
        Check(TryOpenMap(), "Public map opens");
        Check(sceneCamera.enabled && sceneCamera.cullingMask == (keepMapSceneRendering ? originalSceneMask : 0), "Opaque map rendering policy preserves the active streaming camera");
        Check(Screen.width == 1920 && Screen.height == 1080, "Native 1920x1080 framebuffer");
        Check(IsOpen && Time.timeScale == 0 && !car.enabled, "Map suspends car controls and physics");
        EnsurePresentation();
        Rect viewport = LargeMapViewport(LargeMapPanel(), out _);
        FitWorld(viewport);
        int expectedPlaces = 10 + (NeonUsedCarMarket.Lot != null ? 1 : 0) + (NeonCitySprintData.Current?.routes?.Length ?? 0) + NeonDestinations.All.Count + NeonFastTravelPoints.All.Length;
        Check(mapPlaces.Count == expectedPlaces, "Catalogue includes every existing place and travel point: " + mapPlaces.Count + "/" + expectedPlaces);
        var uniqueIds = new HashSet<string>();
        foreach (var place in mapPlaces) Check(uniqueIds.Add(place.id), "Unique map identity " + place.id);
        report.Add("CataloguePlaces=" + mapPlaces.Count + " TravelPoints=" + NeonFastTravelPoints.All.Length);
        Check(markerView.configuration == markerConfig && markerConfig.categories.Length == 11, "Shared prefab/catalogue covers every category");
        Check(NeonWorldStreamer.WorldMin == -5000, "Existing 10 by 10 km world retained");
        yield return RunCartographyQa(output, report);
        yield return Shot("01-Weltkarte-Uebersicht-1920x1080");
        for (int categoryIndex = 0; categoryIndex <= (int)NeonMapCategory.Place; categoryIndex++)
        {
            SetFilters(false); visibleCategories[categoryIndex] = true; LayoutMarkerGroups(viewport);
            int actual = 0;
            for (int g = 0; g < activeGroups; g++) foreach (int item in markerGroups[g].items)
            { Check((int)mapPlaces[item].kind == categoryIndex, "Filter isolates " + markerConfig.Get((NeonMapCategory)categoryIndex).title + " / " + mapPlaces[item].id); actual++; }
            Check(actual == categoryCounts[categoryIndex], "All category points remain visible in full overview: " + categoryIndex);
            yield return Shot("Filter-" + categoryIndex + "-" + ((NeonMapCategory)categoryIndex));
        }
        SetFilters(true); LayoutMarkerGroups(viewport);
        Check(activeGroups < mapPlaces.Count, "Nearby points are grouped without discarding places");
        int originalCount = mapPlaces.Count;
        for (int i = originalCount; i < 2000; i++) mapPlaces.Add(mapPlaces[i % originalCount]);
        LayoutMarkerGroups(viewport);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        for (int repeat = 0; repeat < 20; repeat++) LayoutMarkerGroups(viewport);
        timer.Stop();
        report.Add("Layout stress: 2000 repeated real-data points, mean ms=" + (timer.Elapsed.TotalMilliseconds / 20).ToString("F3"));
        mapPlaces.RemoveRange(originalCount, mapPlaces.Count - originalCount); LayoutMarkerGroups(viewport);
        for (int g = 0; g < activeGroups; g++)
        {
            Check(SelectUnifiedMarker(markerGroups[g].screen, viewport), "Displayed group is selectable " + g);
            Check(selectedPlace >= 0, "Selection opens place details " + g);
        }
        selectedPlace = mapPlaces.FindIndex(p => p.id == "westbogen");
        RouteToDestination(NeonDestinations.All[2]);
        Check(HasWaypoint && Vector2.Distance(Waypoint, NeonDestinations.All[2].GpsTarget) < .01f && routeAvailable, "Dealer waypoint calculates a production GPS route");
        yield return Shot("02-Haendler-Infokarte-GPS");
        foreach (var site in NeonDestinations.All)
        { RouteToDestination(site); Check(HasWaypoint && routeAvailable, "GPS route to " + site.Name); }
        foreach (Vector3 entrance in new[] { NeonRidgeEntrance.Center, NeonRingCircuit.Entrance, NeonSuzukaCircuit.Entrance })
        { RouteToCircuit(entrance); Check(HasWaypoint && routeAvailable, "Race GPS route " + entrance); }
        var failedRoutes = new List<string>();
        foreach (var place in mapPlaces)
        {
            PlanMapPlaceRoute(place, null);
            bool ok = HasWaypoint && routeAvailable;
            string result = (ok ? "PASS " : "FAIL ") + "Infocard GPS route to catalogue place " + place.id + " target=" + place.target;
            report.Add(result); Debug.Log("MAP UI " + result);
            if (!ok) failedRoutes.Add(place.id);
            if (place.travel != null && place.travel.Id == NeonFastTravelPoints.SuzukaId)
                Check(Vector2.Distance(Waypoint, Position(NeonSuzukaCircuit.Entrance)) < .1f, "Suzuka travel marker uses the public GPS entrance outside travel mode");
        }
        File.WriteAllLines(Path.Combine(output, "QA-Routes.txt"), report);
        Check(failedRoutes.Count == 0, "All catalogue GPS routes available: " + string.Join(", ", failedRoutes));
        Vector3 deckSample = NeonPhase5A3Highway.LanePoint(-1000f, 1, 0);
        Check(NeonRoadFastTravel.TrySelect(Position(deckSample), NeonGpsRoute.TargetLevel.Upper, 6, out var deckPoint, out _), "Upper deck selection is available");
        WaypointLevel = NeonGpsRoute.TargetLevel.Upper; PlanMapPlaceRoute(null, deckPoint);
        Check(HasWaypoint && WaypointLevel == NeonGpsRoute.TargetLevel.Upper && Vector2.Distance(Waypoint, Position(deckPoint.Position)) < .1f,
            "Infocard GPS action preserves the selected upper deck");
        WaypointLevel = NeonGpsRoute.TargetLevel.Ground;
        Check(NeonRoadFastTravel.TrySelect(Position(deckSample), WaypointLevel, 6, out var groundPoint, out _), "Ground road selection is available");
        PlanMapPlaceRoute(null, groundPoint);
        Check(HasWaypoint && WaypointLevel == NeonGpsRoute.TargetLevel.Ground, "Infocard GPS action preserves ground level");
        selectedPlace = mapPlaces.FindIndex(p => p.id == "garage"); center = geometry.Garage; worldSpan = 1250;
        yield return Shot("03-Innenstadt-Markergruppen");
        foreach (var resolution in new[] { new Vector2Int(1280, 720), new Vector2Int(1728, 720) })
        {
            Screen.SetResolution(resolution.x, resolution.y, FullScreenMode.Windowed);
            for (int i = 0; i < 15; i++) yield return null;
            viewport = LargeMapViewport(LargeMapPanel(), out _);
            Check(Screen.width == resolution.x && Screen.height == resolution.y && viewport.width > 100 && viewport.height > 100,
                "Responsive map viewport " + Screen.width + "x" + Screen.height);
            yield return Shot("04-Skalierung-" + resolution.x + "x" + resolution.y);
        }
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        for (int i = 0; i < 15; i++) yield return null;
        viewport = LargeMapViewport(LargeMapPanel(), out _); FitWorld(viewport);
        Vector2 mouse = viewport.center + new Vector2(50, 25);
        Vector2 anchor = ScreenToWorld(mouse, viewport, center, worldSpan);
        float span = worldSpan; ZoomAt(mouse, viewport, .6f);
        float zoomDeadline = Time.realtimeSinceStartup + 3;
        while (zoomAnimating && Time.realtimeSinceStartup < zoomDeadline) yield return null;
        Check(worldSpan < span && Vector2.Distance(anchor, ScreenToWorld(mouse, viewport, center, worldSpan)) < 1, "Smooth zoom preserves cursor anchor");
        FitWorld(viewport); float overviewSpan = worldSpan;
        foreach (float testSpan in new[] { overviewSpan, 1200f })
        {
            FitWorld(viewport); worldSpan = testSpan; selectedPlace = -1;
            if (testSpan < 2000) center = geometry.Garage;
            for (int warmup = 0; warmup < 20; warmup++) yield return null;
            Check(Application.isFocused, "Foreground map FPS sample begins");
            bool focusHeld = true;
            var frames = new List<float>(800); float until = Time.realtimeSinceStartup + 6;
            while (Time.realtimeSinceStartup < until) { focusHeld &= Application.isFocused; frames.Add(Time.unscaledDeltaTime); yield return null; }
            Check(focusHeld, "Foreground map FPS sample remains focused");
            frames.Sort(); float sum = 0; foreach (float delta in frames) sum += delta;
            report.Add("FPS span=" + testSpan + " samples=" + frames.Count + " mean=" + (frames.Count / sum).ToString("F1") +
                " p95ms=" + (frames[Mathf.Min(frames.Count - 1, Mathf.FloorToInt(frames.Count * .95f))] * 1000).ToString("F2"));
        }
        CloseMap();
        Check(Time.timeScale > 0 && car.enabled && HasWaypoint, "Close restores controller and retains GPS waypoint");
        Check(sceneCamera.enabled && sceneCamera.cullingMask == originalSceneMask, "Closing restores the exact gameplay camera mask");
        yield return RunCartographyMiniQa(output, report);
        yield return Shot("05-Minimap-mit-GPS");
        Check(OpenFastTravel(), "Public fast travel opens");
        fastTravelMode = true; selectedPlace = mapPlaces.FindIndex(p => p.id == "travel:villa"); SelectPlaceTravel(mapPlaces[selectedPlace]);
        center = geometry.Garage; worldSpan = 900;
        yield return Shot("06-Schnellreise-Infokarte");
        var point = Array.Find(NeonFastTravelPoints.All, p => p.Id == "villa");
        yield return Travel(point);
        Check(!traveling && !IsOpen && car.enabled && CanFastTravel && Vector3.Distance(car.transform.position, point.Position) < 5, "Named villa travel arrives with grounded controls");
        Check(OpenFastTravel(), "Road travel entry opens after named trip");
        Vector2 roadClick = new Vector2(3.5f, 200);
        SelectRoadTravel(roadClick, 12);
        Check(SelectedTravelPoint != null && SelectedTravelPoint.RoadTarget, "Existing road selector chooses a safe road target");
        var roadPoint = SelectedTravelPoint;
        yield return Travel(roadPoint);
        Check(!traveling && !IsOpen && car.enabled && CanFastTravel && Vector3.Distance(car.transform.position, roadPoint.Position) < 5, "Road travel arrives with grounded controls");
        Check(OpenFastTravel(), "Circuit travel entry opens");
        var circuitPoint = Array.Find(NeonFastTravelPoints.All, p => p.Id == NeonFastTravelPoints.SuzukaId);
        yield return Travel(circuitPoint);
        var raceMenu = FindFirstObjectByType<NeonSuzukaLapTimer>();
        Check(raceMenu != null && raceMenu.RaceMenuOpen, "Suzuka travel preserves the production race selection menu");
        yield return Shot("07-Rennstreckenauswahl-Suzuka");
        Check(raceMenu.StartModeFromRaceMenu(false) && !raceMenu.RaceMenuOpen && car.enabled && Time.timeScale > 0,
            "Existing circuit free-drive selection restores controls");
        Check(sceneCamera.enabled && sceneCamera.cullingMask == originalSceneMask, "All travel and race-menu transitions restore scene rendering");
        ClearWaypoint(); Check(!HasWaypoint, "Clear waypoint removes GPS target");
        report.Add("GPU=" + SystemInfo.graphicsDeviceName + " API=" + SystemInfo.graphicsDeviceType + " Resolution=" + Screen.width + "x" + Screen.height);
        report.Add("OpaqueWorldMask=" + !keepMapSceneRendering);
        report.Add("Quality=" + QualitySettings.names[QualitySettings.GetQualityLevel()] + " VSync=" + QualitySettings.vSyncCount + " TargetFPS=" + Application.targetFrameRate);
        report.Add("BuildGUID=" + Application.buildGUID + " Diagnostic=true; no save writes; existing discovery locks respected");
        File.WriteAllLines(Path.Combine(output, "QA-Automated.txt"), report);
        TryOpenMap(); FitWorld(LargeMapViewport(LargeMapPanel(), out _)); selectedPlace = -1;
    }
}
