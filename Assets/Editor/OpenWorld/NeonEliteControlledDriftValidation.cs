#if UNITY_EDITOR
using UnityEditor;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

// Separately invoked test using the existing isolated comparison harness.
// The original comparison remains unchanged unless this explicit entry runs.
[InitializeOnLoad]
public static class NeonEliteControlledDriftValidation
{
    internal const string ModeKey = "NeonEliteControlledDriftValidation.HigherGear";
    internal const string ModulatedKey = "NeonEliteControlledDriftValidation.Modulated";
    static NeonEliteControlledDriftValidation()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            { SessionState.SetBool(ModeKey, false); SessionState.SetBool(ModulatedKey, false); }
        };
    }
    public static void RunThrottleSlide() => NeonDriftThrottleValidation.Begin();
    public static void Run()
    {
        SessionState.SetBool(ModulatedKey, false);
        SessionState.SetBool(ModeKey, true);
        NeonEliteDrivetrainComparison.Run();
        if (!EditorApplication.isPlayingOrWillChangePlaymode) SessionState.SetBool(ModeKey, false);
    }

    // A separate mode: no modifications to production input, forces or test criteria.
    public static void RunModulated()
    {
        SessionState.SetBool(ModulatedKey, true);
        SessionState.SetBool(ModeKey, true);
        NeonEliteDrivetrainComparison.Run();
        if (!EditorApplication.isPlayingOrWillChangePlaymode)
        { SessionState.SetBool(ModeKey, false); SessionState.SetBool(ModulatedKey, false); }
    }
}

