#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Steering and braking measurement lab. Uses the real open-world player car,
// the production controller, assists and WheelColliders, and the normal key
// bindings (W/S/A/D through NeonInputBindings -> Controller.Update). Only the
// test setup (vehicle selection, standstill pose on a flat dry asphalt pad)
// bypasses gameplay. Batch: -executeMethod NeonSteerBrakeLab.Run
//   -lab-label <name> -lab-vehicles id,id -lab-modes Arcade,Simulation
//   -lab-tests brake,step,lane -lab-speeds 50,100,160,200,250
[InitializeOnLoad]
public static class NeonSteerBrakeLab
{
    internal const string Active = "NeonSteerBrakeLab.Active";
    static NeonSteerBrakeLab()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(IsolationOwner, false))
            {
                SessionState.SetBool(IsolationOwner, false);
                SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
                NeonEditorTestPlayerPrefs.ClearMemory();
            }
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Active, false)) return;
            SessionState.SetBool(Active, false);
            new GameObject("Steer brake lab (temporary)").AddComponent<NeonSteerBrakeLabRunner>();
        };
    }
    const string IsolationOwner = "NeonSteerBrakeLab.IsolationOwner";

    // Same isolated, in-memory preferences as the other play-mode validations.
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(IsolationOwner, true);
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,
            UnityEditor.SceneManagement.OpenSceneMode.Single);
        SessionState.SetBool(Active, true);
        EditorApplication.isPlaying = true;
    }
}

public sealed class NeonSteerBrakeLabRunner : MonoBehaviour
{
    [Serializable] public sealed class VehicleInfo
    {
        public string id, mode, drivetrain;
        public float massKg, wheelbaseM, frontTrackM, comHeightAboveContactM, comBehindFrontAxleM, yawInertiaKgM2, rollInertiaKgM2, pitchInertiaKgM2;
        public float frontStaticLoadN, rearStaticLoadN, serviceBrakeNm, frontBrakeBias, maxSteerDeg;
        public float frontSideStiffness, rearSideStiffness, frontSideExtremumSlip, rearSideExtremumSlip, sideAsymptoteSlip, sideAsymptoteValue;
        public float frontForwardStiffness, rearForwardStiffness, forwardExtremumSlip, forwardAsymptoteSlip;
        public float springFrontNPerM, springRearNPerM, damperFront, damperRear, suspensionDistanceM;
        public float peakPS, topSpeedKmh, wetness;
        public float[] steerLimitAtKmh = new float[0];
        public float[] steerLimitDeg = new float[0];
    }
    [Serializable] public sealed class BrakeResult
    {
        public string id, mode;
        public float targetKmh, entryKmh, distanceM, normalizedDistanceM, seconds, meanDecelG, steadyDecelG, peakDecelG;
        public float secondsTo08G = -1f, maxAbsYawDegS, maxAbsBetaDeg, lateralDriftM, headingChangeDeg;
        public float meanAbsPressure, meanFrontSlipToPeak, meanRearSlipToPeak, maxPitchDeg, meanFrontBrakeShare;
        public float approachSeconds;
        public int minContacts = 4;
        public bool completed;
        public string note = "";
    }
    [Serializable] public sealed class StepResult
    {
        public string id, mode, throttle;
        public float targetKmh, entryKmh, exitKmh, steerFinalDeg, steer90S = -1f, yaw50S = -1f, yaw90S = -1f;
        public float yawSteadyDegS, yawPeakDegS, yawOvershootPct, latSteadyG, latPeakG, lat50S = -1f;
        public float betaSteadyDeg, betaMaxDeg, kinematicSteerDeg, understeerDeg, yawGain;
        public float frontSlipAngleDeg, rearSlipAngleDeg, frontSidewaysSlip, rearSidewaysSlip;
        public float releaseSettleS = -1f, headingChangeDeg, maxRollDeg;
        public int minContacts = 4, espSamples, tcsSamples;
        public bool spun, completed;
        public string note = "";
    }
    [Serializable] public sealed class LaneResult
    {
        public string id, mode;
        public float targetKmh, entryKmh, exitKmh, pulseS;
        public float peakYawFirstDegS, peakYawSecondDegS, yawLagS = -1f, lateralOffsetM, maxBetaDeg, settleS = -1f;
        public float residualHeadingDeg, maxRollDeg, peakLatG;
        public int minContacts = 4, yawSignChangesAfterRelease;
        public bool spun, completed;
        public string note = "";
    }
    [Serializable] public sealed class DriftResult
    {
        public string id, mode, kind;
        public float targetKmh, entryKmh, maxAngleDeg, meanHoldAngleDeg, driftWindowS, recoverS = -1f, minSpeedKmh, initiatedAtS = -1f, holdEndKmh, longestWindowS;
        public float holdSeconds, peakRearSlip, transitionS = -1f, oppositeWindowS, oppositeMeanAngleDeg, oppositeMaxAngleDeg;
        public bool handbrakeUsed, spun, completed;
        public int minContacts = 4;
        public string note = "";
    }
    [Serializable] public sealed class CornerResult
    {
        public string id, mode, kind;
        public float targetKmh, entryKmh, actionKmh, exitKmh, latBeforeG, yawBeforeDegS, betaBeforeDeg;
        public float yawPeakDegS, yawAfterDegS, yawGainPct, betaMaxDeg, betaAfterDeg, latAfterG, speedGainKmh;
        public float peakRearSlip, meanRearSlip, recoverS = -1f, frontAlphaBeforeDeg, rearAlphaBeforeDeg;
        public int espSamples, tcsSamples, minContacts = 4;
        public bool spun, completed;
        public string note = "";
    }
    [Serializable] public sealed class VmaxResult
    {
        public string id, mode, endGear = "", stopReason = "", shifts = "";
        public float t100 = -1f, t200 = -1f, t300 = -1f, t400 = -1f, vmaxKmh, vmaxAtS, distanceM, limitKmh, endRpm, redlineRpm, massKg, peakPS;
        public bool limiterHit, completed;
    }
    [Serializable] sealed class Report
    {
        public string label, startedLocal, finishedLocal;
        public float fixedDeltaTime, wallSeconds;
        public List<VehicleInfo> vehicles = new List<VehicleInfo>();
        public List<BrakeResult> brakes = new List<BrakeResult>();
        public List<StepResult> steps = new List<StepResult>();
        public List<LaneResult> lanes = new List<LaneResult>();
        public List<DriftResult> drifts = new List<DriftResult>();
        public List<VmaxResult> vmaxes = new List<VmaxResult>();
        public List<CornerResult> corners = new List<CornerResult>();
        public List<string> notes = new List<string>();
    }
    struct Sample
    {
        public float t, speed, yaw, beta, latG, lonG, steer, roll, pitch, heading, absP, frontBrakeShare;
        public float fSlipRatio, rSlipRatio, fSide, rSide, fAlpha, rAlpha;
        public Vector3 position;
        public int contacts;
        public bool esp, tcs;
    }

    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly string[] AllVehicles = {
        "bmw", "bmw_m4_f82", "bmw_m4_g82", "bmw_m5_f90", "bmw_m8_f92", "c63_coupe",
        "nissan_skyline_rb26", "nissan_gtr_r35_nismo", "toyota_supra_a80", "porsche_911_turbo_s", "porsche_911_gt2_rs",
        "porsche_911_gt3_rs_992", "audi_r8_v10_gt", "lamborghini_svj", "ferrari_laferrari", "bugatti_chiron" };
    static readonly Vector3 PadCentre = new Vector3(20000f, 400f, 0f);
    const float PadSize = 12000f;

