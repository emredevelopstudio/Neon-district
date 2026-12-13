using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Independent, swept, directed checkpoint timing for the Neon Ring.</summary>
public sealed class NeonRingTiming
{
    public readonly struct Gate
    {
        public readonly Vector3 Position, Forward, Right;
        public readonly float HalfWidth;
        public Gate(Vector3 position, Vector3 forward, float halfWidth = 7.5f)
        {
            Position = position;
            Forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            if (!Finite(position) || !Finite(forward) || !Finite(halfWidth) || Forward.sqrMagnitude < .99f || halfWidth <= 0f)
                throw new ArgumentException("Invalid checkpoint");
            Right = Vector3.Cross(Vector3.up, Forward);
            HalfWidth = halfWidth;
        }
    }
    private readonly Gate[] gates;
    private struct Crossing { public int index; public float fraction; public bool forward; }
    private readonly List<Crossing> crossings = new List<Crossing>(4);
    private double lapStart, previousSector;
    private int next;
    private bool awaitingStartLine;
    public bool Started { get; private set; }
    public bool LapValid { get; private set; } = true;
    internal bool HadInvalidLap { get; private set; }
    public int LapsCompleted { get; private set; }
    public int NextCheckpoint => next;
    public bool AwaitingStartLine => awaitingStartLine;
    public double LastLap { get; private set; }
    public double LastRawLap { get; private set; }
    public double LastPenalty { get; private set; }
    public double Penalty { get; private set; }
    public void AddPenalty(double seconds) { if (Started && seconds > 0 && !double.IsInfinity(seconds) && !double.IsNaN(seconds)) Penalty += seconds; }
    public double BestLap { get; private set; } = double.PositiveInfinity;
    public readonly double[] Sectors = new double[3];
    public readonly double[] LastSectors = new double[3];
    public int GateCount => gates.Length;
    public int AttemptVersion { get; private set; }
    public double CurrentLap(double now) => Started ? Math.Max(0d, now - lapStart) : 0d;

    public NeonRingTiming(Gate[] checkpoints)
    {
        if (checkpoints == null || checkpoints.Length < 6 || checkpoints.Length % 3 != 0)
            throw new ArgumentException("Use at least six ordered checkpoints divisible by three");
        gates = (Gate[])checkpoints.Clone();
    }
    public void Invalidate() { if (Started) { LapValid = false; HadInvalidLap = true; } }
    public void Reset()
    {
        Started = false; LapValid = true; HadInvalidLap = false; LapsCompleted = 0; next = 0; awaitingStartLine = false;
        LastRawLap = LastPenalty = Penalty = 0d; LastLap = 0d; BestLap = double.PositiveInfinity; Array.Clear(Sectors, 0, Sectors.Length); Array.Clear(LastSectors, 0, LastSectors.Length);
    }
    private void Begin(double time)
    {
        AttemptVersion++; Started = true; LapValid = true; lapStart = previousSector = time; Penalty = 0;
        next = 1; awaitingStartLine = false; Array.Clear(Sectors, 0, Sectors.Length);
    }
    // A standing start runs the clock immediately, but the first line crossing
    // only arms checkpoint one and must not award a lap.
    public void BeginFromGrid(double time)
    {
        if (Started || double.IsNaN(time) || double.IsInfinity(time)) return;
        AttemptVersion++; Started = true; LapValid = true; lapStart = previousSector = time; Penalty = 0;
        next = 0; awaitingStartLine = true; Array.Clear(Sectors, 0, Sectors.Length);
    }
    public void Advance(Vector3 from, Vector3 to, double fromTime, double toTime)
    {
        if (!Finite(from) || !Finite(to) || !Finite(fromTime) || !Finite(toTime) || toTime <= fromTime)
        { Invalidate(); return; }
        // Match the generous local movement envelope used by Ridge. This does
        // not establish server authority; competitive results require simulation.
        if (Vector3.Distance(from, to) > 155 * (toTime - fromTime) + 2) { Invalidate(); return; }
        crossings.Clear();
        for (int i = 0; i < gates.Length; i++)
        {
            Gate gate = gates[i];
            float a = Vector3.Dot(from - gate.Position, gate.Forward);
            float b = Vector3.Dot(to - gate.Position, gate.Forward);
            if (!((a < 0f && b >= 0f) || (a > 0f && b <= 0f))) continue;
            float t = a / (a - b);
            Vector3 offset = Vector3.Lerp(from, to, t) - gate.Position;
            if (Mathf.Abs(Vector3.Dot(offset, gate.Right)) > gate.HalfWidth || Mathf.Abs(offset.y) > 3f) continue;
            crossings.Add(new Crossing { index = i, fraction = t, forward = b > a });
        }
        // The last gate and finish can share a physics step. Process their
        // positions along that step, not their indices in the checkpoint array.
        crossings.Sort((a, b) => a.fraction.CompareTo(b.fraction));
        foreach (var crossing in crossings)
        {
            int i = crossing.index;
            double time = fromTime + (toTime - fromTime) * crossing.fraction;
            if (!crossing.forward) { Invalidate(); continue; }
            if (!Started) { if (i == 0) Begin(time); continue; }
            if (i == 0 && next == 0 && awaitingStartLine) { awaitingStartLine = false; next = 1; continue; }
            if (i != next)
            {
                Invalidate();
                // Crossing the finish line starts a fresh attempt even after a shortcut.
                if (i == 0) Begin(time);
                continue;
            }
            if (i == 0)
            {
                double elapsed = time - lapStart;
                if (LapValid && elapsed > 0d)
                {
                    Sectors[2] = time - previousSector;
                    Array.Copy(Sectors, LastSectors, Sectors.Length);
                    LastRawLap = elapsed; LastPenalty = Penalty; LastLap = elapsed + Penalty; BestLap = Math.Min(BestLap, LastLap); LapsCompleted++;
                }
                Begin(time);
            }
            else
            {
                if (i == gates.Length / 3 || i == gates.Length * 2 / 3)
                {
                    int sector = i == gates.Length / 3 ? 0 : 1;
                    Sectors[sector] = time - previousSector; previousSector = time;
                }
                next = (i + 1) % gates.Length;
            }
        }
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
}
