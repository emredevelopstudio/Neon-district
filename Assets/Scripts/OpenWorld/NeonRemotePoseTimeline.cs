using System;
using UnityEngine;

// All samples share the server's timestamp. Repeated room reads don't restart
// the motion, and the render cursor never moves back when latency changes.
internal sealed class NeonRemotePoseTimeline
{
    private const int Capacity = 16;
    private readonly Sample[] samples = new Sample[Capacity];
    private int head, count;
    private double cursor = double.NaN;
    private float interval, delivery;

    private struct Sample
    {
        internal long at;
        internal Vector3 position, velocity;
        internal Quaternion rotation;
    }

    private Sample Get(int index) => samples[(head + index) % Capacity];

    internal bool Push(NeonVillaPresence.Peer peer, long serverNow, bool reset)
    {
        bool driving = peer.drive != null;
        var incoming = new Sample { at = peer.updatedAt, position = peer.WorldPosition, rotation = peer.WorldRotation,
            velocity = driving ? peer.drive.Velocity : Vector3.zero };
        float lag = Mathf.Clamp((serverNow - incoming.at) * .001f, 0f, .65f);
        if (!reset && count > 0)
        {
            var previous = Get(count - 1);
            if (incoming.at <= previous.at) return false;
            float gap = (incoming.at - previous.at) * .001f;
            float distance = Vector3.Distance(incoming.position, previous.position);
            float speed = driving ? Mathf.Max(previous.velocity.magnitude, incoming.velocity.magnitude) : 7f;
            reset = distance > (driving ? 6f : 2f) + speed * Mathf.Min(gap, 1.1f);
            if (!reset)
            {
                // Idle heartbeats aren't the moving packet rate. In particular
                // the first walking update after standing still is often seconds later.
                if (distance > .04f && gap <= (driving ? .45f : .75f) &&
                    (!driving || previous.velocity.sqrMagnitude > .09f))
                    interval = Mathf.Lerp(interval, Mathf.Clamp(gap, .045f, .55f), .25f);
                delivery = Mathf.Lerp(delivery, lag, lag > delivery ? .3f : .1f);
                if (!driving && gap <= .75f && distance > .04f)
                    incoming.velocity = Vector3.ClampMagnitude((incoming.position - previous.position) / gap, 7f);
            }
        }
        if (reset || count == 0)
        {
            head = count = 0;
            cursor = double.NaN;
            interval = driving ? .18f : .34f;
            delivery = lag;
            reset = true;
        }
        if (count == Capacity)
        {
            head = (head + 1) % Capacity;
            count--;
        }
        samples[(head + count++) % Capacity] = incoming;
        return reset;
    }

    internal void Evaluate(long serverNow, float elapsed, bool driving,
        out Vector3 position, out Quaternion rotation, out Vector3 velocity)
    {
        // Keep the epoch subtraction in double precision. A float at epoch
        // scale can't distinguish adjacent packets (or even adjacent seconds).
        double delayMs = Mathf.Clamp((interval * 1.3f + delivery + .055f) * 1000f,
            driving ? 210f : 370f, driving ? 740f : 1050f);
        double desired = serverNow - delayMs;
        if (double.IsNaN(cursor) || elapsed > 1f)
            cursor = desired;
        else
        {
            double dt = Math.Max(0, elapsed) * 1000;
            double correction = Math.Max(-dt * .12, Math.Min(dt * .12, (desired - (cursor + dt)) * .08));
            cursor += dt + correction;
        }

        var a = Get(0);
        for (int i = 1; i < count && cursor > a.at; i++)
        {
            var b = Get(i);
            if (cursor <= b.at)
            {
                float fraction = (float)((cursor - a.at) / (b.at - a.at));
                position = Vector3.LerpUnclamped(a.position, b.position, fraction);
                rotation = Quaternion.SlerpUnclamped(a.rotation, b.rotation, fraction);
                velocity = Vector3.LerpUnclamped(a.velocity, b.velocity, fraction);
                return;
            }
            a = b;
        }
        float extra = Mathf.Max(0, (float)((cursor - a.at) * .001));
        float maxExtra = driving ? .16f : .12f;
        // Decelerate into the hold instead of stopping at full speed when
        // packets disappear. Do not keep moving a stale collision proxy.
        float advance = Mathf.Min(extra, maxExtra);
        position = a.position + a.velocity * (advance * (1f - .5f * advance / maxExtra));
        rotation = a.rotation;
        velocity = a.velocity * Mathf.Clamp01(1f - extra / maxExtra);
    }
}
