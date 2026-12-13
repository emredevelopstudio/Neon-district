#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

// Run in batchmode WITHOUT -quit, with -neon-stream-profile. Real car and
// original WheelColliders; one setup placement, no motion injection afterwards.
[InitializeOnLoad]
public static class NeonPhase5A2RegionalDriveValidation
{
    private const string Running = "NeonPhase5A2RegionalDrive.Running";
    private const string Started = "NeonPhase5A2RegionalDrive.Started";
    static NeonPhase5A2RegionalDriveValidation()
    { EditorApplication.playModeStateChanged += State; EditorApplication.update += CheckEntry; }
    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode required.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene; refusing to discard.");
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("Another isolated validation is active.");
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-stream-profile") < 0)
            throw new InvalidOperationException("Run with -neon-stream-profile for chunk build timings.");
        foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
            string source = File.ReadAllText(path);
            if (!Regex.IsMatch(source, @"\bPlayerPrefs\s*\.")) continue;
            if (source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") && !source.Contains("UnityEngine.PlayerPrefs")) continue;
            throw new InvalidOperationException("Unisolated PlayerPrefs in " + path);
        }
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Running, true);
            SessionState.SetFloat(Started, (float)EditorApplication.timeSinceStartup);
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }
    private static void CheckEntry()
    {
        if (SessionState.GetBool(Running, false) && !EditorApplication.isPlaying &&
            EditorApplication.timeSinceStartup - SessionState.GetFloat(Started, 0f) > 120f)
            Finish(false, "timed out entering Playmode");
    }
    private static void State(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP Phase5A2 regional drive").AddComponent<NeonPhase5A2RegionalDriveRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Finish(bool pass, string detail)
    {
        Debug.Log("PHASE5A2 REGIONAL DRIVE " + (pass ? "PASS: " : "FAIL: ") + detail +
            "; automated input; existing controller, Rigidbody and WheelColliders; one setup placement; not keyboard driving");
        Cleanup(); EditorApplication.Exit(pass ? 0 : 1);
    }
    private static void Cleanup()
    {
        Time.timeScale = 1f;
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonPhase5A2RegionalDriveRunner : MonoBehaviour
{
    private struct Point { public Vector3 P; public float S, Speed; }
    private readonly List<Point> path = new List<Point>();
    private readonly List<float> frameMs = new List<float>();
    private readonly List<double> chunkBuildMs = new List<double>();
    private PrototypeCarController car;
    private NeonWorldStreamer streamer;
    private Rigidbody body;
    private RigidbodyConstraints originalConstraints;
    private FieldInfo throttle, steering, brake, handbrake;
    private bool ready, done, oldStart, reachedMountains;
    private Vector3 last;
    private float travelled, progress, maxSpeed, maxError, nextReport = 500f;
    private int segment, steps, grounded, roadSamples, missingRoad, airportSamples, chunkCrossings, peakLoaded;
    private int lastSampledStep = -1;
    private Vector2Int lastCell;
    private double started, nextMemory;
    private long allocatedStart, allocatedPeak, processPeak;
    private float curveEnd;

    private void Append(Vector3 p, float speed)
    {
        if (path.Count > 0 && Vector3.Distance(path[path.Count - 1].P, p) < .01f) return;
        float s = path.Count == 0 ? 0f : path[path.Count - 1].S + Vector3.Distance(path[path.Count - 1].P, p);
        path.Add(new Point { P = p, S = s, Speed = speed });
    }
    private void BuildRoute()
    {
        var road = NeonPhase5A2RegionalRoads.ForChunk(8, 5);
        if (road == null || road.Id != "p5a2:airport") throw new InvalidOperationException("Airport regional road missing.");
        Append(new Vector3(3700f, NeonOpenWorldRoads.RoadHeight, 3.5f), 45f);
        Append(road.Point(0f, 496.5f), 48f);
        for (int i = 1; i <= 128; i++) Append(road.Point(i / 128f, 496.5f), 48f);
        curveEnd = path[path.Count - 1].S;
        Append(new Vector3(3003.5f, NeonOpenWorldRoads.RoadHeight, 3400f), 72f);
        Debug.Log($"PHASE5A2 REGIONAL ROUTE: airport via new curve to mountains; planned={path[path.Count-1].S:F1}m; curveEnd={curveEnd:F1}m; 128 curve samples");
    }
    private IEnumerator Start()
    {
        yield return null;
        car = FindFirstObjectByType<PrototypeCarController>(); streamer = FindFirstObjectByType<NeonWorldStreamer>();
        body = car == null ? null : car.GetComponent<Rigidbody>();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(PrototypeCarController);
        throttle = type.GetField("throttle", flags); steering = type.GetField("steering", flags);
        brake = type.GetField("braking", flags); handbrake = type.GetField("handbraking", flags);
        if (car == null || body == null || streamer == null || !streamer.enabled || streamer.player != car.transform ||
            throttle == null || steering == null || brake == null || handbrake == null)
        { End(false, "missing active streamer, original vehicle or controls"); yield break; }
        try { BuildRoute(); } catch (Exception ex) { End(false, "route setup: " + ex.Message); yield break; }
        Application.logMessageReceived += CaptureStreamBuild;
        originalConstraints = body.constraints; body.constraints = RigidbodyConstraints.FreezeAll;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(3700f, .8f, 3.5f); body.rotation = Quaternion.Euler(0f, -90f, 0f);
        Physics.SyncTransforms(); last = body.position; lastCell = NeonWorldStreamer.Cell(last);
        oldStart = lastCell == new Vector2Int(8, 5);
        started = Time.realtimeSinceStartupAsDouble;
        SetControls(0f, 0f, true);
        Debug.Log("PHASE5A2 REGIONAL SETUP: one placement on old airport road, frozen while airport connector streams.");
        float deadline = Time.realtimeSinceStartup + 120f;
        while (Time.realtimeSinceStartup < deadline && !AirportAt(NeonPhase5A2RegionalRoads.ForChunk(8, 5).Point(.5f, 496.5f))) yield return null;
        if (!AirportAt(NeonPhase5A2RegionalRoads.ForChunk(8, 5).Point(.5f, 496.5f)) || !RoadAt(path[0].P))
        { End(false, "airport or initial legacy road collider did not load"); yield break; }
        Time.timeScale = 1f;
        body.constraints = originalConstraints; body.WakeUp(); ready = true;
        allocatedStart = Profiler.GetTotalAllocatedMemoryLong(); allocatedPeak = allocatedStart;
        processPeak = CurrentWorkingSet(); nextMemory = Time.realtimeSinceStartupAsDouble + 1;
        Debug.Log("PHASE5A2 REGIONAL RELEASE: timeScale=1; fixedDeltaTime=" + Time.fixedDeltaTime + "; no subsequent pose/velocity injection; batch editor measurements are not player GPU FPS.");
    }
    private void CaptureStreamBuild(string condition, string stackTrace, LogType type)
    {
        if (!condition.StartsWith("STREAM PROFILE BUILD:", StringComparison.Ordinal)) return;
        var m = Regex.Match(condition, @"buildMs=([^;]+)");
        if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.CurrentCulture, out double n)) chunkBuildMs.Add(n);
    }
    private static long CurrentWorkingSet()
    { try { using (Process p = Process.GetCurrentProcess()) return p.WorkingSet64; } catch { return 0L; } }
    private void FixedUpdate()
    {
        if (!ready || done || car == null || car.wheels == null) return;
        steps++; int contact = 0;
        foreach (var w in car.wheels) if (w != null && w.collider != null && w.collider.GetGroundHit(out _)) contact++;
        if (contact >= 3) grounded++;
    }
    private static float Dist2(Vector3 a, Vector3 b) { float x = a.x-b.x, z = a.z-b.z; return x*x+z*z; }
    private void LateUpdate()
    {
        if (!ready || done) return;
        float frame = Time.unscaledDeltaTime * 1000f; if (frame > 0f && !float.IsNaN(frame)) frameMs.Add(frame);
        if (streamer != null) peakLoaded = Mathf.Max(peakLoaded, streamer.LoadedCount);
        double now = Time.realtimeSinceStartupAsDouble;
        if (now >= nextMemory)
        {
            allocatedPeak = Math.Max(allocatedPeak, Profiler.GetTotalAllocatedMemoryLong());
            processPeak = Math.Max(processPeak, CurrentWorkingSet()); nextMemory = now + 1;
        }
        Vector3 p = body.position; float delta = Mathf.Sqrt(Dist2(p, last));
        if (delta > 30f) { End(false, "unexpected position jump"); return; }
        travelled += delta; last = p;
        Vector2Int cell = NeonWorldStreamer.Cell(p);
        if (cell != lastCell) { chunkCrossings++; Debug.Log($"PHASE5A2 REGIONAL CELL {lastCell} -> {cell}; pos={p.ToString("F1")}; speed={car.SpeedKmh:F1}"); lastCell = cell; }
        if (p.z >= 3000f) reachedMountains = true;
        int begin = Mathf.Max(0, segment-2), end = Mathf.Min(path.Count-2, segment+18);
        float closest = float.PositiveInfinity, bestS = progress; int best = segment;
        for (int i = begin; i <= end; i++)
        {
            Vector3 a = path[i].P, d = path[i+1].P-a; d.y = 0f;
            float t = d.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(new Vector3(p.x-a.x,0f,p.z-a.z),d)/d.sqrMagnitude) : 0f;
            Vector3 q = a+d*t; float distance = Dist2(p,q), s = Mathf.Lerp(path[i].S,path[i+1].S,t);
            if (s < progress-2f || s > progress+Mathf.Max(5f,delta+3f) || distance >= closest) continue;
            closest = distance; bestS = s; best = i;
        }
        if (float.IsInfinity(closest)) { End(false, "route projection lost"); return; }
        progress = Mathf.Max(progress,bestS); segment = Mathf.Max(segment,best);
        float error = Mathf.Sqrt(closest); maxError = Mathf.Max(maxError,error);
        if (error > 8f) { End(false,"vehicle left road corridor: " + error.ToString("F2")); return; }
        float speed = car.SpeedKmh; maxSpeed = Mathf.Max(maxSpeed,speed);
        float desiredSpeed = path[Mathf.Min(segment+1,path.Count-1)].Speed;
        for (int i=segment+1; i<path.Count && path[i].S<progress+35f; i++) desiredSpeed = Mathf.Min(desiredSpeed,path[i].Speed);
        float look = Mathf.Clamp(speed*.34f,7f,25f), desired = progress+look;
        int ti = segment; while (ti<path.Count-2 && path[ti+1].S<desired) ti++;
        float span = path[ti+1].S-path[ti].S;
        Vector3 target = Vector3.Lerp(path[ti].P,path[ti+1].P,span>.001f ? Mathf.Clamp01((desired-path[ti].S)/span) : 0f);
        Vector3 diff = target-p; diff.y = 0f;
        float heading = Mathf.Atan2(diff.x,diff.z)*Mathf.Rad2Deg;
        float alpha = Mathf.DeltaAngle(body.rotation.eulerAngles.y,heading)*Mathf.Deg2Rad;
        float wheel = Mathf.Atan2(2f*car.Wheelbase*Mathf.Sin(alpha),Mathf.Max(1f,diff.magnitude))*Mathf.Rad2Deg;
        float limit = car.maximumSteeringAngle/(1f+.00012f*speed*speed);
        SetControls(speed<desiredSpeed-1f ? .6f : 0f, Mathf.Clamp(wheel/Mathf.Max(1f,limit),-.9f,.9f), speed>desiredSpeed+2f);
        if (steps > 0 && steps % 15 == 0 && steps != lastSampledStep)
        {
            lastSampledStep = steps; roadSamples++; if (!RoadAt(p)) missingRoad++;
            if (progress > 300f && progress < curveEnd-100f && AirportAt(p)) airportSamples++;
        }
        if (travelled >= nextReport)
        {
            Debug.Log($"PHASE5A2 REGIONAL PROGRESS: travelled={travelled:F1}m; route={progress:F1}m; pos={p.ToString("F1")}; speed={speed:F1}km/h; deviation={error:F2}m; airportSamples={airportSamples}; missing={missingRoad}; wheelSteps={grounded}/{steps}; loaded={streamer.LoadedCount}");
            nextReport += 500f;
        }
        if (p.y < -5f) End(false,"vehicle fell below world");
        else if (progress >= path[path.Count-1].S-8f)
        {
            bool pass = oldStart && reachedMountains && travelled>=3500f && chunkCrossings>=3 && airportSamples>=10 && missingRoad==0 && steps>0 && grounded>=steps*.9f;
            End(pass,"reached mountains endpoint; airport connector, three chunk crossings and >=90% 3-wheel contact required");
        }
        else if (now-started > 700f) End(false,"drive timed out");
    }
    private void SetControls(float gas,float turn,bool stopping)
    { throttle.SetValue(car,gas); steering.SetValue(car,turn); brake.SetValue(car,stopping); handbrake.SetValue(car,false); }
    private static bool RoadAt(Vector3 p)
    {
        foreach (var h in Physics.RaycastAll(new Vector3(p.x,100f,p.z),Vector3.down,200f))
            if (h.collider != null && (h.collider.name.StartsWith("Roads ",StringComparison.Ordinal) || h.collider.name.StartsWith("Regional road ",StringComparison.Ordinal)) &&
                Mathf.Abs(h.point.y-NeonOpenWorldRoads.RoadHeight)<.04f) return true;
        return false;
    }
    private static bool AirportAt(Vector3 p)
    {
        foreach (var h in Physics.RaycastAll(new Vector3(p.x,100f,p.z),Vector3.down,200f))
            if (h.collider != null && h.collider.name == "Regional road Airport" && Mathf.Abs(h.point.y-NeonOpenWorldRoads.RoadHeight)<.04f) return true;
        return false;
    }
    private static float Percentile(List<float> values, float quantile)
    { if (values.Count==0) return 0f; values.Sort(); return values[Mathf.Clamp(Mathf.CeilToInt(values.Count*quantile)-1,0,values.Count-1)]; }
    private void End(bool pass,string why)
    {
        if (done) return; done = true; Application.logMessageReceived -= CaptureStreamBuild;
        double maxBuild=0; foreach(double ms in chunkBuildMs) maxBuild=Math.Max(maxBuild,ms);
        float p95=Percentile(frameMs,.95f), p99=Percentile(frameMs,.99f), max=frameMs.Count==0 ? 0f : frameMs[frameMs.Count-1];
        NeonPhase5A2RegionalDriveValidation.Finish(pass,$"{why}; travelled={travelled:F1}m; progress={progress:F1}m; maxSpeed={maxSpeed:F1}km/h; maxDeviation={maxError:F2}m; chunkCrossings={chunkCrossings}; loadedPeak={peakLoaded}; roadSamples={roadSamples}; missingRoad={missingRoad}; airportColliderSamples={airportSamples}; >=3WheelContact={grounded}/{steps}; elapsedReal={Time.realtimeSinceStartupAsDouble-started:F1}s; timeScale=1; editor-headless frameMs p95={p95:F2} p99={p99:F2} max={max:F2} count={frameMs.Count}; chunkBuildCount={chunkBuildMs.Count} chunkBuildMaxMs={maxBuild:F2}; UnityAllocatedStartMiB={allocatedStart/1048576f:F2} peakMiB={allocatedPeak/1048576f:F2}; processWorkingSetPeakMiB={(processPeak > 0 ? (processPeak/1048576f).ToString("F2") : "unavailable")}; not GPU/player FPS");
    }
    private void OnDestroy() { Application.logMessageReceived -= CaptureStreamBuild; }
}
#endif
