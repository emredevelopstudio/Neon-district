#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Actuator/API checks only: these do not prove keyboard input or a driven route.
[InitializeOnLoad]
public static class NeonPhase42CarControlsValidation
{
    private const string Flag = "NeonPhase42CarControls.Running";
    private const string OwnedKey = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string ActiveKey = "NeonDistrict.Garage.ActiveVehicle.v1";
    [Serializable] private sealed class OwnedData { public List<string> vehicleIds; }
    static NeonPhase42CarControlsValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        OwnedData owned;
        try { owned = JsonUtility.FromJson<OwnedData>(PlayerPrefs.GetString(OwnedKey, "{}")); }
        catch (ArgumentException) { Skip(); return; }
        if (owned == null || owned.vehicleIds == null || !owned.vehicleIds.Contains("bmw") || PlayerPrefs.GetString(ActiveKey, "bmw") != "bmw")
        { Skip(); return; }
        foreach (string id in new[] { "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" })
            if (!owned.vehicleIds.Contains(id) && Resources.Load<GameObject>("GarageVehicles/" + id) != null)
            { Skip(); return; }
        SessionState.SetString(Flag + ".Owned", PlayerPrefs.GetString(OwnedKey, ""));
        SessionState.SetBool(Flag + ".HadOwned", PlayerPrefs.HasKey(OwnedKey));
        SessionState.SetString(Flag + ".Active", PlayerPrefs.GetString(ActiveKey, ""));
        SessionState.SetBool(Flag + ".HadActive", PlayerPrefs.HasKey(ActiveKey));
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Skip()
    {
        Debug.LogError("PHASE42 CONTROLS SKIP: garage bootstrap could change saved ownership or active vehicle; play mode not entered");
        EditorApplication.Exit(2);
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag, false))
            new GameObject("TEMP phase 4.2 car controls test").AddComponent<NeonPhase42CarControlsRunner>();
    }
    public static void Finish(bool pass, string detail)
    {
        bool unchanged = PlayerPrefs.GetString(OwnedKey, "") == SessionState.GetString(Flag + ".Owned", "") &&
            PlayerPrefs.HasKey(OwnedKey) == SessionState.GetBool(Flag + ".HadOwned", false) &&
            PlayerPrefs.GetString(ActiveKey, "") == SessionState.GetString(Flag + ".Active", "") &&
            PlayerPrefs.HasKey(ActiveKey) == SessionState.GetBool(Flag + ".HadActive", false);
        Debug.Log("PHASE42 CONTROLS " + (pass && unchanged ? "PASS: " : "FAIL: ") + detail +
            "; garage preferences unchanged=" + unchanged +
            "; injected fields and direct methods, no keyboard, visual cockpit, dynamic skid, stopping distance or real drive verified");
        SessionState.SetBool(Flag, false);
        EditorApplication.Exit(pass && unchanged ? 0 : 1);
    }
}

