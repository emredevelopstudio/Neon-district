using System;
using System.IO;
using UnityEngine;
using UnityEngine.Profiling;

// Explicit development-player capture. Never enabled in an ordinary game or
// in release FPS comparisons. Binary writes add overhead; compare release runs.
public sealed class NeonPerformanceCapture : MonoBehaviour
{
    static NeonPerformanceCapture instance;
    static string directory;
    static string[] filters;
    int remaining;
    string segment;
    Transform forestSubject;
    NeonWorldStreamer forestStreamer;
    string forestPhase;
    bool approachStarted;
    int publishedFrame = -1;
    [Serializable] sealed class Evidence
    {
        public string segment, unity, gpu, threading;
        public bool development, gpuAreaEnabled;
        public int startFrame, endFrame;
        public double startRealtime, endRealtime;
    }
    Evidence evidence;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
    static void Initialize()
    {
        instance = null; directory = null; filters = null;
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-neon-capture-raw");
        if (index < 0) return;
        if (!Debug.isDebugBuild || index + 1 >= args.Length || args[index + 1].StartsWith("-"))
            throw new InvalidOperationException("Raw captures require a development player and an explicit output directory.");
        directory = Path.GetFullPath(args[index + 1]);
        Directory.CreateDirectory(directory);
        int filterIndex = Array.IndexOf(args, "-neon-capture-filter");
        if (filterIndex >= 0 && filterIndex + 1 < args.Length) filters = args[filterIndex + 1].Split(',');
        Profiler.SetAreaEnabled(ProfilerArea.GPU, true);
        Profiler.SetAreaEnabled(ProfilerArea.Rendering, true);
        Profiler.maxUsedMemory = 256 * 1024 * 1024;
        Profiler.enabled = false;
    }

    public static void Begin(string name, int frameBudget = 120)
    {
        if (directory == null) return;
        if (filters != null && !Array.Exists(filters, part => name.IndexOf(part, StringComparison.Ordinal) >= 0)) return;
        if (instance == null)
        {
            instance = new GameObject("Opt-in bounded Unity profiler capture").AddComponent<NeonPerformanceCapture>();
            DontDestroyOnLoad(instance.gameObject);
        }
        instance.StopCapture();
        foreach (char invalid in Path.GetInvalidFileNameChars()) name = name.Replace(invalid, '_');
        string path = Path.Combine(directory, name + ".raw");
        if (File.Exists(path)) throw new IOException("Refusing to overwrite profiler capture " + path);
        instance.segment = name;
        instance.remaining = frameBudget;
        instance.evidence = new Evidence { segment = name, unity = Application.unityVersion,
            gpu = SystemInfo.graphicsDeviceName, threading = SystemInfo.renderingThreadingMode.ToString(),
            development = Debug.isDebugBuild, gpuAreaEnabled = Profiler.GetAreaEnabled(ProfilerArea.GPU),
            startFrame = Time.frameCount, startRealtime = Time.realtimeSinceStartupAsDouble };
        Profiler.logFile = path;
        Profiler.enableBinaryLog = true;
        Profiler.enabled = true;
        Debug.Log("NATIVE PROFILER CAPTURE BEGIN: " + name + "; GPU area=" + Profiler.GetAreaEnabled(ProfilerArea.GPU));
    }

    public static void WatchForest(Transform subject, NeonWorldStreamer streamer, string phase)
    {
        if (directory == null) return;
        if (instance == null)
        {
            instance = new GameObject("Opt-in bounded Unity profiler capture").AddComponent<NeonPerformanceCapture>();
            DontDestroyOnLoad(instance.gameObject);
        }
        instance.forestSubject = subject; instance.forestStreamer = streamer;
        instance.forestPhase = phase; instance.approachStarted = false; instance.publishedFrame = -1;
    }
    void LateUpdate()
    {
        if (remaining > 0 && --remaining == 0) StopCapture();
        if (forestSubject == null || forestStreamer == null) return;
        // Start before the automatic Ring core and the predictive request for
        // forest 9,1. Capturing only the first seconds of the long drive would
        // miss both events. This investigation is separate from release FPS.
        if (!approachStarted && forestSubject.position.x >= 2500)
        {
            approachStarted = true;
            Begin("Forest-" + forestPhase + "-Approach", 2400);
        }
        if (approachStarted && forestStreamer.IsChunkLoaded(new Vector2Int(9, 1)))
        {
            if (publishedFrame < 0) publishedFrame = Time.frameCount;
            if (Time.frameCount >= publishedFrame + 30) { StopCapture(); forestSubject = null; }
        }
    }
    public static void End()
    {
        if (instance == null) return;
        instance.StopCapture(); instance.forestSubject = null;
    }
    void StopCapture()
    {
        if (segment == null) return;
        Profiler.enabled = false;
        Profiler.enableBinaryLog = false;
        Profiler.logFile = "";
        evidence.endFrame = Time.frameCount; evidence.endRealtime = Time.realtimeSinceStartupAsDouble;
        File.WriteAllText(Path.Combine(directory, segment + ".json"), JsonUtility.ToJson(evidence, true));
        Debug.Log("NATIVE PROFILER CAPTURE END: " + segment);
        segment = null; remaining = 0;
    }
    void OnApplicationQuit() => StopCapture();
    void OnDestroy() { StopCapture(); if (instance == this) instance = null; }
}
