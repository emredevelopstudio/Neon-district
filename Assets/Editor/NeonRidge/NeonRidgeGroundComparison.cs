#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// All comparison renders are captured from the same camera during one frame.
// This is an Editor visual test, not a Windows Player or driving benchmark.
[InitializeOnLoad]
public static class NeonRidgeGroundComparison
{
    private const string Flag = "NeonRidgeGroundComparison.Active";
    static NeonRidgeGroundComparison() { EditorApplication.playModeStateChanged += Changed; }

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
            new GameObject("Ridge ground comparison runner").AddComponent<NeonRidgeGroundComparisonRunner>();
        if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }

    public static void Cleanup()
    {
        NeonRidgeGroundVariation.TestModeOverride = null;
        Time.timeScale = 1f;
        SessionState.SetBool(Flag, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
    }
}

public sealed class NeonRidgeGroundComparisonRunner : MonoBehaviour
{
    private static readonly string[] Names = { "Ridge hills", "Left grassy embankment", "Right grassy embankment" };
    private readonly List<Mesh> generatedMeshes = new List<Mesh>();
    private readonly List<Material> generatedMaterials = new List<Material>();
    private NeonRidgeSession session;
    private NeonRidgeCircuit circuit;
    private NeonRidgeEnvironment environment;
    private MeshFilter[] filters;
    private MeshRenderer[] renderers;
    private Mesh[] originalMeshes;
    private Material[] originalMaterials;
    private bool finished;

    private IEnumerator Start()
    {
        yield return null;
        bool ready = false;
        try { Prepare(); ready = true; }
        catch (Exception e) { Finish(false, e.ToString()); }
        if (!ready) yield break;
        // Give lighting and scene streaming a chance to settle before the
        // same-frame sequence; the stability control is measured separately.
        for (int i = 0; i < 45; i++) yield return null;
        try
        {
            Compare();
            Restore();
            Require(session.Leave(), "return to open world failed");
            Finish(true, "same camera and simulation frame; stability control and A/B/C captured; Editor only");
        }
        catch (Exception e) { Finish(false, e.ToString()); }
    }

    private void Prepare()
    {
        NeonRidgeGroundVariation.TestModeOverride = "original";
        var car = FindFirstObjectByType<PrototypeCarController>();
        Require(car != null, "car missing");
        session = car.GetComponent<NeonRidgeSession>();
        var body = car.GetComponent<Rigidbody>();
        Require(session != null && body != null, "session or rigidbody missing");
        body.position = NeonRidgeEntrance.Center + Vector3.up * .8f;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        Require(session.OpenEntrance() && session.StartRace(), "cannot start race session");
        circuit = FindFirstObjectByType<NeonRidgeCircuit>();
        environment = FindFirstObjectByType<NeonRidgeEnvironment>();
        Require(circuit != null && environment != null, "circuit or environment missing");
        filters = new MeshFilter[Names.Length]; renderers = new MeshRenderer[Names.Length];
        originalMeshes = new Mesh[Names.Length]; originalMaterials = new Material[Names.Length];
        for (int i = 0; i < Names.Length; i++)
        {
            Transform item = environment.transform.Find(Names[i]);
            Require(item != null, "ground missing: " + Names[i]);
            filters[i] = item.GetComponent<MeshFilter>(); renderers[i] = item.GetComponent<MeshRenderer>();
            var collider = item.GetComponent<MeshCollider>();
            Require(filters[i] != null && renderers[i] != null && collider != null &&
                filters[i].sharedMesh != null && filters[i].sharedMesh == collider.sharedMesh &&
                renderers[i].sharedMaterial != null, "original ground unavailable: " + Names[i]);
            originalMeshes[i] = filters[i].sharedMesh;
            originalMaterials[i] = renderers[i].sharedMaterial;
        }
    }

