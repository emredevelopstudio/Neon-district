#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.IO;
using UnityEditor;
using UnityEngine;

// Isolated F82 Elite drivetrain and powerslide comparison. No changes to the
// production scene or saved progress. Run with -executeMethod ...Run.
[InitializeOnLoad]
public static class NeonEliteDrivetrainComparison
{
    private const string Pending = "NeonEliteDrivetrainComparison.Pending";
    static NeonEliteDrivetrainComparison() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("ELITE DRIVE FAIL: edit mode required"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, false);
        NeonNitroAccelerationValidation.RunInteractive();
        if (!EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("ELITE DRIVE FAIL: isolated bootstrap refused"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, true);
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        { SessionState.SetBool(Pending, false); NeonInputBindings.EndValidationInput(); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
        SessionState.SetBool(Pending, false);
        new GameObject("TEMP Elite drivetrain comparison").AddComponent<NeonEliteDrivetrainComparisonRunner>();
    }
}

[DefaultExecutionOrder(20000)]
public sealed class NeonEliteDrivetrainComparisonRunner : MonoBehaviour
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const float PadY = 500f;
    private static readonly int[] Parts = { 17, 16, 18, 24, 26, 27, 28, 29, 30 };
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    private PrototypeCarController car;
    private VehicleTuning tuning;
    private NeonTuningProfile profile;
    private VillaVehicleSelection selection;
    private VehicleAssistSystem assist;
    private VehicleNitro nitro;
    private Rigidbody body;
    private NeonBakedWorldStreamer streamer;
    private MethodInfo selectModel, gearLimit;
    private FieldInfo manualField, gearField, reverseField, shiftField, rpmField;
    private Collider road;
    private GameObject pad;
    private float oldStep, oldScale;
    private int oldTarget, oldVsync;
    private bool captured, done, active, powerslide, assistsOn, gasKey, boundaryViolation, counterLatched;
    private PrototypeCarController.DrivetrainMode drive;
    private int requestedSpeed, fixedGear, steeringKey;
    // Opt-in independent comparison; ordinary R4/Elite test behaviour stays unchanged.
    private bool controlledHigherGear, controlledModulated;
    private int controlledGearOffset;
    private float controlledTargetBeta = -17f, releaseGasUntil;
    private float start, launchAt, crossing100, previousTime, previousSpeed, maxTilt, maxBeta, maxRearSlip;
    private float drivenSlipSeconds, poweredSeconds, qualifiedSeconds, longestPowered, longestQualified;
    private float recoverySeconds, longestRecovery, maxIdentityError, maxAxleError, maxFractionError, counterSign;
    private int minContacts, auditSamples, offViolations, momentViolations, samples;
    private bool poweredInitiated;
    private DriftEvidence strictEvidence, limiterEvidence;
    private string phase;
    private readonly float[,] launchTimes = new float[2, 2];
    private bool anyRwdOffPowerSlide, anyRwdOffStrict, anyRwdOffTolerant, allStable = true, allAudits = true, allLaunchReached = true;
    // Diagnostics only: original inputs, thresholds and PASS/FAIL remain unchanged.
    private StreamWriter telemetry;
    private int caseIndex, powerWindowSteps, limiterSteps, zeroRearTorqueSteps, belowPeakSteps;
    private int powerResets, resetWithLimiter, resetWithoutRearTorque, resetBelowPeak, resetOutsideGeometry;
    private float geometricHoldSeconds, longestGeometricHold;
    private string telemetryPath;

