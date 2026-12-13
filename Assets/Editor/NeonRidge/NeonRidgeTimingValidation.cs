#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public static class NeonRidgeTimingValidation
{
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Cross(NeonRidgeTiming timing, int n, double now, bool reverse = false)
    {
        Vector3 p = new Vector3(n * 100f, 0, 0);
        Vector3 d = Vector3.right * (reverse ? -1 : 1);
        timing.Advance(p - d, p + d, now - 1, now + 1);
    }
    public static void Run()
    {
        try
        {
            var gates = new NeonRidgeTiming.Gate[6];
            for (int i = 0; i < gates.Length; i++) gates[i] = new NeonRidgeTiming.Gate(new Vector3(i * 100f, 0, 0), Vector3.right);
            var race = new NeonRidgeTiming(NeonRidgeTiming.RaceMode.TimedRace, 1, gates);
            race.Begin(0);
            for (int i = 1; i < 6; i++) Cross(race, i, 10 * i);
            Cross(race, 0, 60);
            Check(race.Finished && race.LapsCompleted == 1 && Math.Abs(race.TotalTime - 60) < .001, "valid race finish");
            Check(Math.Abs(race.BestLap - 60) < .001 && Math.Abs(race.Sectors[0] - 20) < .001 && Math.Abs(race.Sectors[1] - 20) < .001 && Math.Abs(race.Sectors[2] - 20) < .001, "sector split");
            foreach (int count in new[] { 1, 3, 5, 10 })
            {
                var multi = new NeonRidgeTiming(NeonRidgeTiming.RaceMode.TimedRace, count, gates); multi.Begin(0);
                for (int lap = 0; lap < count; lap++)
                {
                    for (int i = 1; i < 6; i++) Cross(multi, i, lap * 60 + 10 * i);
                    Cross(multi, 0, (lap + 1) * 60);
                    Check(multi.LapsCompleted == lap + 1 && multi.Finished == (lap + 1 == count), "race lap count " + count);
                }
                Check(Math.Abs(multi.TotalTime - count * 60) < .001, "race duration " + count);
            }
            var invalid = new NeonRidgeTiming(NeonRidgeTiming.RaceMode.TimedRace, 1, gates);
            invalid.Begin(0); Cross(invalid, 2, 1); Check(!invalid.LapValid, "out of order invalidation");
            for (int i = 1; i < 6; i++) Cross(invalid, i, 10 * i);
            Cross(invalid, 0, 60);
            Check(!invalid.Finished && invalid.LapsCompleted == 0 && double.IsPositiveInfinity(invalid.BestLap), "invalid lap excluded");
            for (int i = 1; i < 6; i++) Cross(invalid, i, 60 + 10 * i);
            Cross(invalid, 0, 120); Check(invalid.Finished && invalid.LapsCompleted == 1 && !invalid.RaceValid, "valid lap after invalid lap");
            var skipped = new NeonRidgeTiming(NeonRidgeTiming.RaceMode.TimeAttack, 0, gates);
            skipped.Begin(0); Cross(skipped, 1, 10); Cross(skipped, 3, 30); Cross(skipped, 0, 60);
            Check(skipped.LapValid && !skipped.RaceValid && skipped.LapsCompleted == 0, "missed gate must reset at finish");
            for (int i = 1; i < 6; i++) Cross(skipped, i, 60 + 10 * i);
            Cross(skipped, 0, 120); Check(skipped.LapsCompleted == 1 && Math.Abs(skipped.BestLap - 60) < .001, "recovery after missed gate");
            var reverse = new NeonRidgeTiming(NeonRidgeTiming.RaceMode.TimeAttack, 0, gates);
            reverse.Begin(0); Cross(reverse, 1, 10, true); Check(!reverse.LapValid, "reverse crossing invalidation");
            Debug.Log("NEON RIDGE TIMING PASS valid/invalid/reverse/sector/race");
        }
        catch (Exception e) { Debug.LogError("NEON RIDGE TIMING FAIL " + e); EditorApplication.Exit(1); return; }
        EditorApplication.Exit(0);
    }
}
#endif
