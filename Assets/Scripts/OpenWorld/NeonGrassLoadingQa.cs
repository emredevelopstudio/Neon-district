using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Opt-in acceptance of the real loading gate and streamed grass. Speed legs
// move a streaming anchor/camera, not the vehicle: this is deliberately NOT
// presented as a suspension, engine or WheelCollider driving test.
[DefaultExecutionOrder(14000)]
public sealed class NeonGrassLoadingQa : MonoBehaviour
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    const double DeadlineSeconds = 240, LegSeconds = 26;
    const string Flag = "-neon-grass-loading-qa";
    [Serializable] public sealed class Release
    {
        public string phase, file;
        public int index, logicFrame, observedFrame, captureFrame, expected, missing, visibleExpected, visibleMissing;
        public double seconds;
        public bool shadersReady, areaReady, framebufferValid;
    }
    [Serializable] public sealed class Leg
    {
        public string name, file;
        public int targetKmh, frameCap, samples, missingFrames, maximumMissing, firstExpected, firstMissing;
        public int chunkCrossings, peakPending, peakPatches, captureFrame;
        public float distance, minimumMeasuredKmh = float.MaxValue, maximumMeasuredKmh;
        public double seconds, preloadSeconds, medianFrameMs, p95FrameMs, maximumFrameMs, meanFps, peakGrassMs, peakLatencyMs;
        public long peakCacheBytes;
        public Vector3 start, finish;
        public bool passed, framebufferValid;
    }
    [Serializable] public sealed class Report
    {
        public string buildGuid, unity, gpu, graphicsApi, quality, reason, loadingFile;
        public string method = "Production loading gate, first observed release framebuffer, then deterministic camera/streaming-anchor motion at 100/160/220 km/h on six separate rural axes. Uncapped and 30 FPS cap. Every rendered movement frame is sampled, including the first; missing visible patches fail acceptance. Route setup uses the production gate. This is not a physical vehicle-driving test. PNGs are unretouched ScreenCapture framebuffer images.";
        public bool passed, saveProtected, coldGateObserved, shadersReady, loadingFramebufferValid;
        public int initialReleaseCount, initialPatchCount, width, height, recordedFrames, loadingSaveChecks, loadingCaptureFrame;
        public Reload reload = new Reload();
        public List<Release> releases = new List<Release>();
        public List<Leg> legs = new List<Leg>();
        public List<string> issues = new List<string>();
        public List<string> loadingSaveMessages = new List<string>();
    }
    [Serializable] public sealed class Reload
    {
        public bool completed, freshGrass, saveProtected, shadersReady;
        public int componentCount, initialPatchCount, releaseBefore, releaseAfter, expected, missing, visibleExpected, visibleMissing;
        public string scene;
    }

    static string requestedOutput;
    readonly Report report = new Report();
    readonly List<double> frameTimes = new List<double>();
    NeonWorldStreamer streamer;
    NeonInstancedGrass grass;
    PrototypeCarController car;
    Camera live;
    GameObject anchor;
    StreamWriter csv;
    Leg leg;
    int observedReleases, pendingCaptures, saveCheckRelease = -1;
    Vector2Int lastCell;
    Vector3 previousPosition;
    double legStarted, lastMotionTime, lastFlush;
    bool initialized, moving, finished, loadingCaptureQueued;
    string phase = "Startup", output;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, Flag);
        if (index < 0 || index + 1 >= args.Length || Application.isEditor) return;
        requestedOutput = Path.GetFullPath(args[index + 1]);
        new GameObject("Grass loading acceptance").AddComponent<NeonGrassLoadingQa>();
    }

    IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        output = requestedOutput;
        Directory.CreateDirectory(output);
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        report.buildGuid = Application.buildGUID; report.unity = Application.unityVersion;
        report.gpu = SystemInfo.graphicsDeviceName; report.graphicsApi = SystemInfo.graphicsDeviceType.ToString();
        report.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
        report.saveProtected = NeonSaveSystem.IsDiagnosticRun;
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        try
        {
            while (stack.Count > 0 && !finished)
            {
                IEnumerator current = stack.Peek(); bool more = false; object next = null; Exception failure = null;
                try { more = current.MoveNext(); if (more) next = current.Current; }
                catch (Exception exception) { failure = exception; }
                if (failure != null) { Finish(false, failure.ToString()); break; }
                if (!more) { (current as IDisposable)?.Dispose(); stack.Pop(); continue; }
                if (next is IEnumerator nested) { stack.Push(nested); continue; }
                yield return next;
            }
            if (!finished) Finish(report.issues.Count == 0, "Initial and house loading releases, six movement probes, and a real production-scene reload completed; see per-frame CSV and unretouched framebuffers.");
        }
        finally { while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose(); }
    }

    IEnumerator Run()
    {
        Require(report.saveProtected, "Diagnostic save protection missing");
        Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "A real Windows graphics device is required");
        Require(Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-skip-menu") < 0, "Startup acceptance must run without -neon-skip-menu");
        double deadline = Time.realtimeSinceStartupAsDouble + DeadlineSeconds;
        while (streamer == null || grass == null || car == null || live == null)
        {
            streamer = FindFirstObjectByType<NeonWorldStreamer>(); grass = FindFirstObjectByType<NeonInstancedGrass>();
            car = FindFirstObjectByType<PrototypeCarController>(); live = Camera.main;
            Require(Time.realtimeSinceStartupAsDouble < deadline, "Initial production components missing");
            if (streamer == null || grass == null || car == null || live == null) yield return null;
        }
        report.initialReleaseCount = NeonWorldLoading.ReleaseCount;
        report.initialPatchCount = grass.PatchCount;
        report.coldGateObserved = report.initialReleaseCount == 0;
        Require(report.coldGateObserved, "QA attached after startup release; this cannot prove the first released frame");
        initialized = true;
        csv = new StreamWriter(Path.Combine(output, "frames.csv"));
        csv.WriteLine("probe,targetKmh,frameCap,frame,seconds,distanceMetres,measuredTargetKmh,frameMs,visibleExpected,visibleMissing,grassCpuMs,pending,patches,lookAheadMetres,cacheBytes,lastQueueLatencyMs");
        yield return WaitForFramebufferSize();
        while (NeonWorldLoading.ReleaseCount < 1 || NeonWorldLoading.IsLoading)
        {
            Require(Time.realtimeSinceStartupAsDouble < deadline, "Startup loading timeout: " + NeonWorldLoading.Stage);
            Require(string.IsNullOrEmpty(NeonWorldLoading.Error), "Startup loading failed: " + NeonWorldLoading.Error);
            yield return null;
        }
        Require(NeonWorldLoading.Succeeded, "Startup gate did not succeed");
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        while (pause == null || !pause.MainMenuOpen || pendingCaptures > 0 || observedReleases < 1)
        {
            Require(Time.realtimeSinceStartupAsDouble < deadline, "Main menu did not open after startup preload");
            pause = FindFirstObjectByType<NeonPauseMenu>(); yield return null;
        }

        phase = "House-start";
        int houseRelease = NeonWorldLoading.ReleaseCount + 1;
        typeof(NeonPauseMenu).GetMethod("Activate", PrivateInstance).Invoke(pause, new object[] { 0 });
        deadline = Time.realtimeSinceStartupAsDouble + DeadlineSeconds;
        while (NeonWorldLoading.ReleaseCount < houseRelease || NeonWorldLoading.IsLoading || pendingCaptures > 0 || observedReleases < houseRelease)
        {
            Require(Time.realtimeSinceStartupAsDouble < deadline, "House-start loading timeout");
            Require(string.IsNullOrEmpty(NeonWorldLoading.Error), "House-start loading failed: " + NeonWorldLoading.Error);
            yield return null;
        }
        Require(NeonWorldLoading.Succeeded && !NeonPauseMenu.IsPaused, "House start did not release playable state");
        for (int frame = 0; frame < 3; frame++)
        {
            grass.Coverage(live, out int expected, out int missing);
            Require(expected > 0 && missing == 0, "Missing grass immediately after the house-start release");
            yield return null;
        }

        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot)
            typeof(GarageFirstPerson).GetMethod("EnterCar", PrivateInstance).Invoke(walker, null);
        Require(walker == null || !walker.IsOnFoot, "Could not leave the first-person house state for the movement probe");
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla)
        {
            var door = NeonExteriorGarageDoor.EnsureCreated();
            if (door != null) Require(door.PrepareOpenForLoad(), "Could not prepare garage exit for diagnostic setup");
            Require(villa.LeaveVilla(), "Could not leave the villa for diagnostic movement setup");
        }
        yield return null;
        if (villa != null) villa.enabled = false;
        var follow = FindFirstObjectByType<PrototypeFollowCamera>(); if (follow != null) follow.enabled = false;
        car.ClearDriverInput(); car.enabled = false;
        Rigidbody body = car.GetComponent<Rigidbody>();
        if (body != null) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.isKinematic = true; }
        var lighting = FindFirstObjectByType<NeonCityLighting>(); if (lighting != null) lighting.SetNight(false);
        anchor = new GameObject("Grass QA moving streaming anchor"); streamer.player = anchor.transform;

        // Separate axes ensure that the 30-FPS cases do not simply reuse the
        // entire distribution cache populated by the uncapped route.
        float[] axes = { -3003.5f, -2003.5f, -1003.5f, 1003.5f, 2003.5f, 3003.5f };
        int[] speeds = { 100, 160, 220, 100, 160, 220 };
        for (int index = 0; index < axes.Length; index++)
        {
            int cap = index < 3 ? -1 : 30;
            Application.targetFrameRate = cap;
            leg = new Leg { name = speeds[index] + "kmh-" + (cap < 0 ? "uncapped" : "cap30"), targetKmh = speeds[index], frameCap = cap,
                start = new Vector3(axes[index], NeonOpenWorldRoads.RoadHeight + .85f, -3200f) };
            report.legs.Add(leg); phase = "Setup-" + leg.name;
            anchor.transform.position = leg.start; PoseCamera();
            yield return NeonWorldLoading.Prepare(leg.start);
            Require(NeonWorldLoading.Succeeded && string.IsNullOrEmpty(NeonWorldLoading.Error), "Route preparation failed: " + leg.name + ": " + NeonWorldLoading.Error);
            Require(grass.AreaReady(leg.start, out int total, out int absent) && total > 0 && absent == 0, "Route released with incomplete 360-degree vegetation");
            leg.preloadSeconds = NeonWorldLoading.LastLoadSeconds;
            while (pendingCaptures > 0) yield return null;
            frameTimes.Clear(); lastCell = NeonWorldStreamer.Cell(leg.start); previousPosition = leg.start;
            legStarted = lastMotionTime = Time.realtimeSinceStartupAsDouble; moving = true; phase = leg.name;
            while (moving) yield return null;
            while (pendingCaptures > 0) yield return null;
            SummarizeLeg(); Save();
        }
        report.shadersReady = NeonVegetationWarmup.Ready;
        Require(report.releases.Count >= 2 && report.legs.Count == 6, "Acceptance sequence incomplete");
        Require(report.shadersReady, "GPU preparation did not remain ready");
        yield return ReloadScene();
        Require(report.loadingSaveChecks >= 9, "Save blocking was not checked during every loading phase, including scene reload");
    }

    IEnumerator ReloadScene()
    {
        phase = "Scene-reload"; moving = false;
        while (pendingCaptures > 0) yield return null;
        NeonInstancedGrass previousGrass = grass;
        report.reload.releaseBefore = NeonWorldLoading.ReleaseCount;
        int wantedRelease = report.reload.releaseBefore + 1;
        Scene scene = SceneManager.GetActiveScene(); report.reload.scene = scene.path;
        Require(scene.path == "Assets/OpenWorld/NeonDistrictOpenWorld.unity" && scene.buildIndex >= 0, "Unexpected production scene before reload");
        // Keep only this observer alive. Its old production references and the
        // moving anchor must not participate in the newly loaded scene.
        initialized = false; streamer = null; grass = null; car = null; live = null; anchor = null; leg = null;
        NeonStartMenu.ContinueAfterReload = false;
        csv.Flush(); Save();
        AsyncOperation loading = SceneManager.LoadSceneAsync(scene.buildIndex, LoadSceneMode.Single);
        Require(loading != null, "SceneManager did not start the production-scene reload");
        double deadline = Time.realtimeSinceStartupAsDouble + DeadlineSeconds;
        while (!loading.isDone)
        {
            Require(Time.realtimeSinceStartupAsDouble < deadline, "Production-scene reload timed out");
            yield return null;
        }
        while (streamer == null || grass == null || car == null || live == null)
        {
            streamer = FindFirstObjectByType<NeonWorldStreamer>(); grass = FindFirstObjectByType<NeonInstancedGrass>();
            car = FindFirstObjectByType<PrototypeCarController>(); live = Camera.main;
            Require(Time.realtimeSinceStartupAsDouble < deadline, "Production components did not return after reload");
            if (streamer == null || grass == null || car == null || live == null) yield return null;
        }
        var components = UnityEngine.Object.FindObjectsByType<NeonInstancedGrass>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        report.reload.componentCount = components.Length;
        report.reload.freshGrass = !ReferenceEquals(previousGrass, grass);
        report.reload.initialPatchCount = grass.PatchCount;
        report.reload.saveProtected = NeonSaveSystem.IsDiagnosticRun;
        Require(report.reload.componentCount == 1 && report.reload.freshGrass, "Reload did not create exactly one fresh meadow component");
        Require(report.reload.saveProtected, "Save protection was lost during reload");
        Require(NeonWorldLoading.ReleaseCount == report.reload.releaseBefore, "Reload gate released before the observer could inspect its first frame");
        initialized = true;
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        yield return WaitForFramebufferSize();
        while (NeonWorldLoading.ReleaseCount < wantedRelease || NeonWorldLoading.IsLoading || observedReleases < wantedRelease || pendingCaptures > 0)
        {
            Require(Time.realtimeSinceStartupAsDouble < deadline, "New loading gate did not finish after scene reload");
            Require(string.IsNullOrEmpty(NeonWorldLoading.Error), "Reload loading gate failed: " + NeonWorldLoading.Error);
            yield return null;
        }
        report.reload.releaseAfter = NeonWorldLoading.ReleaseCount;
        report.reload.shadersReady = NeonVegetationWarmup.Ready;
        Vector3 position = streamer.player != null ? streamer.player.position : car.transform.position;
        Require(grass.AreaReady(position, out report.reload.expected, out report.reload.missing), "New meadow is incomplete after reload");
        grass.Coverage(live, out report.reload.visibleExpected, out report.reload.visibleMissing);
        Require(report.reload.visibleExpected > 0 && report.reload.visibleMissing == 0 && report.reload.shadersReady, "Reload released missing visible grass or unprepared graphics");
        components = UnityEngine.Object.FindObjectsByType<NeonInstancedGrass>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Require(components.Length == 1, "Duplicate meadow component appeared after reload preparation");
        var menu = FindFirstObjectByType<NeonPauseMenu>();
        Require(menu != null && menu.MainMenuOpen, "Reload did not return to the production main menu");
        report.reload.completed = true; Save();
        Debug.Log("GRASS LOADING QA RELOAD " + JsonUtility.ToJson(report.reload));
    }

    void Update()
    {
        if (!moving || finished || anchor == null) return;
        double now = Time.realtimeSinceStartupAsDouble;
        double elapsed = Math.Min(LegSeconds, now - legStarted);
        anchor.transform.position = leg.start + Vector3.forward * ((float)elapsed * leg.targetKmh / 3.6f);
        if (now > lastMotionTime + .00001)
        {
            float kmh = Vector3.Distance(anchor.transform.position, previousPosition) / (float)(now - lastMotionTime) * 3.6f;
            if (elapsed < LegSeconds) { leg.minimumMeasuredKmh = Mathf.Min(leg.minimumMeasuredKmh, kmh); leg.maximumMeasuredKmh = Mathf.Max(leg.maximumMeasuredKmh, kmh); }
        }
        previousPosition = anchor.transform.position; lastMotionTime = now;
    }

    void LateUpdate()
    {
        if (!initialized || finished) return;
        try
        {
            if (!loadingCaptureQueued && Time.frameCount > 2 && Screen.width == 1920 && Screen.height == 1080 && NeonWorldLoading.IsLoading && NeonWorldLoading.ReleaseCount == 0)
            {
                loadingCaptureQueued = true; pendingCaptures++;
                StartCoroutine(Capture("00-Loading-screen", (file, frame, valid) =>
                { report.loadingFile = file; report.loadingCaptureFrame = frame; report.loadingFramebufferValid = valid; }, true));
            }
            if (NeonWorldLoading.IsLoading && saveCheckRelease != NeonWorldLoading.ReleaseCount && NeonSaveSystem.Instance != null)
            {
                // Query eligibility only. Never attempt an actual diagnostic save.
                var canCapture = typeof(NeonSaveSystem).GetMethod("CanCapture", PrivateInstance);
                Require(canCapture != null, "Save eligibility method unavailable");
                object[] arguments = { null };
                bool allowed = (bool)canCapture.Invoke(NeonSaveSystem.Instance, arguments);
                Require(!allowed, "Save eligibility was true during world loading: " + phase);
                report.loadingSaveMessages.Add(phase + ": " + (arguments[0] as string));
                report.loadingSaveChecks++; saveCheckRelease = NeonWorldLoading.ReleaseCount;
            }
            ObserveRelease();
            if (!moving) return;
            PoseCamera();
            double now = Time.realtimeSinceStartupAsDouble;
            double milliseconds = Time.unscaledDeltaTime * 1000.0;
            grass.Coverage(live, out int expected, out int missing);
            Require(expected > 0, "No meaningful camera coverage samples on " + leg.name);
            if (leg.samples == 0) { leg.firstExpected = expected; leg.firstMissing = missing; }
            leg.samples++; report.recordedFrames++; frameTimes.Add(milliseconds);
            if (missing > 0) leg.missingFrames++;
            leg.maximumMissing = Math.Max(leg.maximumMissing, missing);
            leg.peakPending = Math.Max(leg.peakPending, grass.PendingCount); leg.peakPatches = Math.Max(leg.peakPatches, grass.PatchCount);
            leg.peakGrassMs = Math.Max(leg.peakGrassMs, grass.MainThreadMs); leg.peakLatencyMs = Math.Max(leg.peakLatencyMs, grass.LastLatencyMs);
            leg.peakCacheBytes = Math.Max(leg.peakCacheBytes, grass.CacheBytes);
            Vector2Int cell = NeonWorldStreamer.Cell(anchor.transform.position);
            if (cell != lastCell) { leg.chunkCrossings++; lastCell = cell; }
            leg.distance = Vector3.Distance(leg.start, anchor.transform.position); leg.seconds = now - legStarted;
            double measured = leg.seconds > 0 ? leg.distance / leg.seconds * 3.6 : 0;
            csv.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4:F6},{5:F3},{6:F3},{7:F3},{8},{9},{10:F3},{11},{12},{13:F3},{14},{15:F3}",
                leg.name, leg.targetKmh, leg.frameCap, Time.frameCount, leg.seconds, leg.distance, measured, milliseconds,
                expected, missing, grass.MainThreadMs, grass.PendingCount, grass.PatchCount, grass.Ahead, grass.CacheBytes, grass.LastLatencyMs));
            if (now - lastFlush > 1) { csv.Flush(); lastFlush = now; Save(); }
            if (now - legStarted >= LegSeconds)
            {
                moving = false; leg.finish = anchor.transform.position;
                Leg captured = leg; pendingCaptures++;
                StartCoroutine(Capture("Probe-" + leg.name, (file, frame, valid) => { captured.file = file; captured.captureFrame = frame; captured.framebufferValid = valid; }));
            }
        }
        catch (Exception exception) { Finish(false, exception.ToString()); }
    }

    void ObserveRelease()
    {
        int count = NeonWorldLoading.ReleaseCount;
        if (count <= observedReleases) return;
        if (count != observedReleases + 1) Issue("A loading release was missed by the frame observer");
        Vector3 focus = streamer.player != null ? streamer.player.position : car.transform.position;
        var body = streamer.player != null ? streamer.player.GetComponent<Rigidbody>() : null;
        if (body != null) focus = body.position;
        bool area = grass.AreaReady(focus, out int expected, out int missing);
        grass.Coverage(live, out int visibleExpected, out int visibleMissing);
        var release = new Release { index = count, phase = phase, logicFrame = NeonWorldLoading.LastReleaseFrame,
            observedFrame = Time.frameCount, expected = expected, missing = missing, visibleExpected = visibleExpected,
            visibleMissing = visibleMissing, areaReady = area, shadersReady = NeonVegetationWarmup.Ready, seconds = NeonWorldLoading.LastLoadSeconds };
        report.releases.Add(release); observedReleases = count;
        if (!area || expected <= 0 || missing != 0 || visibleExpected <= 0 || visibleMissing != 0 || NeonWorldLoading.LastReleaseMissing != 0 || !release.shadersReady)
            Issue("Incomplete vegetation/shaders at release " + count + " (" + phase + "): missing=" + missing);
        if (Time.frameCount - release.logicFrame > 1) Issue("First visible release frame was not observed promptly: " + count);
        if (count <= 2 || phase == "Scene-reload")
        {
            pendingCaptures++;
            StartCoroutine(Capture("Release-" + count + "-" + phase, (file, frame, valid) => { release.file = file; release.captureFrame = frame; release.framebufferValid = valid; }));
        }
        Debug.Log("GRASS LOADING QA RELEASE " + JsonUtility.ToJson(release)); Save();
    }

    void PoseCamera()
    {
        if (anchor == null || live == null) return;
        live.transform.SetPositionAndRotation(anchor.transform.position + new Vector3(5.5f, 2.0f, -6f), Quaternion.LookRotation(new Vector3(-3f, -.8f, 28f)));
        live.fieldOfView = 60;
    }

    IEnumerator WaitForFramebufferSize()
    {
        // Resolution changes apply after the current frame. The release observer
        // is already active, so this wait cannot hide an early loading release.
        double deadline = Time.realtimeSinceStartupAsDouble + 10;
        yield return null;
        while (Screen.width != 1920 || Screen.height != 1080)
        {
            Require(Time.realtimeSinceStartupAsDouble < deadline, "QA framebuffer did not reach 1920x1080; actual " + Screen.width + "x" + Screen.height + " during " + phase);
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            yield return null;
        }
    }

    IEnumerator Capture(string name, Action<string, int, bool> recorded, bool loadingScreen = false)
    {
        yield return new WaitForEndOfFrame();
        Texture2D pixels = null; bool valid = false; string file = name + ".png";
        try
        {
            pixels = ScreenCapture.CaptureScreenshotAsTexture();
            Require(pixels != null && pixels.width == 1920 && pixels.height == 1080, "Expected a 1920x1080 Windows framebuffer at " + name + "; actual " + (pixels != null ? pixels.width + "x" + pixels.height : "null"));
            Color32[] colours = pixels.GetPixels32(); int minimum = 255, maximum = 0, visible = 0, samples = 0;
            for (int i = 0; i < colours.Length; i += 127)
            {
                int value = Mathf.Max(colours[i].r, colours[i].g, colours[i].b);
                minimum = Math.Min(minimum, value); maximum = Math.Max(maximum, value);
                if (value > 24) visible++; samples++;
            }
            // The intentional loading cover is mostly dark. It still needs
            // rendered high-contrast text, not a uniformly empty framebuffer.
            valid = maximum - minimum > 24 && visible > samples * (loadingScreen ? .001f : .025f);
            Require(valid, "Empty/hidden framebuffer at " + name);
            File.WriteAllBytes(Path.Combine(output, file), pixels.EncodeToPNG()); report.width = pixels.width; report.height = pixels.height;
        }
        catch (Exception exception) { Issue(exception.Message); }
        finally
        {
            if (pixels != null) Destroy(pixels);
            recorded(file, Time.frameCount, valid); pendingCaptures--; Save();
        }
    }

    void SummarizeLeg()
    {
        if (frameTimes.Count > 0)
        {
            frameTimes.Sort(); double total = 0; foreach (double value in frameTimes) total += value;
            leg.meanFps = frameTimes.Count * 1000 / total; leg.medianFrameMs = frameTimes[frameTimes.Count / 2];
            leg.p95FrameMs = frameTimes[Mathf.CeilToInt(frameTimes.Count * .95f) - 1]; leg.maximumFrameMs = frameTimes[frameTimes.Count - 1];
        }
        leg.passed = leg.samples > 30 && leg.missingFrames == 0 && leg.chunkCrossings > 0 && leg.framebufferValid &&
            leg.distance >= (float)LegSeconds * leg.targetKmh / 3.6f - 1 && leg.maximumMeasuredKmh >= leg.targetKmh * .99f;
        if (!leg.passed) Issue("Movement probe failed: " + leg.name + "; missingFrames=" + leg.missingFrames + "; maxMissing=" + leg.maximumMissing + "; crossings=" + leg.chunkCrossings);
        Debug.Log("GRASS LOADING QA PROBE " + JsonUtility.ToJson(leg));
    }

    void Issue(string message) { if (!report.issues.Contains(message)) report.issues.Add(message); }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    void Save() { if (!string.IsNullOrEmpty(output)) File.WriteAllText(Path.Combine(output, "Grass-Loading-QA.json"), JsonUtility.ToJson(report, true)); }
    void Finish(bool passed, string reason)
    {
        if (finished) return;
        finished = true; moving = false; report.passed = passed; report.reason = reason;
        if (!passed && report.issues.Count == 0) Issue(reason);
        csv?.Flush(); csv?.Dispose(); csv = null; Save();
        Debug.Log("GRASS LOADING QA " + (passed ? "PASS " : "FAIL ") + reason);
        Application.Quit(passed ? 0 : 1);
    }
    void OnDestroy() { csv?.Dispose(); }
}
