#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Batch-only integration check. Generates disposable production chunks in an
// empty unsaved scene; no vehicle, scene, preferences, or build is written.
public static class NeonPhase5A1GeometryValidation
{
    private static int samples, duplicates, missing, obstacles, trunks;
    private static readonly List<string> failures = new List<string>();
    private static void Require(bool condition, string message)
    { if (!condition && failures.Count < 80) failures.Add(message); }
    private static Material Mat(string path)
    {
        var result = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (result == null) throw new InvalidOperationException("Missing material " + path);
        return result;
    }
    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode required; open scenes are never discarded interactively.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene: refusing to discard it.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        failures.Clear(); samples = duplicates = missing = obstacles = trunks = 0;
        var asphalt = Mat("Assets/NeonDistrictPrototype/MaterialsV4/asphalt_02.mat");
        var grass = Mat("Assets/NeonDistrictPrototype/MaterialsV4/grass005.mat");
        var bark = Mat("Assets/NeonDistrictPrototype/Materials/EnvTreeBark.mat");
        var leaves = Mat("Assets/NeonDistrictPrototype/Materials/EnvFoliage.mat");
        var brick = Mat("Assets/NeonDistrictPrototype/MaterialsV4/brick_wall_001.mat");
        var window = Mat("Assets/NeonDistrictPrototype/Materials/EnvWindow.mat");
        var pavement = Mat("Assets/NeonDistrictPrototype/MaterialsV4/concrete_wall_001.mat");
        var paint = Mat("Assets/NeonDistrictPrototype/Materials/EnvRoadWhite.mat");
        var parent = new GameObject("TEMP Phase5A1 world collision check");
        try
        {
            foreach (var c in new[] { new Vector2Int(6,5),new Vector2Int(5,5),new Vector2Int(7,5),new Vector2Int(6,4),new Vector2Int(6,6) })
            {
                var chunk = new GameObject($"Chunk {c.x:D2}-{c.y:D2}"); chunk.transform.SetParent(parent.transform, false);
                OpenWorldLandscape.Generate(chunk.transform, c.x, c.y, grass, bark, leaves, brick, window);
                NeonOpenWorldRoads.BuildChunk(chunk.transform, c.x, c.y, asphalt, paint);
                if (c.x == 6 && c.y == 5)
                    NeonPhase5ARoadMeshes.Build(NeonPhase5AIntegration.PilotNetwork, chunk.transform, asphalt, pavement, paint, true);
            }
            Physics.SyncTransforms();
            foreach (var road in NeonPhase5AIntegration.PilotNetwork.Roads)
            {
                for (int i = 1; i < road.Centerline.Count; i++)
                {
                    Vector3 a = road.Centerline[i-1], b = road.Centerline[i];
                    Vector3 tangent = (b-a).normalized, right = new Vector3(tangent.z, 0f, -tangent.x);
                    foreach (float t in new[] { .17f, .43f, .71f })
                    foreach (float offset in new[] { -.30f, 0f, .30f })
                        Probe(Vector3.Lerp(a,b,t) + right * (road.Width * offset), road.Id);
                }
            }
            foreach (var n in NeonPhase5AIntegration.PilotNetwork.Nodes)
            {
                if (n.Kind != NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort) continue;
                bool vertical = Mathf.Abs(n.Position.x - 1000f) < .01f || Mathf.Abs(n.Position.x - 2000f) < .01f;
                float sign = (Mathf.Abs(n.Position.x - 2000f) < .01f || Mathf.Abs(n.Position.z - 1000f) < .01f) ? -1f : 1f;
                foreach (float along in new[] { -6.85f, -3.5f, -.15f, .15f, 3.5f, 6.85f, 7.15f, 9f, 14f, 20f })
                foreach (float side in new[] { -3.5f, 0f, 3.5f })
                {
                    Vector3 p = n.Position + (vertical ? new Vector3(sign*along,0,side) : new Vector3(side,0,sign*along));
                    Probe(p, n.Id + " seam");
                }
                foreach (float along in new[] { -25f,-12f,-7.15f,-3.5f,.15f,3.5f,7.15f,12f,25f })
                foreach (float side in new[] { -3.5f,3.5f })
                    Probe(n.Position + (vertical ? new Vector3(side,0,along) : new Vector3(along,0,side)), n.Id + " legacy");
            }
            foreach (MeshFilter f in parent.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.name != "Tree trunks" || f.sharedMesh == null) continue;
                Vector3[] vertices = f.sharedMesh.vertices;
                for (int i=0; i+8<vertices.Length; i+=18)
                {
                    Vector3 p = f.transform.TransformPoint((vertices[i]+vertices[i+8])*.5f);
                    if (p.x < 1000f || p.x > 2000f || p.z < 0f || p.z > 1000f) continue;
                    trunks++;
                    Require(NeonPhase5AIntegration.RoadClearance(p.x,p.z) >= 4.9f, "tree intersects pilot corridor " + p);
                }
            }
            Debug.Log($"PHASE5A1 GEOMETRY {(failures.Count == 0 ? "PASS" : "FAIL")}: samples={samples}; missing={missing}; duplicates={duplicates}; obstacles={obstacles}; pilotTrunks={trunks}; errors={failures.Count}; five generated terrain/road chunks, all four ports; no vehicle drive");
            foreach (string f in failures) Debug.LogError("PHASE5A1 GEOMETRY: " + f);
            if (failures.Count != 0) throw new InvalidOperationException("Phase5A1 geometry failed; see log.");
        }
        finally { UnityEngine.Object.DestroyImmediate(parent); }
    }
    private static void Probe(Vector3 p, string label)
    {
        samples++;
        RaycastHit[] hits = Physics.RaycastAll(new Vector3(p.x, 100f, p.z), Vector3.down, 200f);
        var surfaces = new HashSet<Collider>();
        bool obstruction = false;
        foreach (var h in hits)
        {
            if (h.collider == null) continue;
            string name = h.collider.name;
            bool road = name.StartsWith("Roads ", StringComparison.Ordinal) || name == "Phase 5A road surface";
            if (road && Mathf.Abs(h.point.y - NeonOpenWorldRoads.RoadHeight) < .04f) surfaces.Add(h.collider);
            else if (!road && h.point.y > NeonOpenWorldRoads.RoadHeight + .06f) obstruction = true;
        }
        if (surfaces.Count == 0) { missing++; Require(false, "no road at " + label + " " + p); }
        if (surfaces.Count > 1) { duplicates++; Require(false, "overlapping road colliders at " + label + " " + p); }
        if (obstruction) { obstacles++; Require(false, "terrain or object above road at " + label + " " + p); }
    }
}
#endif

