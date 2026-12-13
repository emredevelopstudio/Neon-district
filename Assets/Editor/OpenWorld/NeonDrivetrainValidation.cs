#if UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PlayerPrefs = NeonEditorTestPlayerPrefs;

// Run with -executeMethod NeonDrivetrainValidation.Run in a batch editor.
[InitializeOnLoad]
public static class NeonDrivetrainValidation
{
    private const string Flag = "NeonDrivetrainValidationRunning";
    private const string NitroTorqueOnly = "NeonDrivetrainValidation.NitroTorqueOnly";
    static NeonDrivetrainValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run() { Begin(false); }
    public static void RunNitroTorque() { Begin(true); }
    private static void Begin(bool nitroTorqueOnly)
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetBool(NitroTorqueOnly, nitroTorqueOnly);
        SessionState.SetBool(Flag, true);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        SessionState.SetBool(Flag, false);
        var runner = new GameObject("TEMP drivetrain validation").AddComponent<NeonDrivetrainValidationRunner>();
        runner.nitroTorqueOnly = SessionState.GetBool(NitroTorqueOnly, false);
        SessionState.SetBool(NitroTorqueOnly, false);
    }
}

public sealed class NeonDrivetrainValidationRunner : MonoBehaviour
{
    public bool nitroTorqueOnly;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Private).Invoke(obj, args);
    private static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Private).SetValue(obj, value);
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

    // Preserve the original 20-ms fixture durations at any configured step.
    // These repeated private-method calls advance controller logic only; they
    // do not run Physics.Simulate or replace the separate real-physics drives.
    private static int LogicStepsForDuration(float seconds) => Mathf.CeilToInt(seconds / Time.fixedDeltaTime);

    private IEnumerator Start()
    {
        yield return null;
        int exitCode = 0;
        string label = nitroTorqueOnly ? "NEON NITRO TORQUE" : "NEON DRIVETRAIN";
        try
        {
            if (nitroTorqueOnly)
            {
                ValidateNitroTorque();
                Debug.Log(label + " PASS: standard and upgrade torque stages, additive crank budgets, gearbox conversion, neutral/reverse gates and engine braking; isolated command fixture, no real-physics drive");
            }
            else
            {
                Validate();
                Debug.Log(label + " PASS: vehicle profiles, bounded engine stages, gear limits, shifts, torque distribution, rev limiter and additive nitro");
            }
        }
        catch (Exception e) { Debug.LogError(label + " FAIL: " + e); exitCode = 1; }
        finally { SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false); NeonEditorTestPlayerPrefs.ClearMemory(); }
        EditorApplication.Exit(exitCode);
    }

    private static void ValidateNitroTorque()
    {
        var fixture = new GameObject("TEMP inactive nitro profile fixture");
        fixture.SetActive(false);
        try
        {
            // Awake remains suppressed for the selector and workshop, so no
            // vehicle model, materials or saved profile is loaded or changed.
            var selection = fixture.AddComponent<VillaVehicleSelection>();
            var workshop = fixture.AddComponent<NeonTuningProfile>();
            var current = new int[workshop.Categories.Length];
            Set(workshop, "current", current);
            ValidateAdditiveNitroAndWheelTorque(selection, workshop, current);
        }
        finally { UnityEngine.Object.Destroy(fixture); }
    }

    private static void Validate()
    {
        var go = new GameObject("TEMP car");
        var body = go.AddComponent<Rigidbody>();
        var car = go.AddComponent<PrototypeCarController>();
        var nitro = go.GetComponent<VehicleNitro>();
        var tuning = go.GetComponent<VehicleTuning>();
        car.enabled = false;
        nitro.enabled = false;
        var wheel = new GameObject("TEMP wheel").AddComponent<WheelCollider>();
        wheel.transform.SetParent(go.transform, false);
        wheel.radius = .35f;
        car.wheels = new[] { new PrototypeCarController.Wheel { collider = wheel, driven = true } };
        // Modify only the in-memory upgrade level; do not write PlayerPrefs.
        var levels = (int[])typeof(VehicleTuning).GetField("levels", Private).GetValue(tuning);
        for (int i = 0; i < levels.Length; i++) levels[i] = 0;
        // Isolate the baseline checks from the player's saved gear count.
        Set(tuning, "gearCountVehicleId", "bmw");
        Set(tuning, "gearCount", 6);

        Call(car, "ProcessShiftInput", false, true, false);
        Check(car.ManualTransmission && car.GearLabel == "2", "upshift should enter manual gear 2");
        Set(car, "shiftTimeRemaining", 0f);
        Call(car, "ProcessShiftInput", false, false, true);
        Set(car, "shiftTimeRemaining", 0f);
        Call(car, "ProcessShiftInput", false, false, true);
        Check(car.GearLabel == "N", "downshift from first must select neutral");
        Set(car, "shiftTimeRemaining", 0f);
        Call(car, "ProcessShiftInput", false, true, false);
        Call(car, "UpdateDashboardDrivetrain", 100f, false);
        Check(car.GearLabel == "1", "manual gear changed automatically");
        for (int i = 0; i < 8; i++) { Set(car, "shiftTimeRemaining", 0f); Call(car, "ProcessShiftInput", false, true, false); }
        Check(car.GearLabel == "6", "upshift must stop at gear 6");
        Call(car, "ProcessShiftInput", true, false, false);
        Check(!car.ManualTransmission, "mode toggle did not restore automatic");
        Set(car, "shiftTimeRemaining", 0f);
        Call(car, "UpdateDashboardDrivetrain", 0f, false);
        Check(car.GearLabel == "5", "automatic downshift skipped a gear");
        for (int i = 0; i < LogicStepsForDuration(1.4f); i++) Call(car, "UpdateDashboardDrivetrain", 0f, false);
        Check(car.GearLabel == "1", "automatic downshift failed");
        Set(car, "shiftTimeRemaining", 0f);
        Call(car, "UpdateDashboardDrivetrain", 100f, false);
        Check(car.GearLabel != "1", "automatic upshift failed");

        Set(car, "manualTransmission", true);
        Set(car, "displayGear", 1);
        Set(car, "displayReverse", false);
        Set(car, "shiftTimeRemaining", 0f);
        Set(car, "throttle", 1f);
        Set(car, "driveInput", 1f);
        var assist = go.GetComponent<VehicleAssistSystem>();
        assist.SetMode(VehicleAssistSystem.DriveMode.Off); // Compare drivetrain torque without traction control.
        body.linearVelocity = Vector3.forward * (20f / 3.6f);
        Call(car, "FixedUpdate");
        for (int i = 0; i < LogicStepsForDuration(2f); i++) Call(car, "FixedUpdate");
        float firstTorque = wheel.motorTorque;
        Set(car, "displayGear", 6);
        Call(car, "FixedUpdate");
        for (int i = 0; i < LogicStepsForDuration(2f); i++) Call(car, "FixedUpdate");
        Check(firstTorque > wheel.motorTorque && wheel.motorTorque > 0f, "manual gears did not change wheel torque");

        // The same total torque must be distributed across the driven wheels.
        Set(car, "displayGear", 1);
        Call(car, "FixedUpdate");
        for (int i = 0; i < LogicStepsForDuration(2f); i++) Call(car, "FixedUpdate");
        float singleWheelTorque = wheel.motorTorque;
        var secondWheel = new GameObject("TEMP second wheel").AddComponent<WheelCollider>();
        secondWheel.transform.SetParent(go.transform, false);
        secondWheel.radius = wheel.radius;
        car.wheels = new[] { car.wheels[0], new PrototypeCarController.Wheel { collider = secondWheel, driven = true } };
        Call(car, "FixedUpdate");
        for (int i = 0; i < LogicStepsForDuration(2f); i++) Call(car, "FixedUpdate");
        Check(Mathf.Abs(wheel.motorTorque + secondWheel.motorTorque - singleWheelTorque) < singleWheelTorque * .02f,
            "total torque changed with the number of driven wheels");
        car.wheels = new[] { car.wheels[0] };

        // A downshift must use the new gear and interrupt power during the shift.
        // Reproduce a shift while the previous frame still stores high drive torque.
        var storedTorque = (System.Collections.Generic.Dictionary<WheelCollider, float>)typeof(PrototypeCarController).GetField("smoothedDriveTorque", Private).GetValue(car);
        storedTorque[wheel] = 2500f;
        Set(car, "manualTransmission", false);
        Set(car, "displayGear", 6);
        Set(car, "shiftTimeRemaining", 0f);
        Call(car, "FixedUpdate");
        Check(car.GearLabel == "5" && Mathf.Abs(wheel.motorTorque) < .01f, "automatic downshift did not interrupt drive torque");
        for (int i = 0; i < LogicStepsForDuration(1.2f); i++) Call(car, "FixedUpdate");
        Check(car.GearLabel == "1" && wheel.motorTorque > 0f, "drive torque did not resume after sequential downshifts");
        Set(car, "manualTransmission", true);
        Set(car, "displayGear", 0);
        Set(car, "shiftTimeRemaining", 0f);
        Call(car, "FixedUpdate");
        Check(car.GearLabel == "N" && Mathf.Abs(wheel.motorTorque) < .01f, "neutral must disconnect drive torque");
        // Automatic negative-pedal reverse is a separate regression check.
        // Manual N/R selection is validated through the keyboard input path elsewhere.
        Set(car, "manualTransmission", false);
        Set(car, "displayGear", 1);
        Set(car, "throttle", -1f); Set(car, "driveInput", -1f);
        body.linearVelocity = Vector3.zero;
        Call(car, "FixedUpdate");
        Check(car.GearLabel == "R" && wheel.motorTorque < 0f, "reverse must drive the wheels backwards");
        body.linearVelocity = Vector3.forward * 10f;
        Call(car, "FixedUpdate");
        Check(wheel.brakeTorque > 0f && wheel.motorTorque <= 0f, "opposite input must brake forward travel");
        Set(car, "throttle", 1f);
        Call(car, "UpdateDashboardDrivetrain", body.linearVelocity.z * 3.6f, false);
        Check(car.GearLabel != "R" && car.CanApplyNitro, "automatic forward selection did not clear reverse nitro gate");

        Set(tuning, "nitroVehicleId", "bmw");
        Set(tuning, "vehicleNitroLevel", 0);
        Call(nitro, "UpdateBoost", true, 1f);
        Check(nitro.IsBoosting && nitro.Charge01 < 1f && nitro.TorqueMultiplier > 1f, "standard nitro failed to boost and consume charge");
        float standardBonus = nitro.TorqueMultiplier;
        Set(tuning, "vehicleNitroLevel", 1);
        Call(nitro, "UpdateBoost", true, 1f);
        Check(nitro.IsBoosting && nitro.Charge01 < 1f && nitro.TorqueMultiplier > standardBonus, "nitro upgrade did not increase the boost");
        Call(nitro, "UpdateExhaustSparks");
        var sparks = (ParticleSystem[])typeof(VehicleNitro).GetField("exhaustSparks", Private).GetValue(nitro);
        Check(sparks.Length > 0 && sparks[0].isPlaying, "exhaust particles did not start");
        Call(nitro, "UpdateBoost", true, 30f);
        Check(!nitro.IsBoosting && nitro.Charge01 <= 0f, "depleted nitro stayed active");
        Call(nitro, "UpdateBoost", true, 1f);
        Check(!nitro.IsBoosting && nitro.Charge01 <= 0f, "held empty nitro reactivated");
        Call(nitro, "UpdateBoost", false, 7f);
        Check(nitro.Charge01 > 0f, "nitro did not recharge on release");
        Set(car, "throttle", 0f);
        Call(nitro, "UpdateBoost", true, 1f);
        Check(!nitro.IsBoosting, "nitro activated without throttle");
        Set(car, "throttle", 1f);
        Set(car, "braking", true);
        Call(nitro, "UpdateBoost", true, 1f);
        Check(!nitro.IsBoosting, "nitro activated under braking");
        Set(car, "braking", false);
        Call(nitro, "UpdateBoost", true, 1f);
        Check(nitro.IsBoosting, "nitro did not reactivate after release and recharge");
        Call(nitro, "UpdateBoost", false, 1f);
        Call(nitro, "UpdateExhaustSparks");
        Check(!sparks[0].isEmitting, "exhaust particles did not stop emitting on release");

        ValidateLaunchAndMechanicalLimiter();
        ValidateDrivetrainSnapshot();
        ValidateAxleTraction();
        ValidateElectronicSpeedLimiter(car, body, wheel, tuning, levels);

        // Keep this selector inactive: its Awake normally reads the saved car
        // and can save a model selection. Profile tests must not alter saves.
        go.SetActive(false);
        var selection = go.AddComponent<VillaVehicleSelection>();
        ValidateVehicleProfiles(car, selection, levels);
        ValidateGearCounts(car, tuning, selection);
        ValidateEngineStages(car, tuning, selection, levels);
        UnityEngine.Object.Destroy(go);
    }

    // Seeded isolated drivetrain states complement the real held-gear drive.
    private static void ValidateLaunchAndMechanicalLimiter()
    {
        var go = new GameObject("TEMP launch and limiter validation");
        try
        {
            var body = go.AddComponent<Rigidbody>();
            var car = go.AddComponent<PrototypeCarController>(); car.enabled = false;
            var wheel = new GameObject("TEMP limiter wheel").AddComponent<WheelCollider>();
            wheel.transform.SetParent(go.transform, false); wheel.radius = .35f;
            car.wheels = new[] { new PrototypeCarController.Wheel { collider = wheel, driven = true } };
            var assist = go.GetComponent<VehicleAssistSystem>();
            assist.SetMode(VehicleAssistSystem.DriveMode.Off);
            car.EngineRunning = true; Set(car,"manualTransmission",true); Set(car,"displayGear",1);
            Set(car,"braking",false); Set(car,"handbraking",false); Set(car,"shiftTimeRemaining",0f);
            Set(car,"launchClutchArmed",false);
            var snapshot = car.CaptureDrivetrainState();
            Set(car,"launchClutchArmed",true); car.RestoreDrivetrainState(snapshot);
            Check(!(bool)typeof(PrototypeCarController).GetField("launchClutchArmed",Private).GetValue(car), "drivetrain restore lost ended launch phase");
            Call(car, "ApplyPendingDrivetrain"); // Complete the queued boundary before the next seeded scenario.
            Set(car,"throttle",0f); Call(car,"UpdateDashboardDrivetrain",20f,false);
            Set(car,"throttle",1f); Call(car,"UpdateDashboardDrivetrain",20f,false);
            Check(!(bool)typeof(PrototypeCarController).GetField("launchClutchArmed",Private).GetValue(car), "gas reapplication reopened clutch at road speed");
            Call(car,"UpdateDashboardDrivetrain",0f,false);
            Check((bool)typeof(PrototypeCarController).GetField("launchClutchArmed",Private).GetValue(car), "standstill did not arm launch");
            var stored=(System.Collections.Generic.Dictionary<WheelCollider,float>)typeof(PrototypeCarController).GetField("smoothedDriveTorque",Private).GetValue(car);
            foreach (float direction in new[] {1f,-1f})
            {
                // Manual reverse uses the same positive accelerator as first gear;
                // only the selected transmission direction changes wheel moment.
                Set(car,"launchClutchArmed",false); Set(car,"throttle",1f); Set(car,"driveInput",direction);
                Set(car,"displayReverse",direction<0f); Set(car,"displayGear",1); Set(car,"shiftTimeRemaining",0f);
                Set(car,"engineRpm",850f); Set(car,"engineRpmVelocity",0f);
                // No floor here: the documented road-speed fallback supplies RPM.
                body.linearVelocity=Vector3.forward * direction * (120f/3.6f);
                stored[wheel]=direction*2500f;
                Call(car,"FixedUpdate");
                Check(car.IsRevLimiterActive && Mathf.Abs(wheel.motorTorque)<.01f, "mechanical limiter retained smoothed propulsion, direction="+direction);
                Check(Mathf.Abs(body.linearVelocity.z-direction*(120f/3.6f))<.001f,"mechanical limiter directly changed speed");
            }
            body.linearVelocity=Vector3.forward*(25f/3.6f); Set(car,"displayReverse",false);
            Set(car,"throttle",0f); Set(car,"driveInput",0f); Set(car,"launchClutchArmed",false);
            stored[wheel]=0f; Call(car,"FixedUpdate");
            Check(wheel.motorTorque<0f,"limiter or launch change removed engine braking");
        }
        finally { UnityEngine.Object.Destroy(go); }
    }
    // Exercise the race-return transaction without simulating a driven route.
    // The ordinary workshop queue must remain stop-gated independently.
    private static void ValidateDrivetrainSnapshot()
    {
        var go = new GameObject("TEMP drivetrain snapshot validation");
        try
        {
            var body = go.AddComponent<Rigidbody>();
            var car = go.AddComponent<PrototypeCarController>(); car.enabled = false;
            car.wheels = new PrototypeCarController.Wheel[4];
            for (int i = 0; i < 4; i++)
            {
                var collider = new GameObject("TEMP snapshot wheel " + i).AddComponent<WheelCollider>();
                collider.transform.SetParent(go.transform, false);
                car.wheels[i] = new PrototypeCarController.Wheel { collider = collider, steering = i < 2, driven = i >= 2 };
            }
            Check(car.RequestDrivetrain(PrototypeCarController.DrivetrainMode.Awd), "snapshot AWD setup rejected");
            Call(car, "ApplyPendingDrivetrain");
            Check(car.RequestDrivetrain(PrototypeCarController.DrivetrainMode.Rwd), "snapshot pending RWD setup rejected");
            Set(car, "engineRpm", 3456f); Set(car, "filteredDrivenWheelRpm", 1234f);
            Set(car, "hasFilteredDrivenWheelRpm", true); Set(car, "launchClutchArmed", false);
            Set(car, "manualTransmission", true); Set(car, "displayGear", 3);
            var cacheField = typeof(PrototypeCarController).GetField("smoothedDriveTorque", Private);
            var cache = (System.Collections.Generic.Dictionary<WheelCollider, float>)cacheField.GetValue(car);
            var rear = car.wheels[2].collider;
            cache[rear] = 321f;
            var snapshot = car.CaptureDrivetrainState();
            Call(car, "ApplyPendingDrivetrain"); // Temporary RWD state, as with a borrowed race car.
            body.linearVelocity = Vector3.forward * 12f;
            car.RestoreDrivetrainState(snapshot);
            Check(Mathf.Abs(car.EngineRpm - 3456f) < .01f && car.GearLabel == "3" &&
                car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Rwd,
                "restore must retain immediate engine API without changing wheel configuration early");
            var capturedCache = (System.Collections.Generic.Dictionary<WheelCollider, float>)
                typeof(PrototypeCarController.DrivetrainState).GetField("smoothedDriveTorque", Private).GetValue(snapshot);
            capturedCache[rear] = 999f; // The queued copy must be independent of its caller.
            Call(car, "ApplyPendingDrivetrain");
            Check(car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Awd &&
                car.RequestedDrivetrain == PrototypeCarController.DrivetrainMode.Rwd && car.DrivetrainChangePending &&
                car.wheels[0].driven && car.wheels[1].driven && Mathf.Abs(cache[rear] - 321f) < .01f &&
                (bool)typeof(PrototypeCarController).GetField("hasFilteredDrivenWheelRpm", Private).GetValue(car) &&
                Mathf.Abs((float)typeof(PrototypeCarController).GetField("filteredDrivenWheelRpm", Private).GetValue(car) - 1234f) < .01f &&
                Mathf.Abs(body.linearVelocity.z - 12f) < .01f,
                "queued restore lost applied/requested/pending state, filter/cache or intentional return velocity");
            Call(car, "ApplyPendingDrivetrain");
            Check(car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Awd && car.DrivetrainChangePending &&
                Mathf.Abs(cache[rear] - 321f) < .01f, "normal pending change bypassed the workshop stop gate");

            car.RestoreDrivetrainState(snapshot);
            Check(car.RequestDrivetrain(PrototypeCarController.DrivetrainMode.Awd), "newer request after restore rejected");
            Call(car, "ApplyPendingDrivetrain");
            Check(car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Awd &&
                car.RequestedDrivetrain == PrototypeCarController.DrivetrainMode.Awd && !car.DrivetrainChangePending,
                "snapshot overwrote a newer explicit drivetrain request");
            car.RequestDrivetrain(PrototypeCarController.DrivetrainMode.Rwd);
            Call(car, "ApplyPendingDrivetrain");
            Check(car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Awd, "moving workshop request applied early");
            body.linearVelocity = Vector3.zero;
            Call(car, "ApplyPendingDrivetrain");
            Check(car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Rwd && !car.DrivetrainChangePending &&
                !car.wheels[0].driven && !car.wheels[1].driven,
                "parked workshop request did not follow the restored snapshot");
            car.RestoreDrivetrainState(snapshot);
            car.RequestDrivetrain(PrototypeCarController.DrivetrainMode.Awd);
            car.ResetDrivetrainForVehicleSelection();
            Call(car, "ApplyPendingDrivetrain");
            Check(car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Rwd &&
                car.RequestedDrivetrain == PrototypeCarController.DrivetrainMode.Rwd && !car.DrivetrainChangePending &&
                car.GearLabel == "1" && !car.wheels[0].driven && !car.wheels[1].driven,
                "new vehicle selection retained a prior queued snapshot or drivetrain request");
        }
        finally { UnityEngine.Object.Destroy(go); }
    }

    // Directly exercise the same axle-limiter API invoked by the controller
    // after individual wheel assists. Seeded motor torques are test-fixture
    // inputs only; the test does not propel or reposition a vehicle.
    private static void ValidateAxleTraction()
    {
        var go = new GameObject("TEMP axle traction validation");
        try
        {
            var body = go.AddComponent<Rigidbody>();
            var car = go.AddComponent<PrototypeCarController>();
            car.enabled = false;
            var assist = go.GetComponent<VehicleAssistSystem>();
            Check(assist != null && assist.Mode == VehicleAssistSystem.DriveMode.Normal, "normal TCS is unavailable");
            var left = new GameObject("TEMP driven rear left").AddComponent<WheelCollider>();
            var right = new GameObject("TEMP driven rear right").AddComponent<WheelCollider>();
            left.transform.SetParent(go.transform, false); right.transform.SetParent(go.transform, false);
            car.wheels = new[] {
                new PrototypeCarController.Wheel { collider = left, driven = true, steering = false },
                new PrototypeCarController.Wheel { collider = right, driven = true, steering = false }
            };
            car.EngineRunning = true;
            Set(car, "manualTransmission", false); Set(car, "displayGear", 1); Set(car, "displayReverse", false);
            Set(car, "braking", false); Set(car, "handbraking", false); Set(car, "throttle", 1f);
            assist.BeginStep(body, 0f, 1f, 0f, false, false);
            left.motorTorque = 1200f; right.motorTorque = 450f;
            left.brakeTorque = 100f; right.brakeTorque = 200f;
            assist.LimitDrivenAxleTorque();
            Check(Mathf.Abs(left.motorTorque - 450f) < .01f && Mathf.Abs(right.motorTorque - 450f) < .01f,
                "normal forward TCS must limit stronger rear wheel to weaker torque without increasing it");
            Check(Mathf.Abs(left.brakeTorque - 100f) < .01f && Mathf.Abs(right.brakeTorque - 200f) < .01f,
                "axle TCS must not modify brake torque");
            Check(assist.TcsActive && assist.TcsIntervention > .02f, "axle TCS cut was not reported");

            Set(car, "displayReverse", true); Set(car, "throttle", -1f);
            assist.BeginStep(body, 0f, -1f, 0f, false, false);
            left.motorTorque = -1200f; right.motorTorque = -450f;
            assist.LimitDrivenAxleTorque();
            Check(Mathf.Abs(left.motorTorque + 450f) < .01f && Mathf.Abs(right.motorTorque + 450f) < .01f,
                "normal reverse TCS must reduce magnitude without adding reverse torque");

            Set(car, "displayReverse", false); Set(car, "throttle", 1f);
            assist.BeginStep(body, 0f, 1f, 0f, false, false);
            left.motorTorque = 0f; right.motorTorque = 1200f;
            assist.LimitDrivenAxleTorque();
            Check(Mathf.Abs(left.motorTorque) < .01f && Mathf.Abs(right.motorTorque) < .01f,
                "one rear wheel with no available drive must not gain torque");
            CheckAxleUnchanged(assist, left, right, -100f, 450f, "opposing wheel torque");

            Set(car, "manualTransmission", true); Set(car, "displayGear", 0);
            assist.BeginStep(body, 0f, 1f, 0f, false, false);
            Check(car.GearLabel == "N", "neutral test setup failed");
            CheckAxleUnchanged(assist, left, right, 1200f, 450f, "neutral");
            Set(car, "displayGear", 1); Set(car, "manualTransmission", false);

            Set(car, "handbraking", true);
            assist.BeginStep(body, 0f, 1f, 0f, false, true);
            CheckAxleUnchanged(assist, left, right, 1200f, 450f, "handbrake");
            Set(car, "handbraking", false); Set(car, "braking", true);
            assist.BeginStep(body, 0f, 1f, 0f, true, false);
            CheckAxleUnchanged(assist, left, right, 1200f, 450f, "service brake");
            Set(car, "braking", false); Set(car, "throttle", 0f);
            assist.BeginStep(body, 0f, 0f, 0f, false, false);
            CheckAxleUnchanged(assist, left, right, -1200f, -450f, "engine braking");
            Set(car, "throttle", 1f); car.EngineRunning = false;
            assist.BeginStep(body, 0f, 1f, 0f, false, false);
            CheckAxleUnchanged(assist, left, right, 1200f, 450f, "engine off");
            car.EngineRunning = true;

            bool originalAbs = car.absEnabled;
            float previousFactor = assist.GetWheelTcsFactor(left);
            var integrators = (System.Collections.Generic.Dictionary<WheelCollider, float>)
                typeof(VehicleAssistSystem).GetField("tractionFactors", Private).GetValue(assist);
            integrators[left] = .42f;
            assist.SetEspEnabled(false);
            Check(!assist.EspEnabled && assist.TcsEnabled && car.absEnabled == originalAbs &&
                Mathf.Abs(integrators[left] - .42f) < .0001f &&
                Mathf.Abs(assist.GetWheelTcsFactor(left) - previousFactor) < .0001f,
                "ESP switch changed ABS or the separate TCS integrator/telemetry");
            assist.BeginStep(body, 0f, 1f, 0f, false, false);
            left.motorTorque = 1200f; right.motorTorque = 450f;
            assist.LimitDrivenAxleTorque();
            Check(Mathf.Abs(left.motorTorque - 450f) < .01f && Mathf.Abs(right.motorTorque - 450f) < .01f,
                "TCS must retain axle torque limiting with ESP disabled");
            Check(Mathf.Abs(assist.GetWheelTcsFactor(left) - .375f) < .0001f &&
                Mathf.Abs(assist.GetWheelTcsFactor(right) - 1f) < .0001f,
                "per-wheel TCS telemetry omitted the axle cut");

            // Distinct axle budgets expose accidental front/rear matching in AWD.
            var frontLeft = new GameObject("TEMP driven front left").AddComponent<WheelCollider>();
            var frontRight = new GameObject("TEMP driven front right").AddComponent<WheelCollider>();
            frontLeft.transform.SetParent(go.transform, false); frontRight.transform.SetParent(go.transform, false);
            car.wheels = new[] {
                new PrototypeCarController.Wheel { collider = frontLeft, driven = true, steering = true },
                new PrototypeCarController.Wheel { collider = frontRight, driven = true, steering = true },
                new PrototypeCarController.Wheel { collider = left, driven = true, steering = false },
                new PrototypeCarController.Wheel { collider = right, driven = true, steering = false }
            };
            assist.BeginStep(body, 0f, 1f, 0f, false, false);
            frontLeft.motorTorque = 300f; frontRight.motorTorque = 150f;
            left.motorTorque = 1200f; right.motorTorque = 450f;
            assist.LimitDrivenAxleTorque();
            Check(Mathf.Abs(frontLeft.motorTorque - 150f) < .01f && Mathf.Abs(frontRight.motorTorque - 150f) < .01f &&
                Mathf.Abs(left.motorTorque - 450f) < .01f && Mathf.Abs(right.motorTorque - 450f) < .01f,
                "AWD electronic axle cuts must remain independent of front/rear torque split");
            Check(Mathf.Abs(assist.GetWheelTcsFactor(frontLeft) - .5f) < .0001f &&
                Mathf.Abs(assist.GetWheelTcsFactor(frontRight) - 1f) < .0001f &&
                Mathf.Abs(assist.GetWheelTcsFactor(left) - .375f) < .0001f,
                "AWD per-wheel TCS factors do not include independent axle cuts");
            assist.ResetTractionState();
            Check(!assist.EspEnabled && assist.TcsEnabled && !assist.TcsActive && assist.TcsIntervention == 0f &&
                Mathf.Abs(integrators[left] - 1f) < .0001f && assist.GetWheelTcsFactor(left) == 1f &&
                assist.GetWheelTcsFactor(frontLeft) == 1f,
                "drivetrain traction reset did not clear TCS state independently of ESP");

            assist.SetAssists(true, false);
            assist.BeginStep(body, 0f, 1f, 0f, false, false);
            Check(assist.EspEnabled && !assist.TcsEnabled && car.absEnabled == originalAbs,
                "TCS switch changed ESP or ABS");
            frontLeft.motorTorque = 300f; frontRight.motorTorque = 150f;
            CheckAxleUnchanged(assist, left, right, 1200f, 450f, "TCS off with ESP on");
            Check(Mathf.Abs(frontLeft.motorTorque - 300f) < .01f && Mathf.Abs(frontRight.motorTorque - 150f) < .01f &&
                assist.GetWheelTcsFactor(frontLeft) == 1f && !assist.TcsActive && assist.TcsIntervention == 0f,
                "TCS OFF still changed an AWD axle or retained an electronic cut");
            var factorsToCheck = new[] { frontLeft, frontRight, left, right };
            foreach (var wheel in factorsToCheck)
            {
                float motor = 900f, brake = 0f;
                foreach (var definition in car.wheels)
                    if (definition.collider == wheel) assist.AdjustWheel(definition, ref motor, ref brake);
                Check(Mathf.Abs(motor - 900f) < .01f && assist.GetWheelTcsFactor(wheel) == 1f,
                    "TCS OFF did not fully bypass the individual wheel cut");
            }
            assist.SetMode(VehicleAssistSystem.DriveMode.Off);
            Check(assist.Mode == VehicleAssistSystem.DriveMode.Off && !assist.EspEnabled && !assist.TcsEnabled,
                "off test setup failed");
            assist.BeginStep(body, 0f, 1f, 0f, false, false);
            CheckAxleUnchanged(assist, left, right, 1200f, 450f, "assists off");
            Check(assist.ElectronicYawTorqueNm == 0f && assist.GetEspBrakeTorqueNm(frontLeft) == 0f &&
                assist.GetEspBrakeTorqueNm(frontRight) == 0f && car.absEnabled == originalAbs,
                "assists OFF retained an electronic yaw/brake request or changed ABS");
        }
        finally { UnityEngine.Object.Destroy(go); }
    }

    private static void CheckAxleUnchanged(VehicleAssistSystem assist, WheelCollider left, WheelCollider right,
        float leftNm, float rightNm, string context)
    {
        left.motorTorque = leftNm; right.motorTorque = rightNm;
        assist.LimitDrivenAxleTorque();
        Check(Mathf.Abs(left.motorTorque - leftNm) < .01f && Mathf.Abs(right.motorTorque - rightNm) < .01f,
            "axle TCS changed " + context + " torque");
    }
    // The separately configured electronic speed limit cuts forward wheel
    // torque near the limit and must not directly rewrite Rigidbody velocity.
    private static void ValidateElectronicSpeedLimiter(PrototypeCarController car, Rigidbody body, WheelCollider wheel, VehicleTuning tuning, int[] levels)
    {
        car.EngineRunning = true; Set(car, "manualTransmission", true); Set(car, "displayReverse", false);
        Set(car, "displayGear", 6); Set(car, "braking", false); Set(car, "handbraking", false);
        Set(car, "throttle", 1f);
        var stored = (System.Collections.Generic.Dictionary<WheelCollider, float>)typeof(PrototypeCarController).GetField("smoothedDriveTorque", Private).GetValue(car);
        for (int upgrade = 0; upgrade <= 1; upgrade++)
        {
            levels[(int)VehicleTuning.Upgrade.Transmission] = upgrade;
            float expectedLimit = 260f + 30f * upgrade;
            Check(Mathf.Abs(tuning.MaxSpeedKmh - expectedLimit) < .01f, "electronic limit did not reflect transmission upgrade");
            foreach (float targetKmh in new[] { expectedLimit - 2f, expectedLimit + .6f })
            {
                body.linearVelocity = Vector3.forward * (targetKmh / 3.6f);
                Set(car, "engineRpm", 850f); Set(car, "engineRpmVelocity", 0f);
                Set(car, "driveInput", 1f); Set(car, "shiftTimeRemaining", 0f);
                stored[wheel] = 2500f;
                Call(car, "FixedUpdate");
                if (targetKmh < expectedLimit) Check(wheel.motorTorque > .01f, "electronic limiter cut torque below configured limit");
                else Check(Mathf.Abs(wheel.motorTorque) < .01f, "electronic limiter failed to cut forward torque above configured limit");
                Check(Mathf.Abs(body.linearVelocity.z * 3.6f - targetKmh) < .01f, "electronic limiter directly changed Rigidbody velocity");
            }
        }
        levels[(int)VehicleTuning.Upgrade.Transmission] = 0;
        body.linearVelocity = Vector3.zero;
    }
    private static void ValidateVehicleProfiles(PrototypeCarController car, VillaVehicleSelection selection, int[] levels)
    {
        // Golden geometric speeds independently calculated from published/known
        // game ratios, tyre radius, stock final drive and redline. Six selected
        // gears preserve the first and final ratios even when resampled.
        // Values are geometric engine-limited speeds, not road-test top speeds.
        var savedWheels = car.wheels;
        car.wheels = null;
        string[] ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
        float[] tops = { 260f, 270f, 280f, 290f };
        float[] redlines = { 8400f, 7000f, 7600f, 7200f };
        int[] stockGearCounts = { 6, 9, 6, 8 };
        float[] goldenFirst = { 71.06869f, 54.645405f, 64.435589f, 60.242081f };
        float[] goldenLast = { 330.485709f, 487.254861f, 313.038146f, 470.641258f };
        VehicleTuning tuning = car.GetComponent<VehicleTuning>();

        // High driven-wheel RPM can shift before the geometric road-speed limit.
        Set(car, "manualTransmission", false); Set(car, "displayGear", 1);
        Set(car, "displayReverse", false); Set(car, "shiftTimeRemaining", 0f);
        Set(car, "throttle", 1f); Set(car, "engineRpm", car.MaxEngineRpm * .96f);
        Call(car, "UpdateDashboardDrivetrain", (float)Call(car, "GearLimitKmh", 1) * .8f, false);
        Check(car.GearLabel == "2", "automatic must upshift on high RPM before geometric speed limit");
        levels[(int)VehicleTuning.Upgrade.Transmission] = 0;
        Set(car, "throttle", 1f); Set(car, "braking", false); Set(car, "displayReverse", false);
        car.EngineRunning = true;
        for (int i = 0; i < ids.Length; i++)
        {
            Set(selection, "activeId", ids[i]);
            Set(tuning, "gearCountVehicleId", null);
            Check(tuning.GearCount == stockGearCounts[i], ids[i] + ": unexpected default gear count");
            Set(tuning, "gearCountVehicleId", ids[i]); Set(tuning, "gearCount", 6);
            Check(Mathf.Approximately(car.BaseTopSpeedKmh, tops[i]) && Mathf.Approximately(car.MaxEngineRpm, redlines[i]), ids[i] + ": wrong vehicle profile");
            float first = (float)Call(car, "GearLimitKmh", 1);
            float last = (float)Call(car, "GearLimitKmh", 6);
            Check(Mathf.Abs(first - goldenFirst[i]) < .15f, ids[i] + ": first geometric gear limit disagrees with independent reference");
            Check(Mathf.Abs(last - goldenLast[i]) < .15f, ids[i] + ": final geometric gear limit disagrees with independent reference");
            float previous = 0f;
            for (int gear = 1; gear <= 6; gear++)
            {
                float limit = (float)Call(car, "GearLimitKmh", gear);
                Check(limit > previous, ids[i] + ": geometric gear limits must increase");
                previous = limit;
                if (gear == 6) continue;
                Set(car, "manualTransmission", false); Set(car, "displayGear", gear);
                Set(car, "shiftTimeRemaining", 0f); Set(car, "engineRpm", 850f);
                // Near the electronic cap an intentional penultimate-gear
                // upshift may occur before this gear's geometric threshold.
                if (gear != 5 || limit * .93f < tuning.MaxSpeedKmh * .95f)
                {
                    Call(car, "UpdateDashboardDrivetrain", limit * .93f, false);
                    Check(car.GearLabel == gear.ToString(), ids[i] + ": full-throttle upshift occurred too early");
                }
                Set(car, "displayGear", gear); Set(car, "shiftTimeRemaining", 0f); Set(car, "engineRpm", 850f);
                Call(car, "UpdateDashboardDrivetrain", limit * .98f, false);
                Check(car.GearLabel == (gear + 1).ToString(), ids[i] + ": full-throttle upshift did not occur near the geometric limit");
            }
            levels[(int)VehicleTuning.Upgrade.Transmission] = 1;
            Check(Mathf.Abs(tuning.MaxSpeedKmh - (tops[i] + 30f)) < .01f, ids[i] + ": transmission upgrade did not raise the separate electronic limit");
            Check(Mathf.Abs((float)Call(car, "GearLimitKmh", 1) - goldenFirst[i]) < .15f &&
                Mathf.Abs((float)Call(car, "GearLimitKmh", 6) - goldenLast[i]) < .15f,
                ids[i] + ": electronic limit upgrade changed mechanical gear or axle ratios");
            levels[(int)VehicleTuning.Upgrade.Transmission] = 0;
        }

        // The current limiter follows RPM with inertia rather than imposing a
        // repeated tachometer pulse. It must engage, stay bounded and release.
        Set(selection, "activeId", "bmw"); Set(tuning, "gearCountVehicleId", "bmw"); Set(tuning, "gearCount", 6);
        Set(car, "manualTransmission", true); Set(car, "displayGear", 1); Set(car, "shiftTimeRemaining", 0f);
        float firstLimit = (float)Call(car, "GearLimitKmh", 1);
        for (int step = 0; step < LogicStepsForDuration(2f); step++) Call(car, "UpdateDashboardDrivetrain", firstLimit, false);
        float minimum = float.PositiveInfinity, maximum = float.NegativeInfinity;
        for (int step = 0; step < LogicStepsForDuration(1f); step++)
        {
            Call(car, "UpdateDashboardDrivetrain", firstLimit, false);
            Check(car.IsRevLimiterActive, "limiter did not engage at the gear limit");
            minimum = Mathf.Min(minimum, car.EngineRpm); maximum = Mathf.Max(maximum, car.EngineRpm);
        }
        Check(maximum <= car.MaxEngineRpm && minimum >= car.MaxEngineRpm - 500f,
            "limiter RPM outside expected bounds");
        Set(car, "throttle", 0f); Call(car, "UpdateDashboardDrivetrain", firstLimit, false);
        Check(!car.IsRevLimiterActive, "limiter stayed active after releasing throttle");
        Set(car, "throttle", 1f); Set(car, "braking", true);
        for (int step = 0; step < LogicStepsForDuration(2f); step++) Call(car, "UpdateDashboardDrivetrain", 0f, false);
        Check(car.IsRevLimiterActive, "stationary brake-and-throttle rev did not reach limiter");
        car.EngineRunning = false; Call(car, "UpdateDashboardDrivetrain", 0f, false);
        Check(!car.IsRevLimiterActive, "limiter stayed active with engine off");
        car.wheels = savedWheels;
    }
    // These are isolated curve/command regressions, not substitutes for the
    // separate real Rigidbody/WheelCollider acceleration and handling drives.
    private static void ValidateEngineStages(PrototypeCarController car, VehicleTuning tuning,
        VillaVehicleSelection selection, int[] levels)
    {
        string[] ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
        float[][] torque = {
            new[] { 400f, 460f, 520f, 600f }, new[] { 700f, 780f, 870f, 950f },
            new[] { 550f, 650f, 780f, 900f }, new[] { 650f, 750f, 850f, 950f }
        };
        float[][] power = {
            new[] { 309f, 345f, 390f, 450f }, new[] { 375f, 420f, 470f, 520f },
            new[] { 317f, 365f, 430f, 500f }, new[] { 375f, 430f, 490f, 550f }
        };
        float[] torquePeakRpm = { 3900f, 2000f, 1850f, 2750f };
        float[] powerPeakRpm = { 8300f, 5500f, 5500f, 6250f };
        var workshop = car.GetComponent<NeonTuningProfile>();
        bool created = workshop == null;
        if (created) workshop = car.gameObject.AddComponent<NeonTuningProfile>();
        // The owner GameObject is inactive: no workshop Awake, selection load,
        // material mutation or persistence runs. Only component data is seeded.
        var originalCurrent = (int[])typeof(NeonTuningProfile).GetField("current", Private).GetValue(workshop);
        var current = new int[workshop.Categories.Length];
        int[] originalLevels = (int[])levels.Clone();
        Set(workshop, "current", current);
        try
        {
            for (int vehicle = 0; vehicle < ids.Length; vehicle++)
            {
                Set(selection, "activeId", ids[vehicle]);
                for (int stage = 0; stage <= 3; stage++)
                {
                    Array.Clear(levels, 0, levels.Length); Array.Clear(current, 0, current.Length);
                    levels[(int)VehicleTuning.Upgrade.Engine] = stage;
                    current[16] = current[17] = current[18] = current[24] = stage;
                    Check(Mathf.Abs(car.EngineTuningStage - stage) < .0001f, ids[vehicle] + ": equal upgrade levels did not map to their shared stage");
                    ValidateEngineCurve(car, ids[vehicle], stage, torque[vehicle][stage], power[vehicle][stage],
                        torquePeakRpm[vehicle], powerPeakRpm[vehicle]);
                    Check(Mathf.Abs((float)Call(car, "StockEngineTorqueNm", torquePeakRpm[vehicle]) - torque[vehicle][0]) < .1f,
                        ids[vehicle] + ": tuning changed the underlying stock torque curve");
                    if (ids[vehicle] == "bmw_m4_f82")
                        Check(car.RegularPeakTorqueNm <= 1000f, "F82 regular engine tuning exceeded the user's 1000 Nm ceiling");
                    Debug.Log("NEON ENGINE STAGE vehicle=" + ids[vehicle] + " stage=" + stage +
                        " peakNm=" + car.RegularPeakTorqueNm.ToString("F3", CultureInfo.InvariantCulture) +
                        " peakKw=" + car.RegularPeakPowerKw.ToString("F3", CultureInfo.InvariantCulture) +
                        " displayedPS=" + car.SimulatedPeakPowerPS(false).ToString("F3", CultureInfo.InvariantCulture));
                }
                // Independent mixed fixtures: legacy-only, workshop-only and
                // unequal parts. They must interpolate a budget, never multiply
                // already tuned torque by another legacy/workshop power factor.
                int[][] combinations = { new[] { 3, 0, 0, 0, 0 }, new[] { 0, 3, 3, 3, 3 }, new[] { 2, 3, 1, 2, 0 } };
                float[] expectedStages = { 1.666666667f, 1.333333333f, 1.968253968f };
                for (int mixed = 0; mixed < combinations.Length; mixed++)
                {
                    int[] value = combinations[mixed];
                    Array.Clear(levels, 0, levels.Length); Array.Clear(current, 0, current.Length);
                    levels[0] = value[0]; current[16] = value[1]; current[17] = value[2]; current[18] = value[3]; current[24] = value[4];
                    float expectedStage = expectedStages[mixed];
                    Check(Mathf.Abs(car.EngineTuningStage - expectedStage) < .0001f, ids[vehicle] + ": mixed engine budget mismatch");
                    float expectedNm = Mathf.Lerp(torque[vehicle][1], torque[vehicle][2], expectedStage - 1f);
                    float expectedKw = Mathf.Lerp(power[vehicle][1], power[vehicle][2], expectedStage - 1f);
                    ValidateEngineCurve(car, ids[vehicle], expectedStage, expectedNm, expectedKw,
                        torquePeakRpm[vehicle], powerPeakRpm[vehicle]);
                }
                foreach (int invalid in new[] { -100, 100 })
                {
                    levels[0] = current[16] = current[17] = current[18] = current[24] = invalid;
                    int boundary = invalid < 0 ? 0 : 3;
                    Check(Mathf.Abs(car.EngineTuningStage - boundary) < .0001f &&
                        Mathf.Abs(car.RegularPeakTorqueNm - torque[vehicle][boundary]) < .01f &&
                        Mathf.Abs(car.RegularPeakPowerKw - power[vehicle][boundary]) < .01f,
                        ids[vehicle] + ": malformed upgrade values escaped profile bounds");
                }
            }
            ValidateAdditiveNitroAndWheelTorque(selection, workshop, current);
        }
        finally
        {
            Array.Copy(originalLevels, levels, levels.Length);
            Set(workshop, "current", originalCurrent);
            if (created) UnityEngine.Object.Destroy(workshop);
        }
    }

    private static void ValidateEngineCurve(PrototypeCarController car, string id, float stage,
        float expectedNm, float expectedKw, float torquePeakRpm, float powerPeakRpm)
    {
        Check(Mathf.Abs(car.RegularPeakTorqueNm - expectedNm) < .02f &&
            Mathf.Abs(car.RegularPeakPowerKw - expectedKw) < .02f, id + ": incorrect per-vehicle stage anchors");
        float observedPeakKw = 0f;
        for (int sample = 0; sample <= 400; sample++)
        {
            float rpm = car.MaxEngineRpm * sample / 400f;
            float nm = (float)Call(car, "RegularEngineTorqueNm", rpm);
            float kw = nm * rpm * (2f * Mathf.PI / 60f) / 1000f;
            Check(!float.IsNaN(nm) && !float.IsInfinity(nm) && nm >= 0f && nm <= expectedNm + .02f,
                id + ": regular crank torque outside profile bound at stage " + stage + ", rpm=" + rpm);
            Check(kw <= expectedKw + .02f, id + ": P=T*omega exceeded the stage power ceiling");
            observedPeakKw = Mathf.Max(observedPeakKw, kw);
        }
        float torqueAtAnchor = (float)Call(car, "RegularEngineTorqueNm", torquePeakRpm);
        float powerAtAnchor = (float)Call(car, "RegularEngineTorqueNm", powerPeakRpm) * powerPeakRpm * (2f * Mathf.PI / 60f) / 1000f;
        // Published torque/power RPM anchors are rounded: 550 Nm at exactly
        // 5500 rpm is 316.78 kW, while the F82 reaches its 317 kW just above it.
        // Validate the actual reachable peak across the curve, not two mutually
        // inconsistent rounded numbers at one exact RPM.
        observedPeakKw = Mathf.Max(observedPeakKw, powerAtAnchor);
        Check(Mathf.Abs(torqueAtAnchor - expectedNm) < .1f && Mathf.Abs(observedPeakKw - expectedKw) < 1f,
            id + ": curve cannot attain its game-stage Nm/kW peaks");
        float displayKw = car.SimulatedPeakPowerPS(false) * 735.49875f / 1000f;
        // Display samples only 200 RPM positions; allow its known numerical
        // resolution, not an extra tuning multiplier or a different power model.
        Check(Mathf.Abs(displayKw - observedPeakKw) <= Mathf.Max(1f, expectedKw * .006f),
            id + ": power display disagrees with the actual bounded torque curve");
    }

    private static void ValidateAdditiveNitroAndWheelTorque(VillaVehicleSelection selection,
        NeonTuningProfile workshop, int[] current)
    {
        var go = new GameObject("TEMP bounded engine torque commands");
        try
        {
            var body = go.AddComponent<Rigidbody>();
            var car = go.AddComponent<PrototypeCarController>(); car.enabled = false;
            var tuning = go.GetComponent<VehicleTuning>(); var nitro = go.GetComponent<VehicleNitro>(); nitro.enabled = false;
            Check(Mathf.Abs(nitro.baseTorqueBonus - .60f) < .001f && Mathf.Abs(nitro.torqueBonusPerLevel - .20f) < .001f,
                "Nitro defaults do not provide the stronger standard boost and distinct upgrade stages");
            var assist = go.GetComponent<VehicleAssistSystem>();
            assist.SetMode(VehicleAssistSystem.DriveMode.Off);
            // Read the deliberately inactive selector/workshop fixture without
            // invoking their model loading, visual updates or save operations.
            Set(car, "vehicleSelection", selection); Set(car, "workshopProfile", workshop);
            Set(tuning, "vehicleSelection", selection);
            var levels = (int[])typeof(VehicleTuning).GetField("levels", Private).GetValue(tuning);
            var left = new GameObject("TEMP bounded rear left").AddComponent<WheelCollider>(); left.transform.SetParent(go.transform, false);
            var right = new GameObject("TEMP bounded rear right").AddComponent<WheelCollider>(); right.transform.SetParent(go.transform, false);
            left.radius = right.radius = .35f;
            car.wheels = new[] {
                new PrototypeCarController.Wheel { collider = left, driven = true },
                new PrototypeCarController.Wheel { collider = right, driven = true }
            };
            string[] ids = { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" };
            int[] gears = { 6, 9, 6, 8 };
            float[] firstRatios = { 4.055f, 5.350f, 4.110f, 5.000f };
            float[] axleRatios = { 3.846f, 3.06f, 3.462f, 3.154f };
            float[] stockPeakNm = { 400f, 700f, 550f, 650f };
            float[] maximumExtraNm = { 480f, 840f, 660f, 780f };
            for (int vehicle = 0; vehicle < ids.Length; vehicle++)
            {
                Set(selection, "activeId", ids[vehicle]);
                Set(tuning, "gearCountVehicleId", ids[vehicle]); Set(tuning, "gearCount", gears[vehicle]);
                Set(tuning, "nitroVehicleId", ids[vehicle]); Set(tuning, "vehicleNitroLevel", 3);
                Array.Clear(levels, 0, levels.Length); Array.Clear(current, 0, current.Length);
                levels[0] = current[16] = current[17] = current[18] = current[24] = 3;
                car.EngineRunning = true; Set(car, "manualTransmission", true); Set(car, "displayGear", 1); Set(car, "displayReverse", false);
                Set(car, "braking", false); Set(car, "handbraking", false); Set(car, "shiftTimeRemaining", 0f);
                Set(car, "launchClutchArmed", false); Set(car, "throttle", 1f); Set(car, "driveInput", 1f);
                Set(car, "hasFilteredDrivenWheelRpm", false);
                body.linearVelocity = Vector3.forward * (20f / 3.6f);
                nitro.baseTorqueBonus = .60f; nitro.torqueBonusPerLevel = .20f;
                Call(nitro, "UpdateBoost", false, 1f);
                for (int step = 0; step < LogicStepsForDuration(2.4f); step++) Call(car, "FixedUpdate");
                float regularNm = (float)Call(car, "RegularEngineTorqueNm", car.EngineRpm);
                float mechanicalFactor = firstRatios[vehicle] * axleRatios[vehicle] * .82f;
                Check(Mathf.Abs(car.CurrentEngineTorqueNm - regularNm) < .1f,
                    ids[vehicle] + ": crank telemetry reapplied an upgrade multiplier");
                Check(Mathf.Abs(left.motorTorque + right.motorTorque - regularNm * mechanicalFactor) < 2f,
                    ids[vehicle] + ": wheel command does not equal crank torque times mechanical ratios and efficiency");
                Check(left.motorTorque > 1000f && right.motorTorque > 1000f,
                    ids[vehicle] + ": crank profile limit was incorrectly imposed as a wheel-torque cap");
                float previousObservedBonus = 0f;
                // Check each purchased stage before the extreme request; a
                // shared low cap must not collapse all upgrades to one output.
                for (int sample = 0; sample < 5; sample++)
                {
                    int nitroLevel = Mathf.Min(sample, 3);
                    float rawBonus = sample == 4 ? 100f : .60f;
                    Set(tuning, "vehicleNitroLevel", nitroLevel);
                    nitro.baseTorqueBonus = rawBonus;
                    Call(nitro, "UpdateBoost", true, .1f);
                    Check(nitro.IsBoosting, ids[vehicle] + ": nitro fixture could not activate in first gear");
                    for (int step = 0; step < LogicStepsForDuration(2.4f); step++) Call(car, "FixedUpdate");
                    regularNm = (float)Call(car, "RegularEngineTorqueNm", car.EngineRpm);
                    float stockNm = (float)Call(car, "StockEngineTorqueNm", car.EngineRpm);
                    float budgetRatio = maximumExtraNm[vehicle] / stockPeakNm[vehicle];
                    float extra = stockNm * Mathf.Min(rawBonus + nitroLevel * .20f, budgetRatio);
                    Check(Mathf.Abs(car.CurrentEngineTorqueNm - regularNm - extra) < .1f &&
                        car.CurrentEngineTorqueNm <= car.RegularPeakTorqueNm + maximumExtraNm[vehicle] + .1f,
                        ids[vehicle] + ": nitro was multiplied twice or escaped its additive crank budget");
                    float observedBonus = (car.CurrentEngineTorqueNm - regularNm) / Mathf.Max(1f, stockNm);
                    if (sample < 4)
                    {
                        Check(observedBonus > previousObservedBonus + .15f,
                            ids[vehicle] + ": nitro level " + nitroLevel + " did not add a distinct stronger torque stage");
                        previousObservedBonus = observedBonus;
                    }
                    else Check(Mathf.Abs(observedBonus - budgetRatio) < .001f,
                        ids[vehicle] + ": extreme nitro request did not stop at its additive crank budget");
                    Check(Mathf.Abs(left.motorTorque + right.motorTorque - (regularNm + extra) * mechanicalFactor) < 2f,
                        ids[vehicle] + ": nitro was not converted through the same gearbox exactly once");
                }
                Set(car, "displayGear", 0); Call(nitro, "UpdateBoost", true, .1f);
                Check(!nitro.IsBoosting, ids[vehicle] + ": nitro activated in manual neutral");
                Set(car, "displayGear", 1); Set(car, "displayReverse", true); Call(nitro, "UpdateBoost", true, .1f);
                Check(!nitro.IsBoosting, ids[vehicle] + ": nitro activated in manual reverse");
                Set(car, "displayReverse", false); Set(car, "throttle", 0f); Set(car, "driveInput", 0f);
                for (int step = 0; step < LogicStepsForDuration(2.4f); step++) Call(car, "FixedUpdate");
                float expectedBrake = -(float)Call(car, "StockEngineTorqueNm", car.EngineRpm) * mechanicalFactor * car.engineBraking;
                Check(Mathf.Abs(left.motorTorque + right.motorTorque - expectedBrake) < 2f,
                    ids[vehicle] + ": maximum engine tuning incorrectly multiplied engine braking");
            }
        }
        finally { UnityEngine.Object.Destroy(go); }
    }

    private static void ValidateGearCounts(PrototypeCarController car, VehicleTuning tuning, VillaVehicleSelection selection)
    {
        const string prefix = "NeonDistrict.VehicleTuning.GearCount.";
        string[] ids = { "bmw_m4_f82", "bmw_m4_g82" };
        bool[] existed = new bool[ids.Length];
        int[] original = new int[ids.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            existed[i] = PlayerPrefs.HasKey(prefix + ids[i]);
            original[i] = PlayerPrefs.GetInt(prefix + ids[i], 0);
        }
        try
        {
            foreach (string id in ids) PlayerPrefs.DeleteKey(prefix + id);
            Set(tuning, "gearCountVehicleId", null);
            Set(selection, "activeId", ids[0]);
            Check(tuning.GearCount == 6, "missing setting must default to six gears");
            tuning.SetGearCount(4);
            Check(PlayerPrefs.GetInt(prefix + ids[0], 0) == 4, "first car setting not saved");
            Set(selection, "activeId", ids[1]);
            Check(tuning.GearCount == 8, "second car should use its stock eight-speed default");
            tuning.SetGearCount(7);
            Check(PlayerPrefs.GetInt(prefix + ids[1], 0) == 7, "second car setting not saved");
            Set(selection, "activeId", ids[0]);
            Check(tuning.GearCount == 4, "first car setting not restored on vehicle change");
            Set(selection, "activeId", ids[1]);
            Check(tuning.GearCount == 7, "second car setting not restored on vehicle change");
            tuning.SetGearCount(99);
            Check(tuning.GearCount == VehicleTuning.MaxGearCount, "upper gear-count bound failed");
            tuning.SetGearCount(-1);
            Check(tuning.GearCount == VehicleTuning.MinGearCount, "lower gear-count bound failed");

            car.EngineRunning = true;
            Set(car, "throttle", 1f);
            Set(car, "braking", false);
            Set(car, "displayReverse", false);
            for (int count = VehicleTuning.MinGearCount; count <= VehicleTuning.MaxGearCount; count++)
            {
                tuning.SetGearCount(count);
                Check(car.GearCount == count, "controller did not use selected gear count");
                float previous = 0f;
                for (int gear = 1; gear <= count; gear++)
                {
                    float limit = (float)Call(car, "GearLimitKmh", gear);
                    Check(limit > previous, "geometric gear limits must increase for " + count + " gears");
                    previous = limit;
                    if (gear == count) continue;
                    Set(car, "manualTransmission", false);
                    Set(car, "displayGear", gear);
                    Set(car, "shiftTimeRemaining", 0f);
                    Set(car, "engineRpm", 850f);
                    if (gear != count - 1 || limit * .93f < tuning.MaxSpeedKmh * .95f)
                    {
                        Call(car, "UpdateDashboardDrivetrain", limit * .93f, false);
                        Check(car.GearLabel == gear.ToString(), "automatic shifted too early with " + count + " gears");
                    }
                    Set(car, "displayGear", gear); Set(car, "shiftTimeRemaining", 0f); Set(car, "engineRpm", 850f);
                    Call(car, "UpdateDashboardDrivetrain", limit * .98f, false);
                    Check(car.GearLabel == (gear + 1).ToString(), "automatic failed to shift with " + count + " gears");
                }
                Check(Mathf.Abs((float)Call(car, "GearLimitKmh", 1) - 60.242081f) < .15f && Mathf.Abs(previous - 470.641258f) < .15f, "resampling changed G82 endpoint ratios");
                Set(car, "displayGear", 1);
                Set(car, "manualTransmission", true);
                for (int shift = 0; shift < 10; shift++) { Set(car, "shiftTimeRemaining", 0f); Call(car, "ProcessShiftInput", false, true, false); }
                Check(car.GearLabel == count.ToString(), "manual shift exceeded selected gear count");
            }
            tuning.SetGearCount(3);
            Set(car, "displayGear", 8);
            Call(car, "UpdateDashboardDrivetrain", 0f, false);
            Check(car.GearLabel == "3", "gear was not clamped after changing to a shorter gearbox");
        }
        finally
        {
            for (int i = 0; i < ids.Length; i++)
            {
                if (existed[i]) PlayerPrefs.SetInt(prefix + ids[i], original[i]);
                else PlayerPrefs.DeleteKey(prefix + ids[i]);
            }
            PlayerPrefs.Save();
        }
    }
}
#endif

