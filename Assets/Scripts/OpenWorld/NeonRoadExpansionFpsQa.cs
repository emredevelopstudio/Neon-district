using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NeonDistrict.LivingCity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Stationary rendered A/B benchmark on existing roads. Never a driving test.
// Same executable: add -neon-masterplan-roads-off for the retained-road baseline.
[DefaultExecutionOrder(15000)]
public sealed class NeonRoadExpansionFpsQa : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] sealed class Probe
    {
        public string site, screenshot;
        public Vector3 carPosition, cameraPosition, cameraEuler;
        public bool focused, neighborhoodReady;
        public int frames, loadedChunks, chunkRevision, trafficLive;
        public double preloadSeconds, lastBuildMs, meanMs, p99Ms, maxMs, averageFps, onePercentLowFps, sampledSeconds;
        public List<float> frameMs = new List<float>();
        public int actualCameraRenders;
        public NeonRoadExpansionRenderProof.CameraState actualCamera;
        public NeonRoadExpansionRenderProof.FrameState beforeFrame, afterFrame;
    }
    [Serializable] sealed class Report
    {
        public bool passed, saveProtected, muted, masterPlanRoads, legacyGraphicsProfile;
        public string reason, phase, buildGuid, unity, gpu, api, quality, masterPlanSummary;
        public string scope = "Four identical fixed legacy-road positions; actual gameplay camera, stationary kinematic F82; flora, traffic and day/night remain at normal diagnostic defaults. No physical drive or FPS guarantee. Loading, three-second settling, screenshots and file writes excluded from six-second rendered frame intervals. A/B includes new roads, their scenery and resulting shared traffic-network/population changes; the only command-line difference is the master-plan roads flag.";
        public int width, height, qualityLevel, vSync, targetFrameRate, allRoads, masterRoadPieces, trafficDensity;
        public float seconds, renderScale, grassDetail, treeDetail, builtMasterRoadMetres;
        public List<Probe> probes = new List<Probe>();
        public NeonRoadExpansionRenderProof.CameraState initialCamera;
    }
    static readonly Vector3[] Positions = { new Vector3(3.5f, .9f, 640f), new Vector3(-1003.5f, .9f, 1280f), new Vector3(2003.5f, .9f, -1670f), new Vector3(3003.5f, .9f, 2450f) };
    static readonly string[] Names = { "Innenstadt-Legacy", "Wohngebiet-Legacy", "Industrie-Legacy", "Bergregion-Legacy" };
    readonly Report report = new Report(); readonly WaitForEndOfFrame endFrame = new WaitForEndOfFrame();
    PrototypeCarController car; Rigidbody body; NeonWorldStreamer streamer; Camera view;
    string output; double began; bool done, measuring, pinCamera; float nextWrite; int actualRenders;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-road-expansion-fps") < 0) return;
        new GameObject("Opt-in road expansion fixed-view FPS benchmark").AddComponent<NeonRoadExpansionFpsQa>();
    }
    IEnumerator Start()
    {
        began = Time.realtimeSinceStartupAsDouble; Application.runInBackground = true;
        IEnumerator work = Run();
        while (!done)
        {
            bool more = false; object next = null; Exception error = null;
            try { more = work.MoveNext(); if (more) next = work.Current; } catch (Exception e) { error = e; }
            if (error != null) { Finish(false, error.ToString()); yield break; }
            if (!more) yield break; yield return next;
        }
    }
    IEnumerator Run()
    {
        string[] args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-neon-road-expansion-fps");
        Require(index + 1 < args.Length && Path.IsPathRooted(args[index + 1]), "Absolute benchmark output directory required");
        output = args[index + 1]; Directory.CreateDirectory(output); report.phase = "startup";
        report.saveProtected = NeonSaveSystem.IsDiagnosticRun; report.muted = NeonAudioOutput.TestMuted;
        Require(report.saveProtected && report.muted && Array.IndexOf(args, "-neon-skip-menu") >= 0, "Use -neon-skip-menu -neon-mute-audio with protected diagnostics");
        Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "Rendered Windows graphics device required");
        for (int i = 0; i < 30; i++) yield return null;
        double startupDeadline = Time.realtimeSinceStartupAsDouble + 300;
        while (NeonWorldLoading.IsLoading || (car = FindAnyObjectByType<PrototypeCarController>()) == null || !car.enabled || Time.timeScale <= 0)
        { Require(Time.realtimeSinceStartupAsDouble < startupDeadline, "Startup loading timeout: " + NeonWorldLoading.Stage); yield return null; }
        streamer = FindAnyObjectByType<NeonWorldStreamer>(); body = car.GetComponent<Rigidbody>();
        Require(streamer != null && body != null && NeonGameSettings.Instance != null, "Production benchmark dependencies missing");
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar", Private).Invoke(walker, null);
        var villa = car.GetComponent<VillaGarageTransition>(); if (villa != null && villa.InVilla) Require(villa.LeaveVilla(), "Villa departure failed");
        var selector = car.GetComponent<VillaVehicleSelection>();
        Require(selector != null && (bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private).Invoke(selector, new object[] { "bmw_m4_f82", false }), "F82 unavailable");
        car.ClearDriverInput(); car.enabled = false; body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.isKinematic = true; streamer.player = car.transform;
        Screen.SetResolution(1600, 900, FullScreenMode.Windowed); NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(2);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        for (int i = 0; i < 3; i++) yield return null;
        var follow = FindFirstObjectByType<PrototypeFollowCamera>(); view = follow != null ? follow.GetComponent<Camera>() : null;
        Require(view != null, "Actual gameplay follow camera missing"); report.initialCamera = NeonRoadExpansionRenderProof.Snapshot(view);
        follow.enabled = false; NeonWorldLoading.DismissCover(); NeonWorldLoading.ClearGarageLaunchCover(); NeonLaunchCover.Hide();
        NeonRoadExpansionRenderProof.EnsureWorldCamera(view); RenderPipelineManager.endCameraRendering += OnRendered;
        view.fieldOfView = 62f; pinCamera = true;
        report.width = Screen.width; report.height = Screen.height; report.qualityLevel = QualitySettings.GetQualityLevel();
        report.quality = QualitySettings.names[report.qualityLevel]; report.vSync = QualitySettings.vSyncCount; report.targetFrameRate = Application.targetFrameRate;
        report.gpu = SystemInfo.graphicsDeviceName; report.api = SystemInfo.graphicsDeviceType.ToString(); report.buildGuid = Application.buildGUID; report.unity = Application.unityVersion;
        report.legacyGraphicsProfile = NeonGraphicsQuality.LegacyProfile; report.masterPlanRoads = NeonWorldExpansionPlan.MasterPlanRoadsEnabled;
        report.allRoads = NeonWorldExpansionPlan.Roads.Count; report.masterRoadPieces = NeonWorldExpansionPlan.MasterPlanRoadCount;
        report.masterPlanSummary = NeonWorldExpansionPlan.MasterPlanSummary; report.builtMasterRoadMetres = NeonWorldExpansionPlan.MasterPlanMetres;
        report.grassDetail = NeonInstancedGrass.DetailScale; report.treeDetail = NeonNaturePresentation.DetailScale; report.trafficDensity = NeonGameSettings.TrafficDensity;
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset; report.renderScale = pipeline != null ? pipeline.renderScale : 1f;
        Require(report.width == 1600 && report.height == 900 && report.qualityLevel == 2, "Resolution or preset did not apply"); Write();
        for (int site = 0; site < Positions.Length; site++)
        {
            var probe = new Probe { site = Names[site], carPosition = Positions[site] }; report.probes.Add(probe);
            report.phase = "preloading " + probe.site; double preload = Time.realtimeSinceStartupAsDouble, idleSince = -1;
            body.position = Positions[site]; body.rotation = Quaternion.identity; Physics.SyncTransforms(); Pin(); streamer.CoveredBurst = true;
            while (true)
            {
                Require(Time.realtimeSinceStartupAsDouble - preload < 150, "Probe preload timeout: " + probe.site);
                if (streamer.NeighborhoodReadyAt(Positions[site], 1) && !streamer.HasPendingBuild)
                { if (idleSince < 0) idleSince = Time.realtimeSinceStartupAsDouble; if (Time.realtimeSinceStartupAsDouble - idleSince >= 2) break; }
                else idleSince = -1;
                yield return null;
            }
            streamer.CoveredBurst = false; probe.preloadSeconds = Time.realtimeSinceStartupAsDouble - preload;
            probe.neighborhoodReady = streamer.NeighborhoodReadyAt(Positions[site], 1); probe.loadedChunks = streamer.LoadedCount; probe.chunkRevision = streamer.ChunkRevision; probe.lastBuildMs = streamer.LastBuildMs;
            report.phase = "settling " + probe.site; Write(); double settling = Time.realtimeSinceStartupAsDouble + 3;
            while (Time.realtimeSinceStartupAsDouble < settling) yield return null;
            yield return endFrame; probe.beforeFrame = NeonRoadExpansionRenderProof.Capture(Path.Combine(output, (site + 1).ToString("D2") + "-" + probe.site + "-before.png"));
            Require(probe.beforeFrame.valid, "Actual gameplay framebuffer is blank before measurement: " + probe.site);
            for (int i = 0; i < 3; i++) yield return null;
            yield return endFrame; int renderStart = actualRenders; report.phase = "measuring " + probe.site; measuring = true;
            double started = Time.realtimeSinceStartupAsDouble, previous = started;
            while (Time.realtimeSinceStartupAsDouble - started < 6)
            {
                yield return endFrame; double now = Time.realtimeSinceStartupAsDouble;
                probe.frameMs.Add((float)((now - previous) * 1000)); previous = now;
            }
            measuring = false; probe.sampledSeconds = Time.realtimeSinceStartupAsDouble - started;
            probe.actualCameraRenders = actualRenders - renderStart; probe.actualCamera = NeonRoadExpansionRenderProof.Snapshot(view);
            probe.focused = Application.isFocused; probe.cameraPosition = view.transform.position; probe.cameraEuler = view.transform.eulerAngles;
            probe.trafficLive = FindObjectsByType<CityWorldTrafficDriver>(FindObjectsSortMode.None).Length; Summarize(probe);
            Require(probe.frames >= 10 && probe.averageFps > 0 && probe.actualCameraRenders >= probe.frames * .95f, "Actual gameplay camera did not render measured frames");
            report.phase = "capturing " + probe.site; yield return endFrame;
            probe.screenshot = Path.Combine(output, (site + 1).ToString("D2") + "-" + probe.site + ".png");
            probe.afterFrame = NeonRoadExpansionRenderProof.Capture(probe.screenshot);
            Require(probe.afterFrame.valid, "Actual gameplay framebuffer is blank after measurement: " + probe.site);
            Write();
        }
        Finish(true, "Four fixed legacy-road rendered views completed. Compare matching positions and settings against the same executable with only -neon-masterplan-roads-off changed.");
    }
    void LateUpdate() { if (pinCamera && !done) Pin(); }
    void Pin()
    {
        NeonRoadExpansionRenderProof.EnsureWorldCamera(view);
        Vector3 eye = body.position - Vector3.forward * 7f + Vector3.up * 3.2f;
        view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(body.position + Vector3.forward * 10f - eye));
    }
    void OnRendered(ScriptableRenderContext context, Camera camera) { if (camera == view && camera.enabled && camera.cullingMask != 0 && camera.targetTexture == null && !NeonWorldLoading.SuppressCameraRendering(camera)) actualRenders++; }
    static void Summarize(Probe probe)
    {
        var sorted = new List<float>(probe.frameMs); sorted.Sort(); probe.frames = sorted.Count;
        double sum = 0; foreach (float ms in sorted) sum += ms; probe.meanMs = sum / sorted.Count; probe.averageFps = 1000 / probe.meanMs;
        probe.p99Ms = sorted[Mathf.Clamp(Mathf.CeilToInt(sorted.Count * .99f) - 1, 0, sorted.Count - 1)]; probe.maxMs = sorted[sorted.Count - 1];
        int n = Mathf.Max(1, Mathf.CeilToInt(sorted.Count * .01f)); sum = 0; for (int i = sorted.Count - n; i < sorted.Count; i++) sum += sorted[i]; probe.onePercentLowFps = n * 1000 / sum;
    }
    void Update()
    {
        if (done) return;
        try { if (Time.realtimeSinceStartupAsDouble - began > 900) Finish(false, "Overall 900 second benchmark timeout"); else if (!measuring && output != null && Time.realtimeSinceStartup >= nextWrite) { Write(); nextWrite = Time.realtimeSinceStartup + 5; } }
        catch (Exception e) { Finish(false, e.ToString()); }
    }
    void Write()
    {
        report.seconds = (float)(Time.realtimeSinceStartupAsDouble - began);
        if (output != null) File.WriteAllText(Path.Combine(output, "RoadExpansion-FPS-Progress.json"), JsonUtility.ToJson(report, true));
        Debug.Log("ROAD EXPANSION FPS " + report.phase + " / " + report.seconds.ToString("F1") + " s / " + report.width + "x" + report.height + " / " + report.quality + " / master=" + report.masterPlanRoads + " / loaded=" + (streamer != null ? streamer.LoadedCount : 0));
    }
    static void Require(bool ok, string reason) { if (!ok) throw new InvalidOperationException(reason); }
    void Finish(bool passed, string reason)
    {
        if (done) return; done = true; measuring = false; report.passed = passed; report.reason = reason; RenderPipelineManager.endCameraRendering -= OnRendered;
        if (view != null && report.probes.Count > 0) report.probes[report.probes.Count - 1].actualCamera = NeonRoadExpansionRenderProof.Snapshot(view);
        try { if (streamer != null) streamer.CoveredBurst = false; Write(); if (output != null) File.WriteAllText(Path.Combine(output, "RoadExpansion-FPS.json"), JsonUtility.ToJson(report, true)); }
        catch (Exception e) { Debug.LogError("FPS report write failed: " + e); }
        Debug.Log("ROAD EXPANSION FPS " + (passed ? "PASS " : "FAIL ") + JsonUtility.ToJson(report)); Application.Quit(passed ? 0 : 1);
    }
}

