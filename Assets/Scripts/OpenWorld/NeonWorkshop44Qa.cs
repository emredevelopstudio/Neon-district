#if NEON_WORKSHOP44_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

// Test-build-only, explicitly enabled observer. It performs one documented
// vehicle/entry setup, then never drives the car or operates the workshop.
public sealed class NeonWorkshop44Qa : MonoBehaviour
{
    static readonly string[] Allowed = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
    static readonly string[] Prefixes = { "BMW", "C63", "F82", "G82" };
    static readonly int[] MotionCaptureFrames = { 0, 1, 3, 6, 12 };
    const int MaxFrames = 50000;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    string model, output, lastState;
    StreamWriter events;
    PrototypeCarController car;
    Rigidbody body;
    VehicleTuning shop;
    NeonTuningProfile profile;
    VillaVehicleSelection selection;
    NeonWorkshopStations stations;
    readonly Transform[] rolls = new Transform[4];
    Transform[,] drums;
    readonly List<string> pendingScreenshots = new List<string>();
    string originalCarId;
    int segmentNumber, screenshotNumber;
    bool ready, measuring, shutdown, focusLost, quitRequested, motionCaptureEnabled, motionCaptureRunning;
    int motionSeriesCount;
    int guiEventsLogged;
    Coroutine cameraSettle;
    static readonly FieldInfo TargetYaw = typeof(VehicleTuning).GetField("targetYaw", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo TargetPitch = typeof(VehicleTuning).GetField("targetPitch", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo TargetDistance = typeof(VehicleTuning).GetField("targetDistance", BindingFlags.Instance | BindingFlags.NonPublic);
    double lastMotion, motionUntil, segmentStart, previousFrame;
    ulong previousTiming;
    string segmentName;
    int segmentInitialCategory, segmentInitialStation, excludedFrames;
    readonly List<Frame> frames = new List<Frame>();
    readonly FrameTiming[] timing = new FrameTiming[1];

    [Serializable] sealed class EventRecord
    {
        public string kind, detail, model, carId, levels, savedLevels, protectedMaterialSha256;
        public double time;
        public int frame, category, station, width, height, protectedMaterials;
        public bool focused, shopOpen, transitioning, dynoActive, cameraAvailable, cameraTargetsAvailable, guiEvent;
        public int guiButton;
        public float guiX, guiY, guiDeltaX, guiDeltaY;
        public float cameraX, cameraY, cameraZ, cameraQx, cameraQy, cameraQz, cameraQw, cameraFov;
        public float targetYaw, targetPitch, targetDistance;
        public float x, y, z, mouseX, mouseY, scroll, speedMps, rpm, torqueNm, powerPS, rollerDegrees;
        public string wheelRotations, drumRotations;
    }
    [Serializable] sealed class Frame
    {
        public double seconds, intervalMs, cpuMainMs, gpuMs;
        public bool cpuAvailable, gpuAvailable, transitioning;
        public int category, station;
        public long allocatedBytes, reservedBytes, graphicsDriverBytes;
    }
    [Serializable] sealed class Summary
    {
        public string context, model, segment, timingAvailability, frameCsv;
        public int width, height, vsync, targetFps, frames, excluded, cpuSamples, gpuSamples, changedStageFrames, initialCategory, initialStation;
        public bool featureEnabled;
        public int transitionFrames;
        public double warmupSeconds, meanFps, p50Ms, p95Ms, p99Ms, over1667Fraction, cpuP50Ms, cpuP95Ms, gpuP50Ms, gpuP95Ms;
        public long peakAllocatedBytes, peakReservedBytes, peakGraphicsDriverBytes;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        string[] args = Environment.GetCommandLineArgs();
        int mi = Array.IndexOf(args, "-neon-workshop44-model");
        int oi = Array.IndexOf(args, "-neon-workshop44-output");
        if (mi < 0 && oi < 0) return;
        if (mi < 0 || oi < 0 || mi + 1 >= args.Length || oi + 1 >= args.Length ||
            Array.IndexOf(Allowed, args[mi + 1]) < 0 || Array.IndexOf(args, "-neon-skip-menu") < 0 ||
            Array.IndexOf(args, "-neon-mute-audio") < 0 || Array.IndexOf(args, "-muteaudio") < 0)
        { Debug.LogError("WORKSHOP44 QA: invalid model/output or missing -neon-skip-menu/-muteaudio/-neon-mute-audio"); Application.Quit(1); return; }
        if (Application.companyName != "NeonDistrictQA" || Application.productName != "NeonDistrictWorkshop44QA")
        { Debug.LogError("WORKSHOP44 QA: unsafe product identity; refusing to touch the production player profile"); Application.Quit(1); return; }
        var qa = new GameObject("Workshop 4.4 opt-in observer").AddComponent<NeonWorkshop44Qa>();
        qa.model = args[mi + 1]; qa.output = args[oi + 1];
        qa.motionCaptureEnabled = Array.IndexOf(args, "-neon-workshop44-motion-capture") >= 0;
    }

    IEnumerator Start()
    {
        // Build is under Builds/Workshop44Test; outputs belong in Projektmaterial/Vorschauen.
        Exception setupError = null;
        try
        {
            if (!Path.IsPathRooted(output)) throw new InvalidOperationException("Output must be an absolute path.");
            string project = Directory.GetParent(Directory.GetParent(Directory.GetParent(Application.dataPath).FullName).FullName).FullName;
            string allowedRoot = Path.GetFullPath(Path.Combine(project, "Projektmaterial", "Vorschauen"))
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            output = Path.GetFullPath(output).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!output.StartsWith(allowedRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Output must be a session directory under Projektmaterial/Vorschauen.");
            Directory.CreateDirectory(output);
            string eventPath = Path.Combine(output, "events.jsonl");
            events = new StreamWriter(new FileStream(eventPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
            events.AutoFlush = true;
        }
        catch (Exception e) { setupError = e; }
        if (setupError != null) { Debug.LogException(setupError); Application.Quit(1); yield break; }
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        for (int i = 0; i < 12; i++) yield return null;
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        shop = car != null ? car.GetComponent<VehicleTuning>() : null;
        profile = car != null ? car.GetComponent<NeonTuningProfile>() : null;
        var workshop = FindFirstObjectByType<NeonTuningWorkshop>();
        stations = workshop != null ? workshop.GetComponent<NeonWorkshopStations>() : null;
        var swap = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", BindingFlags.Instance | BindingFlags.NonPublic);
        if (body == null || selection == null || shop == null || profile == null || stations == null || swap == null)
        { Log("fatal", "vehicle, workshop or selection unavailable"); Application.Quit(1); yield break; }
        bool swapped = false;
        try { swapped = (bool)swap.Invoke(selection, new object[] { model, false }); }
        catch (Exception e) { setupError = e; }
        if (setupError != null) { Log("fatal", "model setup exception: " + setupError); Application.Quit(1); yield break; }
        if (!swapped) { Log("fatal", "model setup failed"); Application.Quit(1); yield break; }
        for (int i = 0; i < 4; i++) yield return null;
        if (profile.VehicleId != model) { Log("fatal", "model profile mismatch"); Application.Quit(1); yield break; }
        originalCarId = car.gameObject.GetEntityId().ToString();
        body.isKinematic = false; body.useGravity = true; car.enabled = true;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = NeonTuningWorkshop.BayCenter + new Vector3(3f, .75f, 0f);
        body.rotation = Quaternion.Euler(0f, -90f, 0f);
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms(); body.WakeUp(); car.EngineRunning = true;
        // Resolve real rolling pivots after selection; never create another car.
        string prefix = Prefixes[Array.IndexOf(Allowed, model)];
        foreach (Transform t in car.GetComponentsInChildren<Transform>(true))
            if (t.gameObject.activeInHierarchy)
                for (int i = 0; i < 4; i++) if (t.name == prefix + " rolling pivot " + (i + 1)) rolls[i] = t;
        for (int i = 0; i < 4; i++) if (rolls[i] == null)
        { Log("fatal", "missing visual wheel pivot " + i); Application.Quit(1); yield break; }
        var drumField = typeof(NeonWorkshopStations).GetField("dynoDrums", BindingFlags.Instance | BindingFlags.NonPublic);
        drums = drumField != null ? drumField.GetValue(stations) as Transform[,] : null;
        if (drums == null || drums.GetLength(0) != 4 || drums.GetLength(1) != 2)
        { Log("fatal", "missing dyno drum transforms"); Application.Quit(1); yield break; }
        for (int w = 0; w < 4; w++) for (int p = 0; p < 2; p++)
            if (drums[w,p] == null) { Log("fatal", "missing dyno drum " + w + "/" + p); Application.Quit(1); yield break; }
        yield return null;
        ready = true;
        Log("setup", "one-time model and entry pose; subsequent control is user input only; persistentDataPath=" + Application.persistentDataPath);
        Log("hardware", "unity=" + Application.unityVersion + "; os=" + SystemInfo.operatingSystem +
            "; cpu=" + SystemInfo.processorType + "; gpu=" + SystemInfo.graphicsDeviceName + "; api=" + SystemInfo.graphicsDeviceType +
            "; vramMB=" + SystemInfo.graphicsMemorySize + "; resolution=" + Screen.width + "x" + Screen.height +
            "; focused=" + Application.isFocused + "; quality=" + QualitySettings.names[QualitySettings.GetQualityLevel()] +
            "; vsync=" + QualitySettings.vSyncCount + "; targetFps=" + Application.targetFrameRate +
            "; frameTiming=" + FrameTimingManager.IsFeatureEnabled() + "; audioMuted=" + NeonAudioOutput.OutputMuted);
        if (Screen.width != 1920 || Screen.height != 1080) Log("warning", "requested 1920x1080 was not achieved");
        if (!NeonAudioOutput.OutputMuted) { Log("fatal", "audio is not muted"); Application.Quit(1); yield break; }
        lastState = StateKey(); Log("state", "initial");
        StartCoroutine(CaptureFrames());
    }

    void Update()
    {
        if (!ready || shutdown || quitRequested) return;
        if (Input.GetKeyDown(KeyCode.W))
        {
            motionUntil = double.PositiveInfinity; Log("key", "W down");
            if (motionCaptureEnabled && !measuring && !motionCaptureRunning && motionSeriesCount < 10)
                StartCoroutine(CaptureMotionSeries(++motionSeriesCount));
        }
        if (Input.GetKeyUp(KeyCode.W)) { motionUntil = Time.realtimeSinceStartupAsDouble + 3.0; Log("key", "W up"); }
        foreach (KeyCode key in new[] { KeyCode.A, KeyCode.D, KeyCode.S, KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow, KeyCode.Return, KeyCode.Escape, KeyCode.Tab })
        {
            if (Input.GetKeyDown(key)) Log("key", key + " down");
            if (Input.GetKeyUp(key)) Log("key", key + " up");
        }
        for (int button = 0; button < 3; button++)
        {
            if (Input.GetMouseButtonDown(button)) Log("mouse", "button " + button + " down");
            if (Input.GetMouseButtonUp(button)) { Log("mouse", "button " + button + " up"); ScheduleCameraSettle(); }
        }
        if (Mathf.Abs(Input.mouseScrollDelta.y) > .001f) { Log("mouse", "wheel"); ScheduleCameraSettle(); }
        string current = StateKey();
        if (current != lastState) { lastState = current; Log("state", "changed"); }
        double now = Time.realtimeSinceStartupAsDouble;
        if (now <= motionUntil && now - lastMotion >= .1)
        { lastMotion = now; Log("motion", "10Hz while W held and 3s after release"); }
        if (Input.GetKeyDown(KeyCode.F12)) Screenshot();
        if (Input.GetKeyDown(KeyCode.F9)) { if (measuring) StopSegment(); else StartSegment(); }
        if (Input.GetKeyDown(KeyCode.F10))
        {
            quitRequested = true;
            if (measuring) StopSegment();
            Log("quit", "F10 requested orderly QA exit; waiting for pending screenshots");
            StartCoroutine(QuitAfterScreenshots());
        }
    }
    void OnGUI()
    {
        if (!ready || shutdown || guiEventsLogged >= 100 || Event.current == null) return;
        Event e = Event.current;
        EventType raw = e.rawType;
        if (raw != EventType.MouseDown && raw != EventType.MouseDrag && raw != EventType.MouseUp) return;
        guiEventsLogged++;
        Log("imgui_mouse", "raw=" + raw + "; actual=" + e.type, e);
    }
    void ScheduleCameraSettle()
    {
        if (cameraSettle != null) StopCoroutine(cameraSettle);
        cameraSettle = StartCoroutine(CameraAfterInput());
    }
    IEnumerator CameraAfterInput()
    {
        yield return new WaitForSecondsRealtime(.5f);
        cameraSettle = null;
        if (ready && !shutdown) Log("camera_settled", "0.5s after most recent mouse-up or scroll");
    }
    void OnApplicationFocus(bool focused)
    {
        if (!focused)
        {
            focusLost = true;
            if (double.IsPositiveInfinity(motionUntil)) motionUntil = Time.realtimeSinceStartupAsDouble + 3.0;
        }
        if (ready) Log("focus", focused ? "focused" : "unfocused");
    }
    string StateKey()
    {
        if (shop == null || profile == null) return "unavailable";
        return shop.ShopOpen + ":" + shop.ShopCategoryIndex + ":" + shop.WorkshopStationIndex + ":" +
            shop.WorkshopTransitioning + ":" + (shop.Dyno != null ? shop.Dyno.State.ToString() : "none") + ":" +
            Levels(false) + ":" + Levels(true) + ":" + selection.ActiveVehicleId;
    }
    string Levels(bool saved)
    {
        if (profile == null) return "";
        var b = new StringBuilder();
        for (int i = 0; i < NeonTuningProfile.CategoryCount; i++)
        { if (i != 0) b.Append(','); b.Append(saved ? profile.GetSavedLevel(i) : profile.GetLevel(i)); }
        return b.ToString();
    }
    string WheelRotations()
    {
        var b = new StringBuilder();
        for (int i = 0; i < rolls.Length; i++)
        {
            if (i != 0) b.Append(';');
            if (rolls[i] == null) { b.Append("missing"); continue; }
            Quaternion q = rolls[i].localRotation;
            b.Append(q.x.ToString("R",Inv)).Append(',').Append(q.y.ToString("R",Inv)).Append(',')
                .Append(q.z.ToString("R",Inv)).Append(',').Append(q.w.ToString("R",Inv));
        }
        return b.ToString();
    }
    string DrumRotations()
    {
        if (drums == null) return "unavailable";
        var b = new StringBuilder();
        for (int w = 0; w < 4; w++) for (int p = 0; p < 2; p++)
        {
            if (b.Length != 0) b.Append(';');
            if (drums[w,p] == null) { b.Append("missing"); continue; }
            Quaternion q = drums[w,p].localRotation;
            b.Append(q.x.ToString("R",Inv)).Append(',').Append(q.y.ToString("R",Inv)).Append(',')
                .Append(q.z.ToString("R",Inv)).Append(',').Append(q.w.ToString("R",Inv));
        }
        return b.ToString();
    }
    string ProtectedHash(out int count)
    {
        count = 0;
        if (car == null) return "unavailable";
        var parts = new List<string>();
        foreach (Renderer r in car.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.gameObject.activeInHierarchy) continue;
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null) continue;
                string n = (r.name + " " + m.name).ToLowerInvariant();
                if (!(n.Contains("interior") || n.Contains("tire") || n.Contains("tyre") || n.Contains("glass") || n.Contains("lights"))) continue;
                string prop = m.HasProperty("baseColorFactor") ? "baseColorFactor" : m.HasProperty("_BaseColor") ? "_BaseColor" : m.HasProperty("_Color") ? "_Color" : null;
                if (prop == null) continue;
                Color c = m.GetColor(prop);
                parts.Add(r.name + "|" + m.name + "|" + c.r.ToString("R",Inv) + "," + c.g.ToString("R",Inv) + "," + c.b.ToString("R",Inv) + "," + c.a.ToString("R",Inv));
            }
        }
        parts.Sort(StringComparer.Ordinal); count = parts.Count;
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", parts)))).Replace("-", "");
    }
    void Log(string kind, string detail, Event gui = null)
    {
        if (events == null) return;
        var e = new EventRecord { kind = kind, detail = detail, model = model, time = Time.realtimeSinceStartupAsDouble,
            frame = Time.frameCount, carId = car != null ? car.gameObject.GetEntityId().ToString() : "",
            focused = Application.isFocused, width = Screen.width, height = Screen.height,
            mouseX = Input.mousePosition.x, mouseY = Input.mousePosition.y, scroll = Input.mouseScrollDelta.y,
            category = shop != null ? shop.ShopCategoryIndex : -1, station = shop != null ? shop.WorkshopStationIndex : -1,
            shopOpen = shop != null && shop.ShopOpen, transitioning = shop != null && shop.WorkshopTransitioning,
            dynoActive = shop != null && shop.Dyno != null && shop.Dyno.IsActive };
        if (body != null) { e.x=body.position.x; e.y=body.position.y; e.z=body.position.z; }
        Camera camera = Camera.main;
        if (camera != null)
        {
            e.cameraAvailable = true;
            Vector3 p = camera.transform.position;
            Quaternion q = camera.transform.rotation;
            e.cameraX=p.x; e.cameraY=p.y; e.cameraZ=p.z;
            e.cameraQx=q.x; e.cameraQy=q.y; e.cameraQz=q.z; e.cameraQw=q.w; e.cameraFov=camera.fieldOfView;
        }
        if (shop != null && TargetYaw != null && TargetPitch != null && TargetDistance != null &&
            TargetYaw.FieldType == typeof(float) && TargetPitch.FieldType == typeof(float) && TargetDistance.FieldType == typeof(float))
        {
            e.cameraTargetsAvailable = true;
            e.targetYaw=(float)TargetYaw.GetValue(shop);
            e.targetPitch=(float)TargetPitch.GetValue(shop);
            e.targetDistance=(float)TargetDistance.GetValue(shop);
        }
        if (gui != null)
        {
            e.guiEvent = true; e.guiButton = gui.button;
            e.guiX = gui.mousePosition.x; e.guiY = gui.mousePosition.y;
            e.guiDeltaX = gui.delta.x; e.guiDeltaY = gui.delta.y;
        }
        if (shop != null && shop.Dyno != null)
        { e.speedMps=shop.WorkshopDynoSpeed; e.rpm=shop.Dyno.EngineRpm; e.torqueNm=shop.Dyno.EngineTorqueNm; e.powerPS=shop.Dyno.EnginePowerPS; }
        if (stations != null) e.rollerDegrees=stations.RollerTravelDegrees;
        if (kind == "state" || kind == "setup" || kind == "screenshot")
        {
            e.levels=Levels(false); e.savedLevels=Levels(true); e.protectedMaterialSha256=ProtectedHash(out e.protectedMaterials);
        }
        if (kind == "motion" || kind == "motion_capture") { e.wheelRotations=WheelRotations(); e.drumRotations=DrumRotations(); }
        events.WriteLine(JsonUtility.ToJson(e));
        if (ready && !string.IsNullOrEmpty(originalCarId) && e.carId != originalCarId) Debug.LogError("WORKSHOP44 QA: original car identity changed");
    }
    void Screenshot()
    {
        if (Screen.width != 1920 || Screen.height != 1080) { Log("screenshot", "refused: actual resolution is not 1920x1080"); return; }
        string path = Path.Combine(output, "screen-" + (++screenshotNumber).ToString("D3",Inv) + ".png");
        if (File.Exists(path)) { Log("screenshot", "refused existing file " + path); return; }
        Log("screenshot", "requested " + path + "; verify image dimensions after player exit");
        pendingScreenshots.Add(path);
        ScreenCapture.CaptureScreenshot(path);
    }
    IEnumerator CaptureMotionSeries(int series)
    {
        motionCaptureRunning = true;
        var end = new WaitForEndOfFrame();
        int next = 0;
        for (int relativeFrame = 0; relativeFrame <= MotionCaptureFrames[MotionCaptureFrames.Length-1]; relativeFrame++)
        {
            yield return end;
            if (measuring)
            {
                Log("motion_capture", "series " + series + " stopped before capture because a performance segment started");
                break;
            }
            if (relativeFrame != MotionCaptureFrames[next]) continue;
            string path = Path.Combine(output, "motion-" + series.ToString("D3",Inv) + "-f" + relativeFrame.ToString("D2",Inv) + ".png");
            if (Screen.width != 1920 || Screen.height != 1080 || File.Exists(path))
            {
                Log("error", "motion capture refused, existing file or non-1080p: " + path);
                break;
            }
            // The state event and texture are sampled at the same EndOfFrame.
            // Unlike deferred CaptureScreenshot, this synchronously reads this
            // exact rendered frame, including the real UI.
            Log("motion_capture", "series=" + series + "; relativeFrame=" + relativeFrame + "; capture=" + path + "; same EndOfFrame as this event");
            pendingScreenshots.Add(path);
            Texture2D texture = null;
            try
            {
                texture = ScreenCapture.CaptureScreenshotAsTexture();
                if (texture == null || texture.width != 1920 || texture.height != 1080)
                    throw new InvalidOperationException("Motion screenshot is not 1920x1080.");
                byte[] png = texture.EncodeToPNG();
                using (var file = new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) file.Write(png,0,png.Length);
            }
            catch (Exception e) { Debug.LogException(e); Log("error", "motion capture failed: " + e.Message); }
            finally { if (texture != null) Destroy(texture); }
            next++;
            if (next >= MotionCaptureFrames.Length) break;
        }
        motionCaptureRunning = false;
    }
    IEnumerator QuitAfterScreenshots()
    {
        double deadline = Time.realtimeSinceStartupAsDouble + 10.0;
        while ((motionCaptureRunning || pendingScreenshots.Count > 0) && Time.realtimeSinceStartupAsDouble < deadline)
        {
            for (int i = pendingScreenshots.Count - 1; i >= 0; i--)
                if (Finished1080Png(pendingScreenshots[i]))
                { Log("screenshot", "completed 1920x1080 PNG " + pendingScreenshots[i]); pendingScreenshots.RemoveAt(i); }
            if (motionCaptureRunning || pendingScreenshots.Count > 0) yield return null;
        }
        if (motionCaptureRunning || pendingScreenshots.Count > 0)
        {
            Log("error", "pending/invalid screenshots after timeout: " + string.Join(";", pendingScreenshots));
            Application.Quit(1);
        }
        else Application.Quit(0);
    }
    static bool Finished1080Png(string path)
    {
        try
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                byte[] header = new byte[24];
                if (file.Read(header,0,header.Length) != header.Length) return false;
                byte[] magic = { 137,80,78,71,13,10,26,10 };
                for (int i = 0; i < magic.Length; i++) if (header[i] != magic[i]) return false;
                int width = (header[16]<<24)|(header[17]<<16)|(header[18]<<8)|header[19];
                int height = (header[20]<<24)|(header[21]<<16)|(header[22]<<8)|header[23];
                return width == 1920 && height == 1080;
            }
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
    void StartSegment()
    {
        frames.Clear(); excludedFrames=0; previousTiming=0; focusLost=false;
        segmentNumber++; segmentInitialCategory=shop.ShopCategoryIndex; segmentInitialStation=shop.WorkshopStationIndex;
        segmentName="segment-" + segmentNumber.ToString("D3",Inv);
        if (File.Exists(Path.Combine(output,segmentName+".json")) || File.Exists(Path.Combine(output,segmentName+".csv")))
        { Log("segment", "refused existing output " + segmentName); return; }
        segmentStart=previousFrame=Time.realtimeSinceStartupAsDouble; measuring=true;
        Log("segment", segmentName + " started; five-second warmup; F9 stops");
    }
    IEnumerator CaptureFrames()
    {
        var end = new WaitForEndOfFrame();
        while (!shutdown)
        {
            yield return end;
            if (!measuring) continue;
            double now = Time.realtimeSinceStartupAsDouble, interval = (now-previousFrame)*1000.0;
            previousFrame=now;
            if (now-segmentStart < 5 || !Application.isFocused || focusLost || interval<=0 || interval>=2000)
            { excludedFrames++; focusLost=false; continue; }
            var f = new Frame { seconds=now-segmentStart, intervalMs=interval, category=shop.ShopCategoryIndex,
                station=shop.WorkshopStationIndex, transitioning=shop.WorkshopTransitioning, allocatedBytes=Profiler.GetTotalAllocatedMemoryLong(),
                reservedBytes=Profiler.GetTotalReservedMemoryLong(), graphicsDriverBytes=Profiler.GetAllocatedMemoryForGraphicsDriver() };
            if (FrameTimingManager.IsFeatureEnabled())
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].frameStartTimestamp!=0 && timing[0].frameStartTimestamp!=previousTiming)
                {
                    previousTiming=timing[0].frameStartTimestamp;
                    f.cpuMainMs=timing[0].cpuMainThreadFrameTime; f.gpuMs=timing[0].gpuFrameTime;
                    f.cpuAvailable=Positive(f.cpuMainMs); f.gpuAvailable=Positive(f.gpuMs);
                }
            }
            frames.Add(f);
            if (frames.Count >= MaxFrames) { Log("segment", "sample cap reached; ending segment"); StopSegment(); }
        }
    }
    static bool Positive(double x) => x>0 && !double.IsNaN(x) && !double.IsInfinity(x);
    static double Percentile(List<double> list, double p)
    { if (list.Count==0) return -1; list.Sort(); return list[Mathf.Clamp((int)Math.Ceiling(list.Count*p)-1,0,list.Count-1)]; }
    void StopSegment()
    {
        if (!measuring) return;
        measuring=false;
        string csvName=segmentName+".csv", jsonName=segmentName+".json";
        var s = new Summary { context="instrumented player; five-second warmup; focused frames; CPU/GPU timings are delayed, unavailable is -1; not an uninstrumented benchmark",
            model=model, segment=segmentName, width=Screen.width, height=Screen.height, vsync=QualitySettings.vSyncCount,
            targetFps=Application.targetFrameRate, frames=frames.Count, excluded=excludedFrames, warmupSeconds=5,
            initialCategory=segmentInitialCategory, initialStation=segmentInitialStation,
            featureEnabled=FrameTimingManager.IsFeatureEnabled(), frameCsv=csvName };
        var intervals=new List<double>(); var cpus=new List<double>(); var gpus=new List<double>(); double total=0; int slow=0;
        try
        {
            using (var writer=new StreamWriter(new FileStream(Path.Combine(output,csvName),FileMode.CreateNew,FileAccess.Write),new UTF8Encoding(false)))
            {
                writer.WriteLine("seconds,frame_interval_ms,cpu_main_ms,gpu_ms,category,station,transitioning,allocated_bytes,reserved_bytes,graphics_driver_bytes");
                foreach(var f in frames)
                {
                    intervals.Add(f.intervalMs); total+=f.intervalMs; if(f.intervalMs>1000.0/60.0) slow++;
                    if(f.cpuAvailable) cpus.Add(f.cpuMainMs); if(f.gpuAvailable) gpus.Add(f.gpuMs);
                    if(f.category!=segmentInitialCategory || f.station!=segmentInitialStation) s.changedStageFrames++;
                    if(f.transitioning) s.transitionFrames++;
                    s.peakAllocatedBytes=Math.Max(s.peakAllocatedBytes,f.allocatedBytes);
                    s.peakReservedBytes=Math.Max(s.peakReservedBytes,f.reservedBytes);
                    s.peakGraphicsDriverBytes=Math.Max(s.peakGraphicsDriverBytes,f.graphicsDriverBytes);
                    writer.WriteLine(f.seconds.ToString("R",Inv)+","+f.intervalMs.ToString("R",Inv)+","+
                        (f.cpuAvailable?f.cpuMainMs.ToString("R",Inv):"")+","+(f.gpuAvailable?f.gpuMs.ToString("R",Inv):"")+","+
                        f.category+","+f.station+","+(f.transitioning?"true":"false")+","+f.allocatedBytes+","+f.reservedBytes+","+f.graphicsDriverBytes);
                }
            }
            s.cpuSamples=cpus.Count; s.gpuSamples=gpus.Count;
            s.timingAvailability="CPU="+(cpus.Count>0?"available":"unavailable")+"; GPU="+(gpus.Count>0?"available":"unavailable");
            s.meanFps=total>0?frames.Count*1000.0/total:-1; s.over1667Fraction=frames.Count>0?(double)slow/frames.Count:-1;
            s.p50Ms=Percentile(intervals,.5); s.p95Ms=Percentile(intervals,.95); s.p99Ms=Percentile(intervals,.99);
            s.cpuP50Ms=Percentile(cpus,.5); s.cpuP95Ms=Percentile(cpus,.95);
            s.gpuP50Ms=Percentile(gpus,.5); s.gpuP95Ms=Percentile(gpus,.95);
            using (var writer=new StreamWriter(new FileStream(Path.Combine(output,jsonName),FileMode.CreateNew,FileAccess.Write),new UTF8Encoding(false)))
                writer.Write(JsonUtility.ToJson(s,true));
            Log("segment", segmentName+" stopped; samples="+frames.Count+"; "+s.timingAvailability+"; state-change frames="+s.changedStageFrames);
        }
        catch (Exception e) { Debug.LogException(e); Log("error", "cannot write segment: "+e.Message); }
    }
    void OnApplicationQuit() { Shutdown(); }
    void OnDestroy() { Shutdown(); }
    void Shutdown()
    {
        if (shutdown) return;
        if (measuring) StopSegment();
        Log("shutdown", "orderly observer cleanup"); shutdown=true;
        if (events != null) { events.Dispose(); events=null; }
    }
}
#endif
