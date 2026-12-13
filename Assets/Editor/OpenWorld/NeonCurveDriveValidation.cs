#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Run without -quit: -executeMethod NeonCurveDriveValidation.Run
// The vehicle is teleported once to the curve start, then moved solely by the
// existing car controller, Rigidbody and WheelColliders with injected inputs.
[InitializeOnLoad]
public static class NeonCurveDriveValidation
{
    private const string RunningKey = "NeonCurveDriveRunning";
    private const string StartedKey = "NeonCurveDriveStarted";
    static NeonCurveDriveValidation()
    {
        EditorApplication.playModeStateChanged += StateChanged;
        EditorApplication.update += CheckEntry;
    }
    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        try { EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); }
        catch { SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false); NeonEditorTestPlayerPrefs.ClearMemory(); throw; }
        SessionState.SetBool(RunningKey, true);
        SessionState.SetFloat(StartedKey, (float)EditorApplication.timeSinceStartup);
        EditorApplication.isPlaying = true;
    }
    private static void CheckEntry()
    {
        if (SessionState.GetBool(RunningKey, false) && !EditorApplication.isPlaying &&
            EditorApplication.timeSinceStartup - SessionState.GetFloat(StartedKey, 0f) > 120)
        {
            Debug.LogError("NEON CURVE DRIVE FAIL: timed out entering Play mode");
            SessionState.SetBool(RunningKey, false);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
            EditorApplication.Exit(1);
        }
    }
    private static void StateChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(RunningKey, false)) return;
        SessionState.SetBool(RunningKey, false);
        new GameObject("NEON CURVE DRIVE TEST (transient)").AddComponent<NeonCurveDriver>();
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonCurveDriver : MonoBehaviour
{
    private const float CenterX = 1500f, CenterZ = 1500f, Radius = 500f;
    private const float GoalAngle = Mathf.PI * .5f;
    private PrototypeCarController car;
    private NeonWorldStreamer streamer;
    private Rigidbody body;
    private RigidbodyConstraints originalConstraints;
    private FieldInfo throttle, steering, brake, handbrake;
    private double start, nextLog;
    private bool active, done;
    private int frames, samples, missingRoad, fixedSteps, groundedSteps;
    private float maxDeviation, maxSpeed, maxAngle;

    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        streamer = FindFirstObjectByType<NeonWorldStreamer>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        var type = typeof(PrototypeCarController);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        throttle = type.GetField("throttle", flags); steering = type.GetField("steering", flags);
        brake = type.GetField("braking", flags); handbrake = type.GetField("handbraking", flags);
        start = Time.realtimeSinceStartupAsDouble;
        if (car == null || body == null || streamer == null || !streamer.enabled ||
            throttle == null || steering == null || brake == null || handbrake == null)
        { Finish(false, "missing vehicle, active procedural streamer, or controller inputs"); return; }
        originalConstraints = body.constraints;
        body.constraints = RigidbodyConstraints.FreezeAll;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(1500f, .8f, 1000f);
        body.rotation = Quaternion.Euler(0, -90f, 0);
        Physics.SyncTransforms();
        Debug.Log("NEON CURVE DRIVE START: one setup teleport to (1500,0.8,1000), heading west; waiting for streamed colliders. After release: actual wheel physics with injected controller input; not a keyboard or continuous garage-to-curve drive.");
    }

    private void LateUpdate()
    {
        if (done || body == null) return;
        double now = Time.realtimeSinceStartupAsDouble;
        if (!active)
        {
            SetControls(0f, 0f, true);
            // Confirm representative points of the curve have streamed before
            // releasing the frozen vehicle. Raycasts target road colliders only.
            if (RoadAt(Point(.08f)) && RoadAt(Point(GoalAngle * .5f)) && RoadAt(Point(GoalAngle - .08f)))
            {
                body.constraints = originalConstraints;
                body.WakeUp();
                active = true;
                Debug.Log($"NEON CURVE DRIVE RELEASE: initial colliders present after {now - start:F2}s; chunks={streamer.LoadedCount}");
            }
            else if (now - start > 120) Finish(false, "timed out waiting for representative curve colliders");
            return;
        }
        frames++;
        Vector3 p = body.position;
        float angle = Mathf.Clamp(Mathf.Atan2(CenterX - p.x, CenterZ - p.z), 0f, GoalAngle);
        maxAngle = Mathf.Max(maxAngle, angle);
        float radial = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(CenterX, CenterZ));
        float deviation = Mathf.Abs(radial - Radius);
        maxDeviation = Mathf.Max(maxDeviation, deviation);
        maxSpeed = Mathf.Max(maxSpeed, car.SpeedKmh);
        // Pure-pursuit target on the known quarter-circle, using actual pose and
        // speed. Steering drives the original car controller; there is no force,
        // velocity or position injection after the initial placement.
        float lookAhead = Mathf.Clamp(car.SpeedKmh * .55f, 20f, 42f);
        Vector3 target = Point(Mathf.Min(GoalAngle, angle + lookAhead / Radius));
        Vector3 delta = target - p;
        float headingToTarget = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
        float alpha = Mathf.DeltaAngle(body.rotation.eulerAngles.y, headingToTarget) * Mathf.Deg2Rad;
        float desiredWheelAngle = Mathf.Atan2(2f * 2.56f * Mathf.Sin(alpha), Mathf.Max(1f, delta.magnitude)) * Mathf.Rad2Deg;
        float limit = car.maximumSteeringAngle / (1f + .00012f * car.SpeedKmh * car.SpeedKmh);
        float steer = Mathf.Clamp(desiredWheelAngle / Mathf.Max(1f, limit), -.75f, .75f);
        bool slowDown = car.SpeedKmh > 55f;
        float gas = car.SpeedKmh < 48f ? .65f : 0f;
        SetControls(gas, steer, slowDown);
        if ((frames % 15) == 0)
        {
            samples++;
            if (!RoadAt(p)) missingRoad++;
        }
        if (now >= nextLog)
        {
            nextLog = now + 10;
            Debug.Log($"NEON CURVE DRIVE progress angle={angle * Mathf.Rad2Deg:F1}deg position={p.ToString("F1")} speed={car.SpeedKmh:F1}km/h radialError={deviation:F2}m chunks={streamer.LoadedCount} missingRoad={missingRoad}");
        }
        if (p.y < -5f) Finish(false, "car fell below world");
        else if (deviation > 8f && angle > .02f) Finish(false, "left 14 m-wide road corridor: radial error=" + deviation.ToString("F2"));
        else if (angle >= GoalAngle - .025f)
            Finish(missingRoad == 0 && groundedSteps > 0, "reached end of quarter-circle");
        else if (now - start > 240) Finish(false, "drive timed out at " + p.ToString("F1"));
    }
    private void FixedUpdate()
    {
        if (!active || done || car == null || car.wheels == null) return;
        fixedSteps++;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) { groundedSteps++; break; }
    }
    private void SetControls(float gas, float turn, bool stopping)
    {
        throttle.SetValue(car, gas); steering.SetValue(car, turn);
        brake.SetValue(car, stopping); handbrake.SetValue(car, false);
    }
    private static Vector3 Point(float angle) => new Vector3(CenterX - Radius * Mathf.Sin(angle), 0f, CenterZ - Radius * Mathf.Cos(angle));
    private static bool RoadAt(Vector3 p)
    {
        foreach (var hit in Physics.RaycastAll(new Vector3(p.x, 100f, p.z), Vector3.down, 150f))
            if (hit.collider.name.StartsWith("Roads ", StringComparison.Ordinal) && Mathf.Abs(hit.point.y - NeonOpenWorldRoads.RoadHeight) < .04f) return true;
        return false;
    }
    private void Finish(bool pass, string reason)
    {
        if (done) return;
        done = true;
        Vector3 p = body != null ? body.position : Vector3.zero;
        double elapsed = Time.realtimeSinceStartupAsDouble - start;
        Debug.Log($"NEON CURVE DRIVE {(pass ? "PASS" : "FAIL")}: {reason}; elapsed={elapsed:F1}s; position={p.ToString("F2")}; " +
            $"progress={maxAngle * Mathf.Rad2Deg:F1}deg of 90deg; geometricArc={maxAngle * Radius:F1}m; maxRadialDeviation={maxDeviation:F2}m; " +
            $"maxSpeed={maxSpeed:F1}km/h; roadSamples={samples}; missingRoad={missingRoad}; groundedSteps={groundedSteps}/{fixedSteps}; " +
            "one setup teleport; automated controller input, real wheel physics; not a keyboard test.");
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
