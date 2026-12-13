#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;

// Editmode raycast audit, not a vehicle driving or image-quality test.
public static class NeonPhase4NorthGroundValidation
{
    public static void Run()
    {
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        var streamer = UnityEngine.Object.FindFirstObjectByType<NeonWorldStreamer>();
        if (streamer == null || streamer.roadMaterial == null) throw new InvalidOperationException("PHASE4 NORTH GROUND: streamer missing");
        var roads = new GameObject("TEMP north ground roads");
        NeonOpenWorldRoads.BuildChunk(roads.transform,4,5,streamer.roadMaterial,streamer.markingMaterial);
        NeonOpenWorldRoads.BuildChunk(roads.transform,5,5,streamer.roadMaterial,streamer.markingMaterial);
        var install = typeof(NeonPhase4NorthGround).GetMethod("Install",BindingFlags.NonPublic|BindingFlags.Static);
        if (install == null) throw new InvalidOperationException("PHASE4 NORTH GROUND: installer missing");
        install.Invoke(null,null); Physics.SyncTransforms();
        var root=GameObject.Find("Phase 4 north frontage");
        if (root == null) throw new InvalidOperationException("PHASE4 NORTH GROUND: frontage missing");
        int probes=0;
        foreach (float side in new[] {-1f,1f}) foreach (float z in new[] {115f,120f,130f,140f,149f})
        {
            bool found=false;
            foreach (var hit in Physics.RaycastAll(new Vector3(side*10f,10f,z),Vector3.down,20f))
                if (hit.collider != null && hit.collider.name=="Phase 4 north frontage" && Mathf.Abs(hit.point.y-.089f)<.003f) found=true;
            if (!found) throw new InvalidOperationException($"PHASE4 NORTH GROUND: frontage gap at x={side*10f}, z={z}");
            probes++;
            foreach (var hit in Physics.RaycastAll(new Vector3(side*6f,10f,z),Vector3.down,20f))
                if (hit.collider != null && hit.collider.name=="Phase 4 north frontage")
                    throw new InvalidOperationException($"PHASE4 NORTH GROUND: frontage intrudes into traffic lane at z={z}");
            probes++;
        }
        Debug.Log($"PHASE4 NORTH GROUND PASS: {probes} frontage and traffic-lane collider probes; no driving or appearance claim");
        UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(roads);
    }
}
#endif
