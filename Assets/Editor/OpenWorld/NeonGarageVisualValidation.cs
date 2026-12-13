#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Captures the actual showroom camera and runtime garage. PlayerPrefs are
// isolated, and no scene or user save is written by this review run.
[InitializeOnLoad]
public static class NeonGarageVisualValidation
{
    private const string Running = "NeonGarageVisualValidation.Running";
    static NeonGarageVisualValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        foreach (Type type in typeof(NeonGarageVisualValidation).Assembly.GetTypes())
        {
            if (type == typeof(NeonGarageVisualValidation) || !Attribute.IsDefined(type, typeof(InitializeOnLoadAttribute))) continue;
            foreach (string name in new[] { "Flag", "Running", "RunningKey" })
            {
                FieldInfo f = type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null && f.IsLiteral && f.FieldType == typeof(string) && SessionState.GetBool((string)f.GetRawConstantValue(), false))
                { Debug.LogError("GARAGE VISUAL NOT RUN: another validation is pending: " + type.Name); EditorApplication.Exit(1); return; }
            }
        }
        foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
            string source = File.ReadAllText(path);
            if (!Regex.IsMatch(source, @"\bPlayerPrefs\s*\.")) continue;
            if (source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") && !source.Contains("UnityEngine.PlayerPrefs")) continue;
            Debug.LogError("GARAGE VISUAL NOT RUN: unisolated PlayerPrefs in " + path); EditorApplication.Exit(1); return;
        }
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(Running, true);
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP garage visual review").AddComponent<NeonGarageVisualValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonGarageVisualValidationRunner : MonoBehaviour
{
    private static readonly string[] Ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private PrototypeCarController car;
    private NeonVehicleLightingSystem lights;
    private PrototypeFollowCamera follow;
    private Camera cameraView;
    private FieldInfo brake, reverse;
    private string output;
    private float started;
    private bool done;
    private IEnumerator Start()
    {
        started = Time.realtimeSinceStartup;
        yield return null;
        yield return new WaitForFixedUpdate();
        car = FindFirstObjectByType<PrototypeCarController>();
        var selection = FindFirstObjectByType<VillaVehicleSelection>();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        follow = FindFirstObjectByType<PrototypeFollowCamera>();
        if (car == null || selection == null || transition == null || collection == null || follow == null || walker == null)
        { Finish(false, "scene components unavailable"); yield break; }
        cameraView = follow.GetComponent<Camera>();
        lights = car.GetComponent<NeonVehicleLightingSystem>();
        var horn = car.GetComponent<NeonVehicleHorn>();
        brake = typeof(PrototypeCarController).GetField("braking", Private);
        reverse = typeof(PrototypeCarController).GetField("displayReverse", Private);
        if (cameraView == null || lights == null || horn == null || brake == null || reverse == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
        { Finish(false, "camera, signal system, controller fields or graphics device unavailable"); yield break; }
        cameraView.aspect = 1600f / 900f;
        foreach (string id in Ids)
            if (!collection.TryAddOwnedVehicle(id)) { Finish(false, id + ": cannot enable isolated ownership"); yield break; }
        if (!transition.EnterVilla()) { Finish(false, "villa entry failed"); yield break; }
        yield return new WaitForSeconds(2f); // Let the garage reflection probe finish its initial capture.
        MethodInfo enterCar = typeof(GarageFirstPerson).GetMethod("EnterCar", Private);
        MethodInfo exitCar = typeof(GarageFirstPerson).GetMethod("ExitCar", Private);
        if (enterCar == null || exitCar == null) { Finish(false, "garage entry methods unavailable"); yield break; }
        output = Path.Combine("Projektmaterial", "Vorschauen", "Showroom_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss"));
        Directory.CreateDirectory(output);
        foreach (string id in Ids)
        {
            if (id != selection.ActiveVehicleId && !selection.TrySelect(id)) { Finish(false, id + ": model selection failed"); yield break; }
            yield return null;
            enterCar.Invoke(walker, null);
            if (walker.IsOnFoot || !car.enabled) { Finish(false, id + ": could not enter vehicle"); yield break; }
            lights.ResetForVehicleSelection();
            follow.enabled = true;
            follow.SetShowroomActive(true);
            yield return Capture(id, "front", 180f, "off");
            // A frame after the camera settles also allows the wheel visual
            // LateUpdate callbacks to apply the current suspension poses.
            yield return null;
            LogWheelClearance(id, transition.InteriorFloor);
            Debug.Log("GARAGE SHOWROOM BOUNDS: " + id + " " + follow.ShowroomBounds);
            yield return Capture(id, "heck", 0f, "off");
            yield return Capture(id, "dreiviertel", 135f, "off");
            yield return Capture(id, "scheinwerfer", 180f, "head");
            yield return Capture(id, "dreiviertel_scheinwerfer", 135f, "head");
            yield return Capture(id, "bremslicht", 0f, "brake");
            yield return Capture(id, "rueckfahrlicht", 0f, "reverse");
            yield return Capture(id, "blinker", 0f, "indicator");
            AudioSource hornSource = horn.HornSource;
            if (hornSource == null || hornSource.clip == null || !hornSource.isActiveAndEnabled)
            { Finish(false, id + ": horn source or loaded clip missing"); yield break; }
            horn.SetHornPressed(true);
            bool hornStarted = hornSource.isPlaying;
            horn.SetHornPressed(false);
            bool hornStopped = !hornSource.isPlaying;
            if (!hornStopped) { Finish(false, id + ": horn source did not stop"); yield break; }
            if (!hornStarted)
            {
                // Some automated Unity sessions have no usable audio device;
                // a negative result there cannot establish a gameplay defect.
                if (!Application.isBatchMode) { Finish(false, id + ": horn source did not start"); yield break; }
                Debug.LogWarning("GARAGE HORN UNCONFIRMED: " + id + "; AudioSource.isPlaying was false in batch mode; check audio device and repeat interactively");
            }
            else Debug.Log("GARAGE HORN SOURCE START/STOP PASS: " + id + "; isPlaying changed as expected (audibility not tested)");
            follow.SetShowroomActive(false);
            exitCar.Invoke(walker, null);
            if (!walker.IsOnFoot) { Finish(false, id + ": could not exit vehicle"); yield break; }
            Debug.Log("GARAGE VISUAL CAPTURED: " + id);
        }
        Finish(true, "all five vehicle views and individual light states captured; horn source results logged separately, audibility not tested: " + output);
    }

    // Diagnostic only: never move the car or its colliders. These are world
    // axis-aligned renderer bounds, not exact tire contact points; cambered or
    // rotated wheel meshes can extend their bounding box below the actual tyre.
    // An unrecognised/incomplete wheel hierarchy is reported as unavailable.
    private void LogWheelClearance(string id, Collider floor)
    {
        if (floor == null) { Debug.Log("GARAGE WHEEL CLEARANCE: " + id + ": floor unavailable"); return; }
        string prefix;
        switch (id)
        {
            case "bmw": prefix = "BMW steering pivot "; break;
            case "c63_coupe": prefix = "C63 steering pivot "; break;
            case "bmw_m4_f82": prefix = "F82 steering pivot "; break;
            case "bmw_m4_g82": prefix = "G82 steering pivot "; break;
            default:
                Debug.Log("GARAGE WHEEL CLEARANCE: " + id + ": unavailable (no verified four-wheel renderer groups)");
                return;
        }
        float floorTop = floor.bounds.max.y;
        Transform[] parts = car.GetComponentsInChildren<Transform>(true);
        for (int wheel = 1; wheel <= 4; wheel++)
        {
            Transform group = null;
            int matches = 0;
            foreach (Transform part in parts)
                if (part.name == prefix + wheel && part.gameObject.activeInHierarchy) { group = part; matches++; }
            if (matches != 1)
            {
                Debug.Log("GARAGE WHEEL CLEARANCE: " + id + " wheel " + wheel + ": unavailable (group matches=" + matches + ")");
                continue;
            }
            float bottom = float.PositiveInfinity;
            int count = 0;
            foreach (Renderer renderer in group.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                bottom = Mathf.Min(bottom, renderer.bounds.min.y);
                count++;
            }
            if (count == 0)
            {
                Debug.Log("GARAGE WHEEL CLEARANCE: " + id + " wheel " + wheel + ": unavailable (no active renderer)");
                continue;
            }
            Debug.Log("GARAGE WHEEL CLEARANCE: " + id + " wheel " + wheel +
                "; rendererBoundsBottom=" + bottom.ToString("F4") + "m; garageFloorTop=" + floorTop.ToString("F4") +
                "m; difference=" + ((bottom - floorTop) * 1000f).ToString("F1") + "mm; renderers=" + count +
                "; approximate world AABB, not exact tyre contact");
        }
    }
    private IEnumerator Capture(string id, string label, float yaw, string state)
    {
        lights.ResetForVehicleSelection();
        brake.SetValue(car, false); reverse.SetValue(car, false);
        follow.SetShowroomView(yaw, 10f, 1f);
        yield return new WaitForSeconds(1.3f);
        // State and capture are performed together so normal input processing
        // cannot clear these test inputs before the actual camera renders.
        if (state == "head") lights.SetControls(false, false, false, true, false);
        if (state == "brake") brake.SetValue(car, true);
        if (state == "reverse") reverse.SetValue(car, true);
        if (state == "indicator")
        {
            lights.SetControls(false, false, true, false, false);
            while (Mathf.Repeat(Time.time, 2f / 3f) >= 1f / 3f) yield return null;
        }
        lights.RefreshLights();
        var rt = new RenderTexture(1600, 900, 24);
        var previousTarget = cameraView.targetTexture;
        var previousActive = RenderTexture.active;
        cameraView.targetTexture = rt;
        cameraView.Render(); RenderTexture.active = rt;
        var image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); image.Apply();
        File.WriteAllBytes(Path.Combine(output, id + "_" + label + ".png"), image.EncodeToPNG());
        cameraView.targetTexture = previousTarget; RenderTexture.active = previousActive;
        rt.Release(); Destroy(rt); Destroy(image);
    }
    private void Update() { if (!done && Time.realtimeSinceStartup - started > 180f) Finish(false, "timed out"); }
    private void Finish(bool success, string detail)
    {
        if (done) return;
        done = true;
        if (cameraView != null) cameraView.ResetAspect();
        Debug.Log("NEON GARAGE VISUAL " + (success ? "PASS: " : "FAIL: ") + detail);
        NeonGarageVisualValidation.Cleanup();
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