public sealed class NeonPhase42CarControlsRunner : MonoBehaviour
{
    private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
    private static FieldInfo Field(Type type, string name) => type.GetField(name, PrivateInstance) ?? throw new MissingFieldException(type.Name, name);
    private static MethodInfo Method(Type type, string name) => type.GetMethod(name, PrivateInstance) ?? throw new MissingMethodException(type.Name, name);
    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        try { Check(); }
        catch (Exception e) { NeonPhase42CarControlsValidation.Finish(false, e.ToString()); }
    }
    private static void Require(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
    }
    private static void Check()
    {
        var car = FindFirstObjectByType<PrototypeCarController>();
        Require(car != null, "car missing");
        var body = car.GetComponent<Rigidbody>();
        var hud = car.GetComponent<PrototypeDrivingHUD>();
        var assists = car.GetComponent<VehicleAssistSystem>();
        var selection = car.GetComponent<VillaVehicleSelection>();
        var camera = FindFirstObjectByType<PrototypeFollowCamera>();
        Require(body != null && hud != null && assists != null && selection != null && selection.ActiveVehicleId == "bmw" && camera != null && camera.target == car.transform && car.wheels != null, "BMW, rigidbody, camera or controls missing");
        Require(car.wheels.Length >= 4, "wheel setup incomplete");
        var fixedUpdate = Method(typeof(PrototypeCarController), "FixedUpdate");
        var braking = Field(typeof(PrototypeCarController), "braking");
        var handbraking = Field(typeof(PrototypeCarController), "handbraking");
        var steering = Field(typeof(PrototypeCarController), "steering");
        Field(typeof(PrototypeCarController), "throttle").SetValue(car, 0f);
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        braking.SetValue(car, true);
        handbraking.SetValue(car, false);
        steering.SetValue(car, 0f);
        fixedUpdate.Invoke(car, null);
        int front = 0, rear = 0;
        foreach (var wheel in car.wheels)
        {
            Require(wheel != null && wheel.collider != null, "wheel collider missing");
            Require(wheel.collider.brakeTorque > 0f, "service brake not applied to wheel");
            if (wheel.steering) front++; else rear++;
        }
        Require(front > 0 && rear > 0, "front/rear wheel roles missing");
        braking.SetValue(car, false);
        handbraking.SetValue(car, true);
        fixedUpdate.Invoke(car, null);
        foreach (var wheel in car.wheels)
            Require(wheel.steering ? Mathf.Approximately(wheel.collider.brakeTorque, 0f) : wheel.collider.brakeTorque >= 3000f, "handbrake distribution incorrect");
        handbraking.SetValue(car, false);
        steering.SetValue(car, 1f);
        fixedUpdate.Invoke(car, null);
        foreach (var wheel in car.wheels)
            Require(wheel.steering ? wheel.collider.steerAngle > 0f : Mathf.Approximately(wheel.collider.steerAngle, 0f), "steering wheel angle incorrect");
        bool originalEsp = assists.EspEnabled, originalTcs = assists.TcsEnabled, originalAbs = car.absEnabled;
        assists.SetMode(VehicleAssistSystem.DriveMode.Normal);
        assists.CycleMode();
        Require(!assists.EspEnabled && !assists.TcsEnabled && car.absEnabled == originalAbs,
            "binary assist toggle must disable ESP/TCS without changing ABS");
        assists.CycleMode();
        Require(assists.EspEnabled && assists.TcsEnabled, "binary assist toggle did not restore both aids");
        assists.SetEspEnabled(false);
        Require(!assists.EspEnabled && assists.TcsEnabled && car.absEnabled == originalAbs,
            "ESP switch changed TCS or ABS");
        assists.SetTcsEnabled(false);
        assists.SetEspEnabled(true);
        Require(assists.EspEnabled && !assists.TcsEnabled && car.absEnabled == originalAbs,
            "TCS switch changed ESP or ABS");
        car.absEnabled = !originalAbs;
        Require(assists.EspEnabled && !assists.TcsEnabled, "ABS switch changed ESP/TCS");
        car.absEnabled = originalAbs;
        assists.SetMode((VehicleAssistSystem.DriveMode)1);
        Require(assists.EspEnabled && assists.TcsEnabled, "legacy assist value did not normalize to Normal");
        assists.SetMode((VehicleAssistSystem.DriveMode)99);
        Require(assists.EspEnabled && assists.TcsEnabled, "invalid assist value did not normalize to Normal");
        assists.SetAssists(originalEsp, originalTcs);
        Require(camera.GetComponent<Camera>() != null && !camera.ForceChaseView, "BMW cockpit unavailable");
        var toggle = Method(typeof(PrototypeFollowCamera), "ToggleView");
        bool first = camera.IsFirstPerson, sawCockpit = first, sawOutside = !first;
        for (int i = 0; i < 4; i++) { toggle.Invoke(camera, null); sawCockpit |= camera.IsFirstPerson; sawOutside |= !camera.IsFirstPerson; }
        Require(sawCockpit && sawOutside && camera.IsFirstPerson == first, "camera view cycle failed");
        Vector3 expected = (Vector3)Field(typeof(PrototypeDrivingHUD), "startPosition").GetValue(hud);
        body.position += Vector3.up * 3f;
        body.linearVelocity = new Vector3(1f, 0f, 0f);
        body.angularVelocity = new Vector3(0f, 1f, 0f);
        Method(typeof(PrototypeDrivingHUD), "ResetCar").Invoke(hud, null);
        Require(Vector3.Distance(body.position, expected) < 0.01f && body.linearVelocity.sqrMagnitude < 0.0001f && body.angularVelocity.sqrMagnitude < 0.0001f, "reset position or velocity failed");
        NeonPhase42CarControlsValidation.Finish(true, "WheelCollider service brake, rear handbrake and steering outputs; assist mode cycle; camera view cycle; reset position/velocity");
    }
}
#endif
