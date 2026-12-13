using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Opt-in acceptance fixture. Camera setup and independent route placement are
// reported separately from physical wheel-driven motion. No normal save writes.
[DefaultExecutionOrder(26000)]
public sealed class NeonDowntownQa : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] public sealed class Sample
    {
        public string district, phase, screenshot;
        public bool passed, focused = true, framebufferValid;
        public int frames, framesOver33Ms, framesOver50Ms, width, height, renderFrames;
        public float fps, onePercentLowFps, p95Ms, maximumMs;
        public double cpuMedianMs = -1, gpuMedianMs = -1;
        public double drawCallsMedian = -1, setPassMedian = -1, trianglesMedian = -1;
        public double profilerMainThreadMedianMs = -1, profilerRenderThreadMedianMs = -1;
        public int drawCallsSamples, setPassSamples, trianglesSamples, profilerMainThreadSamples, profilerRenderThreadSamples;
        public Vector3 cameraPosition, cameraEuler;
        public float cameraFieldOfView;
    }
    [Serializable] public sealed class Drive
    {
        public string district, phase, error;
        public bool passed, cameraSetupSnapped;
        public Vector3 start, end, lastPosition;
        public int initialPlacements, inRoutePoseResets, motionOutliers, physicsSteps, roadWheelSteps, collisionEvents, asphaltFailures;
        public float plannedMetres, reachedMetres, actualMetres, maximumLaneError, maximumSpeedKmh, seconds;
        public Sample timing;
    }
    [Serializable] public sealed class Finding { public string kind, collider, roadId; public Vector3 position; }
    [Serializable] public sealed class Detail
    {
        public string key, phase, screenshot;
        public bool passed, actualPlacedAsset;
        public Vector3 assetPosition, boundsCenter, boundsSize, eye, target;
    }
    [Serializable] public sealed class RoadSurvey
    {
        public string id, kind;
        public int inBoundsSamples, supportProbes, obstacleProbes, unsupported, obstructed, outsideProbes, unloadedAttempts, ownSurfaceProbes, joinedSurfaceProbes;
        public float maximumHeightError;
        public List<string> supportOwners = new List<string>();
    }
    [Serializable] public sealed class FuelAccess
    {
        public string id;
        public bool complete, passed;
        public Vector2 owner, apronStart, apronEnd;
        public Rect mouth;
        public int surfaceSamples, mouthSamples, missingSupport, wrongSurface, heightFailures, aisleObstacleQueries, obstacles;
        public float maximumHeightError;
    }
    [Serializable] public sealed class Report
    {
        public bool passed, reference, saveProtected, muted, foregroundRequired = true, viewsOnly, physicalOnly, profileCounters, detailViewsRequested, detailedArchitectureReady, treeBankReady;
        public string error, startedUtc, finishedUtc, unity, cpu, gpu, graphicsApi, quality, build;
        public float renderScale, shadowDistance;
        public int width, height, loadedChunks, servicedRoots, cityRenderers, cityColliders, roadSupportProbes, roadObstacleProbes;
        public int unsupportedProbes, obstructedProbes, emergencySupportBefore, emergencySupportAfter;
        public int propsChecks, propsGroups, propsExpected, propsSpawned, propsMissing;
        public int baseRoadSupportProbes, baseRoadObstacleProbes, acceptedRoadSupportProbes, acceptedRoadObstacleProbes;
        public int acceptedCityRoadsExpected, acceptedInBoundsRoads, acceptedCityRoadsCovered;
        public int fuelApronsExpected, fuelApronsChecked, fuelSurfaceSamples, fuelMouthSamples, fuelHeightFailures, fuelMissingSupport, fuelWrongSurface, fuelAisleQueries, fuelObstacles;
        public List<FuelAccess> fuelAccess = new List<FuelAccess>();
        public List<RoadSurvey> roadSurveys = new List<RoadSurvey>();
        public List<Sample> views = new List<Sample>();
        public List<Drive> drives = new List<Drive>();
        public List<Finding> findings = new List<Finding>();
        public List<Detail> details = new List<Detail>();
        public string scope = "Twelve native district camera probes (six districts by day/night), twelve independent 160m straight physical lane fixtures, 20m-spaced existing navigation lane samples and 10m-spaced accepted city-road polyline samples with three safe lateral offsets. Road probes are restricted to loaded [-980,980] downtown bounds; per-road coverage/exclusions are explicit. Camera repositioning is setup; physical routes have one initial placement and no in-route pose resets. Finite route/sample coverage does not certify every street, facade, junction or manual driving scenario. Foreground focus and nonblank 1920x1080 framebuffer are required. Loading and image writes are excluded from frame timings.";
        public string counterScope = "Optional ProfilerRecorder counters may lag one frame. Each channel records its available sample count; -1 means unavailable. FrameTiming CPU/GPU and profiler main/render thread values are distinct measurements, not additive causal costs.";
    }
    struct Site
    {
        public string name; public Vector3 eye, target, start;
        public Site(string name, float x, float z)
        {
            this.name = name; start = new Vector3(x + 3.5f, .85f, z);
            eye = new Vector3(x + 7, 2.1f, z + 12);
            target = new Vector3(x + 43, 13, z + 48);
        }
    }
    static readonly Site[] Sites =
    {
        new Site("Residential", -500, -700), new Site("OldTown", 500, -700),
        new Site("Shopping", -500, -200), new Site("Entertainment", 500, -200),
        new Site("Downtown", -500, 550), new Site("Business", 500, 550)
    };
    readonly Report report = new Report();
    readonly FrameTiming[] nativeTiming = new FrameTiming[1];
    readonly List<float> frameMs = new List<float>();
    readonly List<double> cpuMs = new List<double>(), gpuMs = new List<double>();
    readonly List<double> drawCounts = new List<double>(), passCounts = new List<double>(), triangleCounts = new List<double>(), profilerMainMs = new List<double>(), profilerRenderMs = new List<double>();
    readonly HashSet<string> surveyed = new HashSet<string>();
    readonly HashSet<string> surveyInventory = new HashSet<string>();
    readonly Dictionary<string, RoadSurvey> roadSurveys = new Dictionary<string, RoadSurvey>();
    readonly Dictionary<string, FuelAccess> fuelAccess = new Dictionary<string, FuelAccess>();
    ProfilerRecorder drawRecorder, passRecorder, triangleRecorder, mainRecorder, renderRecorder;
    readonly RaycastHit[] hits = new RaycastHit[64];
    readonly Collider[] overlaps = new Collider[64];
    static readonly WaitForEndOfFrame EndFrame = new WaitForEndOfFrame();
    PrototypeCarController car; Rigidbody body; NeonWorldStreamer streamer; PrototypeFollowCamera follow; Camera view;
    NeonCityLighting lighting; Transform anchor; FieldInfo throttle, steering, braking, handbraking;
    string output; bool done, pinned, driving; Vector3 eye; Quaternion rotation; double watchdog, driveStarted, lastProgress;
    Drive active; Sample measured; Vector3 previousPosition; int renderFrames, renderStart; ulong lastNativeStamp;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (Application.isEditor || Array.IndexOf(args, "-neon-downtown-qa") < 0) return;
        SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded;
    }
    static void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/OpenWorld/NeonDistrictOpenWorld.unity") return;
        SceneManager.sceneLoaded -= Loaded; new GameObject("Opt-in downtown acceptance fixture").AddComponent<NeonDowntownQa>();
    }
    IEnumerator Start()
    {
        var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "-neon-downtown-qa");
        if (at + 1 >= args.Length || !Path.IsPathRooted(args[at + 1])) { Debug.LogError("Downtown QA requires absolute output directory"); Application.Quit(1); yield break; }
        output = Path.GetFullPath(args[at + 1]); Directory.CreateDirectory(output);
        report.startedUtc = DateTime.UtcNow.ToString("O"); watchdog = Time.realtimeSinceStartupAsDouble + 1500;
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        while (stack.Count > 0 && !done)
        {
            bool more; object next = null;
            try { more = stack.Peek().MoveNext(); if (more) next = stack.Peek().Current; }
            catch (Exception error) { Finish(false, error.ToString()); yield break; }
            if (!more) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
            if (next is IEnumerator nested) stack.Push(nested); else yield return next;
        }
        if (!done) Finish(true, null);
    }
    IEnumerator Run()
    {
        Application.runInBackground = true;
        for (int i = 0; i < 40; i++) yield return null;
        report.saveProtected = NeonSaveSystem.IsDiagnosticRun; report.muted = NeonAudioOutput.TestMuted;
        Require(report.saveProtected && report.muted, "Diagnostic save protection and -neon-mute-audio required");
        Require(SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12, "Use -force-d3d12");
        double startup = Time.realtimeSinceStartupAsDouble + 300;
        while (NeonWorldLoading.IsLoading || (car = FindFirstObjectByType<PrototypeCarController>()) == null || !car.enabled || Time.timeScale <= 0)
        { Require(Time.realtimeSinceStartupAsDouble < startup, "Production startup timed out: " + NeonWorldLoading.Stage); yield return null; }
        streamer = FindFirstObjectByType<NeonWorldStreamer>(); follow = FindFirstObjectByType<PrototypeFollowCamera>(); lighting = FindFirstObjectByType<NeonCityLighting>();
        Require(streamer != null && follow != null && lighting != null, "Production streaming/camera/lighting missing");
        body = car.GetComponent<Rigidbody>(); view = follow.GetComponent<Camera>(); Require(body != null && view != null, "Production vehicle/camera missing");
        car.gameObject.AddComponent<NeonDowntownCollisionProbe>().owner = this;
        var walker = car.GetComponent<GarageFirstPerson>(); if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Hidden).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>(); if (villa != null) { if (villa.InVilla) Require(villa.LeaveVilla(), "Cannot leave villa"); villa.enabled = false; }
        var selector = car.GetComponent<VillaVehicleSelection>();
        Require(selector != null && (bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden).Invoke(selector, new object[] { "bmw_m4_f82", false }), "F82 selection failed");
        throttle = typeof(PrototypeCarController).GetField("throttle", Hidden); steering = typeof(PrototypeCarController).GetField("steering", Hidden);
        braking = typeof(PrototypeCarController).GetField("braking", Hidden); handbraking = typeof(PrototypeCarController).GetField("handbraking", Hidden);
        Require(throttle != null && steering != null && braking != null && handbraking != null, "Original controller input adapter missing");
        typeof(PrototypeCarController).GetField("manualTransmission", Hidden).SetValue(car, false);
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Sport); car.ClearDriverInput();
        foreach (var hud in FindObjectsByType<PrototypeDrivingHUD>(FindObjectsSortMode.None)) hud.enabled = false;
        foreach (var trial in FindObjectsByType<PrototypeTimeTrial>(FindObjectsSortMode.None)) trial.enabled = false;
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        if (pause != null && NeonPauseMenu.IsPaused) typeof(NeonPauseMenu).GetMethod("Resume", Hidden).Invoke(pause, null);
        Time.timeScale = 1; NeonWeatherSettings.SetRain(false); NeonWeatherSettings.SetFog(false);
        int quality = 5; var args = Environment.GetCommandLineArgs(); int q = Array.IndexOf(args, "-neon-downtown-quality");
        if (q >= 0) Require(q + 1 < args.Length && int.TryParse(args[q + 1], out quality) && quality >= 0 && quality < QualitySettings.names.Length, "Invalid diagnostic quality");
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(quality); QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed); view.allowDynamicResolution = false;
        view.nearClipPlane = .07f; view.farClipPlane = 1200; view.fieldOfView = 62;
        EnsureCamera(); RenderPipelineManager.endCameraRendering += Rendered;
        for (int i = 0; i < 8; i++) yield return null;
        report.reference = !NeonDowntownPlan.Enabled; report.viewsOnly = Array.IndexOf(args, "-neon-downtown-views-only") >= 0;
        report.physicalOnly = Array.IndexOf(args, "-neon-downtown-physical-only") >= 0;
        Require(!report.viewsOnly || !report.physicalOnly, "Views-only and physical-only are mutually exclusive");
        report.detailViewsRequested = Array.IndexOf(args, "-neon-downtown-detail-views") >= 0;
        Require(!report.detailViewsRequested || !report.reference, "Ancillary asset detail views are candidate-only");
        report.profileCounters = Array.IndexOf(args, "-neon-downtown-profile") >= 0;
        if (report.profileCounters) StartCounters();
        report.detailedArchitectureReady = NeonCity40.Enabled && NeonCity40.ArchitectureReady; report.treeBankReady = HasTreeBank();
        Require(report.detailedArchitectureReady && report.treeBankReady, "Detailed architecture or scanned city tree bank missing; no fallback quality approval");
        if (report.viewsOnly) report.scope = "Explicit camera-only mode: twelve native district day/night views; 20m existing navigation and 10m accepted city-road support/clearance samples in loaded [-980,980] bounds. No physical drives requested or certified. Loading/image writes excluded from view timings; foreground focus and nonblank native framebuffer required.";
        if (report.physicalOnly) report.scope = "Explicit physical-only mode: twelve independent 160m straight engine/WheelCollider drives, six districts by day/night. No stationary camera benchmarks. Existing navigation sampled every 20m and accepted city-road polylines every 10m with safe lateral offsets in loaded [-980,980] bounds. One initial placement per route; no in-route resets. All twelve routes, foreground focus and nonblank native framebuffer must pass. This is finite fixture coverage, not a complete city manual-drive certificate.";
        report.unity = Application.unityVersion; report.cpu = SystemInfo.processorType; report.gpu = SystemInfo.graphicsDeviceName;
        report.graphicsApi = SystemInfo.graphicsDeviceType.ToString(); report.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
        report.width = Screen.width; report.height = Screen.height; report.build = Application.buildGUID;
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset; Require(pipeline != null, "URP pipeline missing");
        report.renderScale = pipeline.renderScale; report.shadowDistance = pipeline.shadowDistance;
        Require(report.width == 1920 && report.height == 1080 && Mathf.Abs(report.renderScale - 1) < .001f, "Native 1920x1080 at scale 1 required");
        report.emergencySupportBefore = streamer.EmergencySupportCount;
        anchor = new GameObject("Transient downtown QA streaming anchor").transform;
        for (int phase = 0; phase < 2; phase++)
        {
            lighting.SetNight(phase == 1);
            var vehicleLights = car.GetComponent<NeonVehicleLightingSystem>();
            if (vehicleLights != null) { vehicleLights.ResetForVehicleSelection(); if (phase == 1) vehicleLights.SetControls(false, false, false, true, false); vehicleLights.RefreshLights(); }
            foreach (var site in Sites)
            {
                yield return Prepare(site.start);
                if (phase == 0) { yield return SurveyRoads(); if (!report.reference) yield return SurveyFuelAccess(); }
                if (!report.physicalOnly) SetView(site.eye, site.target);
                yield return SettleReflections();
                if (!report.physicalOnly)
                {
                    var sample = new Sample { district = site.name, phase = phase == 0 ? "Day" : "Night" }; report.views.Add(sample);
                    yield return Measure(sample, 5);
                    sample.screenshot = site.name + "-" + sample.phase + ".png"; yield return EndFrame;
                    sample.framebufferValid = Capture(sample.screenshot); sample.passed = sample.focused && sample.framebufferValid && sample.frames > 0 && sample.renderFrames > 0;
                    Require(sample.passed, "District camera/focus/framebuffer failed: " + site.name + " " + sample.phase); Write();
                }
                if (!report.viewsOnly) yield return PhysicalDrive(site, phase == 1);
            }
        }
        // Ancillary close-ups follow every comparable timed view/physical
        // fixture. They add no samples to either performance series.
        if (report.detailViewsRequested) yield return DetailViews();
        report.loadedChunks = streamer.LoadedCount; report.emergencySupportAfter = streamer.EmergencySupportCount;
        foreach (var item in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (item.name == "Downtown serviced blocks") { report.servicedRoots++; report.cityRenderers += item.GetComponentsInChildren<Renderer>(true).Length; report.cityColliders += item.GetComponentsInChildren<Collider>(true).Length; }
        Require(report.roadSupportProbes > 100 && report.unsupportedProbes == 0 && report.obstructedProbes == 0, "Downtown road sample clearance/support findings require review");
        UpdateRoadCoverage();
        Require(report.acceptedRoadSupportProbes > 0 && report.acceptedCityRoadsCovered == report.acceptedInBoundsRoads, "Accepted city-road sample coverage incomplete");
        Require(report.reference || report.fuelApronsExpected > 0 && report.fuelApronsExpected == report.fuelApronsChecked && report.fuelAccess.TrueForAll(access => access.passed), "Highest-surface fuel entrance/apron or center-aisle audit failed");
        Require(report.physicalOnly || report.views.Count == 12 && report.views.TrueForAll(sample => sample.passed), "All twelve camera views must pass");
        Require(report.viewsOnly || report.drives.Count == 12 && report.drives.TrueForAll(drive => drive.passed), "All twelve physical routes must pass");
        Require(!report.detailViewsRequested || report.details.Count == 8 && report.details.TrueForAll(detail => detail.passed), "All eight requested placed-asset detail views must pass");
        Require(report.reference || report.servicedRoots > 0, "Expanded streetscape root never appeared in streamed city");
    }
    IEnumerator Prepare(Vector3 position)
    {
        pinned = false; driving = false; measured = null; follow.enabled = false; car.ClearDriverInput(); car.enabled = false;
        body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true; body.position = position;
        anchor.position = position; streamer.player = anchor; yield return NeonWorldLoading.Prepare(position);
        Require(NeonWorldLoading.Succeeded, "District preload failed: " + NeonWorldLoading.Error);
        NeonWorldLoading.DismissCover(); NeonWorldLoading.ClearGarageLaunchCover(); NeonLaunchCover.Hide(); EnsureCamera();
        double propsDeadline = Time.realtimeSinceStartupAsDouble + 45;
        while (true)
        {
            bool ready = true; int groups = 0, expected = 0, spawned = 0, missing = 0;
            foreach (var group in FindObjectsByType<NeonDowntownProps>(FindObjectsSortMode.None))
            {
                if (!group.gameObject.activeInHierarchy || NeonWorldStreamer.IsPreparingTransform(group.transform)) continue;
                groups++; expected += group.Expected; spawned += group.Spawned; missing += group.Missing; ready &= group.Ready;
            }
            report.propsGroups = groups; report.propsExpected = expected; report.propsSpawned = spawned; report.propsMissing = missing;
            Require(missing == 0, "Downloaded downtown prop failed to load: missing=" + missing);
            if (ready && (report.reference || groups > 0 && expected > 0))
            { Require(spawned == expected, "Downtown async prop inventory is incomplete"); report.propsChecks++; break; }
            Require(Time.realtimeSinceStartupAsDouble < propsDeadline, "Published downtown props did not finish in45seconds: " + spawned + "/" + expected);
            yield return null;
        }
        for (int i = 0; i < 8; i++) yield return null;
    }
    IEnumerator DetailViews()
    {
        foreach (bool night in new[] { false, true })
        {
            lighting.SetNight(night);
            foreach (string key in new[] { "Hydrant", "UtilityBox", "Manhole", "StreetSeating" })
            {
                Transform placed = FindPlacedAsset(key); Require(placed != null, "Placed downtown asset absent: " + key);
                Bounds bounds = AssetBounds(placed);
                Vector3 setup = new Vector3(bounds.center.x - 10, .85f, bounds.center.z - 10);
                yield return Prepare(setup);
                Require(placed != null && placed.gameObject.activeInHierarchy, "Placed downtown asset unloaded during detail setup: " + key);
                bounds = AssetBounds(placed);
                Vector3 target = key == "Manhole" ? new Vector3(bounds.center.x, bounds.max.y, bounds.center.z) : bounds.center;
                Vector3 position = target + new Vector3(1.6f, 1.2f, -1.8f);
                SetView(position, target); yield return SettleReflections();
                var detail = new Detail { key = key, phase = night ? "Night" : "Day", actualPlacedAsset = true, assetPosition = placed.position,
                    boundsCenter = bounds.center, boundsSize = bounds.size, eye = position, target = target, screenshot = "Detail-" + key + (night ? "-Night.png" : "-Day.png") };
                report.details.Add(detail); yield return EndFrame;
                bool visible = false; var planes = GeometryUtility.CalculateFrustumPlanes(view);
                foreach (var renderer in placed.GetComponentsInChildren<Renderer>())
                    if (renderer.enabled && renderer.gameObject.activeInHierarchy && GeometryUtility.TestPlanesAABB(planes, renderer.bounds)) { visible = true; break; }
                detail.passed = visible && Capture(detail.screenshot);
                Write(); Require(detail.passed, "Placed downtown detail visibility/focus/framebuffer failed: " + key + " " + detail.phase);
            }
        }
    }
    Transform FindPlacedAsset(string key)
    {
        Transform result = null; float nearest = float.PositiveInfinity;
        foreach (var owner in FindObjectsByType<NeonDowntownProps>(FindObjectsSortMode.None))
        {
            if (!owner.Ready || NeonWorldStreamer.IsPreparingTransform(owner.transform)) continue;
            foreach (var child in owner.GetComponentsInChildren<Transform>())
            {
                if (child.name != "Downtown original " + key || !child.gameObject.activeInHierarchy) continue;
                float distance = (child.position - anchor.position).sqrMagnitude;
                if (distance < nearest) { result = child; nearest = distance; }
            }
        }
        return result;
    }
    static Bounds AssetBounds(Transform placed)
    {
        var renderers = placed.GetComponentsInChildren<Renderer>(); Require(renderers.Length > 0, "Placed asset has no renderer: " + placed.name);
        Bounds bounds = renderers[0].bounds; for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        Require(bounds.size.sqrMagnitude > .001f, "Placed asset has empty bounds: " + placed.name); return bounds;
    }
    IEnumerator SettleReflections()
    {
        double until = Time.realtimeSinceStartupAsDouble + 45;
        while (!lighting.SkyReflectionReady || NeonCity50.Enabled && !NeonCity50.ProbeReady)
        { Require(Time.realtimeSinceStartupAsDouble < until, "Sky/city reflection capture timed out"); yield return null; }
        until = Time.realtimeSinceStartupAsDouble + 2; while (Time.realtimeSinceStartupAsDouble < until) yield return null;
    }
    IEnumerator PhysicalDrive(Site site, bool night)
    {
        pinned = false; follow.enabled = true; follow.SetForceChaseView(true);
        active = new Drive { district = site.name, phase = night ? "Night" : "Day", start = site.start, end = site.start + Vector3.forward * 160, plannedMetres = 160, initialPlacements = 1 };
        report.drives.Add(active); body.position = site.start; body.rotation = Quaternion.identity; car.transform.SetPositionAndRotation(site.start, Quaternion.identity);
        body.linearVelocity = body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
        // Camera-only fixture setup: refresh the original follower's cached
        // target position after our independent route placement, before timing.
        var snap = typeof(PrototypeFollowCamera).GetMethod("SnapToChase", Hidden);
        Require(snap != null, "Original chase-camera setup method unavailable");
        snap.Invoke(follow, null); active.cameraSetupSnapped = true;
        streamer.player = car.transform; body.isKinematic = false; car.enabled = true; car.EngineRunning = true;
        car.ResetDrivetrainForVehicleSelection(); car.ClearDriverInput(); Input(0, 0, true);
        double settle = Time.realtimeSinceStartupAsDouble + 8; while (WheelRoadContacts() < 3 && Time.realtimeSinceStartupAsDouble < settle) yield return null;
        Require(WheelRoadContacts() >= 3, "F82 failed to settle on road: " + site.name);
        active.timing = new Sample { district = site.name, phase = active.phase + " physical drive" };
        BeginSample(active.timing); driveStarted = lastProgress = Time.realtimeSinceStartupAsDouble; previousPosition = body.position; driving = true;
        while (driving && !done) { yield return EndFrame; CollectSample(); }
        Require(!done, "Drive stopped by diagnostic failure"); EndSample(); Input(0, 0, true);
        active.seconds = (float)(Time.realtimeSinceStartupAsDouble - driveStarted);
        active.passed = active.reachedMetres >= 157 && active.maximumLaneError < 2 && active.physicsSteps > 0 && active.roadWheelSteps >= active.physicsSteps * .9f && active.asphaltFailures == 0 && active.inRoutePoseResets == 0 && active.motionOutliers == 0 && active.collisionEvents == 0 && active.timing.focused && active.timing.frames > 0 && active.timing.renderFrames > 0;
        active.timing.screenshot = site.name + "-" + active.phase + "-Drive.png"; yield return EndFrame;
        active.timing.framebufferValid = Capture(active.timing.screenshot); active.passed &= active.timing.framebufferValid;
        active.timing.passed = active.passed; Write(); Require(active.passed, "Physical fixture failed: " + JsonUtility.ToJson(active));
        car.enabled = false; body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true; active = null;
    }
    void Update() { if (!done && watchdog > 0 && Time.realtimeSinceStartupAsDouble > watchdog) Finish(false, "1500 second fixture watchdog expired"); }
    void LateUpdate()
    {
        if (done) return; if (view != null) EnsureCamera(); if (pinned) view.transform.SetPositionAndRotation(eye, rotation);
        if (!driving || active == null) return;
        try
        {
            Vector3 position = body.position; float progress = Mathf.Clamp(position.z - active.start.z, 0, 160);
            if (progress > active.reachedMetres + .1f) { active.reachedMetres = progress; lastProgress = Time.realtimeSinceStartupAsDouble; }
            float moved = Vector3.Distance(previousPosition, position);
            if (moved > Mathf.Max(8, Time.unscaledDeltaTime * 70)) active.motionOutliers++;
            active.lastPosition = position; active.actualMetres += moved; previousPosition = position;
            float error = Mathf.Abs(position.x - active.start.x); active.maximumLaneError = Mathf.Max(active.maximumLaneError, error); active.maximumSpeedKmh = Mathf.Max(active.maximumSpeedKmh, car.SpeedKmh);
            Require(error < 2, "Physical route left lane at " + active.district + ": " + position);
            Require(Time.realtimeSinceStartupAsDouble - lastProgress < 25 && Time.realtimeSinceStartupAsDouble - driveStarted < 100, "Physical route stalled: " + active.district);
            Vector3 target = new Vector3(active.start.x, position.y, position.z + 10);
            Vector3 local = body.transform.InverseTransformPoint(target);
            float angle = Mathf.Atan2(2 * car.Wheelbase * local.x, Mathf.Max(1, local.x * local.x + local.z * local.z)) * Mathf.Rad2Deg;
            float demand = car.SpeedKmh < 33 ? Mathf.Clamp(.15f + (33 - car.SpeedKmh) * .04f, .15f, .5f) : 0;
            if (car.SpeedKmh < 10) demand = .9f;
            Input(demand, car.SteeringInputForAngle(angle), car.SpeedKmh > 35);
            if (progress >= 158) driving = false;
        }
        catch (Exception error) { active.error = error.ToString(); Finish(false, error.ToString()); }
    }
    void FixedUpdate()
    {
        if (!driving || active == null || done) return;
        active.physicsSteps++; if (WheelRoadContacts() >= 3) active.roadWheelSteps++;
        if (active.physicsSteps % 25 == 0 && !RoadAt(new Vector3(body.position.x, NeonOpenWorldRoads.RoadHeight, body.position.z), out _, out _)) active.asphaltFailures++;
    }
    int WheelRoadContacts()
    {
        int count = 0; foreach (var wheel in car.wheels)
            if (wheel?.collider != null && wheel.collider.GetGroundHit(out var hit) && NeonRoadFastTravel.IsRoadSurface(hit.collider)) count++;
        return count;
    }
    void Input(float gas, float steer, bool brake) { throttle.SetValue(car, gas); steering.SetValue(car, steer); braking.SetValue(car, brake); handbraking.SetValue(car, false); }
    public void RecordCollision(Collision collision)
    {
        if (!driving || active == null || done || NeonRoadFastTravel.IsRoadSurface(collision.collider)) return;
        active.collisionEvents++; AddFinding("vehicle body collision during physical fixture", collision.collider, collision.contactCount > 0 ? collision.GetContact(0).point : body.position);
    }
    IEnumerator SurveyRoads()
    {
        int work = 0;
        foreach (var line in NeonOpenWorldRoads.GetNavigationGroundLines())
        {
            Vector2 a = line[0], b = line[line.Length - 1]; bool vertical = Mathf.Abs(b.y - a.y) > Mathf.Abs(b.x - a.x);
            float fixedValue = vertical ? a.x : a.y; if (Mathf.Abs(fixedValue) > 980) continue;
            float low = Mathf.Max(-980, vertical ? Mathf.Min(a.y, b.y) : Mathf.Min(a.x, b.x));
            float high = Mathf.Min(980, vertical ? Mathf.Max(a.y, b.y) : Mathf.Max(a.x, b.x));
            string id = FormattableString.Invariant($"base:{a.x:R}:{a.y:R}:{b.x:R}:{b.y:R}");
            var survey = SurveyRecord(id, "base");
            for (float along = low + 3; along < high - 3; along += 20) foreach (float offset in new[] { -1.7f, 1.7f })
            {
                Vector3 point = vertical ? new Vector3(fixedValue + offset, .025f, along) : new Vector3(along, .025f, fixedValue + offset);
                string key = id + FormattableString.Invariant($"|{along:R}|{offset:R}");
                if (SurveyPoint(survey, key, point) && ++work % 64 == 0) yield return null;
            }
        }
        var acceptedIds = new HashSet<string>();
        for (int z = 4; z <= 5; z++) for (int x = 4; x <= 5; x++) foreach (var road in NeonWorldExpansionPlan.ForCell(x, z).roads)
        {
            if (!acceptedIds.Add(road.id)) continue;
            var survey = SurveyRecord(road.id, "accepted");
            var warp = OpenWorldLandscape.CreateExpansionJunctionWarp(road);
            float nextStation = 5; int station = 0;
            for (int i = 1; i < road.points.Length; i++)
            {
                Vector3 a = road.points[i - 1], b = road.points[i];
                float length = new Vector2(b.x - a.x, b.z - a.z).magnitude; if (length < .001f) continue;
                Vector3 rightA = RoadRight(road, i - 1), rightB = RoadRight(road, i);
                for (; nextStation < length; nextStation += 10, station++)
                {
                    float t = nextStation / length;
                    // Interpolating the production ribbon's two endpoint
                    // normals retains its width through curved segments.
                    Vector3 right = Vector3.Lerp(rightA, rightB, t);
                    float laneOffset = Mathf.Min(1.7f, road.width * .28f);
                    for (int lane = -1; lane <= 1; lane++)
                    {
                        Vector3 point = warp.Warp(Vector3.Lerp(a, b, t) + right * (laneOffset * lane), 0);
                        string key = road.id + ":" + station + ":" + lane;
                        if (SurveyPoint(survey, key, point) && ++work % 64 == 0) yield return null;
                    }
                }
                nextStation -= length;
            }
        }
        UpdateRoadCoverage(); Write();
    }
    void UpdateRoadCoverage()
    {
        report.acceptedCityRoadsExpected = report.acceptedInBoundsRoads = report.acceptedCityRoadsCovered = 0;
        foreach (var road in report.roadSurveys) if (road.kind == "accepted")
        {
            report.acceptedCityRoadsExpected++;
            if (road.inBoundsSamples > 0) { report.acceptedInBoundsRoads++; if (road.supportProbes == road.inBoundsSamples) report.acceptedCityRoadsCovered++; }
        }
    }
    static Vector3 RoadRight(NeonWorldExpansionPlan.Road road, int index)
    {
        Vector3 tangent = road.points[Mathf.Min(road.points.Length - 1, index + 1)] - road.points[Mathf.Max(0, index - 1)];
        return new Vector3(tangent.z, 0, -tangent.x).normalized;
    }
    IEnumerator SurveyFuelAccess()
    {
        int work = 0; Physics.SyncTransforms();
        for (int z = 4; z <= 5; z++) for (int x = 4; x <= 5; x++) foreach (var block in NeonDowntownPlan.ForCell(x, z)) foreach (var court in block.courts)
        {
            if (!court.drive) continue;
            string id = FormattableString.Invariant($"fuel:{court.site.center.x:R}:{court.site.center.y:R}");
            if (!fuelAccess.TryGetValue(id, out var result))
            {
                result = new FuelAccess { id = id, owner = court.site.center, apronStart = court.start, apronEnd = court.end, mouth = court.mouth };
                fuelAccess.Add(id, result); report.fuelAccess.Add(result); report.fuelApronsExpected++;
            }
            if (result.complete || !streamer.NeighborhoodReadyAt(new Vector3(court.end.x, 0, court.end.y), 0) || !streamer.NeighborhoodReadyAt(new Vector3(court.start.x, 0, court.start.y), 0)) continue;
            Vector2 inward = -court.front, side = new Vector2(-inward.y, inward.x);
            float length = Vector2.Distance(court.start, court.end);
            bool onX = Mathf.Abs(court.front.x) > .5f; Rect targetRoad = default; int targets = 0;
            foreach (var road in NeonOpenWorldRoads.GetMapRoadSurfaces())
                if ((onX ? road.width < road.height : road.height < road.width) && Rect.MinMaxRect(road.xMin - .002f, road.yMin - .002f, road.xMax + .002f, road.yMax + .002f).Contains(court.end)) { targetRoad = road; targets++; }
            Require(targets == 1 && length > 1, "No unique target asphalt for fuel entrance " + id);
            for (float distance = -1; distance <= length - .7f; distance += .5f)
            {
                float expected = Mathf.Lerp(NeonOpenWorldRoads.RoadHeight, OpenWorldLandscape.GroundHeight(court.start.x, court.start.y) + .018f, Mathf.Clamp01(distance / length));
                bool mouth = distance <= 4.5f;
                var lateral = mouth ? new[] { -3f, -1.5f, 0f, 1.5f, 3f } : new[] { -1.4f, 0f, 1.4f };
                foreach (float offset in lateral)
                {
                    Vector2 p = court.end + inward * distance + side * offset;
                    InspectFuelSupport(result, new Vector3(p.x, expected, p.y), distance, targetRoad, mouth);
                    if (++work % 64 == 0) yield return null;
                }
                Vector2 center = court.end + inward * distance;
                Vector3 point = new Vector3(center.x, expected, center.y);
                int count = Physics.OverlapBoxNonAlloc(point + Vector3.up, new Vector3(1.5f, .65f, .25f), overlaps,
                    Quaternion.LookRotation(new Vector3(inward.x, 0, inward.y)), ~0, QueryTriggerInteraction.Ignore);
                Require(count < overlaps.Length, "Fuel center-aisle obstruction query overflow"); result.aisleObstacleQueries++; report.fuelAisleQueries++;
                for (int i = 0; i < count; i++) if (!IsActor(overlaps[i]) && !NeonWorldStreamer.IsPreparingTransform(overlaps[i].transform))
                { result.obstacles++; report.fuelObstacles++; AddFinding("static obstacle in3m fuel center aisle", overlaps[i], point, id); break; }
            }
            result.complete = true; result.passed = result.surfaceSamples > 0 && result.missingSupport == 0 && result.wrongSurface == 0 && result.heightFailures == 0 && result.obstacles == 0;
            report.fuelApronsChecked++;
        }
        Write();
    }
    void InspectFuelSupport(FuelAccess access, Vector3 point, float distance, Rect targetRoad, bool mouth)
    {
        access.surfaceSamples++; report.fuelSurfaceSamples++; if (mouth) { access.mouthSamples++; report.fuelMouthSamples++; }
        int count = Physics.RaycastNonAlloc(new Ray(point + Vector3.up * 2, Vector3.down), hits, 4, ~0, QueryTriggerInteraction.Ignore);
        Require(count < hits.Length, "Fuel highest-surface query overflow");
        Collider highest = null; float height = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = hits[i];
            if (IsActor(hit.collider) || NeonWorldStreamer.IsPreparingTransform(hit.collider.transform) || hit.normal.y < .94f || hit.point.y <= height) continue;
            highest = hit.collider; height = hit.point.y;
        }
        if (highest == null)
        { access.missingSupport++; report.fuelMissingSupport++; AddFinding("fuel access has no highest nonactor walkable support", null, point, access.id); return; }
        float error = Mathf.Abs(height - point.y); access.maximumHeightError = Mathf.Max(access.maximumHeightError, error);
        if (error > .025f)
        { access.heightFailures++; report.fuelHeightFailures++; AddFinding("highest fuel access surface height differs over25mm (possible retained curb/sidewalk)", highest, new Vector3(point.x, height, point.z), access.id); }
        var tag = highest.GetComponent<NeonExpansionSurface>();
        bool apron = tag != null && tag.AccessibleDriveway && highest.name.StartsWith("Downtown fuel service aprons", StringComparison.Ordinal) && highest.GetComponentInParent<NeonDowntownProps>() != null;
        bool target = distance <= .01f && IsPublicRoad(highest) && Rect.MinMaxRect(targetRoad.xMin - .002f, targetRoad.yMin - .002f, targetRoad.xMax + .002f, targetRoad.yMax + .002f).Contains(new Vector2(point.x, point.z));
        if (!apron && !target)
        { access.wrongSurface++; report.fuelWrongSurface++; AddFinding("highest support is neither owned fuel apron nor target asphalt at entrance", highest, new Vector3(point.x, height, point.z), access.id); }
    }
    // RegionalPedestrian is attached to the static block/walk manager, so it
    // does not identify an actor. Its actual visitors carry CityPedestrian.
    static bool IsActor(Collider collider) => collider.attachedRigidbody != null || collider.GetComponentInParent<CharacterController>() != null ||
        collider.GetComponentInParent<NeonDistrict.LivingCity.CityPedestrian>() != null ||
        collider.GetComponentInParent<NeonDistrict.LivingCity.CityVehicleAgent>() != null;
    RoadSurvey SurveyRecord(string id, string kind)
    {
        string key = kind + "|" + id;
        if (!roadSurveys.TryGetValue(key, out var result))
        { result = new RoadSurvey { id = id, kind = kind }; roadSurveys.Add(key, result); report.roadSurveys.Add(result); }
        return result;
    }
    bool SurveyPoint(RoadSurvey survey, string key, Vector3 point)
    {
        key = survey.kind + "|" + key;
        bool inside = Mathf.Abs(point.x) <= 980 && Mathf.Abs(point.z) <= 980;
        if (surveyInventory.Add(key)) { if (inside) survey.inBoundsSamples++; else survey.outsideProbes++; }
        if (!inside || surveyed.Contains(key)) return false;
        if (!streamer.NeighborhoodReadyAt(point, 0)) { survey.unloadedAttempts++; return false; }
        surveyed.Add(key); survey.supportProbes++; report.roadSupportProbes++;
        if (survey.kind == "base") report.baseRoadSupportProbes++; else report.acceptedRoadSupportProbes++;
        bool supported = RoadAt(point, out var support, out float heightError);
        if (!supported) { survey.unsupported++; report.unsupportedProbes++; AddFinding("unsupported or uneven road lane sample", support, point, survey.id); }
        else
        {
            survey.maximumHeightError = Mathf.Max(survey.maximumHeightError, heightError);
            string owner = support.name;
            for (Transform p = support.transform; p != null; p = p.parent) if (p.name.StartsWith("Infill road ", StringComparison.Ordinal)) { owner = p.name; break; }
            if (owner == "Infill road " + survey.id || survey.kind == "base" && !owner.StartsWith("Infill road ", StringComparison.Ordinal)) survey.ownSurfaceProbes++; else survey.joinedSurfaceProbes++;
            if (!survey.supportOwners.Contains(owner) && survey.supportOwners.Count < 16) survey.supportOwners.Add(owner);
        }
        survey.obstacleProbes++; report.roadObstacleProbes++;
        if (survey.kind == "base") report.baseRoadObstacleProbes++; else report.acceptedRoadObstacleProbes++;
        int count = Physics.OverlapBoxNonAlloc(point + Vector3.up, new Vector3(.45f, .65f, .45f), overlaps, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        Require(count < overlaps.Length, "Road occupancy query overflow");
        for (int i = 0; i < count; i++)
        {
            var collider = overlaps[i];
            if (collider.attachedRigidbody != null || collider.GetComponentInParent<CharacterController>() != null || NeonWorldStreamer.IsPreparingTransform(collider.transform) || IsPublicRoad(collider)) continue;
            survey.obstructed++; report.obstructedProbes++; AddFinding("static obstacle in sampled road lane", collider, point, survey.id); break;
        }
        return true;
    }
    static bool IsPublicRoad(Collider collider)
    {
        if (collider == null || collider.isTrigger) return false;
        var expansion = collider.GetComponent<NeonExpansionSurface>();
        return expansion != null ? expansion.PublicRoad : NeonRoadFastTravel.IsRoadSurface(collider);
    }
    bool RoadAt(Vector3 point, out Collider support, out float heightError)
    {
        support = null; heightError = float.PositiveInfinity;
        int count = Physics.RaycastNonAlloc(new Ray(point + Vector3.up * 2.5f, Vector3.down), hits, 5, ~0, QueryTriggerInteraction.Ignore);
        if (count >= hits.Length) throw new InvalidOperationException("Road support query overflow");
        for (int i = 0; i < count; i++)
        {
            float error = Mathf.Abs(hits[i].point.y - point.y);
            if (hits[i].normal.y > .94f && IsPublicRoad(hits[i].collider) && error < heightError)
            { support = hits[i].collider; heightError = error; }
        }
        return support != null && heightError < .2f;
    }
    void AddFinding(string kind, Collider collider, Vector3 point, string roadId = "") { if (report.findings.Count < 200) report.findings.Add(new Finding { kind = kind, collider = collider == null ? "" : collider.name, position = point, roadId = roadId }); }
    IEnumerator Measure(Sample sample, float seconds)
    { BeginSample(sample); double until = Time.realtimeSinceStartupAsDouble + seconds; while (Time.realtimeSinceStartupAsDouble < until) { yield return EndFrame; CollectSample(); } EndSample(); }
    void BeginSample(Sample sample)
    {
        measured = sample; frameMs.Clear(); cpuMs.Clear(); gpuMs.Clear(); drawCounts.Clear(); passCounts.Clear(); triangleCounts.Clear(); profilerMainMs.Clear(); profilerRenderMs.Clear();
        renderStart = renderFrames; lastNativeStamp = 0;
        sample.cameraPosition = view.transform.position; sample.cameraEuler = view.transform.eulerAngles; sample.cameraFieldOfView = view.fieldOfView;
    }
    void CollectSample()
    {
        measured.focused &= Application.isFocused; frameMs.Add(Time.unscaledDeltaTime * 1000);
        if (report.profileCounters)
        {
            AddCounter(drawRecorder, drawCounts, 1); AddCounter(passRecorder, passCounts, 1); AddCounter(triangleRecorder, triangleCounts, 1);
            AddCounter(mainRecorder, profilerMainMs, .000001); AddCounter(renderRecorder, profilerRenderMs, .000001);
        }
        FrameTimingManager.CaptureFrameTimings(); if (FrameTimingManager.GetLatestTimings(1, nativeTiming) == 0) return;
        var timing = nativeTiming[0]; if (timing.frameStartTimestamp == 0 || timing.frameStartTimestamp == lastNativeStamp) return; lastNativeStamp = timing.frameStartTimestamp;
        if (timing.cpuMainThreadFrameTime > 0) cpuMs.Add(timing.cpuMainThreadFrameTime); if (timing.gpuFrameTime > 0) gpuMs.Add(timing.gpuFrameTime);
    }
    void EndSample()
    {
        if (measured == null) return; measured.frames = frameMs.Count; measured.width = Screen.width; measured.height = Screen.height; measured.renderFrames = renderFrames - renderStart;
        frameMs.Sort(); double total = 0, slow = 0; int slowCount = Math.Max(1, (int)Math.Ceiling(frameMs.Count * .01));
        for (int i = 0; i < frameMs.Count; i++) { total += frameMs[i]; if (i >= frameMs.Count - slowCount) slow += frameMs[i]; if (frameMs[i] > 33.333f) measured.framesOver33Ms++; if (frameMs[i] > 50) measured.framesOver50Ms++; }
        if (frameMs.Count > 0) { measured.fps = (float)(frameMs.Count * 1000 / total); measured.onePercentLowFps = (float)(1000 * slowCount / slow); measured.p95Ms = frameMs[Mathf.Min(frameMs.Count - 1, (int)(frameMs.Count * .95))]; measured.maximumMs = frameMs[frameMs.Count - 1]; }
        cpuMs.Sort(); gpuMs.Sort(); if (cpuMs.Count > 0) measured.cpuMedianMs = cpuMs[cpuMs.Count / 2]; if (gpuMs.Count > 0) measured.gpuMedianMs = gpuMs[gpuMs.Count / 2];
        measured.drawCallsSamples = drawCounts.Count; measured.drawCallsMedian = Median(drawCounts);
        measured.setPassSamples = passCounts.Count; measured.setPassMedian = Median(passCounts);
        measured.trianglesSamples = triangleCounts.Count; measured.trianglesMedian = Median(triangleCounts);
        measured.profilerMainThreadSamples = profilerMainMs.Count; measured.profilerMainThreadMedianMs = Median(profilerMainMs);
        measured.profilerRenderThreadSamples = profilerRenderMs.Count; measured.profilerRenderThreadMedianMs = Median(profilerRenderMs); measured = null;
    }
    static double Median(List<double> values) { if (values.Count == 0) return -1; values.Sort(); return values[values.Count / 2]; }
    static ProfilerRecorder Counter(ProfilerCategory category, string name)
    { try { return ProfilerRecorder.StartNew(category, name, 1); } catch (Exception) { return default; } }
    void StartCounters()
    {
        drawRecorder = Counter(ProfilerCategory.Render, "Draw Calls Count"); passRecorder = Counter(ProfilerCategory.Render, "SetPass Calls Count"); triangleRecorder = Counter(ProfilerCategory.Render, "Triangles Count");
        mainRecorder = Counter(ProfilerCategory.Internal, "Main Thread"); renderRecorder = Counter(ProfilerCategory.Internal, "Render Thread");
    }
    static void AddCounter(ProfilerRecorder recorder, List<double> values, double scale)
    { if (recorder.Valid && recorder.Count > 0 && recorder.LastValue >= 0) values.Add(recorder.LastValue * scale); }
    void DisposeCounters()
    {
        if (drawRecorder.Valid) drawRecorder.Dispose(); if (passRecorder.Valid) passRecorder.Dispose(); if (triangleRecorder.Valid) triangleRecorder.Dispose();
        if (mainRecorder.Valid) mainRecorder.Dispose(); if (renderRecorder.Valid) renderRecorder.Dispose();
        drawRecorder = passRecorder = triangleRecorder = mainRecorder = renderRecorder = default;
    }
    void SetView(Vector3 position, Vector3 aim) { eye = position; rotation = Quaternion.LookRotation(aim - position); pinned = true; follow.enabled = false; view.transform.SetPositionAndRotation(eye, rotation); }
    void EnsureCamera() { view.gameObject.SetActive(true); view.enabled = true; view.targetTexture = null; view.targetDisplay = 0; view.cullingMask = -1; view.rect = new Rect(0, 0, 1, 1); view.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Base; }
    void Rendered(ScriptableRenderContext context, Camera camera) { if (camera == view && !NeonWorldLoading.SuppressCameraRendering(camera)) renderFrames++; }
    bool Capture(string name)
    {
        var texture = ScreenCapture.CaptureScreenshotAsTexture(); Require(texture != null, "Actual framebuffer unavailable");
        try
        {
            var pixels = texture.GetPixels32(); int minimum = 255, maximum = 0, visible = 0, sampled = 0;
            for (int y = texture.height / 10; y < texture.height * 9 / 10; y += 8) for (int x = texture.width / 10; x < texture.width * 9 / 10; x += 8)
            { var p = pixels[y * texture.width + x]; int value = (p.r * 54 + p.g * 183 + p.b * 19) / 256; minimum = Math.Min(minimum, value); maximum = Math.Max(maximum, value); if (value > 8) visible++; sampled++; }
            File.WriteAllBytes(Path.Combine(output, name), texture.EncodeToPNG());
            return Application.isFocused && texture.width == 1920 && texture.height == 1080 && sampled > 1000 && maximum - minimum > 24 && visible > sampled * .05f;
        }
        finally { Destroy(texture); }
    }
    static void Require(bool okay, string message) { if (!okay) throw new InvalidOperationException(message); }
    public static bool HasTreeBank()
    {
        var bank = Resources.Load<NeonCityGreenBank>("NeonCityGreen/Bank");
        if (bank == null || bank.trees == null || bank.trees.Length < 2) return false;
        foreach (var species in bank.trees)
        {
            if (species == null || species.bark == null || species.branches == null || species.leaves == null || species.lods == null || species.lods.Length < 3) return false;
            foreach (var lod in species.lods) if (lod == null || lod.bark == null || lod.branches == null || lod.leaves == null) return false;
        }
        return true;
    }
    void Write() { if (output != null) File.WriteAllText(Path.Combine(output, "Downtown-QA-Progress.json"), JsonUtility.ToJson(report, true)); }
    void Finish(bool pass, string error)
    {
        if (done) return; done = true; driving = false; EndSample(); report.error = error; report.passed = pass; report.finishedUtc = DateTime.UtcNow.ToString("O");
        if (car != null) car.ClearDriverInput(); if (streamer != null && car != null) streamer.player = car.transform;
        RenderPipelineManager.endCameraRendering -= Rendered;
        DisposeCounters();
        if (output != null) { Write(); File.WriteAllText(Path.Combine(output, "Downtown-QA.json"), JsonUtility.ToJson(report, true)); }
        Debug.Log("DOWNTOWN QA " + (pass ? "PASS" : "FAIL") + " " + error); Application.Quit(pass ? 0 : 1);
    }
    void OnDestroy() { RenderPipelineManager.endCameraRendering -= Rendered; DisposeCounters(); }
}

// Installed on the original Rigidbody only for the opt-in fixture.
public sealed class NeonDowntownCollisionProbe : MonoBehaviour
{
    [NonSerialized] public NeonDowntownQa owner;
    void OnCollisionEnter(Collision collision) { if (owner != null) owner.RecordCollision(collision); }
}
