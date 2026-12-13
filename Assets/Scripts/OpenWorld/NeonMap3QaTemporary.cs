using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;

// Available only when the explicit diagnostic argument is supplied.
public sealed class NeonMap3QaTemporary : MonoBehaviour
{
    private PrototypeCarController car;
    private FieldInfo throttle, steering, braking, handbraking, manual;
    private bool driving, turn, capturedTurn, capturedNormal;
    private float started, startHeading;
    private int shots;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-map3-qa") >= 0)
            new GameObject("Temporary map 3 QA").AddComponent<NeonMap3QaTemporary>();
    }
    private IEnumerator Start()
    {
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        yield return null; yield return null;
        car = FindFirstObjectByType<PrototypeCarController>();
        var select = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var method = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private);
        if (car == null || select == null || method == null || !(bool)method.Invoke(select, new object[] { "bmw_m4_f82", false }))
        { Debug.LogError("MAP3 QA setup failed: F82"); yield break; }
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        if (NeonPauseMenu.IsPaused && pause != null) typeof(NeonPauseMenu).GetMethod("Resume", Private)?.Invoke(pause, null);
        Rigidbody body = car.GetComponent<Rigidbody>();
        if (body == null) { Debug.LogError("MAP3 QA setup failed: rigidbody"); yield break; }
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, .8f, 200f); body.rotation = Quaternion.identity;
        Physics.SyncTransforms(); car.ClearDriverInput(); car.EngineRunning = true;
        var type = typeof(PrototypeCarController);
        throttle = type.GetField("throttle", Private); steering = type.GetField("steering", Private);
        braking = type.GetField("braking", Private); handbraking = type.GetField("handbraking", Private); manual = type.GetField("manualTransmission", Private);
        Debug.Log("MAP3 QA READY: F82, 1920x1080, diagnostic=" + NeonSaveSystem.IsDiagnosticRun);
    }
    private void Update()
    {
        if (car == null) return;
        if (Input.GetKeyDown(KeyCode.F8)) Capture("manual");
        if (Input.GetKeyDown(KeyCode.F9) && throttle != null && manual != null)
        { driving = true; turn = true; capturedTurn = capturedNormal = false; started = Time.realtimeSinceStartup; startHeading = car.transform.eulerAngles.y; manual.SetValue(car, false); Debug.Log("MAP3 QA DRIVE started: scripted controls, one initial placement"); }
    }
    private void LateUpdate()
    {
        if (!driving || car == null) return;
        float elapsed = Time.realtimeSinceStartup - started;
        float angle = Mathf.Abs(Mathf.DeltaAngle(startHeading, car.transform.eulerAngles.y));
        if (!capturedNormal && car.SpeedKmh >= 30f)
        { capturedNormal = true; Capture("normal-drive"); }
        if (!capturedTurn && angle >= 18f && car.SpeedKmh >= 5f)
        { capturedTurn = true; Capture("curve"); Debug.Log("MAP3 QA CURVE: speed=" + car.SpeedKmh + " heading change=" + angle + " pos=" + car.transform.position); }
        if (elapsed > 12f || angle > 80f || Mathf.Abs(car.transform.position.x) > 80f)
        { driving = false; car.ClearDriverInput(); Debug.Log("MAP3 QA DRIVE END: speed=" + car.SpeedKmh + " heading change=" + angle + " curve=" + capturedTurn); return; }
        throttle.SetValue(car, car.SpeedKmh < 36f ? .55f : 0f);
        steering.SetValue(car, turn && car.transform.position.z >= 235f ? .55f : 0f);
        braking.SetValue(car, false); handbraking.SetValue(car, false);
    }
    private void Capture(string label)
    {
        string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
        string file = Path.Combine(project, "Projektmaterial", "Vorschauen", "Map3-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + (++shots) + "-" + label + ".png");
        ScreenCapture.CaptureScreenshot(file);
        var map = FindFirstObjectByType<NeonWorldMap>();
        Debug.Log("MAP3 QA SCREENSHOT: " + file + "; speed=" + car.SpeedKmh + "; map=" + (map != null && map.IsOpen));
    }
}
