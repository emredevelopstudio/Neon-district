using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Only installed by an explicit diagnostic command-line flag. Uses production
// selection, streaming, collision checks, transition and physics settling.
public sealed class NeonRoadFastTravelQa : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private NeonWorldMap map;
    private PrototypeCarController car;
    private Rigidbody body;
    private string output;
    private readonly List<string> results = new List<string>();
    private bool finished;
    private bool SouthOnly => Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-south-fasttravel-qa") >= 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-road-fasttravel-qa") >= 0 ||
            Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-south-fasttravel-qa") >= 0)
            new GameObject("Road fast travel diagnostic").AddComponent<NeonRoadFastTravelQa>();
    }

    private IEnumerator Start()
    {
        // Production discovery persists PlayerPrefs even in diagnostic runs.
        // Suppress its timer before the first Update; road targets and the
        // always-unlocked villa require no writes to the player's discoveries.
        var diagnosticMap = FindFirstObjectByType<NeonWorldMap>();
        if (diagnosticMap != null) typeof(NeonWorldMap).GetField("nextDiscovery", Private).SetValue(diagnosticMap, float.PositiveInfinity);
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-neon-road-qa-output") output = args[i + 1];
        if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output)) { Finish(false, "Absolute QA output required"); yield break; }
        Directory.CreateDirectory(output); Application.runInBackground = true;
        var work = Run();
        while (!finished)
        {
            object next = null; bool more = false; Exception error = null;
            try { more = work.MoveNext(); if (more) next = work.Current; }
            catch (Exception e) { error = e; }
            if (error != null) { Finish(false, error.ToString()); yield break; }
            if (!more) yield break;
            yield return next;
        }
    }

    private IEnumerator Run()
    {
        for (int i = 0; i < 15; i++) yield return null;
        float startupDeadline = Time.realtimeSinceStartup + 190f;
        while (NeonWorldLoading.IsLoading && Time.realtimeSinceStartup < startupDeadline) yield return null;
        Require(!NeonWorldLoading.IsLoading, "Startup loading has not released control");
        Require(NeonSaveSystem.IsDiagnosticRun, "Diagnostic save guard inactive");
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-road-fasttravel-native") >= 0)
        {
            int quality = QualitySettings.names.Length - 1;
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            QualitySettings.SetQualityLevel(quality, true);
            NeonGraphicsQuality.Apply(quality);
            for (int frame = 0; frame < 12; frame++) yield return null;
            Require(Screen.width == 1920 && Screen.height == 1080, "Native 1080p framebuffer unavailable");
            var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            File.WriteAllText(Path.Combine(output, "Settings.txt"), FormattableString.Invariant(
                $"Build={Application.buildGUID}\nGPU={SystemInfo.graphicsDeviceName}\nProfile={QualitySettings.names[quality]}\nFramebuffer={Screen.width}x{Screen.height}\nRenderScale={pipeline.renderScale:F2}\nUpscaler={pipeline.upscalingFilter}\n"));
        }
        car = FindFirstObjectByType<PrototypeCarController>(); map = FindFirstObjectByType<NeonWorldMap>();
        Require(car != null && map != null, "Production car/map unavailable"); body = car.GetComponent<Rigidbody>();
        var menu = FindFirstObjectByType<NeonPauseMenu>();
        if (menu != null && NeonPauseMenu.IsPaused) typeof(NeonPauseMenu).GetMethod("Resume", Private).Invoke(menu, null);
        Time.timeScale = 1f;
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Private).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) Require(villa.LeaveVilla(), "Leave villa failed");
        car.ClearDriverInput();
        float ready = Time.realtimeSinceStartup + 20f;
        while (!map.CanFastTravel && Time.realtimeSinceStartup < ready)
        { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; yield return null; }
        Require(map.CanFastTravel, "Initial physical readiness timed out: " + map.FastTravelBlockedReason);
        var lanes = NeonEuropeanRoadNetwork.Shared.Lanes;
        var targets = new List<NeonEuropeanRoadNetwork.Lane>();
        foreach (string category in new[] { "city:", "p5a2:", "p5a3:res:", "mountain", "motorway", "ramp", "circuit", "pit" })
        {
            NeonEuropeanRoadNetwork.Lane chosen = null; float length = 0f;
            foreach (var lane in lanes)
            {
                string id = lane.Road.SourceId;
                bool match = category == "mountain" ? id.Contains("mountain") :
                    category == "motorway" ? lane.Road.Kind == NeonEuropeanRoadNetwork.RoadKind.Motorway :
                    category == "ramp" ? lane.Road.Kind == NeonEuropeanRoadNetwork.RoadKind.Ramp :
                    category == "circuit" ? lane.Road.Kind == NeonEuropeanRoadNetwork.RoadKind.Circuit :
                    category == "pit" ? lane.Road.Kind == NeonEuropeanRoadNetwork.RoadKind.Pit : id.StartsWith(category, StringComparison.Ordinal);
                float size = NeonEuropeanRoadNetwork.Length(lane.Points);
                if (match && size > length) { chosen = lane; length = size; }
            }
            Require(chosen != null, "Missing road category " + category);
            targets.Add(chosen);
        }
        var traveling = typeof(NeonWorldMap).GetField("traveling", Private);
        var travel = typeof(NeonWorldMap).GetMethod("Travel", Private);
        NeonFastTravelPoints.Point last = null;
        var trips = new List<NeonFastTravelPoints.Point>();
        foreach (var lane in targets)
        {
            foreach (float fraction in lane.Road.SourceId.Contains("mountain") ? new[] { .25f, .75f } : new[] { .5f })
            {
            Vector3 sample = NeonEuropeanRoadNetwork.Sample(lane.Points, NeonEuropeanRoadNetwork.Length(lane.Points) * fraction);
            Vector2 click = new Vector2(sample.x, sample.z);
            bool selected = NeonRoadFastTravel.TrySelect(click, NeonGpsRoute.TargetLevel.Automatic, 6f, out var point, out string reason);
            if (!selected)
            {
                NeonRoadFastTravel.TrySelect(click, NeonGpsRoute.TargetLevel.Ground, 6f, out var lower, out _);
                NeonRoadFastTravel.TrySelect(click, NeonGpsRoute.TargetLevel.Upper, 6f, out var upper, out _);
                point = lower != null && Mathf.Abs(lower.Position.y - .8f - sample.y) < 2f ? lower : upper;
            }
            Require(point != null, "Selection failed for " + lane.Id + ": " + reason);
            trips.Add(point);
            }
        }
        Vector3 bridge = NeonPhase5A3Highway.LanePoint(-1000f, 1, 0);
        foreach (var level in new[] { NeonGpsRoute.TargetLevel.Ground, NeonGpsRoute.TargetLevel.Upper })
        {
            Require(NeonRoadFastTravel.TrySelect(new Vector2(bridge.x, bridge.z), level, 6f, out var point, out string reason),
                "Physical deck test selection failed: " + level + ": " + reason);
            trips.Insert(0, point);
        }
        trips.Insert(0, NeonFastTravelPoints.All[0]);
        if (SouthOnly)
        {
            trips.Clear();
            // Real road selections across the whole lower map, including the
            // world edge and opposite headings. These were absent from the
            // earlier acceptance, which selected only central/northern roads.
            foreach (Vector2 click in new[] { new Vector2(-3003.5f,-4200f), new Vector2(3.5f,-4500f),
                new Vector2(3003.5f,-4200f), new Vector2(-1500f,-4003.5f), new Vector2(1500f,-3996.5f),
                new Vector2(-3.5f,-4850f), new Vector2(-3003.5f,-4200f) })
            {
                Require(NeonRoadFastTravel.TrySelect(click, NeonGpsRoute.TargetLevel.Ground, 12f,
                    out var south, out string reason), "South road selection failed at " + click + ": " + reason);
                trips.Add(south);
            }
        }
        RigidbodyInterpolation expectedInterpolation = body.interpolation;
        for (int tripIndex = 0; tripIndex < trips.Count; tripIndex++)
        {
            var point = trips[tripIndex];
            body.angularVelocity = Vector3.zero;
            if (tripIndex == 0)
            {
                // Exercise the public M/pause-map entry while rolling on the
                // physically grounded chassis, rather than the dedicated QA
                // fast-travel entry or a stationary-velocity prerequisite.
                body.linearVelocity = car.transform.forward * 12f;
                Require(map.TryOpenMap(), "Public map unavailable while moving before " + point.Id + ": " + map.FastTravelBlockedReason);
                Require(map.CanFastTravel, "Grounded moving car cannot travel from the paused map: " + map.FastTravelBlockedReason);
                typeof(NeonWorldMap).GetMethod("CloseMap", Private).Invoke(map, null);
                Require(map.OpenFastTravel(), "Travel mode unavailable from the moving road car: " + map.FastTravelBlockedReason);
            }
            else
            {
                body.linearVelocity = Vector3.zero;
                Require(map.OpenFastTravel(), "Map unavailable before " + point.Id + ": " + map.FastTravelBlockedReason);
            }
            map.StartCoroutine((IEnumerator)travel.Invoke(map, new object[] { point }));
            float deadline = Time.realtimeSinceStartup + 120f;
            while ((bool)traveling.GetValue(map) && Time.realtimeSinceStartup < deadline) yield return null;
            Require(!(bool)traveling.GetValue(map) && !map.IsOpen && !body.isKinematic && car.enabled,
                "Arrival/control failed " + point.Id + " at " + body.position + ": " + map.FastTravelBlockedReason);
            Require(Vector3.Distance(body.position, point.Position) < 5f, "Wrong arrival position " + point.Id + ": " + map.FastTravelBlockedReason);
            int grounded = 0;
            foreach (var wheel in car.wheels) if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) grounded++;
            Require(grounded >= 3, "Wheel contact failed " + point.Id + ": " + map.FastTravelBlockedReason);
            Require(body.interpolation == expectedInterpolation, "Rigidbody interpolation was not restored after " + point.Id);
            if (SouthOnly)
            {
                var grass = FindFirstObjectByType<NeonInstancedGrass>();
                Require(grass != null && NeonWorldLoading.Succeeded && NeonWorldLoading.LastLoadSeconds < 45,
                    "Southern loading did not finish promptly: " + point.Position);
                grass.Coverage(Camera.main, out int visible, out int absent);
                Require(visible > 0 && absent == 0, "Missing grass in released driving view: " + grass.LoadingDiagnostic(point.Position, Camera.main));
                Require(Vector3.Distance(Camera.main.transform.position, body.position) < 25f, "Camera remained at the old travel origin");
                results.Add("PASS south loading " + tripIndex + " seconds=" + NeonWorldLoading.LastLoadSeconds.ToString("F3") +
                    " visible=" + visible + " missing=" + absent + " camera=" + Camera.main.transform.position +
                    " interpolation=" + body.interpolation);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(output, "South-arrival-" + tripIndex + ".png"));
                yield return null;
                // Exercise the actual camera mode switch between destinations;
                // every destination must prepare whichever view the player uses.
                var follow = FindFirstObjectByType<PrototypeFollowCamera>();
                if (follow != null) typeof(PrototypeFollowCamera).GetMethod("ToggleView", Private).Invoke(follow, null);
            }
            if (tripIndex == 0)
            {
                results.Add("PASS moving map and travel mode: public map at 12 m/s, grounded travel eligible, arrival settled");
                Debug.Log("ROAD FAST TRAVEL ARRIVAL " + results[results.Count - 1]);
            }
            results.Add("PASS " + point.Id + " position=" + body.position + " grounded=" + grounded);
            Debug.Log("ROAD FAST TRAVEL ARRIVAL " + results[results.Count - 1]);
            last = point;
            yield return null;
        }
        if (SouthOnly)
        {
            Finish(true, "Seven production southern road teleports, west/centre/east, world edge, repeat visit and driving-camera switches; complete visible vegetation and restored interpolation on every arrival");
            yield break;
        }
        // An occupied destination must restore the origin and controls.
        Vector3 origin = body.position;
        var finalLane = targets[targets.Count - 1];
        Vector3 blockedSample = NeonEuropeanRoadNetwork.Sample(finalLane.Points, NeonEuropeanRoadNetwork.Length(finalLane.Points) * .7f);
        Require(NeonRoadFastTravel.TrySelect(new Vector2(blockedSample.x, blockedSample.z), NeonGpsRoute.TargetLevel.Ground, 6f,
            out var blockedTarget, out _), "Blocked road selection failed");
        Require(Vector3.Distance(blockedTarget.Position, origin) > 10f, "Obstruction must be separated from origin");
        var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.name = "Road travel QA occupied destination"; obstacle.transform.position = blockedTarget.Position + Vector3.up;
        obstacle.transform.localScale = new Vector3(5f, 3f, 7f); Physics.SyncTransforms();
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        Require(map.OpenFastTravel(), "Map unavailable for obstruction test: " + map.FastTravelBlockedReason);
        map.StartCoroutine((IEnumerator)travel.Invoke(map, new object[] { blockedTarget }));
        float blockedDeadline = Time.realtimeSinceStartup + 120f;
        while ((bool)traveling.GetValue(map) && Time.realtimeSinceStartup < blockedDeadline) yield return null;
        Require(!(bool)traveling.GetValue(map) && map.IsOpen && !body.isKinematic && Vector3.Distance(origin, body.position) < .25f,
            "Occupied target failed safe return");
        Destroy(obstacle); results.Add("PASS occupied road: safe return and controls");
        typeof(NeonWorldMap).GetField("center", Private).SetValue(map, new Vector2(last.Position.x, last.Position.z));
        typeof(NeonWorldMap).GetField("worldSpan", Private).SetValue(map, 500f);
        typeof(NeonWorldMap).GetMethod("SelectRoadTravel", Private).Invoke(map, new object[] { new Vector2(last.Position.x, last.Position.z), 6f });
        string previews = Path.Combine(Path.GetDirectoryName(output), "Vorschauen");
        Directory.CreateDirectory(previews);
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(previews, "Schnellreise-Strassenziel.png"));
        yield return null; yield return null;
        typeof(NeonWorldMap).GetMethod("CloseMap", Private).Invoke(map, null);
        Require(!map.IsOpen && car.enabled && !body.isKinematic && Time.timeScale > 0f, "Controls not restored after occupied target");
        Finish(true, "Moving public map and travel mode, named villa, eight road categories, both bridge decks, mountain grades and occupied-target recovery passed");
    }

    private static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    private void Finish(bool passed, string message)
    {
        if (finished) return; finished = true;
        string report = (passed ? "PASS " : "FAIL ") + message + "\n" + string.Join("\n", results);
        if (!string.IsNullOrEmpty(output)) File.WriteAllText(Path.Combine(output, "Windows-QA.txt"), report);
        Debug.Log("ROAD FAST TRAVEL WINDOWS QA " + report);
        if (passed && Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-road-fasttravel-hold") >= 0)
        { Debug.Log("ROAD FAST TRAVEL UI HOLD: checks completed; vehicle ready for real mouse/keyboard input"); return; }
        Application.Quit(passed ? 0 : 1);
    }
}
