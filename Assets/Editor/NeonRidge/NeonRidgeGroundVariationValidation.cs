#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Validates runtime mesh separation and generated vertex colours, not the
// visual shader result or the shader variants in a standalone Player.
[InitializeOnLoad]
public static class NeonRidgeGroundVariationValidation
{
    private const string Flag = "NeonRidgeGroundVariationValidation.Active";
    static NeonRidgeGroundVariationValidation() { EditorApplication.playModeStateChanged += Changed; }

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
            new GameObject("Ridge ground variation validation").AddComponent<NeonRidgeGroundVariationValidationRunner>();
        if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }

    public static void Cleanup()
    {
        NeonRidgeGroundVariation.TestModeOverride = null;
        Time.timeScale = 1;
        SessionState.SetBool(Flag, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonRidgeGroundVariationValidationRunner : MonoBehaviour
{
    private static readonly string[] Names = { "Ridge hills", "Left grassy embankment", "Right grassy embankment" };

    private IEnumerator Start()
    {
        yield return null;
        NeonRidgeSession session = null;
        try
        {
            NeonRidgeGroundVariation.TestModeOverride = "color";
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
            var environment = FindFirstObjectByType<NeonRidgeEnvironment>();
            Require(circuit != null && environment != null, "circuit or environment missing");
            Vector3 center = circuit.Point(0);
            int vertices = 0, triangles = 0, changed = 0, outside = 0;
            foreach (string name in Names)
            {
                Transform item = environment.transform.Find(name);
                Require(item != null, "ground object missing: " + name);
                var filter = item.GetComponent<MeshFilter>();
                var renderer = item.GetComponent<MeshRenderer>();
                var collider = item.GetComponent<MeshCollider>();
                Require(filter != null && renderer != null && collider != null && collider.enabled, "ground components or collider missing: " + name);
                Mesh visual = filter.sharedMesh, physical = collider.sharedMesh;
                Require(visual != null && physical != null && visual != physical, "renderer-only copy missing or fallback active: " + name);
                Require(renderer.sharedMaterial != null && renderer.sharedMaterial.shader != null &&
                    renderer.sharedMaterial.shader.name == "Universal Render Pipeline/Particles/Lit", "unexpected material or fallback active: " + name);
                Vector3[] a = visual.vertices, b = physical.vertices;
                int[] ai = visual.triangles, bi = physical.triangles;
                Color32[] colors = visual.colors32;
                Require(a.Length == b.Length && colors.Length == a.Length, "vertex or color length differs: " + name);
                Require(ai.Length == bi.Length, "index length differs: " + name);
                for (int i = 0; i < ai.Length; i++) Require(ai[i] == bi[i], "triangle index differs: " + name + " index=" + i);
                for (int i = 0; i < a.Length; i++)
                {
                    Require(a[i].Equals(b[i]), "vertex differs: " + name + " index=" + i);
                    Color32 c = colors[i];
                    Require(c.a == 255, "vertex alpha is not opaque: " + name + " index=" + i);
                    Vector3 p = item.TransformPoint(a[i]);
                    float dx = p.x - center.x, dz = p.z - center.z;
                    float distance = Mathf.Sqrt(dx * dx + dz * dz);
                    bool white = c.r == 255 && c.g == 255 && c.b == 255;
                    if (distance >= 260.01f) { outside++; Require(white, "vertex color changed outside reference fade: " + name); }
                    if (!white) { changed++; Require(distance < 260.01f, "colored vertex outside reference fade: " + name); }
                }
                vertices += a.Length; triangles += ai.Length / 3;
            }
            Require(changed > 0, "no vertex color variation found");
            Require(outside > 0, "no vertices outside the reference fade were checked");
            Require(session.Leave(), "return to open world failed");
            Debug.Log($"NEON RIDGE GROUND VALIDATION PASS meshes={Names.Length} vertices={vertices} triangles={triangles} coloredVertices={changed} whiteOutside={outside}; exact geometry and indices match original colliders; shader appearance and standalone Player not tested");
            Finish(true);
        }
        catch (Exception e)
        {
            Debug.LogError("NEON RIDGE GROUND VALIDATION FAIL " + e);
            if (session != null && session.SessionActive) session.Leave();
            Finish(false);
        }
    }

    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Finish(bool pass) { NeonRidgeGroundVariationValidation.Cleanup(); EditorApplication.Exit(pass ? 0 : 1); }
}
#endif
