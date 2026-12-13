#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Inspect the production paint meshes across render-section and kilometre
// boundaries, without loading a scene or creating road props/colliders.
public static class NeonSpeedRoadMarkingsValidation
{
    private const float Tolerance = .003f;
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;

    public static void RunAll()
    {
        Run();
        // Paint-only edits change the source fingerprint. Reuse the existing
        // exact mesh comparison before refreshing the unrelated terrain cache.
        typeof(NeonAutobahnMainIntegration).GetMethod("RefreshRing", PrivateStatic).Invoke(null, null);
        NeonPhase43CameraValidation.Run();
    }

    public static void Run()
    {
        try
        {
            Require(Mathf.Abs(NeonPhase5A3Highway.LaneDashLength - 6f) < Tolerance &&
                Mathf.Abs(NeonPhase5A3Highway.LaneDashPeriod - 18f) < Tolerance,
                "Motorway dashes must use the intended 6m paint / 12m gap rhythm");
            int count = CheckRange(NeonPhase5A3Highway.StartX, -2875f);
            count += CheckRange(2875f, NeonPhase5A3Highway.EndX);
            Debug.Log("SPEED ROAD MARKINGS PASS: " + count +
                " actual lane-dash runs on both carriageways; 6m paint / 12m gaps, world phase retained across 125m sections and the -3000m chunk seam, terminal boundaries checked; no scene or preference writes");
        }
        catch (Exception error)
        {
            Debug.LogError("SPEED ROAD MARKINGS FAIL: " + error);
            throw;
        }
    }

    private static int CheckRange(float start, float end)
    {
        Type highway = typeof(NeonPhase5A3Highway);
        Type builder = highway.GetNestedType("Builder", BindingFlags.NonPublic);
        MethodInfo generate = highway.GetMethod("MainRoad", PrivateStatic);
        Require(builder != null && generate != null, "Production motorway mesh generator missing");
        MethodInfo buildMesh = builder.GetMethod("Mesh", BindingFlags.Public | BindingFlags.Instance);
        Require(buildMesh != null, "Production mesh output missing");
        var lanes = new[] { new List<Vector2>(), new List<Vector2>() };
        for (float from = start; from < end - Tolerance;)
        {
            float to = Mathf.Min((Mathf.Floor(from / 125f) + 1f) * 125f, end);
            var builders = new object[6];
            for (int i = 0; i < builders.Length; i++)
                builders[i] = Activator.CreateInstance(builder, new object[] { Vector3.zero });
            generate.Invoke(null, new[] { builders[0], builders[1], builders[2], builders[3], builders[4], builders[5], (object)from, to });
            Mesh paint = (Mesh)buildMesh.Invoke(builders[1], new object[] { "Temporary speed marking mesh" });
            try
            {
                Vector3[] vertices = paint.vertices;
                Require(vertices.Length % 4 == 0, "Paint output no longer consists of independent quads");
                for (int i = 0; i < vertices.Length; i += 4)
                {
                    float lateral = 0f, lo = float.PositiveInfinity, hi = float.NegativeInfinity;
                    for (int j = 0; j < 4; j++)
                    {
                        Vector3 p = vertices[i + j];
                        lateral += (p.z - NeonPhase5A3Highway.CenterZ(p.x)) * .25f;
                        lo = Mathf.Min(lo, p.x); hi = Mathf.Max(hi, p.x);
                    }
                    if (Mathf.Abs(Mathf.Abs(lateral) - 5.5f) > .02f) continue;
                    Require(hi > lo && lo >= from - Tolerance && hi <= to + Tolerance,
                        "Lane dash escaped its source render section");
                    Require(Mathf.Abs(Mathf.Abs(vertices[i + 2].z - vertices[i].z) - .16f) < Tolerance,
                        "Lane-divider paint width changed");
                    lanes[lateral < 0f ? 0 : 1].Add(new Vector2(lo, hi));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(paint); }
            from = to;
        }
        var expected = new List<Vector2>();
        for (float station = NeonPhase5A3Highway.StartX; station < end; station += 18f)
        {
            float lo = Mathf.Max(start, station), hi = Mathf.Min(end, station + 6f);
            if (hi > lo + Tolerance) expected.Add(new Vector2(lo, hi));
        }
        foreach (var lane in lanes)
        {
            lane.Sort((a, b) => a.x.CompareTo(b.x));
            var merged = new List<Vector2>();
            foreach (Vector2 interval in lane)
            {
                if (merged.Count > 0 && interval.x <= merged[merged.Count - 1].y + Tolerance)
                {
                    Vector2 previous = merged[merged.Count - 1];
                    Require(interval.x >= previous.y - Tolerance, "Duplicate or overlapping dash geometry");
                    merged[merged.Count - 1] = new Vector2(previous.x, Mathf.Max(previous.y, interval.y));
                }
                else merged.Add(interval);
            }
            Require(merged.Count == expected.Count,
                $"Incorrect dash count across [{start},{end}]: generated={merged.Count}, expected={expected.Count}");
            for (int i = 0; i < expected.Count; i++)
                Require(Vector2.Distance(merged[i], expected[i]) < Tolerance,
                    $"Dash {i} has wrong length/gap/phase: generated={merged[i]}, expected={expected[i]}");
        }
        return expected.Count * 2;
    }

    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }
}
#endif
