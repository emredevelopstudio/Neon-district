using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Explicit diagnostic player run. No save writes; no scene/world asset changes.
public sealed class NeonF82FocusedWindowsQa : MonoBehaviour
{
    const string Flag = "-neon-f82-focus-qa";
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] public sealed class Sample
    {
        public string condition; public int frames; public float seconds, fps, medianMs, p95Ms, p99Ms, cpuMainMs, cpuRenderMs, gpuMs, drawCalls, setPass, triangles;
        public int timingFrames, gpuFrames; public bool drawCounterAvailable, setPassCounterAvailable;
        public bool focusedEntireSample; public int restartedForFocus;
    }
    [Serializable] public sealed class Result
    {
        public bool passed, referencePhase1, nativeImagesNonblack, saveProtected;
        public bool performanceSkipped;
        public string error, unity, buildGuid, gpu, driver, api, processor;
        public int width, height, quality, batchSources, batches, releasedBatches;
        public float renderScale; public long[] lodTriangles;
        public List<Sample> samples = new List<Sample>();
    }
    Result result = new Result();
    string folder;
    bool done;
    float deadline;
    PrototypeCarController car;
    Rigidbody body;
    Camera view;
    NeonCityLighting city;
    NeonVehicleLightingSystem lights;
    NeonF82GraphicsLod lod;
    NeonF82Phase2Batch batch;
    PrototypeFollowCamera follow;
    readonly FrameTiming[] timing = new FrameTiming[1];
    readonly StringBuilder cameras = new StringBuilder("image;eyeX;eyeY;eyeZ;lookX;lookY;lookZ;fov\n");
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor) return;
        var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, Flag);
        if (at < 0 || at + 1 >= args.Length) return;
        var qa = new GameObject("F82 Phase2 isolated native benchmark").AddComponent<NeonF82FocusedWindowsQa>(); qa.folder = Path.GetFullPath(args[at + 1]);
    }
    void Update() { if (!done && deadline > 0 && Time.realtimeSinceStartup > deadline) Finish(false, "Native benchmark deadline"); }
    IEnumerator Start()
    {
        Directory.CreateDirectory(folder); Application.runInBackground = true; deadline = Time.realtimeSinceStartup + 1200;
        var stack = new Stack<IEnumerator>(); stack.Push(Check());
        while (stack.Count > 0 && !done)
        {
            object current;
            try { if (!stack.Peek().MoveNext()) { stack.Pop(); continue; } current = stack.Peek().Current; if (current is IEnumerator child) { stack.Push(child); continue; } }
            catch (Exception e) { Finish(false, e.ToString()); yield break; }
            yield return current;
        }
        if (!done) Finish(true, "Native 1080p images and timed conditions complete");
    }
    IEnumerator Check()
    {
        Require(NeonSaveSystem.IsDiagnosticRun && NeonAudioOutput.TestMuted, "Save/audio isolation missing"); result.saveProtected = true;
        for (int i = 0; i < 10; i++) yield return null;
        QualitySettings.SetQualityLevel(5, true); NeonGraphicsQuality.Apply(5); NeonGraphicsQuality.ApplyFrameLimit(-1, false);
        if (UniversalRenderPipeline.asset != null) UniversalRenderPipeline.asset.renderScale = 1;
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed); Time.timeScale = 1;
        NeonWeatherSettings.SetRain(false); NeonWeatherSettings.SetFog(false); NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Off);
        car = FindAnyObjectByType<PrototypeCarController>(); Require(car != null, "Car missing");
        var select = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden);
        Require((bool)select.Invoke(car.GetComponent<VillaVehicleSelection>(), new object[] { "bmw_m4_f82", false }), "F82 selection failed");
        body = car.GetComponent<Rigidbody>(); body.isKinematic = true; car.ClearDriverInput();
        var model = car.transform.Find("Selected car - bmw_m4_f82"); lod = model.GetComponent<NeonF82GraphicsLod>();
        Require(lod != null && lod.Ready, "LOD failed"); lod.ForceForValidation(0); batch = model.GetComponent<NeonF82Phase2Batch>();
        follow = FindAnyObjectByType<PrototypeFollowCamera>(); follow.enabled = false; view = follow.GetComponent<Camera>(); view.enabled = true;
        city = FindAnyObjectByType<NeonCityLighting>(); lights = car.GetComponent<NeonVehicleLightingSystem>();
        result.referencePhase1 = NeonF82GraphicsLod.Phase1Reference; result.unity = Application.unityVersion; result.buildGuid = Application.buildGUID;
        result.gpu = SystemInfo.graphicsDeviceName; result.driver = SystemInfo.graphicsDeviceVersion; result.api = SystemInfo.graphicsDeviceType.ToString(); result.processor = SystemInfo.processorType;
        result.quality = QualitySettings.GetQualityLevel(); result.renderScale = UniversalRenderPipeline.asset.renderScale;
        result.lodTriangles = new[] { lod.TriangleCount(0), lod.TriangleCount(1), lod.TriangleCount(2) };
        yield return Place(new Vector3(3.5f, NeonOpenWorldRoads.RoadHeight + .82f, 1220), Quaternion.identity);
        // Production shader/vehicle warm-up may recreate the selected visual.
        // Rebind the active rig after loading rather than holding the destroyed
        // pre-warm-up instance. Never alter the loader or its vehicle restore.
        for(int settled=0;settled<6;settled++)yield return null;
        model = CurrentModel();
        result.lodTriangles = new[] { lod.TriangleCount(0), lod.TriangleCount(1), lod.TriangleCount(2) };
        Require(model.GetComponent<F82DashboardVisuals>()?.Ready == true && model.GetComponent<F82VorsteinerVisuals>() != null, "Dashboard/wheels failed");
        if (!result.referencePhase1) Require(batch != null && batch.Ready && batch.SourceCount > batch.BatchCount, "Batching failed");
        result.batchSources = batch != null ? batch.SourceCount : 0; result.batches = batch != null ? batch.BatchCount : 0;
        city.SetNight(false); lights.ResetForVehicleSelection(); lights.RefreshLights(); yield return Sky();
        SetView("day-front", new Vector3(-3, 1.35f, 4.7f), new Vector3(0, .05f, 0), 45);
        yield return Measure("day-road"); yield return Capture("day-front");
        yield return Photos("day");
        // Separately report the car's render submissions. World objects and
        // full-scene frame rates are measured above/below with the usual mask.
        var layered = new Dictionary<GameObject,int>();
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            if (!layered.ContainsKey(renderer.gameObject)) { layered.Add(renderer.gameObject, renderer.gameObject.layer); renderer.gameObject.layer = 31; }
        int worldMask = view.cullingMask; view.cullingMask = 1 << 31;
        SetView("vehicle-only", new Vector3(-3,1.35f,4.7f),new Vector3(0,.05f,0),45);
        for (int level = 0; level < 3; level++) { lod.ForceForValidation(level); yield return Measure("vehicle-only-LOD" + level); }
        view.cullingMask = worldMask; foreach (var entry in layered) entry.Key.layer = entry.Value; lod.ForceForValidation(0);
        city.SetNight(true); lights.SetControls(false, false, false, true, false); lights.RefreshLights(); yield return Sky();
        SetView("night-front", new Vector3(-3, 1.35f, 4.7f), new Vector3(0, .05f, 0), 45);
        yield return Measure("night-road"); yield return Capture("night-front"); yield return Photos("night");
        layered.Clear();
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            if (!layered.ContainsKey(renderer.gameObject)) { layered.Add(renderer.gameObject,renderer.gameObject.layer); renderer.gameObject.layer=31; }
        worldMask=view.cullingMask;view.cullingMask=1<<31;
        SetView("night-vehicle-only",new Vector3(-3,1.35f,4.7f),new Vector3(0,.05f,0),45);
        yield return Measure("night-vehicle-only-LOD0");
        view.cullingMask=worldMask;foreach(var entry in layered)entry.Key.layer=entry.Value;
        city.SetNight(false);
        var p = NeonPhase5A3Highway.LanePoint(-500, -1, 0); p.y += .82f;
        yield return Place(p, Quaternion.Euler(0, 90, 0)); yield return Sky();
        model = CurrentModel();
        SetView("tunnel-front", new Vector3(2.4f, 1.25f, 3.8f), new Vector3(0, .05f, 0), 45);
        Require(NeonAutobahnScenery.TryTunnel(car.transform.position, out _), "Existing tunnel sample is outside tunnel");
        yield return Measure("existing-tunnel"); yield return Capture("tunnel-front");
        SetView("tunnel-rear", new Vector3(2.4f,1.25f,-3.8f), new Vector3(0,.05f,0),45); yield return Capture("tunnel-rear");
        SetView("tunnel-front-lods", new Vector3(2.4f,1.25f,3.8f),new Vector3(0,.05f,0),45);
        result.releasedBatches = batch != null ? batch.ReleasedCount : 0;
        Require(result.releasedBatches == 0, "An immutable batch unexpectedly relinquished ownership");
        for (int level = 0; level < 3; level++)
        { lod.ForceForValidation(level); yield return null; yield return null; yield return Capture("tunnel-LOD" + level); }
        File.WriteAllText(Path.Combine(folder, "camera-views.csv"), cameras.ToString());
        result.width = Screen.width; result.height = Screen.height;
        Require(result.width == 1920 && result.height == 1080, "Actual framebuffer is not 1920x1080");
        result.nativeImagesNonblack = true;
    }
    IEnumerator Place(Vector3 p, Quaternion rotation)
    {
        body.position = p; body.rotation = rotation; car.transform.SetPositionAndRotation(p, rotation); Physics.SyncTransforms();
        var streamer = FindAnyObjectByType<NeonWorldStreamer>(); streamer.player = car.transform;
        SetView("warmup", new Vector3(-3, 1.35f, 4.7f), new Vector3(0, .05f, 0), 45);
        yield return NeonWorldLoading.Prepare(p, 80);
        Require(NeonWorldLoading.Succeeded && !NeonWorldLoading.IsLoading, "Production world preparation failed: " + NeonWorldLoading.Error);
        Time.timeScale = 1; body.isKinematic = true; view.enabled = true; NeonWorldLoading.DismissCover();
    }
    Transform CurrentModel()
    {
        var current=car.transform.Find("Selected car - bmw_m4_f82");
        Require(current!=null,"Selected F82 missing after production warm-up");
        lod=current.GetComponent<NeonF82GraphicsLod>();batch=current.GetComponent<NeonF82Phase2Batch>();
        Require(lod!=null&&lod.Ready,"LOD missing after production warm-up");lod.ForceForValidation(0);
        return current;
    }
    IEnumerator Sky()
    {
        float until = Time.realtimeSinceStartup + 35;
        do { yield return null; } while (!city.SkyReflectionReady && Time.realtimeSinceStartup < until);
        Require(city.SkyReflectionReady, "Sky reflection not ready");
        for (int i = 0; i < 30; i++) yield return null;
    }
    void SetView(string name, Vector3 eye, Vector3 target, float fov)
    {
        Vector3 p = car.transform.TransformPoint(eye); view.transform.SetPositionAndRotation(p, Quaternion.LookRotation(car.transform.TransformPoint(target) - p)); view.fieldOfView = fov;
        cameras.AppendLine(FormattableString.Invariant($"{name};{eye.x};{eye.y};{eye.z};{target.x};{target.y};{target.z};{fov}"));
    }
    IEnumerator Photos(string prefix)
    {
        string[] names = { "rear", "side", "wheel", "headlight-detail", "taillight-detail", "interior-detail", "seat-detail", "paint-detail" };
        Vector3[] eyes = { new Vector3(3,1.35f,-4.7f), new Vector3(-5.7f,.85f,0), new Vector3(-2.05f,-.12f,2.08f), new Vector3(-1.12f,.06f,2.65f), new Vector3(1.15f,.12f,-2.9f), new Vector3(-.48f,.52f,-.05f), new Vector3(.43f,.26f,.58f), new Vector3(-.45f,.6f,1.5f) };
        Vector3[] targets = { new Vector3(0,.05f,0), new Vector3(0,.05f,0), new Vector3(-.86f,-.38f,1.28f), new Vector3(-.62f,-.12f,1.96f), new Vector3(.6f,-.02f,-2.02f), new Vector3(-.20f,.17f,.46f), new Vector3(-.35f,-.10f,-.38f), new Vector3(0,-.02f,1.4f) };
        float[] fovs = { 45,45,40,34,35,65,65,45 };
        for (int i = 0; i < names.Length; i++) { string name = prefix + "-" + names[i]; SetView(name, eyes[i], targets[i], fovs[i]); yield return Capture(name); }
        SetView(prefix + "-cockpit", follow.DriverEyeLocal, follow.DriverEyeLocal + new Vector3(0,-.5f,8), PrototypeFollowCamera.CockpitFieldOfView); yield return Capture(prefix + "-cockpit");
    }
    IEnumerator Capture(string name)
    {
        for (int i = 0; i < 5; i++) yield return null;
        yield return new WaitForEndOfFrame();
        var image = ScreenCapture.CaptureScreenshotAsTexture(); Require(image != null, "Native screenshot missing");
        try
        {
            var pixels = image.GetPixels32(); int lit = 0; for (int i = 0; i < pixels.Length; i += 101) if (pixels[i].r + pixels[i].g + pixels[i].b > 12) lit++;
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            Require(lit > 300, "Native framebuffer black/suppressed: " + name);
            if (name.StartsWith("tunnel",StringComparison.Ordinal))
            {
                int centreLit = 0;
                for (int y = image.height/5; y < image.height*4/5; y += 11)
                    for (int x = image.width/4; x < image.width*3/4; x += 11)
                    { var p = pixels[y*image.width+x]; if (p.r+p.g+p.b > 45) centreLit++; }
                Require(centreLit > 150,"Tunnel camera obstruction/black centre: " + name);
            }
        }
        finally { Destroy(image); }
    }
    IEnumerator Measure(string condition)
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-f82-graphics-only")>=0)
        {
            result.performanceSkipped=true;
            File.WriteAllText(Path.Combine(folder,"progress.txt"),"GRAPHICS_ONLY "+condition);
            Debug.Log("F82 PHASE2 GRAPHICS-ONLY: no FPS sample claimed for "+condition);
            yield break;
        }
        Debug.Log("F82 PHASE2 WAIT FOCUS " + condition);
        File.WriteAllText(Path.Combine(folder,"progress.txt"),"WAIT_FOCUS " + condition);
        while(!Application.isFocused) yield return null;
        for (int i = 0; i < 60; i++) yield return null;
        while(!Application.isFocused) yield return null;
        Debug.Log("F82 PHASE2 MEASURE " + condition);
        File.WriteAllText(Path.Combine(folder,"progress.txt"),"MEASURE " + condition);
        var s = new Sample { condition = condition }; var frame = new List<float>(); var cpu = new List<float>(); var render = new List<float>(); var gpu = new List<float>();
        var draws = new List<float>(); var passes = new List<float>(); var tris = new List<float>();
        var csv = new StringBuilder("frame;ms;drawCalls;setPass;triangles;cpuMainMs;cpuRenderMs;gpuMs\n");
        using (var dc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
        using (var sp = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count"))
        using (var tc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count"))
        {
            s.drawCounterAvailable = dc.Valid; s.setPassCounterAvailable = sp.Valid; ulong stamp = 0; float began = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - began < 15 || frame.Count < 120)
            {
                yield return null; frame.Add(Time.unscaledDeltaTime * 1000); FrameTimingManager.CaptureFrameTimings();
                if(!Application.isFocused)
                {
                    s.restartedForFocus++; File.WriteAllText(Path.Combine(folder,"progress.txt"),"WAIT_FOCUS " + condition);
                    while(!Application.isFocused)yield return null;
                    for(int warm=0;warm<60;warm++)yield return null;
                    frame.Clear();cpu.Clear();render.Clear();gpu.Clear();draws.Clear();passes.Clear();tris.Clear();
                    csv.Clear();csv.AppendLine("frame;ms;drawCalls;setPass;triangles;cpuMainMs;cpuRenderMs;gpuMs");
                    began=Time.realtimeSinceStartup;stamp=0;
                    File.WriteAllText(Path.Combine(folder,"progress.txt"),"MEASURE " + condition);continue;
                }
                float cm = -1, cr = -1, gm = -1;
                if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].frameStartTimestamp != 0 && timing[0].frameStartTimestamp != stamp)
                {
                    var t = timing[0]; stamp = t.frameStartTimestamp;
                    if (t.cpuMainThreadFrameTime > 0) { cm = (float)t.cpuMainThreadFrameTime; cpu.Add(cm); }
                    if (t.cpuRenderThreadFrameTime > 0) { cr = (float)t.cpuRenderThreadFrameTime; render.Add(cr); }
                    if (t.gpuFrameTime > 0) { gm = (float)t.gpuFrameTime; gpu.Add(gm); }
                }
                float d = dc.Valid ? dc.LastValue : -1, p = sp.Valid ? sp.LastValue : -1, tr = tc.Valid ? tc.LastValue : -1;
                if (d >= 0) draws.Add(d); if (p >= 0) passes.Add(p); if (tr >= 0) tris.Add(tr);
                csv.AppendLine(FormattableString.Invariant($"{frame.Count};{frame[frame.Count-1]};{d};{p};{tr};{cm};{cr};{gm}"));
            }
            s.seconds = Time.realtimeSinceStartup - began;
        }
        s.frames = frame.Count; s.fps = s.frames / s.seconds; s.medianMs = Percentile(frame,.5f); s.p95Ms = Percentile(frame,.95f); s.p99Ms = Percentile(frame,.99f);
        s.focusedEntireSample=true;
        s.cpuMainMs = Percentile(cpu,.5f); s.cpuRenderMs = Percentile(render,.5f); s.gpuMs = Percentile(gpu,.5f); s.drawCalls = Percentile(draws,.5f); s.setPass = Percentile(passes,.5f); s.triangles = Percentile(tris,.5f); s.timingFrames = cpu.Count; s.gpuFrames = gpu.Count;
        result.samples.Add(s); File.WriteAllText(Path.Combine(folder, condition + "-frames.csv"), csv.ToString());
        Debug.Log("F82 PHASE2 MEASURED " + JsonUtility.ToJson(s));
    }
    static float Percentile(List<float> values, float p) { if (values.Count == 0) return -1; values.Sort(); return values[Mathf.Clamp(Mathf.CeilToInt(p*values.Count)-1,0,values.Count-1)]; }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    void Finish(bool success, string detail)
    {
        if (done) return; done = true; result.passed = success; result.error = success ? "" : detail;
        File.WriteAllText(Path.Combine(folder,"result.json"), JsonUtility.ToJson(result,true));
        File.WriteAllText(Path.Combine(folder,"result.txt"), (success ? "PASS " : "FAIL ") + detail);
        Debug.Log("F82 PHASE2 NATIVE " + (success ? "PASS " : "FAIL ") + detail); Application.Quit(success ? 0 : 1);
    }
}
