using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;

// Opt-in diagnostic run only. The work and logging perturb performance; do not
// mix its numbers with the uninstrumented FPS comparison. This component never
// changes the car, scene, quality settings, focus or normal gameplay.
public sealed class NeonProfileMetrics : MonoBehaviour
{
    private readonly List<double> cpu = new List<double>();
    private readonly List<double> gpu = new List<double>();
    private readonly List<double> drawCalls = new List<double>();
    private readonly List<double> triangles = new List<double>();
    private readonly List<double> intervals = new List<double>();
    private readonly FrameTiming[] timing = new FrameTiming[1];
    private ProfilerRecorder drawRecorder, triangleRecorder;
    private bool timingEnabled, focusLost, started, reported;
    private double start, previous;
    private ulong previousTimingStamp;
    private int activeFrames, excludedFrames, spikeCount, timingFrames;
    private long peakAllocated, peakReserved, peakGraphics;
    private Transform player;
    private NeonWorldStreamer streamer;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-profile-metrics") < 0) return;
        new GameObject("Optional frame profiling diagnostics").AddComponent<NeonProfileMetrics>();
    }

    private void Start()
    {
        var car = FindFirstObjectByType<PrototypeCarController>();
        if (car != null) player = car.transform;
        streamer = FindFirstObjectByType<NeonWorldStreamer>();
        try { drawRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1); }
        catch (Exception e) { Debug.LogWarning("PROFILE METRICS: draw counter unavailable: " + e.GetType().Name); }
        try { triangleRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 1); }
        catch (Exception e) { Debug.LogWarning("PROFILE METRICS: triangle counter unavailable: " + e.GetType().Name); }
        timingEnabled = FrameTimingManager.IsFeatureEnabled();
        start = previous = Time.realtimeSinceStartupAsDouble;
        started = true;
        Debug.Log("PROFILE METRICS START: diagnostic run, 5s warmup, focused frames only; frame timings may be delayed; " +
            "frameTimingEnabled=" + timingEnabled + "; drawCounterValid=" + drawRecorder.Valid +
            "; triangleCounterValid=" + triangleRecorder.Valid + "; GPU/CPU unavailable values are omitted");
        StartCoroutine(SampleEndOfFrame());
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) focusLost = true;
    }

    private IEnumerator SampleEndOfFrame()
    {
        var endOfFrame = new WaitForEndOfFrame();
        while (true)
        {
            yield return endOfFrame;
            double now = Time.realtimeSinceStartupAsDouble;
            double frameMs = (now - previous) * 1000.0;
            previous = now;
            bool valid = now - start >= 5.0 && Application.isFocused && !focusLost && frameMs < 2000.0;
            focusLost = false;
            if (!valid) { excludedFrames++; continue; }
            activeFrames++;
            Add(intervals, frameMs);
            if (drawRecorder.Valid && drawRecorder.IsRunning && drawRecorder.Count > 0)
                Add(drawCalls, drawRecorder.LastValue);
            if (triangleRecorder.Valid && triangleRecorder.IsRunning && triangleRecorder.Count > 0)
                Add(triangles, triangleRecorder.LastValue);
            peakAllocated = Math.Max(peakAllocated, Profiler.GetTotalAllocatedMemoryLong());
            peakReserved = Math.Max(peakReserved, Profiler.GetTotalReservedMemoryLong());
            long graphics = Profiler.GetAllocatedMemoryForGraphicsDriver();
            if (graphics > 0) peakGraphics = Math.Max(peakGraphics, graphics);
            if (timingEnabled)
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].frameStartTimestamp != 0 &&
                    timing[0].frameStartTimestamp != previousTimingStamp)
                {
                    previousTimingStamp = timing[0].frameStartTimestamp;
                    timingFrames++;
                    if (IsPositive(timing[0].cpuMainThreadFrameTime)) Add(cpu, timing[0].cpuMainThreadFrameTime);
                    if (IsPositive(timing[0].gpuFrameTime)) Add(gpu, timing[0].gpuFrameTime);
                }
            }
            // These are frame-interval observations, not causal attribution.
            // FrameTimingManager results are delayed and are not associated with
            // the current frame/spike. Logs themselves may add overhead.
            if (frameMs >= 100.0 && spikeCount++ < 8)
            {
                string position = player != null ? player.position.ToString("F1") : "unavailable";
                string chunks = streamer != null ? streamer.LoadedCount.ToString(Invariant) : "unavailable";
                Debug.Log("PROFILE METRICS SPIKE: intervalMs=" + Number(frameMs) + "; sinceStart=" + Number(now - start) +
                    "; position=" + position + "; loadedChunks=" + chunks + "; focused=" + Application.isFocused +
                    "; cause=unresolved; delayed FrameTiming data is not linked to this spike");
            }
        }
    }

    private static void Add(List<double> list, double value)
    {
        // Bound test-only allocations for long or uncapped diagnostic runs.
        if (list.Count < 50000 && !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0) list.Add(value);
    }
    private static bool IsPositive(double value) => value > 0 && !double.IsNaN(value) && !double.IsInfinity(value);
    private static string Number(double value) => value.ToString("F2", Invariant);
    private static string MiB(long value) => value > 0 ? Number(value / 1048576.0) : "unavailable";
    private static string Summary(List<double> values)
    {
        if (values.Count == 0) return "unavailable";
        values.Sort();
        int p95 = Mathf.Clamp(Mathf.CeilToInt(values.Count * .95f) - 1, 0, values.Count - 1);
        return "p50=" + Number(values[(values.Count - 1) / 2]) + ",p95=" + Number(values[p95]) + ",samples=" + values.Count;
    }
    private static string FrameSummary(List<double> values)
    {
        if (values.Count == 0) return "unavailable";
        double total = 0;
        foreach (double value in values) total += value;
        values.Sort();
        int p95 = Mathf.Clamp(Mathf.CeilToInt(values.Count * .95f) - 1, 0, values.Count - 1);
        int p99 = Mathf.Clamp(Mathf.CeilToInt(values.Count * .99f) - 1, 0, values.Count - 1);
        return "meanFps=" + (total > 0 ? Number(values.Count * 1000.0 / total) : "unavailable") +
            ",p50Ms=" + Number(values[(values.Count - 1) / 2]) + ",p95Ms=" + Number(values[p95]) +
            ",p99Ms=" + Number(values[p99]) + ",maxMs=" + Number(values[values.Count - 1]) + ",samples=" + values.Count;
    }
    private void OnApplicationQuit() { Report(); }
    private void OnDestroy()
    {
        Report();
        drawRecorder.Dispose();
        triangleRecorder.Dispose();
    }
    private void Report()
    {
        if (!started || reported) return;
        reported = true;
        Debug.Log("PROFILE METRICS END: activeFrames=" + activeFrames + "; warmupOrUnfocusedOrPauseFrames=" + excludedFrames +
            "; focusedFrameIntervals=" + FrameSummary(intervals) + "; delayedUniqueFrameTimings=" + timingFrames + "; cpuMainMs=" + Summary(cpu) + "; gpuMs=" + Summary(gpu) +
            "; drawCalls=" + Summary(drawCalls) + "; triangles=" + Summary(triangles) +
            "; peakUnityAllocatedMiB=" + MiB(peakAllocated) + "; peakUnityReservedMiB=" + MiB(peakReserved) +
            "; peakGraphicsDriverMiB=" + MiB(peakGraphics) + "; spikesLogged=" + Math.Min(spikeCount, 8) +
            "; diagnostic data is instrumented and not comparable to uninstrumented FPS");
    }
}
