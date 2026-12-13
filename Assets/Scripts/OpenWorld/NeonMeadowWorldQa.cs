using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// Explicit Windows-player diagnostics only. Screenshots show the production
// landscape at normal daylight; no vegetation, lights or assets are substituted.
// The speed legs move an anchor, NOT a physically driven vehicle. Use the
// separate NeonNatureDriveReview for engine/WheelCollider driving evidence.
[DefaultExecutionOrder(14500)]
public sealed class NeonMeadowWorldQa : MonoBehaviour
{
    const float SpeedKmh = 220, Duration = 22;
    const string Flag = "-neon-meadow-world-qa";
    static string requestedOutput;
    [Serializable] public sealed class Site
    {
        public string name, image, detailImage;
        public Vector3 eye, aim;
        public int required, missing, visibleRequired, visibleMissing, grassDraws, submittedInstances;
        public double loadSeconds;
        public bool passed, imageValid, detailValid;
    }
    [Serializable] public sealed class Leg
    {
        public string name, image;
        public int cap, frames, missingFrames, maxMissing, crossings, peakPending, peakDraws;
        public float targetKmh = SpeedKmh, distance, minMeasuredKmh = float.MaxValue, maxMeasuredKmh;
        public Vector3 start, finish;
        public double seconds, preloadSeconds, meanFps, medianMs, p95Ms, maxMs, peakGrassMs;
        public long peakCacheBytes;
        public bool passed, imageValid;
    }
    [Serializable] public sealed class Report
    {
        public string build, unity, gpu, graphics, reason;
        public string method = "Real Windows production scene at native gameplay daylight. Ten representative district sites, low meadow detail and wide views; three independent 22-second streaming-anchor/camera traverses at 220 km/h, including a 30 FPS cap. Each movement frame sampled. Setup teleports and captures excluded from frame statistics. This is NOT a vehicle dynamics test or automatic visual similarity proof. PNGs are unmodified 1920x1080 game framebuffers.";
        public bool passed, saveProtected, shadersReady, quick, imagesOnly, stress10;
        public List<Site> sites = new List<Site>();
        public List<Leg> legs = new List<Leg>();
        public List<string> issues = new List<string>();
    }
    readonly Report report = new Report();
    readonly List<double> frameTimes = new List<double>();
    NeonWorldStreamer streamer;
    NeonInstancedGrass grass;
    Camera camera;
    Transform anchor;
    StreamWriter csv;
    string output;
    Leg activeLeg;
    Vector2Int previousCell;
    Vector3 previousPosition;
    double started, previousTime, motionSampleTime;
    bool moving, finished;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, Flag);
        if (Application.isEditor || index < 0 || index + 1 >= args.Length) return;
        requestedOutput = Path.GetFullPath(args[index + 1]);
        new GameObject("Whole-world meadow acceptance").AddComponent<NeonMeadowWorldQa>();
    }

    IEnumerator Start()
    {
        output = requestedOutput; Directory.CreateDirectory(output);
        Application.runInBackground = true; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        report.build = Application.buildGUID; report.unity = Application.unityVersion;
        report.gpu = SystemInfo.graphicsDeviceName; report.graphics = SystemInfo.graphicsDeviceType.ToString();
        report.saveProtected = NeonSaveSystem.IsDiagnosticRun;
        report.quick = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-meadow-quick") >= 0;
        report.imagesOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-meadow-images-only") >= 0;
        report.stress10 = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-meadow-stress10") >= 0;
        if(report.stress10)report.method=report.method.Replace("30 FPS cap","deliberate 10 FPS stress cap on the mountain route");
        if (report.imagesOnly) report.quick = true;
        if (report.quick) report.method = "Real Windows production scene at native gameplay daylight. Two reference meadow sites with wide and close views. " +
            (report.imagesOnly ? "Image-only mode: no movement or frame-performance test. " : "One independent 22-second streaming-anchor/camera traverse at 220 km/h, uncapped; every movement frame sampled. ") +
            "Setup teleports and captures excluded from movement statistics. This is NOT a vehicle dynamics test or automatic visual similarity proof. PNGs are unmodified 1920x1080 game framebuffers.";
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        try
        {
            while (stack.Count > 0 && !finished)
            {
                var current = stack.Peek(); bool more = false; object next = null; Exception failure = null;
                try { more = current.MoveNext(); if (more) next = current.Current; }
                catch (Exception error) { failure = error; }
                if (failure != null) { Finish(false, failure.ToString()); break; }
                if (!more) { (current as IDisposable)?.Dispose(); stack.Pop(); continue; }
                if (next is IEnumerator nested) { stack.Push(nested); continue; }
                yield return next;
            }
            if (!finished) Finish(report.issues.Count == 0, (report.imagesOnly ? "Image-only iteration: two reference sites completed; no speed route was tested. " : report.quick ? "Quick iteration: two reference sites and one 220 km/h route completed; this is not full world acceptance. " : "Ten representative world sites and three 220 km/h streaming probes completed. ") + "Inspect PNGs for reference similarity; inspect each route for readiness and frame timing.");
        }
        finally { while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose(); }
    }

    IEnumerator Run()
    {
        Require(report.saveProtected, "Diagnostic save guard missing");
        Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "Real Windows GPU required");
        Require(Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-skip-menu") >= 0, "Use -neon-skip-menu; this test owns route setup");
        for (int i = 0; i < 45; i++) yield return null;
        streamer = FindFirstObjectByType<NeonWorldStreamer>(); grass = FindFirstObjectByType<NeonInstancedGrass>();
        camera = Camera.main;
        var car = FindFirstObjectByType<PrototypeCarController>();
        Require(streamer != null && grass != null && camera != null && car != null, "Production components missing");
        var follow = FindFirstObjectByType<PrototypeFollowCamera>(); if (follow != null) follow.enabled = false;
        var pause = FindFirstObjectByType<NeonPauseMenu>(); if (pause != null) pause.enabled = false;
        var hud = car.GetComponent<PrototypeDrivingHUD>(); if (hud != null) hud.enabled = false;
        var timeTrial = car.GetComponent<PrototypeTimeTrial>(); if (timeTrial != null) timeTrial.enabled = false;
        var villa = car.GetComponent<VillaGarageTransition>(); if (villa != null) villa.enabled = false;
        car.ClearDriverInput(); car.EngineRunning = false; car.enabled = false;
        var body = car.GetComponent<Rigidbody>();
        // The unused car must also leave the garage's XZ-only hint region.
        // Vegetation continues to follow the independent diagnostic anchor.
        if (body != null)
        {
            body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
            Vector3 parked = new Vector3(-4900,-500,-4900);
            body.position = parked; body.transform.SetPositionAndRotation(parked,body.rotation); Physics.SyncTransforms();
        }
        anchor = new GameObject("Meadow diagnostic streaming anchor").transform; streamer.player = anchor;
        Time.timeScale = 1; camera.enabled = true; camera.nearClipPlane = .05f; camera.farClipPlane = 1800; camera.fieldOfView = 60;
        FindFirstObjectByType<NeonCityLighting>()?.SetNight(false);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
        double resolutionDeadline = Time.realtimeSinceStartupAsDouble + 10;
        yield return null;
        while (Screen.width != 1920 || Screen.height != 1080)
        {
            Require(Time.realtimeSinceStartupAsDouble < resolutionDeadline, "Windows framebuffer did not reach 1920x1080");
            yield return null;
        }
        csv = new StreamWriter(Path.Combine(output, "220kmh-frames.csv"));
        csv.WriteLine("route,frame,elapsedSeconds,distanceMetres,measuredKmh,frameMs,expectedVisible,missingVisible,grassCpuMs,pending,patches,lookAheadMetres,cacheBytes");

        // The first low eye-level view follows the reference composition: meadow
        // foreground, mature trees and sloping land. Other views sample all ten
        // named regions, not a claim that every individual world tile was visited.
        Vector2[] points = { new Vector2(-2988,3115), new Vector2(3014,3240), new Vector2(17,95),
            new Vector2(-1814,1130), new Vector2(2014,-1480), new Vector2(14,2780),
            new Vector2(-4185,-2280), new Vector2(3480,24), new Vector2(-1780,-3515), new Vector2(2215,-3780) };
        string[] names = { "01-Wald-Referenzwiese", "02-Berge-Wiesenhang", "03-Innenstadt-Gruen", "04-Vorstadt",
            "05-Industrie-Gruenrand", "06-Autobahn-Wiese", "07-Kueste", "08-Flughafen-Gruen", "09-Hafen-Gruen", "10-Motorsport-Landschaft" };
        Vector2[] directions = { new Vector2(1,1), new Vector2(1,1), new Vector2(1,1), new Vector2(-1,1),
            new Vector2(1,1), new Vector2(1,1), new Vector2(1,1), new Vector2(-1,1), new Vector2(1,1), new Vector2(-1,1) };
        for (int i = 0; i < (report.quick ? 2 : points.Length); i++)
        {
            var p = points[i]; var direction = new Vector3(directions[i].x,0,directions[i].y).normalized;
            Vector3 ground = new Vector3(p.x, OpenWorldLandscape.GroundSurfaceHeight(p.x,p.y), p.y);
            anchor.SetPositionAndRotation(ground, Quaternion.LookRotation(direction));
            PoseSite(ground, direction, false);
            yield return NeonWorldLoading.Prepare(ground);
            Require(NeonWorldLoading.Succeeded, "Site preload failed at " + names[i] + ": " + NeonWorldLoading.Error);
            // Authored plots can sit above the terrain function. Use the loaded
            // ground collider beneath the camera; do not photograph underground.
            ground = ResolveLoadedGround(ground);
            anchor.position = ground; PoseSite(ground,direction,false);
            // Let the production tree replacement observer finish its scan.
            double settle = Time.realtimeSinceStartupAsDouble + 2.5;
            while (Time.realtimeSinceStartupAsDouble < settle) yield return null;
            var site = new Site { name = names[i], loadSeconds = NeonWorldLoading.LastLoadSeconds };
            report.sites.Add(site);
            site.passed = grass.AreaReady(ground, camera, out site.required, out site.missing);
            grass.Coverage(camera, out site.visibleRequired, out site.visibleMissing);
            site.eye = camera.transform.position; site.aim = site.eye + camera.transform.forward * 30;
            site.grassDraws = grass.DrawCalls; site.submittedInstances = grass.Instances;
            yield return Capture(site.name, (file,valid) => { site.image = file; site.imageValid = valid; });
            PoseSite(ground, direction, true);
            for (int f = 0; f < 4; f++) yield return null;
            yield return Capture(site.name + "-Nah", (file,valid) => { site.detailImage = file; site.detailValid = valid; });
            site.passed &= site.visibleRequired > 0 && site.visibleMissing == 0 && site.imageValid && site.detailValid;
            if (!site.passed) Issue("Site readiness/framebuffer failed: " + site.name);
            Save(); Debug.Log("MEADOW WORLD SITE " + JsonUtility.ToJson(site));
        }

        if (report.imagesOnly)
        {
            report.shadersReady = NeonVegetationWarmup.Ready;
            if (!report.shadersReady) Issue("Vegetation shaders no longer ready");
            yield break;
        }
        float[] axes = { -3003.5f, 3003.5f, -4003.5f };
        float[] starts = { 2780, 1780, -3780 };
        string[] routes = { "Wald-220-uncapped", report.stress10?"Berghang-220-stress10":"Berghang-220-cap30", "Kueste-220-uncapped" };
        for (int i = 0; i < (report.quick ? 1 : routes.Length); i++)
        {
            activeLeg = new Leg { name = routes[i], cap = i == 1 ? (report.stress10?10:30) : -1,
                start = new Vector3(axes[i], NeonOpenWorldRoads.RoadHeight + .85f, starts[i]) };
            report.legs.Add(activeLeg); Application.targetFrameRate = activeLeg.cap;
            anchor.SetPositionAndRotation(activeLeg.start, Quaternion.identity); PoseMovingCamera();
            yield return NeonWorldLoading.Prepare(activeLeg.start);
            Require(NeonWorldLoading.Succeeded, "Speed route preload failed: " + activeLeg.name);
            activeLeg.preloadSeconds = NeonWorldLoading.LastLoadSeconds;
            Require(grass.AreaReady(activeLeg.start, camera, out _, out int absent) && absent == 0, "Speed route released incomplete vegetation");
            frameTimes.Clear(); previousCell = NeonWorldStreamer.Cell(anchor.position); previousPosition = anchor.position;
            started = previousTime = motionSampleTime = Time.realtimeSinceStartupAsDouble; moving = true;
            while (moving) yield return null;
            activeLeg.finish = anchor.position;
            yield return Capture(activeLeg.name, (file,valid) => { activeLeg.image = file; activeLeg.imageValid = valid; });
            SummarizeLeg(); Save();
        }
        report.shadersReady = NeonVegetationWarmup.Ready;
        if (!report.shadersReady) Issue("Vegetation shaders no longer ready");
    }

    void PoseSite(Vector3 ground, Vector3 direction, bool detail)
    {
        Vector3 eye = ground + Vector3.up * (detail ? .62f : 1.45f);
        // Looking along the local tangent captures ground cover in the foreground
        // without setting an artificial test sun or altering production geometry.
        float distance = detail ? 5 : 34;
        Vector3 aim = ground + direction * distance;
        aim.y = OpenWorldLandscape.GroundSurfaceHeight(aim.x,aim.z) + (detail ? .12f : .7f);
        camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim-eye));
        camera.fieldOfView = detail ? 66 : 60;
    }

    static Vector3 ResolveLoadedGround(Vector3 predicted)
    {
        var hits = Physics.RaycastAll(predicted + Vector3.up * 8, Vector3.down, 18, ~0, QueryTriggerInteraction.Ignore);
        float best = float.PositiveInfinity; Vector3 chosen = predicted;
        foreach (var hit in hits)
        {
            if (hit.collider.attachedRigidbody != null || hit.normal.y < .7f) continue;
            var renderer = hit.collider.GetComponent<Renderer>(); var material = renderer != null ? renderer.sharedMaterial : null;
            string label = hit.collider.name.ToLowerInvariant();
            bool ground = material == NeonLandscapeSurface.Ground || label.Contains("ground") || label.Contains("grass") || label.Contains("terrain");
            if (!ground || hit.distance >= best) continue;
            best = hit.distance; chosen = hit.point;
        }
        return chosen;
    }

    void Update()
    {
        if (!moving || finished) return;
        double now = Time.realtimeSinceStartupAsDouble;
        float elapsed = (float)Math.Min(Duration, now-started);
        anchor.position = activeLeg.start + Vector3.forward * (elapsed * SpeedKmh / 3.6f);
        // Position and its timestamp are a pair. LateUpdate can occur much
        // later on an expensive render/setup frame; using its clock with this
        // Update position used to fabricate 96–495 km/h speed spikes.
        motionSampleTime = now;
        PoseMovingCamera();
    }

    void LateUpdate()
    {
        if (!moving || finished) return;
        try
        {
            double now = motionSampleTime, delta = now-previousTime;
            float measured = delta > .00001 ? Vector3.Distance(previousPosition,anchor.position)/(float)delta*3.6f : SpeedKmh;
            activeLeg.seconds = now-started; activeLeg.distance = Vector3.Distance(activeLeg.start,anchor.position);
            if (activeLeg.seconds < Duration) { activeLeg.minMeasuredKmh = Mathf.Min(activeLeg.minMeasuredKmh, measured); activeLeg.maxMeasuredKmh = Mathf.Max(activeLeg.maxMeasuredKmh, measured); }
            previousPosition = anchor.position; previousTime = now;
            grass.Coverage(camera, out int expected, out int missing); Require(expected > 0, "No camera coverage samples");
            activeLeg.frames++; frameTimes.Add(Time.unscaledDeltaTime*1000.0);
            if (missing > 0) activeLeg.missingFrames++;
            activeLeg.maxMissing = Math.Max(activeLeg.maxMissing,missing);
            activeLeg.peakPending = Math.Max(activeLeg.peakPending,grass.PendingCount);
            activeLeg.peakDraws = Math.Max(activeLeg.peakDraws,grass.DrawCalls);
            activeLeg.peakCacheBytes = Math.Max(activeLeg.peakCacheBytes,grass.CacheBytes);
            activeLeg.peakGrassMs = Math.Max(activeLeg.peakGrassMs,grass.MainThreadMs);
            var cell = NeonWorldStreamer.Cell(anchor.position);
            if (cell != previousCell) { activeLeg.crossings++; previousCell = cell; }
            csv.WriteLine(string.Format(CultureInfo.InvariantCulture,"{0},{1},{2:F6},{3:F3},{4:F3},{5:F3},{6},{7},{8:F3},{9},{10},{11:F3},{12}",
                activeLeg.name,Time.frameCount,activeLeg.seconds,activeLeg.distance,measured,Time.unscaledDeltaTime*1000.0,
                expected,missing,grass.MainThreadMs,grass.PendingCount,grass.PatchCount,grass.Ahead,grass.CacheBytes));
            if (activeLeg.seconds >= Duration) { moving = false; csv.Flush(); }
        }
        catch (Exception error) { Finish(false,error.ToString()); }
    }

    void PoseMovingCamera()
    {
        camera.transform.SetPositionAndRotation(anchor.position + new Vector3(6,1.6f,-5), Quaternion.LookRotation(new Vector3(-1,-.6f,30)));
        camera.fieldOfView = 60;
    }
    IEnumerator Capture(string name, Action<string,bool> recorded)
    {
        yield return new WaitForEndOfFrame();
        Texture2D texture = null; bool valid = false; string file = name + ".png";
        try
        {
            texture = ScreenCapture.CaptureScreenshotAsTexture();
            Require(texture != null && texture.width == 1920 && texture.height == 1080, "Unexpected framebuffer size at " + name);
            Color32[] pixels = texture.GetPixels32(); int low = 255, high = 0, lit = 0, samples = 0;
            for (int i = 0; i < pixels.Length; i += 127)
            {
                int v = Mathf.Max(pixels[i].r,pixels[i].g,pixels[i].b); low = Math.Min(low,v); high = Math.Max(high,v);
                if (v > 24) lit++; samples++;
            }
            valid = high-low > 24 && lit > samples*.05f;
            Require(valid, "Empty framebuffer at " + name);
            File.WriteAllBytes(Path.Combine(output,file),texture.EncodeToPNG());
        }
        catch (Exception error) { Issue(error.Message); }
        finally { if (texture != null) Destroy(texture); recorded(file,valid); }
    }
    void SummarizeLeg()
    {
        if (frameTimes.Count > 0)
        {
            frameTimes.Sort(); double total = 0; foreach (double value in frameTimes) total += value;
            activeLeg.meanFps = frameTimes.Count*1000/total; activeLeg.medianMs = frameTimes[frameTimes.Count/2];
            activeLeg.p95Ms = frameTimes[Mathf.CeilToInt(frameTimes.Count*.95f)-1]; activeLeg.maxMs = frameTimes[frameTimes.Count-1];
        }
        activeLeg.passed = activeLeg.frames > 30 && activeLeg.missingFrames == 0 && activeLeg.crossings > 0 && activeLeg.imageValid &&
            activeLeg.distance >= Duration*SpeedKmh/3.6f-1 && activeLeg.minMeasuredKmh >= SpeedKmh*.99f && activeLeg.maxMeasuredKmh <= SpeedKmh*1.01f;
        if (!activeLeg.passed) Issue("220 km/h streaming probe failed: " + activeLeg.name + "; missing frames=" + activeLeg.missingFrames + "; max missing=" + activeLeg.maxMissing);
        Debug.Log("MEADOW WORLD ROUTE " + JsonUtility.ToJson(activeLeg));
    }
    static void Require(bool condition,string reason) { if (!condition) throw new InvalidOperationException(reason); }
    void Issue(string reason) { if (!report.issues.Contains(reason)) report.issues.Add(reason); }
    void Save() { if (output != null) File.WriteAllText(Path.Combine(output,"Meadow-World-QA.json"),JsonUtility.ToJson(report,true)); }
    void Finish(bool passed,string reason)
    {
        if (finished) return; finished = true; moving = false; report.passed = passed; report.reason = reason;
        if (!passed) Issue(reason); csv?.Flush(); csv?.Dispose(); csv = null; Save();
        Debug.Log("MEADOW WORLD QA " + (passed ? "PASS " : "FAIL ") + reason); Application.Quit(passed ? 0 : 1);
    }
    void OnDestroy() { csv?.Dispose(); }
}