    // Track actual powered time, not wall time. An optional, explicitly
    // identified limiter cut may bridge a short gap, but is never counted as
    // powered time. Loss of drift/contact/slip or other torque loss resets the
    // same-drift chain. Legacy R4-style geometry-only metrics remain separate.
    private sealed class DriftEvidence
    {
        private readonly bool allowLimiterCuts;
        private float initiation, initiationGap, hold, holdGap, consecutiveGap;
        private bool armed;
        public bool EverInitiated { get; private set; }
        public float LongestInitiation { get; private set; }
        public float LongestHold { get; private set; }
        public float BestHoldGap { get; private set; }
        public float BestHoldInitiationGap { get; private set; }
        public float LongestAcceptedCut { get; private set; }
        public int AcceptedCutSteps { get; private set; }
        public DriftEvidence(bool allowLimiterCuts) { this.allowLimiterCuts = allowLimiterCuts; }
        private void ResetChain()
        { initiation = initiationGap = hold = holdGap = consecutiveGap = 0f; armed = false; }
        public void Step(bool geometry, bool powered, bool limiterCut, bool holdGeometry, float dt)
        {
            const float tolerance = .000001f;
            if (!geometry) { ResetChain(); return; }
            if (!holdGeometry) { hold = holdGap = 0f; }
            if (!powered)
            {
                if (!allowLimiterCuts || !limiterCut || (initiation <= 0f && !armed)) { ResetChain(); return; }
                consecutiveGap += dt;
                if (consecutiveGap > .02f + tolerance) { ResetChain(); return; }
                // Before a valid hold starts, bridge at most 20ms in total.
                // During the hold, allow at most 50ms in total in addition to
                // its required full 1.00s of actual powered samples.
                if (armed && holdGeometry && hold > 0f)
                {
                    holdGap += dt;
                    if (holdGap > .05f + tolerance) { ResetChain(); return; }
                }
                else
                {
                    initiationGap += dt;
                    if (initiationGap > .02f + tolerance) { ResetChain(); return; }
                }
                AcceptedCutSteps++; LongestAcceptedCut = Mathf.Max(LongestAcceptedCut, consecutiveGap);
                return;
            }
            consecutiveGap = 0f;
            bool previouslyArmed = armed;
            if (!armed)
            {
                initiation += dt; LongestInitiation = Mathf.Max(LongestInitiation, initiation);
                if (initiation >= .25f - tolerance) { armed = true; EverInitiated = true; }
            }
            if (previouslyArmed && holdGeometry)
            {
                hold += dt;
                if (hold > LongestHold) { LongestHold = hold; BestHoldGap = holdGap; BestHoldInitiationGap = initiationGap; }
            }
            else { hold = holdGap = 0f; }
        }
    }

    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    private static string F(float n) => float.IsNaN(n) || float.IsInfinity(n) ? "NA" : n.ToString("F3", C);
    private static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
    private IEnumerator Start()
    {
        var stack = new Stack<IEnumerator>(); stack.Push(Suite());
        while (stack.Count > 0 && !done)
        {
            object waiting = null; bool moved = false; Exception failure = null;
            try
            {
                var item = stack.Peek(); moved = item.MoveNext();
                if (moved) waiting = item.Current; else { (item as IDisposable)?.Dispose(); stack.Pop(); }
            }
            catch (Exception ex) { failure = ex; }
            if (failure != null) { Finish(false, failure.ToString()); yield break; }
            if (!moved) continue;
            if (waiting is IEnumerator nested) { stack.Push(nested); continue; }
            yield return waiting;
        }
        if (!done) Finish(allStable && allAudits && allLaunchReached && anyRwdOffPowerSlide,
            "stable=" + allStable + " torque_and_off_audits=" + allAudits + " rwd_off_power_slide_either=" + anyRwdOffPowerSlide +
            " rwd_off_strict=" + anyRwdOffStrict + " rwd_off_limiter_tolerant=" + anyRwdOffTolerant +
            " all_launches_reached_100=" + allLaunchReached + "; completed cases are not automatically individual goal passes");
    }
    private IEnumerator Suite()
    {
        yield return null; yield return null;
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "preferences are not isolated");
        car = FindFirstObjectByType<PrototypeCarController>(); Check(car != null, "car missing");
        body = car.GetComponent<Rigidbody>(); tuning = car.GetComponent<VehicleTuning>();
        profile = car.GetComponent<NeonTuningProfile>(); selection = car.GetComponent<VillaVehicleSelection>();
        assist = car.GetComponent<VehicleAssistSystem>(); nitro = car.GetComponent<VehicleNitro>();
        streamer = FindFirstObjectByType<NeonBakedWorldStreamer>();
        Check(body != null && tuning != null && profile != null && selection != null && assist != null && nitro != null, "required vehicle component missing");
        Check(car.enabled && !body.isKinematic && !NeonPauseMenu.IsPaused && !tuning.ShopOpen, "car unavailable");
        var villa = car.GetComponent<VillaGarageTransition>(); var walker = car.GetComponent<GarageFirstPerson>();
        var lift = car.GetComponent<GarageWorkshopInteractions>();
        Check((villa == null || !villa.InVilla) && (walker == null || !walker.IsOnFoot) && (lift == null || !lift.LiftRaised), "garage interaction active");
        selectModel = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Members, null, new[] { typeof(string), typeof(bool) }, null);
        Type type = typeof(PrototypeCarController);
        gearLimit = type.GetMethod("GearLimitKmh", Members); manualField = type.GetField("manualTransmission", Members);
        gearField = type.GetField("displayGear", Members); reverseField = type.GetField("displayReverse", Members);
        shiftField = type.GetField("shiftTimeRemaining", Members); rpmField = type.GetField("engineRpm", Members);
        Check(selectModel != null && gearLimit != null && manualField != null && gearField != null && reverseField != null && shiftField != null && rpmField != null, "setup API unavailable");
        oldStep = Time.fixedDeltaTime; oldScale = Time.timeScale; oldTarget = Application.targetFrameRate; oldVsync = QualitySettings.vSyncCount;
        captured = true; Time.fixedDeltaTime = .01f; Time.timeScale = 1f; Application.targetFrameRate = 120; QualitySettings.vSyncCount = 0;
        controlledHigherGear = SessionState.GetBool(NeonEliteControlledDriftValidation.ModeKey, false);
        controlledModulated = controlledHigherGear && SessionState.GetBool(NeonEliteControlledDriftValidation.ModulatedKey, false);
        CreatePad(); NeonInputBindings.BeginValidationInput();
        string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Projektmaterial", "R4"));
        Directory.CreateDirectory(folder);
        telemetryPath = Path.Combine(folder, "Elite-Drift-Telemetrie-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", C) + "-" + Guid.NewGuid().ToString("N") + ".csv");
        telemetry = new StreamWriter(new FileStream(telemetryPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
        telemetry.WriteLine("case_id,drive,assists,scenario,entry_kmh,t_s,phase,speed_kmh,local_z_mps,beta_deg,yaw_rads,throttle,steer_deg,gear,rpm,redline_rpm,limiter,engine_nm,tcs,esp,contacts,rear_torque_nm,rear_over_peak,powered_condition,powered_s,powered_latched,qualified_hold_s,geometric_hold_s,limiter_steps,power_resets,wheel_index,steering_axle,driven,drive_fraction,grounded,wheel_rpm,radius_m,forward_slip,sideways_slip,forward_peak_slip,motor_before_assists_nm,tcs_cut_nm,diff_transfer_nm,motor_nm,brake_nm,esp_brake_nm");
        Debug.Log("ELITE DRIVE TELEMETRY path=" + telemetryPath + "; one row per wheel per fixed step, including seed/lead; original goals unchanged");
        Debug.Log("ELITE DRIVE CONFIG: F82 full Elite engine + transmission, stock tyres, no nitro, Sport, isolated prefs, fixedDt=.01 timescale=1; launch from standing; slide seed is straight 50/90km/h with zero yaw/beta, then normal key input only. Strict powered drift requires 0.25s initiation and 1.00s hold of actual rear torque/slip; limiter-tolerant diagnostic allows only identified cuts with max 0.02s consecutive, max 0.02s total before hold and max 0.05s total during hold; cut time is never credited.");
        if (controlledHigherGear)
        {
            Debug.Log("ELITE CONTROLLED DRIFT CONFIG: RWD, ESP/TCS off, stock tyres, existing digital steering/throttle driver; gears one and two higher than baseline; original powered-drift criteria and telemetry retained");
            drive = PrototypeCarController.DrivetrainMode.Rwd; assistsOn = false; powerslide = true;
            float[] targets = controlledModulated ? new[] { -17f, -20f, -23f } : new[] { -17f };
            if (controlledModulated) Debug.Log("ELITE MODULATED CONFIG: fixed cases speeds 50/90, gear offsets 1/2, targets -17/-20/-23 deg; W power 0.45s on/0.15s off per 0.60s; hold W first 1.30s continuously then release for 0.10s on limiter; existing powered criteria unchanged");
            foreach (int speed in new[] { 50, 90 })
            foreach (int offset in new[] { 1, 2 })
            foreach (float wantedBeta in targets)
            {
                requestedSpeed = speed; controlledGearOffset = offset; controlledTargetBeta = wantedBeta;
                yield return Setup(); yield return Observe(); ReportCase();
            }
            yield break;
        }
        foreach (PrototypeCarController.DrivetrainMode d in new[] { PrototypeCarController.DrivetrainMode.Rwd, PrototypeCarController.DrivetrainMode.Awd })
        foreach (bool enabled in new[] { true, false })
        {
            drive = d; assistsOn = enabled; powerslide = false; requestedSpeed = 0;
            yield return Setup(); yield return Observe();
            launchTimes[(int)drive, assistsOn ? 1 : 0] = crossing100 >= 0f && launchAt >= 0f ? crossing100 - launchAt : float.NaN;
            ReportCase();
            foreach (int speed in new[] { 50, 90 })
            { powerslide = true; requestedSpeed = speed; yield return Setup(); yield return Observe(); ReportCase(); }
        }
        for (int a = 0; a < 2; a++)
            Debug.Log("ELITE DRIVE TRACTION assist=" + (a == 1 ? "On" : "Off") + " rwd_0to100_s=" + F(launchTimes[0,a]) +
                " awd_0to100_s=" + F(launchTimes[1,a]) + " awd_minus_rwd_s=" + F(launchTimes[1,a] - launchTimes[0,a]) +
                "; a missing crossing is NA, not a pass");
    }
    private IEnumerator Setup()
    {
        active = false; NeonInputBindings.SetValidationKeys(); car.EngineRunning = false; car.ClearDriverInput();
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, PadY + .8f, 0f); body.rotation = Quaternion.identity; Physics.SyncTransforms();
        car.ResetDrivetrainForVehicleSelection();
        assist.SetAssists(false, false); assist.SetAssists(assistsOn, assistsOn); assist.ResetTractionState();
        manualField.SetValue(car, true); gearField.SetValue(car, 1); reverseField.SetValue(car, false); shiftField.SetValue(car, 0f);
        NeonInputBindings.SetValidationKeys(NeonInputBindings.Key(NeonInputBindings.Action.DriveReverse));
        float resetStart = Time.fixedTime;
        while (Time.fixedTime - resetStart < 1.5f || (float)rpmField.GetValue(car) > 10f || MaxWheelRpm() > 5f)
        {
            Check(Time.fixedTime - resetStart < 9f, "engine/wheel spin-down failed");
            Check(!Held(), "streamer held the test car"); yield return new WaitForFixedUpdate();
        }
        NeonInputBindings.SetValidationKeys(); yield return null; yield return new WaitForFixedUpdate();
        Check(Contacts() == 4 && car.SpeedKmh < .5f && body.angularVelocity.magnitude < .15f, "car did not settle");
        car.ClearDriverInput(); car.ResetDrivetrainForVehicleSelection();
        Check((bool)selectModel.Invoke(selection, new object[] { "bmw_m4_f82", false }), "F82 model unavailable");
        yield return null; yield return null;
        foreach (VehicleTuning.Upgrade upgrade in Enum.GetValues(typeof(VehicleTuning.Upgrade))) tuning.SetUpgradeLevel(upgrade, 0);
        tuning.SetGearCount(6); profile.BeginPreview();
        foreach (int i in Parts)
        { Check(i < profile.Categories.Length && profile.Available(i) && profile.MaxLevel(i) == 4, "Elite component missing: " + i); profile.SetPreviewLevel(i, 4); }
        profile.SetPreviewLevel(19, 4); profile.SetPreviewLevel(22, 0); profile.SetPreviewLevel(NeonTuningProfile.DrivetrainCategory, (int)drive);
        for (int i = 0; i < 200 && (car.PowertrainChangePending || car.DrivetrainChangePending); i++) yield return new WaitForFixedUpdate();
        Check(!car.PowertrainChangePending && !car.DrivetrainChangePending && car.CurrentDrivetrain == drive, "drivetrain or powertrain request did not commit");
        Check(car.AppliedPowertrainSetup.HasValue && car.AppliedPowertrainSetup.Value.Equals(profile.BuildPowertrainSetup(false)), "actual engine configuration differs from preview");
        foreach (int i in Parts) Check(profile.GetLevel(i) == 4, "part not fitted: " + i);
        Check(profile.GetLevel(19) == 4 && profile.GetLevel(22) == 0 && tuning.TireLevel == 0 && Mathf.Abs(car.RegularTyreGripMultiplier - 1f) < .0001f, "tyres or transmission differ from test fixture");
        float ps = car.SimulatedPeakPowerPS(false); Check(ps >= 950f && ps <= 1050f, "F82 is not approximately 1000 PS: " + F(ps));
        Check(assist.EspEnabled == assistsOn && assist.TcsEnabled == assistsOn, "assist configuration mismatch");
        Check(Mathf.Abs(car.FrontDriveFraction - (drive == PrototypeCarController.DrivetrainMode.Awd ? .3f : 0f)) < .0001f, "incorrect front drive fraction");
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Sport); car.absEnabled = true; car.ClearDriverInput();
        fixedGear = powerslide ? ChooseGear(requestedSpeed) : 1;
        manualField.SetValue(car, powerslide); gearField.SetValue(car, fixedGear); reverseField.SetValue(car, false); shiftField.SetValue(car, 0f);
        car.EngineRunning = true; yield return new WaitForSeconds(.5f);
        Check(Contacts() == 4 && car.SpeedKmh < .5f && MaxWheelRpm() < 5f && car.EngineRpm >= 750f && car.EngineRpm < 1050f, "inconsistent stationary idle");
        // This seed is confined to the slide fixture; launch cases start at zero.
        if (powerslide) { body.linearVelocity = Vector3.forward * (requestedSpeed / 3.6f); body.angularVelocity = Vector3.zero; body.WakeUp(); }
        car.ClearDriverInput(); start = Time.fixedTime; previousTime = start; previousSpeed = car.SpeedKmh; launchAt = crossing100 = -1f;
        maxTilt = maxBeta = maxRearSlip = drivenSlipSeconds = poweredSeconds = qualifiedSeconds = longestPowered = longestQualified = 0f;
        recoverySeconds = longestRecovery = maxIdentityError = maxAxleError = maxFractionError = 0f;
        minContacts = 4; auditSamples = offViolations = momentViolations = samples = 0; poweredInitiated = false;
        strictEvidence = new DriftEvidence(false); limiterEvidence = new DriftEvidence(true);
        steeringKey = 0; gasKey = false; releaseGasUntil = 0f; boundaryViolation = counterLatched = false; counterSign = -1f; phase = "lead"; active = true;
        caseIndex++; powerWindowSteps = limiterSteps = zeroRearTorqueSteps = belowPeakSteps = 0;
        powerResets = resetWithLimiter = resetWithoutRearTorque = resetBelowPeak = resetOutsideGeometry = 0;
        geometricHoldSeconds = longestGeometricHold = 0f;
        Debug.Log("ELITE DRIVE CASE " + Identity() + " actual_ps=" + F(ps) + " peak_nm=" + F(car.RegularPeakTorqueNm) +
            " ratio_front=" + F(car.FrontDriveFraction) + " tyre_grip=" + F(car.RegularTyreGripMultiplier) + " setup_gear=" + fixedGear);
    }
    private int ChooseGear(float kmh)
    {
        for (int g = 2; g <= car.GearCount; g++)
            if (Convert.ToSingle(gearLimit.Invoke(car, new object[] { g }), C) >= kmh * 1.6f)
                return controlledHigherGear ? Mathf.Min(car.GearCount, g + controlledGearOffset) : g;
        throw new InvalidOperationException("no drift gear has sufficient headroom at " + kmh);
    }
    private IEnumerator Observe()
    {
        float duration = powerslide ? 12.9f : 30f;
        while (active && Time.timeAsDouble - start < duration)
        {
            Check(car.enabled && !body.isKinematic && !NeonPauseMenu.IsPaused && !tuning.ShopOpen && car.EngineRunning && !Held(), "driving held or interrupted");
            Check(!nitro.IsBoosting, "nitro unexpectedly active");
            Check(car.CurrentDrivetrain == drive && assist.EspEnabled == assistsOn && assist.TcsEnabled == assistsOn, "drive or assist setting changed during measurement");
            if (powerslide) Check(car.ManualTransmission && car.GearLabel == fixedGear.ToString(C), "drift gear changed");
            yield return null;
        }
        active = false; NeonInputBindings.SetValidationKeys();
        Check(samples > 20 && auditSamples > 0, "measurement or torque audit missing");
    }
    private string Phase(float t)
    {
        if (!powerslide) return "launch";
        if (t < 1f) return "lead"; if (t < 1.8f) return "build";
        if (t < 3.3f) return "power"; if (t < 6.3f) return "hold";
        if (t < 6.9f) return "counter"; return "recover";
    }
    private void Update()
    {
        if (!active || done) return;
        float t = (float)(Time.timeAsDouble - start); string p = Phase(t);
        float beta = Beta(), yaw = Vector3.Dot(body.angularVelocity, car.transform.up);
        float target = 0f, gasDuty = 0f, clock = 0f;
        if (!powerslide) gasDuty = 1f;
        else
        {
            float v = Mathf.Max(5f, car.SpeedKmh / 3.6f);
            float entry = Mathf.Clamp(2f + Mathf.Atan(.7f * Physics.gravity.magnitude * car.Wheelbase / (requestedSpeed / 3.6f * (requestedSpeed / 3.6f))) * Mathf.Rad2Deg, 2f, 12f);
            float wanted = p == "power" || p == "hold" ? (controlledModulated ? controlledTargetBeta : -17f) : 0f;
            float wantedYaw = wanted == 0f ? 0f : .85f * Physics.gravity.magnitude / v;
            Vector3 local = car.transform.InverseTransformDirection(body.linearVelocity);
            float frontTravel = Mathf.Atan2(local.x + yaw * car.Wheelbase * .5f, Mathf.Max(5f, local.z)) * Mathf.Rad2Deg;
            float hold = Mathf.Clamp(frontTravel + (wanted == 0f ? 0f : 2f) + .75f * (beta - wanted) - 8f * (yaw - wantedYaw), -18f, 18f);
            if (p == "build") { target = entry; gasDuty = .25f; clock = t - 1f; }
            else if (p == "power" || p == "hold")
            {
                target = p == "power" ? Mathf.Lerp(entry, hold, Mathf.InverseLerp(4f, 10f, Mathf.Abs(beta))) : hold;
                gasDuty = Mathf.Clamp(1f - .025f * Mathf.Max(0f, Mathf.Abs(beta) - 17f), .55f, 1f); clock = t - (p == "power" ? 1.8f : 3.3f);
            }
            else if (p == "counter")
            {
                if (!counterLatched) { counterLatched = true; counterSign = Mathf.Abs(beta) > 1f ? Mathf.Sign(beta) : -1f; }
                target = t < 6.5f ? counterSign * 18f : hold; gasDuty = t < 6.5f ? .4f : 0f; clock = t - 6.3f;
            }
            else if (p == "recover") target = hold;
        }
        bool gas = gasDuty >= 1f || (gasDuty > 0f && Mathf.Repeat(Mathf.Max(0f, clock), .4f) < .4f * gasDuty);
        if (controlledModulated && p == "power")
            gas = Mathf.Repeat(Mathf.Max(0f, t - 1.8f), .6f) < .45f;
        else if (controlledModulated && p == "hold")
        {
            // W is an ordinary digital key. No torque, RPM or other physics state is written.
            // First give a continuous 1.30s window; afterwards a detected cut causes
            // a 0.10s key release. Released time is never credited by DriftEvidence.
            if (t < 4.6f) gas = true;
            else
            {
                if (t >= releaseGasUntil && car.IsRevLimiterActive && gasKey) releaseGasUntil = t + .10f;
                gas = t >= releaseGasUntil;
            }
        }
        int direction = 0;
        if (Mathf.Abs(target) > .05f)
        {
            int sign = target > 0f ? 1 : -1; float actual = car.SteeringAngle * sign, desired = Mathf.Abs(target);
            direction = actual < desired - .15f ? sign : actual > desired + .15f ? 0 : steeringKey == sign ? sign : 0;
        }
        if (gas == gasKey && direction == steeringKey && p == phase) return;
        gasKey = gas; steeringKey = direction; phase = p;
        var keys = new List<KeyCode>();
        if (gas) keys.Add(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
        if (direction != 0) keys.Add(NeonInputBindings.Key(direction < 0 ? NeonInputBindings.Action.SteerLeft : NeonInputBindings.Action.SteerRight));
        NeonInputBindings.SetValidationKeys(keys.ToArray());
    }
    private void FixedUpdate()
    {
        if (!active || done) return;
        try
        {
            float now = Time.fixedTime, t = now - start, speed = car.SpeedKmh;
            Check(!float.IsNaN(speed) && !float.IsInfinity(speed), "non-finite speed");
            Check(Mathf.Abs(Time.fixedDeltaTime - .01f) < .000001f && Mathf.Abs(Time.timeScale - 1f) < .000001f, "test timing changed");
            Check(!Held(), "streamer safety hold interrupted measurement");
            if (body.position.y <= PadY - 2f || Mathf.Abs(body.position.x) >= 950f || body.position.z <= -600f || body.position.z >= 1600f)
            { boundaryViolation = true; active = false; return; }
            if (!powerslide && launchAt < 0f && car.ThrottleInput >= .95f) launchAt = now;
            if (!powerslide && t > 1f) Check(car.ThrottleInput >= .95f && !car.BrakeInput && !car.HandbrakeInput, "launch input not maintained");
            if (!powerslide && crossing100 < 0f && speed >= 100f) crossing100 = Mathf.Lerp(previousTime, now, Mathf.InverseLerp(previousSpeed, speed, 100f));
            previousTime = now; previousSpeed = speed; samples++;
            Vector3 local = car.transform.InverseTransformDirection(body.linearVelocity);
            float beta = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, yaw = Vector3.Dot(body.angularVelocity, car.transform.up);
            int contacts = Contacts();
            if (!powerslide || t >= 1f)
            {
                minContacts = Mathf.Min(minContacts, contacts); maxTilt = Mathf.Max(maxTilt, Vector3.Angle(car.transform.up, Vector3.up));
                if (speed >= 20f) maxBeta = Mathf.Max(maxBeta, Mathf.Abs(beta));
            }
            float rearTorque = 0f, totalBefore = 0f, frontTransfer = 0f, rearTransfer = 0f, totalShare = 0f;
            bool rearBeyondPeak = false, offBad = false, momentBad = false;
            foreach (var wheel in car.wheels)
            {
                if (wheel == null || wheel.collider == null) continue;
                WheelCollider wc = wheel.collider;
                float expected = wheel.steering ? car.FrontDriveFraction * .5f : (1f - car.FrontDriveFraction) * .5f;
                float shareError = Mathf.Abs(wheel.DriveFraction - expected); maxFractionError = Mathf.Max(maxFractionError, shareError);
                momentBad |= !Finite(shareError) || shareError > .0001f || wheel.driven != (expected > .0001f);
                float identity = Mathf.Abs(wc.motorTorque - (wheel.MotorBeforeAssistsNm - wheel.TcsCutNm + wheel.DifferentialTransferNm));
                maxIdentityError = Mathf.Max(maxIdentityError, identity); momentBad |= !Finite(identity) || identity > .02f;
                if (wheel.steering) frontTransfer += wheel.DifferentialTransferNm; else { rearTransfer += wheel.DifferentialTransferNm; rearTorque += wc.motorTorque; }
                if (drive == PrototypeCarController.DrivetrainMode.Rwd && wheel.steering) momentBad |= Mathf.Abs(wc.motorTorque) > .01f;
                totalBefore += wheel.MotorBeforeAssistsNm; totalShare += wheel.DriveFraction;
                if (!assistsOn) offBad |= !Finite(wheel.TcsCutNm) || !Finite(wheel.NitroTcsCutNm) || !Finite(wheel.EspBrakeRequestedNm) || Mathf.Abs(wheel.TcsCutNm) > .01f || Mathf.Abs(wheel.NitroTcsCutNm) > .01f || Mathf.Abs(wheel.EspBrakeRequestedNm) > .01f;
                if (!wheel.steering && wc.GetGroundHit(out WheelHit hit))
                {
                    float slip = Mathf.Abs(hit.forwardSlip); maxRearSlip = Mathf.Max(maxRearSlip, slip);
                    if (slip > wc.forwardFriction.extremumSlip) { rearBeyondPeak = true; if (car.ThrottleInput > .1f) drivenSlipSeconds += Time.fixedDeltaTime; }
                }
            }
            float axleError = Mathf.Max(Mathf.Abs(frontTransfer), Mathf.Abs(rearTransfer)); maxAxleError = Mathf.Max(maxAxleError, axleError);
            momentBad |= !Finite(totalShare) || !Finite(totalBefore) || !Finite(axleError) || !Finite(car.DifferentialDissipatedPowerW) || !Finite(car.CurrentEngineTorqueNm) ||
                !Finite(car.RegularPeakTorqueNm) || car.CurrentEngineTorqueNm > car.RegularPeakTorqueNm + .5f ||
                Mathf.Abs(totalShare - 1f) > .0001f || axleError > .02f || car.DifferentialDissipatedPowerW < -.01f;
            if (totalBefore > 1f && car.ThrottleInput > .01f) foreach (var wheel in car.wheels)
                if (wheel != null && wheel.collider != null) momentBad |= Mathf.Abs(wheel.MotorBeforeAssistsNm - totalBefore * wheel.DriveFraction) > Mathf.Max(.05f, totalBefore * .001f);
            if (!assistsOn) offBad |= !Finite(assist.EspIntervention) || !Finite(assist.TcsIntervention) || !Finite(assist.ElectronicYawTorqueNm) ||
                assist.EspIntervention > .00001f || assist.TcsIntervention > .00001f || Mathf.Abs(assist.ElectronicYawTorqueNm) > .01f;
            if (t >= (powerslide ? 1f : 0f)) { auditSamples++; if (momentBad) momentViolations++; if (offBad) offViolations++; }
            string p = Phase(t);
            bool powered = powerslide && (p == "power" || p == "hold") && contacts >= 3 && local.z > 0f && beta <= -10f && rearBeyondPeak && rearTorque > 1f;
            // Record overlapping failure causes; do not turn them into exemptions.
            bool powerWindow = powerslide && (p == "power" || p == "hold");
            if (powerWindow)
            {
                powerWindowSteps++;
                if (car.IsRevLimiterActive) limiterSteps++;
                if (rearTorque <= 1f) zeroRearTorqueSteps++;
                if (!rearBeyondPeak) belowPeakSteps++;
            }
            if (poweredSeconds > 0f && !powered)
            {
                powerResets++;
                if (car.IsRevLimiterActive) resetWithLimiter++;
                if (rearTorque <= 1f) resetWithoutRearTorque++;
                if (!rearBeyondPeak) resetBelowPeak++;
                if (!powerWindow || contacts < 3 || local.z <= 0f || beta > -10f) resetOutsideGeometry++;
            }
            bool geometricHold = powerslide && p == "hold" && contacts >= 3 && speed >= 30f && local.z > 0f && beta <= -10f && beta >= -25f;
            geometricHoldSeconds = geometricHold ? geometricHoldSeconds + Time.fixedDeltaTime : 0f;
            longestGeometricHold = Mathf.Max(longestGeometricHold, geometricHoldSeconds);
            poweredSeconds = powered ? poweredSeconds + Time.fixedDeltaTime : 0f; longestPowered = Mathf.Max(longestPowered, poweredSeconds);
            if (poweredSeconds >= .25f) poweredInitiated = true;
            bool held = powerslide && p == "hold" && poweredInitiated && contacts >= 3 && speed >= 30f && local.z > 0f && beta <= -10f && beta >= -25f;
            qualifiedSeconds = held ? qualifiedSeconds + Time.fixedDeltaTime : 0f; longestQualified = Mathf.Max(longestQualified, qualifiedSeconds);
            bool driftGeometry = powerslide && (p == "power" || p == "hold") && contacts >= 3 && local.z > 0f && beta <= -10f && rearBeyondPeak;
            bool holdGeometry = driftGeometry && p == "hold" && speed >= 30f && beta >= -25f;
            // Only a reported limiter cut under requested throttle is eligible;
            // coasting, braking, shift cuts and arbitrary torque gaps are not.
            bool limiterCut = driftGeometry && car.IsRevLimiterActive && car.ThrottleInput > .1f &&
                !car.BrakeInput && !car.HandbrakeInput && Mathf.Abs(rearTorque) <= 1f &&
                Finite(car.CurrentEngineTorqueNm) && Mathf.Abs(car.CurrentEngineTorqueNm) <= .5f;
            bool actualPowered = powered && !car.BrakeInput && !car.HandbrakeInput;
            strictEvidence.Step(driftGeometry, actualPowered, limiterCut, holdGeometry, Time.fixedDeltaTime);
            limiterEvidence.Step(driftGeometry, actualPowered, limiterCut, holdGeometry, Time.fixedDeltaTime);
            bool recover = powerslide && p == "recover" && contacts >= 3 && local.z > 0f && Mathf.Abs(beta) < 5f && Mathf.Abs(yaw) < .12f;
            recoverySeconds = recover ? recoverySeconds + Time.fixedDeltaTime : 0f; longestRecovery = Mathf.Max(longestRecovery, recoverySeconds);
            TraceStep(t, p, speed, local.z, beta, yaw, contacts, rearTorque, rearBeyondPeak, powered);
            if (!powerslide && crossing100 >= 0f) active = false;
        }
        catch (Exception ex) { Finish(false, ex.ToString()); }
    }
    private void TraceStep(float t, string p, float speed, float localZ, float beta, float yaw,
        int contacts, float rearTorque, bool rearBeyondPeak, bool powered)
    {
        if (telemetry == null) return;
        // Shared state is repeated for each wheel. Group by case_id,t_s when
        // aggregating vehicle time; do not count four wheel rows as four steps.
        string common = string.Join(",", new[] { caseIndex.ToString(C), drive.ToString(), assistsOn ? "On" : "Off",
            powerslide ? "slide" : "launch", requestedSpeed.ToString(C), F(t), p, F(speed), F(localZ), F(beta), F(yaw),
            F(car.ThrottleInput), F(car.SteeringAngle), car.GearLabel, F(car.EngineRpm), F(car.MaxEngineRpm),
            car.IsRevLimiterActive ? "1" : "0", F(car.CurrentEngineTorqueNm), F(assist.TcsIntervention), F(assist.EspIntervention),
            contacts.ToString(C), F(rearTorque), rearBeyondPeak ? "1" : "0", powered ? "1" : "0", F(poweredSeconds),
            poweredInitiated ? "1" : "0", F(qualifiedSeconds), F(geometricHoldSeconds), limiterSteps.ToString(C), powerResets.ToString(C) });
        for (int i = 0; i < car.wheels.Length; i++)
        {
            var wheel = car.wheels[i]; if (wheel == null || wheel.collider == null) continue;
            var wc = wheel.collider; bool grounded = wc.GetGroundHit(out WheelHit hit);
            telemetry.WriteLine(common + "," + string.Join(",", new[] { i.ToString(C), wheel.steering ? "1" : "0", wheel.driven ? "1" : "0",
                F(wheel.DriveFraction), grounded ? "1" : "0", F(wc.rpm), F(wc.radius), grounded ? F(hit.forwardSlip) : "NA",
                grounded ? F(hit.sidewaysSlip) : "NA", F(wc.forwardFriction.extremumSlip), F(wheel.MotorBeforeAssistsNm),
                F(wheel.TcsCutNm), F(wheel.DifferentialTransferNm), F(wc.motorTorque), F(wc.brakeTorque), F(wheel.EspBrakeRequestedNm) }));
        }
    }
    private void ReportCase()
    {
        telemetry?.Flush();
        Debug.Log("ELITE DRIVE DIAGNOSTICS " + Identity() + " case_id=" + caseIndex + " power_window_steps=" + powerWindowSteps +
            " limiter_steps=" + limiterSteps + " zero_rear_torque_steps=" + zeroRearTorqueSteps + " below_peak_steps=" + belowPeakSteps +
            " initiation_resets=" + powerResets + " reset_with_limiter=" + resetWithLimiter + " reset_without_rear_torque=" + resetWithoutRearTorque +
            " reset_below_peak=" + resetBelowPeak + " reset_outside_geometry=" + resetOutsideGeometry +
            " geometric_hold_without_latch_s=" + F(longestGeometricHold) + "; diagnostic only, overlapping reset causes, not a powerdrift PASS");

        bool stable = maxTilt < 25f && minContacts >= 3 && !boundaryViolation;
        bool audits = auditSamples > 0 && momentViolations == 0 && offViolations == 0;
        bool legacyGeometrySlide = powerslide && poweredInitiated && longestQualified >= 1f;
        bool strictSlide = powerslide && strictEvidence.EverInitiated && strictEvidence.LongestHold >= 1f - .000001f;
        bool limiterSlide = powerslide && limiterEvidence.EverInitiated && limiterEvidence.LongestHold >= 1f - .000001f;
        bool slide = strictSlide || limiterSlide;
        bool recovered = powerslide && longestRecovery >= .5f;
        allStable &= stable; allAudits &= audits;
        bool reached100 = crossing100 >= 0f && launchAt >= 0f;
        if (!powerslide) allLaunchReached &= reached100;
        if (drive == PrototypeCarController.DrivetrainMode.Rwd && !assistsOn)
        { anyRwdOffStrict |= strictSlide; anyRwdOffTolerant |= limiterSlide; anyRwdOffPowerSlide |= slide; }
        Debug.Log("ELITE DRIVE RESULT " + Identity() + " samples=" + samples + " 0to100_s=" + F(crossing100 >= 0f && launchAt >= 0f ? crossing100 - launchAt : float.NaN) +
            " rear_peak_slip=" + F(maxRearSlip) + " rear_wheel_seconds_above_peak=" + F(drivenSlipSeconds) + " max_beta_deg=" + F(maxBeta) +
            " min_contacts=" + minContacts + " max_tilt_deg=" + F(maxTilt) + " left_pad=" + boundaryViolation + " stable_goal=" + stable +
            " reached_100=" + (powerslide ? "NA" : reached100.ToString()) + " torque_audit=" + audits + " moment_violations=" + momentViolations + " off_violations=" + offViolations +
            " max_identity_nm=" + F(maxIdentityError) + " max_axle_transfer_nm=" + F(maxAxleError) + " max_fraction_error=" + F(maxFractionError) +
            " powered_initiation=" + poweredInitiated + " powered_longest_s=" + F(longestPowered) + " qualified_hold_s=" + F(longestQualified) +
            " legacy_geometry_goal=" + (powerslide ? legacyGeometrySlide.ToString() : "NA") +
            " strict_initiation_s=" + F(strictEvidence.LongestInitiation) + " strict_powered_hold_s=" + F(strictEvidence.LongestHold) +
            " strict_powered_goal=" + (powerslide ? strictSlide.ToString() : "NA") +
            " limiter_initiation_s=" + F(limiterEvidence.LongestInitiation) + " limiter_powered_hold_s=" + F(limiterEvidence.LongestHold) +
            " limiter_best_initiation_gap_s=" + F(limiterEvidence.BestHoldInitiationGap) + " limiter_best_hold_gap_s=" + F(limiterEvidence.BestHoldGap) + " limiter_longest_accepted_cut_s=" + F(limiterEvidence.LongestAcceptedCut) +
            " limiter_accepted_cut_steps=" + limiterEvidence.AcceptedCutSteps + " limiter_tolerant_goal=" + (powerslide ? limiterSlide.ToString() : "NA") +
            " slide_goal=" + (powerslide ? slide.ToString() : "NA") + " recovery_goal=" + (powerslide ? recovered.ToString() : "NA"));
    }
    private float Beta() { Vector3 v = car.transform.InverseTransformDirection(body.linearVelocity); return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg; }
    private bool Held() => streamer != null && streamer.isActiveAndEnabled && streamer.SafetyHeld;
    private string Identity() => "vehicle=bmw_m4_f82 build=elite drive=" + drive + " assists=" + (assistsOn ? "On" : "Off") + " scenario=" + (powerslide ? "slide" : "launch") + " entry_kmh=" + requestedSpeed + (controlledHigherGear ? " gear_offset=" + controlledGearOffset + " gear=" + fixedGear : "") + (controlledModulated ? " driver=modulated target_beta=" + F(controlledTargetBeta) : "");
    private float MaxWheelRpm() { float n = 0f; foreach (var w in car.wheels) if (w != null && w.collider != null) n = Mathf.Max(n, Mathf.Abs(w.collider.rpm)); return n; }
    private int Contacts() { int n = 0; foreach (var w in car.wheels) if (w != null && w.collider != null && w.collider.GetGroundHit(out WheelHit h) && h.collider == road) n++; return n; }
    private void CreatePad()
    {
        Vector3 center = new Vector3(0f, PadY, 500f);
        Check(Physics.OverlapBox(center, new Vector3(1005f, 10f, 1205f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Length == 0, "pad airspace occupied");
        pad = new GameObject("TEMP Elite drivetrain pad"); pad.hideFlags = HideFlags.DontSave; pad.transform.position = center + Vector3.down * .5f;
        var box = pad.AddComponent<BoxCollider>(); box.size = new Vector3(2000f, 1f, 2400f); road = box; Physics.SyncTransforms();
    }
    private void Finish(bool success, string detail)
    {
        if (done) return; done = true; Cleanup();
        string message = "ELITE DRIVE " + (success ? "PASS " : "FAIL ") + detail;
        if (success) Debug.Log(message); else Debug.LogError(message); EditorApplication.Exit(success ? 0 : 1);
    }
    private void Cleanup()
    {
        active = false; NeonInputBindings.EndValidationInput();
        // A disk/flush failure must never prevent restoration of test state.
        var writer = telemetry; telemetry = null;
        if (writer != null)
        {
            try { writer.Dispose(); }
            catch (Exception ex) { Debug.LogError("ELITE DRIVE TELEMETRY close failed: " + ex.Message); }
        }
        if (captured) { Time.fixedDeltaTime = oldStep; Time.timeScale = oldScale; Application.targetFrameRate = oldTarget; QualitySettings.vSyncCount = oldVsync; captured = false; }
        if (pad != null) { Destroy(pad); pad = null; }
    }
    private void OnDestroy() { Cleanup(); }
}
#endif
