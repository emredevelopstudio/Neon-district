#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEngine;

// EditMode raycast validation only: it does not claim a vehicle was driven.
public static class NeonPhase43RoadValidation
{
    private static readonly List<string> Errors = new List<string>();
    private static int roadSamples, sidewalkSamples;

    public static void Run()
    {
        Errors.Clear(); roadSamples = sidewalkSamples = 0;
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        var streamer = UnityEngine.Object.FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null || streamer.roadMaterial == null)
            throw new InvalidOperationException("Phase 4.3 roads: streamer or road material missing");
        var root = new GameObject("TEMP phase 4.3 road validation");
        NeonOpenWorldRoads.BuildChunk(root.transform, 4, 5, streamer.roadMaterial, streamer.markingMaterial);
        NeonOpenWorldRoads.BuildChunk(root.transform, 5, 5, streamer.roadMaterial, streamer.markingMaterial);
        Physics.SyncTransforms();

        // Test the full width, both T connections and the opened sidewalk.
        for (float x = .1f; x <= 106.1f; x += .5f)
            foreach (float offset in new[] { -3.6f, -1.8f, 0f, 1.8f, 3.6f }) Road(x, 155f + offset);
        for (float z = 107.1f; z <= 158.1f; z += .5f)
            foreach (float offset in new[] { -6.5f, -3f, 0f, 3f, 6.5f }) Road(100f + offset, z);
        foreach (float z in new[] {151.2f, 153f, 155f, 157f, 158.8f})
            foreach (float x in new[] {-.1f, .1f, 6.9f, 7.1f, 8.9f, 9.1f}) Road(x,z);

        for (float x = 16f; x < 90f; x += 2f)
        {
            Sidewalk(x, 150f); Sidewalk(x, 160f);
        }
        for (float z = 116f; z < 148f; z += 2f)
        {
            Sidewalk(92f, z); Sidewalk(108f, z);
        }
        Debug.Log($"PHASE43 ROAD {(Errors.Count == 0 ? "PASS" : "FAIL")}: {roadSamples} roadway and {sidewalkSamples} sidewalk probes; errors={Errors.Count}; raycasts only, no driving claim");
        foreach (string error in Errors) Debug.LogError("PHASE43 ROAD: " + error);
        if (Errors.Count > 0) throw new InvalidOperationException("Phase 4.3 road validation failed");
    }

    private static void Road(float x, float z)
    {
        roadSamples++;
        var roads = new HashSet<Collider>();
        foreach (RaycastHit hit in Physics.RaycastAll(new Vector3(x, 20f, z), Vector3.down, 40f))
        {
            if (hit.collider == null || hit.collider.isTrigger) continue;
            if (hit.collider.name.StartsWith("Roads ", StringComparison.Ordinal) &&
                Mathf.Abs(hit.point.y - NeonOpenWorldRoads.RoadHeight) < .004f) roads.Add(hit.collider);
            else if (hit.point.y > NeonOpenWorldRoads.RoadHeight + .035f)
                Error($"obstruction {hit.collider.name} at ({x:F2},{z:F2}) y={hit.point.y:F2}");
        }
        if (roads.Count != 1) Error($"expected one road collider, got {roads.Count} at ({x:F2},{z:F2})");
    }

    private static void Sidewalk(float x, float z)
    {
        sidewalkSamples++;
        bool found = false;
        foreach (RaycastHit hit in Physics.RaycastAll(new Vector3(x, 20f, z), Vector3.down, 40f))
            if (hit.collider != null && hit.collider.name == "Workshop crossing sidewalks" &&
                Mathf.Abs(hit.point.y - .09f) < .005f) found = true;
        if (!found) Error($"sidewalk missing at ({x:F2},{z:F2})");
    }

    private static void Error(string text) { if (Errors.Count < 60) Errors.Add(text); }
}
#endif
