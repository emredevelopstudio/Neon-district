#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Opt-in, non-persistent editor checks. Trial uses the real scene after a
// conservative garage preflight; drivetrain uses an empty temporary scene.
[InitializeOnLoad]
public static class NeonPhase44GameplayValidation
{
    private const string Flag = "NeonPhase44GameplayValidation.Running";
    private const string Owned = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string Active = "NeonDistrict.Garage.ActiveVehicle.v1";
    private const string Profile = "NeonDistrict.Workshop.Profile.v1.bmw.";
    private const string Tuning = "NeonDistrict.VehicleTuning.";
    private static readonly string[] IntKeys = {
        Tuning + "Engine", Tuning + "Transmission", Tuning + "Tires", Tuning + "Nitro",
        Tuning + "Nitro.bmw", Tuning + "GearCount.bmw", Tuning + "GearCount.bmw_m4_f82", Tuning + "GearCount.bmw_m4_g82"
    };
    [Serializable] private sealed class OwnedData { public List<string> vehicleIds; }
    static NeonPhase44GameplayValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void RunTrial() { Begin(true); }
    public static void RunDrivetrain() { Begin(false); }

    private static void Begin(bool trial)
    {
        // The isolated preference shim is opt-in for another diagnostic. If it
        // remains armed, its view differs from UnityEngine.PlayerPrefs.
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
        { Debug.LogError("PHASE44 GAMEPLAY SKIP: isolated editor preferences armed; no Playmode entered"); EditorApplication.Exit(2); return; }
        if (trial)
        {
            OwnedData data;
            try { data = JsonUtility.FromJson<OwnedData>(PlayerPrefs.GetString(Owned, "{}")); }
            catch (Exception) { data = null; }
            if (data == null || data.vehicleIds == null || !data.vehicleIds.Contains("bmw") ||
                PlayerPrefs.GetString(Active, "bmw") != "bmw")
            { Debug.LogError("PHASE44 GAMEPLAY SKIP: unsafe garage ownership or selected vehicle; no Playmode entered"); EditorApplication.Exit(2); return; }
            foreach (string id in new[] { "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" })
                if (!data.vehicleIds.Contains(id) && Resources.Load<GameObject>("GarageVehicles/" + id) != null)
                { Debug.LogError("PHASE44 GAMEPLAY SKIP: bootstrap would change garage ownership; no Playmode entered"); EditorApplication.Exit(2); return; }
        }
        SnapshotText(Owned, "owned"); SnapshotText(Active, "active");
        for (int i = 0; i < 25; i++) SnapshotInt(Profile + i, "profile." + i);
        for (int i = 0; i < IntKeys.Length; i++) SnapshotInt(IntKeys[i], "tuning." + i);
        SessionState.SetString(Flag + ".mode", trial ? "trial" : "drivetrain");
        SessionState.SetBool(Flag, true);
        if (trial) EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void SnapshotText(string key, string name)
    {
        SessionState.SetBool(Flag + "." + name + ".exists", PlayerPrefs.HasKey(key));
        SessionState.SetString(Flag + "." + name + ".value", PlayerPrefs.GetString(key, ""));
    }
    private static void SnapshotInt(string key, string name)
    {
        SessionState.SetBool(Flag + "." + name + ".exists", PlayerPrefs.HasKey(key));
        SessionState.SetInt(Flag + "." + name + ".value", PlayerPrefs.GetInt(key, 0));
    }
    private static bool SameText(string key, string name) =>
        PlayerPrefs.HasKey(key) == SessionState.GetBool(Flag + "." + name + ".exists", false) &&
        PlayerPrefs.GetString(key, "") == SessionState.GetString(Flag + "." + name + ".value", "");
    private static bool SameInt(string key, string name) =>
        PlayerPrefs.HasKey(key) == SessionState.GetBool(Flag + "." + name + ".exists", false) &&
        PlayerPrefs.GetInt(key, 0) == SessionState.GetInt(Flag + "." + name + ".value", 0);
    private static bool PreferencesUnchanged()
    {
        if (!SameText(Owned, "owned") || !SameText(Active, "active")) return false;
        for (int i = 0; i < 25; i++) if (!SameInt(Profile + i, "profile." + i)) return false;
        for (int i = 0; i < IntKeys.Length; i++) if (!SameInt(IntKeys[i], "tuning." + i)) return false;
        return true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        var root = new GameObject("TEMP Phase44 gameplay diagnostic");
        if (SessionState.GetString(Flag + ".mode", "") == "trial") root.AddComponent<NeonPhase44TrialRunner>();
        else root.AddComponent<NeonPhase44DrivetrainRunner>();
    }
    public static void Finish(bool pass, string detail)
    {
        bool unchanged = PreferencesUnchanged();
        Debug.Log("PHASE44 GAMEPLAY " + (pass && unchanged ? "PASS: " : "FAIL: ") + detail +
            "; checked preferences unchanged=" + unchanged);
        SessionState.SetBool(Flag, false);
        EditorApplication.Exit(pass && unchanged ? 0 : 1);
    }
}

public sealed class NeonPhase44TrialRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        var trial = FindFirstObjectByType<PrototypeTimeTrial>();
        var body = trial == null ? null : trial.GetComponent<Rigidbody>();
        var selection = trial == null ? null : trial.GetComponent<VillaVehicleSelection>();
        if (trial == null || body == null || selection == null || selection.ActiveVehicleId != "bmw" ||
            !trial.requireManualStart || trial.IsModeActive || GameObject.Find("Zeitfahren - nächstes Tor") != null)
        { NeonPhase44GameplayValidation.Finish(false, "trial: initial free-drive state or protected fixture invalid"); yield break; }
        body.isKinematic = true;
        body.position = new Vector3(0f, .8f, 60f); Physics.SyncTransforms();
        yield return null;
        if (trial.IsFinished || trial.IsModeActive)
        { NeonPhase44GameplayValidation.Finish(false, "trial: crossing in free-drive activated or finished trial"); yield break; }
        body.position = new Vector3(0f, .8f, 0f); Physics.SyncTransforms();
        yield return null;
        trial.SetTimeTrialActive(true);
        if (!trial.IsModeActive || GameObject.Find("Zeitfahren - nächstes Tor") == null)
        { NeonPhase44GameplayValidation.Finish(false, "trial: manual activation or first gate failed"); yield break; }
        foreach (float z in new[] { 16f, 36f, 56f })
        { body.position = new Vector3(0f, .8f, z); Physics.SyncTransforms(); yield return null; }
        yield return null;
        if (!trial.IsFinished)
        { NeonPhase44GameplayValidation.Finish(false, "trial: expected gate sequence did not finish"); yield break; }
        trial.SetTimeTrialActive(false); trial.ResetTrial();
        if (trial.IsModeActive || GameObject.Find("Zeitfahren - nächstes Tor") != null)
        { NeonPhase44GameplayValidation.Finish(false, "trial: reset did not return to free drive"); yield break; }
        NeonPhase44GameplayValidation.Finish(true, "trial: free drive, activation, gates, completion and reset; setup teleports and direct APIs, not a driving/keyboard test");
    }
}

