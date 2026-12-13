#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Identical viewpoints of each tree at forced LOD levels in a real Playmode
// scene. These stationary captures are not a performance or driving test.
[InitializeOnLoad]
public static class NeonRidgeForestLodPhotos
{
    private const string Flag = "NeonRidgeForestLodPhotos.Active";
    static NeonRidgeForestLodPhotos() { EditorApplication.playModeStateChanged += Changed; }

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
            new GameObject("Ridge forest LOD photo runner").AddComponent<NeonRidgeForestLodPhotosRunner>();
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

public sealed class NeonRidgeForestLodPhotosRunner : MonoBehaviour
{
    private NeonRidgeSession session;
    private NeonRidgeCircuit circuit;
    private LODGroup activeGroup;
    private GameObject cameraObject;
    private Camera camera;
    private string runId;
    private bool done;

    private IEnumerator Start()
    {
        yield return null;
        runId = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        if (!Begin()) yield break;
        for (int i = 0; i < 30; i++) yield return null;

        foreach (string species in new[] { "pine_sapling_small_", "fir_sapling_medium_", "tree_small_02_LOD0" })
        {
            if (!PrepareTree(species)) yield break;
            activeGroup.ForceLOD(0);
            yield return null;
            if (!Capture(species, 0)) yield break;
            activeGroup.ForceLOD(1);
            yield return null;
            if (!Capture(species, 1)) yield break;
            activeGroup.ForceLOD(-1);
            activeGroup = null;
        }
        Finish(true, "three species, same viewpoint per forced LOD; stationary Playmode renders");
    }

    private bool Begin()
    {
        try
        {
            var car = FindFirstObjectByType<PrototypeCarController>();
            if (car == null) throw new Exception("car missing");
            session = car.GetComponent<NeonRidgeSession>();
            var body = car.GetComponent<Rigidbody>();
            if (session == null || body == null) throw new Exception("session or rigidbody missing");
            body.position = NeonRidgeEntrance.Center + Vector3.up * .8f;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.transform.SetPositionAndRotation(body.position, body.rotation);
            Physics.SyncTransforms();
            if (!session.OpenEntrance() || !session.StartRace()) throw new Exception("session start failed");
            circuit = FindFirstObjectByType<NeonRidgeCircuit>();
            if (circuit == null) throw new Exception("circuit missing");
            cameraObject = new GameObject("Ridge forest LOD comparison camera");
            camera = cameraObject.AddComponent<Camera>(); camera.enabled = false;
            camera.fieldOfView = 42f; camera.nearClipPlane = .1f; camera.farClipPlane = 1000f;
            return true;
        }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
    }

    private bool PrepareTree(string species)
    {
        try
        {
            float best = float.PositiveInfinity;
            foreach (var group in FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                if (!group.transform.IsChildOf(circuit.transform) || !group.name.Contains(species)) continue;
                float distance = (group.transform.position - circuit.Point(0)).sqrMagnitude;
                if (distance < best) { best = distance; activeGroup = group; }
            }
            if (activeGroup == null) throw new Exception("tree not present for " + species);
            var levels = activeGroup.GetLODs();
            if (levels.Length < 2 || levels[0].renderers.Length == 0 || levels[1].renderers.Length == 0)
                throw new Exception("two populated LODs required for " + species);
            Bounds bounds = levels[0].renderers[0].bounds;
            foreach (var renderer in levels[0].renderers)
            {
                if (renderer == null) throw new Exception("missing high-detail renderer");
                bounds.Encapsulate(renderer.bounds);
            }
            if (bounds.size.y < .1f || float.IsNaN(bounds.size.y) || float.IsInfinity(bounds.size.y))
                throw new Exception("invalid bounds for " + species);
            // Look at the tree from the side facing the start/finish road.
            Vector3 towardRoad = Vector3.ProjectOnPlane(circuit.Point(0) - bounds.center, Vector3.up).normalized;
            if (towardRoad.sqrMagnitude < .01f) towardRoad = Vector3.back;
            float radius = Mathf.Max(bounds.size.y, bounds.size.x, bounds.size.z);
            float distanceFromTree = radius / (2f * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad)) * 1.35f;
            camera.transform.position = bounds.center + towardRoad * distanceFromTree + Vector3.up * (bounds.size.y * .04f);
            camera.transform.LookAt(bounds.center);
            Debug.Log("NEON RIDGE FOREST LOD TREE " + species + " group=" + activeGroup.name + " height=" + bounds.size.y.ToString("F2") + "m");
            return true;
        }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
    }

    private bool Capture(string species, int level)
    {
        RenderTexture target = null; Texture2D pixels = null;
        RenderTexture previousActive = RenderTexture.active, previousTarget = camera.targetTexture;
        try
        {
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Projektmaterial", "Vorschauen"));
            Directory.CreateDirectory(directory);
            string name = species.StartsWith("pine", StringComparison.Ordinal) ? "Nadelbaum" :
                species.StartsWith("fir", StringComparison.Ordinal) ? "Fichte" : "Laubbaum";
            string path = Path.Combine(directory, "NeonRidge3-" + name + "-LOD" + level + "-" + runId + ".png");
            target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            pixels = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); pixels.Apply();
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { byte[] png = pixels.EncodeToPNG(); output.Write(png, 0, png.Length); }
            Debug.Log("NEON RIDGE FOREST LOD PHOTO " + path);
            return true;
        }
        catch (Exception e) { Finish(false, e.ToString()); return false; }
        finally
        {
            if (camera != null) camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            if (target != null) { target.Release(); Destroy(target); }
            if (pixels != null) Destroy(pixels);
        }
    }

    private void Finish(bool pass, string reason)
    {
        if (done) return;
        done = true;
        if (activeGroup != null) { activeGroup.ForceLOD(-1); activeGroup = null; }
        if (cameraObject != null) Destroy(cameraObject);
        if (session != null && session.SessionActive)
        {
            try { if (!session.Leave()) { pass = false; reason += "; return failed"; } }
            catch (Exception e) { pass = false; reason += "; return exception " + e.Message; }
        }
        Debug.Log("NEON RIDGE FOREST LOD PHOTOS " + (pass ? "PASS " : "FAIL ") + reason);
        NeonRidgeForestLodPhotos.Cleanup(); EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
