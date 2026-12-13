using System;
using System.Reflection;
using UnityEngine;

// Optional Windows-player route test. Inputs are injected into the existing
// vehicle controller; its Rigidbody and WheelColliders move normally. There
// are no position writes or setup teleports in this test.
[DefaultExecutionOrder(10000)]
public sealed class NeonPhase4TurnDrive : MonoBehaviour
{
    public static bool Passed { get; private set; }
    private readonly Vector2[] path = { new Vector2(0f, 0f), new Vector2(0f, 100f), new Vector2(100f, 100f) };
    private PrototypeCarController car;
    private Rigidbody body;
    private FieldInfo throttle, steering, brake, handbrake;
    private int segment;
    private float distance, nextLog;
    private Vector3 previous;
    private bool passedTurn;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-neon-phase4-turn") < 0) return;
        Passed = false;
        if (Array.IndexOf(args, "-neon-player-test") < 0 ||
            Array.IndexOf(args, "-neon-city-fps-drive") >= 0 ||
            Array.IndexOf(args, "-neon-chunk-profile") >= 0)
        {
            Debug.LogError("PHASE4 TURN ERROR: use -neon-player-test and no other automated driver");
            Application.Quit(1);
            return;
        }
        new GameObject("Temporary Phase 4 turn drive").AddComponent<NeonPhase4TurnDrive>();
    }

    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car == null ? null : car.GetComponent<Rigidbody>();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(PrototypeCarController);
        throttle = type.GetField("throttle", flags);
        steering = type.GetField("steering", flags);
        brake = type.GetField("braking", flags);
        handbrake = type.GetField("handbraking", flags);
        if (body == null || throttle == null || steering == null || brake == null || handbrake == null ||
            Vector2.Distance(new Vector2(body.position.x, body.position.z), path[0]) > 12f)
        {
            Debug.LogError("PHASE4 TURN ERROR: vehicle/controller or expected initial position missing");
            Application.Quit(1);
            enabled = false;
            return;
        }
        previous = body.position;
        Debug.Log("PHASE4 TURN START: (0,0) -> (0,100) -> (100,100); automated control; normal physics; no teleport; not manual driving");
    }

    private void LateUpdate()
    {
        if (body == null || Passed) return;
        Vector3 world = body.position;
        var pos = new Vector2(world.x, world.z);
        distance += new Vector2(world.x - previous.x, world.z - previous.z).magnitude;
        previous = world;

        Vector2 from = path[segment], to = path[segment + 1];
        Vector2 step = to - from;
        float length = step.magnitude;
        Vector2 dir = step / length;
        float progress = Mathf.Clamp(Vector2.Dot(pos - from, dir), 0f, length);
        if (segment == 0 && (Vector2.Distance(pos, to) < 7.5f || progress >= length - 1f))
        {
            segment = 1;
            from = path[1]; to = path[2]; step = to - from; length = step.magnitude; dir = step / length;
            progress = Mathf.Clamp(Vector2.Dot(pos - from, dir), 0f, length);
            Debug.Log($"PHASE4 TURN JUNCTION: reached corner; position={world.ToString("F2")}; speed={car.SpeedKmh:F1}km/h");
        }

        float headingEast = Vector3.Dot(Vector3.ProjectOnPlane(body.transform.forward, Vector3.up).normalized, Vector3.right);
        if (segment == 1 && world.x >= 8f && Mathf.Abs(world.z - 100f) <= 7f && headingEast > .65f)
            passedTurn = true;
        if (passedTurn && world.x >= 96f && Mathf.Abs(world.z - 100f) <= 5f)
        {
            throttle.SetValue(car, 0f);
            steering.SetValue(car, 0f);
            brake.SetValue(car, true);
            handbrake.SetValue(car, false);
            Passed = true;
            Debug.Log($"PHASE4 TURN PASS: reached eastern end after right turn; distance={distance:F1}m; position={world.ToString("F2")}; speed={car.SpeedKmh:F1}km/h; automated inputs; no teleports");
            return;
        }

        float remaining = length - progress;
        float look = Mathf.Clamp(7f + car.SpeedKmh * .1f, 9f, 15f);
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
        float targetSpeed = segment == 0 && remaining < 45f ? 21f : 35f;
        throttle.SetValue(car, car.SpeedKmh < targetSpeed - 2f ? .7f : 0f);
        steering.SetValue(car, turn);
        brake.SetValue(car, car.SpeedKmh > targetSpeed + 2f);
        handbrake.SetValue(car, false);
        if (Time.realtimeSinceStartup >= nextLog)
        {
            nextLog = Time.realtimeSinceStartup + 5f;
            Debug.Log($"PHASE4 TURN PROGRESS: leg={segment + 1}; distance={distance:F1}m; position={world.ToString("F2")}; speed={car.SpeedKmh:F1}km/h; rightTurnConfirmed={passedTurn}");
        }
    }
}
