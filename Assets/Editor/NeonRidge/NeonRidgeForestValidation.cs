#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Verifies the generated reference forest in the real runtime scene; it does
// not substitute for a rendered LOD comparison or a Player performance test.
[InitializeOnLoad]
public static class NeonRidgeForestValidation
{
    private const string Flag = "NeonRidgeForestValidation.Active";
    static NeonRidgeForestValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Ridge reference forest validation").AddComponent<NeonRidgeForestValidationRunner>();
        if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        Time.timeScale = 1;
        SessionState.SetBool(Flag, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonRidgeForestValidationRunner : MonoBehaviour
{
    private static readonly string[] Paths = {
        "NeonRidgeNature/pine_sapling_small/pine_sapling_small_LOD1",
        "NeonRidgeNature/pine_sapling_small/pine_sapling_small_LOD2",
        "NeonRidgeNature/tree_small_02/tree_small_02_LOD1",
        "NeonRidgeNature/tree_small_02/tree_small_02_LOD2",
        "NeonRidgeNature/fir_sapling_medium/fir_sapling_medium_LOD1",
        "NeonRidgeNature/fir_sapling_medium/fir_sapling_medium_LOD2"
    };
    private static readonly string[] PineNodes = { "pine_sapling_small_a", "pine_sapling_small_b", "pine_sapling_small_c" };
    private static readonly string[] FirNodes = { "fir_sapling_medium_a_LOD0", "fir_sapling_medium_b_LOD0", "fir_sapling_medium_c_LOD0" };

    private IEnumerator Start()
    {
        yield return null;
        NeonRidgeSession session = null;
        try
        {
            for (int i = 0; i < Paths.Length; i++)
            {
                var prefab = Resources.Load<GameObject>(Paths[i]);
                Require(prefab != null, "missing Resources prefab " + Paths[i]);
                if (i < 2)
                    foreach (string name in PineNodes) Require(HasUsableNode(prefab, name), "missing pine node " + name + " in " + Paths[i]);
                else if (i >= 4)
                    foreach (string name in FirNodes) Require(HasUsableNode(prefab, name), "missing fir node " + name + " in " + Paths[i]);
                // glTFast collapses the only broadleaf scene node into the
                // imported prefab root, named after the LOD file.
                else Require(HasUsableNode(prefab, prefab.name), "missing broadleaf root in " + Paths[i]);
            }
            var car = FindFirstObjectByType<PrototypeCarController>();
            Require(car != null, "car missing");
            session = car.GetComponent<NeonRidgeSession>();
            var body = car.GetComponent<Rigidbody>();
            Require(session != null && body != null, "session or rigidbody missing");
            body.position = NeonRidgeEntrance.Center + Vector3.up * .8f;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.transform.SetPositionAndRotation(body.position, body.rotation);
            Physics.SyncTransforms();
            Require(session.OpenEntrance() && session.StartRace(), "cannot enter track session");
            var circuit = FindFirstObjectByType<NeonRidgeCircuit>();
            Require(circuit != null, "circuit missing");
            Physics.SyncTransforms();
            int pine = 0, fir = 0, broadleaf = 0, groups = 0, texturedMaterials = 0;
            float worstGround = 0f, nearestRoad = float.PositiveInfinity, nearestPit = float.PositiveInfinity, closestTrees = float.PositiveInfinity;
            var positions = new List<Vector2>();
            foreach (var group in FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                if (!group.transform.IsChildOf(circuit.transform) || !group.name.StartsWith("Ridge reference tree ", StringComparison.Ordinal)) continue;
                groups++;
                if (group.name.Contains("pine_sapling_small_")) pine++;
                else if (group.name.Contains("fir_sapling_medium_")) fir++;
                else if (group.name.Contains("tree_small_02_LOD0")) broadleaf++;
                else throw new Exception("unexpected tree name " + group.name);
                var levels = group.GetLODs();
                Require(levels.Length == 2 && levels[0].screenRelativeTransitionHeight > levels[1].screenRelativeTransitionHeight && levels[1].screenRelativeTransitionHeight > 0,
                    "incorrect LOD levels on " + group.name);
                Bounds nearBounds = default;
                for (int level = 0; level < levels.Length; level++)
                {
                    Require(levels[level].renderers != null && levels[level].renderers.Length > 0, "empty LOD " + level + " on " + group.name);
                    bool first = true;
                    foreach (var renderer in levels[level].renderers)
                    {
                        Require(renderer != null && renderer.transform.IsChildOf(group.transform), "invalid LOD renderer on " + group.name);
                        var filter = renderer.GetComponent<MeshFilter>();
                        Require(filter != null && filter.sharedMesh != null && filter.sharedMesh.vertexCount > 0, "missing mesh on " + group.name);
                        Require(renderer.sharedMaterials != null && renderer.sharedMaterials.Length > 0, "missing material on " + group.name);
                        foreach (var material in renderer.sharedMaterials)
                        {
                            Require(material != null && material.shader != null && !material.shader.name.Contains("InternalErrorShader"), "missing or error shader on " + group.name);
                            foreach (string property in material.GetTexturePropertyNames()) if (material.GetTexture(property) != null) texturedMaterials++;
                        }
                        if (level == 0) { if (first) nearBounds = renderer.bounds; else nearBounds.Encapsulate(renderer.bounds); first = false; }
                    }
                }
                Require(IsFinite(nearBounds.min.y) && nearBounds.size.y > .1f, "invalid bounds on " + group.name);
                if (group.name.Contains("fir_sapling_medium_"))
                    Require(nearBounds.size.y >= 6.99f && nearBounds.size.y <= 13.01f, "fir height outside expected range " + nearBounds.size.y);
                float ground = float.NegativeInfinity;
                foreach (var hit in Physics.RaycastAll(group.transform.position + Vector3.up * 100f, Vector3.down, 250f, ~0, QueryTriggerInteraction.Ignore))
                    if (hit.collider != null && hit.collider.transform.IsChildOf(circuit.transform) &&
                        (hit.collider.name == "Ridge hills" || hit.collider.name.EndsWith("grassy embankment", StringComparison.Ordinal)))
                        ground = Mathf.Max(ground, hit.point.y);
                Require(IsFinite(ground), "no terrain collider under " + group.name);
                float difference = Mathf.Abs(nearBounds.min.y - ground);
                worstGround = Mathf.Max(worstGround, difference);
                Require(difference < .12f, "tree foot detached from terrain " + group.name + " delta=" + difference);
                float nearest = float.PositiveInfinity;
                Vector2 point = new Vector2(group.transform.position.x, group.transform.position.z);
                foreach (Vector2 previous in positions) closestTrees = Mathf.Min(closestTrees, Vector2.Distance(previous, point));
                positions.Add(point);
                for (int i = 0; i < NeonRidgeCircuit.Samples; i++)
                {
                    Vector3 p = circuit.Point(i), q = circuit.Point(i + 1);
                    Vector2 a = new Vector2(p.x, p.z), d = new Vector2(q.x - p.x, q.z - p.z);
                    float k = Mathf.Clamp01(Vector2.Dot(point - a, d) / Mathf.Max(.0001f, d.sqrMagnitude));
                    nearest = Mathf.Min(nearest, Vector2.Distance(point, a + d * k));
                }
                nearestRoad = Mathf.Min(nearestRoad, nearest);
                Require(nearest >= 17.98f, "tree anchor too close to roadway " + group.name + " distance=" + nearest);
                for (int i = 655; i < 775; i++)
                {
                    Vector3 p = circuit.PitPoint(i), q = circuit.PitPoint(i + 1);
                    Vector2 a = new Vector2(p.x, p.z), d = new Vector2(q.x - p.x, q.z - p.z);
                    float k = Mathf.Clamp01(Vector2.Dot(point - a, d) / Mathf.Max(.0001f, d.sqrMagnitude));
                    nearestPit = Mathf.Min(nearestPit, Vector2.Distance(point, a + d * k));
                }
                group.ForceLOD(0); group.ForceLOD(1); group.ForceLOD(-1);
            }
            Require(pine > 0 && fir > 0 && broadleaf > 0, "reference tree species absent: pine=" + pine + " fir=" + fir + " broadleaf=" + broadleaf);
            Require(groups <= 160, "reference tree cap exceeded " + groups);
            Require(closestTrees >= 5.98f, "reference tree anchors too close " + closestTrees);
            Require(nearestPit >= 9.98f, "tree anchor too close to pit lane " + nearestPit);
            Require(texturedMaterials > 0, "no textured tree materials");
            Require(session.Leave(), "return to open world failed");
            Debug.Log($"NEON RIDGE FOREST PASS groups={groups} pine={pine} fir={fir} broadleaf={broadleaf} texturedMaterialProperties={texturedMaterials} worstGroundDelta={worstGround:F3}m nearestRoad={nearestRoad:F2}m nearestPit={nearestPit:F2}m closestTreeAnchors={closestTrees:F2}m; LOD structure checked, rendered switching and player performance not tested");
            Finish(true);
        }
        catch (Exception e)
        {
            Debug.LogError("NEON RIDGE FOREST FAIL " + e);
            if (session != null && session.SessionActive) session.Leave();
            Finish(false);
        }
    }
    private static bool HasUsableNode(GameObject asset, string name)
    {
        int matches = 0;
        foreach (Transform child in asset.GetComponentsInChildren<Transform>(true))
            if (child.name == name && child.GetComponentsInChildren<Renderer>(true).Length > 0) matches++;
        return matches == 1;
    }
    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Finish(bool pass) { NeonRidgeForestValidation.Cleanup(); EditorApplication.Exit(pass ? 0 : 1); }
}
#endif
