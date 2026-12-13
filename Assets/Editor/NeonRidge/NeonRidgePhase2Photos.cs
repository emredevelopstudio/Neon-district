#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonRidgePhase2Photos
{
    private const string Flag = "NeonRidgePhase2Photos.Active";
    static NeonRidgePhase2Photos() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Ridge Phase 2 photo runner").AddComponent<NeonRidgePhase2PhotosRunner>();
        if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        Time.timeScale = 1; SessionState.SetBool(Flag, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false); NeonEditorTestPlayerPrefs.ClearMemory();
    }
}
public sealed class NeonRidgePhase2PhotosRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        var car = FindFirstObjectByType<PrototypeCarController>();
        var session = car != null ? car.GetComponent<NeonRidgeSession>() : null;
        if (car != null) { var body = car.GetComponent<Rigidbody>(); body.position = NeonRidgeEntrance.Center + Vector3.up * .8f; body.linearVelocity = Vector3.zero; Physics.SyncTransforms(); }
        var timer = System.Diagnostics.Stopwatch.StartNew();
        if (session == null || !session.OpenEntrance() || !session.StartRace()) { Finish(false, "session start"); yield break; }
        timer.Stop();
        Debug.Log("NEON RIDGE EDITOR LOAD startSessionSeconds=" + timer.Elapsed.TotalSeconds.ToString("F2") +
            " unityAllocatedMB=" + (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576.0).ToString("F1") + " (editor, not player benchmark)");
        for (int i = 0; i < 30; i++) yield return null;
        var circuit = FindFirstObjectByType<NeonRidgeCircuit>();
        if (circuit == null) { Finish(false, "missing circuit"); yield break; }
        try
        {
            CaptureCircuit(circuit, 0, "Start", 70, 40, 32);
            CaptureCircuit(circuit, 200, "Wald", 48, 32, 22);
            CaptureCircuit(circuit, 425, "Kurve", 48, 35, 25);
            CaptureCircuit(circuit, 710, "Box", 65, -40, 24);
            CaptureCircuit(circuit, 405, "Warnschild", 30, 5, 5);
            if (!session.Leave()) throw new Exception("return to open world");
        }
        catch (Exception e) { Finish(false, e.ToString()); yield break; }
        for (int i = 0; i < 45; i++) yield return null;
        try
        {
            Vector3 p = NeonRidgeEntrance.Center;
            Capture("Zufahrt", p + new Vector3(-36, 20, -36), p + Vector3.up * 2);
            Finish(true, "six playmode camera captures");
        }
        catch (Exception e) { Finish(false, e.ToString()); }
    }
    private static void CaptureCircuit(NeonRidgeCircuit circuit, int sample, string name, float back, float sideDistance, float height)
    {
        Vector3 p = circuit.Point(sample), f = Vector3.ProjectOnPlane(circuit.Forward(sample), Vector3.up).normalized;
        Vector3 side = new Vector3(-f.z, 0, f.x);
        Capture(name, p - f * back - side * sideDistance + Vector3.up * height, p + f * 12);
    }
    private static void Capture(string name, Vector3 position, Vector3 targetPoint)
    {
        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Projektmaterial", "Vorschauen"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "NeonRidge2-" + name + "-v3.png");
        if (File.Exists(path)) throw new IOException("Preview exists: " + path);
        GameObject obj = null; RenderTexture target = null; Texture2D texture = null;
        var previous = RenderTexture.active;
        try
        {
            obj = new GameObject("Ridge photo camera"); var camera = obj.AddComponent<Camera>();
            camera.transform.position = position; camera.transform.LookAt(targetPoint); camera.farClipPlane = 1800; camera.fieldOfView = 55;
            target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32); camera.targetTexture = target; camera.Render();
            RenderTexture.active = target; texture = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); texture.Apply(); File.WriteAllBytes(path, texture.EncodeToPNG());
            camera.targetTexture = null; Debug.Log("NEON RIDGE PHOTO CREATED " + path);
        }
        finally { RenderTexture.active = previous; if (obj != null) Destroy(obj); if (target != null) Destroy(target); if (texture != null) Destroy(texture); }
    }
    private static void Finish(bool pass, string reason)
    {
        NeonRidgePhase2Photos.Cleanup(); Debug.Log("NEON RIDGE PHOTOS " + (pass ? "PASS " : "FAIL ") + reason); EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