// Shared proof for both opt-in road diagnostics. Auxiliary capture cameras do
// not satisfy this check: pixels come from the actual displayed framebuffer.
public static class NeonRoadExpansionRenderProof
{
    [Serializable] public sealed class CameraState
    {
        public string name, target, renderType, entityId;
        public bool enabled, active, suppressed;
        public int mask, width, height, targetDisplay;
        public float nearClip, farClip, fieldOfView;
        public Rect viewport;
    }
    [Serializable] public sealed class FrameState
    {
        public bool valid;
        public int width, height, sampledPixels, nonblackPixels, minimum, maximum;
    }
    public static CameraState Snapshot(Camera view)
    {
        return new CameraState { name = view.name, entityId = view.GetEntityId().ToString(), enabled = view.enabled, active = view.gameObject.activeInHierarchy,
            target = view.targetTexture != null ? view.targetTexture.name : "screen", renderType = view.GetUniversalAdditionalCameraData().renderType.ToString(),
            mask = view.cullingMask, width = view.pixelWidth, height = view.pixelHeight, viewport = view.rect, targetDisplay = view.targetDisplay,
            nearClip=view.nearClipPlane,farClip=view.farClipPlane,fieldOfView=view.fieldOfView,
            suppressed = NeonWorldLoading.SuppressCameraRendering(view) };
    }
    public static void EnsureWorldCamera(Camera view)
    {
        view.gameObject.SetActive(true); view.enabled = true; view.targetTexture = null; view.targetDisplay = 0;
        view.cullingMask = -1; view.rect = new Rect(0, 0, 1, 1);
        view.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Base;
    }
    public static FrameState Capture(string file)
    {
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        if (image == null) throw new InvalidOperationException("Actual framebuffer capture unavailable");
        try
        {
            var proof = new FrameState { width = image.width, height = image.height, minimum = 255 };
            var pixels = image.GetPixels32();
            // Inspect the central scene, keeping corner HUDs from making an
            // otherwise black world look like a valid gameplay render.
            for (int y = image.height / 10; y < image.height * 9 / 10; y += 8)
                for (int x = image.width / 10; x < image.width * 9 / 10; x += 8)
                { Color32 p = pixels[y * image.width + x]; int value = (p.r * 54 + p.g * 183 + p.b * 19) / 256; proof.minimum = Math.Min(proof.minimum, value); proof.maximum = Math.Max(proof.maximum, value); proof.sampledPixels++; if (value > 8) proof.nonblackPixels++; }
            proof.valid = proof.width == 1600 && proof.height == 900 && proof.sampledPixels > 1000 && proof.maximum - proof.minimum > 24 && proof.nonblackPixels > proof.sampledPixels * .05f;
            File.WriteAllBytes(file, image.EncodeToPNG()); return proof;
        }
        finally { UnityEngine.Object.Destroy(image); }
    }
}
