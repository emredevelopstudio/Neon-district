using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Ordered, directed gate timing. Time values are monotonic seconds supplied by the caller.</summary>
public sealed class NeonRidgeTiming
{
    public enum RaceMode { Free, TimeAttack, TimedRace, Training }
    public readonly struct Gate
    {
        public readonly Vector3 position, forward, side;
        public Gate(Vector3 position, Vector3 forward)
        {
            this.position = position;
            this.forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            side = new Vector3(-this.forward.z, 0, this.forward.x);
        }
    }
    public RaceMode Mode { get; }
    public int TotalLaps { get; }
    public int LapsCompleted { get; private set; }
    public bool Finished { get; private set; }
    public bool LapValid { get; private set; } = true;
    public bool RaceValid { get; private set; } = true;
    public double LastLap { get; private set; }
    public double LastRawLap { get; private set; }
    public double LastPenalty { get; private set; }
    public double Penalty { get; private set; }
    public double RacePenalty { get; private set; }
    public double RawTotalTime => TotalTime - RacePenalty;
    public void AddPenalty(double value) { if (Started && !Finished && value > 0) { Penalty += value; RacePenalty += value; } }
    public double BestLap { get; private set; } = double.PositiveInfinity;
    public double TotalTime { get; private set; }
    public double[] Sectors { get; } = new double[3];
    public bool Started { get; private set; }
    public int AttemptVersion { get; private set; }
    private readonly Gate[] gates;
    private struct Crossing { public int index; public float fraction; public bool forward; }
    private readonly List<Crossing> crossings=new List<Crossing>(4);
    private int next;
    public bool AwaitingStartLine { get; private set; }
    private double lapStart, raceStart, sectorStart;
    private int sector;
    private const float GateHalfWidth = 7f;
    public double CurrentLap(double now) => Started && !Finished ? Math.Max(0, now - lapStart) : 0;
    public double RaceElapsed(double now) => !Started ? 0 : Finished ? TotalTime : Math.Max(0, now - raceStart);
    internal static bool SupportsTimedRace(int laps) => laps == 1 || laps == 3 || laps == 5 || laps == 10;

    public NeonRidgeTiming(RaceMode mode, int totalLaps, Gate[] orderedGates)
    {
        if (orderedGates == null || orderedGates.Length < 6 || orderedGates.Length % 3 != 0)
            throw new ArgumentException("At least six gates, divisible by three, required");
        if (mode == RaceMode.TimedRace && !SupportsTimedRace(totalLaps))
            throw new ArgumentOutOfRangeException(nameof(totalLaps));
        Mode = mode; TotalLaps = totalLaps; gates = (Gate[])orderedGates.Clone();
    }
    public void Begin(double now)
    {
        AwaitingStartLine = false;
        AttemptVersion++; Started = true; Finished = false; LapsCompleted = 0; LastLap = 0; BestLap = double.PositiveInfinity;
        Penalty = RacePenalty = LastPenalty = 0; raceStart = lapStart = sectorStart = now; next = 1; sector = 0; LapValid = true; RaceValid = true;
        Array.Clear(Sectors, 0, Sectors.Length);
    }
    public void BeginFromGrid(double now)
    {
        Begin(now);
        AwaitingStartLine = true;
        next = 0;
    }
    public void Invalidate() { LapValid = false; RaceValid = false; }
    // A swept line segment catches a gate crossed between physics frames. Gates
    // crossed in the wrong order or backward invalidate the current lap.
    public void Advance(Vector3 previous, Vector3 current, double previousTime, double now)
    {
        if (!Started || Finished) return;
        if (!Finite(previous)||!Finite(current)||now<=previousTime||double.IsNaN(now)||double.IsInfinity(now)||double.IsNaN(previousTime)||double.IsInfinity(previousTime))
        {Invalidate();return;}
        if (Vector3.Distance(previous,current) > 155*(now-previousTime)+2) { Invalidate(); return; }
        crossings.Clear();
        for (int i = 0; i < gates.Length; i++)
        {
            Gate gate = gates[i];
            float a = Vector3.Dot(previous - gate.position, gate.forward);
            float b = Vector3.Dot(current - gate.position, gate.forward);
            if ((a < 0 && b >= 0) || (a > 0 && b <= 0))
            {
                float fraction = a / (a - b);
                Vector3 crossing = Vector3.Lerp(previous, current, fraction);
                Vector3 delta = crossing - gate.position;
                if (Mathf.Abs(Vector3.Dot(delta, gate.side)) > GateHalfWidth || Mathf.Abs(delta.y) > 5f) continue;
                crossings.Add(new Crossing{index=i,fraction=fraction,forward=b>a});
            }
        }
        crossings.Sort((a,b)=>a.fraction.CompareTo(b.fraction));
        foreach(var cross in crossings)
        {
                int i=cross.index;double timestamp = previousTime + (now - previousTime) * cross.fraction;
                if (i == 0 && next == 0 && cross.forward && AwaitingStartLine)
                {
                    AwaitingStartLine = false;
                    next = 1;
                    continue;
                }
                if (i != next || !cross.forward)
                {
                    Invalidate();
                    // A forward return to start after missing a gate discards the
                    // invalid lap and opens a fresh one; the race remains invalid.
                    if (i == 0 && cross.forward)
                    { AttemptVersion++; lapStart = sectorStart = timestamp; next = 1; sector = 0; LapValid = true; Penalty = 0; Array.Clear(Sectors, 0, Sectors.Length); }
                    continue;
                }
                if (i == 0)
                {
                    Sectors[2] = Math.Max(0, timestamp - sectorStart);
                    LastRawLap = Math.Max(0, timestamp - lapStart); LastPenalty = Penalty; LastLap = LastRawLap + Penalty;
                    if (LapValid) LapsCompleted++;
                    if (LapValid && Mode != RaceMode.Free && Mode != RaceMode.Training && LastLap < BestLap) BestLap = LastLap;
                    if (LapValid && Mode == RaceMode.TimedRace && LapsCompleted >= TotalLaps)
                    { Finished = true; TotalTime = Math.Max(0, timestamp - raceStart) + RacePenalty; return; }
                    AttemptVersion++; lapStart = sectorStart = timestamp; next = 1; sector = 0; LapValid = true; Penalty = 0;
                }
                else
                {
                    if (i == gates.Length / 3 || i == 2 * gates.Length / 3)
                    { Sectors[sector++] = Math.Max(0, timestamp - sectorStart); sectorStart = timestamp; }
                    next = (i + 1) % gates.Length;
                }
        }
    }
    static bool Finite(Vector3 p)=>!float.IsNaN(p.x)&&!float.IsInfinity(p.x)&&!float.IsNaN(p.y)&&!float.IsInfinity(p.y)&&!float.IsNaN(p.z)&&!float.IsInfinity(p.z);
}
