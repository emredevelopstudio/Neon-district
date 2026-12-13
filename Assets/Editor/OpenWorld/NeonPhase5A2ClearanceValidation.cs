#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

// Read-only deterministic equivalence and microbenchmark; does not open/save a scene.
public static class NeonPhase5A2ClearanceValidation
{
    private static bool Same(float a, float b) => a.Equals(b);
    private static void Verify(Vector2 p)
    {
        float expected = NeonPhase5AIntegration.RoadClearanceLinearForValidation(p.x, p.y);
        float actual = NeonPhase5AIntegration.RoadClearance(p.x, p.y);
        if (!Same(expected, actual))
            throw new InvalidOperationException($"Indexed clearance differs at ({p.x:R},{p.y:R}): reference={expected:R}, indexed={actual:R}");
        float expectedBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 85f, expected));
        float actualBlend = NeonPhase5AIntegration.GroundBlend(p.x, p.y);
        if (!Same(expectedBlend, actualBlend))
            throw new InvalidOperationException($"Ground blend differs at ({p.x:R},{p.y:R})");
    }

    private static double Time(List<Vector2> points, bool indexed, out double checksum)
    {
        var watch = Stopwatch.StartNew();
        double sum = 0;
        foreach (Vector2 p in points)
            sum += indexed ? NeonPhase5AIntegration.RoadClearance(p.x, p.y)
                           : NeonPhase5AIntegration.RoadClearanceLinearForValidation(p.x, p.y);
        watch.Stop(); checksum = sum;
        return watch.Elapsed.TotalMilliseconds;
    }

    public static void Run()
    {
        var points = new List<Vector2>();
        var terrainQueries = new List<Vector2>();
        for (int iz = 0; iz <= 50; iz++) for (int ix = 0; ix <= 50; ix++)
        {
            float x = 1000f + ix * 20f, z = iz * 20f;
            terrainQueries.Add(new Vector2(x, z));
            terrainQueries.Add(new Vector2(x - 1f, z));
            terrainQueries.Add(new Vector2(x + 1f, z));
            terrainQueries.Add(new Vector2(x, z - 1f));
            terrainQueries.Add(new Vector2(x, z + 1f));
        }
        points.AddRange(terrainQueries);
        var random = new System.Random(52026);
        for (int i = 0; i < 30000; i++)
            points.Add(new Vector2(990f + (float)random.NextDouble() * 1020f, -10f + (float)random.NextDouble() * 1020f));
        // Probe both sides of every spatial bucket boundary and the four world edges.
        for (int i = 0; i <= 10; i++) for (int j = 0; j <= 10; j++)
        foreach (float dx in new[] { -.001f, 0f, .001f }) foreach (float dz in new[] { -.001f, 0f, .001f })
            points.Add(new Vector2(1000f + i * 100f + dx, j * 100f + dz));
        // Offsets exercise exact road-width and blend thresholds near sample points.
        foreach (var road in NeonPhase5AIntegration.PilotNetwork.Roads)
            for (int i = 0; i < road.Centerline.Count; i += 4)
            {
                Vector3 p = road.Centerline[i];
                foreach (float d in new[] { -130f, -85f, -30f, -5f, 0f, 5f, 30f, 85f, 130f })
                {
                    points.Add(new Vector2(p.x + d, p.z));
                    points.Add(new Vector2(p.x, p.z + d));
                }
            }
        foreach (Vector2 p in new[] { new Vector2(float.NaN, 500f), new Vector2(1500f, float.NaN),
                     new Vector2(float.PositiveInfinity, 500f), new Vector2(float.NegativeInfinity, 500f),
                     new Vector2(1500f, float.PositiveInfinity), new Vector2(1500f, float.NegativeInfinity) }) points.Add(p);
        foreach (Vector2 p in points) Verify(p);

        var benchmarkQueries = terrainQueries.FindAll(p => p.x >= 1000f && p.x <= 2000f && p.y >= 0f && p.y <= 1000f);
        long candidateTotal = 0; int candidateMaximum = 0, interiorCount = 0;
        foreach (Vector2 p in benchmarkQueries)
        {
            if (p.x < 1000f || p.x > 2000f || p.y < 0f || p.y > 1000f) continue;
            int count = NeonPhase5AIntegration.RoadClearanceCandidateCountForValidation(p.x, p.y);
            candidateTotal += count; candidateMaximum = Math.Max(candidateMaximum, count); interiorCount++;
        }
        // Warm both methods before timing; then three interleaved passes on the
        // same grid-plus-normal query sequence. These are editor CPU timings,
        // not measurements of complete chunk creation, FPS, or player hardware.
        double ignored;
        Time(benchmarkQueries, false, out ignored); Time(benchmarkQueries, true, out ignored);
        double linearMs = 0, indexedMs = 0, linearSum = 0, indexedSum = 0;
        for (int pass = 0; pass < 3; pass++)
        {
            linearMs += Time(benchmarkQueries, false, out linearSum);
            indexedMs += Time(benchmarkQueries, true, out indexedSum);
        }
        if (!linearSum.Equals(indexedSum)) throw new InvalidOperationException("Benchmark results differ.");
        Debug.Log($"PHASE5A2 CLEARANCE PASS: equalityPoints={points.Count}; terrainQueries={terrainQueries.Count}; interiorQueries={interiorCount}; segments={NeonPhase5AIntegration.RoadClearanceSegmentCountForValidation}; candidatesMean={(double)candidateTotal / interiorCount:F2}; candidatesMax={candidateMaximum}; linearMeanMs={linearMs / 3:F3}; indexedMeanMs={indexedMs / 3:F3}; passes=3; headless-editor microbenchmark, not chunk timing or FPS");
    }
}
#endif