public sealed class NeonPhase44DrivetrainRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static object Call(object obj, string name, params object[] args)
    {
        MethodInfo method = obj.GetType().GetMethod(name, Private);
        if (method == null) throw new InvalidOperationException("Missing method: " + name);
        return method.Invoke(obj, args);
    }
    private static void Set(object obj, string name, object value)
    {
        FieldInfo field = obj.GetType().GetField(name, Private);
        if (field == null) throw new InvalidOperationException("Missing field: " + name);
        field.SetValue(obj, value);
    }
    private static void Check(bool ok, string detail) { if (!ok) throw new InvalidOperationException(detail); }
    private IEnumerator Start()
    {
        yield return null;
        try
        {
            var vehicle = new GameObject("TEMP non-persistent drivetrain");
            var body = vehicle.AddComponent<Rigidbody>();
            var car = vehicle.AddComponent<PrototypeCarController>();
            var tuning = vehicle.GetComponent<VehicleTuning>();
            var nitro = vehicle.GetComponent<VehicleNitro>();
            Check(tuning != null && nitro != null, "drivetrain components missing");
            car.enabled = false; nitro.enabled = false; tuning.enabled = false;
            var wheel = new GameObject("TEMP driven wheel").AddComponent<WheelCollider>();
            wheel.transform.SetParent(vehicle.transform, false); wheel.radius = .35f;
            car.wheels = new[] { new PrototypeCarController.Wheel { collider = wheel, driven = true } };
            var levels = (int[])typeof(VehicleTuning).GetField("levels", Private).GetValue(tuning);
            for (int i = 0; i < levels.Length; i++) levels[i] = 0;
            // Set only in-memory fields: public setters would persist values.
            Set(tuning, "gearCountVehicleId", "bmw"); Set(tuning, "gearCount", 6);
            Set(tuning, "nitroVehicleId", "bmw"); Set(tuning, "vehicleNitroLevel", 0);
            car.EngineRunning = true;
            Call(car, "ProcessShiftInput", false, true, false);
            Check(car.ManualTransmission && car.GearLabel == "2", "manual upshift failed");
            Call(car, "ProcessShiftInput", false, false, true);
            Check(car.GearLabel == "1", "manual downshift failed");
            for (int i = 0; i < 8; i++) Call(car, "ProcessShiftInput", false, true, false);
            Check(car.GearLabel == "6", "manual gear upper limit failed");
            Call(car, "ProcessShiftInput", true, false, false);
            Check(!car.ManualTransmission, "automatic mode toggle failed");
            Call(car, "UpdateDashboardDrivetrain", 0f, false);
            Check(car.GearLabel == "1", "automatic downshift failed");
            Call(car, "UpdateDashboardDrivetrain", 100f, false);
            Check(car.GearLabel != "1", "automatic upshift failed");
            Set(car, "manualTransmission", true); Set(car, "displayGear", 1);
            Set(car, "displayReverse", false); Set(car, "throttle", 1f); Set(car, "driveInput", 1f);
            body.linearVelocity = Vector3.forward * (20f / 3.6f);
            Call(car, "FixedUpdate"); float first = wheel.motorTorque;
            Set(car, "displayGear", 6); Call(car, "FixedUpdate");
            Check(first > wheel.motorTorque && wheel.motorTorque > 0f, "gear-dependent driven wheel torque failed");
            Call(nitro, "UpdateBoost", true, 1f);
            Check(nitro.IsBoosting && nitro.Charge01 < 1f && nitro.TorqueMultiplier > 1f, "standard nitro did not boost and consume charge");
            float standardBonus = nitro.TorqueMultiplier;
            Set(tuning, "vehicleNitroLevel", 1);
            Call(nitro, "UpdateBoost", true, 1f);
            Check(nitro.IsBoosting && nitro.Charge01 < 1f && nitro.TorqueMultiplier > standardBonus, "nitro upgrade did not increase boost");
            Call(nitro, "UpdateBoost", true, 30f);
            Check(!nitro.IsBoosting && nitro.Charge01 <= 0f, "empty nitro stayed active");
            Call(nitro, "UpdateBoost", false, 7f);
            Check(nitro.Charge01 > 0f, "nitro recharge failed");
            Set(car, "braking", true); Call(nitro, "UpdateBoost", true, 1f);
            Check(!nitro.IsBoosting, "nitro activated while braking");
            Destroy(vehicle);
            NeonPhase44GameplayValidation.Finish(true, "drivetrain: manual/automatic shifts, gear-dependent wheel torque, nitro consume/recharge/brake restriction; empty scene, in-memory fields and direct API, no keyboard or real drive");
        }
        catch (Exception e)
        { NeonPhase44GameplayValidation.Finish(false, "drivetrain: " + e.GetType().Name + ": " + e.Message); }
    }
}
#endif
