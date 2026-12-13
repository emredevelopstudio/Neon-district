#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// STAGED TEST, not yet run. Copy to Assets/Editor/OpenWorld when coordinated.
// -executeMethod NeonSvjRealCockpitValidation.Run -batchmode -muteaudio
// -neon-mute-audio; do NOT pass -quit (the play-mode test exits itself).
// Uses actual scene + actual race-selection API + actual game camera. Telemetry
// is injected while physics is paused; it is not a manual driving test.
[InitializeOnLoad]
public static class NeonSvjRealCockpitValidation
{
    private const string Running = "NeonSvjRealCockpitValidation.Running";
    static NeonSvjRealCockpitValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("SVJ real cockpit validation").AddComponent<NeonSvjRealCockpitValidationRunner>();
    }
    public static void Finish(bool pass, string message)
    {
        SessionState.SetBool(Running, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
        Debug.Log("SVJ REAL COCKPIT " + (pass ? "PASS: " : "FAIL: ") + message);
        EditorApplication.Exit(pass ? 0 : 1);
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonSvjRealCockpitValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private const int Width = 1280, Height = 720;
    private SimulationMode previousPhysics;
    private bool physicsChanged;
    private PrototypeCarController car;
    private VillaVehicleSelection selection;
    private Rigidbody body;
    private PrototypeFollowCamera follow;
    private Camera cameraView;
    private SVJDashboard dashboard;
    private Renderer speedOverlay, gearOverlay;
    private FieldInfo gearField, reverseField, rpmField;
    private string folder;

    private IEnumerator Start()
    {
        IEnumerator test = RunChecks();
        while (true)
        {
            object current = null; bool more;
            try { more = test.MoveNext(); if (more) current = test.Current; }
            catch (Exception e) { Finish(false, e.ToString()); yield break; }
            if (!more) yield break;
            yield return current;
        }
    }
    private IEnumerator RunChecks()
    {
        yield return null; yield return new WaitForFixedUpdate();
        car = FindFirstObjectByType<PrototypeCarController>();
        selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        follow = FindFirstObjectByType<PrototypeFollowCamera>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        cameraView = follow != null ? follow.GetComponent<Camera>() : null;
        Require(car != null && selection != null && collection != null && follow != null && body != null && cameraView != null,
            "actual scene car, selection, collection or follow camera missing");
        Require(selection.BeginRaceSelection(), "could not start nonpersistent selection");
        Require(selection.TrySelectRaceVehicle("lamborghini_svj", collection), "actual SVJ selection failed");
        Require(selection.ActiveVehicleId == "lamborghini_svj", "SVJ is not active");
        var selected = car.transform.Find("Selected car - lamborghini_svj");
        Require(selected != null, "selected SVJ prefab visual missing");
        dashboard = selected.GetComponent<SVJDashboard>();
        Require(dashboard != null && dashboard.Ready, "actual SVJ dashboard not ready");
        speedOverlay = GetOverlay("speedObject"); gearOverlay = GetOverlay("gearObject");
        Require(speedOverlay != null && gearOverlay != null && speedOverlay.enabled && gearOverlay.enabled,
            "dashboard speed/gear renderer missing or disabled");

        // Keep the car and light stable without altering saved settings. The
        // actual camera continues to position itself using its normal LateUpdate.
        previousPhysics = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script; physicsChanged = true;
        car.enabled = false; body.isKinematic = false; body.useGravity = false;
        body.position = new Vector3(0f, .8f, 25f); body.rotation = Quaternion.identity;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        car.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
        car.EngineRunning = true;
        gearField = typeof(PrototypeCarController).GetField("displayGear", Private);
        reverseField = typeof(PrototypeCarController).GetField("displayReverse", Private);
        rpmField = typeof(PrototypeCarController).GetField("engineRpm", Private);
        MethodInfo toggle = typeof(PrototypeFollowCamera).GetMethod("ToggleView", Private);
        Require(gearField != null && reverseField != null && rpmField != null && toggle != null, "telemetry or camera hooks missing");

        // Selection itself calls SetVehicleCockpit; explicitly use the actual
        // method here as well, then toggle the game camera into cockpit mode.
        follow.SetVehicleCockpit("lamborghini_svj");
        Require(follow.enabled && !follow.ForceChaseView, "game camera forbids cockpit view");
        for (int i = 0; i < 4 && !follow.IsFirstPerson; i++) toggle.Invoke(follow, null);
        yield return null; yield return null;
        Require(follow.IsFirstPerson, "game camera did not enter cockpit view");
        Require(Vector3.Distance(follow.DriverEyeLocal, new Vector3(-.4f, .25f, -.066f)) < .001f,
            "selected car did not configure the expected cockpit eye");
        CheckCamera();
        folder = Path.GetFullPath("Projektmaterial/Vorschauen/SVJ-Spielkamera"); Directory.CreateDirectory(folder);

        SetReadings(0f, 0, 900f);
        yield return null; yield return null;
        CheckCamera();
        VerifyAndSave("0-N", 0, "N");
        SetReadings(120f, 3, 4500f);
        yield return null; yield return null;
        CheckCamera();
        VerifyAndSave("120-3", 120, "3");
        Finish(true, "actual selection and active cockpit camera; 0/N and 120/3 telemetry; speed and gear change camera pixels separately; screenshots require human review; no manual driving");
    }
    private Renderer GetOverlay(string field)
    {
        var go = typeof(SVJDashboard).GetField(field, Private)?.GetValue(dashboard) as GameObject;
        return go != null ? go.GetComponent<Renderer>() : null;
    }
    private void SetReadings(float kmh, int gear, float rpm)
    {
        body.linearVelocity = car.transform.forward * (kmh / 3.6f);
        body.angularVelocity = Vector3.zero; gearField.SetValue(car, gear); reverseField.SetValue(car, false); rpmField.SetValue(car, rpm);
        dashboard.UpdateReadings(car.SpeedKmh, car.GearLabel);
    }
    private void CheckCamera()
    {
        Vector3 eye = car.transform.TransformPoint(follow.DriverEyeLocal);
        Require(Vector3.Distance(cameraView.transform.position, eye) < .08f, "game camera moved away from the configured driver eye");
        Require(Vector3.Dot(cameraView.transform.forward, car.transform.forward) > .98f, "camera does not look forward");
        Require(Mathf.Abs(cameraView.nearClipPlane - .05f) < .005f, "game cockpit near clip not applied");
    }
    private void VerifyAndSave(string label, int speed, string gear)
    {
        Require(Mathf.Abs(car.SpeedKmh - speed) < 1f && car.GearLabel == gear,
            "controller telemetry mismatch for " + label + ": " + car.SpeedKmh + "/" + car.GearLabel);
        dashboard.UpdateReadings(car.SpeedKmh, car.GearLabel);
        Require(dashboard.DisplayedSpeed == speed && dashboard.DisplayedGear == gear,
            "dashboard did not read the expected telemetry for " + label);
        Color32[] both = Capture(Path.Combine(folder, label + ".png"));
        // An unchanged second render estimates temporal/postprocessing noise;
        // do not count ordinary render fluctuations as visible text.
        Color32[] control = Capture(null);
        speedOverlay.enabled = false;
        Color32[] noSpeed;
        try { noSpeed = Capture(null); } finally { speedOverlay.enabled = true; }
        gearOverlay.enabled = false;
        Color32[] noGear;
        try { noGear = Capture(null); } finally { gearOverlay.enabled = true; }
        int speedPixels = ChangedInProjectedBounds(both, noSpeed, speedOverlay);
        int gearPixels = ChangedInProjectedBounds(both, noGear, gearOverlay);
        int speedNoise = ChangedInProjectedBounds(both, control, speedOverlay);
        int gearNoise = ChangedInProjectedBounds(both, control, gearOverlay);
        Debug.Log("SVJ REAL COCKPIT " + label + " speedPixels=" + speedPixels + " gearPixels=" + gearPixels +
            " controlNoise=" + speedNoise + "/" + gearNoise + " cameraEye=" + follow.DriverEyeLocal + " fov=" + cameraView.fieldOfView);
        Require(speedPixels >= Mathf.Max(4, speedNoise * 2 + 2), "speed overlay not distinguishable from render noise in the game camera for " + label);
        Require(gearPixels >= Mathf.Max(4, gearNoise * 2 + 2), "gear overlay not distinguishable from render noise in the game camera for " + label);
    }
    private Color32[] Capture(string path)
    {
        var oldTarget = cameraView.targetTexture; var oldActive = RenderTexture.active;
        var rt = new RenderTexture(Width, Height, 24); var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        try
        {
            cameraView.targetTexture = rt; cameraView.Render(); RenderTexture.active = rt;
            image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0); image.Apply();
            if (path != null) File.WriteAllBytes(path, image.EncodeToPNG());
            return image.GetPixels32();
        }
        finally { cameraView.targetTexture = oldTarget; RenderTexture.active = oldActive; Destroy(image); Destroy(rt); }
    }
    private int ChangedInProjectedBounds(Color32[] a, Color32[] b, Renderer renderer)
    {
        Bounds bounds = renderer.bounds; Vector3 min = bounds.min, max = bounds.max;
        float x0 = 1f, x1 = 0f, y0 = 1f, y1 = 0f; int inFront = 0;
        // Match the 16:9 render target even if the batch editor Game view has
        // another aspect ratio; otherwise the projected pixel region is wrong.
        var oldTarget = cameraView.targetTexture;
        var projectionTarget = new RenderTexture(Width, Height, 24);
        try
        {
            cameraView.targetTexture = projectionTarget;
            for (int i = 0; i < 8; i++)
            {
                var p = new Vector3((i&1) == 0 ? min.x : max.x, (i&2) == 0 ? min.y : max.y, (i&4) == 0 ? min.z : max.z);
                Vector3 q = cameraView.WorldToViewportPoint(p); if (q.z <= cameraView.nearClipPlane) continue;
                inFront++; x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); y0 = Mathf.Min(y0, q.y); y1 = Mathf.Max(y1, q.y);
            }
        }
        finally { cameraView.targetTexture = oldTarget; Destroy(projectionTarget); }
        if (inFront == 0 || x1 < 0 || x0 > 1 || y1 < 0 || y0 > 1) return 0;
        int left = Mathf.Clamp(Mathf.FloorToInt(x0*Width)-2, 0, Width-1), right = Mathf.Clamp(Mathf.CeilToInt(x1*Width)+2, 0, Width-1);
        int bottom = Mathf.Clamp(Mathf.FloorToInt(y0*Height)-2, 0, Height-1), top = Mathf.Clamp(Mathf.CeilToInt(y1*Height)+2, 0, Height-1);
        int changed = 0;
        for (int y = bottom; y <= top; y++) for (int x = left; x <= right; x++)
        {
            int k = y*Width+x;
            int delta = Mathf.Abs(a[k].r-b[k].r)+Mathf.Abs(a[k].g-b[k].g)+Mathf.Abs(a[k].b-b[k].b);
            if (delta >= 18) changed++;
        }
        return changed;
    }
    private static void Require(bool condition, string detail) { if (!condition) throw new InvalidOperationException(detail); }
    private void Finish(bool passed, string detail)
    {
        if (physicsChanged) Physics.simulationMode = previousPhysics;
        NeonSvjRealCockpitValidation.Finish(passed, detail);
    }
}
#endif