    private void Compare()
    {
        var method = typeof(NeonRidgeGroundVariation).GetMethod("TryApply", BindingFlags.Static | BindingFlags.NonPublic);
        Require(method != null, "ground comparison method unavailable");
        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Projektmaterial", "Vorschauen"));
        Directory.CreateDirectory(directory);
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var cameraObject = new GameObject("Ridge ground comparison camera");
        var camera = cameraObject.AddComponent<Camera>();
        camera.enabled = false; camera.farClipPlane = 1800f; camera.fieldOfView = 55f;
        Vector3 point = circuit.Point(0);
        Vector3 forward = Vector3.ProjectOnPlane(circuit.Forward(0), Vector3.up).normalized;
        Vector3 side = new Vector3(-forward.z, 0f, forward.x);
        camera.transform.position = point - forward * 70f - side * 40f + Vector3.up * 32f;
        camera.transform.LookAt(point + forward * 12f);
        RenderTexture target = null;
        Texture2D pixels = null;
        RenderTexture oldActive = RenderTexture.active;
        int frame = Time.frameCount;
        try
        {
            target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            pixels = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            camera.targetTexture = target;
            camera.Render(); // warm up the same camera before the stability pair
            Color32[] original = Capture(camera, target, pixels, Path.Combine(directory, "NeonRidge3-Boden-A-Original-" + stamp + ".png"));
            Color32[] repeat = Capture(camera, target, pixels, null);
            Apply(method, "white");
            Color32[] white = Capture(camera, target, pixels, Path.Combine(directory, "NeonRidge3-Boden-B-Weiss-" + stamp + ".png"));
            Restore();
            Apply(method, "color");
            Color32[] color = Capture(camera, target, pixels, Path.Combine(directory, "NeonRidge3-Boden-C-Farbe-" + stamp + ".png"));
            Require(Time.frameCount == frame, "comparison crossed a simulation frame");
            LogDelta("original-repeat", original, repeat);
            LogDelta("original-white", original, white);
            LogDelta("white-color", white, color);
            Debug.Log("NEON RIDGE GROUND COMPARISON images=" + stamp + " frame=" + frame +
                "; same camera, 1920x1080, original stability repeat, white and color rendered without advancing simulation");
        }
        finally
        {
            Restore();
            camera.targetTexture = null;
            RenderTexture.active = oldActive;
            if (target != null) { target.Release(); Destroy(target); }
            if (pixels != null) Destroy(pixels);
            Destroy(cameraObject);
        }
    }

    private void Apply(MethodInfo method, string mode)
    {
        NeonRidgeGroundVariation.TestModeOverride = mode;
        object result = method.Invoke(null, new object[] { environment.transform, circuit, originalMaterials[0], generatedMeshes, generatedMaterials });
        Require(result is bool && (bool)result, "ground variation fell back in " + mode + " mode");
        for (int i = 0; i < filters.Length; i++)
            Require(filters[i].sharedMesh != originalMeshes[i], "renderer mesh unchanged: " + Names[i]);
    }

    private void Restore()
    {
        if (filters == null) return;
        for (int i = 0; i < filters.Length; i++)
        {
            if (filters[i] != null && originalMeshes[i] != null) filters[i].sharedMesh = originalMeshes[i];
            if (renderers[i] != null && originalMaterials[i] != null) renderers[i].sharedMaterial = originalMaterials[i];
        }
    }

    private static Color32[] Capture(Camera camera, RenderTexture target, Texture2D pixels, string path)
    {
        camera.Render(); RenderTexture.active = target;
        pixels.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); pixels.Apply();
        Color32[] sample = pixels.GetPixels32();
        if (path != null)
        {
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { byte[] png = pixels.EncodeToPNG(); output.Write(png, 0, png.Length); }
            Debug.Log("NEON RIDGE GROUND COMPARISON PHOTO " + path);
        }
        return sample;
    }

    private static void LogDelta(string label, Color32[] a, Color32[] b)
    {
        Require(a.Length == b.Length && a.Length > 0, "invalid image samples");
        long sum = 0, pixelsOver10 = 0;
        for (int i = 0; i < a.Length; i++)
        {
            int r = Math.Abs(a[i].r - b[i].r), g = Math.Abs(a[i].g - b[i].g), bl = Math.Abs(a[i].b - b[i].b);
            sum += r + g + bl;
            if (Math.Max(r, Math.Max(g, bl)) > 10) pixelsOver10++;
        }
        Debug.Log("NEON RIDGE GROUND COMPARISON delta=" + label + " meanRGB=" +
            (sum / (double)(a.Length * 3)).ToString("F3", System.Globalization.CultureInfo.InvariantCulture) +
            " pixelsOver10Percent=" + (100.0 * pixelsOver10 / a.Length).ToString("F3", System.Globalization.CultureInfo.InvariantCulture));
    }

    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidOperationException(reason); }
    private void Finish(bool pass, string reason)
    {
        if (finished) return;
        finished = true; Restore();
        if (!pass && session != null && session.SessionActive) { try { session.Leave(); } catch (Exception e) { Debug.LogException(e); } }
        foreach (var mesh in generatedMeshes) if (mesh != null) Destroy(mesh);
        foreach (var material in generatedMaterials) if (material != null) Destroy(material);
        Debug.Log("NEON RIDGE GROUND COMPARISON " + (pass ? "PASS " : "FAIL ") + reason);
        NeonRidgeGroundComparison.Cleanup();
        EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
