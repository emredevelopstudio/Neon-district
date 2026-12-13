#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Batch with graphics: -executeMethod NeonVillaOpenWorldExteriorPreview.Run
// No -quit and no -nographics. This opens the actual OpenWorld scene with
// diagnostic Save/PlayerPrefs isolation; it never moves the player or car.
[InitializeOnLoad]
public static class NeonVillaOpenWorldExteriorPreview
{
    private const string Flag = "NeonVillaOpenWorldExteriorPreview.Running";
    static NeonVillaOpenWorldExteriorPreview() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        try
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("Graphics device required; omit -nographics.");
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception error)
        {
            Debug.LogError("VILLA OPENWORLD EXTERIOR PREVIEW NOT STARTED: " + error);
            if (SessionState.GetBool(Flag, false))
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                { NeonPhase5AIsolatedPrefs.Complete(Flag, false); return; }
                NeonPhase5AIsolatedPrefs.End(Flag);
            }
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) || !NeonSaveSystem.IsDiagnosticRun)
            { Debug.LogError("VILLA OPENWORLD EXTERIOR PREVIEW NOT STARTED: save isolation missing"); Finish(false); return; }
            new GameObject("TEMP isolated OpenWorld exterior preview").AddComponent<NeonVillaOpenWorldExteriorPreviewRunner>();
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }

    public static void Finish(bool passed) { NeonPhase5AIsolatedPrefs.Complete(Flag, passed); }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonVillaOpenWorldExteriorPreviewRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        IEnumerator routine = CaptureWhenReady();
        while (true)
        {
            bool more = false;
            Exception failure = null;
            try { more = routine.MoveNext(); }
            catch (Exception error) { failure = error; }
            if (failure != null)
            {
                Debug.LogError("VILLA OPENWORLD EXTERIOR PREVIEW FAIL: " + failure);
                NeonVillaOpenWorldExteriorPreview.Finish(false);
                yield break;
            }
            if (!more) yield break;
            yield return routine.Current;
        }
    }

    private IEnumerator CaptureWhenReady()
    {
        yield return null;
        yield return null;
        yield return new WaitForFixedUpdate();
        yield return new WaitForSecondsRealtime(2f);
        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) || !NeonSaveSystem.IsDiagnosticRun)
            throw new InvalidOperationException("PlayerPrefs/save isolation lost.");
        if (SceneManager.GetActiveScene().path != NeonOpenWorldEditor.ScenePath)
            throw new InvalidOperationException("The active scene is not the actual OpenWorld scene.");

        // We never move the streaming target. Wait for the scene's normal
        // startup; if it is elsewhere, capture honestly with an explicit label.
        NeonVillaExterior exterior = null;
        NeonWorldStreamer streamer = null;
        string missing = "not checked";
        float deadline = Time.realtimeSinceStartup + 20f;
        do
        {
            exterior = FindFirstObjectByType<NeonVillaExterior>();
            streamer = FindFirstObjectByType<NeonWorldStreamer>();
            missing = MissingRelevantChunks(streamer);
            if (exterior != null && FindDescendant(exterior.transform, "Villa front door") != null && missing.Length == 0) break;
            yield return null;
        } while (Time.realtimeSinceStartup < deadline);

        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) || !NeonSaveSystem.IsDiagnosticRun)
            throw new InvalidOperationException("PlayerPrefs/save isolation lost before rendering.");
        if (exterior == null || FindDescendant(exterior.transform, "Villa front door") == null)
            throw new InvalidOperationException("Villa exterior or its front door did not finish startup.");
        bool complete = missing.Length == 0;
        if (!complete)
            Debug.LogWarning("VILLA OPENWORLD EXTERIOR PREVIEW STREAMING UNVOLLSTAENDIG: " + missing +
                ". Player/vehicle and streaming target were not moved; exterior context can be incomplete.");

        string folder = Path.Combine("Projektmaterial", "Vorschauen", "VillaOpenWorld_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var cameraObject = new GameObject("TEMP OpenWorld exterior preview camera");
        var camera = cameraObject.AddComponent<Camera>();
        try
        {
            Camera current = Camera.main;
            if (current != null && current != camera) camera.CopyFrom(current);
            // The temporary camera only renders on explicit request; it does
            // not alter the active gameplay camera or add illumination.
            camera.enabled = false;
            camera.fieldOfView = 65f;
            camera.nearClipPlane = .08f;
            camera.farClipPlane = 300f;
            camera.targetTexture = null;
            string suffix = complete ? "" : "-streaming-unvollstaendig";
            Capture(camera, Path.Combine(folder, "villa-aussen-openworld" + suffix + ".png"),
                new Vector3(2f, 13f, -14f), new Vector3(-18f, 5f, 3f));
            Capture(camera, Path.Combine(folder, "haupteingang-openworld" + suffix + ".png"),
                new Vector3(-7f, 1.7f, 10.45f), new Vector3(-13f, 1.65f, 10.45f));
        }
        finally { Destroy(cameraObject); }

        Debug.Log("VILLA OPENWORLD EXTERIOR PREVIEW " + (complete ? "STREAMING COMPLETE" : "STREAMING UNVOLLSTAENDIG") +
            ": actual OpenWorld startup scene, separate temporary camera, no moved player/vehicle or injected lights; " +
            "no interactive input or driving test. " + (complete ? "" : "Missing: " + missing + ". ") + Path.GetFullPath(folder));
        NeonVillaOpenWorldExteriorPreview.Finish(true);
    }

    private static Transform FindDescendant(Transform root, string label)
    {
        foreach (Transform item in root.GetComponentsInChildren<Transform>(true))
            if (item.name == label) return item;
        return null;
    }

    private static string MissingRelevantChunks(NeonWorldStreamer streamer)
    {
        if (streamer == null) return "NeonWorldStreamer missing";
        if (!streamer.isActiveAndEnabled) return "NeonWorldStreamer inactive";
        // Villa footprint and its two camera viewpoints straddle both x=0 and
        // z=0; cover all four nearby 1-km cells, not just the entrance point.
        var required = new HashSet<Vector2Int>();
        foreach (float x in new[] { -24.5f, 2f })
            foreach (float z in new[] { -14f, 18f })
                required.Add(NeonWorldStreamer.Cell(new Vector3(x, 0f, z)));
        var missing = new List<string>();
        foreach (Vector2Int cell in required)
        {
            string label = string.Format("Chunk {0:D2}-{1:D2}", cell.x, cell.y);
            Transform chunk = streamer.transform.Find(label);
            if (chunk == null || !chunk.gameObject.activeInHierarchy) missing.Add(label);
        }
        return string.Join(", ", missing.ToArray());
    }

    private static void Capture(Camera camera, string path, Vector3 position, Vector3 target)
    {
        camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
        RenderTexture previousTarget = camera.targetTexture;
        RenderTexture previousActive = RenderTexture.active;
        var texture = new RenderTexture(1280, 720, 24);
        Texture2D image = null;
        try
        {
            camera.targetTexture = texture;
            camera.Render();
            RenderTexture.active = texture;
            image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            image.Apply();
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            {
                byte[] png = image.EncodeToPNG();
                stream.Write(png, 0, png.Length);
            }
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            if (image != null) Destroy(image);
            Destroy(texture);
        }
    }
}
#endif
