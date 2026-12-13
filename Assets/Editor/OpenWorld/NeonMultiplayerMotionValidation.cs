#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

// Deterministic motion and physics checks; the rendered Windows probe measures
// the real game loop separately, with delayed REST snapshots.
public static class NeonMultiplayerMotionValidation
{
    private const long Epoch = 1700000000000;

    public static void Run()
    {
        Timeline(15);
        Timeline(30);
        Timeline(60);
        Timeline(120);
        WalkingAndTeleport();
        Contact();
        Debug.Log("MULTIPLAYER MOTION PASS: 15/30/60/120 FPS, jitter and lost packets, walk, warp, contact and ghost");
    }

    private static NeonVillaPresence.Peer Peer(long at, Vector3 position, Vector3 velocity, bool drive = true, bool ghost = false)
    {
        var local = NeonMeditationVilla.Local(position);
        return new NeonVillaPresence.Peer { name = "Probe", vehicle = "bmw", updatedAt = at, ghost = ghost,
            x = local.x, y = local.y, z = local.z, yaw = 0,
            drive = drive ? new NeonVillaPresence.DrivePose { vx = velocity.x, vy = velocity.y, vz = velocity.z } : null };
    }

    private static void Timeline(int fps)
    {
        var timeline = new NeonRemotePoseTimeline();
        var speed = new Vector3(0, 0, 35);
        timeline.Push(Peer(Epoch, Vector3.zero, speed), Epoch, true);
        int packet = 1;
        Vector3 prior = default;
        for (int frame = 1; frame <= fps * 6; frame++)
        {
            int now = (int)(frame * 1000d / fps);
            while (packet < 45 && now >= packet * 100 + 50 + packet % 3 * 27)
            {
                if (packet % 9 != 3) // A dropped snapshot between good packets.
                    timeline.Push(Peer(Epoch + packet * 100, speed * (packet * .1f), speed), Epoch + now, false);
                packet++;
            }
            timeline.Evaluate(Epoch + now, 1f / fps, true, out var position, out _, out var velocity);
            Require(position.z + .01f >= prior.z, "Remote car moved backwards at " + fps + " FPS.");
            if (now >= 1200 && now <= 4300)
                Require(Mathf.Abs((position.z - prior.z) - speed.z / fps) <= Mathf.Max(.10f, .15f * speed.z / fps),
                    "Remote step outside speed tolerance at " + fps + " FPS: " + (position.z - prior.z));
            if (now >= 5500) Require(velocity.sqrMagnitude < .0001f, "Stale remote car kept moving.");
            Require(position.z <= speed.z * 4.49f + .1f, "Extrapolation exceeded its bound.");
            prior = position;
        }
    }

    private static void WalkingAndTeleport()
    {
        var timeline = new NeonRemotePoseTimeline();
        timeline.Push(Peer(Epoch, Vector3.zero, Vector3.zero, false), Epoch, true);
        for (int i = 1; i <= 10; i++)
            timeline.Push(Peer(Epoch + i * 200, Vector3.forward * i * .4f, Vector3.zero, false), Epoch + i * 200 + 30, false);
        timeline.Evaluate(Epoch + 2030, .02f, false, out var position, out _, out var velocity);
        Require(position.z > 2 && position.z < 4 && velocity.z > 1.9f, "Walking pose did not interpolate.");
        bool reset = timeline.Push(Peer(Epoch + 2150, Vector3.forward * 85, Vector3.zero, false), Epoch + 2160, false);
        timeline.Evaluate(Epoch + 2160, .02f, false, out position, out _, out velocity);
        Require(reset && Mathf.Abs(position.z - 85) < .02f && velocity.sqrMagnitude < .01f, "Teleport was blended through the world.");
    }

    private static void Contact()
    {
        var previous = Physics.simulationMode;
        var local = new GameObject("Contact validation driver");
        NeonVillaRemotePlayer remote = null;
        try
        {
            Physics.simulationMode = SimulationMode.Script;
            var chassis = local.AddComponent<BoxCollider>();
            chassis.size = new Vector3(1.8f, 1.2f, 4f);
            var body = local.AddComponent<Rigidbody>();
            body.useGravity = false;
            remote = new NeonVillaRemotePlayer(Peer(Epoch, Vector3.forward * 3.9f, Vector3.zero), Epoch);
            body.linearVelocity = Vector3.forward * 14;
            remote.ApplyVehicleContact(body, chassis, Epoch);
            Physics.Simulate(.02f);
            float afterImpact = body.linearVelocity.z;
            Require(afterImpact < 10 && afterImpact >= 5.95f, "Contact did not apply a bounded impact.");
            remote.ApplyVehicleContact(body, chassis, Epoch + 20);
            Physics.Simulate(.02f);
            float afterOverlap = body.linearVelocity.z;
            Require(afterImpact - afterOverlap <= .66f, "Overlapping cars repeatedly applied the full impact.");
            remote.ApplyVehicleContact(body, chassis, Epoch + 700);
            Physics.Simulate(.02f);
            Require(Mathf.Abs(body.linearVelocity.z - afterOverlap) < .001f, "Stale position still produced a collision.");
            remote.Receive(Peer(Epoch + 710, local.transform.position + Vector3.forward * 3.7f, Vector3.zero, ghost: true), Epoch + 710);
            remote.ApplyVehicleContact(body, chassis, Epoch + 710);
            Physics.Simulate(.02f);
            Require(Mathf.Abs(body.linearVelocity.z - afterOverlap) < .001f, "Ghost still produced a collision.");
        }
        finally
        {
            Physics.simulationMode = previous;
            if (remote != null)
            {
                var root = GameObject.Find("Online-Spieler");
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
            }
            UnityEngine.Object.DestroyImmediate(local);
        }
    }

    private static void Require(bool result, string reason) { if (!result) throw new InvalidOperationException(reason); }
}
#endif
