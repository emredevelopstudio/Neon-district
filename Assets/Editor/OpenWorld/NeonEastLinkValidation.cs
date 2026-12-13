using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonEastLinkValidation
{
    public static void BuildWindows()
    {
        Check();
        NeonRoadSurfaceAssets.RefreshIdenticalTerrainManifest();
        BakeLinkTiles();
        NeonOpenWorldEditor.BuildWindows();
        Debug.Log("OSTZUBRINGER WINDOWS BUILD PASS");
    }

    public static void Check()
    {
        var gps = new NeonGpsRoute();
        Vector3 city = NeonTuningWorkshop.BayCenter + Vector3.up * .8f;
        Vector3 a7 = NeonPhase5A3Highway.LanePoint(3450, -1, 1) + Vector3.up * .8f;
        Vector3 suzuka = NeonEastLink.SuzukaArrival;
        Vector3 ring = NeonRingCircuit.Entrance;
        foreach (var start in new[] { city, a7 })
        foreach (var goal in new[] { suzuka, ring })
        {
            Require(gps.CalculateFastest(start, new Vector2(goal.x, goal.z), NeonGpsRoute.TargetLevel.Ground), "missing public route");
            Require(Vector3.Distance(gps.WorldPoints[gps.WorldPoints.Count - 1], goal) < 6f, "GPS does not arrive at the public entrance");
            bool onLink = false, usesSuzukaBend = false;
            foreach (var point in gps.WorldPoints)
            {
                onLink |= Mathf.Abs(point.x - 4000) < 6f && point.z < 2300f;
                usesSuzukaBend |= point.x > 4030 && point.x < 4470 && point.z < -1540 && point.z > -1980;
            }
            Require(onLink, "planned raceway route does not use the east link");
            if (goal == suzuka)
            {
                Require(usesSuzukaBend, "Suzuka route misses its new curve");
                Require(gps.Distance < 9000f, "Suzuka route detours beyond its public gate");
            }
            if (start == a7) Require(gps.NextSign != null && gps.NextSign.Contains(NeonEastLink.RaceExit), "A7 exit instruction does not match the sign");
            Debug.Log($"OSTZUBRINGER GPS PASS {start} -> {goal}: {gps.Distance:F0} m, {gps.EstimatedSeconds:F1} s estimate, first sign {gps.NextSign}");
        }

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject("East link surface audit");
        try
        {
            for (int x = 8; x <= 9; x++)
            for (int z = 2; z <= 5; z++)
                NeonOpenWorldRoads.BuildChunk(root.transform, x, z, NeonRoadSurface.Shared, NeonRoadSurface.WhitePaint);
            Physics.SyncTransforms();
            int samples = 0;
            foreach (var road in NeonPhase5A2RegionalRoads.Roads)
            {
                if (!NeonEastLink.IsConnector(road.Id)) continue;
                for (int i = 0; i <= 500; i++)
                foreach (float offset in new[] { -5.5f, -3.5f, 0, 3.5f, 5.5f })
                {
                    Vector3 p = road.Point(i / 500f, NeonPhase5A2RegionalRoads.Radius + offset);
                    int hits = 0;
                    foreach (var hit in Physics.RaycastAll(p + Vector3.up * .12f, Vector3.down, .18f))
                        if (Mathf.Abs(hit.point.y - p.y) < .006f && !hit.collider.isTrigger && hit.normal.y > .99f) hits++;
                    Require(hits > 0, "road surface missing at " + p);
                    Require(OpenWorldLandscape.BaseGroundSurfaceHeight(p.x, p.z) < p.y - .03f, "terrain above road at " + p);
                    samples++;
                }
            }
            Debug.Log($"OSTZUBRINGER SURFACE PASS: {samples} collider and terrain probes across both new bends.");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    private static void BakeLinkTiles()
    {
        var bakeTile = typeof(NeonLandscapeValidation).GetMethod("BakeTile", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (var road in NeonPhase5A2RegionalRoads.Roads)
        {
            if (!NeonEastLink.IsConnector(road.Id)) continue;
            int x = road.ChunkX, z = road.ChunkZ;
            var root = new GameObject("East link terrain cache");
            try
            {
                OpenWorldLandscape.Generate(root.transform, x, z);
                NeonOpenWorldRoads.BuildChunk(root.transform, x, z, NeonRoadSurface.Shared, NeonRoadSurface.WhitePaint);
                NeonLandscapeSurface.Build(root.transform, x, z);
                bakeTile.Invoke(null, new object[] { root.transform, x, z });
                var tile = AssetDatabase.LoadAssetAtPath<NeonLandscapeTile>($"Assets/Resources/NeonLandscapeCache/Chunk{x}_{z}.asset");
                AssetDatabase.SaveAssetIfDirty(tile);
                Debug.Log($"OSTZUBRINGER LANDSCAPE CACHE {x},{z}");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("East link: " + message);
    }
}
