#if UNITY_EDITOR || NEON_ROAD_REVIEW_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

// Opt-in review on the actual streamed highway and Suzuka collision geometry.
// Digital pedals/steering pass through the normal gameplay binding backend.
public sealed partial class NeonHandlingRoadReviewRunner : MonoBehaviour
{
    public const string WindowsCompany = "NeonPhysicsQA1";
    public const string WindowsProduct = "NeonResponseQA061";

#if NEON_ROAD_REVIEW_QA && !UNITY_EDITOR
    static bool windowsInputActive;
    static NeonGamepad.DriveInput windowsGamepad;
    static int keyFrame = -1;
    static KeyCode[] pendingKeys = Array.Empty<KeyCode>(), heldKeys = Array.Empty<KeyCode>(), previousKeys = Array.Empty<KeyCode>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void InstallWindowsReview()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (Application.productName != WindowsProduct || Application.companyName != WindowsCompany ||
            !NeonSaveSystem.IsDiagnosticRun || Array.IndexOf(args, "-neon-review-windows") < 0) return;
        if (Array.IndexOf(args, "-neon-rwd-drift") >= 0)
            new GameObject("Windows drift review").AddComponent<NeonRwdDriftReviewRunner>();
        else
            new GameObject("Windows road review").AddComponent<NeonHandlingRoadReviewRunner>();
    }

    internal static void BeginWindowsInput()
    {
        windowsInputActive=true;
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-review-no-nitro")>=0) {
            foreach(var bottle in FindObjectsByType<VehicleNitro>(FindObjectsSortMode.None)) {
                bottle.RestoreState(default);bottle.enabled=false;
            }
            Debug.Log("REVIEW NITRO DISABLED: no activation or boost state");
        }
    }
    internal static void SetReviewGamepad(float steering, float accelerator, bool handbrake, float brake=0f)
    {
        float magnitude = Mathf.Clamp01(Mathf.Abs(steering));
        short stick = magnitude <= .0001f ? (short)0 :
            (short)Mathf.RoundToInt(Mathf.Sign(steering) * Mathf.Lerp(7849f, 32767f, magnitude));
        byte trigger = accelerator <= .0001f ? (byte)0 : (byte)Mathf.RoundToInt(Mathf.Lerp(30f, 255f, Mathf.Clamp01(accelerator)));
        byte brakeTrigger=brake<=.0001f?(byte)0:(byte)Mathf.RoundToInt(Mathf.Lerp(30f,255f,Mathf.Clamp01(brake)));
        windowsGamepad = new NeonGamepad.DriveInput(stick, trigger, brakeTrigger, handbrake);
    }
    internal static bool TryReadWindowsGamepad(out NeonGamepad.DriveInput sample)
    {
        sample = windowsGamepad;
        return windowsInputActive;
    }

    internal static bool TryReadWindowsKey(KeyCode key, bool down, out bool pressed)
    {
        pressed = false;
        if (!windowsInputActive) return false;
        if (keyFrame != Time.frameCount)
        {
            keyFrame = Time.frameCount;
            previousKeys = heldKeys;
            heldKeys = pendingKeys;
        }
        pressed = Array.IndexOf(heldKeys, key) >= 0 && (!down || Array.IndexOf(previousKeys, key) < 0);
        return true;
    }
#endif

    internal static void SetKeys(params KeyCode[] keys)
    {
#if UNITY_EDITOR
        NeonInputBindings.SetValidationKeys(keys);
#else
        pendingKeys = keys;
#endif
    }

    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Root = "Projektmaterial/Fahrvergleich-20261105";
    [Serializable] sealed class Row
    {
        public string vehicle, mode, route, issue;
        public string drivetrain;
        public float actualPowerPS, tyreGrip, serviceBrakeTorque;
        public bool espEnabled, nitroDisabled;
        public bool completed, brakingCompleted;
        public bool tcsEnabled;
        public int powertrainLevel;
        public float secondsTo10Kmh = -1, secondsTo30Kmh = -1, secondsTo50Kmh = -1;
        public float launchMaxSlip, launchSpeedLossKmh;
        public float secondsToDriveTorque = -1f, secondsTo2Kmh = -1f, secondsToFirstMotion = -1f;
        public float launchStartRpm, launchPeakStoppedRpm, launchRpmAt2Kmh, launchRpmAt5Kmh;
        public float secondsToRollOnTorque = -1f, rollOnStartKmh, rollOnEndKmh, rollOnStartRpm, rollOnEndRpm;
        public string rollOnStartGear, rollOnEndGear;
        public float launchRpmBelow5Kmh, launchRpmBelow10Kmh, launchDrivenWheelRpmBelow10Kmh;
        public int launchSamples, launchStrongCutSamples;
        public float progressM, distanceM, seconds, maxSpeedKmh, maxLateralM, meanLateralM, maxBetaDeg, maxRollDeg;
        public float maxVerticalG, maxAirborneS, brakeStartKmh, brakeDistanceM, brakeSeconds, brakeEndKmh;
        public float heldBrakeEndKmh, heldBrakeTravelM;
        public string heldBrakeGear;
        public bool reverseAfterReleaseWorks;
        public int brakeWheelSamples, minBrakeContacts = 4;
        public float maxBrakeRollDeg, maxBrakeLateralM, brakeFullPressureFraction;
        public float meanBrakePressure, meanBrakeSlipToPeak, meanBrakeTorqueNm;
        public float maxBrakeBetaDeg, firstTwoDegreeSteerSeconds = -1, peakProbeYawDegS, peakProbeRollDeg, peakProbeSteerDeg;
        public float measuredFramesPerSecond;
        public int samples, threeContactSamples, tcsSamples, espSamples, collisions, steeringReversals;
        public Swerve swerve;
        public List<SideContact> sideContacts;
    }
    [Serializable] sealed class SideContact
    {
        public string phase, collider;
        public float seconds, speedKmh;
    }
    [Serializable] sealed class Swerve
    {
        public float keyGapS;
        public float targetKmh, entryKmh, peakRollDeg, peakSlipDeg, peakYawDegS, releaseRollRmsDeg, releaseYawRmsDegS;
        public float lowestSteeringSpeedKmh, peakLateralM;
        public int minContacts = 4, yawSignChanges;
        public float[] steerDelay = { -1f, -1f, -1f, -1f }, yawDelay = { -1f, -1f, -1f, -1f };
        float startedAt = -1f, commandAt, rollSquares, yawSquares;
        int phase = -1, releaseSamples, lastYawSign;

        const float PulseS = .2f;
        bool betweenCommands;

        public bool Complete(float now) => startedAt >= 0f && now - startedAt >= 1.8f + 3 * keyGapS;
        public string ContactPhase => phase < 0 ? "approach" : phase < 4 ? "steering" : "release";

        public bool Input(float now, float speed, out float turn)
        {
            turn = 0f;
            if (startedAt < 0f)
            {
                // Give a governed car time to start the probe just below the limiter.
                float tolerance = targetKmh >= 200f ? .75f : 0f;
                if (speed < targetKmh - tolerance) return false;
                startedAt = now;
                lowestSteeringSpeedKmh = entryKmh = speed;
            }
            float elapsed = now - startedAt;
            float interval = PulseS + keyGapS;
            int next = elapsed >= 4 * PulseS + 3 * keyGapS - .0002f
                ? 4 : Mathf.FloorToInt(elapsed / interval + .001f);
            if (phase != next) { phase = next; commandAt = now; }
            betweenCommands = phase < 3 && elapsed - phase * interval >= PulseS && keyGapS > 0f;
            if (phase < 4 && !betweenCommands) turn = phase % 2 == 0 ? 1f : -1f;
            return true;
        }

        public void Sample(float now, float steering, float yaw, float roll, float slip, int contacts, float speed, float lateral)
        {
            if (phase < 0 || Complete(now)) return;
            peakRollDeg = Mathf.Max(peakRollDeg, roll);
            peakSlipDeg = Mathf.Max(peakSlipDeg, slip);
            peakYawDegS = Mathf.Max(peakYawDegS, Mathf.Abs(yaw));
            peakLateralM = Mathf.Max(peakLateralM, lateral);
            minContacts = Mathf.Min(minContacts, contacts);
            if (phase < 4)
            {
                lowestSteeringSpeedKmh = Mathf.Min(lowestSteeringSpeedKmh, speed);
                if (Mathf.Abs(yaw) > 1f)
                {
                    int currentSign = yaw > 0f ? 1 : -1;
                    if (lastYawSign != 0 && lastYawSign != currentSign) yawSignChanges++;
                    lastYawSign = currentSign;
                }
                if (betweenCommands) return;
                float sign = phase % 2 == 0 ? 1f : -1f;
                float delay = Mathf.Max(0f, now - commandAt);
                if (steerDelay[phase] < 0f && steering * sign > .25f) steerDelay[phase] = delay;
                if (yawDelay[phase] < 0f && yaw * sign > 1f) yawDelay[phase] = delay;
            }
            else if (now - commandAt >= .2f)
            {
                releaseSamples++;
                rollSquares += roll * roll;
                yawSquares += yaw * yaw;
                releaseRollRmsDeg = Mathf.Sqrt(rollSquares / releaseSamples);
                releaseYawRmsDegS = Mathf.Sqrt(yawSquares / releaseSamples);
            }
        }
    }
    [Serializable] sealed class Report
    {
        public string method = "Editor automated digital gameplay keys -> bindings -> controller -> native PhysX; actual highway and Suzuka; stock, automatic, ESP/ABS ON, TCS per result";
        public List<Row> results = new List<Row>();
        public bool finished;
        public bool directionGateChecked;
    }
    readonly Report report = new Report();
    readonly List<Vector3> path = new List<Vector3>(); readonly List<float> stations = new List<float>();
    PrototypeCarController car; Rigidbody body; VehicleAssistSystem assists; VehicleTuning tuning; NeonTuningProfile profile;
    Camera reviewCamera;
    Row row; string folder; StreamWriter csv; bool active, done, track, visual, brakeHeld;
    string reviewRoute;
    int segment; float startTime, sampleAt, lateralSum, airborne, pulseStart = -1, lastTurn, rollOnAt = -1f, brakeSampleAt = -1f;
    Vector3 previousPosition, previousVelocity; double deadline;
    string Arg(string key, string fallback) { var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
    IEnumerator Start()
    {
        folder = Path.Combine(Arg("-neon-review-output", Root), Arg("-neon-review-tag", "baseline")); Directory.CreateDirectory(folder);
        visual = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-review-visual") >= 0;
        deadline = Time.realtimeSinceStartupAsDouble + double.Parse(Arg("-neon-review-wall-seconds","1800"),System.Globalization.CultureInfo.InvariantCulture);
        var stack = new Stack<IEnumerator>();
        bool fixture = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-review-chassis") >= 0;
#if NEON_ROAD_REVIEW_QA && !UNITY_EDITOR
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-review-track-limit") >= 0) stack.Push(TrackLimitSuite());
        else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-review-gamepad") >= 0) stack.Push(GamepadSuite());
        else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-review-launch-visual") >= 0) stack.Push(LaunchVisualSuite());
        else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-review-performance") >= 0) stack.Push(PerformanceSuite());
        else
#endif
        stack.Push(fixture ? ChassisSuite() : Suite());
        while (stack.Count > 0 && !done)
        {
            bool moved = false; object value = null; Exception error = null;
            try { if (stack.Peek().MoveNext()) { moved = true; value = stack.Peek().Current; } else stack.Pop(); }
            catch (Exception e) { error = e; }
            if (error != null) { Finish(false, error.ToString()); yield break; }
            if (!moved) continue;
            if (value is IEnumerator nested) { stack.Push(nested); continue; }
            yield return value;
        }
        if (!done) { report.finished = true; Finish(true, "Driving review completed; evaluate individual findings separately"); }
    }
    IEnumerator Suite()
    {
#if UNITY_EDITOR
        Require(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "Preferences not isolated");
#else
        Require(NeonSaveSystem.IsDiagnosticRun && Application.productName == WindowsProduct &&
            Application.companyName == WindowsCompany, "Unisolated Windows player");
        Debug.Log("WINDOWS ROAD REVIEW READY");
        Application.runInBackground = true;
#endif
        bool checkDirection = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-review-stop-gate") >= 0;
        if (checkDirection) CheckDirectionGate();
        yield return new WaitForSeconds(3);
        car = FindAnyObjectByType<PrototypeCarController>(); Require(car != null, "Player missing");
        body = car.GetComponent<Rigidbody>(); assists = car.GetComponent<VehicleAssistSystem>();
        car.gameObject.AddComponent<NeonHandlingRoadCollisionObserver>().Contact = collision =>
        {
            if (!active || row == null) return;
            foreach (var contact in collision.contacts)
            {
                if (Vector3.Dot(contact.normal, Vector3.up) >= .5f) continue;
                row.collisions++;
                if (row.swerve != null || brakeSampleAt >= 0f)
                {
                    if (row.sideContacts == null) row.sideContacts = new List<SideContact>();
                    row.sideContacts.Add(new SideContact {
                        phase = brakeSampleAt >= 0f ? "braking" : row.swerve.ContactPhase,
                        collider = collision.collider.name,
                        seconds = Time.time - startTime, speedKmh = car.SpeedKmh
                    });
                }
                break;
            }
        };
        tuning = car.GetComponent<VehicleTuning>(); profile = car.GetComponent<NeonTuningProfile>();
        var villa = car.GetComponent<VillaGarageTransition>(); if (villa != null && villa.InVilla) villa.LeaveVilla();
#if UNITY_EDITOR
        NeonInputBindings.BeginValidationInput();
#else
        BeginWindowsInput();
#endif
        Time.fixedDeltaTime = .01f; Time.timeScale = 1;
        int targetFrameRate = int.Parse(Arg("-neon-review-frame-rate", "0"));
        Time.captureDeltaTime = targetFrameRate > 0 ? 0f : .02f;
        Application.targetFrameRate = targetFrameRate > 0 ? targetFrameRate : -1;
        QualitySettings.vSyncCount = 0;
        if (visual)
        {
            reviewCamera = Camera.main;
            Require(reviewCamera != null, "No gameplay camera for visual samples");
            // Sample the actual view at checkpoints without rendering thousands
            // of intervening frames. Camera follow scripts continue to update.
            foreach (var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None)) camera.enabled = false;
        }
        string[] vehicles = Arg("-neon-review-vehicles", string.Join(",", GarageVehicleCollection.StandardFleetIds)).Split(',');
        bool launchOnly = Arg("-neon-review-launch", "false") == "true";
        string tcsOption = Arg("-neon-review-tcs", "on");
        bool[] tcsStates = tcsOption == "both" ? new[] { true, false } : new[] { tcsOption == "on" };
        string swerveOption = Arg("-neon-review-swerve", "");
        bool swerveOnly = swerveOption.Length > 0;
        float keyGapS = float.Parse(Arg("-neon-review-swerve-gap", "0"), System.Globalization.CultureInfo.InvariantCulture);
        Require(keyGapS >= 0f && keyGapS <= .1f, "Steering key gap outside supported range");
        string[] speeds = swerveOnly ? swerveOption.Split(',') : new[] { "0" };
        string[] modes = Arg("-neon-review-modes", swerveOnly ? "Arcade" : "Arcade,Simulation").Split(',');
        int powertrainLevel = int.Parse(Arg("-neon-review-powertrain-level", "0"), System.Globalization.CultureInfo.InvariantCulture);
        Require(powertrainLevel >= 0 && powertrainLevel <= 4, "Powertrain level must be 0–4");
        if (swerveOnly) report.method = "Automated gameplay keys on the world highway, from standstill; automatic, ESP/ABS ON, TCS and powertrain level per result";
#if !UNITY_EDITOR
        report.method = report.method.Replace("Editor ", "Windows standalone QA ");
#endif
        bool rollOn = Arg("-neon-review-roll-on", "false") == "true";
        float brakeKmh = float.Parse(Arg("-neon-review-brake-kmh", "0"), System.Globalization.CultureInfo.InvariantCulture);
        Require(brakeKmh >= 0f && brakeKmh <= 250f, "Brake review speed outside supported range");
        string[] routes = Arg("-neon-review-routes", swerveOnly ? "Welt" : "Welt,Suzuka").Split(',');
        foreach (string route in routes)
        foreach (string id in vehicles)
        foreach (string modeName in modes)
        foreach (bool useTcs in tcsStates)
        foreach (string speed in speeds)
        {
            var mode = Enum.Parse<PrototypeCarController.HandlingMode>(modeName);
            float targetKmh = float.Parse(speed, System.Globalization.CultureInfo.InvariantCulture);
            if(Arg("-neon-review-cap-probe","false")=="true")targetKmh=Mathf.Min(targetKmh,PrototypeCarController.BaseTopSpeedForVehicle(id)*.90f);
            reviewRoute = route;
            track = route != "Welt"; BuildRoute(targetKmh >= 200f || brakeKmh >= 150f); active = false; row = null; csv?.Dispose(); csv = null;
            Keys(0, 0, true); car.EngineRunning = false; profile.Cancel(); car.ClearDriverInput();
            body.constraints = RigidbodyConstraints.FreezeAll; body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.position = path[0] + Vector3.up * .85f; body.rotation = Quaternion.LookRotation(path[1] - path[0], Vector3.up);
            car.transform.SetPositionAndRotation(body.position, body.rotation); Physics.SyncTransforms();
            var selection = car.GetComponent<VillaVehicleSelection>();
            Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden).Invoke(selection, new object[] { id, false }), "Unavailable model " + id);
            yield return null; yield return null;
            if(Arg("-neon-review-reset-catalog","false")=="true") {
                profile.BeginPreview();profile.ResetEnginePreviewToStock();
                for(int part=16;part<NeonTuningProfile.CategoryCount;part++)profile.SetPreviewLevel(part,NeonTuningProfile.DefaultLevel(id,part));
                profile.SetPreviewLevel(NeonWorkshopCatalog.Nitro,1);profile.Commit();
            }
            foreach (VehicleTuning.Upgrade upgrade in Enum.GetValues(typeof(VehicleTuning.Upgrade))) tuning.SetUpgradeLevel(upgrade, 0);
            tuning.SetGearCount(NeonVehicleCalibration.ForVehicle(id).forwardRatios.Length);
            car.ResetDrivetrainForVehicleSelection();
            int measuredPowertrainLevel=powertrainLevel;