    readonly Report report = new Report();
    PrototypeCarController car;
    Rigidbody body;
    VillaVehicleSelection selection;
    VehicleAssistSystem assist;
    MethodInfo applyModel, steeringLimits;
    StreamWriter csv;
    string folder;
    double wallStart;
    float lastProgressWall;
    readonly List<Sample> samples = new List<Sample>();
    Vector3 previousVelocity;
    bool havePrevious;
    PrototypeCarController.HandlingMode currentMode;
    string currentId;

    static string Arg(string name, string fallback)
    {
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
    }

    IEnumerator Start()
    {
        wallStart = Time.realtimeSinceStartupAsDouble;
        report.label = Arg("-lab-label", "run");
        report.startedLocal = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        folder = Path.Combine(Arg("-lab-out", "Projektmaterial/Lenkung-Bremsen-20261109"), report.label);
        Directory.CreateDirectory(folder);
        Time.fixedDeltaTime = .01f;
        Time.timeScale = 1f;
        Time.captureDeltaTime = float.Parse(Arg("-lab-frame", ".02"), CultureInfo.InvariantCulture);
        report.fixedDeltaTime = Time.fixedDeltaTime;
        yield return new WaitForSeconds(3f);
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        assist = car != null ? car.GetComponent<VehicleAssistSystem>() : null;
        applyModel = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private);
        steeringLimits = typeof(PrototypeCarController).GetMethod("SteeringLimits", Private);
        if (car == null || body == null || selection == null || assist == null || applyModel == null || steeringLimits == null)
        { Finish("missing player vehicle or reflection target"); yield break; }
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) villa.LeaveVilla();
        yield return new WaitForSeconds(.5f);
        BuildPad();
        DryWeather();
        NeonInputBindings.BeginValidationInput();
        csv = new StreamWriter(Path.Combine(folder, "series.csv"), false, new UTF8Encoding(false));
        csv.WriteLine("vehicle,mode,test,target,t,speed,yawDegS,betaDeg,latG,lonG,steerDeg,rollDeg,pitchDeg,headingDeg,contacts,absP,frontBrakeShare,fSlipRatio,rSlipRatio,fSide,rSide,fAlphaDeg,rAlphaDeg,esp,tcs");

        string[] vehicles = Arg("-lab-vehicles", "all") == "all" ? AllVehicles : Arg("-lab-vehicles", "").Split(',');
        string[] modes = Arg("-lab-modes", "Arcade,Simulation").Split(',');
        string tests = Arg("-lab-tests", "brake,step,lane");
        float[] stepSpeeds = Array.ConvertAll(Arg("-lab-speeds", "50,100,160,200,250").Split(','), s => float.Parse(s, CultureInfo.InvariantCulture));
        float[] brakeSpeeds = Array.ConvertAll(Arg("-lab-brake-speeds", "100,200").Split(','), s => float.Parse(s, CultureInfo.InvariantCulture));
        float[] laneSpeeds = Array.ConvertAll(Arg("-lab-lane-speeds", "100,200").Split(','), s => float.Parse(s, CultureInfo.InvariantCulture));
        string stepThrottle = Arg("-lab-step-throttle", "coast");
        var variants = new List<KeyValuePair<string, Dictionary<string, float>>>();
        foreach (string spec in Arg("-lab-variants", "default:").Split(';'))
        {
            if (spec.Trim().Length == 0) continue;
            string[] head = spec.Split(new[] { ':' }, 2);
            var values = new Dictionary<string, float>();
            if (head.Length > 1)
                foreach (string pair in head[1].Split(','))
                {
                    string[] kv = pair.Split('=');
                    if (kv.Length == 2) values[kv[0].Trim()] = float.Parse(kv[1], CultureInfo.InvariantCulture);
                }
            variants.Add(new KeyValuePair<string, Dictionary<string, float>>(head[0].Trim(), values));
        }
        float[] turnBrakeSpeeds = Array.ConvertAll(Arg("-lab-turnbrake-speeds", "160,200").Split(','), s => float.Parse(s, CultureInfo.InvariantCulture));
        float[] cornerSpeeds = Array.ConvertAll(Arg("-lab-corner-speeds", "60,100,150").Split(','), s => float.Parse(s, CultureInfo.InvariantCulture));
        float[] driftSpeeds =Array.ConvertAll(Arg("-lab-drift-speeds", "55,85").Split(','), s => float.Parse(s, CultureInfo.InvariantCulture));

        foreach (string rawId in vehicles)
        {
            string id = rawId.Trim();
            if (id.Length == 0) continue;
            if (!(bool)applyModel.Invoke(selection, new object[] { id, false }))
            { report.notes.Add("model unavailable: " + id); continue; }
            currentId = id;
            car.ResetDrivetrainForVehicleSelection();
            yield return new WaitForSeconds(1f);
            foreach (string modeName in modes)
            foreach (var variant in variants)
            {
                currentMode = (PrototypeCarController.HandlingMode)Enum.Parse(typeof(PrototypeCarController.HandlingMode), modeName.Trim());
                if (!ApplyVariant(variant.Value)) { Finish("variant overrides unavailable in this project"); yield break; }
                modeLabel = variants.Count > 1 || variant.Key != "default" ? currentMode + "|" + variant.Key : currentMode.ToString();
                yield return ResetCar(1.2f);
                report.vehicles.Add(Describe(stepSpeeds));
                if (Array.IndexOf(tests.Split(','), "vmax") >= 0) yield return VmaxTest();
                if (tests.Contains("brake"))
                    foreach (float speed in brakeSpeeds) yield return BrakeTest(speed);
                if (tests.Contains("step"))
                    foreach (float speed in stepSpeeds) yield return StepTest(speed, stepThrottle);
                if (tests.Contains("lane"))
                    foreach (float speed in laneSpeeds) yield return LaneTest(speed);
                if (tests.Contains("braketurn"))
                    foreach (float speed in turnBrakeSpeeds) yield return BrakeTurnTest(speed);
                foreach (string kind in new[] { "exit", "lift" })
                    if (Array.IndexOf(tests.Split(','), kind) >= 0)
                        foreach (float speed in cornerSpeeds) yield return CornerTest(speed, kind);
                if (car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Rwd)
                    foreach (string kind in new[] { "drift", "power", "transition", "pad", "padtrans" })
                        if (Array.IndexOf(tests.Split(','), kind == "power" ? "powerdrift" : kind) >= 0)
                            foreach (float speed in driftSpeeds) yield return DriftTest(speed, kind);
                Save();
            }
        }
        Finish(null);
    }

    string modeLabel;
    static bool ApplyVariant(Dictionary<string, float> values)
    {
        Type type = typeof(PrototypeCarController).Assembly.GetType("NeonLabOverrides");
        if (type == null) return values.Count == 0;
        var store = (Dictionary<string, float>)type.GetField("Values", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        store.Clear();
        foreach (var item in values) store[item.Key] = item.Value;
        return true;
    }

    void BuildPad()
    {
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.name = "QA asphalt steering brake lab pad";
        pad.transform.position = PadCentre + Vector3.down * .5f;
        pad.transform.localScale = new Vector3(PadSize, 1f, PadSize);
        var surface = pad.AddComponent<NeonTyreSurface>();
        surface.kind = NeonTyreSurface.Kind.Asphalt; surface.wetness = 0f;
        var renderer = pad.GetComponent<Renderer>(); if (renderer != null) renderer.enabled = false;
    }

    void DryWeather()
    {
        var weather = NeonWeatherSystem.Instance;
        if (weather == null) return;
        weather.enabled = false;
        var field = typeof(NeonWeatherSystem).GetField("<SurfaceWetness>k__BackingField", Private);
        if (field != null) field.SetValue(weather, 0f);
    }

    IEnumerator ResetCar(float settleSeconds)
    {
        NeonInputBindings.SetValidationKeys();
        DryWeather();
        car.SetHandlingMode(currentMode);
        assist.SetAssists(true, true);
        car.absEnabled = true;
        car.ResetDrivetrainForVehicleSelection();
        // The workshop queues the stock/saved drivetrain until the chassis is
        // parked; request it again here, at standstill, and verify it below.
        var wantedDrive = PrototypeCarController.StockDrivetrainForVehicle(currentId);
        car.RequestDrivetrain(wantedDrive);
        // Optional uniform engine build (0 = stock .. 4 = full catalogue), also
        // adopted by the controller only while the chassis is parked.
        int power = int.Parse(Arg("-lab-power", "0"), CultureInfo.InvariantCulture);
        if (power > 0 && !car.RequestPowertrainSetup(new PowertrainSetup(currentId, power)))
            report.notes.Add(currentId + ": powertrain level " + power + " rejected");
        car.EngineRunning = true;
        string setupArg = Arg("-lab-setup", "");
        if (setupArg.Length > 0)
        {
            var profile = car.GetComponent<NeonTuningProfile>();
            int style = int.Parse(setupArg, CultureInfo.InvariantCulture);
            if (profile != null && profile.GetSavedLevel(NeonTuningProfile.HandlingStyleCategory) != style)
            { profile.BeginPreview(); profile.SetPreviewLevel(NeonTuningProfile.HandlingStyleCategory, style); profile.Commit(); }
            if (profile == null || Mathf.Abs(car.WorkshopHandlingBias - (style - 2) / 2f) > .001f)
                report.notes.Add(currentId + ": setup " + style + " not installed");
        }
        if (Arg("-lab-esp", "on") == "off") assist.SetAssists(false, false);
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = PadCentre + new Vector3(0f, .9f, -PadSize * .42f);
        body.rotation = Quaternion.identity;
        transform.position = body.position;
        Physics.SyncTransforms();
        float until = Time.fixedTime + settleSeconds;
        while (Time.fixedTime < until)
        {
            if (car.CurrentHandlingMode != currentMode) car.SetHandlingMode(currentMode);
            yield return new WaitForFixedUpdate();
        }
        if (car.CurrentDrivetrain != wantedDrive)
            report.notes.Add(currentId + ": drivetrain " + car.CurrentDrivetrain + " instead of " + wantedDrive);
        havePrevious = false;
    }

    float Heading() { Vector3 f = body.rotation * Vector3.forward; return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg; }

    // Keyboard-style heading hold used only while approaching a test speed.
    KeyCode[] Approach(float targetHeading, bool throttle)
    {
        float error = Mathf.DeltaAngle(targetHeading, Heading());
        var keys = new List<KeyCode>();
        if (throttle) keys.Add(KeyCode.W);
        if (error > 1.2f) keys.Add(KeyCode.A);
        else if (error < -1.2f) keys.Add(KeyCode.D);
        return keys.ToArray();
    }

    // Accelerate along +Z from standstill to the requested speed. Returns via
    // the out flag whether the speed was reached before the timeout.
    IEnumerator AccelerateTo(float targetKmh, float timeout, Action<bool, float> done)
    {
        float start = Time.fixedTime, best = 0f, lastBestAt = start;
        while (true)
        {
            if (car.CurrentHandlingMode != currentMode) car.SetHandlingMode(currentMode);
            float speed = car.SpeedKmh;
            if (speed >= targetKmh) { done(true, Time.fixedTime - start); yield break; }
            if (speed > best + .5f) { best = speed; lastBestAt = Time.fixedTime; }
            if (Time.fixedTime - start > timeout || Time.fixedTime - lastBestAt > 6f) { done(false, best); yield break; }
            NeonInputBindings.SetValidationKeys(Approach(0f, true));
            Progress();
            yield return new WaitForFixedUpdate();
        }
    }

    void Progress()
    {
        if (Time.realtimeSinceStartup - lastProgressWall < 20f) return;
        lastProgressWall = Time.realtimeSinceStartup;
        Debug.Log($"STEERLAB progress {currentId}/{currentMode} t={Time.fixedTime:F0}s wall={Time.realtimeSinceStartupAsDouble - wallStart:F0}s");
    }

    Sample Measure()
    {
        var s = new Sample();
        Vector3 v = body.linearVelocity;
        Vector3 up = body.rotation * Vector3.up, right = body.rotation * Vector3.right, forward = body.rotation * Vector3.forward;
        Vector3 local = Quaternion.Inverse(body.rotation) * v;
        s.t = Time.fixedTime;
        s.speed = car.SpeedKmh;
        s.yaw = Vector3.Dot(body.angularVelocity, up) * Mathf.Rad2Deg;
        s.beta = Mathf.Atan2(local.x, Mathf.Max(.1f, Mathf.Abs(local.z))) * Mathf.Rad2Deg;
        Vector3 a = havePrevious ? (v - previousVelocity) / Time.fixedDeltaTime : Vector3.zero;
        previousVelocity = v; havePrevious = true;
        s.latG = Vector3.Dot(a, right) / 9.81f;
        s.lonG = Vector3.Dot(a, forward) / 9.81f;
        s.steer = car.SteeringAngle;
        Vector3 e = body.rotation.eulerAngles;
        s.roll = Mathf.DeltaAngle(0f, e.z); s.pitch = Mathf.DeltaAngle(0f, e.x);
        s.heading = Heading();
        s.position = body.position;
        s.esp = assist.EspActive; s.tcs = assist.TcsActive;
        int fCount = 0, rCount = 0, absCount = 0; float frontBrake = 0f, totalBrake = 0f;
        foreach (var wheel in car.wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            var wc = wheel.collider;
            totalBrake += wc.brakeTorque; if (wheel.steering) frontBrake += wc.brakeTorque;
            if (wc.brakeTorque > 1f) { s.absP += wheel.AbsPressure; absCount++; }
            if (!wc.GetGroundHit(out WheelHit hit)) continue;
            s.contacts++;
            Vector3 pv = body.GetPointVelocity(hit.point);
            float longV = Vector3.Dot(pv, hit.forwardDir), latV = Vector3.Dot(pv, hit.sidewaysDir);
            float alpha = Mathf.Abs(longV) > 1f ? Mathf.Atan2(latV, Mathf.Abs(longV)) * Mathf.Rad2Deg : 0f;
            float slipToPeak = Mathf.Abs(hit.forwardSlip) / Mathf.Max(.01f, wc.forwardFriction.extremumSlip);
            if (wheel.steering) { fCount++; s.fSlipRatio += slipToPeak; s.fSide += hit.sidewaysSlip; s.fAlpha += alpha; }
            else { rCount++; s.rSlipRatio += slipToPeak; s.rSide += hit.sidewaysSlip; s.rAlpha += alpha; }
        }
        if (fCount > 0) { s.fSlipRatio /= fCount; s.fSide /= fCount; s.fAlpha /= fCount; }
        if (rCount > 0) { s.rSlipRatio /= rCount; s.rSide /= rCount; s.rAlpha /= rCount; }
        s.absP = absCount > 0 ? s.absP / absCount : 1f;
        s.frontBrakeShare = totalBrake > 1f ? frontBrake / totalBrake : 0f;
        return s;
    }

    void Write(string test, float target, Sample s)
    {
        csv.WriteLine(string.Join(",", currentId, modeLabel, test, F(target), F(s.t), F(s.speed), F(s.yaw), F(s.beta), F(s.latG), F(s.lonG),
            F(s.steer), F(s.roll), F(s.pitch), F(s.heading), s.contacts.ToString(), F(s.absP), F(s.frontBrakeShare), F(s.fSlipRatio), F(s.rSlipRatio),
            F(s.fSide), F(s.rSide), F(s.fAlpha), F(s.rAlpha), s.esp ? "1" : "0", s.tcs ? "1" : "0"));
    }
    static string F(float value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    // Full throttle from standstill with the heading hold, until the speed
    // stops rising (less than 0.4 km/h in 6 s), the pad ends or 150 s pass.
    IEnumerator VmaxTest()
    {
        var r = new VmaxResult { id = currentId, mode = modeLabel, limitKmh = car.EffectiveElectronicSpeedLimitKmh,
            massKg = body.mass, peakPS = car.SimulatedPeakPowerPS(false) };
        report.vmaxes.Add(r);
        yield return ResetCar(1f);
        float t0 = Time.fixedTime, best = 0f, bestAt = 0f, distance = 0f;
        var history = new List<KeyValuePair<float, float>>(); string lastGear = car.GearLabel;
        while (true)
        {
            if (car.CurrentHandlingMode != currentMode) car.SetHandlingMode(currentMode);
            NeonInputBindings.SetValidationKeys(Approach(0f, true));
            yield return new WaitForFixedUpdate();
            float t = Time.fixedTime - t0, v = car.SpeedKmh;
            distance += Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * Time.fixedDeltaTime;
            if (r.t100 < 0f && v >= 100f) r.t100 = t;
            if (r.t200 < 0f && v >= 200f) r.t200 = t;
            if (r.t300 < 0f && v >= 300f) r.t300 = t;
            if (r.t400 < 0f && v >= 400f) r.t400 = t;
            if (v > best) { best = v; bestAt = t; }
            if (car.IsRevLimiterActive) r.limiterHit = true;
            if (car.GearLabel != lastGear) { lastGear = car.GearLabel; r.shifts += lastGear + "@" + Mathf.RoundToInt(v) + "/" + Mathf.RoundToInt(car.EngineRpm) + " "; }
            history.Add(new KeyValuePair<float, float>(t, v));
            while (history.Count > 0 && history[0].Key < t - 6f) history.RemoveAt(0);
            Progress();
            if (t > 12f && history.Count > 0 && v - history[0].Value < .4f) { r.stopReason = "flat"; break; }
            if (distance > 9800f) { r.stopReason = "pad end"; break; }
            if (t > 150f) { r.stopReason = "timeout"; break; }
        }
        r.vmaxKmh = best; r.vmaxAtS = bestAt; r.distanceM = distance;
        r.endGear = car.GearLabel; r.endRpm = car.EngineRpm; r.redlineRpm = car.MaxEngineRpm;
        r.completed = true;
        NeonInputBindings.SetValidationKeys(KeyCode.S);
        float until = Time.fixedTime + 25f;
        while (car.SpeedKmh > 2f && Time.fixedTime < until) yield return new WaitForFixedUpdate();
        NeonInputBindings.SetValidationKeys();
        Debug.Log("STEERLAB VMAX " + JsonUtility.ToJson(r));
    }

    IEnumerator BrakeTest(float target)
    {
        var r = new BrakeResult { id = currentId, mode = modeLabel, targetKmh = target };
        report.brakes.Add(r);
        yield return ResetCar(1f);
        bool reached = false; float approach = 0f;
        yield return AccelerateTo(target, 90f, (ok, value) => { reached = ok; approach = value; });
        if (!reached) { r.note = "not reached, best " + approach.ToString("F1", CultureInfo.InvariantCulture) + " km/h"; yield break; }
        r.approachSeconds = approach;
        samples.Clear();
        Measure(); // velocity reference for the first acceleration sample
        r.entryKmh = car.SpeedKmh;
        float t0 = Time.fixedTime, heading0 = Heading(), distance = 0f, peakDecel = 0f;
        Vector3 start = body.position;
        Vector3 direction = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up).normalized;
        NeonInputBindings.SetValidationKeys(KeyCode.S);
        while (true)
        {
            yield return new WaitForFixedUpdate();
            NeonInputBindings.SetValidationKeys(KeyCode.S);
            if (car.CurrentHandlingMode != currentMode) car.SetHandlingMode(currentMode);
            var s = Measure();
            samples.Add(s); Write("brake", target, s);
            distance += Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * Time.fixedDeltaTime;
            r.minContacts = Mathf.Min(r.minContacts, s.contacts);
            r.maxAbsYawDegS = Mathf.Max(r.maxAbsYawDegS, Mathf.Abs(s.yaw));
            r.maxAbsBetaDeg = Mathf.Max(r.maxAbsBetaDeg, Mathf.Abs(s.beta));
            r.maxPitchDeg = Mathf.Max(r.maxPitchDeg, Mathf.Abs(s.pitch));
            float decel = -s.lonG;
            if (s.t - t0 > .02f) peakDecel = Mathf.Max(peakDecel, decel);
            if (r.secondsTo08G < 0f && decel >= .8f) r.secondsTo08G = s.t - t0;
            if (s.speed < .5f) { r.completed = true; break; }
            if (s.t - t0 > 30f) { r.note = "timeout"; break; }
        }
        r.seconds = Time.fixedTime - t0;
        r.distanceM = distance;
        r.normalizedDistanceM = distance * (target / Mathf.Max(1f, r.entryKmh)) * (target / Mathf.Max(1f, r.entryKmh));
        r.meanDecelG = r.entryKmh / 3.6f / Mathf.Max(.01f, r.seconds) / 9.81f;
        r.peakDecelG = peakDecel;
        Vector3 travel = body.position - start;
        r.lateralDriftM = Vector3.Cross(direction, travel).y;
        r.headingChangeDeg = Mathf.DeltaAngle(heading0, Heading());
        float sumDecel = 0f, sumAbs = 0f, sumF = 0f, sumR = 0f, sumShare = 0f; int n = 0;
        foreach (var s in samples)
        {
            if (s.speed > r.entryKmh * .9f || s.speed < Mathf.Max(5f, r.entryKmh * .1f)) continue;
            sumDecel += -s.lonG; sumAbs += s.absP; sumF += s.fSlipRatio; sumR += s.rSlipRatio; sumShare += s.frontBrakeShare; n++;
        }
        if (n > 0) { r.steadyDecelG = sumDecel / n; r.meanAbsPressure = sumAbs / n; r.meanFrontSlipToPeak = sumF / n; r.meanRearSlipToPeak = sumR / n; r.meanFrontBrakeShare = sumShare / n; }
        NeonInputBindings.SetValidationKeys();
        Debug.Log("STEERLAB BRAKE " + JsonUtility.ToJson(r));
    }

    IEnumerator Cruise(float target, float seconds, string test, bool record)
    {
        float until = Time.fixedTime + seconds;
        bool throttle = false;
        while (Time.fixedTime < until)
        {
            float speed = car.SpeedKmh;
            if (speed < target - 1f) throttle = true; else if (speed > target + .3f) throttle = false;
            NeonInputBindings.SetValidationKeys(Approach(0f, throttle));
            yield return new WaitForFixedUpdate();
            if (record) { var s = Measure(); samples.Add(s); Write(test, target, s); }
            else Measure();
        }
    }

    IEnumerator StepTest(float target, string throttleMode)
    {
        var r = new StepResult { id = currentId, mode = modeLabel, targetKmh = target, throttle = throttleMode };
        report.steps.Add(r);
        yield return ResetCar(1f);
        bool reached = false; float best = 0f;
        yield return AccelerateTo(target + 1.5f, 90f, (ok, value) => { reached = ok; best = value; });
        if (!reached) { r.note = "not reached, best " + best.ToString("F1", CultureInfo.InvariantCulture) + " km/h"; yield break; }
        yield return Cruise(target, 1.2f, "step", false);
        samples.Clear();
        r.entryKmh = car.SpeedKmh;
        float t0 = Time.fixedTime, heading0 = Heading();
        bool throttle = false;
        // Full digital right steer for 2.5 s, then release for 3 s.
        while (Time.fixedTime - t0 < 5.5f)
        {
            bool steer = Time.fixedTime - t0 < 2.5f;
            float speed = car.SpeedKmh;
            if (throttleMode == "cruise") { if (speed < target - 1f) throttle = true; else if (speed > target + .3f) throttle = false; }
            var keys = new List<KeyCode>();
            if (steer) keys.Add(KeyCode.D);
            if (throttle) keys.Add(KeyCode.W);
            NeonInputBindings.SetValidationKeys(keys.ToArray());
            yield return new WaitForFixedUpdate();
            if (car.CurrentHandlingMode != currentMode) car.SetHandlingMode(currentMode);
            var s = Measure(); samples.Add(s); Write("step", target, s);
            r.minContacts = Mathf.Min(r.minContacts, s.contacts);
            if (Mathf.Abs(s.beta) > 25f || Mathf.Abs(s.yaw) > 120f) { r.spun = true; }
            if (s.esp) r.espSamples++; if (s.tcs) r.tcsSamples++;
            r.maxRollDeg = Mathf.Max(r.maxRollDeg, Mathf.Abs(s.roll));
        }
        NeonInputBindings.SetValidationKeys();
        r.exitKmh = car.SpeedKmh;
        r.headingChangeDeg = Mathf.DeltaAngle(heading0, Heading());
        // Steady-state window 1.6..2.4 s; response times relative to it.
        float steadyYaw = Avg(samples, t0 + 1.6f, t0 + 2.4f, s => s.yaw);
        r.yawSteadyDegS = steadyYaw;
        r.latSteadyG = Avg(samples, t0 + 1.6f, t0 + 2.4f, s => s.latG);
        r.betaSteadyDeg = Avg(samples, t0 + 1.6f, t0 + 2.4f, s => s.beta);
        r.steerFinalDeg = Avg(samples, t0 + 1.6f, t0 + 2.4f, s => s.steer);
        r.frontSlipAngleDeg = Avg(samples, t0 + 1.6f, t0 + 2.4f, s => s.fAlpha);
        r.rearSlipAngleDeg = Avg(samples, t0 + 1.6f, t0 + 2.4f, s => s.rAlpha);
        r.frontSidewaysSlip = Avg(samples, t0 + 1.6f, t0 + 2.4f, s => s.fSide);
        r.rearSidewaysSlip = Avg(samples, t0 + 1.6f, t0 + 2.4f, s => s.rSide);
        float speedMps = Avg(samples, t0 + 1.6f, t0 + 2.4f, s => s.speed) / 3.6f;
        r.kinematicSteerDeg = Mathf.Atan(car.Wheelbase * steadyYaw * Mathf.Deg2Rad / Mathf.Max(1f, speedMps)) * Mathf.Rad2Deg;
        r.understeerDeg = r.steerFinalDeg - r.kinematicSteerDeg;
        r.yawGain = Mathf.Abs(r.steerFinalDeg) > .01f ? steadyYaw / r.steerFinalDeg : 0f;
        foreach (var s in samples)
        {
            float dt = s.t - t0;
            if (dt > 2.5f) break;
            r.yawPeakDegS = Mathf.Max(r.yawPeakDegS, s.yaw);
            r.latPeakG = Mathf.Max(r.latPeakG, Smooth(samples, s.t, x => x.latG));
            r.betaMaxDeg = Mathf.Max(r.betaMaxDeg, Mathf.Abs(s.beta));
            if (r.steer90S < 0f && s.steer >= .9f * r.steerFinalDeg && r.steerFinalDeg > .05f) r.steer90S = dt;
            if (r.yaw50S < 0f && steadyYaw > .5f && s.yaw >= .5f * steadyYaw) r.yaw50S = dt;
            if (r.yaw90S < 0f && steadyYaw > .5f && s.yaw >= .9f * steadyYaw) r.yaw90S = dt;
            if (r.lat50S < 0f && r.latSteadyG > .05f && Smooth(samples, s.t, x => x.latG) >= .5f * r.latSteadyG) r.lat50S = dt;
        }
        r.yawOvershootPct = steadyYaw > .5f ? 100f * (r.yawPeakDegS - steadyYaw) / steadyYaw : 0f;
        // Release: time until |yaw| stays below 2 deg/s.
        float lastHigh = -1f;
        foreach (var s in samples)
            if (s.t - t0 > 2.5f && Mathf.Abs(s.yaw) >= 2f) lastHigh = s.t - t0 - 2.5f;
        r.releaseSettleS = lastHigh < 0f ? 0f : (lastHigh >= 2.95f ? -1f : lastHigh);
        r.completed = true;
        Debug.Log("STEERLAB STEP " + JsonUtility.ToJson(r));
    }

    IEnumerator LaneTest(float target)
    {
        float pulse = target >= 180f ? .25f : .35f;
        var r = new LaneResult { id = currentId, mode = modeLabel, targetKmh = target, pulseS = pulse };
        report.lanes.Add(r);
        yield return ResetCar(1f);
        bool reached = false; float best = 0f;
        yield return AccelerateTo(target + 1.5f, 90f, (ok, value) => { reached = ok; best = value; });
        if (!reached) { r.note = "not reached, best " + best.ToString("F1", CultureInfo.InvariantCulture) + " km/h"; yield break; }
        yield return Cruise(target, 1.2f, "lane", false);
        samples.Clear();
        r.entryKmh = car.SpeedKmh;
        float t0 = Time.fixedTime, heading0 = Heading();
        Vector3 start = body.position;
        Vector3 direction = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up).normalized;
        float firstSteerPeakT = -1f, firstYawPeakT = -1f, firstYawPeak = 0f;
        while (Time.fixedTime - t0 < 2f * pulse + 3.5f)
        {
            float dt = Time.fixedTime - t0;
            KeyCode[] keys = dt < pulse ? new[] { KeyCode.D } : dt < 2f * pulse ? new[] { KeyCode.A } : new KeyCode[0];
            NeonInputBindings.SetValidationKeys(keys);
            yield return new WaitForFixedUpdate();
            if (car.CurrentHandlingMode != currentMode) car.SetHandlingMode(currentMode);
            var s = Measure(); samples.Add(s); Write("lane", target, s);
            float st = s.t - t0;
            r.minContacts = Mathf.Min(r.minContacts, s.contacts);
            r.maxBetaDeg = Mathf.Max(r.maxBetaDeg, Mathf.Abs(s.beta));
            r.maxRollDeg = Mathf.Max(r.maxRollDeg, Mathf.Abs(s.roll));
            r.peakLatG = Mathf.Max(r.peakLatG, Mathf.Abs(Smooth(samples, s.t, x => x.latG)));
            if (Mathf.Abs(s.beta) > 25f || Mathf.Abs(s.yaw) > 120f) r.spun = true;
            r.lateralOffsetM = Mathf.Max(r.lateralOffsetM, Mathf.Abs(Vector3.Cross(direction, body.position - start).y));
            if (st <= pulse + .3f && s.yaw > firstYawPeak) { firstYawPeak = s.yaw; firstYawPeakT = st; }
            if (st <= pulse + .02f) firstSteerPeakT = st;
            r.peakYawFirstDegS = Mathf.Max(r.peakYawFirstDegS, s.yaw);
            r.peakYawSecondDegS = Mathf.Max(r.peakYawSecondDegS, -s.yaw);
        }
        NeonInputBindings.SetValidationKeys();
        r.exitKmh = car.SpeedKmh;
        r.yawLagS = firstYawPeakT >= 0f && firstSteerPeakT >= 0f ? firstYawPeakT - firstSteerPeakT : -1f;
        r.residualHeadingDeg = Mathf.DeltaAngle(heading0, Heading());
        float release = 2f * pulse, lastHigh = -1f; int sign = 0;
        foreach (var s in samples)
        {
            float st = s.t - (samples.Count > 0 ? samples[0].t : 0f);
            if (st < release) continue;
            if (Mathf.Abs(s.yaw) >= 2f) lastHigh = st - release;
            int now = s.yaw > 1f ? 1 : s.yaw < -1f ? -1 : 0;
            if (now != 0 && sign != 0 && now != sign) r.yawSignChangesAfterRelease++;
            if (now != 0) sign = now;
        }
        r.settleS = lastHigh < 0f ? 0f : (lastHigh >= 3.4f ? -1f : lastHigh);
        r.completed = true;
        Debug.Log("STEERLAB LANE " + JsonUtility.ToJson(r));
    }

    // Analog steering (gamepad-equivalent) for the curve-braking test. The
    // value replaces the controller's steering command after its Update, so
    // the same rack actuator, limits and tyres act on it.
    float? analogSteer, analogThrottle;
    FieldInfo steeringField, throttleField;
    void LateUpdate()
    {
        if (car == null) return;
        if (steeringField == null) steeringField = typeof(PrototypeCarController).GetField("steering", Private);
        if (throttleField == null) throttleField = typeof(PrototypeCarController).GetField("throttle", Private);
        if (analogSteer.HasValue) steeringField?.SetValue(car, Mathf.Clamp(analogSteer.Value, -1f, 1f));
        if (analogThrottle.HasValue) throttleField?.SetValue(car, Mathf.Clamp01(analogThrottle.Value));
    }

    // Steady 0.5 g right-hand curve with analog steering, then full keyboard
    // service braking while the steering input is held.
    IEnumerator BrakeTurnTest(float target)
    {
        var r = new BrakeResult { id = currentId, mode = modeLabel + "/curve", targetKmh = target };
        report.brakes.Add(r);
        yield return ResetCar(1f);
        bool reached = false; float best = 0f;
        yield return AccelerateTo(target + 1.5f, 90f, (ok, value) => { reached = ok; best = value; });
        if (!reached) { r.note = "not reached, best " + best.ToString("F1", CultureInfo.InvariantCulture) + " km/h"; yield break; }
        float input = 0f, integral = 0f;
        float settleUntil = Time.fixedTime + 2.5f;
        bool throttle = false;
        while (Time.fixedTime < settleUntil)
        {
            float v = Mathf.Max(5f, car.SpeedKmh / 3.6f);
            float wantedYaw = .5f * 9.81f / v * Mathf.Rad2Deg;
            float yaw = Vector3.Dot(body.angularVelocity, body.rotation * Vector3.up) * Mathf.Rad2Deg;
            float error = (wantedYaw - yaw) / Mathf.Max(1f, wantedYaw);
            integral = Mathf.Clamp(integral + error * Time.fixedDeltaTime, -2f, 2f);
            input = Mathf.Clamp(.35f * error + .9f * integral, 0f, 1f);
            analogSteer = input;
            float speed = car.SpeedKmh;
            if (speed < target - 1f) throttle = true; else if (speed > target + .3f) throttle = false;
            NeonInputBindings.SetValidationKeys(throttle ? new[] { KeyCode.W } : new KeyCode[0]);
            yield return new WaitForFixedUpdate();
            Measure();
        }
        samples.Clear();
        r.entryKmh = car.SpeedKmh;
        float startLat = Avg(new List<Sample> { Measure() }, -1e9f, 1e9f, s => s.latG);
        r.note = "entry lateral " + startLat.ToString("F2", CultureInfo.InvariantCulture) + " g, input " + input.ToString("F3", CultureInfo.InvariantCulture);
        float t0 = Time.fixedTime, heading0 = Heading(), distance = 0f, peakDecel = 0f;
        NeonInputBindings.SetValidationKeys(KeyCode.S);
        while (true)
        {
            yield return new WaitForFixedUpdate();
            NeonInputBindings.SetValidationKeys(KeyCode.S);
            var s = Measure();
            samples.Add(s); Write("braketurn", target, s);
            distance += Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude * Time.fixedDeltaTime;
            r.minContacts = Mathf.Min(r.minContacts, s.contacts);
            r.maxAbsYawDegS = Mathf.Max(r.maxAbsYawDegS, Mathf.Abs(s.yaw));
            r.maxAbsBetaDeg = Mathf.Max(r.maxAbsBetaDeg, Mathf.Abs(s.beta));
            r.maxPitchDeg = Mathf.Max(r.maxPitchDeg, Mathf.Abs(s.pitch));
            float decel = -s.lonG;
            if (s.t - t0 > .02f) peakDecel = Mathf.Max(peakDecel, decel);
            if (r.secondsTo08G < 0f && decel >= .8f) r.secondsTo08G = s.t - t0;
            if (s.speed < .5f) { r.completed = true; break; }
            if (s.t - t0 > 30f) { r.note += " timeout"; break; }
        }
        analogSteer = null;
        r.seconds = Time.fixedTime - t0;
        r.distanceM = distance;
        r.normalizedDistanceM = distance * (target / Mathf.Max(1f, r.entryKmh)) * (target / Mathf.Max(1f, r.entryKmh));
        r.meanDecelG = r.entryKmh / 3.6f / Mathf.Max(.01f, r.seconds) / 9.81f;
        r.peakDecelG = peakDecel;
        r.headingChangeDeg = Mathf.DeltaAngle(heading0, Heading());
        float sumDecel = 0f, sumAbs = 0f, sumF = 0f, sumR = 0f, sumShare = 0f; int n = 0;
        foreach (var s in samples)
        {
            if (s.speed > r.entryKmh * .9f || s.speed < Mathf.Max(5f, r.entryKmh * .1f)) continue;
            sumDecel += -s.lonG; sumAbs += s.absP; sumF += s.fSlipRatio; sumR += s.rSlipRatio; sumShare += s.frontBrakeShare; n++;
        }
        if (n > 0) { r.steadyDecelG = sumDecel / n; r.meanAbsPressure = sumAbs / n; r.meanFrontSlipToPeak = sumF / n; r.meanRearSlipToPeak = sumR / n; r.meanFrontBrakeShare = sumShare / n; }
        NeonInputBindings.SetValidationKeys();
        Debug.Log("STEERLAB BRAKETURN " + JsonUtility.ToJson(r));
    }

    // Cornering at the limit with the keyboard (full right lock, speed held),
    // then one driver action while the steering stays held:
    //   exit: full throttle for 2.5 s (corner exit with a heavy foot)
    //   lift: throttle released for 2.5 s (lift-off rotation)
    // Finally everything is released for 2.5 s.
    IEnumerator CornerTest(float target, string kind)
    {
        var r = new CornerResult { id = currentId, mode = modeLabel, kind = kind, targetKmh = target };
        report.corners.Add(r);
        yield return ResetCar(1f);
        bool reached = false; float best = 0f;
        yield return AccelerateTo(target + 1.5f, 90f, (ok, value) => { reached = ok; best = value; });
        if (!reached) { r.note = "not reached, best " + best.ToString("F1", CultureInfo.InvariantCulture) + " km/h"; yield break; }
        yield return Cruise(target, 1f, kind, false);
        samples.Clear();
        r.entryKmh = car.SpeedKmh;
        const float settle = 2.2f, action = 2.5f, release = 2.5f;
        float t0 = Time.fixedTime, lastOutside = -1f, slipSum = 0f; int slipN = 0;
        bool throttle = false;
        while (Time.fixedTime - t0 < settle + action + release)
        {
            float dt = Time.fixedTime - t0, speed = car.SpeedKmh;
            var keys = new List<KeyCode>();
            if (dt < settle + action) keys.Add(KeyCode.D);
            if (dt < settle)
            {
                if (speed < target - 1f) throttle = true; else if (speed > target + .3f) throttle = false;
                if (throttle) keys.Add(KeyCode.W);
            }
            else if (dt < settle + action && kind == "exit") keys.Add(KeyCode.W);
            NeonInputBindings.SetValidationKeys(keys.ToArray());
            yield return new WaitForFixedUpdate();
            if (car.CurrentHandlingMode != currentMode) car.SetHandlingMode(currentMode);
            var s = Measure(); samples.Add(s); Write(kind, target, s);
            float st = s.t - t0, a = -s.beta;
            r.minContacts = Mathf.Min(r.minContacts, s.contacts);
            if (st >= settle && st < settle + action)
            {
                if (r.actionKmh <= 0f) r.actionKmh = s.speed;
                r.yawPeakDegS = Mathf.Max(r.yawPeakDegS, s.yaw);
                r.betaMaxDeg = Mathf.Max(r.betaMaxDeg, a);
                r.peakRearSlip = Mathf.Max(r.peakRearSlip, s.rSlipRatio); slipSum += s.rSlipRatio; slipN++;
                if (s.esp) r.espSamples++; if (s.tcs) r.tcsSamples++;
                r.exitKmh = s.speed;
            }
            if (st >= settle && (Mathf.Abs(a) > 30f || Mathf.Abs(s.yaw) > 120f)) r.spun = true;
            if (st >= settle + action && (Mathf.Abs(a) > 4f || Mathf.Abs(s.yaw) > 8f)) lastOutside = st - settle - action;
        }
        NeonInputBindings.SetValidationKeys();
        r.latBeforeG = Avg(samples, t0 + settle - .6f, t0 + settle, s => s.latG);
        r.yawBeforeDegS = Avg(samples, t0 + settle - .6f, t0 + settle, s => s.yaw);
        r.betaBeforeDeg = -Avg(samples, t0 + settle - .6f, t0 + settle, s => s.beta);
        r.frontAlphaBeforeDeg = Avg(samples, t0 + settle - .6f, t0 + settle, s => s.fAlpha);
        r.rearAlphaBeforeDeg = Avg(samples, t0 + settle - .6f, t0 + settle, s => s.rAlpha);
        r.yawAfterDegS = Avg(samples, t0 + settle + action - .6f, t0 + settle + action, s => s.yaw);
        r.betaAfterDeg = -Avg(samples, t0 + settle + action - .6f, t0 + settle + action, s => s.beta);
        r.latAfterG = Avg(samples, t0 + settle + action - .6f, t0 + settle + action, s => s.latG);
        r.yawGainPct = r.yawBeforeDegS > .5f ? 100f * (r.yawPeakDegS - r.yawBeforeDegS) / r.yawBeforeDegS : 0f;
        r.speedGainKmh = r.exitKmh - r.actionKmh;
        r.meanRearSlip = slipN > 0 ? slipSum / slipN : 0f;
        r.recoverS = lastOutside < 0f ? 0f : (lastOutside > release - .1f ? -1f : lastOutside);
        r.completed = true;
        Debug.Log("STEERLAB CORNER " + JsonUtility.ToJson(r));
    }

    // Keyboard drift driver. `angle` is the slide angle in the wanted drift
    // direction; `side` is +1 for a right-hand drift.
    static KeyCode[] DriftKeys(float angle, float side, float lift)
    {
        KeyCode into = side > 0f ? KeyCode.D : KeyCode.A, counter = side > 0f ? KeyCode.A : KeyCode.D;
        if (angle > lift) return new[] { counter };
        if (angle > 22f) return new[] { counter, KeyCode.W };
        if (angle > 10f) return new[] { KeyCode.W };
        return new[] { into, KeyCode.W };
    }

    // RWD drift with ESP/TCS OFF and a fixed keyboard bang-bang driver.
    //   drift:      steer in under power, short handbrake pull if needed, hold, catch
    //   power:      as above but never the handbrake; up to 2.5 s to step out
    //   transition: hold a right-hand drift for 2 s, then flick into a left-hand one
    IEnumerator DriftTest(float target, string kind)
    {
        float hold = float.Parse(Arg("-lab-drift-hold", "3.5"), CultureInfo.InvariantCulture);
        float driftLift = float.Parse(Arg("-lab-drift-lift", "38"), CultureInfo.InvariantCulture);
        var r = new DriftResult { id = currentId, mode = modeLabel, kind = kind, targetKmh = target, minSpeedKmh = 999f, holdSeconds = hold };
        report.drifts.Add(r);
        yield return ResetCar(1f);
        assist.SetAssists(false, false);
        bool reached = false; float best = 0f;
        yield return AccelerateTo(target + 1f, 60f, (ok, value) => { reached = ok; best = value; });
        if (!reached) { r.note = "not reached, best " + best.ToString("F1", CultureInfo.InvariantCulture) + " km/h"; assist.SetAssists(true, true); yield break; }
        yield return Cruise(target, .8f, kind, false);
        samples.Clear();
        r.entryKmh = car.SpeedKmh;
        bool pad = kind == "pad" || kind == "padtrans";
        float initEnd = kind == "power" || pad ? 2.5f : 1f;
        float padTarget = float.Parse(Arg("-lab-pad-angle", "25"), CultureInfo.InvariantCulture);
        float previousAngle = 0f;
        bool trans = kind == "transition" || kind == "padtrans";
        float switchAt = trans ? initEnd + 2f : -1f;
        float holdEnd = trans ? switchAt + 4f : initEnd + hold;
        float firstEnd = trans ? switchAt : holdEnd;
        float side = 1f, switchedAt = -1f;
        float t0 = Time.fixedTime, holdSum = 0f, oppositeSum = 0f; int holdN = 0, oppositeN = 0; float lastOutside = -1f, run = 0f;
        while (Time.fixedTime - t0 < holdEnd + 3.5f)
        {
            float dt = Time.fixedTime - t0;
            Vector3 local = Quaternion.Inverse(body.rotation) * body.linearVelocity;
            float angle = -Mathf.Atan2(local.x, Mathf.Max(.1f, Mathf.Abs(local.z))) * Mathf.Rad2Deg; // right-hand drift > 0
            var keys = new List<KeyCode>();
            if (dt < .7f) { keys.Add(KeyCode.D); keys.Add(KeyCode.W); }
            else if (dt < initEnd && r.initiatedAtS < 0f)
            {
                keys.Add(KeyCode.D); keys.Add(KeyCode.W);
                if (kind != "power" && !pad) { keys.Add(KeyCode.Space); r.handbrakeUsed = true; }
            }
            else if (dt < holdEnd)
            {
                if (switchAt > 0f && dt >= switchAt && side > 0f) { side = -1f; switchedAt = dt; }
                if (pad)
                {
                    // Gamepad-style driver: front wheels follow the travel
                    // direction, plus a correction towards the target angle;
                    // throttle meters the slide.
                    float sa = angle * side, rate = (angle - previousAngle) * side / Time.fixedDeltaTime;
                    float wantedDeg = side * (-sa - .6f * (sa - padTarget) - .08f * rate);
                    analogSteer = car.SteeringInputForAngle(Mathf.Clamp(wantedDeg, -45f, 45f));
                    analogThrottle = Mathf.Clamp(.55f + .035f * (padTarget - sa) - .006f * rate, .12f, 1f);
                }
                else keys.AddRange(DriftKeys(angle * side, side, driftLift));
            }
            else
            {
                analogSteer = null; analogThrottle = null;
                if (angle > 4f) keys.Add(KeyCode.A);
                else if (angle < -4f) keys.Add(KeyCode.D);
            }
            previousAngle = angle;
            NeonInputBindings.SetValidationKeys(keys.ToArray());
            yield return new WaitForFixedUpdate();
            var s = Measure(); samples.Add(s); Write(kind, target, s);
            float st = s.t - t0;
            float a = -s.beta;
            r.minContacts = Mathf.Min(r.minContacts, s.contacts);
            r.maxAngleDeg = Mathf.Max(r.maxAngleDeg, a);
            r.minSpeedKmh = Mathf.Min(r.minSpeedKmh, s.speed);
            if (r.initiatedAtS < 0f && a > 10f) r.initiatedAtS = st;
            if (st > initEnd && st < firstEnd)
            {
                holdSum += a; holdN++; r.holdEndKmh = s.speed;
                r.peakRearSlip = Mathf.Max(r.peakRearSlip, s.rSlipRatio);
                if (a >= 10f && a <= 45f) { r.driftWindowS += Time.fixedDeltaTime; run += Time.fixedDeltaTime; r.longestWindowS = Mathf.Max(r.longestWindowS, run); }
                else run = 0f;
            }
            if (switchedAt >= 0f && st < holdEnd)
            {
                if (r.transitionS < 0f && -a > 10f) r.transitionS = st - switchedAt;
                r.oppositeMaxAngleDeg = Mathf.Max(r.oppositeMaxAngleDeg, -a);
                if (r.transitionS >= 0f) { oppositeSum += -a; oppositeN++; if (-a >= 10f && -a <= 45f) r.oppositeWindowS += Time.fixedDeltaTime; }
                r.holdEndKmh = s.speed;
            }
            if (trans ? Mathf.Abs(a) > 100f : (a > 100f || a < -45f)) r.spun = true;
            if (st >= holdEnd && (Mathf.Abs(a) > 5f || Mathf.Abs(s.yaw) > 10f)) lastOutside = st - holdEnd;
        }
        NeonInputBindings.SetValidationKeys();
        analogSteer = null; analogThrottle = null;
        assist.SetAssists(true, true);
        r.meanHoldAngleDeg = holdN > 0 ? holdSum / holdN : 0f;
        r.oppositeMeanAngleDeg = oppositeN > 0 ? oppositeSum / oppositeN : 0f;
        r.recoverS = lastOutside < 0f ? 0f : (lastOutside > 3.4f ? -1f : lastOutside);
        r.completed = true;
        Debug.Log("STEERLAB DRIFT " + JsonUtility.ToJson(r));
    }

    static float Avg(List<Sample> list, float from, float to, Func<Sample, float> pick)
    {
        float sum = 0f; int n = 0;
        foreach (var s in list) if (s.t >= from && s.t <= to) { sum += pick(s); n++; }
        return n > 0 ? sum / n : 0f;
    }
    static float Smooth(List<Sample> list, float at, Func<Sample, float> pick) => Avg(list, at - .025f, at + .025f, pick);

    VehicleInfo Describe(float[] speeds)
    {
        var info = new VehicleInfo { id = currentId, mode = modeLabel, drivetrain = car.CurrentDrivetrain.ToString() };
        info.massKg = body.mass;
        info.wheelbaseM = car.Wheelbase;
        info.maxSteerDeg = car.maximumSteeringAngle;
        info.serviceBrakeNm = car.brakeTorque;
        info.frontBrakeBias = car.frontBrakeBias;
        info.peakPS = car.SimulatedPeakPowerPS(false);
        info.topSpeedKmh = car.BaseTopSpeedKmh;
        info.wetness = NeonWeatherSystem.Wetness;
        Vector3 com = body.worldCenterOfMass;
        float frontZ = 0f, rearZ = 0f, contactY = 0f, minX = 1e9f, maxX = -1e9f; int nf = 0, nr = 0, nc = 0;
        foreach (var wheel in car.wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            var wc = wheel.collider;
            Vector3 p = car.transform.InverseTransformPoint(wc.transform.position);
            if (wc.GetGroundHit(out WheelHit hit))
            {
                contactY += hit.point.y; nc++;
                if (wheel.steering) info.frontStaticLoadN += hit.force; else info.rearStaticLoadN += hit.force;
            }
            if (wheel.steering)
            {
                frontZ += p.z; nf++; minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                info.frontSideStiffness = wc.sidewaysFriction.stiffness; info.frontSideExtremumSlip = wc.sidewaysFriction.extremumSlip;
                info.frontForwardStiffness = wc.forwardFriction.stiffness;
                info.springFrontNPerM = wc.suspensionSpring.spring; info.damperFront = wc.suspensionSpring.damper;
            }
            else
            {
                rearZ += p.z; nr++;
                info.rearSideStiffness = wc.sidewaysFriction.stiffness; info.rearSideExtremumSlip = wc.sidewaysFriction.extremumSlip;
                info.rearForwardStiffness = wc.forwardFriction.stiffness;
                info.springRearNPerM = wc.suspensionSpring.spring; info.damperRear = wc.suspensionSpring.damper;
            }
            info.sideAsymptoteSlip = wc.sidewaysFriction.asymptoteSlip; info.sideAsymptoteValue = wc.sidewaysFriction.asymptoteValue;
            info.forwardExtremumSlip = wc.forwardFriction.extremumSlip; info.forwardAsymptoteSlip = wc.forwardFriction.asymptoteSlip;
            info.suspensionDistanceM = wc.suspensionDistance;
        }
        info.frontTrackM = maxX - minX;
        if (nc > 0) info.comHeightAboveContactM = com.y - contactY / nc;
        Vector3 localCom = car.transform.InverseTransformPoint(com);
        if (nf > 0) info.comBehindFrontAxleM = frontZ / nf - localCom.z;
        Vector3 axisUp = Quaternion.Inverse(body.inertiaTensorRotation) * Vector3.up;
        Vector3 axisFwd = Quaternion.Inverse(body.inertiaTensorRotation) * Vector3.forward;
        Vector3 axisRight = Quaternion.Inverse(body.inertiaTensorRotation) * Vector3.right;
        info.yawInertiaKgM2 = Vector3.Dot(Vector3.Scale(axisUp, body.inertiaTensor), axisUp);
        info.rollInertiaKgM2 = Vector3.Dot(Vector3.Scale(axisFwd, body.inertiaTensor), axisFwd);
        info.pitchInertiaKgM2 = Vector3.Dot(Vector3.Scale(axisRight, body.inertiaTensor), axisRight);
        // Steering angle envelope (full input) at each test speed, using the
        // controller's own mapping in the current handling mode.
        info.steerLimitAtKmh = speeds;
        info.steerLimitDeg = new float[speeds.Length];
        Vector3 saved = body.linearVelocity;
        for (int i = 0; i < speeds.Length; i++)
        {
            body.linearVelocity = body.rotation * Vector3.forward * (speeds[i] / 3.6f);
            object[] args = { 1f, 0f, 0f };
            steeringLimits.Invoke(car, args);
            info.steerLimitDeg[i] = Mathf.Min((float)args[1], (float)args[2]);
        }
        body.linearVelocity = saved;
        Debug.Log("STEERLAB VEHICLE " + JsonUtility.ToJson(info));
        return info;
    }

    void Save()
    {
        report.wallSeconds = (float)(Time.realtimeSinceStartupAsDouble - wallStart);
        report.finishedLocal = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        File.WriteAllText(Path.Combine(folder, "report.json"), JsonUtility.ToJson(report, true));
        csv?.Flush();
    }

    void Finish(string error)
    {
        try { NeonInputBindings.EndValidationInput(); } catch { }
        Time.captureDeltaTime = 0f;
        if (error != null) report.notes.Add("ERROR " + error);
        try { Save(); } catch (Exception e) { Debug.LogError(e); }
        csv?.Dispose(); csv = null;
        Debug.Log("STEERLAB " + (error == null ? "DONE" : "FAIL " + error) + " folder=" + folder);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}
#endif
