#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// -executeMethod NeonM4CockpitWheelValidation.RunF82 or RunG82 (no -quit).
// Tests selection, cockpit/chase switch and actual wheel movement on the road.
// Screenshots show the active game camera, not an artificially placed camera.
[InitializeOnLoad]
public static class NeonM4CockpitWheelValidation
{
    private const string Flag = "NeonM4CockpitWheelValidation.Running";
    private const string Vehicle = "NeonM4CockpitWheelValidation.Vehicle";
    private const string Owned = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string Active = "NeonDistrict.Garage.ActiveVehicle.v1";
    static NeonM4CockpitWheelValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void RunF82() { Run("bmw_m4_f82"); }
    public static void RunG82() { Run("bmw_m4_g82"); }
    private static void Run(string id)
    {
        SavePref(Owned, "Owned"); SavePref(Active, "Active");
        PlayerPrefs.SetString(Owned, "{\"vehicleIds\":[\"bmw\",\"c63_coupe\",\"bmw_m4_f82\",\"bmw_m4_g82\"]}");
        PlayerPrefs.SetString(Active, "bmw"); PlayerPrefs.Save();
        SessionState.SetString(Vehicle, id); SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void SavePref(string key, string label)
    {
        SessionState.SetBool(Flag + ".Had" + label, PlayerPrefs.HasKey(key));
        SessionState.SetString(Flag + ".Value" + label, PlayerPrefs.GetString(key, ""));
    }
    private static void RestorePref(string key, string label)
    {
        if (SessionState.GetBool(Flag + ".Had" + label, false)) PlayerPrefs.SetString(key, SessionState.GetString(Flag + ".Value" + label, ""));
        else PlayerPrefs.DeleteKey(key);
        SessionState.EraseString(Flag + ".Value" + label);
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
            new GameObject("TEMP M4 cockpit and wheel validation").AddComponent<NeonM4CockpitWheelValidationRunner>().vehicleId = SessionState.GetString(Vehicle, "");
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonM4CockpitWheelValidationRunner : MonoBehaviour
{
    public string vehicleId;
    private PrototypeCarController car;
    private Rigidbody body;
    private FieldInfo throttle, steering, brake, handbrake;
    private bool drive, finished;
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    private IEnumerator Start()
    {
        yield return null; yield return new WaitForFixedUpdate();
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        car = FindFirstObjectByType<PrototypeCarController>();
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        var view = follow != null ? follow.GetComponent<Camera>() : null;
        if (transition == null || walker == null || car == null || body == null || follow == null || view == null)
        { Finish(false, "garage, player, camera or car missing"); yield break; }
        var type = typeof(PrototypeCarController);
        throttle = type.GetField("throttle", Private); steering = type.GetField("steering", Private);
        brake = type.GetField("braking", Private); handbrake = type.GetField("handbraking", Private);
        var toggle = typeof(PrototypeFollowCamera).GetMethod("ToggleView", Private);
        if (throttle == null || steering == null || brake == null || handbrake == null || toggle == null)
        { Finish(false, "controller or camera fields unavailable"); yield break; }
        if (!transition.EnterVilla()) { Finish(false, "villa entry failed"); yield break; }
        yield return null;
        var selection = car.GetComponent<VillaVehicleSelection>();
        var parked = GameObject.Find("Villa parked - " + vehicleId);
        var character = walker.PlayerTransform != null ? walker.PlayerTransform.GetComponent<CharacterController>() : null;
        if (selection == null || parked == null || character == null)
        { Finish(false, "selection, parked vehicle or walking player missing"); yield break; }
        character.enabled = false;
        character.transform.position = parked.transform.position + new Vector3(0f, .06f, 2.7f);
        character.enabled = true; Physics.SyncTransforms();
        if (!selection.TrySelect(vehicleId) || selection.ActiveVehicleId != vehicleId)
        { Finish(false, "selecting " + vehicleId + " failed"); yield break; }
        yield return null;
        var enter = typeof(GarageFirstPerson).GetMethod("EnterCar", Private);
        if (enter == null) { Finish(false, "entry method missing"); yield break; }
        enter.Invoke(walker, null);
        if (walker.IsOnFoot || !car.enabled || !transition.LeaveVilla())
        { Finish(false, "entry or villa exit failed"); yield break; }
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, .8f, 25f); body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
        car.EngineRunning = true;
        yield return new WaitForSeconds(2f);
        if (!follow.enabled || follow.ForceChaseView)
        { Finish(false, "follow camera disabled or cockpit forced off"); yield break; }
        for (int i = 0; i < 4 && !follow.IsFirstPerson; i++) toggle.Invoke(follow, null);
        yield return null; yield return null;
        if (!follow.IsFirstPerson || Vector3.Distance(view.transform.position, car.transform.TransformPoint(follow.DriverEyeLocal)) > .08f)
        { Finish(false, "cockpit camera did not reach driver eye"); yield break; }
        string folder = Path.GetFullPath("Projektmaterial/Vorschauen/M4CockpitPreview");
        string error = SaveScreenshot(view, folder, vehicleId + "-cockpit.png");
        if (error != null) { Finish(false, "cockpit screenshot failed: " + error); yield break; }
        toggle.Invoke(follow, null);
        yield return null; yield return null;
        if (follow.IsFirstPerson) { Finish(false, "hood switch failed"); yield break; }
        error = SaveScreenshot(view, folder, vehicleId + "-hood.png");
        if (error != null) { Finish(false, "hood screenshot failed: " + error); yield break; }
        toggle.Invoke(follow, null);
        yield return null;
        float nearDistance = Vector3.Distance(view.transform.position, car.transform.position);
        error = SaveScreenshot(view, folder, vehicleId + "-chase-near.png");
        if (error != null) { Finish(false, "near chase screenshot failed: " + error); yield break; }
        toggle.Invoke(follow, null);
        yield return null;
        float farDistance = Vector3.Distance(view.transform.position, car.transform.position);
        if (nearDistance < 2f || farDistance < nearDistance + 1f) { Finish(false, "chase distances incorrect"); yield break; }
        error = SaveScreenshot(view, folder, vehicleId + "-chase-far.png");
        if (error != null) { Finish(false, "far chase screenshot failed: " + error); yield break; }
        toggle.Invoke(follow, null);
        yield return null;
        if (!follow.IsFirstPerson) { Finish(false, "return to cockpit failed"); yield break; }

        var selected = car.transform.Find("Selected car - " + vehicleId);
        string prefix = vehicleId == "bmw_m4_g82" ? "G82" : "F82";
        if (selected == null || car.wheels == null || car.wheels.Length != 4)
        { Finish(false, "selected model or four wheel colliders missing"); yield break; }
        var steerPivots = new Transform[4]; var rollPivots = new Transform[4]; var initialRoll = new Quaternion[4];
        for (int i = 0; i < 4; ++i)
        {
            steerPivots[i] = selected.Find(prefix + " steering pivot " + (i + 1));
            rollPivots[i] = steerPivots[i] != null ? steerPivots[i].Find(prefix + " rolling pivot " + (i + 1)) : null;
            if (steerPivots[i] == null || rollPivots[i] == null || car.wheels[i] == null || car.wheels[i].collider == null)
            { Finish(false, "missing wheel pivot or collider " + (i + 1)); yield break; }
            initialRoll[i] = rollPivots[i].localRotation;
        }
        Vector3 initialPosition = body.position;
        drive = true;
        yield return new WaitForSeconds(2f);
        drive = false;
        float distance = Vector3.Distance(initialPosition, body.position);
        float minimumRoll = float.PositiveInfinity;
        for (int i = 0; i < 4; ++i)
        {
            float rollDelta = Quaternion.Angle(initialRoll[i], rollPivots[i].localRotation);
            float steerAngle = Mathf.Abs(car.wheels[i].collider.steerAngle);
            float visualSteer = Quaternion.Angle(Quaternion.identity, steerPivots[i].localRotation);
            minimumRoll = Mathf.Min(minimumRoll, rollDelta);
            if (rollDelta < 1f || Mathf.Abs(visualSteer - steerAngle) > 3f || (car.wheels[i].steering && steerAngle < 1f))
            { Finish(false, "wheel " + (i + 1) + " motion mismatch: visual steer=" + visualSteer + ", collider steer=" + steerAngle + ", roll=" + rollDelta); yield break; }
        }
        if (distance < 1f) { Finish(false, "car did not move: " + distance); yield break; }
        Finish(true, vehicleId + " active-camera screenshots, four camera views and four wheel pivots; minimum wheel rotation=" + minimumRoll.ToString("F1") + ", driven distance=" + distance.ToString("F1") + "m");
    }

    private void LateUpdate()
    {
        if (!drive || car == null) return;
        throttle.SetValue(car, .5f); steering.SetValue(car, .6f); brake.SetValue(car, false); handbrake.SetValue(car, false);
    }
    private static string SaveScreenshot(Camera camera, string folder, string name)
    {
        try { Directory.CreateDirectory(folder); SaveCamera(camera, Path.Combine(folder, name)); return null; }
        catch (Exception e) { return e.Message; }
    }
    private static void SaveCamera(Camera camera, string path)
    {
        var oldTarget = camera.targetTexture; var oldActive = RenderTexture.active;
        var target = new RenderTexture(1280, 720, 24); var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
        }
        finally { camera.targetTexture = oldTarget; RenderTexture.active = oldActive; Destroy(image); Destroy(target); }
    }
    private void Finish(bool passed, string detail)
    {
        if (finished) return; finished = true; drive = false; NeonM4CockpitWheelValidation.Restore();
        Debug.Log("NEON M4 COCKPIT WHEELS " + (passed ? "PASS: " : "FAIL: ") + detail + "; scripted input and setup teleport; screenshot requires visual review");
        EditorApplication.Exit(passed ? 0 : 1);
    }
}
#endif
