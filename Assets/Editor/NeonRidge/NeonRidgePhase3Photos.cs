#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// These are real editor Playmode renders. The car is positioned by the test;
// they do not establish a manual drive or performance on a Windows player.
[InitializeOnLoad]
public static class NeonRidgePhase3Photos
{
    private const string Flag = "NeonRidgePhase3Photos.Active";
    static NeonRidgePhase3Photos() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Ridge Phase 3 photo runner").AddComponent<NeonRidgePhase3PhotosRunner>();
        if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }

    public static void Cleanup()
    {
        Time.timeScale = 1;
        SessionState.SetBool(Flag, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonRidgePhase3PhotosRunner : MonoBehaviour
{
    private string runId;
    private NeonRidgeSession session;
    private PrototypeCarController car;
    private PrototypeFollowCamera follow;
    private NeonRidgeCircuit circuit;

    private IEnumerator Start()
    {
        yield return null;
        runId = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        if (!StartSession()) yield break;
        for (int i = 0; i < 30; i++) yield return null;

        if (!CaptureFixedViews()) yield break;
        if (!PrepareCockpit()) yield break;
        for (int i = 0; i < 12; i++) yield return null;
        if (!CaptureCockpitAndReturn()) yield break;
        for (int i = 0; i < 45; i++) yield return null;
        if (!CaptureEntrance()) yield break;
        Finish(true, "seven Playmode views; actual cockpit camera with test-positioned stationary car");
    }

    private bool StartSession()
    {
        try
        {
            car = FindFirstObjectByType<PrototypeCarController>();
            if (car == null) throw new Exception("car missing");
            session = car.GetComponent<NeonRidgeSession>();
            Rigidbody body = car.GetComponent<Rigidbody>();
            if (session == null || body == null) throw new Exception("session components missing");
            body.position = NeonRidgeEntrance.Center + Vector3.up * .8f;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.transform.SetPositionAndRotation(body.position, body.rotation);
            Physics.SyncTransforms();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            if (!session.OpenEntrance() || !session.StartRace()) throw new Exception("session start failed");
            timer.Stop();
            Debug.Log("NEON RIDGE 3 EDITOR LOAD seconds=" + timer.Elapsed.TotalSeconds.ToString("F2") +
                " unityAllocatedMB=" + (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576.0).ToString("F1") +
                "; editor measurement, not a player benchmark");
            circuit = FindFirstObjectByType<NeonRidgeCircuit>();
            if (circuit == null) throw new Exception("circuit missing");
            return true;
        }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
    }

    private bool CaptureFixedViews()
    {
        try
        {
            // Match the Phase 2 v3 camera coordinates exactly for comparison.
            CaptureCircuit(0, "Start", 70, 40, 32);
            CaptureCircuit(200, "Wald", 48, 32, 22);
            CaptureCircuit(425, "Kurve", 48, 35, 25);
            CaptureCircuit(710, "Box", 65, -40, 24);
            // Extra lower viewpoint on the already documented steep section.
            CaptureCircuit(425, "Gefaelle", 24, -12, 9);
            return true;
        }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
    }

    private bool PrepareCockpit()
    {
        try
        {
            Rigidbody body = car.GetComponent<Rigidbody>();
            follow = FindFirstObjectByType<PrototypeFollowCamera>();
            if (body == null || follow == null || !follow.enabled || follow.target != car.transform)
                throw new Exception("active vehicle follow camera missing");
        int sample = 705;
            Vector3 forward = Vector3.ProjectOnPlane(circuit.Forward(sample), Vector3.up).normalized;
            Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.position = circuit.Point(sample) + Vector3.up * .9f; body.rotation = rotation;
            body.transform.SetPositionAndRotation(body.position, body.rotation);
            body.constraints = RigidbodyConstraints.FreezeAll;
            Physics.SyncTransforms();
            MethodInfo toggle = typeof(PrototypeFollowCamera).GetMethod("ToggleView", BindingFlags.Instance | BindingFlags.NonPublic);
            if (toggle == null || follow.ForceChaseView) throw new Exception("cockpit view unavailable");
            for (int i = 0; i < 4 && !follow.IsFirstPerson; i++) toggle.Invoke(follow, null);
            if (!follow.IsFirstPerson) throw new Exception("could not select actual cockpit view");
            return true;
        }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
    }

    private bool CaptureCockpitAndReturn()
    {
        try
        {
            if (follow == null || !follow.IsFirstPerson) throw new Exception("cockpit view changed");
            Camera gameCamera = follow.GetComponent<Camera>();
            if (gameCamera == null) throw new Exception("game camera missing");
            CaptureFromCamera(gameCamera, "Fahrerperspektive");
            if (!session.Leave()) throw new Exception("return to open world failed");
            return true;
        }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
    }

    private bool CaptureEntrance()
    {
        try
        {
            Vector3 p = NeonRidgeEntrance.Center;
            CaptureFixed("Zufahrt", p + new Vector3(-36, 20, -36), p + Vector3.up * 2);
            return true;
        }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
    }

    private void CaptureCircuit(int sample, string name, float back, float sideDistance, float height)
    {
        Vector3 p = circuit.Point(sample), f = Vector3.ProjectOnPlane(circuit.Forward(sample), Vector3.up).normalized;
        Vector3 side = new Vector3(-f.z, 0, f.x);
        CaptureFixed(name, p - f * back - side * sideDistance + Vector3.up * height, p + f * 12);
    }

    private void CaptureFixed(string name, Vector3 position, Vector3 targetPoint)
    {
        GameObject obj = new GameObject("Ridge Phase 3 photo camera");
        try
        {
            Camera camera = obj.AddComponent<Camera>(); camera.enabled = false;
            camera.transform.position = position; camera.transform.LookAt(targetPoint);
            camera.farClipPlane = 1800; camera.fieldOfView = 55;
            CaptureFromCamera(camera, name);
        }
        finally { Destroy(obj); }
    }

    private void CaptureFromCamera(Camera camera, string name)
    {
        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Projektmaterial", "Vorschauen"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "NeonRidge3-" + name + "-" + runId + ".png");
        if (File.Exists(path)) throw new IOException("preview already exists: " + path);
        RenderTexture target = null; Texture2D pixels = null;
        RenderTexture oldActive = RenderTexture.active, oldTarget = camera.targetTexture;
        try
        {
            target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            pixels = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); pixels.Apply();
            // CreateNew guarantees a concurrent or previous result is never overwritten.
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { byte[] png = pixels.EncodeToPNG(); output.Write(png, 0, png.Length); }
            Debug.Log("NEON RIDGE 3 PHOTO CREATED " + path);
        }
        finally
        {
            camera.targetTexture = oldTarget; RenderTexture.active = oldActive;
            if (target != null) { target.Release(); Destroy(target); }
            if (pixels != null) Destroy(pixels);
        }
    }

    private void Finish(bool pass, string reason)
    {
        if (!pass && session != null && session.SessionActive)
        {
            try { session.Leave(); } catch (Exception e) { Debug.LogError("Ridge photo cleanup: " + e); }
        }
        Debug.Log("NEON RIDGE 3 PHOTOS " + (pass ? "PASS " : "FAIL ") + reason);
        NeonRidgePhase3Photos.Cleanup();
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