// Focused road-direction regression. Seeded slides exercise a pre-existing
// slide, not its initiation or a sustained human-driven drift. After seeding,
// all actions use the normal key/input/controller path; no forces are injected.
[InitializeOnLoad]
internal static class NeonDriftThrottleValidation
{
    private const string Pending = "NeonDriftThrottleValidation.Pending";
    static NeonDriftThrottleValidation() { EditorApplication.playModeStateChanged += Changed; }
    internal static void Begin()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("DRIFT THROTTLE FAIL Edit mode required"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, false);
        NeonNitroAccelerationValidation.RunInteractive();
        if (!EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("DRIFT THROTTLE FAIL isolated bootstrap refused"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, true);
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        { SessionState.SetBool(Pending, false); NeonInputBindings.EndValidationInput(); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
        SessionState.SetBool(Pending, false);
        new GameObject("TEMP Drift throttle direction regression").AddComponent<NeonDriftThrottleRunner>();
    }
}

[DefaultExecutionOrder(20000)]
public sealed class NeonDriftThrottleRunner : MonoBehaviour
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const float PadY = 500f;
    private static readonly string[] Vehicles = { "bmw_m4_f82", "bmw", "c63_coupe", "bmw_m4_g82" };
    private static readonly int[] EngineParts = { 17, 16, 18, 24, 26, 27, 28, 29, 30 };
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    private PrototypeCarController car;
    private Rigidbody body;
    private VehicleTuning tuning;
    private NeonTuningProfile profile;
    private VillaVehicleSelection selection;
    private VehicleAssistSystem assist;
    private VehicleNitro nitro;
    private NeonBakedWorldStreamer streamer;
    private MethodInfo selectModel;
    private FieldInfo manualField, gearField, reverseField, shiftField, rpmField, launchField;
    private GameObject pad;
    private Collider road;
    private bool baseline, done, captured;
    private float oldStep, oldScale;
    private int oldTarget, oldVsync, cases;
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    private static string F(float n) => n.ToString("F3", C);
    private static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
    private IEnumerator Start()
    {
        var stack = new Stack<IEnumerator>(); stack.Push(Suite());
        while (stack.Count > 0 && !done)
        {
            object waiting = null; bool moved = false; Exception failure = null;
            try
            {
                IEnumerator item = stack.Peek(); moved = item.MoveNext();
                if (moved) waiting = item.Current; else { (item as IDisposable)?.Dispose(); stack.Pop(); }
            }
            catch (Exception error) { failure = error; }
            if (failure != null) { Finish(false, failure.ToString()); yield break; }
            if (!moved) continue;
            if (waiting is IEnumerator nested) { stack.Push(nested); continue; }
            yield return waiting;
        }
        if (!done) Finish(true, "cases=" + cases + " baseline=" + baseline + " human_driving_test=False seeded_response_only=True");
    }
    private IEnumerator Suite()
    {
        yield return null; yield return null;
        baseline = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-slide-baseline") >= 0;
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "preferences are not isolated");
        car = FindFirstObjectByType<PrototypeCarController>(); Check(car != null, "car missing");
        body = car.GetComponent<Rigidbody>(); tuning = car.GetComponent<VehicleTuning>(); profile = car.GetComponent<NeonTuningProfile>();
        selection = car.GetComponent<VillaVehicleSelection>(); assist = car.GetComponent<VehicleAssistSystem>(); nitro = car.GetComponent<VehicleNitro>();
        streamer = FindFirstObjectByType<NeonBakedWorldStreamer>();
        Check(body != null && tuning != null && profile != null && selection != null && assist != null && nitro != null, "required components missing");
        Check(car.enabled && !body.isKinematic && !NeonPauseMenu.IsPaused && !tuning.ShopOpen, "car unavailable");
        selectModel = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Members, null, new[] { typeof(string), typeof(bool) }, null);
        Type type = typeof(PrototypeCarController);
        manualField = type.GetField("manualTransmission", Members); gearField = type.GetField("displayGear", Members);
        reverseField = type.GetField("displayReverse", Members); shiftField = type.GetField("shiftTimeRemaining", Members); rpmField = type.GetField("engineRpm", Members); launchField = type.GetField("launchClutchArmed", Members);
        Check(selectModel != null && manualField != null && gearField != null && reverseField != null && shiftField != null && rpmField != null, "fixture setup API missing");
        oldStep = Time.fixedDeltaTime; oldScale = Time.timeScale; oldTarget = Application.targetFrameRate; oldVsync = QualitySettings.vSyncCount;
        captured = true; Time.fixedDeltaTime = .01f; Time.timeScale = 1f; Application.targetFrameRate = 120; QualitySettings.vSyncCount = 0;
        Vector3 center = new Vector3(0f, PadY, 500f);
        Check(Physics.OverlapBox(center, new Vector3(1005f, 10f, 1205f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Length == 0, "pad airspace occupied");
        pad = new GameObject("TEMP Drift throttle pad"); pad.hideFlags = HideFlags.DontSave; pad.transform.position = center + Vector3.down * .5f;
        var box = pad.AddComponent<BoxCollider>(); box.size = new Vector3(2000f, 1f, 2400f); road = box; Physics.SyncTransforms();
        NeonInputBindings.BeginValidationInput();
        Debug.Log("DRIFT THROTTLE CONFIG baseline=" + baseline + " fixed_dt=.01 timescale=1; rolling_seed_kmh=90 manual_rollback_seed_kmh=5; seed velocity only between cases; physical wheel torque/brakes and selected direction measured; no human drift acceptance");
        foreach (string vehicle in Vehicles)
        foreach (float beta in new[] { -100f, -80f, 80f, 100f })
        { yield return Setup(vehicle, false, false, false); yield return Slide(vehicle, false, false, beta, false); }
        foreach (float beta in new[] { -90f, 90f })
        { yield return Setup("bmw_m4_f82", false, false, false); yield return Slide("bmw_m4_f82", false, false, beta, false); }
        foreach (string vehicle in Vehicles)
        foreach (bool on in new[] { true, false })
        { yield return Setup(vehicle, false, on, false); yield return Slide(vehicle, false, on, 12f, false); }
        foreach (float beta in new[] { -100f, -80f, 80f, 100f })
        { yield return Setup("bmw_m4_f82", true, false, false); yield return Slide("bmw_m4_f82", true, false, beta, false); }
        yield return Setup("bmw_m4_f82", false, false, true); yield return Slide("bmw_m4_f82", false, false, 180f, true);
        yield return Setup("bmw_m4_f82", false, true, false); yield return DirectionSequence();
    }
    private IEnumerator Setup(string vehicle, bool elite, bool aids, bool manual)
    {
        NeonInputBindings.SetValidationKeys(); car.EngineRunning = false; car.ClearDriverInput();
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, PadY + .8f, 0f); body.rotation = Quaternion.identity; Physics.SyncTransforms();
        car.ResetDrivetrainForVehicleSelection(); assist.SetAssists(false, false); assist.ResetTractionState();
        manualField.SetValue(car, true); gearField.SetValue(car, 1); reverseField.SetValue(car, false); shiftField.SetValue(car, 0f);
        Keys(false, true);
        float resetStart = Time.fixedTime;
        while (Time.fixedTime - resetStart < 1.5f || (float)rpmField.GetValue(car) > 10f || MaxWheelRpm() > 5f)
        {
            Check(Time.fixedTime - resetStart < 9f, "engine/wheel spin-down failed");
            Check(!Held(), "streamer held vehicle"); yield return new WaitForFixedUpdate();
        }
        NeonInputBindings.SetValidationKeys(); yield return null; yield return new WaitForFixedUpdate();
        Check(Contacts() == 4 && car.SpeedKmh < .5f, "vehicle not settled on pad");
        car.ClearDriverInput(); car.ResetDrivetrainForVehicleSelection();
        Check((bool)selectModel.Invoke(selection, new object[] { vehicle, false }), "model unavailable: " + vehicle);
        yield return null; yield return null;
        foreach (VehicleTuning.Upgrade upgrade in Enum.GetValues(typeof(VehicleTuning.Upgrade))) tuning.SetUpgradeLevel(upgrade, 0);
        tuning.SetGearCount(vehicle == "c63_coupe" ? 9 : vehicle == "bmw_m4_g82" ? 8 : 6);
        profile.BeginPreview();
        foreach (int i in EngineParts) { Check(profile.Available(i), "engine component missing: " + i); profile.SetPreviewLevel(i, elite ? profile.MaxLevel(i) : 0); }
        profile.SetPreviewLevel(19, elite ? profile.MaxLevel(19) : 0); profile.SetPreviewLevel(22, 0);
        profile.SetPreviewLevel(NeonTuningProfile.DrivetrainCategory, (int)PrototypeCarController.DrivetrainMode.Rwd);
        // Let profile requests cross a real fixed-step boundary before reading
        // their applied state; untouched stock profiles intentionally use legacy data.
        yield return new WaitForFixedUpdate();
        for (int i = 0; i < 200 && (car.PowertrainChangePending || car.DrivetrainChangePending); i++) yield return new WaitForFixedUpdate();
        Check(!car.PowertrainChangePending && !car.DrivetrainChangePending && car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Rwd, "fixture configuration pending");
        PowertrainSetup? applied = car.AppliedPowertrainSetup;
        Check(profile.CurrentPowertrainMigrated
                ? applied.HasValue && applied.Value.Equals(profile.BuildPowertrainSetup(false))
                : !applied.HasValue,
            "powertrain differs from fixture");
        Check(selection.ActiveVehicleId == vehicle && profile.VehicleId == vehicle && Mathf.Abs(car.RegularTyreGripMultiplier - 1f) < .0001f, "vehicle/tyres differ from fixture");
        assist.SetAssists(aids, aids); car.SetHandlingMode(PrototypeCarController.HandlingMode.Sport); car.absEnabled = true;
        car.ClearDriverInput(); manualField.SetValue(car, manual); gearField.SetValue(car, manual ? 1 : 3); reverseField.SetValue(car, false); shiftField.SetValue(car, 0f);
        car.EngineRunning = true; yield return new WaitForSeconds(.5f);
        Check(Contacts() == 4 && car.SpeedKmh < .5f && MaxWheelRpm() < 5f, "fixture idle not stationary");
    }
    private IEnumerator Slide(string vehicle, bool elite, bool aids, float seedBeta, bool rollback)
    {
        // A fixture state, never reapplied during observation. The manual
        // rollback fixture is deliberately slow and retains forward first gear.
        // Ninety km/h leaves third-gear downshift headroom on every stock car;
        // the E92 legitimately leaves third near seventy even when straight.
        float speed = rollback ? 5f : 90f, radians = seedBeta * Mathf.Deg2Rad;
        body.linearVelocity = new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians)) * (speed / 3.6f);
        body.angularVelocity = Vector3.zero; body.WakeUp();
        if (!rollback) { gearField.SetValue(car, 3); shiftField.SetValue(car, 0f); }
        float started = Time.fixedTime, torqueSum = 0f, brakeSum = 0f, betaMax = 0f, maxTilt = 0f, maxReleaseMotor = 0f;
        int samples = 0, brakeFrames = 0, reverseFrames = 0, poweredFrames = 0, minContacts = 4, releaseSamples = 0;
        int initialGear = (int)gearField.GetValue(car), minGear = initialGear, earlyMinGear = initialGear, earlySamples = 0, launchFrames = 0;
        Keys(true, false, Mathf.Sign(seedBeta)); yield return null;
        while (Time.fixedTime - started < 1f)
        {
            yield return new WaitForFixedUpdate(); CheckAvailable(aids);
            float t = Time.fixedTime - started;
            if (t < .04f) continue;
            float motor = 0f, brakes = 0f;
            foreach (var wheel in car.wheels) if (wheel != null && wheel.collider != null)
            { if (wheel.driven) motor += wheel.collider.motorTorque; brakes += wheel.collider.brakeTorque; }
            Check(Finite(motor) && Finite(brakes), "nonfinite wheel command");
            samples++; torqueSum += motor; brakeSum += brakes; poweredFrames += motor > 1f ? 1 : 0;
            brakeFrames += car.BrakeInput || brakes > 1f ? 1 : 0; reverseFrames += car.GearLabel == "R" ? 1 : 0;
            if (t <= .15f && Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * 3.6f >= 60f)
            { earlyMinGear = Mathf.Min(earlyMinGear, (int)gearField.GetValue(car)); earlySamples++; }
            if (!rollback && launchField != null && (bool)launchField.GetValue(car)) launchFrames++;
            minGear = Mathf.Min(minGear, (int)gearField.GetValue(car)); minContacts = Mathf.Min(minContacts, Contacts());
            betaMax = Mathf.Max(betaMax, Mathf.Abs(Beta())); maxTilt = Mathf.Max(maxTilt, Vector3.Angle(car.transform.up, Vector3.up));
        }
        Keys(false, false); float released = Time.fixedTime; yield return null;
        while (Time.fixedTime - released < .35f)
        {
            yield return new WaitForFixedUpdate();
            if (Time.fixedTime - released < .10f) continue;
            // Opposing engine-braking is legitimate after release, including
            // positive wheel torque while a forward gear rolls backwards.
            float rearNet = 0f;
            foreach (var wheel in car.wheels) if (wheel != null && wheel.collider != null && wheel.driven) rearNet += wheel.collider.motorTorque;
            float travelSign = Mathf.Sign(Vector3.Dot(body.linearVelocity, car.transform.forward));
            maxReleaseMotor = Mathf.Max(maxReleaseMotor, rearNet * travelSign);
            releaseSamples++;
        }
        bool noUnrequestedBrake = brakeFrames == 0, retainedForward = reverseFrames == 0, powered = poweredFrames >= 3;
        bool stable = minContacts >= 3 && maxTilt < 25f, releasedCleanly = releaseSamples >= 10 && maxReleaseMotor <= .1f;
        bool goal = noUnrequestedBrake && retainedForward && powered && stable && releasedCleanly && (rollback || (launchFrames == 0 && earlySamples >= 3 && earlyMinGear >= initialGear));
        Debug.Log("DRIFT THROTTLE RESULT vehicle=" + vehicle + " build=" + (elite ? "elite" : "stock") + " assists=" + (aids ? "On" : "Off") +
            " scenario=" + (rollback ? "manual_rollback" : "rolling_slide") + " seed_beta_deg=" + F(seedBeta) + " seed_kmh=" + F(speed) + " samples=" + samples +
            " mean_rear_motor_nm=" + F(torqueSum / Mathf.Max(1, samples)) + " mean_wheel_brake_nm=" + F(brakeSum / Mathf.Max(1, samples)) +
            " brake_frames=" + brakeFrames + " reverse_frames=" + reverseFrames + " powered_frames=" + poweredFrames + " initial_gear=" + initialGear + " min_gear=" + minGear + " early_min_gear=" + earlyMinGear + " early_samples=" + earlySamples + " launch_clutch_frames=" + launchFrames +
            " max_beta_deg=" + F(betaMax) + " min_contacts=" + minContacts + " max_tilt_deg=" + F(maxTilt) + " release_max_propelling_nm=" + F(maxReleaseMotor) +
            " retained_forward=" + retainedForward + " unrequested_brake_absent=" + noUnrequestedBrake + " released=" + releasedCleanly + " goal=" + goal + " baseline=" + baseline);
        Check(samples >= 20 && stable && releasedCleanly, "invalid or unstable response fixture");
        if (!baseline && !aids) Check(goal, "forward gas/brake/gear response failed: " + vehicle + " beta=" + seedBeta);
        cases++;
    }
    private IEnumerator DirectionSequence()
    {
        body.linearVelocity = Vector3.forward * (30f / 3.6f); body.angularVelocity = Vector3.zero; body.WakeUp();
        Keys(false, true); float started = Time.fixedTime; bool sawForwardBrake = false, reverseEntered = false, reverseMoved = false;
        float switchReverseSpeed = -1f, switchForwardSpeed = -1f, maxBrakingDriveNm = 0f;
        yield return null;
        while (Time.fixedTime - started < 12f)
        {
            yield return new WaitForFixedUpdate(); CheckAvailable(true);
            float planar = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * 3.6f;
            if (!reverseEntered && car.GearLabel == "R") { reverseEntered = true; switchReverseSpeed = planar; }
            if (!reverseEntered && planar > 5f) { sawForwardBrake |= car.BrakeInput; if (car.BrakeInput) maxBrakingDriveNm = Mathf.Max(maxBrakingDriveNm, Mathf.Abs(NetDrivenTorque())); }
            if (reverseEntered && Vector3.Dot(body.linearVelocity, car.transform.forward) * 3.6f < -8f) { reverseMoved = true; break; }
        }
        Keys(true, false); started = Time.fixedTime; bool sawReverseBrake = false, forwardEntered = false, forwardMoved = false;
        yield return null;
        while (Time.fixedTime - started < 12f)
        {
            yield return new WaitForFixedUpdate(); CheckAvailable(true);
            float planar = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * 3.6f;
            if (!forwardEntered && car.GearLabel != "R") { forwardEntered = true; switchForwardSpeed = planar; }
            if (!forwardEntered && planar > 3f) { sawReverseBrake |= car.BrakeInput; if (car.BrakeInput) maxBrakingDriveNm = Mathf.Max(maxBrakingDriveNm, Mathf.Abs(NetDrivenTorque())); }
            if (forwardEntered && Vector3.Dot(body.linearVelocity, car.transform.forward) * 3.6f > 8f) { forwardMoved = true; break; }
        }
        Keys(false, false);
        bool goal = sawForwardBrake && sawReverseBrake && reverseEntered && forwardEntered && reverseMoved && forwardMoved && switchReverseSpeed <= 2.5f && switchForwardSpeed <= 2.5f && maxBrakingDriveNm <= .1f;
        Debug.Log("DRIFT THROTTLE DIRECTION forward_brake=" + sawForwardBrake + " reverse_brake=" + sawReverseBrake + " reverse_entered=" + reverseEntered +
            " forward_entered=" + forwardEntered + " reverse_moved=" + reverseMoved + " forward_moved=" + forwardMoved + " reverse_switch_kmh=" + F(switchReverseSpeed) +
            " forward_switch_kmh=" + F(switchForwardSpeed) + " max_braking_drive_nm=" + F(maxBrakingDriveNm) + " goal=" + goal + " baseline=" + baseline);
        Check(goal, "normal automatic direction-change sequence failed"); cases++;
    }
    private float NetDrivenTorque() { float n = 0f; foreach (var w in car.wheels) if (w != null && w.collider != null && w.driven) n += w.collider.motorTorque; return n; }
    private void Keys(bool forward, bool reverse, float steer = 0f)
    {
        var keys = new List<KeyCode>();
        if (forward) keys.Add(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
        if (reverse) keys.Add(NeonInputBindings.Key(NeonInputBindings.Action.DriveReverse));
        if (steer != 0f) keys.Add(NeonInputBindings.Key(steer > 0f ? NeonInputBindings.Action.SteerRight : NeonInputBindings.Action.SteerLeft));
        NeonInputBindings.SetValidationKeys(keys.ToArray());
    }
    private void CheckAvailable(bool aids)
    {
        Check(car.enabled && !body.isKinematic && !NeonPauseMenu.IsPaused && !tuning.ShopOpen && car.EngineRunning && !Held(), "measurement interrupted");
        Check(assist.EspEnabled == aids && assist.TcsEnabled == aids && !nitro.IsBoosting, "aids/nitro changed");
        Check(Mathf.Abs(Time.fixedDeltaTime - .01f) < .000001f && Mathf.Abs(Time.timeScale - 1f) < .000001f, "timing changed");
    }
    private float Beta() { Vector3 v = car.transform.InverseTransformDirection(body.linearVelocity); return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg; }
    private bool Held() => streamer != null && streamer.isActiveAndEnabled && streamer.SafetyHeld;
    private int Contacts() { int n = 0; foreach (var w in car.wheels) if (w != null && w.collider != null && w.collider.GetGroundHit(out WheelHit h) && h.collider == road) n++; return n; }
    private float MaxWheelRpm() { float n = 0f; foreach (var w in car.wheels) if (w != null && w.collider != null) n = Mathf.Max(n, Mathf.Abs(w.collider.rpm)); return n; }
    private void Finish(bool success, string detail)
    {
        if (done) return; done = true; Cleanup();
        if (success) Debug.Log("DRIFT THROTTLE PASS " + detail); else Debug.LogError("DRIFT THROTTLE FAIL " + detail);
        EditorApplication.Exit(success ? 0 : 1);
    }
    private void Cleanup()
    {
        NeonInputBindings.EndValidationInput();
        if (captured) { Time.fixedDeltaTime = oldStep; Time.timeScale = oldScale; Application.targetFrameRate = oldTarget; QualitySettings.vSyncCount = oldVsync; captured = false; }
        if (pad != null) { Destroy(pad); pad = null; }
    }
    private void OnDestroy() { Cleanup(); }
}
#endif
