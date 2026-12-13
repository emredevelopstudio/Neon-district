#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// KeyCodes -> normal binding resolution -> normal Controller.Update -> real
// FixedUpdate/WheelCollider simulation. No gearbox fields or shift methods are
// set/invoked by this fixture. Only initial setup may position the body.
[InitializeOnLoad]
public static class NeonPhysics31InputValidation
{
    private const string Pending = "NeonPhysics31InputValidation.Pending";
    static NeonPhysics31InputValidation() { EditorApplication.playModeStateChanged += OnPlayMode; }
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("PHYSICS31 INPUT FAIL: leave Playmode first"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, false);
        NeonNitroAccelerationValidation.RunInteractive();
        if (!EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("PHYSICS31 INPUT FAIL: isolated bootstrap refused"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, true);
    }
    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        { SessionState.SetBool(Pending, false); NeonInputBindings.EndValidationInput(); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
        SessionState.SetBool(Pending, false);
        new GameObject("TEMP physics31 keyboard-path validation").AddComponent<NeonPhysics31InputRunner>();
    }
}

public sealed class NeonPhysics31InputRunner : MonoBehaviour
{
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const float PadY = 500f;
    private PrototypeCarController car;
    private Rigidbody body;
    private VehicleTuning tuning;
    private NeonTuningProfile workshop;
    private VehicleAssistSystem assist;
    private VillaVehicleSelection selection;
    private NeonBakedWorldStreamer streamer;
    private GameObject pad;
    private Collider padCollider;
    private StreamWriter csv;
    private string vehicle, phase = "setup", requestedKeys = "none";
    private int level, completed, physicsSteps;
    private bool done, settingsCaptured, sampledNegativeTorque, sampledPositiveTorque;
    private float originalTimeScale;
    private int originalFrameRate;
    private double began;

    private IEnumerator Start()
    {
        // Flatten nested fixture iterators so every assertion is caught and the
        // batch Editor always exits with failure instead of silently hanging.
        var stack = new Stack<IEnumerator>();
        stack.Push(RunSuite());
        while (stack.Count != 0 && !done)
        {
            object wait = null;
            bool advanced = false;
            Exception failure = null;
            try
            {
                IEnumerator current = stack.Peek();
                advanced = current.MoveNext();
                if (advanced) wait = current.Current;
                else { (current as IDisposable)?.Dispose(); stack.Pop(); }
            }
            catch (Exception exception) { failure = exception; }
            if (failure != null) { Finish(false, failure.ToString()); yield break; }
            if (!advanced) continue;
            if (wait is IEnumerator nested) { stack.Push(nested); continue; }
            yield return wait;
        }
        if (!done) Finish(true, completed + " vehicle/tuning input cases completed; real key binding path, not OS key events");
    }

