using System;
using System.Diagnostics;
using UnityEngine;

// Explicit performance diagnostics only. Normal requests are passed through;
// sampling never writes files or changes a probe's visual settings.
public static class NeonReflectionCaptureTelemetry
{
    [Flags] public enum Owner { Sky = 1, City = 2, VillaLuxury = 4, VillaSurface = 8 }
    struct Pending { public ReflectionProbe probe; public int id; public Owner owner; public double started; }
    public struct Snapshot
    {
        public int requestFrame, frameRequests, totalRequests, requestOwners, pendingCount, pendingOwners, dropped;
        public double requestMs;
    }
    static readonly bool enabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-performance-qa") >= 0;
    static readonly Pending[] pending = new Pending[64];
    static Snapshot state;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { Array.Clear(pending, 0, pending.Length); state = new Snapshot { requestFrame = -1 }; }

    public static int Request(ReflectionProbe probe, Owner owner)
    {
        if (!enabled) return probe.RenderProbe();
        long started = Stopwatch.GetTimestamp();
        int id = probe.RenderProbe();
        double elapsed = (Stopwatch.GetTimestamp() - started) * 1000d / Stopwatch.Frequency;
        if (state.requestFrame != Time.frameCount)
        {
            state.requestFrame = Time.frameCount; state.frameRequests = 0;
            state.requestMs = 0; state.requestOwners = 0;
        }
        state.frameRequests++; state.totalRequests++;
        state.requestMs += elapsed; state.requestOwners |= (int)owner;
        for (int i = 0; i < pending.Length; i++)
            if (pending[i].probe == probe) pending[i] = default;
        if (id >= 0)
        {
            for (int i = 0; i < pending.Length; i++)
                if (pending[i].probe == null)
                {
                    pending[i] = new Pending { probe = probe, id = id, owner = owner, started = Time.realtimeSinceStartupAsDouble };
                    return id;
                }
            state.dropped++;
        }
        return id;
    }

    public static Snapshot Sample()
    {
        if (!enabled) return default;
        state.pendingCount = state.pendingOwners = 0;
        for (int i = 0; i < pending.Length; i++)
        {
            var item = pending[i];
            if (item.probe == null) continue;
            if (Time.realtimeSinceStartupAsDouble - item.started > 30 || item.probe.IsFinishedRendering(item.id))
            { pending[i] = default; continue; }
            state.pendingCount++; state.pendingOwners |= (int)item.owner;
        }
        return state;
    }
}
