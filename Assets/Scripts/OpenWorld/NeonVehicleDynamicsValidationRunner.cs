#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Invoked by NeonNitroAccelerationValidation.RunDynamics, with its isolated
// preferences and original open-world scene. All poses are test setup only.
[DefaultExecutionOrder(10000)]
public sealed class NeonVehicleDynamicsValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly List<string> ids = new List<string>();
    private PrototypeCarController car;
    private Rigidbody body;
    private VillaVehicleSelection selection;
    private VehicleAssistSystem assist;
    private FieldInfo throttle, steering, brake, handbrake, gear, reverse, manual, shift, drive;
    private MethodInfo applyModel;
    private enum Stage { Settle, Accelerate, Brake, LaneAccelerate, LaneChange, DriftAccelerate, Drift, Catch, PowerAccelerate, PowerSlide, PowerCatch, Fast, Done }
    private Stage stage;
    private int vehicle;
    private float stageStart, runStart, brakeStartZ, peakLongSlip, peakSideSlip, peakYaw, maxSpeed, peakAcceleration;
    private float previousSpeed, driftEndYaw;
    private bool sawRoad;
    private double wallStart;
    private float nextTelemetry;
    private bool fastOnly, laneOnly, noAbsPass;
    private float laneStartX;
    private bool laneStayedOnRoad;

    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        assist = car != null ? car.GetComponent<VehicleAssistSystem>() : null;
        Type t = typeof(PrototypeCarController);
        throttle = t.GetField("throttle", Private); steering = t.GetField("steering", Private);
        brake = t.GetField("braking", Private); handbrake = t.GetField("handbraking", Private);
        gear = t.GetField("displayGear", Private); reverse = t.GetField("displayReverse", Private);
        manual = t.GetField("manualTransmission", Private); shift = t.GetField("shiftTimeRemaining", Private);
        drive = t.GetField("driveInput", Private);
        applyModel = typeof(VillaVehicleSelection).GetMethod("ApplyModel", Private);
        if (car == null || body == null || selection == null || assist == null || throttle == null || steering == null ||
            brake == null || handbrake == null || gear == null || reverse == null || manual == null || shift == null || drive == null || applyModel == null)
        { Finish(false, "missing real vehicle or controller fields"); return; }
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        var resourcePath = typeof(VillaVehicleSelection).GetMethod("ResourcePath", BindingFlags.Static | BindingFlags.NonPublic);
        if (collection == null || resourcePath == null) { Finish(false, "vehicle inventory unavailable"); return; }
        foreach (string id in collection.OwnedVehicleIds)
            if (!string.IsNullOrEmpty(id) && !ids.Contains(id) &&
                (id == "bmw" || Resources.Load<GameObject>((string)resourcePath.Invoke(null, new object[] { id })) != null)) ids.Add(id);
        if (ids.Count == 0) { Finish(false, "no selectable vehicles in inventory"); return; }
        Debug.Log("PHYSICS21 INVENTORY: " + string.Join(",", ids));
        Time.timeScale = 3f;
        wallStart = Time.realtimeSinceStartupAsDouble;
        fastOnly = SessionState.GetBool("NeonVehicleDynamics.FastOnly", false);
        laneOnly = SessionState.GetBool("NeonVehicleDynamics.LaneOnly", false);
        SessionState.SetBool("NeonVehicleDynamics.LaneOnly", false);
        if (fastOnly) { SessionState.SetBool("NeonVehicleDynamics.FastOnly", false); BeginSpecial(Stage.Fast); }
        else if (laneOnly) BeginSpecial(Stage.LaneAccelerate);
        else BeginVehicle();
    }

    private void BeginVehicle()
    {
        if (!(bool)applyModel.Invoke(selection, new object[] { ids[vehicle] }))
        { Finish(false, "model unavailable: " + ids[vehicle]); return; }
        ResetPose();
        stage = Stage.Settle; stageStart = Time.time;
    }

    private void ResetPose()
    {
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, .8f, 200f); body.rotation = Quaternion.identity;
        Physics.SyncTransforms();
        car.EngineRunning = true; car.ClearDriverInput();
        gear.SetValue(car, 1); reverse.SetValue(car, false); manual.SetValue(car, false); shift.SetValue(car, 0f); drive.SetValue(car, 0f);
        assist.SetMode(VehicleAssistSystem.DriveMode.Normal);
        var factors = (Dictionary<WheelCollider, float>)typeof(VehicleAssistSystem).GetField("tractionFactors", Private).GetValue(assist);
        foreach (var wheel in car.wheels) if (wheel != null && wheel.collider != null && factors.ContainsKey(wheel.collider)) factors[wheel.collider] = 1f;
        peakLongSlip = peakSideSlip = peakYaw = maxSpeed = peakAcceleration = 0f;
        previousSpeed = 0f; sawRoad = false;
    }

    private void FixedUpdate()
    {
        if (stage == Stage.Done || car == null) return;
        float speed = car.SpeedKmh;
        maxSpeed = Mathf.Max(maxSpeed, speed);
        peakAcceleration = Mathf.Max(peakAcceleration, Mathf.Abs(speed - previousSpeed) / 3.6f / Time.fixedDeltaTime);
        previousSpeed = speed;
        peakYaw = Mathf.Max(peakYaw, Mathf.Abs(Vector3.Dot(body.angularVelocity, transformUp())));
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out WheelHit hit))
            {
                sawRoad |= hit.collider != null && hit.collider.name.IndexOf("road", StringComparison.OrdinalIgnoreCase) >= 0;
                peakLongSlip = Mathf.Max(peakLongSlip, Mathf.Abs(hit.forwardSlip));
                peakSideSlip = Mathf.Max(peakSideSlip, Mathf.Abs(hit.sidewaysSlip));
            }
        if (body.position.y < -3f || Time.realtimeSinceStartupAsDouble - wallStart > 240)
        { Finish(false, "vehicle fell or test timed out at stage " + stage); return; }
        switch (stage)
        {
            case Stage.Settle:
                if (Time.time - stageStart < 3f) break;
                if (speed > .5f || !sawRoad) { Finish(false, "invalid stationary road start for " + ids[vehicle]); return; }
                stage = Stage.Accelerate; runStart = Time.fixedTime; peakLongSlip = peakSideSlip = peakYaw = peakAcceleration = 0f;
                break;
            case Stage.Accelerate:
                if (speed >= 100f)
                {
                    Debug.Log($"PHYSICS2 VEHICLE ACCEL: id={ids[vehicle]} mass={body.mass:F0}kg 0-100={Time.fixedTime-runStart:F2}s rpm={car.EngineRpm:F0} gear={car.GearLabel} maxLongSlip={peakLongSlip:F2} maxSideSlip={peakSideSlip:F2} maxYaw={peakYaw:F2} peakAccel={peakAcceleration:F2}m/s2");
                    stage = Stage.Brake; stageStart = Time.fixedTime; brakeStartZ = body.position.z;
                    peakLongSlip = peakSideSlip = peakYaw = peakAcceleration = 0f;
                }
                else if (Time.fixedTime - runStart > 45f) { Finish(false, "100 km/h not reached: " + ids[vehicle]); return; }
                break;
            case Stage.Brake:
                if (speed <= 1f)
                {
                    Debug.Log($"PHYSICS2 VEHICLE BRAKE: id={ids[vehicle]} 100-1={body.position.z-brakeStartZ:F2}m time={Time.fixedTime-stageStart:F2}s maxLongSlip={peakLongSlip:F2} maxSideSlip={peakSideSlip:F2} maxYaw={peakYaw:F2} peakDecel={peakAcceleration:F2}m/s2 abs={car.absEnabled}");
                    if (noAbsPass)
                    {
                        car.absEnabled = true;
                        vehicle = 0; BeginSpecial(Stage.LaneAccelerate);
                    }
                    else if (++vehicle < ids.Count) BeginVehicle();
                    else
                    {
                        // Repeat the same BMW braking run with ABS disabled.
                        noAbsPass = true; vehicle = 0; car.absEnabled = false; BeginVehicle();
                    }
                }
                else if (Time.fixedTime - stageStart > 20f) { Finish(false, "braking timeout: " + ids[vehicle]); return; }
                break;
            case Stage.LaneAccelerate:
                if (Time.time - stageStart < 3f) break;
                if (speed >= 150f) { laneStartX = body.position.x; laneStayedOnRoad = true; stage = Stage.LaneChange; stageStart = Time.fixedTime; peakSideSlip = peakYaw = 0f; }
                else if (Time.time - stageStart > 70f) { Finish(false, "lane-change approach did not reach 150 km/h"); return; }
                break;
            case Stage.LaneChange:
                if (Mathf.Abs(body.position.x) > 6f) laneStayedOnRoad = false;
                if (Time.fixedTime - stageStart >= 3f)
                {
                    Debug.Log($"PHYSICS2 LANE CHANGE: speed={speed:F1}kmh lateral={body.position.x-laneStartX:F2}m heading={Mathf.DeltaAngle(0f, body.rotation.eulerAngles.y):F1}deg peakSideSlip={peakSideSlip:F2} peakYaw={peakYaw:F2}rad/s stayedInRoadCorridor={laneStayedOnRoad}; scripted steering to a 3.5m offset");
                    if (laneOnly) { Finish(true, "150 km/h steering manoeuvre observed"); return; }
                    BeginSpecial(Stage.DriftAccelerate);
                }
                break;
            case Stage.DriftAccelerate:
                if (Time.time - stageStart < 3f) break;
                if (speed >= 55f) { stage = Stage.Drift; stageStart = Time.fixedTime; peakSideSlip = peakYaw = 0f; }
                else if (Time.time - stageStart > 35f) { Finish(false, "drift approach timed out"); return; }
                break;
            case Stage.Drift:
                if (Time.fixedTime - stageStart >= 1f)
                { driftEndYaw = Vector3.Dot(body.angularVelocity, transformUp()); stage = Stage.Catch; stageStart = Time.fixedTime; }
                break;
            case Stage.Catch:
                if (Time.fixedTime - stageStart >= 2f)
                {
                    Debug.Log($"PHYSICS2 HANDBRAKE: speed={speed:F1}kmh peakSideSlip={peakSideSlip:F2} peakYaw={peakYaw:F2}rad/s yawAtRelease={driftEndYaw:F2} yawAfterCatch={Vector3.Dot(body.angularVelocity, transformUp()):F2}rad/s; scripted countersteer, no subjective assessment");
                    BeginSpecial(Stage.PowerAccelerate);
                    assist.SetMode(VehicleAssistSystem.DriveMode.Off); // ESP/TCS off for the power-slide observation.
                }
                break;
            case Stage.PowerAccelerate:
                if (Time.time - stageStart < 3f) break;
                if (speed >= 55f) { stage = Stage.PowerSlide; stageStart = Time.fixedTime; peakSideSlip = peakLongSlip = peakYaw = 0f; }
                else if (Time.time - stageStart > 35f) { Finish(false, "power-slide approach timed out"); return; }
                break;
            case Stage.PowerSlide:
                if (Time.fixedTime - stageStart >= 1f)
                { driftEndYaw = Vector3.Dot(body.angularVelocity, transformUp()); stage = Stage.PowerCatch; stageStart = Time.fixedTime; }
                break;
            case Stage.PowerCatch:
                if (Time.fixedTime - stageStart >= 2f)
                {
                    Debug.Log($"PHYSICS2 POWER SLIDE: speed={speed:F1}kmh peakLongSlip={peakLongSlip:F2} peakSideSlip={peakSideSlip:F2} peakYaw={peakYaw:F2}rad/s yawAtRelease={driftEndYaw:F2} yawAfterCatch={Vector3.Dot(body.angularVelocity, transformUp()):F2}rad/s; full throttle and scripted countersteer, assists off");
                    BeginSpecial(Stage.Fast);
                }
                break;
            case Stage.Fast:
                if (Time.time - stageStart < 3f) break;
                if (Time.time >= nextTelemetry)
                {
                    nextTelemetry = Time.time + 10f;
                    foreach (var w in car.wheels) if (w != null && w.driven && w.collider != null && w.collider.GetGroundHit(out WheelHit h))
                    { Debug.Log($"PHYSICS2 FAST TELEMETRY speed={speed:F1} rpm={car.EngineRpm:F0} gear={car.GearLabel} wheelrpm={w.collider.rpm:F0} slip={h.forwardSlip:F2} torque={w.collider.motorTorque:F0} tcs={assist.TcsIntervention:F2} limiter={car.IsRevLimiterActive}"); break; }
                }
                if (speed >= 250f || Time.time - stageStart > 90f || body.position.z > 4700f || Mathf.Abs(body.position.x) > 12f)
                {
                    Debug.Log($"PHYSICS2 HIGH SPEED: peak={maxSpeed:F1}kmh elapsed={Time.time-stageStart-3f:F1}s position={body.position} maxLongSlip={peakLongSlip:F2} maxSideSlip={peakSideSlip:F2} maxYaw={peakYaw:F2}rad/s; 250kmh reached={speed>=250f}; scripted steering");
                    Finish(true, fastOnly ? "high-speed observation completed" : "vehicle acceleration/braking, ABS comparison, lane change, slide observations and high-speed observation completed");
                }
                break;
        }
    }

    private Vector3 transformUp() => car.transform.up;
    private void BeginSpecial(Stage next)
    {
        if (!(bool)applyModel.Invoke(selection, new object[] { ids[0] })) { Finish(false, "BMW unavailable"); return; }
        ResetPose(); stage = next; stageStart = Time.time;
    }
    private void LateUpdate()
    {
        if (stage == Stage.Done || car == null) return;
        bool settling = stage == Stage.Settle || ((stage == Stage.DriftAccelerate || stage == Stage.PowerAccelerate || stage == Stage.LaneAccelerate || stage == Stage.Fast) && Time.time-stageStart < 3f);
        float gas = settling || stage == Stage.Brake || stage == Stage.Catch || stage == Stage.PowerCatch ? 0f : 1f;
        bool braking = settling || stage == Stage.Brake;
        float heading = Mathf.DeltaAngle(0f, body.rotation.eulerAngles.y);
        float turn = Mathf.Clamp(-.035f * body.position.x - .012f * heading - .015f * body.linearVelocity.x, -.35f, .35f);
        bool hb = stage == Stage.Drift;
        if (hb || stage == Stage.PowerSlide) turn = .8f;
        if (stage == Stage.Catch || stage == Stage.PowerCatch) turn = Mathf.Clamp(-Vector3.Dot(body.angularVelocity, transformUp()) * 1.5f, -1f, 1f);
        if (stage == Stage.LaneChange)
        {
            turn = Mathf.Clamp(.08f * (3.5f - (body.position.x - laneStartX)) - .025f * heading - .04f * body.linearVelocity.x, -.35f, .35f);
        }
        throttle.SetValue(car, gas); steering.SetValue(car, turn); brake.SetValue(car, braking); handbrake.SetValue(car, hb);
    }
    private void Finish(bool pass, string message)
    {
        if (stage == Stage.Done) return;
        stage = Stage.Done;
        if (pass) Debug.Log("PHYSICS2 DYNAMICS PASS: " + message);
        else Debug.LogError("PHYSICS2 DYNAMICS FAIL: " + message);
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
