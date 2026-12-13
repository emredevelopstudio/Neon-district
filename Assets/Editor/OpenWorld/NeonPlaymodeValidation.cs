#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;

// Batch invocation (do not supply -quit): -executeMethod NeonPlaymodeValidation.Run
// This is an automated physical drive using the real controller and wheel physics.
// It injects controller input values by reflection, so it does not verify keyboard input.
[InitializeOnLoad]
public static class NeonPlaymodeValidation
{
    private const string RunningKey = "NeonOpenWorldDriveTestRunning";
    private const string StartedKey = "NeonOpenWorldDriveTestStarted";
    private const string BakedKey = "NeonOpenWorldDriveTestBaked";
    static NeonPlaymodeValidation()
    {
        EditorApplication.playModeStateChanged += Changed;
        EditorApplication.update += CheckEntryTimeout;
    }
    public static void Run()
    {
        StartScene(NeonOpenWorldEditor.ScenePath, false);
    }
    public static void RunBaked()
    {
        StartScene(NeonBakedWorldIntegration.TestScene, true);
    }
    private static void StartScene(string path, bool baked)
    {
        EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        SessionState.SetBool(BakedKey, baked);
        SessionState.SetBool(RunningKey, true);
        SessionState.SetFloat(StartedKey, (float)EditorApplication.timeSinceStartup);
        EditorApplication.isPlaying = true;
    }
    private static void CheckEntryTimeout()
    {
        if (SessionState.GetBool(RunningKey, false) && !EditorApplication.isPlaying &&
            EditorApplication.timeSinceStartup - SessionState.GetFloat(StartedKey, 0f) > 120)
        {
            Debug.LogError("OPEN WORLD DRIVE FAIL: timed out entering Play mode");
            EditorApplication.Exit(1);
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(RunningKey, false)) return;
        SessionState.SetBool(RunningKey, false);
        var drive = new GameObject("AUTOMATED DRIVE TEST (transient)").AddComponent<NeonAutomatedDrive>();
        drive.useBaked = SessionState.GetBool(BakedKey, false);
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonAutomatedDrive : MonoBehaviour
{
    private const float GoalZ = 2200f;
    private PrototypeCarController car;
    private NeonWorldStreamer streamer;
    private NeonBakedWorldStreamer bakedStreamer;
    public bool useBaked;
    private Rigidbody body;
    private FieldInfo throttleField, steeringField, brakingField, handbrakingField;
    private double begin, previousFrame, nextSample;
    private float maxSpeed, maxX, nextProgress = 500f;
    private int missingRoad, samples, fixedSteps, groundedSteps, frames, heldFramesAfterStart;
    private bool moved;
    private double maxFrameMs, totalFrameMs;
    private readonly HashSet<Vector2Int> cells = new HashSet<Vector2Int>();
    private bool done;

    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        streamer = FindFirstObjectByType<NeonWorldStreamer>();
        bakedStreamer = useBaked ? FindFirstObjectByType<NeonBakedWorldStreamer>() : null;
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        var type = typeof(PrototypeCarController);
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        throttleField = type.GetField("throttle", fields);
        steeringField = type.GetField("steering", fields);
        brakingField = type.GetField("braking", fields);
        handbrakingField = type.GetField("handbraking", fields);
        if (car == null || body == null || (useBaked ? bakedStreamer == null || !bakedStreamer.enabled : streamer == null || !streamer.enabled) || throttleField == null || steeringField == null || brakingField == null || handbrakingField == null)
        {
            Finish(false, "car, streamer, rigidbody, or controller fields unavailable");
            return;
        }
        begin = previousFrame = Time.realtimeSinceStartupAsDouble;
        nextSample = begin;
        Debug.Log("OPEN WORLD DRIVE START: automated input injection; real wheel physics; no teleport; not a keyboard test");
    }

    private void LateUpdate()
    {
        if (done || car == null) return;
        // PrototypeCarController.Update reads keyboard first. Supply a test-only
        // value afterwards so its next normal FixedUpdate uses real vehicle logic.
        float heading = Mathf.DeltaAngle(0f, car.transform.eulerAngles.y);
        float correction = Mathf.Clamp(-0.035f * car.transform.position.x - 0.012f * heading - 0.015f * body.linearVelocity.x, -0.35f, 0.35f);
        throttleField.SetValue(car, 1f);
        steeringField.SetValue(car, correction);
        brakingField.SetValue(car, false);
        handbrakingField.SetValue(car, false);

        double now = Time.realtimeSinceStartupAsDouble;
        double dt = Math.Max(0, (now - previousFrame) * 1000.0);
        previousFrame = now; frames++; totalFrameMs += dt; maxFrameMs = Math.Max(maxFrameMs, dt);
        Vector3 p = car.transform.position;
        maxX = Mathf.Max(maxX, Mathf.Abs(p.x));
        maxSpeed = Mathf.Max(maxSpeed, car.SpeedKmh);
        cells.Add(NeonWorldStreamer.Cell(p));
        if (p.z > 10f) moved = true;
        if (useBaked && bakedStreamer.SafetyHeld && moved) heldFramesAfterStart++;
        if (now >= nextSample && (!useBaked || !bakedStreamer.SafetyHeld))
        {
            nextSample = now + .2;
            samples++;
            if (!RoadAhead(p)) missingRoad++;
        }
        if (p.z >= nextProgress)
        {
            Debug.Log($"OPEN WORLD DRIVE progress z={p.z:F1} x={p.x:F1} speed={car.SpeedKmh:F1} km/h chunks={(useBaked ? bakedStreamer.LoadedCount : streamer.LoadedCount)}; safetyHeld={(useBaked && bakedStreamer.SafetyHeld)} cells={cells.Count}");
            nextProgress += 500f;
        }
        if (p.y < -5f) Finish(false, "car fell below world at " + p);
        else if (p.z > 150f && Mathf.Abs(p.x) > 12f) Finish(false, "car left the road corridor at " + p);
        else if (p.z >= GoalZ)
            Finish(missingRoad == 0 && cells.Count >= 3 && groundedSteps > 0,
                "goal reached; missing-road samples=" + missingRoad + "; visited cells=" + cells.Count + "; safety-held frames after motion=" + heldFramesAfterStart);
        else if (now - begin > 240)
            Finish(false, "drive timeout at " + p + "; speed=" + car.SpeedKmh.ToString("F1"));
    }
    private void FixedUpdate()
    {
        if (done || car == null || car.wheels == null) return;
        fixedSteps++;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _))
            { groundedSteps++; break; }
    }
    private static bool RoadAhead(Vector3 p)
    {
        // Road collider, not general terrain: check 35 m ahead of the car.
        var hits = Physics.RaycastAll(new Vector3(0f, 100f, p.z + 35f), Vector3.down, 150f);
        foreach (var hit in hits)
            if ((hit.collider.name.StartsWith("Roads ", StringComparison.Ordinal) || hit.collider.name == "Original workshop road" || hit.collider.name == "Road") &&
                Mathf.Abs(hit.point.y - NeonOpenWorldRoads.RoadHeight) < .04f) return true;
        return false;
    }
    private void Finish(bool pass, string reason)
    {
        if (done) return;
        done = true;
        double elapsed = Math.Max(0, Time.realtimeSinceStartupAsDouble - begin);
        string position = car == null ? "unavailable" : car.transform.position.ToString("F2");
        Debug.Log($"OPEN WORLD DRIVE {(pass ? "PASS" : "FAIL")}: {reason}; position={position}; elapsed={elapsed:F1}s; maxSpeed={maxSpeed:F1}km/h; maxAbsX={maxX:F1}m; roadSamples={samples}; fixedSteps={fixedSteps}; groundedSteps={groundedSteps}; frameMean={totalFrameMs / Math.Max(1, frames):F2}ms; frameMax={maxFrameMs:F2}ms; allocated={Profiler.GetTotalAllocatedMemoryLong() / 1048576f:F1}MiB. Headless editor frame timings are not 1080p FPS.");
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif

