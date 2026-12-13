#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Run either entry point without -quit. Each tests the actual selection, entry,
// villa exit and WheelCollider drive with scripted input after one road placement.
[InitializeOnLoad]
public static class NeonM4DriveValidation
{
    private const string Flag = "NeonM4DriveValidation.Running";
    private const string Vehicle = "NeonM4DriveValidation.Vehicle";
    private const string Owned = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string Active = "NeonDistrict.Garage.ActiveVehicle.v1";
    static NeonM4DriveValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void RunF82() { Run("bmw_m4_f82"); }
    public static void RunG82() { Run("bmw_m4_g82"); }
    private static void Run(string vehicle)
    {
        SavePref(Owned, "Owned"); SavePref(Active, "Active");
        PlayerPrefs.SetString(Owned, "{\"vehicleIds\":[\"bmw\",\"c63_coupe\",\"bmw_m4_f82\",\"bmw_m4_g82\"]}");
        PlayerPrefs.SetString(Active, "bmw"); PlayerPrefs.Save();
        SessionState.SetString(Vehicle, vehicle); SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void SavePref(string key, string name)
    {
        SessionState.SetBool(Flag + ".Had" + name, PlayerPrefs.HasKey(key));
        SessionState.SetString(Flag + ".Value" + name, PlayerPrefs.GetString(key, ""));
    }
    private static void RestorePref(string key, string name)
    {
        if (SessionState.GetBool(Flag + ".Had" + name, false)) PlayerPrefs.SetString(key, SessionState.GetString(Flag + ".Value" + name, ""));
        else PlayerPrefs.DeleteKey(key);
        SessionState.EraseString(Flag + ".Value" + name);
    }
    public static void Restore()
    {
        if (!SessionState.GetBool(Flag, false)) return;
        RestorePref(Owned, "Owned"); RestorePref(Active, "Active"); PlayerPrefs.Save();
        SessionState.SetBool(Flag, false);
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP M4 drive validation").AddComponent<NeonM4DriveValidationRunner>().vehicleId = SessionState.GetString(Vehicle, "");
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonM4DriveValidationRunner : MonoBehaviour
{
    public string vehicleId;
    private PrototypeCarController car;
    private Rigidbody body;
    private FieldInfo throttle, steering, brake, handbrake;
    private bool drive;
    private int groundedSteps;
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        if (transition == null || walker == null || car == null || body == null || Resources.Load<GameObject>("GarageVehicles/" + vehicleId) == null)
        { Finish(false, "missing vehicle or garage components"); yield break; }
        var type = typeof(PrototypeCarController);
        throttle = type.GetField("throttle", Private); steering = type.GetField("steering", Private);
        brake = type.GetField("braking", Private); handbrake = type.GetField("handbraking", Private);
        if (throttle == null || steering == null || brake == null || handbrake == null)
        { Finish(false, "controller inputs unavailable"); yield break; }
        if (!transition.EnterVilla()) { Finish(false, "could not enter villa"); yield break; }
        yield return null;
        var selection = car.GetComponent<VillaVehicleSelection>();
        var parked = GameObject.Find("Villa parked - " + vehicleId);
        var character = walker.PlayerTransform != null ? walker.PlayerTransform.GetComponent<CharacterController>() : null;
        if (selection == null || parked == null || character == null)
        { Finish(false, "showroom selection or parked vehicle missing"); yield break; }
        character.enabled = false;
        character.transform.position = parked.transform.position + new Vector3(0f, .06f, 2.7f);
        character.enabled = true; Physics.SyncTransforms();
        if (!selection.TrySelect(vehicleId) || selection.ActiveVehicleId != vehicleId)
        { Finish(false, "vehicle selection failed"); yield break; }
        yield return null;
        var enter = typeof(GarageFirstPerson).GetMethod("EnterCar", Private);
        if (enter == null) { Finish(false, "entry method missing"); yield break; }
        enter.Invoke(walker, null);
        if (walker.IsOnFoot || !car.enabled || car.transform.Find("Selected car - " + vehicleId) == null)
        { Finish(false, "could not enter selected vehicle"); yield break; }
        if (!transition.LeaveVilla()) { Finish(false, "could not leave villa"); yield break; }
        // Single setup placement on the existing road for a short straight-line test.
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, .8f, 25f); body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
        car.EngineRunning = true;
        yield return new WaitForSeconds(2f);
        Vector3 start = body.position;
        drive = true;
        yield return new WaitForSeconds(4f);
        drive = false;
        float distance = Vector3.Dot(body.position - start, Vector3.forward);
        bool passed = selection.ActiveVehicleId == vehicleId && groundedSteps > 0 && distance > 5f && car.SpeedKmh > 3f && body.position.y > -2f;
        Finish(passed, "vehicle=" + vehicleId + ", forward distance=" + distance.ToString("F1") + "m, speed=" + car.SpeedKmh.ToString("F1") + "km/h, grounded steps=" + groundedSteps);
    }
    private void LateUpdate()
    {
        if (!drive || car == null) return;
        throttle.SetValue(car, 1f); steering.SetValue(car, 0f); brake.SetValue(car, false); handbrake.SetValue(car, false);
    }
    private void FixedUpdate()
    {
        if (!drive || car == null || car.wheels == null) return;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) { groundedSteps++; break; }
    }
    private static void Finish(bool pass, string detail)
    {
        NeonM4DriveValidation.Restore();
        Debug.Log("NEON M4 DRIVE " + (pass ? "PASS: " : "FAIL: ") + detail + "; scripted input, setup teleport, not a keyboard or visual test");
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
