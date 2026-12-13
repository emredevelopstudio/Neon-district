#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

// API signatures verified against Unity 6000.6 installed XML documentation and:
// https://github.com/Unity-Technologies/UnityCsReference/tree/6000.6/Modules/ProfilerEditor/Public
// CPU marker timings are inclusive and must not be added across nested markers.
// GPU hierarchy is exported only when native GPU timing columns are available.
// URP may expose only a subset of GPU markers; missing data is never zero cost.
public static class NeonPerformanceRawExport
{
    sealed class Aggregate
    {
        public string thread, marker;
        public long calls;
        public int frames, peakFrame = -1;
        public double total, maximumSample, maximumFrameTotal;
        public void AddFrame(double duration, double maxSample, long count, int frame)
        {
            calls += count; frames++; total += duration; maximumSample = Math.Max(maximumSample, maxSample);
            if (duration > maximumFrameTotal) { maximumFrameTotal = duration; peakFrame = frame; }
        }
    }
    sealed class FrameMarker { public double total, maximum; public long calls; }
    [Serializable] sealed class CaptureCompanion
    {
        public string segment = "", unity = "", gpu = "", threading = "";
        public bool development = false, gpuAreaEnabled = false;
        public int startFrame = -1, endFrame = -1;
        public double startRealtime = -1, endRealtime = -1;
    }
    [Serializable] sealed class ExportEvidence
    {
        public string input, unity, gpuAvailability, gpuColumns, attribution;
        public int firstFrame, lastFrame, frameCount, mainThreadFrames, renderThreadFrames, gpuTimedFrames, gpuHierarchyRows;
        public bool historySetterAvailable, historyLimitApplied, companionAvailable;
        public int requestedHistoryLimit = 4000, previousHistoryLimit = -1, expectedFrameDelta = -1, coverageToleranceFrames = 4;
        public string historyControl, companionPath, coverageStatus, coverageAttribution;
        public CaptureCompanion companion;
        public double earliestRawFrameStartMs = -1, latestRawFrameStartMs = -1;
        public string[] warnings;
    }
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    static string N(double value) => value.ToString("F6", Invariant);
    static string Csv(string value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";

    public static void Run()
    {
        string output = null;
        bool ownsOutput = false;
        try
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Raw export requires a separate batch Editor in Edit Mode.");
            string[] args = Environment.GetCommandLineArgs();
            string input = Path.GetFullPath(Argument(args, "-neon-profile-input"));
            output = Path.GetFullPath(Argument(args, "-neon-profile-output"));
            if (!File.Exists(input)) throw new FileNotFoundException("Raw Profiler capture missing", input);
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new InvalidOperationException("Choose a fresh raw export directory: " + output);
            Directory.CreateDirectory(output);
            ownsOutput = true;
            ProfilerDriver.enabled = false;
            var warnings = new HashSet<string>();
            var evidence = new ExportEvidence
            {
                input = input, unity = Application.unityVersion,
                attribution = "Development-player investigation with Graphics Jobs disabled for native GPU profiling; incompatible with direct release-FPS comparison. Use unchanged release builds/settings for FPS comparisons. CPU markers are inclusive, recursive calls can overlap, and nested markers must not be summed. frameGpuTimeMs and hierarchy GPU columns are native measurements when present. GPU module support and URP marker coverage can be incomplete; absent timings are unavailable, not zero cost. Capture/setup/IO frames can be included; use capture companion metadata to identify the measured interval.",
                coverageAttribution = "Count comparison uses capture companion endFrame-startFrame with four frames allowed for enable/disable and binary flush boundaries. Matching counts do not prove that every particular marker or event was recorded. Native raw.frameStartTimeMs timestamps are retained separately; they are not assumed to share a time origin with player Time.realtimeSinceStartup."
            };
            ReadCompanion(input, output, evidence, warnings);
            ConfigureHistory(evidence, warnings);
            // The native load implementation can discard frames according to
            // its history/memory policy. Request the installed 4000-frame limit
            // before loading, then verify retained coverage instead of assuming it.
            if (!ProfilerDriver.LoadProfile(input, false)) throw new InvalidOperationException("Unity refused the raw Profiler file.");
            evidence.firstFrame = ProfilerDriver.firstFrameIndex;
            evidence.lastFrame = ProfilerDriver.lastFrameIndex;
            if (evidence.firstFrame < 0 || evidence.lastFrame < evidence.firstFrame)
                throw new InvalidOperationException("Profiler capture contains no frames.");
            var cpu = new Dictionary<string, Aggregate>();
            var gpu = new Dictionary<string, Aggregate>();
            var threads = new HashSet<string>();
            var availability = new HashSet<string>();
            // Unity's GPU module reads the native GPU columns of the same
            // hierarchy view. These column IDs are internal; discover the
            // installed assembly's named constants instead of guessing IDs.
            int totalGpu = Column("columnTotalGpuTime"), selfGpu = Column("columnSelfGpuTime");
            evidence.gpuColumns = totalGpu >= 0 ? "Native hierarchy GPU columns found in installed Unity assembly" : "Unavailable: installed Unity GPU columns not exposed";
            using (var frameCsv = Writer(Path.Combine(output, "Frames.csv")))
            using (var threadCsv = Writer(Path.Combine(output, "Threads.csv")))
            using (var gpuCsv = Writer(Path.Combine(output, "GPU-hierarchy.csv")))
            using (var iterator = new ProfilerFrameDataIterator())
            {
                frameCsv.WriteLine("frame,mainThreadMs,renderThreadMs,frameGpuMs,gpuAvailabilityState,threads,frameStartTimeMs");
                threadCsv.WriteLine("frame,threadIndex,threadId,threadGroup,threadName,samples,frameCpuMs,frameGpuMs,frameStartTimeMs");
                gpuCsv.WriteLine("frame,threadIndex,threadName,depth,marker,gpuInclusiveMs,gpuSelfMs,calls");
                for (int frame = evidence.firstFrame; frame <= evidence.lastFrame; frame++)
                {
                    int threadCount = iterator.GetThreadCount(frame);
                    if (threadCount <= 0) continue;
                    evidence.frameCount++;
                    double main = -1, render = -1, frameGpu = -1, frameStart = -1;
                    string state;
                    try { state = ProfilerDriver.GetGpuStatisticsAvailabilityState(frame).ToString(); }
                    catch (Exception error) { state = "Unavailable"; warnings.Add("GPU availability: " + error.Message); }
                    availability.Add(state);
                    for (int index = 0; index < threadCount; index++)
                    {
                        using (var raw = ProfilerDriver.GetRawFrameDataView(frame, index))
                        {
                            if (!raw.valid) continue;
                            string name = raw.threadName, identity = raw.threadGroupName + "/" + name;
                            threads.Add(identity);
                            double start = raw.frameStartTimeMs;
                            if (start >= 0 && !double.IsNaN(start) && !double.IsInfinity(start))
                            {
                                frameStart = frameStart < 0 ? start : Math.Min(frameStart, start);
                                evidence.earliestRawFrameStartMs = evidence.earliestRawFrameStartMs < 0 ? start : Math.Min(evidence.earliestRawFrameStartMs, start);
                                evidence.latestRawFrameStartMs = Math.Max(evidence.latestRawFrameStartMs, start);
                            }
                            threadCsv.WriteLine(frame + "," + index + "," + raw.threadId + "," + Csv(raw.threadGroupName) + "," + Csv(name) + "," + raw.sampleCount + "," + N(raw.frameTimeMs) + "," + N(raw.frameGpuTimeMs) + "," + N(start));
                            if (raw.frameGpuTimeMs > 0 && !float.IsNaN(raw.frameGpuTimeMs)) frameGpu = Math.Max(frameGpu, raw.frameGpuTimeMs);
                            bool isMain = string.Equals(name, "Main Thread", StringComparison.Ordinal);
                            bool isRender = name.IndexOf("Render Thread", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("GfxDevice", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (isMain) { main = Math.Max(main, raw.frameTimeMs); evidence.mainThreadFrames++; }
                            if (isRender) { render = Math.Max(render, raw.frameTimeMs); evidence.renderThreadFrames++; }
                            if (isMain || isRender) ExportCpu(raw, identity, frame, cpu);
                        }
                        if (totalGpu >= 0)
                            try { ExportGpu(frame, index, totalGpu, selfGpu, gpu, gpuCsv, evidence); }
                            catch (Exception error) { warnings.Add("GPU hierarchy: " + error.GetType().Name + ": " + error.Message); }
                    }
                    if (frameGpu > 0) evidence.gpuTimedFrames++;
                    frameCsv.WriteLine(frame + "," + N(main) + "," + N(render) + "," + N(frameGpu) + "," + Csv(state) + "," + threadCount + "," + N(frameStart));
                }
            }
            if (evidence.mainThreadFrames == 0) warnings.Add("No Main Thread raw samples were found.");
            if (evidence.renderThreadFrames == 0) warnings.Add("No Render Thread/GfxDevice raw samples were found.");
            if (evidence.gpuHierarchyRows == 0) warnings.Add("No timed native GPU hierarchy markers were present. CPU render markers do not establish GPU pass costs.");
            CheckCoverage(evidence, warnings);
            WriteAggregates(Path.Combine(output, "CPU-markers.csv"), cpu.Values);
            WriteAggregates(Path.Combine(output, "GPU-markers.csv"), gpu.Values);
            evidence.gpuAvailability = string.Join("; ", availability.OrderBy(x => x));
            evidence.warnings = warnings.OrderBy(x => x).ToArray();
            File.WriteAllText(Path.Combine(output, "Thread-inventory.txt"), string.Join("\n", threads.OrderBy(x => x)) + "\n");
            File.WriteAllText(Path.Combine(output, "Export-evidence.json"), JsonUtility.ToJson(evidence, true));
            Debug.Log("PERFORMANCE RAW EXPORT PASS frames=" + evidence.frameCount + " coverage=" + evidence.coverageStatus + " GPU timed=" + evidence.gpuTimedFrames + " GPU hierarchy rows=" + evidence.gpuHierarchyRows + " output=" + output);
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            if (ownsOutput) File.WriteAllText(Path.Combine(output, "Export-failed.txt"), error.ToString());
            Debug.LogException(error); EditorApplication.Exit(1);
        }
    }

    static void ConfigureHistory(ExportEvidence evidence, HashSet<string> warnings)
    {
        // Installed Unity 6000.6.7f1 metadata: ProfilerUserSettings min=600,
        // default=2000, max=4000. The setting's public property belongs to an
        // internal type, and its setter writes EditorPrefs. Use only the native
        // process-local history setter; this batch Editor exits after export.
        var setter = typeof(ProfilerDriver).GetMethod("SetMaxFrameHistoryLength", BindingFlags.Static | BindingFlags.NonPublic,
            null, new[] { typeof(int) }, null);
        evidence.historySetterAvailable = setter != null;
        try
        {
            var settings = typeof(ProfilerDriver).Assembly.GetType("UnityEditor.Profiling.ProfilerUserSettings");
            var count = settings?.GetProperty("frameCount", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            // Initialize the cached current preference before the native override
            // so a later lazy getter does not restore the smaller default limit.
            if (count != null) evidence.previousHistoryLimit = Convert.ToInt32(count.GetValue(null), Invariant);
        }
        catch (Exception error) { warnings.Add("Previous Profiler history limit could not be read: " + error.GetType().Name); }
        if (setter == null)
        {
            evidence.historyControl = "Unavailable: no process-local native history setter; current Editor limit retained";
            warnings.Add("Profiler history could not be increased before loading. Early capture frames may be missing; inspect coverage and preserve the original raw file.");
            return;
        }
        try
        {
            setter.Invoke(null, new object[] { evidence.requestedHistoryLimit });
            evidence.historyLimitApplied = true;
            evidence.historyControl = "Requested 4000 native history frames before LoadProfile; no EditorPrefs setter used. Actual retained coverage checked separately.";
        }
        catch (Exception error)
        {
            evidence.historyControl = "Native history override failed; current Editor limit retained";
            warnings.Add("Profiler history override failed: " + error.GetType().Name + ": " + error.Message);
        }
    }

    static void ReadCompanion(string input, string output, ExportEvidence evidence, HashSet<string> warnings)
    {
        evidence.companionPath = Path.ChangeExtension(input, ".json");
        if (!File.Exists(evidence.companionPath))
        {
            warnings.Add("Capture companion JSON missing. Exported coverage cannot be checked against the player's capture interval.");
            return;
        }
        try
        {
            string text = File.ReadAllText(evidence.companionPath);
            // Retain the exact input metadata alongside the summary without
            // changing either the raw file or the original companion.
            File.WriteAllText(Path.Combine(output, "Capture-companion.json"), text, new UTF8Encoding(false));
            evidence.companion = JsonUtility.FromJson<CaptureCompanion>(text);
            var c = evidence.companion;
            if (c == null || !text.Contains("\"startFrame\"") || !text.Contains("\"endFrame\"") ||
                !text.Contains("\"startRealtime\"") || !text.Contains("\"endRealtime\"") ||
                c.startFrame < 0 || c.endFrame <= c.startFrame || c.startRealtime < 0 ||
                c.endRealtime < c.startRealtime || double.IsNaN(c.startRealtime) || double.IsNaN(c.endRealtime) ||
                double.IsInfinity(c.startRealtime) || double.IsInfinity(c.endRealtime))
                throw new InvalidDataException("Companion capture interval is incomplete or invalid.");
            evidence.companionAvailable = true;
            evidence.expectedFrameDelta = c.endFrame - c.startFrame;
        }
        catch (Exception error)
        {
            warnings.Add("Capture companion metadata unusable; coverage remains unverified: " + error.GetType().Name + ": " + error.Message);
        }
    }

    static void CheckCoverage(ExportEvidence evidence, HashSet<string> warnings)
    {
        if (!evidence.companionAvailable)
        {
            evidence.coverageStatus = "Unverified: companion metadata missing or invalid";
            return;
        }
        int expected = evidence.expectedFrameDelta, tolerance = evidence.coverageToleranceFrames;
        int observed = Math.Min(evidence.frameCount, evidence.mainThreadFrames);
        if (observed + tolerance < expected)
        {
            evidence.coverageStatus = "Incomplete: fewer loaded/main-thread frames than companion interval";
            warnings.Add("Capture coverage incomplete: companion interval=" + expected + " frames, loaded=" + evidence.frameCount +
                ", main-thread=" + evidence.mainThreadFrames + ", tolerance=" + tolerance +
                ". History truncation, skipped writer frames or a partial raw capture may hide the early Ring hitch; original raw retained.");
        }
        else if (evidence.frameCount > expected + tolerance)
        {
            evidence.coverageStatus = "Unverified: loaded frame count exceeds companion interval";
            warnings.Add("Loaded capture and companion interval disagree beyond boundary tolerance; do not assume they describe the same complete interval.");
        }
        else evidence.coverageStatus = "Frame count matches companion within boundary tolerance";
        if (evidence.frameCount >= evidence.requestedHistoryLimit || expected > evidence.requestedHistoryLimit)
            warnings.Add("Capture reaches/exceeds the requested history limit. Verify event coverage; do not infer complete retention from the loaded range alone.");
    }

    static void ExportCpu(RawFrameDataView raw, string thread, int frame, Dictionary<string, Aggregate> aggregate)
    {
        var frameMarkers = new Dictionary<string, FrameMarker>();
        for (int i = 0; i < raw.sampleCount; i++)
        {
            double time = raw.GetSampleTimeMs(i);
            if (double.IsNaN(time) || double.IsInfinity(time) || time < 0) continue;
            string marker = raw.GetSampleName(i) ?? "<unnamed>";
            if (!frameMarkers.TryGetValue(marker, out var value)) frameMarkers.Add(marker, value = new FrameMarker());
            value.total += time; value.maximum = Math.Max(value.maximum, time); value.calls++;
        }
        foreach (var pair in frameMarkers) Add(aggregate, thread, pair.Key, pair.Value.total, pair.Value.maximum, pair.Value.calls, frame);
    }

    static void ExportGpu(int frame, int index, int totalColumn, int selfColumn, Dictionary<string, Aggregate> aggregate, StreamWriter writer, ExportEvidence evidence)
    {
        using (var hierarchy = ProfilerDriver.GetHierarchyFrameDataView(frame, index, HierarchyFrameDataView.ViewModes.Default, HierarchyFrameDataView.columnDontSort, false))
        {
            if (!hierarchy.valid) return;
            int root = hierarchy.GetRootItemID();
            if (root == HierarchyFrameDataView.invalidSampleId) return;
            var stack = new Stack<int>(); stack.Push(root);
            var children = new List<int>(); var frameMarkers = new Dictionary<string, FrameMarker>();
            while (stack.Count > 0)
            {
                int item = stack.Pop();
                double time = hierarchy.GetItemColumnDataAsDouble(item, totalColumn);
                if (time > 0 && !double.IsNaN(time) && !double.IsInfinity(time))
                {
                    string marker = hierarchy.GetItemName(item) ?? "<unnamed>";
                    double self = selfColumn >= 0 ? hierarchy.GetItemColumnDataAsDouble(item, selfColumn) : -1;
                    long calls = Math.Max(1, (long)hierarchy.GetItemColumnDataAsDouble(item, HierarchyFrameDataView.columnCalls));
                    writer.WriteLine(frame + "," + index + "," + Csv(hierarchy.threadName) + "," + hierarchy.GetItemDepth(item) + "," + Csv(marker) + "," + N(time) + "," + N(self) + "," + calls);
                    evidence.gpuHierarchyRows++;
                    if (!frameMarkers.TryGetValue(marker, out var value)) frameMarkers.Add(marker, value = new FrameMarker());
                    value.total += time; value.maximum = Math.Max(value.maximum, time); value.calls += calls;
                }
                children.Clear(); hierarchy.GetItemChildren(item, children);
                for (int i = children.Count - 1; i >= 0; i--) stack.Push(children[i]);
            }
            string thread = hierarchy.threadGroupName + "/" + hierarchy.threadName;
            foreach (var pair in frameMarkers) Add(aggregate, thread, pair.Key, pair.Value.total, pair.Value.maximum, pair.Value.calls, frame);
        }
    }

    static void Add(Dictionary<string, Aggregate> all, string thread, string marker, double total, double maximum, long calls, int frame)
    {
        string key = thread + "\0" + marker;
        if (!all.TryGetValue(key, out var value)) all.Add(key, value = new Aggregate { thread = thread, marker = marker });
        value.AddFrame(total, maximum, calls, frame);
    }
    static void WriteAggregates(string file, IEnumerable<Aggregate> rows)
    {
        using (var writer = Writer(file))
        {
            writer.WriteLine("thread,marker,calls,framesPresent,totalInclusiveMs,meanInclusiveMsPerPresentFrame,maximumSampleInclusiveMs,maximumFrameInclusiveMs,peakFrame");
            foreach (var row in rows.OrderByDescending(x => x.total))
                writer.WriteLine(Csv(row.thread) + "," + Csv(row.marker) + "," + row.calls + "," + row.frames + "," + N(row.total) + "," + N(row.total / row.frames) + "," + N(row.maximumSample) + "," + N(row.maximumFrameTotal) + "," + row.peakFrame);
        }
    }
    static int Column(string name)
    {
        var field = typeof(HierarchyFrameDataView).GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        return field != null && field.FieldType == typeof(int) ? (int)field.GetRawConstantValue() : -1;
    }
    static StreamWriter Writer(string file) => new StreamWriter(file, false, new UTF8Encoding(false));
    static string Argument(string[] args, string flag)
    {
        int i = Array.IndexOf(args, flag);
        if (i < 0 || i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1])) throw new ArgumentException("Missing " + flag);
        return args[i + 1];
    }
}
#endif
