#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

// Run only in a graphics-enabled, isolated batch Editor; this is not a Player
// or a driving benchmark. The Editor log is the result; no build is modified.
[InitializeOnLoad]
public static class NeonRidgeEditorPerfValidation
{
    private const string Flag = "NeonRidgeEditorPerfValidation.Active";
    private const string ResultKey = "NeonRidgeEditorPerfValidation.Result";
    static NeonRidgeEditorPerfValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Benchmark requires a separate batch Editor in Edit mode");
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("Another isolated test is active");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Flag, true);
        SessionState.SetInt(ResultKey, 1);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch
        {
            Cleanup();
            throw;
        }
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Ridge editor benchmark runner").AddComponent<NeonRidgeEditorPerfValidationRunner>();
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            int result = SessionState.GetInt(ResultKey, 1);
            Cleanup();
            EditorApplication.Exit(result);
        }
    }

    public static void Complete(bool pass)
    {
        SessionState.SetInt(ResultKey, pass ? 0 : 1);
        EditorApplication.isPlaying = false;
    }

    private static void Cleanup()
    {
        SessionState.SetBool(Flag, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonRidgeEditorPerfValidationRunner : MonoBehaviour
{
    private const int Width = 1920, Height = 1080, Warmup = 120, Samples = 300;
    private readonly List<GameObject> trees = new List<GameObject>();
    private readonly List<bool> treeStates = new List<bool>();
    private readonly List<Camera> cameras = new List<Camera>();
    private readonly List<bool> cameraStates = new List<bool>();
    private NeonRidgeSession session;
    private Camera benchCamera;
    private RenderTexture target;
    private bool finished;
    private double loadSeconds;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private IEnumerator Start()
    {
        yield return null;
        if (!Setup()) yield break;
        for (int state = 0; state < 2; state++)
        {
            if (!SetForest(state == 0)) yield break;
            for (int i = 0; i < Warmup; i++)
            {
                if (!Render()) yield break;
                yield return null;
            }
            double[] milliseconds = new double[Samples];
            long previous = Stopwatch.GetTimestamp();
            for (int i = 0; i < Samples; i++)
            {
                if (!Render()) yield break;
                yield return null;
                long now = Stopwatch.GetTimestamp();
                milliseconds[i] = (now - previous) * 1000.0 / Stopwatch.Frequency;
                previous = now;
            }
            if (!ReportSeries(state == 0 ? "reference_trees_on" : "reference_trees_off", milliseconds)) yield break;
        }
        Finish(true, "two stationary Editor series completed");
    }

    private bool Setup()
    {
        try
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("Graphics device unavailable; do not use -nographics");
            var car = FindFirstObjectByType<PrototypeCarController>();
            if (car == null) throw new InvalidOperationException("Car missing");
            session = car.GetComponent<NeonRidgeSession>();
            Rigidbody body = car.GetComponent<Rigidbody>();
            if (session == null || body == null) throw new InvalidOperationException("Session components missing");
            body.position = NeonRidgeEntrance.Center + Vector3.up * .8f;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.transform.SetPositionAndRotation(body.position, body.rotation);
            Physics.SyncTransforms();
            var timer = Stopwatch.StartNew();
            if (!session.OpenEntrance() || !session.StartRace()) throw new InvalidOperationException("Track session failed to start");
            timer.Stop(); loadSeconds = timer.Elapsed.TotalSeconds;
            NeonRidgeCircuit circuit = FindFirstObjectByType<NeonRidgeCircuit>();
            if (circuit == null) throw new InvalidOperationException("Circuit missing");
            body.constraints = RigidbodyConstraints.FreezeAll;
            foreach (LODGroup lod in FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
                if (lod.name.StartsWith("Ridge reference tree ", StringComparison.Ordinal))
                { trees.Add(lod.gameObject); treeStates.Add(lod.gameObject.activeSelf); }
            if (trees.Count == 0) throw new InvalidOperationException("No active reference trees found");
            foreach (Camera camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            { cameras.Add(camera); cameraStates.Add(camera.enabled); camera.enabled = false; }
            GameObject cameraObject = new GameObject("Ridge benchmark camera");
            benchCamera = cameraObject.AddComponent<Camera>(); benchCamera.enabled = false;
            Vector3 point = circuit.Point(0);
            Vector3 forward = Vector3.ProjectOnPlane(circuit.Forward(0), Vector3.up).normalized;
            Vector3 side = new Vector3(-forward.z, 0, forward.x);
            benchCamera.transform.position = point - forward * 48f - side * 32f + Vector3.up * 22f;
            benchCamera.transform.LookAt(point + forward * 12f);
            benchCamera.farClipPlane = 1800f; benchCamera.fieldOfView = 55f;
            target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            if (!target.Create() || !target.IsCreated()) throw new InvalidOperationException("1080p RenderTexture creation failed");
            benchCamera.targetTexture = target;
            Debug.Log("RIDGE EDITOR BENCHMARK scope=stationary_editor_batch_explicit_camera_render no_player_no_drive" +
                " resolution=" + target.width + "x" + target.height + " warmup=" + Warmup + " samples=" + Samples +
                " trees=" + trees.Count + " vSync=" + QualitySettings.vSyncCount + " targetFrameRate=" + Application.targetFrameRate +
                " quality=" + QualitySettings.names[QualitySettings.GetQualityLevel()] + " unity=" + Application.unityVersion +
                " gpu=" + SystemInfo.graphicsDeviceName + " api=" + SystemInfo.graphicsDeviceType +
                " gpuMemoryMB=" + SystemInfo.graphicsMemorySize + " cpu=" + SystemInfo.processorType +
                " systemMemoryMB=" + SystemInfo.systemMemorySize + " screen=" + Screen.width + "x" + Screen.height +
                " sessionOpenAndBuildSeconds=" + loadSeconds.ToString("F3", Inv) +
                "; other Editor work, frame pacing and asynchronous GPU affect timings; old procedural scenery remains");
            return true;
        }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
    }

    private bool SetForest(bool enabled)
    {
        try
        {
            for (int i = 0; i < trees.Count; i++)
                if (trees[i] != null) trees[i].SetActive(enabled && treeStates[i]);
            return true;
        }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
    }

    private bool Render()
    {
        try { benchCamera.Render(); return true; }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
    }

    private bool ReportSeries(string label, double[] times)
    {
      try
      {
        double sum = 0;
        foreach (double ms in times) sum += ms;
        Array.Sort(times);
        double unityMB = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576.0;
        long privateBytes;
        using (Process process = Process.GetCurrentProcess()) { process.Refresh(); privateBytes = process.PrivateMemorySize64; }
        Debug.Log("RIDGE EDITOR BENCHMARK series=" + label + " frames=" + times.Length +
            " meanFPS=" + (times.Length * 1000.0 / sum).ToString("F2", Inv) +
            " p50FrameMs=" + times[(int)Math.Ceiling(times.Length * .50) - 1].ToString("F2", Inv) +
            " p95FrameMs=" + times[(int)Math.Ceiling(times.Length * .95) - 1].ToString("F2", Inv) +
            " unityAllocatedMB=" + unityMB.ToString("F1", Inv) +
            " editorProcessPrivateMB=" + (privateBytes / 1048576.0).ToString("F1", Inv) +
            " GPUTimeMs=unavailable; wall-clock Editor frame intervals, GPU completion not measured");
        return true;
      }
      catch (Exception e) { Finish(false, e.ToString()); return false; }
    }

    private void Restore()
    {
        var failures = new List<string>();
        for (int i = 0; i < trees.Count; i++)
            try { if (trees[i] != null) trees[i].SetActive(treeStates[i]); }
            catch (Exception e) { failures.Add("tree: " + e.Message); }
        try { if (benchCamera != null) { benchCamera.targetTexture = null; Destroy(benchCamera.gameObject); benchCamera = null; } }
        catch (Exception e) { failures.Add("camera: " + e.Message); }
        try { if (target != null) { target.Release(); Destroy(target); target = null; } }
        catch (Exception e) { failures.Add("render texture: " + e.Message); }
        for (int i = 0; i < cameras.Count; i++)
            try { if (cameras[i] != null) cameras[i].enabled = cameraStates[i]; }
            catch (Exception e) { failures.Add("original camera: " + e.Message); }
        try
        {
            if (session != null && session.SessionActive && !session.Leave())
                failures.Add("session could not return to the open world");
        }
        catch (Exception e) { failures.Add("session: " + e.Message); }
        if (failures.Count != 0) throw new InvalidOperationException(string.Join("; ", failures));
    }

    private void Finish(bool pass, string reason)
    {
        if (finished) return;
        finished = true;
        try { Restore(); }
        catch (Exception e) { pass = false; reason += " cleanup: " + e; }
        Debug.Log("RIDGE EDITOR BENCHMARK " + (pass ? "PASS " : "FAIL ") + reason);
        NeonRidgeEditorPerfValidation.Complete(pass);
    }

    private void OnDestroy()
    {
        if (finished) return;
        finished = true;
        try { Restore(); } catch (Exception e) { Debug.LogError("Ridge benchmark cleanup: " + e); }
        Debug.LogError("RIDGE EDITOR BENCHMARK interrupted before completion");
    }
}
#endif
