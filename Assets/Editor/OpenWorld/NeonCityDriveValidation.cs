#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch mode, omit -quit: -executeMethod NeonCityDriveValidation.Run
// Starts at the actual garage; injects input into the existing controller after
// its Update. There are no force/velocity/position changes during the route.
[InitializeOnLoad]
public static class NeonCityDriveValidation
{
    private const string Running = "NeonCityDriveValidation.Running";
    private const string EnteredAt = "NeonCityDriveValidation.EnteredAt";
    static NeonCityDriveValidation()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
        EditorApplication.update += EntryTimeout;
    }
    public static void Run()
    {
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Running, true);
        SessionState.SetFloat(EnteredAt, (float)EditorApplication.timeSinceStartup);
        EditorApplication.isPlaying = true;
    }
    private static void EntryTimeout()
    {
        if (SessionState.GetBool(Running, false) && !EditorApplication.isPlaying &&
            EditorApplication.timeSinceStartup - SessionState.GetFloat(EnteredAt, 0f) > 120f)
        {
            SessionState.SetBool(Running, false);
            Debug.LogError("CITY DRIVE FAIL: timeout entering Play mode");
            EditorApplication.Exit(1);
        }
    }
    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
        SessionState.SetBool(Running, false);
        new GameObject("CITY DRIVE TEST (temporary)").AddComponent<NeonCityDriveTest>();
    }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonCityDriveTest : MonoBehaviour
{
    private readonly Vector2[] path = {
        new Vector2(0, 0), new Vector2(0, 250), new Vector2(500, 250),
        new Vector2(500, 750), new Vector2(-500, 750), new Vector2(-500, 250),
        new Vector2(250, 250), new Vector2(250, -500), new Vector2(-750, -500)
    };
    private PrototypeCarController car;
    private PrototypeDrivingHUD hud;
    private PrototypeFollowCamera cameraFollow;
    private NeonWorldStreamer streamer;
    private Rigidbody body;
    private FieldInfo throttle, steering, brake, handbrake;
    private MethodInfo reset;
    private int segment, fixedSteps, groundedSteps, samples, missingRoad, samplesOffRoad;
    private float driven, maxSpeed, maxTurn, nearestSegmentDistance, nextLog, nextRoadSample;
    private float stoppedTime, testStart, nextCheckpointDistance = 500f;
    private double wallStart;
    private Vector3 previous;
    private readonly HashSet<Vector2Int> cells = new HashSet<Vector2Int>();
    private bool done;
    private bool resetPending;

    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        hud = car != null ? car.GetComponent<PrototypeDrivingHUD>() : null;
        cameraFollow = FindFirstObjectByType<PrototypeFollowCamera>();
        streamer = FindFirstObjectByType<NeonWorldStreamer>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        var type = typeof(PrototypeCarController);
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        throttle = type.GetField("throttle", fields); steering = type.GetField("steering", fields);
        brake = type.GetField("braking", fields); handbrake = type.GetField("handbraking", fields);
        reset = typeof(PrototypeDrivingHUD).GetMethod("ResetCar", fields);
        wallStart = Time.realtimeSinceStartupAsDouble;
        if (car == null || hud == null || cameraFollow == null || cameraFollow.target != car.transform || streamer == null || !streamer.enabled ||
            body == null || throttle == null || steering == null || brake == null || handbrake == null || reset == null)
        { Finish(false, "Missing original car, camera, HUD, streamer or inputs"); return; }
        if (Vector3.Distance(body.position, new Vector3(0f, .8f, 0f)) > 5f)
        { Finish(false, "Car did not start at the garage: " + body.position); return; }
        previous = body.position;
        testStart = Time.time;
        // Acceleration reduces wall-clock test duration while keeping Unity's
        // configured fixed timestep and real WheelCollider integration.
        Time.timeScale = 3f;
        Debug.Log("CITY DRIVE START: 5.25km planned route from garage; actual controller/WheelColliders, scripted input, no setup teleport; timeScale=3; not a keyboard or GPU-FPS test");
    }

    private void LateUpdate()
    {
        if (done || body == null) return;
        if (resetPending)
        {
            bool returned = Vector3.Distance(body.position, new Vector3(0f, .8f, 0f)) < 2f;
            Finish(returned, returned ? "route completed and HUD reset returned car to start" : "HUD reset failed at " + body.position);
            return;
        }
        Vector3 world = body.position;
        Vector2 pos = new Vector2(world.x, world.z);
        Vector3 delta3 = world - previous;
        driven += new Vector2(delta3.x, delta3.z).magnitude;
        previous = world;
        maxSpeed = Mathf.Max(maxSpeed, car.SpeedKmh);
        cells.Add(NeonWorldStreamer.Cell(world));

        Vector2 from = path[segment], to = path[segment + 1];
        Vector2 step = to - from;
        float length = step.magnitude;
        Vector2 direction = step / length;
        float progress = Mathf.Clamp(Vector2.Dot(pos - from, direction), 0f, length);
        Vector2 closest = from + direction * progress;
        nearestSegmentDistance = Vector2.Distance(pos, closest);
        float distanceToTurn = length - progress;
        float lookAhead = Mathf.Clamp(7f + car.SpeedKmh * .10f, 9f, 15f);
        if (segment + 2 < path.Length && (Vector2.Distance(pos, to) < 7.5f || progress >= length - 1f))
        {
            segment++;
            from = path[segment]; to = path[segment + 1];
            step = to - from; length = step.magnitude; direction = step / length;
            progress = Mathf.Clamp(Vector2.Dot(pos - from, direction), 0f, length);
            distanceToTurn = length - progress;
        }
        float aheadDistance = progress + lookAhead;
        Vector2 target;
        if (aheadDistance <= length || segment + 2 >= path.Length)
            target = from + direction * Mathf.Min(aheadDistance, length);
        else
        {
            Vector2 next = path[segment + 2] - to;
            target = to + next.normalized * Mathf.Min(aheadDistance - length, next.magnitude);
        }
        Vector2 localDelta = target - pos;
        float heading = Mathf.Atan2(localDelta.x, localDelta.y) * Mathf.Rad2Deg;
        float alpha = Mathf.DeltaAngle(body.rotation.eulerAngles.y, heading) * Mathf.Deg2Rad;
        float wheelAngle = Mathf.Atan2(2f * 2.56f * Mathf.Sin(alpha), Mathf.Max(1f, localDelta.magnitude)) * Mathf.Rad2Deg;
        float maxWheelAngle = car.maximumSteeringAngle / (1f + .00012f * car.SpeedKmh * car.SpeedKmh);
        float turn = Mathf.Clamp(wheelAngle / Mathf.Max(1f, maxWheelAngle), -1f, 1f);
        maxTurn = Mathf.Max(maxTurn, Mathf.Abs(turn));
        float desiredSpeed = distanceToTurn < 45f && segment + 2 < path.Length ? 21f : 45f;
        bool stop = car.SpeedKmh > desiredSpeed + 2f;
        float gas = car.SpeedKmh < desiredSpeed - 2f ? .7f : 0f;
        SetInputs(gas, turn, stop);

        if (Time.time >= nextRoadSample)
        {
            nextRoadSample = Time.time + .25f;
            samples++;
            if (!RoadAt(world)) { missingRoad++; samplesOffRoad++; } else samplesOffRoad = 0;
        }
        if (Time.time >= nextLog || driven >= nextCheckpointDistance)
        {
            nextLog = Time.time + 20f;
            nextCheckpointDistance = Mathf.Floor(driven / 500f + 1f) * 500f;
            Debug.Log($"CITY DRIVE progress={driven:F1}m leg={segment + 1}/{path.Length - 1} pos={world.ToString("F1")} speed={car.SpeedKmh:F1}km/h crossTrack={nearestSegmentDistance:F1}m cells={cells.Count} loaded={streamer.LoadedCount} roadMisses={missingRoad}");
        }
        stoppedTime = car.SpeedKmh < 1f ? stoppedTime + Time.deltaTime : 0f;
        if (world.y < -5f) Finish(false, "car fell below world at " + world);
        else if (samplesOffRoad >= 4) Finish(false, "road collider missing under car for 1 second at " + world);
        else if (stoppedTime > 45f) Finish(false, "car stopped for 45 simulated seconds at " + world);
        else if (Time.realtimeSinceStartupAsDouble - wallStart > 360) Finish(false, "wall-clock timeout at " + world);
        else if (segment == path.Length - 2 && Vector2.Distance(pos, path[path.Length - 1]) < 15f)
        {
            if (driven < 4500f || cells.Count < 3 || groundedSteps == 0 || missingRoad != 0)
            { Finish(false, "route reached but distance, cells, grounding or collider checks failed"); return; }
            Debug.Log("CITY DRIVE route reached; invoking existing HUD reset for a separate reset check.");
            reset.Invoke(hud, null);
            resetPending = true;
        }
    }
    private void FixedUpdate()
    {
        if (done || car == null || resetPending) return;
        fixedSteps++;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _)) { groundedSteps++; break; }
    }
    private void SetInputs(float gas, float turn, bool stopping)
    {
        throttle.SetValue(car, gas); steering.SetValue(car, turn);
        brake.SetValue(car, stopping); handbrake.SetValue(car, false);
    }
    private static bool RoadAt(Vector3 p)
    {
        foreach (var hit in Physics.RaycastAll(new Vector3(p.x, 100f, p.z), Vector3.down, 150f))
            if ((hit.collider.name.StartsWith("Roads ", StringComparison.Ordinal) || hit.collider.name == "Original workshop road") &&
                Mathf.Abs(hit.point.y - NeonOpenWorldRoads.RoadHeight) < .05f) return true;
        return false;
    }
    private void Finish(bool passed, string reason)
    {
        if (done) return;
        done = true;
        Time.timeScale = 1f;
        string p = body == null ? "unavailable" : body.position.ToString("F2");
        Debug.Log($"CITY DRIVE {(passed ? "PASS" : "FAIL")}: {reason}; position={p}; driven={driven:F1}m; leg={segment + 1}/{path.Length - 1}; " +
            $"simSeconds={Time.time - testStart:F1}; wallSeconds={Time.realtimeSinceStartupAsDouble - wallStart:F1}; maxSpeed={maxSpeed:F1}km/h; " +
            $"maxSteeringInput={maxTurn:F2}; cells={cells.Count}; roadSamples={samples}; missingRoad={missingRoad}; groundedSteps={groundedSteps}/{fixedSteps}. " +
            "Original WheelCollider physics, injected controller inputs, no teleport except post-route HUD reset; headless test, not keyboard/GPU-FPS measurement.");
        EditorApplication.Exit(passed ? 0 : 1);
    }
}
#endif