#if NEON_ROAD_REVIEW_QA && !UNITY_EDITOR
            int catalogStage=int.Parse(Arg("-neon-review-catalog-stage","-1"));
            if(catalogStage>=0) {
                Require(catalogStage<=4,"Invalid catalog road-test tier");
                measuredPowertrainLevel=catalogStage;
                profile.Cancel();profile.BeginPreview();profile.ResetEnginePreviewToStock();
                for(int part=16;part<NeonTuningProfile.CategoryCount;part++)profile.SetPreviewLevel(part,NeonTuningProfile.DefaultLevel(id,part));
                for(int item=NeonWorkshopCatalog.First;item<=NeonWorkshopCatalog.Clutch;item++)
                    profile.SetPreviewLevel(item,PerformanceVariant(item,catalogStage==4 && item==NeonWorkshopCatalog.Clutch?5:catalogStage));
                profile.SetPreviewLevel(19,catalogStage);
                profile.SetPreviewLevel(NeonWorkshopCatalog.Nitro,1);
                profile.SetPreviewLevel(NeonWorkshopCatalog.Tires,PerformanceVariant(NeonWorkshopCatalog.Tires,catalogStage==4?5:catalogStage));
                profile.SetPreviewLevel(NeonWorkshopCatalog.Brakes,PerformanceVariant(NeonWorkshopCatalog.Brakes,catalogStage==0?0:catalogStage==4?2:1));
                if(Arg("-neon-review-full-chassis","false")=="true") {
                    profile.SetPreviewLevel(23,Mathf.Min(3,catalogStage));
                    foreach(int item in new[]{NeonWorkshopCatalog.Suspension,NeonWorkshopCatalog.Differential,NeonWorkshopCatalog.Sway})
                        profile.SetPreviewLevel(item,PerformanceVariant(item,catalogStage));
                }
                var desiredDrive=Enum.Parse<PrototypeCarController.DrivetrainMode>(Arg("-neon-review-drive",PrototypeCarController.StockDrivetrainForVehicle(id).ToString()),true);
                profile.SetPreviewLevel(NeonTuningProfile.DrivetrainCategory,(int)desiredDrive);
                profile.Commit();
            }
            else
#endif
            Require(car.RequestPowertrainSetup(new PowertrainSetup(id, powertrainLevel)), "Powertrain request rejected " + id);
            car.RequestDrivetrain(Enum.Parse<PrototypeCarController.DrivetrainMode>(Arg("-neon-review-drive",PrototypeCarController.StockDrivetrainForVehicle(id).ToString()),true));
            car.SetHandlingMode(mode); typeof(PrototypeCarController).GetField("manualTransmission", Hidden).SetValue(car, false);
            assists.SetAssists(Arg("-neon-review-esp","on")=="on", useTcs); car.absEnabled = true;
            if (route == "Suzuka") Require(NeonSuzukaRuntime.EnsureAvailable(), "Suzuka unavailable");
            float wait = Time.realtimeSinceStartup;
            while (!Support(path[0]) && Time.realtimeSinceStartup - wait < 60) yield return null;
            Require(Support(path[0]), "Actual road did not load at " + path[0]);
            // Wait for the existing streamer's spawn hold to release before measuring.
            var baked = FindAnyObjectByType<NeonBakedWorldStreamer>();
            wait = Time.realtimeSinceStartup;
            while (baked != null && baked.SafetyHeld && Time.realtimeSinceStartup - wait < 60) yield return null;
            // The brake/reverse key selects reverse at rest. Settle with the
            // engine off, then release it before the forward launch.
            body.constraints = RigidbodyConstraints.None; car.EngineRunning = false;
            SetKeys(NeonInputBindings.Key(NeonInputBindings.Action.Handbrake));
            yield return new WaitForSeconds(1.5f);
            Keys(0, 0, false); car.ClearDriverInput();
            typeof(PrototypeCarController).GetField("displayReverse", Hidden).SetValue(car, false);
            typeof(PrototypeCarController).GetField("displayGear", Hidden).SetValue(car, 1);
            yield return null;
            Require(Contacts() >= 3 && car.SpeedKmh < .5f && !body.isKinematic && !car.PowertrainChangePending, "Vehicle did not settle " + id);
            car.EngineRunning = true;
            if (launchOnly) yield return new WaitForSeconds(.8f);
            row = new Row { vehicle = id, mode = mode.ToString(), route = route, tcsEnabled = useTcs, powertrainLevel = measuredPowertrainLevel,
                drivetrain=car.CurrentDrivetrain.ToString(),actualPowerPS=car.RegularPeakPowerKw/.73549875f,
                tyreGrip=car.RegularTyreGripMultiplier,serviceBrakeTorque=car.brakeTorque,espEnabled=assists.EspEnabled,
                nitroDisabled=car.GetComponent<VehicleNitro>() is VehicleNitro bottle && !bottle.enabled && !bottle.IsBoosting };
            report.results.Add(row);
            row.launchStartRpm = car.EngineRpm;
            if (swerveOnly) row.swerve = new Swerve { targetKmh = targetKmh, keyGapS = keyGapS };
            segment = 0; lateralSum = airborne = sampleAt = lastTurn = 0; pulseStart = -1; brakeHeld = false;
            startTime = Time.time; previousPosition = body.position; previousVelocity = body.linearVelocity;
            double frameTimeStart = Time.realtimeSinceStartupAsDouble;
            int frameStart = Time.frameCount;
            string suffix = swerveOnly ? "-" + speed : "";
            csv = new StreamWriter(Path.Combine(folder, route + "-" + id + "-" + mode + (useTcs ? "" : "-TCS-OFF") + suffix + ".csv"));
            csv.WriteLine("time,progress,speed,lateral,beta,roll,verticalG,contacts,tcs,esp,steering,requested,throttle,braking,x,y,z,rpm,gear,engineNm");
            Capture("Start"); active = true; Keys(1, 0, false);
            while (active && Time.time - startTime < float.Parse(Arg("-neon-review-seconds","110"),System.Globalization.CultureInfo.InvariantCulture))
            {
                if (DriveComplete(launchOnly)) break;
                if (targetKmh >= 200f && row.swerve.entryKmh <= 0f && row.progressM >= stations[stations.Count - 1] - 450f)
                { row.issue = "Reached end of acceleration corridor before target speed"; break; }
                if (row.maxLateralM > (track ? 6.5f : 5.5f) || row.maxRollDeg > 40 || row.maxAirborneS > .6f)
                { row.issue = "Left intended corridor, high roll or prolonged loss of all contacts"; break; }
                Drive(); yield return null;
            }
            if (row.issue == null && !DriveComplete(launchOnly)) row.issue = "Route timeout";
            if (rollOn && row.issue == null) yield return MeasureRollOn();
            if (brakeKmh > 0f && row.issue == null) yield return ReachBrakeSpeed(brakeKmh);
            Capture("Kurvenausgang");
            row.brakeStartKmh = car.SpeedKmh; float brakeAt = Time.time; Vector3 brakePosition = body.position;
            brakeSampleAt = brakeAt;
            // Continue line-following steering while applying the ordinary brake key.
            while (car.SpeedKmh > 2 && Time.time - brakeAt < 15 && row.issue == null)
            {
                Keys(0, SteeringKey(), true);
                row.brakeDistanceM += Vector3.Distance(body.position, brakePosition); brakePosition = body.position;
                if (car.SpeedKmh > 15) row.maxBrakeBetaDeg = Mathf.Max(row.maxBrakeBetaDeg, Mathf.Abs(Beta())); yield return null;
            }
            brakeSampleAt = -1f;
            if (row.brakeWheelSamples > 0)
            {
                row.meanBrakePressure /= row.brakeWheelSamples;
                row.meanBrakeSlipToPeak /= row.brakeWheelSamples;
                row.meanBrakeTorqueNm /= row.brakeWheelSamples;
                row.brakeFullPressureFraction /= row.brakeWheelSamples;
            }
            row.brakeDistanceM += Vector3.Distance(body.position, brakePosition);
            active = false; Keys(0, 0, true); row.brakeSeconds = Time.time - brakeAt; row.brakeEndKmh = car.SpeedKmh;
            row.measuredFramesPerSecond = (float)((Time.frameCount - frameStart) / Math.Max(.001, Time.realtimeSinceStartupAsDouble - frameTimeStart));
            row.brakingCompleted = row.brakeEndKmh < 3; row.completed = row.issue == null && row.brakingCompleted;
            if (!row.brakingCompleted && row.issue == null) row.issue = "Brake stop incomplete";
            row.meanLateralM = lateralSum / Mathf.Max(1, row.samples); Capture("Halt"); csv.Dispose(); csv = null;
            if (row.brakingCompleted)
            {
                // Ordinary player behaviour: keep the brake key held after
                // stopping. Observe automatic D/R selection separately.
                Vector3 stopped = body.position; Keys(0, 0, true);
                yield return new WaitForSeconds(1.5f);
                row.heldBrakeEndKmh = car.SpeedKmh; row.heldBrakeGear = car.GearLabel;
                row.heldBrakeTravelM = Vector3.Distance(stopped, body.position);
                Keys(0, 0, false); yield return new WaitForSeconds(.12f);
                Keys(0, 0, true); yield return new WaitForSeconds(1f);
                row.reverseAfterReleaseWorks = car.GearLabel == "R" &&
                    Vector3.Dot(body.linearVelocity, car.transform.forward) < -.5f;
                if (checkDirection && (mode == PrototypeCarController.HandlingMode.Arcade ||
                    mode == PrototypeCarController.HandlingMode.Simulation))
                {
                    Require(row.heldBrakeGear != "R" && row.heldBrakeEndKmh < .5f && row.heldBrakeTravelM < .2f,
                        id + " " + mode + " rolled away with the brake held");
                    Require(row.reverseAfterReleaseWorks, id + " reverse unavailable after releasing brake");
                }
            }
            Require(useTcs || row.tcsSamples == 0, "TCS intervened while disabled");
            Debug.Log("HANDLING ROAD RESULT " + JsonUtility.ToJson(row)); Save(); yield return null;
        }
        report.directionGateChecked = checkDirection;
    }
    IEnumerator ReachBrakeSpeed(float target)
    {
        float started = Time.time;
        float limit = car.EffectiveElectronicSpeedLimitKmh;
        // A factory limiter may cut just short of the requested entry speed.
        float threshold = target >= 200f && Mathf.Abs(limit - target) < 1f ? target - .75f : target;
        float timeout = target >= 200f ? 85f : 35f;
        while (car.SpeedKmh < threshold && Time.time - started < timeout &&
            row.progressM < stations[stations.Count - 1] - (target >= 200f ? 400f : 250f) && row.maxLateralM < 5.5f)
        {
            Keys(1, SteeringKey(), false);
            yield return null;
        }
        if (car.SpeedKmh < threshold) row.issue = "Brake entry speed not reached";
    }

    IEnumerator MeasureRollOn()
    {
        Keys(0, SteeringKey(), false);
        yield return new WaitForSeconds(.45f);
        row.rollOnStartKmh = car.SpeedKmh;
        row.rollOnStartRpm = car.EngineRpm;
        row.rollOnStartGear = car.GearLabel;
        rollOnAt = Time.time;
        while (Time.time - rollOnAt < 1.1f)
        {
            Keys(1, SteeringKey(), false);
            yield return null;
        }
        row.rollOnEndKmh = car.SpeedKmh;
        row.rollOnEndRpm = car.EngineRpm;
        row.rollOnEndGear = car.GearLabel;
        rollOnAt = -1f;
    }

    bool DriveComplete(bool launchOnly)
    {
        if (row.swerve != null) return row.swerve.Complete(Time.time);
        if (launchOnly) return row.secondsTo50Kmh > 0f;
        return row.progressM >= stations[stations.Count - 1] - 100;
    }
    static void CheckDirectionGate()
    {
        var gate = new NeonAutomaticDirectionGate(); bool hold;
        Require(gate.Filter(-1, true, true, false, 60, out hold) == 0 && hold, "D braking intent");
        Require(gate.Filter(-1, true, true, false, 0, out hold) == 0 && hold, "D stop latch");
        Require(gate.Filter(0, true, true, false, 0, out hold) == 0 && !hold, "Pedal release");
        Require(gate.Filter(-1, true, true, false, 0, out hold) == -1 && !hold, "Fresh R selection");
        Require(gate.Filter(1, true, true, true, 20, out hold) == 0 && hold, "R braking intent");
        Require(gate.Filter(1, true, true, true, 0, out hold) == 0 && hold, "R stop latch");
        Require(gate.Filter(-1, true, true, true, 0, out hold) == -1 && !hold, "Resume selected direction");
        Require(gate.Filter(1, true, true, true, 0, out hold) == 1 && !hold, "Fresh D selection");
        Require(gate.Filter(-1, true, true, false, 1.2f, out hold) == 0 && hold, "Brake at crawling speed");
        Require(gate.Filter(0, true, true, false, 0, out hold) == 0 && !hold, "Release crawl brake");
        Require(gate.Filter(-1, true, true, false, 40, out hold) == 0 && hold, "Prepare mode change");
        Require(gate.Filter(-1, true, false, false, 0, out hold) == -1 && !hold, "Sport remains immediate");
        Require(gate.Filter(-1, true, true, false, 40, out hold) == 0 && hold, "Prepare manual change");
        Require(gate.Filter(-1, false, true, false, 0, out hold) == -1 && !hold, "Manual remains unchanged");
        Debug.Log("HANDLING DIRECTION GATE: 14 transition assertions passed");
    }
    void BuildRoute(bool highSpeed)
    {
        path.Clear(); stations.Clear();
        // The review brakes 100m before the end of its corridor. Add run-out
        // beyond the start line so full-lap reviews actually cross that line.
        if (reviewRoute == "Suzuka") for (float s = 75; s <= (Arg("-neon-review-full-lap","false")=="true" ? NeonSuzukaCircuit.Length+275f : 1475f); s += 5) path.Add(NeonSuzukaCircuit.Point(s));
        else if (reviewRoute == "Ring") {
            Require(NeonRingRuntime.EnsureAvailable(),"Ring unavailable");
            for(float s=75;s<=NeonRingCircuit.Length+275;s+=5)path.Add(NeonRingCircuit.Point(s));
        }
        else if (reviewRoute == "Ridge") {
            var session=car.GetComponent<NeonRidgeSession>();
            Require(session!=null && (bool)typeof(NeonRidgeSession).GetMethod("EnsureTrack",Hidden).Invoke(session,null),"Ridge unavailable");
            var circuit=FindAnyObjectByType<NeonRidgeCircuit>(); Require(circuit!=null,"Ridge circuit missing");
            for(int i=0;i<=NeonRidgeCircuit.Samples+40;i++)path.Add(circuit.Point(i));
        }
        else if (reviewRoute == "Landstrasse") {
            var road=NeonPhase5A2RegionalRoads.Roads[0];
            for(float t=.1f;t<=.9f;t+=.005f)path.Add(road.Point(t));
        }
        else if (reviewRoute == "Innenstadt") {
            for(float z=200;z<=1100;z+=5)path.Add(new Vector3(3.5f,NeonOpenWorldRoads.RoadHeight,z));
        }
        else for (float x = -3900; x <= (highSpeed ? 2900 : -3000); x += 5)
            path.Add(NeonPhase5A3Highway.LanePoint(x, -1, highSpeed ? 0 : 1));
        stations.Add(0); for (int i = 1; i < path.Count; i++) stations.Add(stations[i-1] + Vector3.Distance(path[i-1], path[i]));
    }
    Vector3 At(float station)
    {
        int i = Mathf.Clamp(segment, 0, path.Count - 2);
        while (i > 0 && stations[i] > station) i--;
        while (i < path.Count - 2 && stations[i+1] < station) i++;
        return Vector3.Lerp(path[i], path[i+1], Mathf.InverseLerp(stations[i], stations[i+1], station));
    }
    float DesiredAngle()
    {
        float look = Mathf.Clamp(7 + car.SpeedKmh / 3.6f * .50f, 9, 29);
        Vector3 target = car.transform.InverseTransformPoint(At(row.progressM + look));
        return Mathf.Atan(car.Wheelbase * 2 * target.x / Mathf.Max(1, target.x * target.x + target.z * target.z)) * Mathf.Rad2Deg;
    }
    float SteeringKey()
    {
        float wanted = DesiredAngle();
        // Closed-loop key taps operate the same rate-limited rack as a player.
        // This driver can add oscillation; report it separately from car physics.
        // Release an overshooting tap; do not manufacture opposite lock just
        // to trim a fraction of a degree in a same-direction corner.
        if (wanted > .18f && car.SteeringAngle < wanted - .18f) return 1;
        if (wanted < -.18f && car.SteeringAngle > wanted + .18f) return -1;
        return 0;
    }
    void Drive()
    {
        if (row.swerve != null)
        {
            bool inProbe = row.swerve.Input(Time.time, car.SpeedKmh, out float command);
            Keys(inProbe ? 0f : 1f, inProbe ? command : SteeringKey(), false);
            return;
        }
        float target = track ? 140f / 3.6f : 110f / 3.6f;
        if (track)
            for (float ahead = 0; ahead < 150; ahead += 10)
            {
                float s = row.progressM + ahead;
                Vector3 before=At(s)-At(s-10),after=At(s+10)-At(s);
                float curve = Vector3.Angle(before,after) * Mathf.Deg2Rad / 10;
                float corner = Mathf.Sqrt(4.5f / Mathf.Max(.0001f, curve));
                target = Mathf.Min(target, Mathf.Sqrt(corner * corner + 2 * 4f * Mathf.Max(0, ahead - 10)));
            }
        float turn = SteeringKey();
        if (!track && pulseStart < 0 && car.SpeedKmh > 95) pulseStart = Time.time;
        if (!track && pulseStart >= 0 && Time.time - pulseStart < .60f)
        {
            float t = Time.time - pulseStart; turn = t < .12f ? 1 : t < .24f ? -1 : 0;
            row.peakProbeYawDegS = Mathf.Max(row.peakProbeYawDegS, Mathf.Abs(body.angularVelocity.y) * Mathf.Rad2Deg);
            row.peakProbeRollDeg = Mathf.Max(row.peakProbeRollDeg, Mathf.Abs(Roll()));
            row.peakProbeSteerDeg = Mathf.Max(row.peakProbeSteerDeg, Mathf.Abs(car.SteeringAngle));
            if (row.firstTwoDegreeSteerSeconds < 0 && car.SteeringAngle > 2) row.firstTwoDegreeSteerSeconds = t;
        }
        float error = target * 3.6f - car.SpeedKmh;
        if (error < -3) brakeHeld = true; else if (error > -.5f) brakeHeld = false;
        Keys(error > 1 && !brakeHeld ? 1 : 0, turn, brakeHeld);
    }
    void Keys(float gas, float turn, bool brake)
    {
        var keys = new List<KeyCode>();
        if (gas > 0) keys.Add(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
        if (brake) keys.Add(NeonInputBindings.Key(NeonInputBindings.Action.DriveReverse));
        if (turn < 0) keys.Add(NeonInputBindings.Key(NeonInputBindings.Action.SteerLeft));
        if (turn > 0) keys.Add(NeonInputBindings.Key(NeonInputBindings.Action.SteerRight));
        if (active && turn * lastTurn < 0) row.steeringReversals++; if (turn != 0) lastTurn = turn;
        SetKeys(keys.ToArray());
    }
    void FixedUpdate()
    {
        if (!active || row == null) return;
        float best = float.PositiveInfinity, station = row.progressM;
        for (int i = Mathf.Max(0, segment-3); i < Mathf.Min(path.Count-1, segment+25); i++)
        {
            Vector3 d = path[i+1] - path[i]; d.y = 0; Vector3 delta = body.position - path[i]; delta.y = 0;
            float t = Mathf.Clamp01(Vector3.Dot(delta, d) / d.sqrMagnitude); float distance = (delta - d*t).sqrMagnitude;
            if (distance < best) { best = distance; segment = i; station = Mathf.Lerp(stations[i], stations[i+1], t); }
        }
        row.progressM = station; float lateral = Mathf.Sqrt(best), beta = Mathf.Abs(Beta()), roll = Mathf.Abs(Roll());
        float verticalG = Mathf.Abs(body.linearVelocity.y - previousVelocity.y) / Time.fixedDeltaTime / 9.81f;
        if (row.secondsTo50Kmh < 0f)
        {
            float speed = car.SpeedKmh;
            float elapsed = Time.time - startTime;
            if (speed < .25f) row.launchPeakStoppedRpm = Mathf.Max(row.launchPeakStoppedRpm, car.EngineRpm);
            else if (row.secondsToFirstMotion < 0f) row.secondsToFirstMotion = elapsed;
            if (speed >= 5f && row.launchRpmAt5Kmh <= 0f) row.launchRpmAt5Kmh = car.EngineRpm;
            if (speed < 5f) row.launchRpmBelow5Kmh = Mathf.Max(row.launchRpmBelow5Kmh, car.EngineRpm);
            if (speed < 10f) row.launchRpmBelow10Kmh = Mathf.Max(row.launchRpmBelow10Kmh, car.EngineRpm);
            if (speed >= 2f && row.secondsTo2Kmh < 0f)
            {
                row.secondsTo2Kmh = elapsed;
                row.launchRpmAt2Kmh = car.EngineRpm;
            }
            if (speed >= 10f && row.secondsTo10Kmh < 0f) row.secondsTo10Kmh = elapsed;
            if (speed >= 30f && row.secondsTo30Kmh < 0f) row.secondsTo30Kmh = elapsed;
            if (speed >= 50f) row.secondsTo50Kmh = elapsed;
            row.launchSamples++;
            if (assists.TcsIntervention > .5f) row.launchStrongCutSamples++;
            row.launchSpeedLossKmh += Mathf.Max(0f, Vector3.ProjectOnPlane(previousVelocity, Vector3.up).magnitude * 3.6f - speed);
            float driveTorque = 0f;
            foreach (var wheel in car.wheels)
            {
                if (!wheel.driven || !wheel.collider.GetGroundHit(out WheelHit hit)) continue;
                driveTorque += wheel.collider.motorTorque;
                row.launchMaxSlip = Mathf.Max(row.launchMaxSlip, Mathf.Abs(hit.forwardSlip));
                if (speed < 10f)
                    row.launchDrivenWheelRpmBelow10Kmh = Mathf.Max(row.launchDrivenWheelRpmBelow10Kmh, Mathf.Abs(wheel.collider.rpm));
            }
            if (driveTorque > 10f && row.secondsToDriveTorque < 0f) row.secondsToDriveTorque = elapsed;
        }
        if (rollOnAt >= 0f && row.secondsToRollOnTorque < 0f)
        {
            float torque = 0f;
            foreach (var wheel in car.wheels)
                if (wheel.driven && wheel.collider.GetGroundHit(out _)) torque += wheel.collider.motorTorque;
            if (torque > 10f) row.secondsToRollOnTorque = Time.time - rollOnAt;
        }
        int contacts = Contacts();
        if (brakeSampleAt >= 0f && car.BrakeInput && car.SpeedKmh > 8f)
        {
            row.minBrakeContacts = Mathf.Min(row.minBrakeContacts, contacts);
            row.maxBrakeRollDeg = Mathf.Max(row.maxBrakeRollDeg, roll);
            row.maxBrakeLateralM = Mathf.Max(row.maxBrakeLateralM, lateral);
            foreach (var wheel in car.wheels)
            {
                if (wheel.BrakeBeforeAbsNm <= 1f || !wheel.collider.GetGroundHit(out WheelHit hit)) continue;
                row.brakeWheelSamples++;
                float pressure = wheel.collider.brakeTorque / wheel.BrakeBeforeAbsNm;
                row.meanBrakePressure += pressure;
                if (pressure >= .99f) row.brakeFullPressureFraction++;
                row.meanBrakeSlipToPeak += Mathf.Abs(hit.forwardSlip) / Mathf.Max(.05f, wheel.collider.forwardFriction.extremumSlip);
                row.meanBrakeTorqueNm += wheel.collider.brakeTorque;
            }
        }
        row.distanceM += Vector3.Distance(body.position, previousPosition); previousPosition = body.position; previousVelocity = body.linearVelocity;
        row.seconds = Time.time-startTime; row.samples++; lateralSum += lateral;
        row.maxLateralM = Mathf.Max(row.maxLateralM, lateral);
        if (car.SpeedKmh > 15) row.maxBetaDeg = Mathf.Max(row.maxBetaDeg, beta);
        row.maxRollDeg = Mathf.Max(row.maxRollDeg, roll); row.maxVerticalG = Mathf.Max(row.maxVerticalG, verticalG);
        row.maxSpeedKmh = Mathf.Max(row.maxSpeedKmh, car.SpeedKmh);
        row.swerve?.Sample(Time.fixedTime, car.SteeringAngle, Vector3.Dot(body.angularVelocity, Vector3.up) * Mathf.Rad2Deg, roll, beta, contacts, car.SpeedKmh, lateral);
        if (contacts >= 3) row.threeContactSamples++; if (assists.TcsActive) row.tcsSamples++; if (assists.EspActive) row.espSamples++;
        airborne = contacts == 0 ? airborne + Time.fixedDeltaTime : 0; row.maxAirborneS = Mathf.Max(row.maxAirborneS, airborne);
        if (Time.time >= sampleAt)
        {
            sampleAt = Time.time + .1f;
            csv?.WriteLine(FormattableString.Invariant($"{row.seconds:F3},{station:F2},{car.SpeedKmh:F2},{lateral:F3},{beta:F3},{roll:F3},{verticalG:F3},{contacts},{assists.TcsIntervention:F3},{assists.EspIntervention:F3},{car.SteeringAngle:F3},{car.RequestedSteeringAngle:F3},{car.ThrottleInput:F2},{car.BrakeInput},{body.position.x:F2},{body.position.y:F2},{body.position.z:F2},{car.EngineRpm:F1},{car.GearLabel},{car.CurrentEngineTorqueNm:F1}"));
        }
    }
    float Beta() { var v = car.transform.InverseTransformDirection(body.linearVelocity); return Mathf.Atan2(v.x, Mathf.Max(.1f, Mathf.Abs(v.z))) * Mathf.Rad2Deg; }
    float Roll()
    {
        Vector3 normal = Vector3.zero; foreach (var wheel in car.wheels) if (wheel.collider.GetGroundHit(out var hit)) normal += hit.normal;
        normal = normal.sqrMagnitude > .01f ? normal.normalized : Vector3.up;
        return Mathf.Atan2(Vector3.Dot(car.transform.right, normal), Vector3.Dot(car.transform.up, normal)) * Mathf.Rad2Deg;
    }
    int Contacts() { int n=0; foreach (var wheel in car.wheels) if (wheel.collider.GetGroundHit(out _)) n++; return n; }
    bool Support(Vector3 point)
    {
        foreach (var hit in Physics.RaycastAll(point + Vector3.up * 2, Vector3.down, 4, ~0, QueryTriggerInteraction.Ignore))
            if (hit.rigidbody == null && hit.normal.y > .8f && Mathf.Abs(hit.point.y-point.y) < .4f) return true;
        return false;
    }
    void Capture(string name)
    {
        if (!visual || row == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var camera = reviewCamera != null ? reviewCamera : Camera.main; if (camera == null) return;
        var rt = new RenderTexture(960, 540, 24); var previous = RenderTexture.active; var pixels = new Texture2D(960,540,TextureFormat.RGB24,false);
        try
        {
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt });
            RenderTexture.active = rt; pixels.ReadPixels(new Rect(0,0,960,540),0,0); pixels.Apply();
            File.WriteAllBytes(Path.Combine(folder,row.route+"-"+row.vehicle+"-"+row.mode+"-"+name+".png"), pixels.EncodeToPNG());
        }
        finally { RenderTexture.active = previous; rt.Release(); Destroy(rt); Destroy(pixels); }
    }
    void Update() { if (!done && deadline > 0 && Time.realtimeSinceStartupAsDouble > deadline) Finish(false,"Review watchdog"); }
    void Save() { File.WriteAllText(Path.Combine(folder,"review.json"),JsonUtility.ToJson(report,true)); }
    void Finish(bool ok, string reason)
    {
        if(done)return;done=true;active=false;csv?.Dispose();csv=null;Time.captureDeltaTime=0;Save();
        Debug.Log("HANDLING ROAD REVIEW "+(ok?"FINISHED ":"FAILED ")+reason);
#if UNITY_EDITOR
        NeonInputBindings.EndValidationInput();
        EditorApplication.Exit(ok ? 0 : 1);
#else
        windowsInputActive = false;
        Application.Quit(ok ? 0 : 1);
#endif
    }
    static void Require(bool condition,string message) { if(!condition)throw new InvalidOperationException(message); }
}

// Attached to the actual body only during the isolated review.
public sealed class NeonHandlingRoadCollisionObserver : MonoBehaviour
{
    public Action<Collision> Contact;
    void OnCollisionEnter(Collision collision) { Contact?.Invoke(collision); }
}
#endif
