#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Uses the real scene, drivetrain and WheelColliders. Each run starts from the
// same stationary pose; there is no velocity or position injection while driving.
[InitializeOnLoad]
public static class NeonNitroAccelerationValidation
{
    private const string Running = "NeonNitroAccelerationValidation.Running";
    private const string GarageTest = "NeonNitroAccelerationValidation.GarageTest";
    private const string DynamicsTest = "NeonNitroAccelerationValidation.DynamicsTest";
    private const string MatrixTest = "NeonNitroAccelerationValidation.MatrixTest";
    private const string ManeuverTest = "NeonNitroAccelerationValidation.ManeuverTest";
    private const string Drift22Test = "NeonNitroAccelerationValidation.Drift22Test";
    private const string PowerTest = "NeonNitroAccelerationValidation.PowerTest";
    private const string StandardNitroTest = "NeonNitroAccelerationValidation.StandardNitroTest";
    private const string InteractiveTest = "NeonNitroAccelerationValidation.InteractiveTest";
    static NeonNitroAccelerationValidation() { EditorApplication.playModeStateChanged += OnPlayMode; }
    public static void Run() { SessionState.SetBool(StandardNitroTest, false); Begin(false, false, false); }
    public static void RunStandardNitro() { SessionState.SetBool(StandardNitroTest, true); Begin(false, false, false); }
    public static void RunPowertrainComparison() { BeginPowertrain("", "Sport"); }
    public static void RunPowertrainG82() { BeginPowertrain("bmw_m4_g82", "Sport"); }
    public static void RunPowertrainArcade() { BeginPowertrain("bmw_m4_f82", "Arcade"); }
    public static void RunPowertrainSimulation() { BeginPowertrain("bmw_m4_f82", "Simulation"); }
    private static void BeginPowertrain(string vehicle, string mode) { SessionState.SetString("NeonPowertrain.Vehicle", vehicle); SessionState.SetString("NeonPowertrain.Mode", mode); SessionState.SetBool("NeonPowertrain.Comparison", true); SessionState.SetBool(MatrixTest, true); Begin(false, false, false); }
    public static void RunPhysics22Road() { SessionState.SetBool("NeonPhysics22.RoadOnly", true); SessionState.SetBool(ManeuverTest, true); Begin(false, false, false); }
    public static void RunPhysics22Drift() { SessionState.SetBool("NeonDrift22.SportOnly", false); SessionState.SetBool(Drift22Test, true); Begin(false, false, false); }
    public static void RunPhysics22Sport() { SessionState.SetBool("NeonDrift22.SportOnly", true); SessionState.SetBool(Drift22Test, true); Begin(false, false, false); }
    public static void RunPhysics21Maneuvers() { SessionState.SetBool("NeonPhysics21.Gentle", false); SessionState.SetBool(ManeuverTest, true); Begin(false, false, false); }
    public static void RunPhysics21DriftGentle() { SessionState.SetBool("NeonPhysics21.Gentle", true); SessionState.SetBool(ManeuverTest, true); Begin(false, false, false); }
    public static void RunPhysics21() { SessionState.SetBool("NeonPhysics21.BrakeQuick", false); SessionState.SetBool("NeonPhysics21.Brake150", false); SessionState.SetBool(MatrixTest, true); Begin(false, false, false); }
    public static void RunPhysics21Brake150() { SessionState.SetBool("NeonPhysics21.Brake150", true); SessionState.SetBool(MatrixTest, true); Begin(false, false, false); }
    public static void RunPhysics21BrakeQuick() { SessionState.SetBool("NeonPhysics21.BrakeQuick", true); SessionState.SetBool(MatrixTest, true); Begin(false, false, false); }
    public static void RunDynamics() { SessionState.SetBool("NeonVehicleDynamics.FastOnly", false); SessionState.SetBool(DynamicsTest, true); Begin(false, false, false); }
    public static void RunDynamicsLane() { SessionState.SetBool("NeonVehicleDynamics.LaneOnly", true); SessionState.SetBool(DynamicsTest, true); Begin(false, false, false); }
    public static void RunDynamicsFast() { SessionState.SetBool("NeonVehicleDynamics.FastOnly", true); SessionState.SetBool(DynamicsTest, true); Begin(false, false, false); }
    public static void RunGarage() { SessionState.SetBool(StandardNitroTest, false); Begin(true, false, false); }
    public static void RunPowerTuning() { SessionState.SetBool(StandardNitroTest, false); Begin(false, true, false); }
    [MenuItem("Neon District/Test/Isolierter Spielstart")]
    public static void RunInteractive() { SessionState.SetBool(StandardNitroTest, false); Begin(false, false, true); }
    private static void Begin(bool garageTest, bool powerTest, bool interactive)
    {
        if (interactive)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            { Debug.LogError("ISOLATED PLAY NOT STARTED: leave Play mode first"); return; }
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                { Debug.LogError("ISOLATED PLAY NOT STARTED: an open scene has unsaved changes"); return; }
        }
        // Refuse to run beside another pending validation: its Editor callbacks
        // can write real PlayerPrefs independently of the runtime components.
        foreach (Type type in typeof(NeonNitroAccelerationValidation).Assembly.GetTypes())
        {
            if (type == typeof(NeonNitroAccelerationValidation) || !Attribute.IsDefined(type, typeof(InitializeOnLoadAttribute))) continue;
            foreach (string name in new[] { "Flag", "Running", "RunningKey" })
            {
                FieldInfo field = type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (field == null || !field.IsLiteral || field.FieldType != typeof(string)) continue;
                string key = (string)field.GetRawConstantValue();
                if (!SessionState.GetBool(key, false)) continue;
                Debug.LogError("NITRO ACCELERATION NOT RUN: another Editor validation is pending: " + type.Name);
                if (!interactive) EditorApplication.Exit(1);
                return;
            }
        }
        // Fail closed if a new project runtime script starts using PlayerPrefs
        // without the Editor-only alias. The wrapper itself is the sole exception.
        foreach (string path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
            string source = File.ReadAllText(path);
            if (!Regex.IsMatch(source, @"\bPlayerPrefs\s*\.")) continue;
            if (source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") && !source.Contains("UnityEngine.PlayerPrefs")) continue;
            Debug.LogError("NITRO ACCELERATION NOT RUN: unisolated runtime PlayerPrefs use in " + path);
            if (!interactive) EditorApplication.Exit(1);
            return;
        }
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(GarageTest, garageTest);
            SessionState.SetBool(PowerTest, powerTest);
            SessionState.SetBool(InteractiveTest, interactive);
            SessionState.SetBool(Running, true);
            EditorApplication.isPlaying = true;
        }
        catch
        {
            SessionState.SetBool(Running, false);
            SessionState.SetBool(GarageTest, false);
            SessionState.SetBool(DynamicsTest, false);
            SessionState.SetBool(MatrixTest, false);
            SessionState.SetBool(ManeuverTest, false);
            SessionState.SetBool(Drift22Test, false);
            SessionState.SetBool(PowerTest, false);
            SessionState.SetBool(StandardNitroTest, false);
            SessionState.SetBool(InteractiveTest, false);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
            throw;
        }
    }
    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
        {
            SessionState.SetBool(Running, false);
            SessionState.SetBool(GarageTest, false);
            SessionState.SetBool(DynamicsTest, false);
            SessionState.SetBool(MatrixTest, false);
            SessionState.SetBool(ManeuverTest, false);
            SessionState.SetBool(Drift22Test, false);
            SessionState.SetBool(PowerTest, false);
            SessionState.SetBool(StandardNitroTest, false);
            SessionState.SetBool(InteractiveTest, false);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
            return;
        }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
        SessionState.SetBool(Running, false);
        bool garageTest = SessionState.GetBool(GarageTest, false);
        bool dynamicsTest = SessionState.GetBool(DynamicsTest, false);
        bool matrixTest = SessionState.GetBool(MatrixTest, false);
        bool maneuverTest = SessionState.GetBool(ManeuverTest, false);
        bool drift22Test = SessionState.GetBool(Drift22Test, false);
        bool powerTest = SessionState.GetBool(PowerTest, false);
        bool standardNitroTest = SessionState.GetBool(StandardNitroTest, false);
        bool interactive = SessionState.GetBool(InteractiveTest, false);
        SessionState.SetBool(GarageTest, false);
        SessionState.SetBool(DynamicsTest, false);
        SessionState.SetBool(MatrixTest, false);
        SessionState.SetBool(ManeuverTest, false);
        SessionState.SetBool(Drift22Test, false);
        SessionState.SetBool(PowerTest, false);
        SessionState.SetBool(StandardNitroTest, false);
        SessionState.SetBool(InteractiveTest, false);
        if (interactive)
        {
            Debug.Log("ISOLATED PLAY: manual keyboard and visual inspection; temporary progress is discarded on leaving Play mode");
            return;
        }
        var runner = new GameObject(garageTest ? "Garage lock test (temporary)" : powerTest ? "Power tuning test (temporary)" : "Nitro acceleration test (temporary)");
        if (drift22Test) runner.AddComponent<NeonDrift22ValidationRunner>();
        else if (maneuverTest) runner.AddComponent<NeonVehicleManeuver21Runner>();
        else if (matrixTest) runner.AddComponent<NeonVehiclePhysics21Runner>();
        else if (dynamicsTest) runner.AddComponent<NeonVehicleDynamicsValidationRunner>();
        else if (garageTest) runner.AddComponent<NeonGarageLockValidationRunner>();
        else
        {
            var test = runner.AddComponent<NeonNitroAccelerationRunner>();
            test.powerTest = powerTest;
            test.standardNitroTest = standardNitroTest;
        }
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonNitroAccelerationRunner : MonoBehaviour
{
    public bool powerTest;
    public bool standardNitroTest;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private PrototypeCarController car;
    private VehicleNitro nitro;
    private NeonDrivingSound drivingSound;
    private NeonTuningProfile profile;
    private Rigidbody body;
    private FieldInfo throttle, steering, brake, handbrake;
    private FieldInfo driveInput, displayGear, manualTransmission, displayReverse;
    private FieldInfo nitroVehicleId, vehicleNitroLevel, charge, mustRelease;
    private FieldInfo tractionFactors;
    private MethodInfo updateBoost;
    private readonly float[,] times = new float[2, 4];
    private readonly float[] startTimes = new float[2];
    private readonly float[] targets = { 60f, 100f, 120f, 160f };
    private int run, nextTarget;
    private float releaseAt, startAt, previousSpeed, previousTime;
    private bool driving, done;
    private float peakNitroAudio;
    private double wallStart;
    private readonly int[] diagSteps = new int[2], limiterSteps = new int[2], tcsSteps = new int[2], shifts = new int[2];
    private readonly float[] maxSlip = new float[2], maxRpm = new float[2], torqueSum = new float[2], contactSum = new float[2], netForceSum = new float[2];
    private string previousGear;
    private Vector3 baselinePosition, baselineVelocity, baselineAngularVelocity;
    private Quaternion baselineRotation;
    private float baselineRpm;
    private float[] baselineWheelRpm, baselineWheelSteer;
    private bool baselineEspEnabled, baselineTcsEnabled;

    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        nitro = car != null ? car.GetComponent<VehicleNitro>() : null;
        drivingSound = car != null ? car.GetComponent<NeonDrivingSound>() : null;
        profile = car != null ? car.GetComponent<NeonTuningProfile>() : null;
        var tuning = car != null ? car.GetComponent<VehicleTuning>() : null;
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var type = typeof(PrototypeCarController);
        throttle = type.GetField("throttle", Private); steering = type.GetField("steering", Private);
        brake = type.GetField("braking", Private); handbrake = type.GetField("handbraking", Private);
        driveInput = type.GetField("driveInput", Private); displayGear = type.GetField("displayGear", Private);
        manualTransmission = type.GetField("manualTransmission", Private); displayReverse = type.GetField("displayReverse", Private);
        nitroVehicleId = typeof(VehicleTuning).GetField("nitroVehicleId", Private);
        vehicleNitroLevel = typeof(VehicleTuning).GetField("vehicleNitroLevel", Private);
        charge = typeof(VehicleNitro).GetField("charge", Private); mustRelease = typeof(VehicleNitro).GetField("mustRelease", Private);
        tractionFactors = typeof(VehicleAssistSystem).GetField("tractionFactors", Private);
        updateBoost = typeof(VehicleNitro).GetMethod("UpdateBoost", Private);
        if (car == null || body == null || nitro == null || tuning == null || drivingSound == null || (powerTest && profile == null) || throttle == null || steering == null || brake == null || handbrake == null ||
            driveInput == null || displayGear == null || manualTransmission == null || displayReverse == null ||
            nitroVehicleId == null || vehicleNitroLevel == null || charge == null || mustRelease == null || tractionFactors == null || updateBoost == null || car.wheels == null || car.wheels.Length == 0)
        { Finish(false, "Missing actual vehicle, tuning or controller fields"); return; }
        // Set only the runtime cache; never alter the player's saved upgrades.
        nitroVehicleId.SetValue(tuning, selection != null ? selection.ActiveVehicleId : "bmw");
        vehicleNitroLevel.SetValue(tuning, standardNitroTest ? 0 : 1);
        nitro.enabled = false;
        nitro.levelOneDuration = 120f;
        nitro.standardDuration = 120f;
        car.EngineRunning = true;
        Time.timeScale = 3f;
        wallStart = Time.realtimeSinceStartupAsDouble;
        BeginRun();
    }
    private void BeginRun()
    {
        driving = false;
        nextTarget = 0;
        if (powerTest)
        {
            int level = run == 0 ? 0 : 3;
            profile.BeginPreview();
            profile.SetPreviewLevel(16, level);
            profile.Commit(); // The isolated runtime store, never the player's save.
            string key = "NeonDistrict.Workshop.Profile.v1." + profile.VehicleId + ".16";
            if (profile.GetLevel(16) != level || NeonEditorTestPlayerPrefs.GetInt(key, -1) != level ||
                Mathf.Abs(profile.PowerMultiplier - (1f + .12f * level)) > .001f)
            { Finish(false, "Motor profile was not confirmed as expected in the isolated store"); return; }
        }
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, .8f, 200f);
        body.rotation = Quaternion.identity;
        Physics.SyncTransforms();
        driveInput.SetValue(car, 0f);
        displayGear.SetValue(car, 1);
        manualTransmission.SetValue(car, false);
        displayReverse.SetValue(car, false);
        charge.SetValue(nitro, 1f);
        mustRelease.SetValue(nitro, false);
        releaseAt = Time.time + 3f;
        SetInput(0f, 0f, true);
        Debug.Log((powerTest ? "POWER TEST" : "NITRO TEST") + ": run=" + run +
            " starting from stationary world pose, motor level=" + (powerTest ? (run == 0 ? 0 : 3) : -1) +
            ", boost=" + (!powerTest && run == 1));
    }
    private void LateUpdate()
    {
        if (done || body == null) return;
        if (!powerTest && driving && run == 0 && drivingSound.NitroTarget > .001f)
        { Finish(false, "Nitro audio active without boost"); return; }
        if (!powerTest && driving && run == 1) peakNitroAudio = Mathf.Max(peakNitroAudio, drivingSound.NitroTarget);
        if (!driving)
        {
            SetInput(0f, 0f, true);
            if (Time.time >= releaseAt)
            {
                if (!CheckStartState()) return;
                driving = true; startAt = Time.time; startTimes[run] = startAt;
                previousGear = car.GearLabel;
                previousSpeed = car.SpeedKmh; previousTime = Time.time;
            }
        }
        else
        {
            float heading = Mathf.DeltaAngle(0f, body.rotation.eulerAngles.y);
            float correction = Mathf.Clamp(-.035f * body.position.x - .012f * heading - .015f * body.linearVelocity.x, -.35f, .35f);
            SetInput(1f, correction, false);
            if (body.position.y < -5f || Mathf.Abs(body.position.x) > 12f) Finish(false, "Vehicle left the road: " + body.position);
            else if (Time.time - startAt > 120f) Finish(false, "Timed out at " + car.SpeedKmh.ToString("F1") + " km/h");
        }
        if (Time.realtimeSinceStartupAsDouble - wallStart > 240) Finish(false, "Wall-clock timeout");
    }
    private void FixedUpdate()
    {
        if (done || !driving) return;
        bool expectedBoost = !powerTest && run == 1;
        updateBoost.Invoke(nitro, new object[] { expectedBoost, Time.fixedDeltaTime });
        // The actual boost must be engaged for the boosted run and absent for
        // the reference run. A faster accidental run cannot pass as a nitro test.
        if (car.ThrottleInput > .05f && nitro.IsBoosting != expectedBoost)
        { Finish(false, "Nitro state does not match the active run"); return; }
        float speed = car.SpeedKmh, now = Time.fixedTime;
        if (nextTarget < 2)
        {
            var assist = car.GetComponent<VehicleAssistSystem>();
            diagSteps[run]++;
            if (car.IsRevLimiterActive) limiterSteps[run]++;
            if (assist != null && assist.TcsActive) tcsSteps[run]++;
            maxRpm[run] = Mathf.Max(maxRpm[run], car.EngineRpm);
            if (car.GearLabel != previousGear)
            {
                shifts[run]++; previousGear = car.GearLabel;
                Debug.Log($"PHYSICS21 SHIFT boost={expectedBoost} speed={speed:F1} gear={car.GearLabel} rpm={car.EngineRpm:F0} tcs={(assist != null ? assist.TcsIntervention : 0f):F2} limiter={car.IsRevLimiterActive}");
            }
            foreach (var w in car.wheels) if (w != null && w.driven && w.collider != null)
            {
                torqueSum[run] += Mathf.Abs(w.collider.motorTorque);
                if (w.collider.GetGroundHit(out WheelHit hit))
                { maxSlip[run] = Mathf.Max(maxSlip[run], Mathf.Abs(hit.forwardSlip)); contactSum[run] += hit.force; }
            }
            // Rigidbody mass times measured acceleration is net longitudinal force,
            // not a direct measurement of individual tyre contact forces.
            netForceSum[run] += body.mass * (speed - previousSpeed) / 3.6f / Mathf.Max(.001f, now - previousTime);
        }
        while (nextTarget < targets.Length && speed >= targets[nextTarget])
        {
            float fraction = Mathf.InverseLerp(previousSpeed, speed, targets[nextTarget]);
            times[run, nextTarget] = Mathf.Lerp(previousTime, now, fraction);
            nextTarget++;
        }
        previousSpeed = speed; previousTime = now;
        if (nextTarget != targets.Length) return;
        Debug.Log($"PHYSICS21 LAUNCH boost={expectedBoost} samples={diagSteps[run]} shifts={shifts[run]} limiterSteps={limiterSteps[run]} tcsSteps={tcsSteps[run]} maxSlip={maxSlip[run]:F3} maxRpm={maxRpm[run]:F0} meanDrivenTorque={torqueSum[run]/Mathf.Max(1,diagSteps[run]):F1}Nm meanDrivenNormalLoad={contactSum[run]/Mathf.Max(1,diagSteps[run]):F0}N meanNetForce={netForceSum[run]/Mathf.Max(1,diagSteps[run]):F0}N");
        if (run == 0) { run = 1; BeginRun(); return; }
        float normal60 = times[0, 2] - times[0, 0], boost60 = times[1, 2] - times[1, 0];
        float normal100 = times[0, 3] - times[0, 1], boost100 = times[1, 3] - times[1, 1];
        if (powerTest)
        {
            Finish(normal100 > 0f && boost100 <= normal100 * .97f,
                $"100-160 km/h: stock={normal100:F2}s confirmed motor level 3={boost100:F2}s; requires at least 3% improvement; no nitro, same vehicle and verified stationary starts, actual WheelCollider physics, injected controls; not a keyboard or visual test");
            return;
        }
        if (peakNitroAudio <= .005f)
        { Finish(false, "Nitro boost did not activate the generated sound target"); return; }
        // These checks exercise the same actual nitro component after the
        // timed run; they do not alter the measured intervals or saved data.
        float beforeRelease = nitro.Charge01;
        updateBoost.Invoke(nitro, new object[] { false, 1f });
        if (nitro.IsBoosting || nitro.TorqueMultiplier != 1f || nitro.Charge01 != beforeRelease)
        { Finish(false, "release did not stop boost or recharge started before the delay"); return; }
        updateBoost.Invoke(nitro, new object[] { false, nitro.rechargeDelay });
        if (nitro.Charge01 <= beforeRelease)
        { Finish(false, "nitro did not recharge after the delay"); return; }
        float beforeEngineOff = nitro.Charge01;
        car.EngineRunning = false;
        updateBoost.Invoke(nitro, new object[] { true, 1f });
        if (nitro.IsBoosting || nitro.TorqueMultiplier != 1f || nitro.Charge01 != beforeEngineOff)
        { Finish(false, "nitro activated or consumed charge with the engine off"); return; }
        car.EngineRunning = true;
        float normalLaunch = times[0, 1] - startTimes[0], boostLaunch = times[1, 1] - startTimes[1];
        Finish(normalLaunch > 0f && boostLaunch < normalLaunch && normal60 > 0f && normal100 > 0f && boost60 <= normal60 * .95f && boost100 <= normal100 * .95f,
            $"0-100 km/h: normal={times[0, 1] - startTimes[0]:F2}s nitro={times[1, 1] - startTimes[1]:F2}s; 60-120 km/h: normal={normal60:F2}s nitro={boost60:F2}s; 100-160 km/h: normal={normal100:F2}s nitro={boost100:F2}s; nitro must improve 0-100 and by 5% in both rolling intervals; release/recharge, engine-off and generated audio state verified; real WheelCollider physics, injected controls, level {(standardNitroTest ? 0 : 1)}, verified stationary starts; not a keyboard, audible or visual test");
    }

    private bool CheckStartState()
    {
        // Fixed tolerances allow normal suspension settling and idle pulses,
        // while refusing a comparison when motion or wheel spin survives reset.
        if (car.SpeedKmh > .5f || body.angularVelocity.magnitude > .15f || car.wheels == null || !car.EngineRunning || nitro.Charge01 < .99f ||
            Mathf.Abs((float)driveInput.GetValue(car)) > .01f ||
            (int)displayGear.GetValue(car) != 1 || (bool)manualTransmission.GetValue(car) || (bool)displayReverse.GetValue(car))
        { Finish(false, "Start is not stationary and in first automatic gear"); return false; }
        var assist = car.GetComponent<VehicleAssistSystem>();
        if (assist != null && (assist.TcsIntervention > .01f || assist.EspIntervention > .01f))
        { Finish(false, "Driver assists have not settled at start"); return false; }
        if (assist == null || !(tractionFactors.GetValue(assist) is Dictionary<WheelCollider, float> factors))
        { Finish(false, "Driver assist state is unavailable"); return false; }
        if (run == 0) { baselineEspEnabled = assist.EspEnabled; baselineTcsEnabled = assist.TcsEnabled; }
        else if (assist.EspEnabled != baselineEspEnabled || assist.TcsEnabled != baselineTcsEnabled)
        { Finish(false, "Driver assist settings differ between starts"); return false; }
        if (run == 0)
        {
            baselinePosition = body.position; baselineRotation = body.rotation;
            baselineVelocity = body.linearVelocity; baselineAngularVelocity = body.angularVelocity;
            baselineRpm = car.EngineRpm;
            baselineWheelRpm = new float[car.wheels.Length]; baselineWheelSteer = new float[car.wheels.Length];
        }
        else if (baselineWheelRpm == null || baselineWheelRpm.Length != car.wheels.Length ||
                 Vector3.Distance(body.position, baselinePosition) > .15f || Quaternion.Angle(body.rotation, baselineRotation) > 1f ||
                 Vector3.Distance(body.linearVelocity, baselineVelocity) > .15f || Vector3.Distance(body.angularVelocity, baselineAngularVelocity) > .15f ||
                 Mathf.Abs(car.EngineRpm - baselineRpm) > 100f)
        { Finish(false, "Start pose, motion or engine RPM differs beyond settling tolerance"); return false; }
        for (int i = 0; i < car.wheels.Length; i++)
        {
            var wheel = car.wheels[i];
            if (wheel == null || wheel.collider == null || !wheel.collider.GetGroundHit(out _) || Mathf.Abs(wheel.collider.rpm) > 6f || Mathf.Abs(wheel.collider.steerAngle) > .5f ||
                !factors.TryGetValue(wheel.collider, out float factor) || factor < .99f)
            { Finish(false, "Wheel contact, steering, spin or traction state is not settled: " + i); return false; }
            if (run == 0) { baselineWheelRpm[i] = wheel.collider.rpm; baselineWheelSteer[i] = wheel.collider.steerAngle; }
            else if (Mathf.Abs(wheel.collider.rpm - baselineWheelRpm[i]) > 6f || Mathf.Abs(wheel.collider.steerAngle - baselineWheelSteer[i]) > .5f)
            { Finish(false, "Wheel state differs between starts: " + i); return false; }
        }
        Debug.Log($"{(powerTest ? "POWER" : "NITRO")} TEST START STATE: run={run}; position={body.position}; velocity={body.linearVelocity}; angularVelocity={body.angularVelocity}; rpm={car.EngineRpm:F1}");
        return true;
    }
    private void SetInput(float gas, float turn, bool braking)
    {
        throttle.SetValue(car, gas); steering.SetValue(car, turn);
        brake.SetValue(car, braking); handbrake.SetValue(car, false);
    }
    private void Finish(bool pass, string detail)
    {
        if (done) return;
        done = true;
        string label = powerTest ? "POWER TUNING" : "NITRO ACCELERATION";
        if (pass) Debug.Log(label + " PASS: " + detail);
        else Debug.LogError(label + " FAIL: " + detail);
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
