using System;
using System.Reflection;
using UnityEngine;

// Opt-in Windows physics route: only existing controller inputs are written.
// No Rigidbody pose, velocity, scene, preference or time-scale writes occur.
[DefaultExecutionOrder(10000)]
public sealed class NeonPhase43RoadDrive : MonoBehaviour
{
    public static bool Finished { get; private set; }
    public static bool Passed { get; private set; }
    private readonly Vector2[] path = {
        new Vector2(0f, 0f), new Vector2(0f, 155f), new Vector2(100f, 155f),
        new Vector2(100f, 100f), new Vector2(0f, 100f)
    };
    private PrototypeCarController car;
    private Rigidbody body;
    private FieldInfo throttle, steering, brake, handbrake;
    private Vector3 previous;
    private float distance, nextReport, nextRoad;
    private int segment, roadSamples, missingRoad, fixedSteps, groundedSteps;
    private bool started, firstConnection, street, secondConnection, returnStreet;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-neon-phase43-road-drive") < 0) return;
        Finished = Passed = false;
        if (Array.IndexOf(args, "-neon-player-test") < 0 ||
            Array.IndexOf(args, "-neon-phase4-turn") >= 0 ||
            Array.IndexOf(args, "-neon-city-fps-drive") >= 0 ||
            Array.IndexOf(args, "-neon-chunk-profile") >= 0)
        {
            Debug.LogError("PHASE43 DRIVE ERROR: requires -neon-player-test and no other automated driver");
            Application.Quit(1);
            return;
        }
        new GameObject("Temporary phase 4.3 road drive").AddComponent<NeonPhase43RoadDrive>();
    }

    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car == null ? null : car.GetComponent<Rigidbody>();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(PrototypeCarController);
        throttle = type.GetField("throttle", flags); steering = type.GetField("steering", flags);
        brake = type.GetField("braking", flags); handbrake = type.GetField("handbraking", flags);
        if (body == null || throttle == null || steering == null || brake == null || handbrake == null ||
            Vector2.Distance(new Vector2(body.position.x, body.position.z), path[0]) > 12f)
        {
            Fail("vehicle, controller fields or expected start position missing");
            return;
        }
        if (!Application.isFocused) { Fail("player window is not focused"); return; }
        previous = body.position;
        started = true;
        Debug.Log("PHASE43 DRIVE START: (0,0)->(0,155)->(100,155)->(100,100)->(0,100); injected controller fields; WheelCollider physics; no teleport; not manual driving");
    }

    private void OnApplicationFocus(bool focused)
    {
        if (started && !Finished && !focused) Fail("window lost focus during route");
    }

    private void FixedUpdate()
    {
        if (!started || Finished || car == null || car.wheels == null) return;
        fixedSteps++;
        foreach (var wheel in car.wheels)
            if (wheel != null && wheel.collider != null && wheel.collider.GetGroundHit(out _))
            { groundedSteps++; break; }
    }

    private void LateUpdate()
    {
        if (!started || Finished || body == null) return;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.S) ||
            Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.R) || Input.GetKey(KeyCode.Backspace) ||
            Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.DownArrow) ||
            Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.RightArrow))
        { Fail("physical keyboard input interfered with automated route"); return; }

        Vector3 world = body.position;
        var pos = new Vector2(world.x, world.z);
        distance += new Vector2(world.x - previous.x, world.z - previous.z).magnitude;
        previous = world;
        if (Time.realtimeSinceStartup >= nextRoad)
        {
            nextRoad = Time.realtimeSinceStartup + .2f;
            roadSamples++;
            if (!RoadUnder(world)) missingRoad++;
        }
        firstConnection |= segment >= 1 && world.x >= 9f && world.z >= 151.1f && world.z <= 158.9f;
        street |= segment >= 1 && world.x >= 55f && world.z >= 151.1f && world.z <= 158.9f;
        secondConnection |= segment >= 2 && world.x >= 93.1f && world.x <= 106.9f && world.z < 147f;
        returnStreet |= segment >= 3 && world.x < 85f && Mathf.Abs(world.z - 100f) < 6f;
        if (returnStreet && world.x <= 8f && Mathf.Abs(world.z - 100f) < 5f)
        {
            if (!firstConnection || !street || !secondConnection || roadSamples == 0 || missingRoad != 0 ||
                fixedSteps == 0 || groundedSteps < fixedSteps * .95f)
            { Fail("route reached end but road, milestone or grounding checks failed"); return; }
            throttle.SetValue(car, 0f); steering.SetValue(car, 0f);
            brake.SetValue(car, true); handbrake.SetValue(car, false);
            Passed = Finished = true;
            Debug.Log($"PHASE43 DRIVE PASS: completed both connections and return; distance={distance:F1}m; roadSamples={roadSamples}; missingRoad={missingRoad}; groundedSteps={groundedSteps}/{fixedSteps}; position={world.ToString("F2")}; automated controller inputs; no teleport");
            return;
        }

        Vector2 from = path[segment], to = path[segment + 1], step = to - from;
        float length = step.magnitude;
        Vector2 dir = step / length;
        float progress = Mathf.Clamp(Vector2.Dot(pos - from, dir), 0f, length);
        if (segment + 2 < path.Length &&
            (Vector2.Distance(pos, to) < 5f || (progress >= length - 1f && Vector2.Distance(pos, to) < 8f)))
        {
            segment++;
            from = path[segment]; to = path[segment + 1]; step = to - from;
            length = step.magnitude; dir = step / length;
            progress = Mathf.Clamp(Vector2.Dot(pos - from, dir), 0f, length);
            Debug.Log($"PHASE43 DRIVE JUNCTION: nextLeg={segment + 1}; position={world.ToString("F2")}; speed={car.SpeedKmh:F1}km/h");
        }
        float remaining = length - progress;
        float look = Mathf.Clamp(5.5f + car.SpeedKmh * .08f, 6f, 9f);
        float ahead = progress + look;
        Vector2 target = ahead <= length || segment + 2 >= path.Length
            ? from + dir * Mathf.Min(ahead, length)
            : to + (path[segment + 2] - to).normalized * Mathf.Min(ahead - length, (path[segment + 2] - to).magnitude);
        Vector2 delta = target - pos;
        float desired = Mathf.Atan2(delta.x, delta.y) * Mathf.Rad2Deg;
        float alpha = Mathf.DeltaAngle(body.rotation.eulerAngles.y, desired) * Mathf.Deg2Rad;
        float angle = Mathf.Atan2(2f * 2.56f * Mathf.Sin(alpha), Mathf.Max(1f, delta.magnitude)) * Mathf.Rad2Deg;
        float limit = car.maximumSteeringAngle / (1f + .00012f * car.SpeedKmh * car.SpeedKmh);
        float turn = Mathf.Clamp(angle / Mathf.Max(1f, limit), -1f, 1f);
        float targetSpeed = remaining < 30f && segment + 2 < path.Length ? 15f : 28f;
        throttle.SetValue(car, car.SpeedKmh < targetSpeed - 2f ? .65f : 0f);
        steering.SetValue(car, turn);
        brake.SetValue(car, car.SpeedKmh > targetSpeed + 2f);
        handbrake.SetValue(car, false);
        if (Time.realtimeSinceStartup >= nextReport)
        {
            nextReport = Time.realtimeSinceStartup + 5f;
            Debug.Log($"PHASE43 DRIVE PROGRESS: leg={segment + 1}; distance={distance:F1}m; position={world.ToString("F2")}; speed={car.SpeedKmh:F1}km/h; roadSamples={roadSamples}; missingRoad={missingRoad}; milestones={firstConnection},{street},{secondConnection},{returnStreet}");
        }
    }

    private static bool RoadUnder(Vector3 position)
    {
        foreach (RaycastHit hit in Physics.RaycastAll(new Vector3(position.x, 100f, position.z), Vector3.down, 150f))
            if (hit.collider != null && (hit.collider.name.StartsWith("Roads ", StringComparison.Ordinal) ||
                hit.collider.name == "Original workshop road" || hit.collider.name == "Road") &&
                Mathf.Abs(hit.point.y - NeonOpenWorldRoads.RoadHeight) < .04f) return true;
        return false;
    }

    private void Fail(string reason)
    {
        if (Finished) return;
        Passed = false; Finished = true;
        Debug.LogError($"PHASE43 DRIVE FAIL: {reason}; distance={distance:F1}m; roadSamples={roadSamples}; missingRoad={missingRoad}; groundedSteps={groundedSteps}/{fixedSteps}; milestones={firstConnection},{street},{secondConnection},{returnStreet}; no teleport");
    }
}
