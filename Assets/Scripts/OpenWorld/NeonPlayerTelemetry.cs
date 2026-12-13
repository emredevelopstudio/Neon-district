using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Profiling;

// Optional telemetry only. It never drives the car or changes normal game behaviour.
// Activate in a player with -neon-player-test. Optional arguments:
// -neon-player-test-duration 75   -neon-player-test-distance 3800
public sealed class NeonPlayerTelemetry : MonoBehaviour
{
    private PrototypeCarController car;
    private NeonWorldStreamer streamer;
    private NeonBakedWorldStreamer bakedStreamer;
    private bool useBaked, hasMoved;
    private int safetyHeldFramesAfterMotion;
    private Rigidbody body;
    private double start, lastFrame, nextReport, nextRoadSample;
    private readonly List<float> frameMs = new List<float>();
    private readonly HashSet<Vector2Int> cells = new HashSet<Vector2Int>();
    private float maxSpeed, maxZ, maxAbsX, duration = 75f, targetDistance = 3800f;
    private long maxAllocated;
    private int roadSamples, missingRoad, fixedSteps, groundedSteps;
    private bool sawForwardKey, sawThrottle, sawBrakeKey, sawBrake, sawLeftKey, sawRightKey, sawResetKey;
    private bool finished;
    private bool cityRouteTest;
    private bool phase4Turn;
    private bool phase43RoadDrive;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallForTest()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-neon-player-test") < 0) return;
        var root = new GameObject("NEON PLAYER TEST TELEMETRY (temporary)");
        var test = root.AddComponent<NeonPlayerTelemetry>();
        test.phase4Turn = Array.IndexOf(args, "-neon-phase4-turn") >= 0;
        test.phase43RoadDrive = Array.IndexOf(args, "-neon-phase43-road-drive") >= 0;
        test.cityRouteTest = Array.IndexOf(args, "-neon-city-fps-drive") >= 0 ||
                             Array.IndexOf(args, "-neon-chunk-profile") >= 0 || test.phase4Turn || test.phase43RoadDrive;
        test.duration = ReadPositive(args, "-neon-player-test-duration", 75f);
        test.targetDistance = ReadPositive(args, "-neon-player-test-distance", 3800f);
    }

    private static float ReadPositive(string[] args, string name, float fallback)
    {
        int index = Array.IndexOf(args, name);
        if (index >= 0 && index + 1 < args.Length &&
            float.TryParse(args[index + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float result) && result > 0f)
            return result;
        return fallback;
    }

    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        streamer = FindFirstObjectByType<NeonWorldStreamer>();
        bakedStreamer = FindFirstObjectByType<NeonBakedWorldStreamer>();
        useBaked = bakedStreamer != null && bakedStreamer.isActiveAndEnabled;
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        start = lastFrame = Time.realtimeSinceStartupAsDouble;
        nextReport = nextRoadSample = start;
        if (car == null || body == null || (useBaked ? bakedStreamer == null || !bakedStreamer.isActiveAndEnabled : streamer == null || !streamer.isActiveAndEnabled))
        {
            Debug.LogError("NEON PLAYER TEST ERROR: car, rigidbody, or streamer missing");
            Application.Quit(1);
            return;
        }
        Debug.Log($"NEON PLAYER TEST START: {(cityRouteTest ? "automated city controller inputs" : "keyboard-only control; no injected inputs")}; streamer={(useBaked ? "baked" : "procedural")}; maxSeconds={duration:F1}; maxZ={targetDistance:F1}; " +
            $"unity={Application.unityVersion}; os={SystemInfo.operatingSystem}; cpu={SystemInfo.processorType}; cores={SystemInfo.processorCount}; " +
            $"gpu={SystemInfo.graphicsDeviceName}; graphicsAPI={SystemInfo.graphicsDeviceType}; vramMB={SystemInfo.graphicsMemorySize}; " +
            $"window={Screen.width}x{Screen.height}; display={Screen.currentResolution.width}x{Screen.currentResolution.height}; " +
            $"vSync={QualitySettings.vSyncCount}; targetFrameRate={Application.targetFrameRate}; focused={Application.isFocused}");
    }

    private void Update()
    {
        if (finished || car == null) return;
        double now = Time.realtimeSinceStartupAsDouble;
        float ms = (float)Math.Max(0, (now - lastFrame) * 1000.0);
        lastFrame = now;
        // Cap memory overhead during unusually long or very fast test sessions.
        if (frameMs.Count < 500000) frameMs.Add(ms);
        long allocated = Profiler.GetTotalAllocatedMemoryLong();
        maxAllocated = Math.Max(maxAllocated, allocated);
        Vector3 position = car.transform.position;
        maxZ = Mathf.Max(maxZ, position.z);
        maxAbsX = Mathf.Max(maxAbsX, Mathf.Abs(position.x));
        maxSpeed = Mathf.Max(maxSpeed, car.SpeedKmh);
        cells.Add(NeonWorldStreamer.Cell(position));
        sawForwardKey |= Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow);
        sawLeftKey |= Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow);
        sawRightKey |= Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow);
        sawBrakeKey |= Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow);
        sawResetKey |= Input.GetKey(KeyCode.Backspace);
        sawThrottle |= car.ThrottleInput > .1f;
        sawBrake |= car.BrakeInput;
        if (position.z > 10f) hasMoved = true;
        if (useBaked && bakedStreamer.SafetyHeld && hasMoved) safetyHeldFramesAfterMotion++;
        // Startup holds are expected while initial scenes load. After movement,
        // keep sampling during safety holds to reveal any unavailable roadway.
        if (now >= nextRoadSample && (!useBaked || !bakedStreamer.SafetyHeld || hasMoved))
        {
            nextRoadSample = now + .2;
            roadSamples++;
            if (!(cityRouteTest ? RoadUnder(position) : RoadAhead(position))) missingRoad++;
        }
        if (now >= nextReport)
        {
            nextReport = now + 5;
            Debug.Log($"NEON PLAYER TEST SAMPLE: t={now-start:F1}s; position={position.ToString("F2")}; speed={car.SpeedKmh:F1}km/h; " +
                $"throttle={car.ThrottleInput:F2}; steering={car.SteeringAngle:F1}; brake={car.BrakeInput}; " +
                $"focused={Application.isFocused}; keyW={Input.GetKey(KeyCode.W)}; keyS={Input.GetKey(KeyCode.S)}; " +
                $"chunks={(useBaked ? bakedStreamer.LoadedCount : streamer.LoadedCount)}; safetyHeld={(useBaked && bakedStreamer.SafetyHeld)}; visitedCells={cells.Count}; roadSamples={roadSamples}; missingRoad={missingRoad}; " +
                $"allocatedMiB={allocated / 1048576f:F1}; window={Screen.width}x{Screen.height}");
        }
        if (phase43RoadDrive && NeonPhase43RoadDrive.Finished)
            Finish(NeonPhase43RoadDrive.Passed ? "phase 4.3 road route passed" : "phase 4.3 road route failed", NeonPhase43RoadDrive.Passed ? 0 : 1);
        else if (phase4Turn && NeonPhase4TurnDrive.Passed) Finish("phase 4 right-turn route passed");
        else if (position.y < -5f) Finish("car fell below world", phase43RoadDrive ? 1 : 0);
        else if (position.z >= targetDistance) Finish("target distance reached");
        else if (now - start >= duration) Finish("test duration elapsed", phase43RoadDrive ? 1 : 0);
    }

    private void FixedUpdate()
    {
        if (finished || car == null || car.wheels == null) return;
        fixedSteps++;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _))
            { groundedSteps++; break; }
    }

    private static bool RoadAhead(Vector3 position)
    {
        // Probe the planned straight route; this is not a comprehensive network test.
        foreach (var hit in Physics.RaycastAll(new Vector3(0f, 100f, position.z + 35f), Vector3.down, 150f))
            if ((hit.collider.name.StartsWith("Roads ", StringComparison.Ordinal) || hit.collider.name == "Original workshop road" || hit.collider.name == "Road") &&
                Mathf.Abs(hit.point.y - NeonOpenWorldRoads.RoadHeight) < .04f) return true;
        return false;
    }

    private static bool RoadUnder(Vector3 position)
    {
        foreach (var hit in Physics.RaycastAll(new Vector3(position.x, 100f, position.z), Vector3.down, 150f))
            if ((hit.collider.name.StartsWith("Roads ", StringComparison.Ordinal) || hit.collider.name == "Original workshop road" || hit.collider.name == "Road") &&
                Mathf.Abs(hit.point.y - NeonOpenWorldRoads.RoadHeight) < .04f) return true;
        return false;
    }

    private void Finish(string reason, int exitCode = 0)
    {
        if (finished) return;
        finished = true;
        frameMs.Sort();
        float p50 = Percentile(.50f), p95 = Percentile(.95f), p99 = Percentile(.99f);
        float max = frameMs.Count > 0 ? frameMs[frameMs.Count - 1] : 0f;
        double seconds = Time.realtimeSinceStartupAsDouble - start;
        Debug.Log($"NEON PLAYER TEST END: {reason}; elapsed={seconds:F1}s; pos={car.transform.position.ToString("F2")}; " +
            $"maxZ={maxZ:F1}m; maxAbsX={maxAbsX:F1}m; maxSpeed={maxSpeed:F1}km/h; visitedCells={cells.Count}; " +
            $"roadSamples={roadSamples}; missingRoad={missingRoad}; groundedSteps={groundedSteps}/{fixedSteps}; safetyHeldFramesAfterMotion={safetyHeldFramesAfterMotion}; " +
            $"keyW={sawForwardKey}; throttleObserved={sawThrottle}; keyS={sawBrakeKey}; brakeObserved={sawBrake}; " +
            $"keyA={sawLeftKey}; keyD={sawRightKey}; keyBackspace={sawResetKey}; " +
            $"frameSamples={frameMs.Count}; frameP50={p50:F2}ms; frameP95={p95:F2}ms; frameP99={p99:F2}ms; frameMax={max:F2}ms; " +
            $"averageFPS={(seconds > 0 ? frameMs.Count / seconds : 0):F1}; maxAllocatedMiB={maxAllocated / 1048576f:F1}; " +
            $"focusedAtEnd={Application.isFocused}; window={Screen.width}x{Screen.height}. " +
            "Metrics are observations, not automatic proof of keyboard reset, steering, braking or network-wide road connectivity.");
        Application.Quit(exitCode);
    }
    private float Percentile(float fraction)
    {
        if (frameMs.Count == 0) return 0f;
        return frameMs[Mathf.Clamp(Mathf.CeilToInt(frameMs.Count * fraction) - 1, 0, frameMs.Count - 1)];
    }
}
