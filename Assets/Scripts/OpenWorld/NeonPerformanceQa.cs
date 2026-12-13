using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Opt-in Windows diagnostics. API comparison drives use the original controller
// and WheelColliders. Background collision review never certifies FPS values.
[DefaultExecutionOrder(14500)]
public sealed partial class NeonPerformanceQa : MonoBehaviour
{
    const string Flag = "-neon-performance-qa";
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] sealed class CameraSnapshot { public string name,type,target; public int width,height,cullingMask; public bool enabled; }
    [Serializable] sealed class CameraSnapshots { public List<CameraSnapshot> cameras; }
    static string requestedOutput;
    internal static bool HideVegetation { get; private set; }
    internal static bool SortGrassPatches {get;private set;}
    static readonly WaitForEndOfFrame EndFrame = new WaitForEndOfFrame();
    [Serializable] sealed class Report
    {
        public bool passed, saveProtected, muted, originalPipeline, screenshotsEnabled, cleanProbeGc, cityOnly, realtimeReflectionProbes, worldTour, apiComparison, night, postProcessing;
        public string reason, build, unity, gpu, graphicsApi, cpu, colourSpace, quality, upscaler, isolation, vehicleDetailFile, packageMode,graphicsJobs,vehicle,antiAliasing;
        public string vehicleGeometryVariant="original";
        public long geometryOriginalTriangles,geometryCandidateTriangles;
        public string method = "Real Windows player, 1920x1080, uncapped, daylight. End-of-frame wall intervals with profiler/GC/grass/streamer trace; setup/loading/artifact writes excluded. Three-second settling period precedes each measured probe. Motion moves a kinematic vehicle/camera/streaming-anchor and is not a physical driving test. Optional cleanProbeGc collects artifact garbage before settling; this is explicitly reported. No saved preferences or saves are written by this diagnostic.";
        public int width, height, vSync, targetFrameRate, msaa, shadowCascades, repeats, convoyPeers,trafficDensity,trafficStyle,textureMipmapLimit;
        public float renderScale, shadowDistance, stationarySeconds, motionSeconds, ruralKmh, highwayKmh, fsrSharpness,lodBias,farClip;
        public float grassDetail,treeDetail;
        public string vehicleResource, siteFilter;
        public bool vehicleShadowLod, grassOrdering, collisionOnly;
        public long vehicleShadowOriginalTriangles, vehicleShadowTriangles;
        public List<Probe> probes = new List<Probe>();
    }
    [Serializable] sealed class Probe
    {
        public string site, phase, file, startedUtc, finishedUtc, antiAliasing;
        public bool postProcessing;
        public long hudCalls,hudRepaintCalls;
        public double hudCpuMs;
        public int occludedModelsPeak,walkingBlockedFrames;
        public int roofShadowModelsPeak;
        public int roofShadowRenderersPeak;
        public double roofShadowCpuPeakMs;
        public double occlusionCpuMeanMs;
        public int samples, framesOver33Ms, framesOver50Ms, framesOver100Ms, loadedChunks, missingGrassFrames, repeat;
        public int minPeers, allPeersPresentedFrames, maxDetailedPeers, roomReads, poseWrites;
        public int chunkCrossings, slowNpcBuildFrames;
        public double peakNpcBuildMs;
        public float seconds, speedKmh, distance, meanMs, medianMs, p95Ms, p99Ms, maximumMs, peakGrassCpuMs, averageFps, onePercentLowFps;
        public bool focused, framebufferValid, skyReflectionReady, cityReflectionReady;
        public int cpuSamples, cpuFrameSamples, renderSamples, gpuSamples;
        public double cpuMedianMs, cpuFrameMedianMs, renderMedianMs, gpuMedianMs, presentWaitMedianMs;
        public int wheelContactFrames;
        public int allWheelContactFrames;
        public int roadWheelContactFrames,allRoadWheelContactFrames,publicApronWheelContacts;
        public int msaa, shadowCascades, shadowAtlas, textureMipmapLimit;
        public string cameraInventoryFile,frameTimingFile;
        public float shadowDistance, cascade2Split, skyMipBias;
        public float maxLaneError, meanSpeedKmh, routeMetres;
        public int pedestrianCreates, pedestrianLastCreateFrame;
        public int trafficLive,trafficCached,trafficReused;
        public int ringEnvironmentLoadingFrames;
        public double pedestrianLastCreateMs, pedestrianLastLoadMs, pedestrianLastInstantiateMs;
        public long processWorkingSetBytes, processPrivateBytes, graphicsDriverAllocatedBytes;
        public bool pedestrianResourcesReady;
        public Vector3 start, finish, cameraPosition, cameraEuler;
        public NeonPerformanceHitchTrace.Summary trace;
    }
    [Serializable] sealed class TextureInventory
    {
        public long totalRuntimeBytes;
        public List<TextureEntry> textures = new List<TextureEntry>();
    }
    [Serializable] sealed class TextureEntry
    {
        public string name, format, type;
        public int width, height;
        public long runtimeBytes;
    }
    sealed class Site
    {
        public NeonWorldExpansionPlan.Road expansionRoad;
        public string name; public Vector3 start, forward, eyeOffset, lookOffset; public float speed;
        public Func<float, Vector3> route;
        public Vector3? stationaryPoint;
        public Func<Vector3,float> progress;
        public float? distance;
    }
    readonly Report report = new Report();
    readonly List<float> times = new List<float>(65536);
    readonly FrameTiming[] frameTiming = new FrameTiming[1];
    readonly List<double> cpuTimings = new List<double>(4096), renderTimings = new List<double>(4096), gpuTimings = new List<double>(4096);
    readonly List<double> cpuFrameTimings = new List<double>(4096);
    readonly List<double> presentWaitTimings = new List<double>(4096);
    bool collectTimings;
    ulong lastTimingStamp;
    PrototypeCarController car;
    Rigidbody body;
    PrototypeFollowCamera follow;
    Camera live;
    NeonWorldStreamer streamer;
    NeonInstancedGrass grass;
    GameObject anchor;
    Site site;
    string output;
    bool moving, finished;
    bool driving;
    FieldInfo throttle, steering, braking;
    float driveProgress, driveSpeedSum;
    double motionStarted;
    Probe measuring;
    NeonPerformanceHitchTrace trace;
    NeonVillaPresence convoy;
    int repeat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor) return;
        string[] args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, Flag);
        if (index < 0) return;
        requestedOutput = index + 1 < args.Length && !args[index + 1].StartsWith("-", StringComparison.Ordinal)
            ? Path.GetFullPath(args[index + 1]) : Path.Combine(Application.persistentDataPath, "Performance-QA");
        new GameObject("Opt-in Windows performance survey").AddComponent<NeonPerformanceQa>();
    }
    IEnumerator Start()
    {
        output = requestedOutput; Directory.CreateDirectory(output);
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        while (!finished && stack.Count > 0)
        {
            bool more = false; object next = null; Exception failure = null;
            try { more = stack.Peek().MoveNext(); if (more) next = stack.Peek().Current; }
            catch (Exception error) { failure = error; }
            if (failure != null) { Finish(false, failure.ToString()); yield break; }
            if (!more) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
            if (next is IEnumerator nested) stack.Push(nested); else yield return next;
        }
    }
    IEnumerator Run()
    {
        report.saveProtected = NeonSaveSystem.IsDiagnosticRun; report.muted = NeonAudioOutput.TestMuted;
        Require(report.saveProtected && report.muted, "Diagnostic save guard and -neon-mute-audio required");
        Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "A real Windows graphics device is required");
        Require(Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-skip-menu") >= 0, "Use -neon-skip-menu");
        Application.runInBackground = true;
        for (int frame = 0; frame < 45; frame++) yield return null;
        string[] args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-neon-performance-textures") >= 0)
        {
            foreach (string feature in new[] { "supportsRayTracing", "supportsInlineRayTracing",
                "supportsAsyncCompute", "supportsComputeShaders", "supportsInstancing", "supportsNative16Bit" })
            {
                var property = typeof(SystemInfo).GetProperty(feature, BindingFlags.Public | BindingFlags.Static);
                Debug.Log("DX12 HARDWARE " + feature + "=" + (property == null ? "unavailable API" : property.GetValue(null)));
            }
            Debug.Log("DX12 HARDWARE shaderLevel=" + SystemInfo.graphicsShaderLevel +
                "; graphicsJobs=" + SystemInfo.renderingThreadingMode);
        }
        int isolationArg = Array.IndexOf(args, "-neon-city-isolate");
        report.isolation = isolationArg >= 0 && isolationArg + 1 < args.Length ? args[isolationArg + 1] : "none";
        Require(report.isolation is "none" or "vegetation" or "buildings" or "shadows" or "lights" or "vehicle", "Unknown render isolation");
        report.packageMode = NeonWorldQualityPackage.Enabled ? "updated" : "reference";
        collectTimings = Array.IndexOf(args, "-neon-city-timings") >= 0;
        Require(!collectTimings || FrameTimingManager.IsFeatureEnabled(), "Build with Frame Timing Stats for this probe");
        HideVegetation = report.isolation == "vegetation";
        int height = Mathf.RoundToInt(ReadRange(args, "-neon-performance-height", 1080, 720, 2160));
        // Let the player's initial window mode settle first. Requesting a mode
        // change at startup can leave a hidden window unable to finish camera rendering.
        Screen.SetResolution(1920, height, FullScreenMode.Windowed);
        for (int frame = 0; frame < 5; frame++) yield return null;
        int index = Array.IndexOf(args, "-neon-performance-quality");
        report.motionSeconds = ReadRange(args, "-neon-performance-motion-seconds", 12, 2, 90);
        report.stationarySeconds = ReadRange(args, "-neon-performance-stationary-seconds", 8, 2, 90);
        report.ruralKmh = ReadRange(args, "-neon-performance-rural-kmh", 160, 20, 220);
        report.highwayKmh = ReadRange(args, "-neon-performance-highway-kmh", 120, 60, 220);
        report.repeats = Mathf.RoundToInt(ReadRange(args, "-neon-performance-repeats", 1, 1, 4));
        report.screenshotsEnabled = Array.IndexOf(args, "-neon-performance-no-screenshots") < 0;
        report.cityOnly = Array.IndexOf(args, "-neon-performance-city-only") >= 0;
        report.cleanProbeGc = Array.IndexOf(args, "-neon-performance-clean-probe") >= 0;
        report.worldTour = Array.IndexOf(args, "-neon-performance-world-tour") >= 0;
        report.apiComparison = Array.IndexOf(args, "-neon-performance-api-comparison") >= 0;
        report.collisionOnly = Array.IndexOf(args, "-neon-expansion-collision-only") >= 0;
        Require(!report.collisionOnly || report.apiComparison && Array.IndexOf(args,"-neon-expansion-drive")>=0 &&
            Array.IndexOf(args,"-neon-expansion-fps")<0,
            "Background collision review requires the protected physical expansion drive fixture; FPS comparisons still require foreground");
        bool ridgeComparison = Array.IndexOf(args, "-neon-performance-ridge-comparison") >= 0;
        int convoyArg = Array.IndexOf(args, "-neon-performance-convoy");
        int frameLimit = Mathf.RoundToInt(ReadRange(args, "-neon-performance-frame-limit", -1, 30, 120));
        if (index >= 0)
        {
            Require(index + 1 < args.Length && int.TryParse(args[index + 1], out _), "Invalid transient quality index");
            int quality = int.Parse(args[index + 1]); Require(quality >= 0 && quality < QualitySettings.names.Length, "Quality index out of range");
            QualitySettings.SetQualityLevel(quality, true); NeonGraphicsQuality.Apply(quality);
            // The world tour and the graphics suite also use the exact in-game
            // mode (vegetation, shadow detail, reflections) rather than only the URP profile.
            if(report.apiComparison || report.worldTour || Array.IndexOf(args,"-neon-grafik-suite")>=0 || Array.IndexOf(args,"-neon-ridge-suite")>=0 || Array.IndexOf(args,"-neon-city-profile-suite")>=0 || Array.IndexOf(args,"-neon-traffic-projection-suite")>=0 || Array.IndexOf(args,"-neon-performance-stationary-only")>=0)
                NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(quality);
        }
        report.originalPipeline = Array.IndexOf(args, "-neon-performance-original") >= 0;
        if (report.originalPipeline) QualitySettings.renderPipeline = GraphicsSettings.defaultRenderPipeline;
        NeonGraphicsQuality.ApplyFrameLimit(frameLimit, Array.IndexOf(args, "-neon-performance-sync") >= 0);
        Time.timeScale = 1;
        // Transient diagnostic state only; do not call the settings save/apply
        // path or change the user's stored preferences.
        int requestedDensity = 1;
        int densityArgument = Array.IndexOf(args, "-neon-performance-traffic-density");
        if (densityArgument >= 0)
            Require(densityArgument + 1 < args.Length && int.TryParse(args[densityArgument + 1], out requestedDensity) &&
                requestedDensity >= 0 && requestedDensity <= 3, "Traffic density must be 0 low, 1 normal, 2 high or 3 off");
        typeof(NeonGameSettings).GetProperty("TrafficDensity",BindingFlags.Static|BindingFlags.Public).SetValue(null,requestedDensity);
        typeof(NeonGameSettings).GetProperty("TrafficStyle",BindingFlags.Static|BindingFlags.Public).SetValue(null,2);
        report.trafficDensity=NeonGameSettings.TrafficDensity;report.trafficStyle=NeonGameSettings.TrafficStyle;
        car = FindFirstObjectByType<PrototypeCarController>(); streamer = FindFirstObjectByType<NeonWorldStreamer>();
        follow = FindFirstObjectByType<PrototypeFollowCamera>();
        Require(car != null && streamer != null && follow != null, "Production components unavailable");
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Hidden).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) Require(villa.LeaveVilla(), "Cannot leave villa for diagnostic");
        if (villa != null) villa.enabled = false;
        car.ClearDriverInput(); car.enabled = false;
        body = car.GetComponent<Rigidbody>(); Require(body != null, "Vehicle rigidbody unavailable");
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.isKinematic = true;
        if (!report.apiComparison) body.interpolation = RigidbodyInterpolation.None;
        var selection = car.GetComponent<VillaVehicleSelection>();
        Require(selection!=null,"Vehicle selection unavailable");
        string qaVehicle="bmw_m4_f82";int qaVehicleIndex=Array.IndexOf(args,"-neon-expansion-vehicle");
        if(qaVehicleIndex>=0){Require(Array.IndexOf(args,"-neon-expansion-drive")>=0,"Alternate vehicle only allowed in the expansion collision fixture");qaVehicle=args[qaVehicleIndex+1];}
        if (selection != null) Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden).Invoke(selection, new object[] { qaVehicle, false }), "Reference vehicle unavailable");
        report.vehicle=selection.ActiveVehicleId;Require(report.vehicle==qaVehicle,"Incorrect reference vehicle");
        report.vehicleResource=VillaVehicleSelection.ResourcePath(report.vehicle);
        follow.enabled = false; live = follow.GetComponent<Camera>(); Require(live != null, "Production camera unavailable");
        live.enabled = true; live.targetTexture = null; live.fieldOfView = 60;
        live.farClipPlane=1000;live.allowDynamicResolution=false;report.farClip=live.farClipPlane;report.lodBias=QualitySettings.lodBias;
        var lighting = FindFirstObjectByType<NeonCityLighting>();
        if (lighting != null) lighting.SetNight(Array.IndexOf(args, "-neon-night") >= 0);
        report.night = lighting != null && lighting.IsNight;
        var vehicleLights = car.GetComponent<NeonVehicleLightingSystem>();
        if (vehicleLights != null)
        {
            vehicleLights.ResetForVehicleSelection();
            if (report.night) vehicleLights.SetControls(false, false, false, true, false);
            vehicleLights.RefreshLights();
        }
        if(RenderSettings.sun!=null)RenderSettings.sun.shadows=LightShadows.Soft;
        if (report.apiComparison)
        {
            NeonWeatherSettings.SetRain(false);
            NeonWeatherSettings.SetFog(false);
            car.SetHandlingMode(PrototypeCarController.HandlingMode.Sport);
            live.allowDynamicResolution = false;
            throttle = typeof(PrototypeCarController).GetField("throttle", Hidden);
            steering = typeof(PrototypeCarController).GetField("steering", Hidden);
            braking = typeof(PrototypeCarController).GetField("braking", Hidden);
            Require(throttle != null && steering != null && braking != null, "Comparison driver inputs unavailable");
            report.method = "Release Windows player, fixed 1920x1080 camera at render scale 1.00, daylight and dry weather, uncapped, timeScale=1. Each timed route receives its specified entry velocity once during setup; afterwards only scripted steering, throttle and brake inputs use the original controller and WheelColliders over fixed route distances, without pose resets. Traffic population is settled before sampling. Setup, loading and image writes are outside the sampled drive. Separate zero-speed departures inspect acceleration and physical access.";
            if(report.collisionOnly)report.method += " Explicit background collision review: focus is not required, so recorded frame timings must not be used as an FPS comparison. Road support, all-wheel asphalt contact, lane error, route completion, native graphics and save protection checks remain active.";
        }
        foreach (var candidate in FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None))
            if (!candidate.IsLocalSurface && candidate.gameObject.scene == streamer.gameObject.scene) { grass = candidate; break; }
        Require(grass != null, "Production vegetation unavailable");
        anchor = new GameObject("Performance survey streaming anchor"); streamer.player = anchor.transform;
        report.build = Application.buildGUID; report.unity = Application.unityVersion; report.gpu = SystemInfo.graphicsDeviceName;
        report.graphicsApi = SystemInfo.graphicsDeviceType.ToString(); report.cpu = SystemInfo.processorType;
        report.graphicsJobs=SystemInfo.renderingThreadingMode.ToString();
        report.colourSpace = QualitySettings.activeColorSpace.ToString(); report.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
        report.vSync = QualitySettings.vSyncCount; report.targetFrameRate = Application.targetFrameRate;
        report.textureMipmapLimit=QualitySettings.globalTextureMipmapLimit;
        report.grassDetail=NeonInstancedGrass.DetailScale;report.treeDetail=NeonNaturePresentation.DetailScale;
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        Require(pipeline != null, "Universal render pipeline unavailable");
        int msaaOverride = Mathf.RoundToInt(ReadRange(args, "-neon-performance-msaa", -1, 1, 8));
        if (msaaOverride is 1 or 2 or 4 or 8 || report.isolation is "shadows" or "lights")
        {
            pipeline = Instantiate(pipeline);
            if (msaaOverride is 1 or 2 or 4 or 8) pipeline.msaaSampleCount = msaaOverride;
            if (report.isolation == "shadows") pipeline.shadowDistance = 0;
            if (report.isolation == "lights") pipeline.maxAdditionalLightsCount = 0;
            QualitySettings.renderPipeline = pipeline;
        }
        int aaArg = Array.IndexOf(args, "-neon-performance-aa");
        if (aaArg >= 0)
        {
            Require(aaArg + 1 < args.Length, "Missing diagnostic AA selection");
            int aa = args[aaArg + 1] == "TAA" ? 6 : args[aaArg + 1] == "SMAA" ? 3 : args[aaArg + 1] == "FXAA" ? 2 : -1;
            Require(aa >= 0, "Diagnostic AA must be TAA, SMAA or FXAA");
            pipeline.msaaSampleCount = 1;
            var presentation = NeonGameSettings.Instance.GetComponent<NeonGraphicsPresentation>();
            Require(presentation != null, "Graphics presentation unavailable");
            presentation.Configure(100, 100, false, aa, 2, false);
        }
        bool cascadeDriveAba=Array.IndexOf(args,"-neon-shadow-layout-aba")>=0;
        int driveOriginalCascades=pipeline.shadowCascadeCount,driveOriginalAtlas=pipeline.mainLightShadowmapResolution;
        float driveOriginalSplit=pipeline.cascade2Split;
        if(cascadeDriveAba)
        {
            Require(report.apiComparison && NeonSaveSystem.IsDiagnosticRun,"Cascade ABA requires protected physical comparison");
            report.repeats=3;
            report.method+=" Matched original/candidate/original shadow-layout drives run in this one player. Repeat2 uses two4096 cascades at unchanged distance; repeats1/3 retain original cascades and atlas. Actual per-probe atlas and cascades are recorded. No normal-game quality change.";
        }
        if(Array.IndexOf(args,"-neon-shadow-layout-drive")>=0)
        {
            Require(report.apiComparison && NeonSaveSystem.IsDiagnosticRun,"Shadow layout drive requires protected original-controller comparison");
            pipeline.shadowCascadeCount=2;pipeline.mainLightShadowmapResolution=4096;pipeline.cascade2Split=.12f;
            report.method+=" Opt-in two-cascade4096 shadow atlas; unchanged shadow distance, visible geometry, materials, light intensities, vegetation and render scale. Normal-game profile unchanged.";
        }
        report.antiAliasing = live.GetUniversalAdditionalCameraData().antialiasing.ToString();
        report.postProcessing = live.GetUniversalAdditionalCameraData().renderPostProcessing;
        if (report.night) report.method = report.method.Replace("daylight", "night");
        report.renderScale = pipeline.renderScale; report.msaa = pipeline.msaaSampleCount;
        report.upscaler = pipeline.upscalingFilter.ToString();
        report.fsrSharpness = pipeline.fsrSharpness;
        report.shadowDistance = pipeline.shadowDistance; report.shadowCascades = pipeline.shadowCascadeCount;
        report.realtimeReflectionProbes = QualitySettings.realtimeReflectionProbes;
        report.width = Screen.width; report.height = Screen.height;
        Require(report.width == 1920 && report.height == height, "Requested framebuffer unavailable.");
        if (report.apiComparison)
        {
            Require(height == 1080 && pipeline.renderScale == 1f && (!adaptiveUltraRun || report.quality == "Ultra") && collectTimings &&
                report.vSync == 0 && report.targetFrameRate == -1 && report.isolation == "none",
                "API comparison requires native 1080p, frame timings and uncapped, unmodified rendering");
            Debug.Log(FormattableString.Invariant(
                $"DX COMPARISON build={report.build}; API={report.graphicsApi}; {Screen.width}x{Screen.height}; renderScale={pipeline.renderScale:F2}; dynamicResolution={live.allowDynamicResolution}; quality={report.quality}; MSAA={report.msaa}; shadows={report.shadowDistance}m/{report.shadowCascades}/{RenderSettings.sun?.shadows}; view={live.farClipPlane}m; VSync={report.vSync}; cap={report.targetFrameRate}; handling={car.CurrentHandlingMode}; traffic={NeonGameSettings.TrafficDensity}/{NeonGameSettings.TrafficStyle}"));
        }
            if (adaptiveUltraRun) report.method += " GPU-budgeted draw distances and shadows, native render scale 1.00 throughout.";
        if (height != 1080) report.method = report.method.Replace("1920x1080", "1920x" + height);
        trace = new NeonPerformanceHitchTrace();
        if (convoyArg >= 0)
        {
            Require(convoyArg + 1 < args.Length, "Missing convoy certificate fingerprint.");
            report.convoyPeers = Mathf.RoundToInt(ReadRange(args, "-neon-performance-convoy-peers", 7, 1, 15));
            report.method += " The Unity player joined a local HTTPS room with simulated convoy peers and ~90 ms round-trip latency.";
            yield return NeonMultiplayerFpsProbe.JoinConvoy(this, walker, args[convoyArg + 1], report.convoyPeers, result => convoy = result);
        }
        if (frameLimit > 0) report.method = report.method.Replace("uncapped", frameLimit + " FPS limit");
        float y = NeonOpenWorldRoads.RoadHeight + .82f;
        var sites = new[] {
            new Site { name = "Innenstadt", start = new Vector3(3.5f,y,99), forward = Vector3.forward, speed = 80, eyeOffset = new Vector3(0,2.2f,-6), lookOffset = new Vector3(0,.5f,9) },
            new Site { name = "Landstrasse-Gras", start = new Vector3(-3003.5f,y,-3200), forward = Vector3.forward, speed = report.ruralKmh, eyeOffset = new Vector3(0,2.2f,-6), lookOffset = new Vector3(0,.5f,9) },
            new Site { name = "Villa-Zufahrt", start = new Vector3(3.5f,y,-30), forward = Vector3.forward, speed = 30, eyeOffset = new Vector3(0,2.2f,-6), lookOffset = new Vector3(-8,1.5f,12) }
        };
        if (Array.IndexOf(args, "-neon-performance-regional-survey") >= 0)
            sites = new[] {
                Regional("Hafen-West", -3000, -3200, -3.5f), Regional("Hafen-West-Sued", -3000, -3670),
                Regional("Kuestenweg", -4000, -2400), Regional("Suedhafen", -2000, -3920),
                Regional("Wohnachse-Sued", -1000, -1840), Regional("Wohnachse-West", -2000, 860),
                Regional("Gewerbe-Ost", 2000, -2200), Regional("Flugfeld", 3000, 240),
                Regional("Waldkante", -3000, 3320), Regional("Osthang", 4000, 1790),
                Regional("Hoehenweg", 1000, 4020), Regional("Suedost", 3000, -3650)
            };
        Site Regional(string name, float x, float z, float offset = 3.5f) => new Site { name = name,
            start = new Vector3(x + offset, y, z), forward = Vector3.forward, speed = 65,
            eyeOffset = new Vector3(0, 2.2f, -6), lookOffset = new Vector3(0, .5f, 9) };
        if (report.apiComparison)
        {
            sites = new[] {
                DrivingSite("Innenstadt", 55, d => new Vector3(3.5f, y, 300 + d)),
                DrivingSite("Autobahn", report.highwayKmh, d => NeonPhase5A3Highway.LanePoint(-3300 + d, -1, 1) + Vector3.up * .82f),
                DrivingSite("Werkstatt-Sa-Cala", 35, d => new Vector3(3.5f, y, -350 + d))
            };
            sites[0].stationaryPoint=new Vector3(3.5f,y,105);
            report.method+=" The stationary downtown camera remains at z=105. Its physical drive starts at z=300, outside the independent workshop junction controller's queue; the earlier interrupted drive at z=149.7 is retained as a separate traffic finding.";
        }
        if(report.apiComparison && Array.IndexOf(args,"-neon-performance-landscape")>=0)
        {
            var expanded=new List<Site>(sites);
            expanded.Add(DrivingSite("Landschaft-Hafen-West",80,d=>new Vector3(-2996.5f,y,-3200+d)));
            sites=expanded.ToArray();
        }
        if (ridgeComparison)
        {
            Require(convoy == null, "Ridge comparison requires an offline game.");
            repeat = 1;
            yield return SurveyRidge(sites[0], true);
            bool complete = report.probes.TrueForAll(probe => probe.missingGrassFrames == 0);
            Finish(complete, "Ridge comparison recorded both tree detail profiles at the same Ultra camera and route.");
            yield break;
        }
        // The old rural probe at x=-3000 no longer has streamed vegetation in the
        // current world; the world tour covers the countryside via its own routes.
        if (report.worldTour) sites = Array.FindAll(sites, candidate => candidate.name != "Landstrasse-Gras");
        sites=ExpansionSites(args,sites);
        if(Array.IndexOf(args,"-neon-traffic-projection-suite")>=0||Array.IndexOf(args,"-neon-traffic-chamber-suite")>=0)
        {
            yield return SurveyTrafficProjection(sites[0]);
            Finish(true,"Native traffic lamp geometry verification and appearance pairs completed; constructor timings are separate from gameplay FPS.");
            yield break;
        }
        if (Array.IndexOf(args, "-neon-graphics-calibration-suite") >= 0)
        {
            site = sites[0];
            SetPose(site.stationaryPoint ?? site.start);
            yield return NeonWorldLoading.Prepare(site.stationaryPoint ?? site.start);
            Require(NeonWorldLoading.Succeeded, "Calibration area preparation failed");
            follow.enabled = false; SetPose(site.stationaryPoint ?? site.start);
            yield return CalibrationSuite(lighting);
            Finish(true, "Native 1920x1080 calibration and options images only; no FPS claim; no preferences written.");
            yield break;
        }
        if (Array.IndexOf(args, "-neon-forest-crossing-suite") >= 0)
        {
            yield return ForestCrossingSuite();
            Finish(true, "Continuous cold and warm forest crossings completed with original controller, complete vegetation and collision support.");
            yield break;
        }
        if (Array.IndexOf(args, "-neon-ridge-suite") >= 0)
        {
            yield return RidgeSuite(sites[0]);
            Finish(true, "Neon Ridge render-cost isolation recorded; categories restored; no preferences written.");
            yield break;
        }
        if (Array.IndexOf(args, "-neon-grafik-suite") >= 0)
        {
            Require(!report.apiComparison, "Graphics A/B suite uses frozen fixed cameras");
            yield return GrafikSuite(villa, walker, lighting, sites[0]);
            Finish(true, "Graphics A/B at fixed cameras: variant images and render costs recorded; mode restored; no preferences written.");
            yield break;
        }
        if(Array.IndexOf(args,"-neon-performance-villa-suite")>=0)
        {
            Require(report.apiComparison,"Villa suite requires the protected normal-controller fixture");
            yield return SurveyVillaPerformance(villa,walker);
            Finish(true,VillaWalkOnly ? "Native living-room and garage walks completed in "+report.siteFilter : Array.IndexOf(args,"-neon-villa-gpu-costs")>=0
                ?"Native frozen garage render-category isolation completed; removed categories restored. No gameplay-FPS or complete villa certification."
                :"Native Villa living-room and garage control/candidate/control render probes and collision-constrained walking completed. This does not certify every room or the complete road network.");
            yield break;
        }
        if (Array.IndexOf(args, "-neon-city-profile-suite") >= 0)
        {
            Require(!report.apiComparison, "Render isolation is separate from physical comparison drives");
            yield return ProfileCity(sites[0], pipeline);
            Finish(true, "Fixed-camera diagnostic isolation; hidden categories are restored after every probe. No quality change is saved.");
            yield break;
        }
        int siteArgument = Array.IndexOf(args, "-neon-performance-site");
        if (siteArgument >= 0)
        {
            Require(siteArgument + 1 < args.Length, "Missing physical route filter");
            report.siteFilter = args[siteArgument + 1];
            Require(report.apiComparison && Array.Exists(sites, candidate => candidate.name == report.siteFilter), "Unknown physical route filter");
        }
        if (Array.IndexOf(args, "-neon-shadow-proxy-drive") >= 0)
        {
            Require(report.apiComparison, "Physical shadow comparison requires the original-controller route");
            var model = car.transform.Find("Selected car - bmw_m4_f82");
            Require(model != null, "Selected F82 model missing");
            var proxy = NeonVehicleShadowProxyQa.Create(car.transform);
            yield return proxy.Prepare(model);
            Require(proxy.RendererCount > 0, "No matching shadow geometry for the active F82 resource");
            proxy.SetActive(true);
            report.vehicleShadowLod = true;
            report.vehicleShadowOriginalTriangles = proxy.OriginalTriangles;
            report.vehicleShadowTriangles = proxy.ProxyTriangles;
            report.method += " Opt-in native LOD1 shadows only; original visible vehicle meshes and colliders remain active.";
        }
        if(Array.IndexOf(args,"-neon-visible-lod-drive")>=0)
        {
            Require(report.apiComparison && !report.vehicleShadowLod,"Visible geometry comparison requires a separate original-controller route");
            var model=car.transform.Find("Selected car - bmw_m4_f82");
            Require(model!=null,"Selected F82 model missing");
            var geometry=NeonVehicleVisibleLodQa.Create(car.transform);
            yield return geometry.Prepare(model);
            Require(geometry.RendererCount>0,"No matching visible LOD geometry");
            geometry.SetActive(true);
            report.vehicleGeometryVariant="native-visible-lod-1";
            report.geometryOriginalTriangles=geometry.OriginalTriangles;
            report.geometryCandidateTriangles=geometry.CandidateTriangles;
            report.method+=" Opt-in native LOD1 on eligible opaque visible/shadow meshes; materials, renderer identities, transforms and colliders retained. Candidate quality is not approved by triangle counts.";
        }
        if(Array.IndexOf(args,"-neon-grass-order-drive")>=0)
        {
            Require(report.apiComparison,"Grass ordering drive requires normal-controller comparison mode");
            SortGrassPatches=true;report.grassOrdering=true;
            report.method+=" Opt-in grass submission ordering only; identical instances, LODs, shaders, density and shadows. Normal-game activation remains off.";
        }
        for (repeat = 1; repeat <= report.repeats; repeat++) foreach (Site next in sites)
        {
            if (!string.IsNullOrEmpty(report.siteFilter) && next.name != report.siteFilter) continue;
            if (report.cityOnly && next.name != "Innenstadt") continue;
            if(cascadeDriveAba)
            {
                bool candidate=repeat==2;
                pipeline.shadowCascadeCount=candidate?2:driveOriginalCascades;
                pipeline.mainLightShadowmapResolution=candidate?4096:driveOriginalAtlas;
                pipeline.cascade2Split=candidate?.12f:driveOriginalSplit;
            }
            site = next; moving = false; SetStartPose();
            if(site.stationaryPoint.HasValue)SetPose(site.stationaryPoint.Value);
            yield return NeonWorldLoading.Prepare(site.stationaryPoint??site.start);
            if (SkipUnloadable && !(NeonWorldLoading.Succeeded && string.IsNullOrEmpty(NeonWorldLoading.Error)))
            { SkipRoute(site.name, NeonWorldLoading.Error); continue; }
            Require(NeonWorldLoading.Succeeded && string.IsNullOrEmpty(NeonWorldLoading.Error), "Loading failed at " + site.name);
            // The loading gate prepares the ordinary follow view. Reapply this
            // survey's deterministic camera before its measured warmup.
            follow.enabled = false; SetStartPose();
            if(site.stationaryPoint.HasValue)SetPose(site.stationaryPoint.Value);
            yield return SettleTraffic();
            if (report.isolation == "buildings")
                foreach (var renderer in streamer.GetComponentsInChildren<MeshRenderer>())
                    if (BelongsToCityBlock(renderer.transform)) renderer.forceRenderingOff = true;
            if (report.isolation == "vehicle")
                foreach (var renderer in car.GetComponentsInChildren<Renderer>()) renderer.forceRenderingOff = true;
            double warmupUntil = Time.realtimeSinceStartupAsDouble + 3;
            while (Time.realtimeSinceStartupAsDouble < warmupUntil) yield return null;
            yield return Measure("Stand", report.stationarySeconds, false);
            // Regional coverage uses live simulation at fixed driver views.
            // Repositioning is setup, not a claim of physically driving a road.
            if(Array.IndexOf(args,"-neon-performance-stationary-only")>=0)continue;
            if(site.stationaryPoint.HasValue)
            {
                SetStartPose();yield return NeonWorldLoading.Prepare(site.start);
                Require(NeonWorldLoading.Succeeded,"Driving start preload failed");follow.enabled=false;SetStartPose();
                yield return SettleTraffic();
            }
            yield return Measure("Bewegung", report.motionSeconds, true);
        }
        if (convoy != null) yield return convoy.Leave();
        convoy = null;
        if (report.worldTour) yield return SurveyWorld(villa, walker, lighting, sites[0]);
        if (report.apiComparison && report.screenshotsEnabled)
        {
            // Fixed oblique view on the workshop approach, after the timed drives.
            Vector3 position = new Vector3(-19f, .9f, -90f);
            car.transform.SetPositionAndRotation(position, Quaternion.identity);
            live.transform.position = position + new Vector3(4.3f, 1.5f, 4.8f);
            live.transform.LookAt(position + Vector3.up * .6f);
            yield return null;
            yield return EndFrame;
            report.vehicleDetailFile = "BMW-M4-Lack-Glas-Schatten.png";
            Require(CaptureFramebuffer(report.vehicleDetailFile), "Empty vehicle detail framebuffer");
        }
        bool coveragePassed = true;
        foreach (Probe probe in report.probes) coveragePassed &= probe.missingGrassFrames == 0;
        Finish(coveragePassed, coveragePassed
            ? "All requested frame probes and hitch traces recorded with no missing vegetation samples; inspect timings and available images. No physical vehicle-driving certification or target-FPS guarantee."
            : "Probes recorded, but missing vegetation frames were observed. Inspect the per-probe coverage counts before accepting this profile.");
    }

    static Site DrivingSite(string name, float speed, Func<float, Vector3> route) =>
        new Site { name = name, speed = speed, start = route(0), route = route };

    void SetStartPose()
    {
        if (site.route == null) SetPose(site.start);
        else SetRoutePose(0);
    }

    IEnumerator ProfileCity(Site city, UniversalRenderPipelineAsset original)
    {
        site=city;repeat=1;moving=false;SetStartPose();
        yield return NeonWorldLoading.Prepare(site.start);
        Require(NeonWorldLoading.Succeeded,"City profiling load failed");
        follow.enabled=false;SetStartPose();
        yield return SettleTraffic();
        float previousTimeScale=Time.timeScale;Time.timeScale=0;
        float soakSeconds=ReadRange(Environment.GetCommandLineArgs(),"-neon-performance-soak-seconds",0,0,120);
        if(soakSeconds>0)
        {
            report.method+=" An unmeasured full-scene GPU soak of "+soakSeconds.ToString(CultureInfo.InvariantCulture)+" seconds precedes the first control; unchanged controls still determine stability.";
            double soakEnd=Time.realtimeSinceStartupAsDouble+soakSeconds;
            while(Time.realtimeSinceStartupAsDouble<soakEnd)yield return EndFrame;
        }
        report.method="Native fixed-camera render-cost isolation. The scene is preloaded and traffic population is settled, then timeScale=0 freezes traffic and vegetation animation identically across category probes. These diagnostic FPS/CPU values are not gameplay performance; separate timeScale=1 physical comparison drives measure normal gameplay. No rendering settings or simulation changes are saved.";
        report.method+=" Render options use the same transient in-game preset as the normal-physics comparison, including post-processing and profile vegetation density.";
        if(soakSeconds>0)report.method+=" Unmeasured full-scene soak="+soakSeconds.ToString(CultureInfo.InvariantCulture)+" seconds; unchanged controls still determine stability.";
        var pipeline=Instantiate(original);QualitySettings.renderPipeline=pipeline;
        float shadowDistance=pipeline.shadowDistance;int lights=pipeline.maxAdditionalLightsCount;
        var buildings=new List<Renderer>();
        var detailBuildings=new List<Renderer>();
        foreach(var renderer in streamer.GetComponentsInChildren<MeshRenderer>())
            if(BelongsToCityBlock(renderer.transform))buildings.Add(renderer);
        foreach(var renderer in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            if(renderer.name.StartsWith("City40 ",StringComparison.Ordinal)||renderer.name.StartsWith("Distant avenue",StringComparison.Ordinal))detailBuildings.Add(renderer);
        var playerRenderers=car.GetComponentsInChildren<Renderer>();
        var playerShadows=new ShadowCastingMode[playerRenderers.Length];
        for(int i=0;i<playerShadows.Length;i++)playerShadows[i]=playerRenderers[i].shadowCastingMode;
        bool orderingExperiment=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-ordering-experiment")>=0;
        bool aaExperiment=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-native-aa-experiment")>=0;
        bool hudExperiment=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-hud-repaint-experiment")>=0;
        PrototypeDrivingHUD.ProfileDashboard=hudExperiment;
        var aaPresentation=aaExperiment?NeonGameSettings.Instance.GetComponent<NeonGraphicsPresentation>():null;
        if(aaExperiment)Require(NeonSaveSystem.IsDiagnosticRun&&aaPresentation!=null&&pipeline.msaaSampleCount==4&&report.antiAliasing=="None","Native AA comparison requires protected original 4x MSAA profile");
        bool shadowExperiment=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-shadow-batch-experiment")>=0;
        bool meshExperiment=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-mesh-cache-experiment")>=0;
        bool proxyExperiment=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-shadow-proxy-experiment")>=0;
        bool cascadeExperiment=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-shadow-layout-experiment")>=0;
        bool skyExperiment=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-sky-mip-experiment")>=0;
        bool visibleExperiment=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-visible-lod-experiment")>=0;
        bool layoutExperiment=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-vertex-layout-experiment")>=0;
        bool seamExperiment=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-sky-seam-experiment")>=0;
        var seamSky=seamExperiment?RenderSettings.skybox:null;
        var seamShader=seamExperiment?Resources.Load<Shader>("NeonGraphics/PanoramicSeamless"):null;
        if(seamExperiment)Require(!report.night && seamSky!=null && seamSky.shader.name=="Skybox/Panoramic" &&
            seamSky.GetFloat("_Mapping")==1 && seamSky.GetFloat("_ImageType")==0 && seamSky.GetFloat("_Layout")==0 &&
            seamShader!=null && seamShader.isSupported,"Seam experiment requires the unchanged daytime 360-degree panoramic sky and supported candidate shader");
        var originalSkyShader=seamSky!=null?seamSky.shader:null;
        var skyTexture=skyExperiment?Resources.Load<Texture2D>("NeonNature/DaySky"):null;
        if(skyExperiment)Require(skyTexture!=null && skyTexture.width==8192 && skyTexture.mipmapCount>=3,"8K sky with existing mipmaps is required for sky sampling isolation");
        float originalSkyBias=skyTexture!=null?skyTexture.mipMapBias:0;
        int originalCascades=pipeline.shadowCascadeCount,originalShadowAtlas=pipeline.mainLightShadowmapResolution;
        float originalCascadeSplit=pipeline.cascade2Split;
        var meshCache=meshExperiment?NeonVehicleMeshCacheQa.Prepare(car.transform):null;
        if(meshExperiment)Require(meshCache!=null&&meshCache.FilterCount>0,"No eligible exact vertex cache meshes");
        var shadowBatch=shadowExperiment?NeonF82ShadowBatch.Prepare(car.transform):null;
        if(shadowExperiment)Require(shadowBatch!=null && shadowBatch.SourceCount>1,"No eligible exact shadow batches");
        NeonVehicleShadowProxyQa shadowProxy = null;
        if(proxyExperiment)
        {
            shadowProxy = NeonVehicleShadowProxyQa.Create(car.transform);
            var model = car.transform.Find("Selected car - bmw_m4_f82");
            Require(model != null, "Shadow proxy reference model absent");
            yield return shadowProxy.Prepare(model);
            Require(shadowProxy.RendererCount > 0, "No eligible bounded shadow proxy geometry");
        }
        NeonVehicleVisibleLodQa visibleLod=null;
        if(visibleExperiment)
        {
            visibleLod=NeonVehicleVisibleLodQa.Create(car.transform);
            var visibleModel=car.transform.Find("Selected car - bmw_m4_f82");
            Require(visibleModel!=null,"Visible LOD reference model absent");
            yield return visibleLod.Prepare(visibleModel);
            Require(visibleLod.RendererCount>0,"No eligible visible LOD geometry");
            report.method+=" Visible LOD1 is an opt-in image/performance candidate, not approved normal-game geometry. Renderer identity, materials, transforms and colliders are retained.";
        }
        NeonVehicleVertexLayoutQa vertexLayout=null;
        if(layoutExperiment)
        {
            vertexLayout=NeonVehicleVertexLayoutQa.Create(car.transform);
            var layoutModel=car.transform.Find("Selected car - bmw_m4_f82");
            Require(layoutModel!=null,"Vertex layout reference model absent");
            yield return vertexLayout.Prepare(layoutModel);
            Require(vertexLayout.FilterCount>0,"No eligible exact vertex layouts");
            report.method+=" Exact vertex layout experiment preserves every attribute byte, oriented index, material, transform and collider; only stream layout changes. Normal-game activation remains off.";
        }
        var originalSort=live.opaqueSortMode;
        string[] modes=orderingExperiment?new[]{"none","front-to-back","grass-order","both-order","none"}:
            new[]{"none","vehicle","vehicle-shadows","vegetation","buildings","detail-buildings","shadows","lights","none"};
        if(shadowExperiment)modes=new[]{"none","shadow-batches","none","shadow-batches","none"};
        if(hudExperiment)
        {
            modes=new[]{"none","hud-repaint-only","none","hud-repaint-only","none"};
            report.method+=" HUD controls remain active in every event. Diagnostic reference also recalculates noninteractive instruments on nonpainting IMGUI events; candidate calculates the same instrument pixels on Repaint only. Native images and actual instrument CPU work are recorded.";
        }
        if(meshExperiment)modes=new[]{"none","compact-meshes","cache-meshes","none","cache-meshes","none"};
        if(proxyExperiment)modes=new[]{"none","native-shadow-lod","none","native-shadow-lod","none"};
        if(visibleExperiment)modes=new[]{"none","native-visible-lod","none","native-visible-lod","none"};
        if(layoutExperiment)modes=new[]{"none","exact-vertex-layout","none","exact-vertex-layout","none"};
        if(cascadeExperiment)modes=new[]{"none","two-cascades-4k","none","two-cascades-4k","none"};
        if(aaExperiment)
        {
            modes=new[]{"none","native-taa","none","native-smaa","none"};
            report.method+=" Native AA comparison retains scale1, geometry, textures, lights and shadows. Original4xMSAA versus native TAA or SMAA; no upscaling. Static samples do not certify temporal quality during driving.";
        }
        if(skyExperiment)report.method+=" Sky experiment changes only texture mipMapBias 0/1/2; actual selected mips remain derivative-dependent and resident 8K memory is unchanged. It is not a separately imported 4K/2K texture comparison.";
        if(skyExperiment)modes=new[]{"sky-full","sky-bias-plus-1","sky-full","sky-bias-plus-2","sky-full"};
        if(seamExperiment)
        {
            modes=new[]{"sky-original","sky-periodic-gradients","sky-original","sky-periodic-gradients","sky-original"};
            report.method+=" Sky seam A/B keeps image, resolution, mipmaps, rotation, tint and exposure; only periodic panorama sampling gradients change. Not yet approved normal-game shader.";
        }
        try
        {
            for(int i=0;i<modes.Length;i++)
            {
                string mode=modes[i];HideVegetation=mode=="vegetation";
                if(hudExperiment)PrototypeDrivingHUD.SetLegacyDashboardForDiagnostic(mode=="none");
                if(aaExperiment)
                {
                    int option=mode=="native-taa"?6:mode=="native-smaa"?3:0;
                    pipeline.msaaSampleCount=option==0?4:1;
                    aaPresentation.Configure(100,100,false,option,2,false);
                    for(int settle=0;settle<32;settle++)yield return EndFrame;
                }
                if(seamSky!=null)seamSky.shader=mode=="sky-periodic-gradients"?seamShader:originalSkyShader;
                if(skyTexture!=null)skyTexture.mipMapBias=mode=="sky-bias-plus-1"?1:mode=="sky-bias-plus-2"?2:originalSkyBias;
                live.opaqueSortMode=mode=="front-to-back"||mode=="both-order"?UnityEngine.Rendering.OpaqueSortMode.FrontToBack:originalSort;
                SortGrassPatches=mode=="grass-order"||mode=="both-order";
                foreach(var r in buildings)r.forceRenderingOff=mode=="buildings";
                foreach(var r in detailBuildings)r.forceRenderingOff=mode=="buildings"||mode=="detail-buildings";
                foreach(var r in playerRenderers)r.forceRenderingOff=mode=="vehicle";
                for(int k=0;k<playerRenderers.Length;k++)playerRenderers[k].shadowCastingMode=mode=="vehicle-shadows"?ShadowCastingMode.Off:playerShadows[k];
                shadowBatch?.SetBatching(mode=="shadow-batches");
                shadowProxy?.SetActive(mode=="native-shadow-lod");
                visibleLod?.SetActive(mode=="native-visible-lod");
                vertexLayout?.SetActive(mode=="exact-vertex-layout");
                meshCache?.SetVariant(mode=="compact-meshes"?1:mode=="cache-meshes"?2:0);
                pipeline.shadowDistance=mode=="shadows"?0:shadowDistance;
                pipeline.shadowCascadeCount=mode=="two-cascades-4k"?2:originalCascades;
                pipeline.mainLightShadowmapResolution=mode=="two-cascades-4k"?4096:originalShadowAtlas;
                pipeline.cascade2Split=mode=="two-cascades-4k"?.12f:originalCascadeSplit;
                pipeline.maxAdditionalLightsCount=mode=="lights"?0:lights;
                report.isolation=mode;
                yield return Measure("Isolation-"+i.ToString("D2")+"-"+mode,report.stationarySeconds,false);
            }
            if(seamExperiment)
            {
                Vector3 savedPosition=live.transform.position;Quaternion savedRotation=live.transform.rotation;
                try
                {
                    foreach(float angle in new[]{0f,30f})
                    {
                        Vector3 direction=Quaternion.Euler(0,angle,0)*new Vector3(-.9063078f,.20f,-.4226183f);
                        live.transform.SetPositionAndRotation(car.transform.position+Vector3.up*3,Quaternion.LookRotation(direction));
                        foreach(bool candidate in new[]{false,true})
                        {
                            seamSky.shader=candidate?seamShader:originalSkyShader;
                            for(int frame=0;frame<4;frame++)yield return EndFrame;
                            Require(CaptureFramebuffer("Himmel-Naht-"+angle.ToString("00",System.Globalization.CultureInfo.InvariantCulture)+(candidate?"-Kandidat.png":"-Original.png")),"Sky seam image capture failed");
                        }
                    }
                }
                finally{live.transform.SetPositionAndRotation(savedPosition,savedRotation);}
            }
            if(aaExperiment)
            {
                Vector3 aaPosition=live.transform.position;Quaternion aaRotation=live.transform.rotation;
                var aaOffsets=new[]{new Vector3(4.2f,1.5f,4.9f),new Vector3(-4.2f,1.4f,-4.9f),new Vector3(5.5f,1.6f,0)};
                try
                {
                    for(int angle=0;angle<aaOffsets.Length;angle++)
                    {
                        live.transform.position=car.transform.position+car.transform.TransformVector(aaOffsets[angle]);
                        live.transform.rotation=Quaternion.LookRotation(car.transform.position+Vector3.up*.65f-live.transform.position);
                        foreach(int aaOption in new[]{0,6,3})
                        {
                            pipeline.msaaSampleCount=aaOption==0?4:1;
                            aaPresentation.Configure(100,100,false,aaOption,2,false);
                            for(int frame=0;frame<32;frame++)yield return EndFrame;
                            string label=aaOption==0?"MSAA4":aaOption==6?"TAA":"SMAA";
                            Require(CaptureFramebuffer("AA-Nah-"+angle.ToString("D2")+"-"+label+".png"),"Native AA close review failed");
                        }
                    }
                }
                finally{live.transform.SetPositionAndRotation(aaPosition,aaRotation);}
            }
            if(proxyExperiment || visibleExperiment || layoutExperiment || cascadeExperiment)
            {
                // All stills are outside timing. Freeze and identical camera
                // positions make changes to the shadow silhouette reviewable.
                var offsets=new[]{new Vector3(4.2f,1.5f,4.9f),new Vector3(-4.2f,1.4f,-4.9f),
                    new Vector3(5.5f,1.6f,0),new Vector3(4.5f,5.5f,-3.5f)};
                for(int angle=0;angle<offsets.Length;angle++)
                {
                    live.transform.position=car.transform.position+car.transform.TransformVector(offsets[angle]);
                    live.transform.rotation=Quaternion.LookRotation(car.transform.position+Vector3.up*.65f-live.transform.position);
                    foreach(bool candidate in new[]{false,true})
                    {
                        if(cascadeExperiment){pipeline.shadowCascadeCount=candidate?2:originalCascades;pipeline.mainLightShadowmapResolution=candidate?4096:originalShadowAtlas;pipeline.cascade2Split=candidate?.12f:originalCascadeSplit;}
                        else if(proxyExperiment)shadowProxy.SetActive(candidate);else if(visibleExperiment)visibleLod.SetActive(candidate);else vertexLayout.SetActive(candidate);
                        for(int frame=0;frame<4;frame++)yield return EndFrame;
                        Require(CaptureFramebuffer((cascadeExperiment?"Kaskaden-Nah-":layoutExperiment?"Vertexlayout-Nah-":visibleExperiment?"Geometrie-Nah-":"Schatten-Nah-")+angle.ToString("D2")+(candidate?"-LOD.png":"-Original.png")),"Close shadow review capture failed");
                    }
                }
                if((visibleExperiment||layoutExperiment) && !follow.ForceChaseView)
                {
                    live.transform.SetPositionAndRotation(car.transform.TransformPoint(follow.DriverEyeLocal),car.transform.rotation*Quaternion.Euler(3,0,0));
                    live.fieldOfView=PrototypeFollowCamera.CockpitFieldOfView;
                    foreach(bool candidate in new[]{false,true})
                    {
                        if(layoutExperiment)vertexLayout.SetActive(candidate);else visibleLod.SetActive(candidate);
                        for(int frame=0;frame<4;frame++)yield return EndFrame;
                        Require(CaptureFramebuffer((layoutExperiment?"Vertexlayout-Cockpit-":"Geometrie-Cockpit-")+(candidate?"LOD.png":"Original.png")),"Cockpit geometry capture failed");
                    }
                }
                if(cascadeExperiment){pipeline.shadowCascadeCount=originalCascades;pipeline.mainLightShadowmapResolution=originalShadowAtlas;pipeline.cascade2Split=originalCascadeSplit;}
                else if(proxyExperiment)shadowProxy.SetActive(false);else if(visibleExperiment)visibleLod.SetActive(false);else vertexLayout.SetActive(false);
            }
        }
        finally
        {
            HideVegetation=false;
            if(hudExperiment){PrototypeDrivingHUD.SetLegacyDashboardForDiagnostic(false);PrototypeDrivingHUD.ProfileDashboard=false;}
            if(aaPresentation!=null)aaPresentation.Configure(100,100,false,0,2,false);
            if(seamSky!=null)seamSky.shader=originalSkyShader;
            if(skyTexture!=null)skyTexture.mipMapBias=originalSkyBias;
            if(shadowBatch!=null){shadowBatch.SetBatching(false);Destroy(shadowBatch.gameObject);}
            if(meshCache!=null){meshCache.SetVariant(0);Destroy(meshCache.gameObject);}
            if(shadowProxy!=null){shadowProxy.SetActive(false);Destroy(shadowProxy.gameObject);}
            if(visibleLod!=null){visibleLod.SetActive(false);Destroy(visibleLod.gameObject);}
            if(vertexLayout!=null){vertexLayout.SetActive(false);Destroy(vertexLayout.gameObject);}
            SortGrassPatches=false;live.opaqueSortMode=originalSort;
            foreach(var r in buildings)if(r!=null)r.forceRenderingOff=false;
            foreach(var r in detailBuildings)if(r!=null)r.forceRenderingOff=false;
            foreach(var r in playerRenderers)if(r!=null)r.forceRenderingOff=false;
            for(int k=0;k<playerRenderers.Length;k++)if(playerRenderers[k]!=null)playerRenderers[k].shadowCastingMode=playerShadows[k];
            QualitySettings.renderPipeline=original;Destroy(pipeline);
            Time.timeScale=previousTimeScale;
        }
    }

    IEnumerator SettleTraffic()
    {
        var population=FindFirstObjectByType<NeonDistrict.LivingCity.CityWorldTraffic>();
        if(population==null || !population.AutomaticPopulation)yield break;
        double deadline=Time.realtimeSinceStartupAsDouble+25;
        while(population.Vehicles.Count<NeonDistrict.LivingCity.CityWorldTraffic.TargetCount && Time.realtimeSinceStartupAsDouble<deadline)
            yield return null;
        Debug.Log("PERFORMANCE TRAFFIC SETTLED active="+population.Vehicles.Count+" target="+NeonDistrict.LivingCity.CityWorldTraffic.TargetCount);
    }

    IEnumerator CalibrationSuite(NeonCityLighting lighting)
    {
        var presentation = NeonGameSettings.Instance.GetComponent<NeonGraphicsPresentation>();
        Require(presentation != null && lighting != null, "Display/lighting controller missing");
        var lamps = car.GetComponent<NeonVehicleLightingSystem>();
        foreach (bool night in new[] { false, true })
        {
            lighting.SetNight(night);
            lamps.ResetForVehicleSelection();
            if (night) lamps.SetControls(false, false, false, true, false);
            double deadline = Time.realtimeSinceStartupAsDouble + 30;
            do { yield return null; } while ((!lighting.SkyReflectionReady || NeonCity50.Enabled && !NeonCity50.ProbeReady) && Time.realtimeSinceStartupAsDouble < deadline);
            Require(lighting.SkyReflectionReady && (!NeonCity50.Enabled || NeonCity50.ProbeReady), "Calibration sky/city reflections incomplete");
            float originalTimeScale = Time.timeScale;
            Time.timeScale = 0;
            try
            {
            foreach (var option in new[] { ("Neutral", 100, 100, false), ("Helligkeit-75", 75, 100, false),
                ("Helligkeit-125", 125, 100, false), ("Gamma-080", 100, 80, false),
                ("Gamma-120", 100, 120, false), ("Bloom", 100, 100, true) })
            {
                presentation.Configure(option.Item2, option.Item3, option.Item4, 0, 2, false);
                if (option.Item1 == "Bloom")
                {
                    presentation.SetBloomClampForDiagnostic(65472f);
                    for (int frame = 0; frame < 4; frame++) yield return EndFrame;
                    Require(CaptureFramebuffer((night ? "Nacht-" : "Tag-") + "Bloom-Referenz.png"), "Bloom reference framebuffer empty");
                    presentation.SetBloomClampForDiagnostic(8f);
                }
                for (int frame = 0; frame < 4; frame++) yield return EndFrame;
                Require(CaptureFramebuffer((night ? "Nacht-" : "Tag-") + option.Item1 + ".png"), "Calibration framebuffer empty");
            }
            }
            finally { Time.timeScale = originalTimeScale; }
        }
        presentation.Configure(100, 100, false, 0, 2, false);
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-sunset-transition") >= 0)
        {
            lighting.SetNight(false);
            double dayDeadline=Time.realtimeSinceStartupAsDouble+30;
            do { yield return null; } while((!lighting.SkyReflectionReady || NeonCity50.Enabled && !NeonCity50.ProbeReady) && Time.realtimeSinceStartupAsDouble<dayDeadline);
            Require(lighting.SkyReflectionReady && (!NeonCity50.Enabled || NeonCity50.ProbeReady),"Dusk start requires completed daylight reflections");
            lighting.TransitionToNight(true);
            for (int step = 0; step <= 6; step++)
            {
                yield return new WaitForSecondsRealtime(.75f);
                yield return EndFrame;
                Require(CaptureFramebuffer("Sonnenuntergang-" + step.ToString("D2") + ".png"), "Dusk transition image empty");
            }
            Require(lighting.IsNight && !lighting.IsTransitioning, "Night transition did not complete");
            double nightDeadline=Time.realtimeSinceStartupAsDouble+30;
            while((!lighting.SkyReflectionReady || NeonCity50.Enabled && !NeonCity50.ProbeReady) && Time.realtimeSinceStartupAsDouble<nightDeadline)yield return null;
            Require(lighting.SkyReflectionReady && (!NeonCity50.Enabled || NeonCity50.ProbeReady),"Dusk final reflections incomplete");
            yield return EndFrame;
            Require(CaptureFramebuffer("Sonnenuntergang-Endstand.png"),"Dusk final image empty");
        }
        presentation.Configure(100, 100, false, 0, 2, false);
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        Require(pause != null, "Pause menu missing");
        typeof(NeonPauseMenu).GetMethod("Pause", Hidden).Invoke(pause, null);
        Require(NeonPauseMenu.IsPaused, "Options menu could not pause");
        typeof(NeonPauseMenu).GetField("settingsOpen", Hidden).SetValue(pause, true);
        NeonGameSettings.Instance.SynchronizeDiagnosticDisplay();
        NeonGameSettings.Instance.OpenGaragePresentation();
        for (int frame = 0; frame < 4; frame++) yield return EndFrame;
        Require(CaptureFramebuffer("Grafikmenue-Oben.png"), "Options menu capture failed");
        typeof(NeonGameSettings).GetField("scroll", Hidden).SetValue(NeonGameSettings.Instance, new Vector2(0, 550));
        for (int frame = 0; frame < 4; frame++) yield return EndFrame;
        Require(CaptureFramebuffer("Grafikmenue-Unten.png"), "Scrolled options menu capture failed");
        typeof(NeonPauseMenu).GetMethod("Resume", Hidden).Invoke(pause, null);
    }

    IEnumerator Measure(string phase, float seconds, bool move, bool sampleGrass = true, bool allowPaused = false)
    {
        times.Clear();
        timingRows.Clear();
        cpuTimings.Clear(); cpuFrameTimings.Clear(); renderTimings.Clear(); gpuTimings.Clear();presentWaitTimings.Clear();
        measuring = new Probe { site = site.name, phase = phase, repeat = repeat, start = anchor.transform.position,
            speedKmh = move ? site.speed : 0, focused = Application.isFocused, minPeers = report.convoyPeers };
        measuring.textureMipmapLimit=QualitySettings.globalTextureMipmapLimit;
        var sampledCamera=live.GetUniversalAdditionalCameraData();
        measuring.antiAliasing=sampledCamera.antialiasing.ToString();
        measuring.postProcessing=sampledCamera.renderPostProcessing;
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-sky-mip-experiment")>=0)
            measuring.skyMipBias=Resources.Load<Texture2D>("NeonNature/DaySky").mipMapBias;
        measuring.cameraInventoryFile=site.name+"-"+phase+"-cameras.json";
        var sampledPipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if(sampledPipeline!=null)
        {
            measuring.msaa=sampledPipeline.msaaSampleCount;
            measuring.shadowCascades=sampledPipeline.shadowCascadeCount;
            measuring.shadowAtlas=sampledPipeline.mainLightShadowmapResolution;
            measuring.shadowDistance=sampledPipeline.shadowDistance;
            measuring.cascade2Split=sampledPipeline.cascade2Split;
        }
        moving = false;
        // -neon-performance-allow-background: the player keeps rendering while
        // another window has focus; focus is still recorded per probe.
        bool requireForeground = !report.collisionOnly && Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-performance-allow-background") < 0 &&
            (report.apiComparison || Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-performance-foreground") >= 0);
        if (requireForeground)
        {
            double focusDeadline = Time.realtimeSinceStartupAsDouble + 120;
            while (!Application.isFocused)
            {
                Require(Time.realtimeSinceStartupAsDouble < focusDeadline, "Player did not acquire foreground before measurement");
                yield return null;
            }
        }
        // PNG/JSON/CSV processing creates temporary managed objects. Explicit
        // collection is optional and always outside measured gameplay intervals.
        if (report.cleanProbeGc) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        double settleUntil = Time.realtimeSinceStartupAsDouble + 3;
        while (Time.realtimeSinceStartupAsDouble < settleUntil) yield return null;
        bool physical = move && report.apiComparison;
        float routeLength = site.distance ?? seconds * site.speed / 3.6f;
        if (physical)
        {
            driveProgress = driveSpeedSum = 0;
            car.ResetDrivetrainForVehicleSelection();
            car.EngineRunning = true;
            car.enabled = true;
            body.isKinematic = false;
            body.linearVelocity = site.forward * (site.speed / 3.6f);
            driving = true;
        }
        motionStarted = Time.realtimeSinceStartupAsDouble; moving = move && !physical;
        NeonPerformanceCapture.Begin(site.name + "-" + phase + "-R" + repeat);
        // Prime at a completed render. Subsequent samples are true end-to-end
        // rendered-frame wall intervals and are never clamped by Unity deltaTime.
        yield return EndFrame;
        double started = Time.realtimeSinceStartupAsDouble;
        measuring.startedUtc = DateTime.UtcNow.ToString("O");
        measuring.focused = Application.isFocused;
        int readsAtStart = convoy?.FpsProbeReads ?? 0, writesAtStart = convoy?.FpsProbeWrites ?? 0;
        Vector2Int previousCell = NeonWorldStreamer.Cell(anchor.transform.position);
        trace.Begin();
        double interiorCpuSum=0;int interiorCpuSamples=0;
        if(diagnosticWalker!=null){diagnosticWalkMetres=0;diagnosticWalkBlocked=0;measuring.start=anchor.transform.position;}
        long hudTicksAtStart=PrototypeDrivingHUD.DashboardTicks,hudCallsAtStart=PrototypeDrivingHUD.DashboardCalls,hudPaintAtStart=PrototypeDrivingHUD.DashboardRepaintCalls;
        while (physical ? driveProgress < routeLength : Time.realtimeSinceStartupAsDouble - started < seconds)
        {
            yield return EndFrame;
            Require(!NeonWorldLoading.IsLoading && (allowPaused || !NeonPauseMenu.IsPaused), "Probe interrupted by loading or pause");
            if (requireForeground &&
                (!Application.isFocused || Screen.width != 1920 || Screen.height != 1080 || live.targetTexture != null ||
                 live.scaledPixelWidth != 1920 || live.scaledPixelHeight != 1080 || (GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset)?.renderScale != 1f))
                throw new InvalidOperationException($"Comparison interrupted: focused={Application.isFocused}; " +
                    $"camera={live.scaledPixelWidth}x{live.scaledPixelHeight}; screen={Screen.width}x{Screen.height}; " +
                    $"scale={(GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset)?.renderScale}");
            if (physical)
            {
                if (Time.realtimeSinceStartupAsDouble - started >= (site.distance.HasValue?routeLength/Mathf.Max(1,site.speed/3.6f)*2+10:seconds*2))
                    throw new InvalidOperationException($"Comparison driver timed out at {site.name}: {body.position:F1}, progress={driveProgress:F1}m, lane error={measuring.maxLaneError:F1}m; inspect queued traffic and nearby colliders");
                if (measuring.maxLaneError >= 5)
                    throw new InvalidOperationException(
                        $"Comparison driver left the route at {site.name}: {body.position:F1}, progress={driveProgress:F1}m, lane error={measuring.maxLaneError:F1}m");
                int grounded = 0,roadWheels=0;
                foreach (var wheel in car.wheels)
                    if (wheel?.collider != null && wheel.collider.isGrounded)
                    {
                        grounded++;
                        if(wheel.collider.GetGroundHit(out WheelHit contact)&&contact.collider!=null)
                        {
                            var surface=contact.collider.GetComponent<NeonExpansionSurface>();
                            if(surface!=null?surface.PublicRoad||IsPublicApronContact(contact,surface):NeonRoadFastTravel.IsRoadSurface(contact.collider))roadWheels++;
                        }
                    }
                if (grounded >= 3) measuring.wheelContactFrames++;
                if (grounded >= 4) measuring.allWheelContactFrames++;
                if(roadWheels>=3)measuring.roadWheelContactFrames++;
                if(roadWheels>=4)measuring.allRoadWheelContactFrames++;
                driveSpeedSum += car.SpeedKmh;
            }
            int expected = 0, missing = 0;
            if (sampleGrass) grass.Coverage(live, out expected, out missing);
            float ms = (float)trace.Capture(streamer, grass, anchor.transform.position, expected, missing); times.Add(ms);
            measuring.roofShadowModelsPeak=Math.Max(measuring.roofShadowModelsPeak,NeonRoofShadowGuard.LastHiddenModels);
            measuring.roofShadowRenderersPeak=Math.Max(measuring.roofShadowRenderersPeak,NeonRoofShadowGuard.LastHiddenRenderers);
            measuring.roofShadowCpuPeakMs=Math.Max(measuring.roofShadowCpuPeakMs,NeonRoofShadowGuard.LastCpuMs);
            if(NeonInteriorVehicleVisibility.LastFrame==Time.frameCount)
            {interiorCpuSum+=NeonInteriorVehicleVisibility.LastCpuMs;interiorCpuSamples++;measuring.occludedModelsPeak=Math.Max(measuring.occludedModelsPeak,NeonInteriorVehicleVisibility.LastHiddenModels);}
            if (collectTimings) CollectTiming();
            if(NeonRingRuntime.Instance!=null && NeonRingRuntime.Instance.EnvironmentLoading)measuring.ringEnvironmentLoadingFrames++;
            if (ms > 33.3334f) measuring.framesOver33Ms++; if (ms > 50) measuring.framesOver50Ms++; if (ms > 100) measuring.framesOver100Ms++;
            measuring.peakGrassCpuMs = Mathf.Max(measuring.peakGrassCpuMs, (float)grass.MainThreadMs);
            if (missing > 0) measuring.missingGrassFrames++;
            measuring.focused &= Application.isFocused;
            Vector2Int cell = NeonWorldStreamer.Cell(anchor.transform.position);
            if (cell != previousCell) { measuring.chunkCrossings++; previousCell = cell; }
            if (NeonDistrict.LivingCity.CityVehiclePresentation.LastBuildFrame == Time.frameCount)
            {
                double cost = NeonDistrict.LivingCity.CityVehiclePresentation.LastBuildMs;
                measuring.peakNpcBuildMs = Math.Max(measuring.peakNpcBuildMs, cost);
                if (cost > 10) measuring.slowNpcBuildFrames++;
            }
            if (convoy != null)
            {
                measuring.minPeers = Math.Min(measuring.minPeers, convoy.RemoteCount);
                convoy.CountFpsProbeVisuals(out int visible, out int detailed);
                if (visible == report.convoyPeers) measuring.allPeersPresentedFrames++;
                measuring.maxDetailedPeers = Math.Max(measuring.maxDetailedPeers, detailed);
            }
        }
        NeonPerformanceCapture.End();
        moving = false; measuring.seconds = (float)(Time.realtimeSinceStartupAsDouble - started);
        measuring.hudCpuMs=(PrototypeDrivingHUD.DashboardTicks-hudTicksAtStart)*1000.0/System.Diagnostics.Stopwatch.Frequency;
        measuring.hudCalls=PrototypeDrivingHUD.DashboardCalls-hudCallsAtStart;
        measuring.hudRepaintCalls=PrototypeDrivingHUD.DashboardRepaintCalls-hudPaintAtStart;
        measuring.finishedUtc = DateTime.UtcNow.ToString("O");
        measuring.occlusionCpuMeanMs=interiorCpuSamples>0?interiorCpuSum/interiorCpuSamples:0;
        if(diagnosticWalker!=null){measuring.routeMetres=diagnosticWalkMetres;measuring.meanSpeedKmh=diagnosticWalkMetres/measuring.seconds*3.6f;measuring.walkingBlockedFrames=diagnosticWalkBlocked;}
        if (physical)
        {
            driving = false;
            car.ClearDriverInput();
            car.enabled = false;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            measuring.routeMetres = driveProgress;
            measuring.meanSpeedKmh = driveSpeedSum / times.Count;
            Require(measuring.wheelContactFrames >= times.Count * .85f, "Insufficient road contact at " + site.name);
            if(site.name=="Wendeplatz-Motorsport")Require(measuring.allWheelContactFrames>=times.Count*.95f,"Turning head needs reliable four-wheel contact");
            if(site.name=="Wendeplatz-Motorsport"||site.name.StartsWith("expansion-",StringComparison.Ordinal))
                Require(measuring.allRoadWheelContactFrames>=times.Count*.95f,"Road fixture left public asphalt at "+site.name);
        }
        measuring.cpuSamples = cpuTimings.Count; measuring.cpuFrameSamples = cpuFrameTimings.Count;
        // Snapshot only outside the timed interval. Enabled offscreen cameras
        // are candidates for follow-up, not proof that each rendered this frame.
        var cameras=new List<CameraSnapshot>();
        foreach(var camera in Camera.allCameras)cameras.Add(new CameraSnapshot {name=camera.name,
            type=camera.cameraType.ToString(),width=camera.pixelWidth,height=camera.pixelHeight,
            enabled=camera.enabled,target=camera.targetTexture!=null?camera.targetTexture.name:"screen",
            cullingMask=camera.cullingMask});
        File.WriteAllText(Path.Combine(output,measuring.cameraInventoryFile),JsonUtility.ToJson(new CameraSnapshots {cameras=cameras},true));
        // Endpoint samples, outside the timed interval. Graphics-driver bytes
        // are Unity's allocation estimate, not a claim of dedicated VRAM use.
        using(var process=System.Diagnostics.Process.GetCurrentProcess())
        {process.Refresh();measuring.processWorkingSetBytes=process.WorkingSet64;measuring.processPrivateBytes=process.PrivateMemorySize64;}
        measuring.graphicsDriverAllocatedBytes=UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver();
        var traffic=FindFirstObjectByType<NeonDistrict.LivingCity.CityWorldTraffic>();
        if(traffic!=null){measuring.trafficLive=traffic.Vehicles.Count;measuring.trafficCached=traffic.CachedVehicleCount;measuring.trafficReused=traffic.ReusedVehicleCount;}
        measuring.renderSamples = renderTimings.Count; measuring.gpuSamples = gpuTimings.Count;
        measuring.cpuMedianMs = Median(cpuTimings); measuring.renderMedianMs = Median(renderTimings); measuring.gpuMedianMs = Median(gpuTimings);
        measuring.cpuFrameMedianMs = Median(cpuFrameTimings);
        measuring.presentWaitMedianMs=Median(presentWaitTimings);
        measuring.finish = anchor.transform.position; measuring.distance = Vector3.Distance(measuring.start, measuring.finish);
        measuring.samples = times.Count; Require(times.Count >= 30, "Insufficient complete frames at " + site.name);
        if (convoy != null)
        {
            measuring.roomReads = convoy.FpsProbeReads - readsAtStart;
            measuring.poseWrites = convoy.FpsProbeWrites - writesAtStart;
            Require(measuring.minPeers == report.convoyPeers && measuring.allPeersPresentedFrames >= times.Count * .95 &&
                measuring.roomReads > 0 && measuring.poseWrites > 0, "Convoy coverage failed at " + site.name);
        }
        float sum = 0; foreach (float value in times) sum += value;
        times.Sort(); measuring.meanMs = sum / times.Count; measuring.medianMs = times[times.Count / 2];
        measuring.p95Ms = times[Mathf.CeilToInt(times.Count * .95f) - 1]; measuring.p99Ms = times[Mathf.CeilToInt(times.Count * .99f) - 1]; measuring.maximumMs = times[times.Count - 1];
        int slowCount = Mathf.CeilToInt(times.Count * .01f);
        float slowSum = 0;
        for (int i = times.Count - slowCount; i < times.Count; i++) slowSum += times[i];
        measuring.averageFps = 1000f / measuring.meanMs;
        measuring.onePercentLowFps = 1000f * slowCount / slowSum;
        // Compare the same image pose even when the last measured frame landed
        // a fraction of a frame earlier or later on a slower build.
        if (move)
        {
            float distance = site.distance ?? seconds * site.speed / 3.6f;
            if (site.route == null) SetPose(site.start + site.forward * distance);
            else SetRoutePose(distance);
        }
        measuring.loadedChunks = streamer.LoadedCount; measuring.cameraPosition = live.transform.position; measuring.cameraEuler = live.transform.eulerAngles;
        var currentLighting = FindFirstObjectByType<NeonCityLighting>();
        measuring.skyReflectionReady = currentLighting != null && currentLighting.SkyReflectionReady;
        measuring.cityReflectionReady = NeonCity50.ProbeReady;
        measuring.pedestrianCreates = NeonDistrict.LivingCity.CityPedestrian.CreateCount;
        measuring.pedestrianLastCreateFrame = NeonDistrict.LivingCity.CityPedestrian.LastCreateFrame;
        measuring.pedestrianLastCreateMs = NeonDistrict.LivingCity.CityPedestrian.LastCreateMs;
        measuring.pedestrianLastLoadMs = NeonDistrict.LivingCity.CityPedestrian.LastResourceLoadMs;
        measuring.pedestrianLastInstantiateMs = NeonDistrict.LivingCity.CityPedestrian.LastInstantiateMs;
        measuring.pedestrianResourcesReady = NeonDistrict.LivingCity.CityPedestrian.VisualResourcesReady;
        string name = site.name + "-" + phase + (report.repeats > 1 ? "-Runde-" + repeat.ToString("D2", CultureInfo.InvariantCulture) : "");
        measuring.trace = trace.End(name);
        measuring.frameTimingFile=WriteFrameTimings(name);
        if (report.screenshotsEnabled)
        {
            yield return EndFrame;
            measuring.file = name + ".png";
            measuring.framebufferValid = CaptureFramebuffer(measuring.file);
            Require(measuring.framebufferValid, "Empty framebuffer at " + site.name);
        }
        report.probes.Add(measuring); measuring = null;
        if (report.apiComparison) Save();
        // Screenshot encoding and disk writes remain outside the next sample.
        for (int frame = 0; frame < 3; frame++) yield return null;
    }

    bool CaptureFramebuffer(string file)
    {
        Texture2D pixels = ScreenCapture.CaptureScreenshotAsTexture();
        Require(pixels != null, "Screenshot unavailable");
        try
        {
            Require(pixels.width == report.width && pixels.height == report.height, "Framebuffer resolution changed");
            var colours = pixels.GetPixels32();
            int minimum = 255, maximum = 0;
            for (int i = 0; i < colours.Length; i += 127)
            {
                int value = Mathf.Max(colours[i].r, colours[i].g, colours[i].b);
                minimum = Mathf.Min(minimum, value);
                maximum = Mathf.Max(maximum, value);
            }
            if (maximum - minimum <= 24) return false;
            File.WriteAllBytes(Path.Combine(output, file), pixels.EncodeToPNG());
            return true;
        }
        finally { Destroy(pixels); }
    }

    void Update()
    {
        if (finished || !moving || site == null || anchor == null) return;
        float distance = (float)(Time.realtimeSinceStartupAsDouble - motionStarted) * site.speed / 3.6f;
        if (site.route == null) SetPose(site.start + site.forward * distance);
        else SetRoutePose(distance);
    }

    void LateUpdate()
    {
        UpdateDiagnosticWalk();
        ApplyRoofReviewPose();
        if (!driving) return;
        Vector3 position = body.position;
        driveProgress = site.progress!=null?site.progress(position):Vector3.Dot(position - site.start, site.forward);
        Vector3 lanePoint = site.route(driveProgress);
        float laneError = Vector2.Distance(new Vector2(position.x, position.z), new Vector2(lanePoint.x, lanePoint.z));
        measuring.maxLaneError = Mathf.Max(measuring.maxLaneError, laneError);
        float speed = car.SpeedKmh;
        float lookAhead = Mathf.Clamp(speed * .24f, 9, 34);
        Vector3 target = site.route(driveProgress + lookAhead) - position;
        target.y = 0;
        float headingError = Vector3.SignedAngle(body.transform.forward, target, Vector3.up) * Mathf.Deg2Rad;
        float wheelAngle = Mathf.Atan2(2 * car.Wheelbase * Mathf.Sin(headingError), target.magnitude) * Mathf.Rad2Deg;
        throttle.SetValue(car, speed < site.speed - 1 ? 1f : 0f);
        steering.SetValue(car, car.SteeringInputForAngle(wheelAngle));
        braking.SetValue(car, speed > site.speed + 3);
        anchor.transform.position = position;
        if(site.progress!=null)
        {
            Vector3 facing=body.transform.forward;facing.y=0;facing.Normalize();
            site.eyeOffset=Vector3.up*2.2f-facing*6;site.lookOffset=Vector3.up*.5f+facing*9;
        }
        live.transform.SetPositionAndRotation(car.transform.position + site.eyeOffset,
            Quaternion.LookRotation(site.lookOffset - site.eyeOffset));
    }
    void SetRoutePose(float distance)
    {
        Vector3 position = site.route(distance);
        site.forward = (site.route(distance + 2) - position).normalized;
        site.eyeOffset = Vector3.up * 2.2f - site.forward * 6;
        site.lookOffset = Vector3.up * .5f + site.forward * 9;
        SetPose(position);
    }
    static bool BelongsToCityBlock(Transform item)
    {
        for (var parent = item.parent; parent != null; parent = parent.parent)
            if (parent.name.StartsWith("City blocks ", StringComparison.Ordinal)) return true;
        return false;
    }

    void CollectTiming()
    {
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, frameTiming) == 0) return;
        FrameTiming timing = frameTiming[0];
        if (timing.frameStartTimestamp == 0 || timing.frameStartTimestamp == lastTimingStamp) return;
        lastTimingStamp = timing.frameStartTimestamp;
        RecordFrameTiming(timing);
        if (timing.cpuMainThreadFrameTime > 0) cpuTimings.Add(timing.cpuMainThreadFrameTime);
        if(timing.cpuMainThreadPresentWaitTime>=0)presentWaitTimings.Add(timing.cpuMainThreadPresentWaitTime);
        if (timing.cpuFrameTime > 0) cpuFrameTimings.Add(timing.cpuFrameTime);
        if (timing.cpuRenderThreadFrameTime > 0) renderTimings.Add(timing.cpuRenderThreadFrameTime);
        if (timing.gpuFrameTime > 0) gpuTimings.Add(timing.gpuFrameTime);
    }

    static double Median(List<double> values)
    {
        if (values.Count == 0) return -1;
        values.Sort();
        return values[values.Count / 2];
    }

    void SetPose(Vector3 position)
    {
        anchor.transform.position = position;
        body.position = position; body.rotation = Quaternion.LookRotation(site.forward);
        car.transform.SetPositionAndRotation(position, body.rotation);
        live.transform.SetPositionAndRotation(position + site.eyeOffset, Quaternion.LookRotation(site.lookOffset - site.eyeOffset));
    }

    IEnumerator SurveyWorld(VillaGarageTransition villa, GarageFirstPerson walker, NeonCityLighting lighting, Site city)
    {
        Require(villa != null && walker != null && lighting != null, "World survey components missing.");
        yield return SurveyRoute("Autobahn", 220, d => NeonPhase5A3Highway.LanePoint(-3300 + d, -1, 1) + Vector3.up * .82f);
        var mountain = new NeonDistrict.LivingCity.CityWorldTraffic.Lane("mountain probe", NeonPhase5A3MountainRoad.GetLane(true), false);
        yield return SurveyRoute("Bergpass", 85, d => mountain.Sample(720 + d) + Vector3.up * .82f);

        SetPose(NeonRingCircuit.Point(1200) + Vector3.up * .82f);
        double deadline = Time.realtimeSinceStartupAsDouble + 120;
        while (!NeonRingRuntime.EnsureAvailable() || !NeonRingRuntime.Instance.EnvironmentReady)
        { if (SkipUnloadable && Time.realtimeSinceStartupAsDouble >= deadline) break; Require(Time.realtimeSinceStartupAsDouble < deadline, "Neon Ring construction timed out."); yield return null; }
        if (NeonRingRuntime.Instance != null && NeonRingRuntime.Instance.EnvironmentReady) yield return SurveyRoute("Neon-Ring", 165, d => NeonRingCircuit.Point(1200 + d) + Vector3.up * .82f);

        SetPose(NeonSuzukaCircuit.Point(800) + Vector3.up * .82f);
        deadline = Time.realtimeSinceStartupAsDouble + 120;
        while (!NeonSuzukaRuntime.EnsureAvailable() || !NeonSuzukaRuntime.Instance.Ready || !NeonSuzukaRuntime.Instance.TreesReady)
        { if (SkipUnloadable && Time.realtimeSinceStartupAsDouble >= deadline) break; Require(Time.realtimeSinceStartupAsDouble < deadline, "Suzuka construction timed out."); yield return null; }
        if (NeonSuzukaRuntime.Instance != null && NeonSuzukaRuntime.Instance.Ready && NeonSuzukaRuntime.Instance.TreesReady) yield return SurveyRoute("Suzuka", 165, d => NeonSuzukaCircuit.Point(800 + d) + Vector3.up * .82f, NeonSuzukaRuntime.Instance.Grass);
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-performance-forest-revisit") >= 0 &&
            NeonRingRuntime.Instance != null && NeonRingRuntime.Instance.EnvironmentReady)
        {
            // Warm revisit: the Ring chunks were streamed out while at Suzuka.
            Debug.Log("PERFORMANCE FOREST REVISIT: second Neon Ring pass after Suzuka");
            yield return SurveyRoute("Neon-Ring-Wiederholung", 165, d => NeonRingCircuit.Point(1200 + d) + Vector3.up * .82f);
        }

        yield return SurveyRidge(city, false);

        site = city;
        site.name = "Innenstadt-Nacht-Regen";
        SetPose(site.start);
        lighting.SetNight(true);
        NeonWeatherSettings.SetRainPercent(85);
        NeonWeatherSettings.SetRain(true);
        yield return NeonWorldLoading.Prepare(site.start);
        if (SkipUnloadable && !NeonWorldLoading.Succeeded) SkipRoute(site.name, NeonWorldLoading.Error);
        else
        {
        Require(NeonWorldLoading.Succeeded, "Night and rain preload failed.");
        follow.enabled = false; SetPose(site.start);
        yield return Measure("Bewegung", report.motionSeconds, true);
        }
        NeonWeatherSettings.SetRain(false);
        lighting.SetNight(false);

        villa.enabled = true;
        Require(villa.EnterVillaForHouseStart(), "Sa Cala could not be entered.");
        yield return NeonWorldLoading.PrepareCurrentArea();
        Require(NeonWorldLoading.Succeeded && walker.IsOnFoot, "Sa Cala room preload failed.");
        yield return SurveyInterior("Sa-Cala-Wohnbereich", walker);
        typeof(GarageFirstPerson).GetMethod("EnterCar", Hidden).Invoke(walker, null);
        Require(villa.LeaveVilla(), "Sa Cala could not be left.");
        double ready = Time.timeAsDouble + .4;
        while (Time.timeAsDouble < ready) yield return null;
        Require(villa.EnterMeditation(), "Stadtblick garage could not be entered.");
        yield return NeonWorldLoading.PrepareCurrentArea();
        Require(NeonWorldLoading.Succeeded && walker.IsOnFoot, "Stadtblick garage preload failed.");
        yield return SurveyInterior("Stadtblick-Garage", walker);

        var menu = FindFirstObjectByType<NeonPauseMenu>();
        Require(menu != null, "Main menu missing.");
        menu.ShowMainMenu(null);
        site = new Site { name = "Hauptmenue" };
        yield return Measure("Stand", 6, false, false, true);
    }

    IEnumerator SurveyRidge(Site city, bool compare)
    {
        var ridgeSession = car.GetComponent<NeonRidgeSession>();
        site = city;
        SetPose(city.start);
        yield return NeonWorldLoading.Prepare(city.start);
        Require(NeonWorldLoading.Succeeded, "Ridge exterior return area could not be prepared.");
        Require(ridgeSession != null && (bool)typeof(NeonRidgeSession).GetMethod("EnsureTrack", Hidden).Invoke(ridgeSession, null),
            "Ridge construction failed.");
        var ridge = FindFirstObjectByType<NeonRidgeCircuit>();
        Require(ridge != null, "Ridge circuit missing.");
        var lane = new NeonDistrict.LivingCity.CityWorldTraffic.Lane("ridge probe", RidgeSection(ridge), false);
        Vector3 Route(float distance) => lane.Sample(distance) + Vector3.up * .82f;
        var exteriorAnchor = new GameObject("Performance survey Ridge return anchor");
        exteriorAnchor.transform.position = city.start;
        streamer.player = exteriorAnchor.transform;
        var meadow = ridge.GetComponentInChildren<NeonInstancedGrass>(true);
        Require(meadow != null, "Ridge meadow missing.");
        if (compare)
        {
            NeonNaturePresentation.UseReferenceRidgeLodsForProbe = true;
            try { yield return SurveyRoute("Neon-Ridge-Referenz", 130, Route, meadow); }
            finally { NeonNaturePresentation.UseReferenceRidgeLodsForProbe = false; }
        }
        yield return SurveyRoute("Neon-Ridge", 130, Route, meadow);
        streamer.player = anchor.transform;
        Destroy(exteriorAnchor);
    }

    static Vector3[] RidgeSection(NeonRidgeCircuit ridge)
    {
        var points = new Vector3[200];
        for (int i = 0; i < points.Length; i++) points[i] = ridge.Point(240 + i);
        return points;
    }

    IEnumerator SurveyRoute(string name, float speed, Func<float, Vector3> route, NeonInstancedGrass localGrass = null)
    {
        var exterior = grass;
        site = new Site { name = name, speed = speed, route = route, start = route(0) };
        SetRoutePose(0);
        if (localGrass == null) yield return NeonWorldLoading.Prepare(site.start);
        else { grass = localGrass; yield return NeonWorldLoading.PrepareLocal(localGrass, site.start); }
        if (SkipUnloadable && !NeonWorldLoading.Succeeded) { SkipRoute(name, NeonWorldLoading.Error); grass = exterior; yield break; }
        Require(NeonWorldLoading.Succeeded, name + " preload failed: " + NeonWorldLoading.Error);
        follow.enabled = false; SetRoutePose(0);
        yield return Measure("Bewegung", report.motionSeconds, true);
        grass = exterior;
    }

    IEnumerator SurveyInterior(string name, GarageFirstPerson walker)
    {
        site = new Site { name = name, start = walker.PlayerTransform.position };
        anchor.transform.position = site.start;
        yield return Measure("Stand", 15, false, false);
    }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    // -neon-performance-skip-unloadable: a route whose area cannot be streamed in
    // the current world layout is recorded as skipped instead of aborting the survey.
    static bool SkipUnloadable => Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-performance-skip-unloadable") >= 0;
    void SkipRoute(string name, string error)
    {
        Debug.LogWarning("PERFORMANCE ROUTE SKIPPED " + name + ": " + error);
        report.method += " Route skipped (area not loadable in the current world): " + name + ".";
    }
    static float ReadRange(string[] args, string flag, float fallback, float minimum, float maximum)
    {
        int index = Array.IndexOf(args, flag); if (index < 0) return fallback;
        Require(index + 1 < args.Length && float.TryParse(args[index + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out _), "Invalid value for " + flag);
        float value = float.Parse(args[index + 1], CultureInfo.InvariantCulture);
        Require(!float.IsNaN(value) && !float.IsInfinity(value) && value >= minimum && value <= maximum, "Out-of-range value for " + flag);
        return value;
    }
    void Save() => File.WriteAllText(Path.Combine(output, "Performance-QA.json"), JsonUtility.ToJson(report, true));
    bool IsPublicApronContact(WheelHit hit,NeonExpansionSurface surface)
    {
        // An accessible apron overlaps two metres of public asphalt. Count
        // only its physically supporting portion INSIDE the current road,
        // never a private forecourt or a raised surface above/below the road.
        if(!report.collisionOnly||!surface.AccessibleDriveway||site?.expansionRoad==null)return false;
        var road=site.expansionRoad;Vector3 p=hit.point;float half=road.width*.5f;
        for(int i=1;i<road.points.Length;i++)
        {
            var a=road.points[i-1];var d=road.points[i]-a;
            float t=Mathf.Clamp01(((p.x-a.x)*d.x+(p.z-a.z)*d.z)/Mathf.Max(.00001f,d.x*d.x+d.z*d.z));
            float x=p.x-a.x-d.x*t,z=p.z-a.z-d.z*t;
            if(x*x+z*z<=half*half&&Mathf.Abs(p.y-a.y-d.y*t)<=.05f)
            {measuring.publicApronWheelContacts++;return true;}
        }
        return false;
    }
    void Finish(bool success, string reason)
    {
        if (finished) return; finished = true; moving = false; report.passed = success; report.reason = reason;
        driving=false;
        if(!success && measuring!=null)
        {
            measuring.samples=times.Count;
            File.WriteAllText(Path.Combine(output,"Interrupted-Probe.json"),JsonUtility.ToJson(measuring,true));
            trace?.End("Interrupted-"+measuring.site+"-"+measuring.phase);
        }
        if(!success && body!=null)
        {
            var nearby=Physics.OverlapBox(body.position+body.transform.forward*2.8f,new Vector3(1.2f,1f,2f),body.rotation,~0,QueryTriggerInteraction.Ignore);
            var evidence=new System.Text.StringBuilder("position="+body.position+" velocity="+body.linearVelocity+"\n");
            foreach(var hit in nearby)if(!hit.transform.IsChildOf(car.transform))
                evidence.AppendLine(hit.name+" | parent="+hit.transform.parent?.name+" | body="+hit.attachedRigidbody?.name+" | bounds="+hit.bounds);
            File.WriteAllText(Path.Combine(output,"Failure-nearby-colliders.txt"),evidence.ToString());
            car.ClearDriverInput();car.enabled=false;
            if(!body.isKinematic)body.linearVelocity=body.angularVelocity=Vector3.zero;
            body.isKinematic=true;
        }
        if (success && Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-performance-textures") >= 0)
        {
            var inventory = new TextureInventory();
            foreach (var texture in Resources.FindObjectsOfTypeAll<Texture>())
            {
                long bytes = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(texture);
                inventory.totalRuntimeBytes += bytes;
                inventory.textures.Add(new TextureEntry { name = texture.name, format = texture.graphicsFormat.ToString(),
                    type = texture.GetType().Name, width = texture.width, height = texture.height, runtimeBytes = bytes });
            }
            inventory.textures.Sort((left, right) => right.runtimeBytes.CompareTo(left.runtimeBytes));
            File.WriteAllText(Path.Combine(output, "Texturen.json"), JsonUtility.ToJson(inventory, true));
        }
        trace?.WriteAll(output);
        NeonDistrict.LivingCity.CityVehiclePresentation.WriteConstructionProfile(output);
        trace?.Dispose();
        Save(); Debug.Log("PERFORMANCE QA " + (success ? "COMPLETE " : "FAILED ") + reason);
        if(success)Application.Quit(0);else StartCoroutine(CaptureFailureAndExit());
    }
    IEnumerator CaptureFailureAndExit()
    {
        yield return EndFrame;
        try{CaptureFramebuffer("Failure.png");}catch(Exception error){Debug.LogWarning("Failure capture unavailable: "+error.Message);}
        Application.Quit(2);
    }
    void OnDestroy() { trace?.Dispose(); }
    static bool VillaWalkOnly => Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-villa-walk-only")>=0;
    static string RequestedVilla()
    {
        string[] args=Environment.GetCommandLineArgs();
        int index=Array.IndexOf(args,"-neon-villa-location");
        if(index<0)return "Sa-Cala";
        Require(index+1<args.Length,"Missing villa location");
        switch(args[index+1])
        {
            case "SaCala": case "Sa-Cala": return "Sa-Cala";
            case "Meditation": case "Fontanelles": return args[index+1];
            default: throw new ArgumentException("Unknown villa location: "+args[index+1]);
        }
    }
    readonly bool adaptiveUltraRun = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-ultra-60") >= 0;
}
