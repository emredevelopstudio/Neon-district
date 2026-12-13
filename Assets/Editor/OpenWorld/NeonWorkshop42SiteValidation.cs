#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

[InitializeOnLoad]
public static class NeonWorkshop42SiteValidation
{
    const string Running = "NeonWorkshop42SiteValidation.Running";
    const string Graphics = "NeonWorkshop42SiteValidation.Graphics";
    static NeonWorkshop42SiteValidation()
    {
        EditorApplication.playModeStateChanged += Changed;
        EditorApplication.quitting += Cleanup;
    }
    public static void RunLogic() { Run(false); }
    public static void RunGraphics() { Run(true); }
    public static bool Capture => SessionState.GetBool(Graphics, false);
    static void Run(bool graphics)
    {
        if (SessionState.GetBool(Running, false)) Cleanup();
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("Another isolated test is active.");
        if (graphics && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new InvalidOperationException("Graphics validation requires a graphics device.");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true); SessionState.SetBool(Graphics, graphics);
        try
        {
            if(graphics) typeof(NeonWorkshop40Validation).GetMethod("SetGameViewResolution",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }
    static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Workshop 4.2 site validation").AddComponent<NeonWorkshop42SiteValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        if (!SessionState.GetBool(Running, false)) return;
        if(Capture) typeof(NeonWorkshop40Validation).GetMethod("RestoreGameViewResolution",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        SessionState.SetBool(Running, false); SessionState.SetBool(Graphics, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonWorkshop42SiteValidationRunner : MonoBehaviour
{
    [Serializable] sealed class Sample
    {
        public string stage;
        public double editorFrameIntervalMs, cpuFrameMs, gpuFrameMs;
        public bool cpuAvailable, gpuAvailable, transitioning;
        public long allocatedBytes, reservedBytes;
    }
    [Serializable] sealed class Report
    {
        public string context, result, details;
        public float plotWidth, plotDepth, hallWidth, hallDepth, wallHeight;
        public int roadMapIntersections, roadRayHits, buildingHits, gateRayHits;
        public List<Sample> samples = new List<Sample>();
    }
    readonly Report report = new Report { context = "Unity Editor play mode; frame timing samples may be delayed; injected dyno throttle; not a player benchmark" };
    readonly Stopwatch clock = Stopwatch.StartNew();
    double lastFrameMs;
    bool sampling, done, nightSaved, originalNight;
    float originalTimeScale;
    NeonCityLighting lighting;
    NeonTuningWorkshop workshop;
    NeonWorkshopStations stations;
    VehicleTuning shop;
    PrototypeCarController car;
    Rigidbody body;
    string stage;
    string stamp;

    IEnumerator Start()
    {
        originalTimeScale = Time.timeScale;
        stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
        StartCoroutine(Watchdog());
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        shop = car != null ? car.GetComponent<VehicleTuning>() : null;
        workshop = FindFirstObjectByType<NeonTuningWorkshop>();
        stations = workshop != null ? workshop.GetComponent<NeonWorkshopStations>() : null;
        lighting = FindFirstObjectByType<NeonCityLighting>();
        if (body == null || shop == null || workshop == null || stations == null || !stations.StationsReady || lighting == null)
        { Finish(false, "missing car, workshop, lighting, station or dyno"); yield break; }
        originalNight = lighting.IsNight; nightSaved = true;
        var plot = FindChildCollider("Workshop forecourt");
        var floor = FindChildCollider("Workshop floor");
        var wall = FindChildCollider("Workshop rear wall");
        if (plot == null || floor == null || wall == null)
        { Finish(false, "site, hall or wall collider missing"); yield break; }
        Bounds p = plot.bounds, h = floor.bounds;
        report.plotWidth = p.size.x; report.plotDepth = p.size.z;
        report.hallWidth = h.size.x; report.hallDepth = h.size.z; report.wallHeight = wall.bounds.size.y;
        if (Mathf.Abs(p.size.x - 85f) > .1f || Mathf.Abs(p.size.z - 75f) > .1f ||
            Mathf.Abs(h.size.x - 60f) > .1f || Mathf.Abs(h.size.z - 45f) > .1f || Mathf.Abs(wall.bounds.size.y - 7.5f) > .1f)
        { Finish(false, "collider dimensions differ from expected 85x75 plot / 60x45 hall / 7.5m walls"); yield break; }
        Rect site = Rect.MinMaxRect(p.min.x, p.min.z, p.max.x, p.max.z);
        foreach (Rect road in NeonOpenWorldRoads.GetMapRoadSurfaces())
            if (site.Overlaps(road)) report.roadMapIntersections++;
        for (float x = p.min.x + 1f; x < p.max.x; x += 5f)
            for (float z = p.min.z + 1f; z < p.max.z; z += 5f)
                foreach (var hit in Physics.RaycastAll(new Vector3(x, 20f, z), Vector3.down, 25f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    if (hit.collider != null && !hit.collider.transform.IsChildOf(workshop.transform) && IsRoad(hit.collider.transform))
                    { report.roadRayHits++; Debug.LogWarning("WORKSHOP42 SITE road ray " + hit.collider.name + " at " + hit.point); }
        // Ignore giant aggregate bounds rather than treating bounding-box overlap
        // as a physical collision. OverlapBox's mesh narrow phase is authoritative.
        var hallCentre = new Vector3(h.center.x, 3f, h.center.z);
        var half = new Vector3(h.extents.x - .3f, 2.8f, h.extents.z - .3f);
        foreach (Collider hit in Physics.OverlapBox(hallCentre, half, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit == null || hit.transform.IsChildOf(workshop.transform) || hit.transform.IsChildOf(car.transform) || IsRoad(hit.transform)) continue;
            string ancestry = Ancestry(hit.transform).ToLowerInvariant();
            if (ancestry.Contains("terrain") || ancestry.Contains("ground")) continue;
            if (ancestry.Contains("building") || ancestry.Contains("city blocks") || ancestry.Contains("villa"))
            { report.buildingHits++; Debug.LogWarning("WORKSHOP42 SITE foreign collider " + ancestry + " bounds=" + hit.bounds); }
        }
        // Move only to set up the static gate approach; no driving is claimed.
        body.isKinematic = true; body.position = new Vector3(-30f, .85f, -90f);
        body.transform.SetPositionAndRotation(body.position, Quaternion.identity); Physics.SyncTransforms();
        float deadline = Time.realtimeSinceStartup + 5f;
        while (workshop.GateOpenFraction < .99f && Time.realtimeSinceStartup < deadline) yield return null;
        if (workshop.GateOpenFraction < .99f) { Finish(false, "gate did not open on approach"); yield break; }
        for (float z = -95.5f; z <= -84.5f; z += 1f)
            foreach (var hit in Physics.RaycastAll(new Vector3(-30f, 1.2f, z), Vector3.left, 20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == null || hit.collider.transform.IsChildOf(car.transform)) continue;
                report.gateRayHits++;
                Debug.LogWarning("WORKSHOP42 SITE obstructed gate ray z=" + z + " " + Ancestry(hit.collider.transform) + " at " + hit.point);
            }
        if (report.roadMapIntersections > 0 || report.roadRayHits > 0 || report.buildingHits > 0 || report.gateRayHits > 0)
        { Finish(false, "site overlap or entrance obstruction; see counts and log"); yield break; }
        if (NeonWorkshop42SiteValidation.Capture)
        {
            for (int night = 0; night < 2; night++)
            {
                lighting.SetNight(night != 0);
                yield return null; yield return null;
                string suffix = night == 0 ? "Tag" : "Nacht";
                if (!Render("Aussen-" + suffix, new Vector3(-15f, 11f, -65f), new Vector3(-57f, 3f, -95f)) ||
                    !Render("Innen-" + suffix, new Vector3(-42f, 5.2f, -89f), new Vector3(-70f, 2f, -103f)))
                { Finish(false, "day/night camera render failed"); yield break; }
            }
        }
        lighting.SetNight(originalNight);
        body.position = NeonTuningWorkshop.BayCenter + Vector3.up * .75f;
        body.rotation = Quaternion.identity; body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
        if (!shop.TryOpenShop()) { Finish(false, "could not open shop for profiling"); yield break; }
        yield return WaitForStation();
        if (shop.WorkshopTransitioning) { Finish(false, "initial station timed out"); yield break; }
        yield return Measure("standstill", 120, false);
        shop.PreviewWorkshopCategory(2);
        yield return Measure("station-transition", 120, false);
        yield return WaitForStation();
        if (shop.WorkshopTransitioning) { Finish(false, "lift transition timed out"); yield break; }
        shop.PreviewWorkshopCategory(1);
        yield return WaitForStation();
        if (shop.WorkshopTransitioning) { Finish(false, "dyno transition timed out"); yield break; }
        shop.StartDynoRun();
        if (shop.Dyno == null || !shop.Dyno.IsActive) { Finish(false, "dyno did not start"); yield break; }
        yield return Measure("dyno-injected-throttle", 120, true);
        shop.StopDynoRun(true);
        shop.SetWorkshopValidationThrottle(null);
        shop.RequestWorkshopClose(false);
        deadline = Time.realtimeSinceStartup + 15f;
        while (shop.ShopOpen && Time.realtimeSinceStartup < deadline) yield return null;
        if (shop.ShopOpen) { Finish(false, "shop did not close after profiling"); yield break; }
        Finish(true, "collider measurements, map and sampled road ray checks, building overlaps, gate passage; day/night camera renders if graphics; 120-frame editor samples per stage");
    }

    Collider FindChildCollider(string name)
    {
        foreach (var c in workshop.GetComponentsInChildren<Collider>(true)) if (c.name == name) return c;
        return null;
    }
    static string Ancestry(Transform t)
    {
        var s = new StringBuilder();
        while (t != null) { s.Append(t.name).Append('/'); t = t.parent; }
        return s.ToString();
    }
    static bool IsRoad(Transform t)
    {
        string path = Ancestry(t).ToLowerInvariant();
        return path.Contains("roads ") || path.Contains("road surface") || path.Contains("street surface");
    }
    IEnumerator WaitForStation()
    {
        float deadline = Time.realtimeSinceStartup + 15f;
        yield return null;
        while (shop.WorkshopTransitioning && Time.realtimeSinceStartup < deadline) yield return null;
    }
    IEnumerator Measure(string label, int count, bool injectDyno)
    {
        stage = label;
        shop.SetWorkshopValidationThrottle(injectDyno ? (float?)1f : null);
        for (int i = 0; i < 30; i++) yield return null;
        sampling = true; lastFrameMs = clock.Elapsed.TotalMilliseconds;
        int start = report.samples.Count;
        while (report.samples.Count - start < count)
        {
            if (NeonWorkshop42SiteValidation.Capture) FrameTimingManager.CaptureFrameTimings();
            yield return null;
        }
        sampling = false;
        shop.SetWorkshopValidationThrottle(null);
        LogStatistics(label, start, report.samples.Count);
    }
    void LateUpdate()
    {
        if (!sampling) return;
        double now = clock.Elapsed.TotalMilliseconds;
        var s = new Sample { stage = stage, editorFrameIntervalMs = now - lastFrameMs,
            transitioning = shop != null && shop.WorkshopTransitioning,
            allocatedBytes = Profiler.GetTotalAllocatedMemoryLong(), reservedBytes = Profiler.GetTotalReservedMemoryLong() };
        lastFrameMs = now;
        if (NeonWorkshop42SiteValidation.Capture)
        {
            var timing = new FrameTiming[1];
            if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
            {
                s.cpuFrameMs = timing[0].cpuFrameTime; s.gpuFrameMs = timing[0].gpuFrameTime;
                s.cpuAvailable = s.cpuFrameMs > 0; s.gpuAvailable = s.gpuFrameMs > 0;
            }
        }
        report.samples.Add(s);
    }
    void LogStatistics(string name, int start, int end)
    {
        var cpu = new List<double>(); var gpu = new List<double>(); var intervals = new List<double>(); int transitions = 0;
        for (int i = start; i < end; i++)
        {
            var s = report.samples[i]; intervals.Add(s.editorFrameIntervalMs);
            if (s.cpuAvailable) cpu.Add(s.cpuFrameMs); if (s.gpuAvailable) gpu.Add(s.gpuFrameMs);
            if (s.transitioning) transitions++;
        }
        Debug.Log("WORKSHOP42 SITE PERF " + name + " samples=" + (end-start) + " transitioning=" + transitions +
            " editorFrameIntervalMs=" + Percentiles(intervals) + " cpuFrameMs=" + Percentiles(cpu) +
            " gpuFrameMs=" + Percentiles(gpu) + "; editor samples, not a player benchmark");
    }
    static string Percentiles(List<double> values)
    {
        if (values.Count == 0) return "unavailable";
        values.Sort(); return "n=" + values.Count + " p50=" + values[(values.Count-1)/2].ToString("F2", System.Globalization.CultureInfo.InvariantCulture) +
            " p95=" + values[(int)((values.Count-1)*.95f)].ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
    }
    bool Render(string name, Vector3 location, Vector3 target)
    {
        var main = Camera.main; if (main == null) return false;
        var camera = new GameObject("Temporary site camera").AddComponent<Camera>();
        camera.CopyFrom(main); camera.enabled = false; camera.transform.position = location; camera.transform.LookAt(target);
        string path = Path.GetFullPath("Projektmaterial/Vorschauen/Werkstatt42-Site-" + name + "-" + stamp + ".png");
        if (File.Exists(path)) { Destroy(camera.gameObject); return false; }
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        RenderTexture previous = RenderTexture.active; var rt = new RenderTexture(1920,1080,24);
        var image = new Texture2D(1920,1080,TextureFormat.RGB24,false);
        try
        {
            camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
            image.ReadPixels(new Rect(0,0,1920,1080),0,0); image.Apply();
            File.WriteAllBytes(path,image.EncodeToPNG()); Debug.Log("WORKSHOP42 SITE CAMERA (NO UI) " + path); return true;
        }
        catch (Exception ex) { Debug.LogException(ex); return false; }
        finally { camera.targetTexture = null; RenderTexture.active = previous; Destroy(image); rt.Release(); Destroy(rt); Destroy(camera.gameObject); }
    }
    IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(180f); if (!done) Finish(false, "timeout"); }
    void Finish(bool pass, string detail)
    {
        if (done) return; done = true; sampling = false;
        if (nightSaved && lighting != null) lighting.SetNight(originalNight);
        Time.timeScale = originalTimeScale;
        report.result = pass ? "PASS" : "FAIL"; report.details = detail;
        string path = Path.GetFullPath("Projektmaterial/Werkstatt42-Site-" + stamp + ".json");
        try
        {
            if (File.Exists(path)) { Debug.LogError("Refusing to overwrite report " + path); pass = false; }
            else { File.WriteAllText(path, JsonUtility.ToJson(report,true)); Debug.Log("WORKSHOP42 SITE REPORT " + path); }
        }
        catch (Exception ex) { Debug.LogException(ex); pass = false; }
        Debug.Log("WORKSHOP42 SITE " + (pass ? "PASS: " : "FAIL: ") + detail);
        NeonWorkshop42SiteValidation.Cleanup(); EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