    private IEnumerator RunSuite()
    {
        yield return null; yield return null;
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "temporary preferences not isolated");
        car = FindFirstObjectByType<PrototypeCarController>();
        Check(car != null, "controller missing");
        body = car.GetComponent<Rigidbody>(); tuning = car.GetComponent<VehicleTuning>();
        workshop = car.GetComponent<NeonTuningProfile>(); assist = car.GetComponent<VehicleAssistSystem>();
        selection = car.GetComponent<VillaVehicleSelection>(); streamer = FindFirstObjectByType<NeonBakedWorldStreamer>();
        Check(body != null && tuning != null && workshop != null && assist != null && selection != null, "vehicle components missing");
        Check(car.enabled && !body.isKinematic && !NeonPauseMenu.IsPaused && Time.timeScale > 0f, "driving suspended or paused");
        var villa = car.GetComponent<VillaGarageTransition>();
        var walker = car.GetComponent<GarageFirstPerson>();
        var lift = car.GetComponent<GarageWorkshopInteractions>();
        Check((villa == null || !villa.InVilla) && (walker == null || !walker.IsOnFoot) &&
              (lift == null || !lift.LiftRaised) && !tuning.ShopOpen, "vehicle is inside a protected garage interaction");
        Check(NeonInputBindings.Key(NeonInputBindings.Action.ShiftUp) == KeyCode.LeftShift &&
              NeonInputBindings.Key(NeonInputBindings.Action.ShiftDown) == KeyCode.LeftControl &&
              NeonInputBindings.Key(NeonInputBindings.Action.DriveForward) == KeyCode.W, "isolated default key bindings differ");
        originalTimeScale = Time.timeScale; originalFrameRate = Application.targetFrameRate; settingsCaptured = true;
        Time.timeScale = 1f; Application.targetFrameRate = 60;
        began = Time.realtimeSinceStartupAsDouble;
        OpenCsv(); CreatePad(); NeonInputBindings.BeginValidationInput();
        string[] args = Environment.GetCommandLineArgs();
        string onlyVehicle = Argument(args, "-physics31-input-vehicle", null);
        string tuningSelection = Argument(args, "-physics31-input-tuning", "both");
        Check(tuningSelection == "both" || tuningSelection == "stock" || tuningSelection == "max", "invalid input tuning selection");
        string[] ids = { "bmw_m4_f82", "bmw", "c63_coupe", "bmw_m4_g82" };
        Check(onlyVehicle == null || Array.IndexOf(ids, onlyVehicle) >= 0, "invalid input vehicle selection");
        Debug.Log("PHYSICS31 INPUT START: unchanged Controller.Update reads key backend; fixedDt=" + F(Time.fixedDeltaTime) +
                  "; timeScale=1; target Updates/s=60; no gearbox field injection; initial pose only; CSV=" + csvPath);
        foreach (string id in ids)
        {
            if (onlyVehicle != null && onlyVehicle != id) continue;
            foreach (int stage in new[] { 0, 3 })
            {
                if ((stage == 0 && tuningSelection == "max") || (stage == 3 && tuningSelection == "stock")) continue;
                vehicle = id; level = stage;
                yield return SetupCase();
                yield return RunCase();
                completed++;
            }
        }
        Check(completed > 0, "no input cases selected");
    }

    private IEnumerator SetupCase()
    {
        Phase("setup"); Keys();
        MethodInfo select = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private, null, new[] { typeof(string), typeof(bool) }, null);
        Check(select != null && (bool)select.Invoke(selection, new object[] { vehicle, false }), "model selection failed");
        yield return null; yield return null; yield return null;
        Check(selection.ActiveVehicleId == vehicle && workshop.VehicleId == vehicle, "selected profile not applied");
        foreach (VehicleTuning.Upgrade upgrade in Enum.GetValues(typeof(VehicleTuning.Upgrade))) tuning.SetUpgradeLevel(upgrade, level);
        int stockGears = vehicle == "c63_coupe" ? 9 : vehicle == "bmw_m4_g82" ? 8 : 6;
        tuning.SetGearCount(stockGears);
        workshop.BeginPreview();
        workshop.SetPreviewLevel(9, 0); // Same height in both cases; not a lowest-ride-height stress test.
        for (int index = 16; index <= 24; index++) workshop.SetPreviewLevel(index, level);
        workshop.Commit();
        yield return null; yield return null;
        Check(tuning.EngineLevel == level && tuning.TransmissionLevel == level && tuning.TireLevel == level &&
              tuning.NitroLevel == level && tuning.GearCount == stockGears, "global tuning mismatch");
        for (int index = 16; index <= 24; index++) Check(workshop.GetLevel(index) == level, "workshop tuning mismatch at " + index);
        Check(workshop.GetLevel(9) == 0, "ride height changed");
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Sport);
        assist.SetMode(VehicleAssistSystem.DriveMode.Normal);
        Check(assist.Mode == VehicleAssistSystem.DriveMode.Normal, "Normal assists unavailable");
        car.EngineRunning = true;
        // No pose, velocity or gear changes occur after this per-case setup.
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, PadY + .8f, 200f); body.rotation = Quaternion.identity;
        car.ClearDriverInput(); Physics.SyncTransforms();
        yield return new WaitForSeconds(3f);
        Check(!SafetyHeld() && GroundedWheels() == 4 && car.SpeedKmh < .5f, "vehicle did not settle on the isolated pad");
        // Previous case ends in automatic first; initial isolated scene also
        // starts there. Do not seed this state through a gearbox reset API.
        Check(car.GearLabel == "1" && !car.ManualTransmission, "initial first/automatic state was not reached naturally");
        Debug.Log("PHYSICS31 INPUT CASE vehicle=" + vehicle + " tuning=" + level + " gears=" + tuning.GearCount +
                  " massKg=" + F(body.mass) + " workshopPower=" + F(workshop.PowerMultiplier) + "; rideHeight=0; isolated prefs");
    }

    private IEnumerator RunCase()
    {
        Phase("manual_sequence");
        yield return Tap(KeyCode.LeftShift, "2");
        Check(car.ManualTransmission, "Shift did not enter manual mode");
        yield return Tap(KeyCode.RightShift, "3");
        yield return Tap(KeyCode.LeftControl, "2");
        yield return Tap(KeyCode.RightControl, "1");
        yield return Tap(KeyCode.LeftControl, "N");
        yield return Tap(KeyCode.RightControl, "R");
        Check(car.ManualTransmission, "manual state was replaced during sequential selection");
        // A held key is one edge, not repeated downshifts on every Update.
        Keys(KeyCode.LeftControl); yield return new WaitForSeconds(.3f);
        Check(car.GearLabel == "R", "held downshift changed R"); Keys(); yield return null;

        Phase("reverse_drive"); sampledNegativeTorque = false;
        Keys(KeyCode.W);
        yield return WaitForSpeed(-20f, "R", 12f);
        Check(sampledNegativeTorque && car.ThrottleInput > .9f && !car.BrakeInput,
              "R+W did not deliver negative driven moment with an open throttle and released brake");
        Debug.Log("PHYSICS31 INPUT OBSERVED reverse vehicle=" + vehicle + " tuning=" + level +
                  " speed=" + F(ForwardSpeed()) + " rpm=" + F(car.EngineRpm) + " rearMomentSum=" + F(DrivenMoment()) + " gear=" + car.GearLabel);
        Phase("reverse_brake"); Keys(KeyCode.S);
        yield return StopInGear("R");
        Check(car.BrakeInput, "S did not apply manual service braking");
        Keys(); yield return null;

        Phase("neutral_free_rev"); yield return Tap(KeyCode.LeftShift, "N");
        Keys(KeyCode.W); yield return new WaitForSeconds(.65f);
        Check(car.GearLabel == "N" && car.ManualTransmission && AbsDrivenMoment() < .05f && car.EngineRpm > 1600f,
              "N did not disconnect wheel drive while the actual W key revved the engine");
        Debug.Log("PHYSICS31 INPUT OBSERVED neutral vehicle=" + vehicle + " tuning=" + level +
                  " rpm=" + F(car.EngineRpm) + " absDrivenMoment=" + F(AbsDrivenMoment()));
        Keys(); yield return null;

        Phase("forward_again"); yield return Tap(KeyCode.RightShift, "1"); sampledPositiveTorque = false;
        Keys(KeyCode.W); yield return WaitForSpeed(35f, "1", 12f);
        Check(sampledPositiveTorque && !car.BrakeInput, "N->1+W did not restore positive drive");

        Phase("manual_brake_priority");
        Check(car.SpeedKmh > 30f, "W+S brake-priority setup too slow");
        Keys(KeyCode.W, KeyCode.S); yield return null; yield return new WaitForFixedUpdate();
        float serviceBrakeMoment = 0f;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null) serviceBrakeMoment += wheel.collider.brakeTorque;
        Check(car.BrakeInput && car.ManualTransmission && car.GearLabel == "1" &&
              AbsDrivenMoment() < .05f && serviceBrakeMoment > 1f,
              "held W suppressed S braking, retained propulsion or changed the manual gear");
        Debug.Log("PHYSICS31 INPUT OBSERVED W+S_brake_priority vehicle=" + vehicle + " tuning=" + level +
                  " speed=" + F(car.SpeedKmh) + " brakeMomentSum=" + F(serviceBrakeMoment) +
                  " absDrivenMoment=" + F(AbsDrivenMoment()) + " gear=" + car.GearLabel);

        Phase("moving_reverse_block");
        yield return Tap(KeyCode.LeftControl, "N");
        Check(car.SpeedKmh > 10f, "moving-R guard setup too slow");
        yield return Tap(KeyCode.RightControl, "N");
        Check(car.SpeedKmh > 8f && car.ManualTransmission && AbsDrivenMoment() < .05f,
              "R was engaged while moving or N still applied propulsion");
        Debug.Log("PHYSICS31 INPUT OBSERVED moving_R_block vehicle=" + vehicle + " tuning=" + level +
                  " speed=" + F(car.SpeedKmh) + " gear=" + car.GearLabel);
        Keys(KeyCode.S); yield return StopInGear("N"); Keys(); yield return null;
        yield return Tap(KeyCode.LeftControl, "R");
        yield return Tap(KeyCode.LeftShift, "N");
        yield return Tap(KeyCode.RightShift, "1");
        Phase("automatic_restore");
        Keys(KeyCode.U); yield return null; Keys(); yield return null;
        Check(!car.ManualTransmission && car.GearLabel == "1", "U did not restore automatic mode in first");
        yield return new WaitForSeconds(.3f);
        Check(car.GearLabel == "1" && GroundedWheels() == 4, "case ended in an unexpected drivetrain/contact state");
        Debug.Log("PHYSICS31 INPUT CASE PASS vehicle=" + vehicle + " tuning=" + level +
                  "; 3-2-1-N-R, R+W, S brake, W+S brake priority above 30 km/h, R-N-1, N free rev, moving R block, rapid/alternate key edges and automatic restoration");
    }

    private IEnumerator Tap(KeyCode key, string expectedGear)
    {
        double at = Time.realtimeSinceStartupAsDouble;
        Keys(key); yield return null;
        Check(car.GearLabel == expectedGear, "key " + key + " expected " + expectedGear + " but got " + car.GearLabel);
        Keys(); yield return null;
        Debug.Log("PHYSICS31 INPUT EDGE vehicle=" + vehicle + " tuning=" + level + " phase=" + phase +
                  " key=" + key + " gear=" + car.GearLabel + " cycleMs=" + F((float)((Time.realtimeSinceStartupAsDouble-at)*1000)));
    }
    private IEnumerator WaitForSpeed(float target, string gear, float timeout)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + timeout;
        while (target < 0f ? ForwardSpeed() > target : ForwardSpeed() < target)
        {
            Check(Time.realtimeSinceStartupAsDouble < deadline, "speed target not reached: " + target);
            Check(car.GearLabel == gear && car.ManualTransmission, "manual gear was overwritten during acceleration");
            Check(!SafetyHeld() && GroundedWheels() >= 3, "driving held or insufficient pad contacts");
            yield return new WaitForFixedUpdate();
        }
        Check(car.GearLabel == gear, "gear changed at target speed");
    }
    private IEnumerator StopInGear(string gear)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + 8f;
        do
        {
            yield return new WaitForFixedUpdate();
            Check(Time.realtimeSinceStartupAsDouble < deadline, "service brake did not stop vehicle");
            Check(car.GearLabel == gear && car.ManualTransmission, "braking auto-selected another manual gear");
        } while (car.SpeedKmh > .4f);
    }
    private void Keys(params KeyCode[] keys)
    {
        NeonInputBindings.SetValidationKeys(keys);
        requestedKeys = keys.Length == 0 ? "none" : string.Join("+", Array.ConvertAll(keys, key => key.ToString()));
    }
    private void Phase(string name) { phase = name; }
    private float ForwardSpeed() => Vector3.Dot(body.linearVelocity, car.transform.forward) * 3.6f;
    private bool SafetyHeld() => streamer != null && streamer.isActiveAndEnabled && streamer.SafetyHeld;
    private int GroundedWheels()
    {
        int count = 0;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out WheelHit hit) && hit.collider == padCollider) count++;
        return count;
    }
    private float DrivenMoment()
    {
        float moment = 0f;
        foreach (var wheel in car.wheels) if (wheel != null && wheel.driven && wheel.collider != null) moment += wheel.collider.motorTorque;
        return moment;
    }
    private float AbsDrivenMoment()
    {
        float moment = 0f;
        foreach (var wheel in car.wheels) if (wheel != null && wheel.driven && wheel.collider != null) moment += Mathf.Abs(wheel.collider.motorTorque);
        return moment;
    }
    private void FixedUpdate()
    {
        if (done || car == null || body == null || csv == null || vehicle == null) return;
        physicsSteps++;
        float driven = DrivenMoment();
        sampledNegativeTorque |= driven < -1f; sampledPositiveTorque |= driven > 1f;
        Vector3 velocity = car.transform.InverseTransformDirection(body.linearVelocity);
        float beta = Mathf.Atan2(velocity.x, Mathf.Max(.1f, Mathf.Abs(velocity.z))) * Mathf.Rad2Deg;
        foreach (var wheel in car.wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            var wc = wheel.collider; bool grounded = wc.GetGroundHit(out WheelHit hit);
            csv.WriteLine(string.Join(",", new[] { vehicle, level.ToString(C), phase, F(Time.fixedTime), Time.frameCount.ToString(C),
                physicsSteps.ToString(C), requestedKeys, car.GearLabel, car.ManualTransmission ? "1" : "0", F(car.ThrottleInput), car.BrakeInput ? "1" : "0",
                F(ForwardSpeed()), F(car.EngineRpm), wc.name, wheel.driven ? "1" : "0", grounded && hit.collider == padCollider ? "1" : "0",
                F(wc.rpm), F(wc.motorTorque), F(wc.brakeTorque), F(grounded ? hit.forwardSlip : 0f), F(grounded ? hit.sidewaysSlip : 0f),
                F(assist.TcsIntervention), F(beta) }));
        }
        if (phase != "setup" && (Mathf.Abs(body.position.x) > 35f || Mathf.Abs(body.position.z-200f) > 450f || body.position.y < PadY-2f))
            Finish(false, "vehicle left safe measurement volume");
    }
    private void Update()
    {
        if (done || !settingsCaptured) return;
        if (Time.realtimeSinceStartupAsDouble-began > 600f) Finish(false, "suite wall timeout");
        else if (NeonPauseMenu.IsPaused || !car.enabled || Time.timeScale <= 0f) Finish(false, "normal input path became suspended");
    }
    private string csvPath;
    private void OpenCsv()
    {
        string root = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Projektmaterial")) + Path.DirectorySeparatorChar;
        csvPath = Path.GetFullPath(Argument(Environment.GetCommandLineArgs(), "-physics31-input-out",
            Path.Combine(root, "Astra31-Eingabe-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", C) + ".csv")));
        Check(csvPath.StartsWith(root, StringComparison.OrdinalIgnoreCase), "CSV must remain under Projektmaterial");
        csv = new StreamWriter(new FileStream(csvPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
        csv.WriteLine("vehicle,tuning,phase,fixed_s,frame,physics_step,requested_keys,gear,manual,throttle,brake,signed_speed_kmh,engine_rpm,wheel,driven,pad_contact,wheel_rpm,motor_nm,brake_nm,forward_slip,side_slip,tcs,slip_angle_deg");
    }
    private void CreatePad()
    {
        var center = new Vector3(0f, PadY, 200f);
        Check(Physics.OverlapBox(center, new Vector3(45f, 8f, 505f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Length == 0,
              "isolated pad airspace contains a solid collider");
        pad = new GameObject("PHYSICS31 TEMP ROAD INPUT PAD");
        pad.transform.position = center + Vector3.down*.5f;
        var box = pad.AddComponent<BoxCollider>(); box.size = new Vector3(80f, 1f, 1000f); padCollider = box;
        Physics.SyncTransforms();
    }
    private static string Argument(string[] args, string flag, string fallback)
    {
        int index = Array.IndexOf(args, flag);
        if (index < 0) return fallback;
        Check(index == Array.LastIndexOf(args, flag) && index+1 < args.Length && !args[index+1].StartsWith("-", StringComparison.Ordinal), "invalid option " + flag);
        return args[index+1];
    }
    private static void Check(bool condition, string detail) { if (!condition) throw new InvalidOperationException(detail); }
    private static string F(float value) => value.ToString("F5", C);
    private void Finish(bool passed, string detail)
    {
        if (done) return;
        done = true; Cleanup();
        string message = "PHYSICS31 INPUT " + (passed ? "PASS " : "FAIL ") + detail + " vehicle=" + vehicle + " tuning=" + level + " phase=" + phase;
        if (passed) Debug.Log(message); else Debug.LogError(message);
        EditorApplication.Exit(passed ? 0 : 1);
    }
    private void Cleanup()
    {
        NeonInputBindings.EndValidationInput();
        if (csv != null) { csv.Flush(); csv.Dispose(); csv = null; }
        if (settingsCaptured) { Time.timeScale = originalTimeScale; Application.targetFrameRate = originalFrameRate; settingsCaptured = false; }
        if (pad != null) { Destroy(pad); pad = null; }
    }
    private void OnDestroy() { Cleanup(); }
}
#endif
