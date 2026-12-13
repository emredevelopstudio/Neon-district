#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Batch with graphics: -executeMethod NeonVillaEntrySequencePreview.Run (no -quit).
// Real OpenWorld scene and real cutscene camera; setup places the vehicle and
// injects velocity. Captures are not an interactive driving or UI/fade test.
[InitializeOnLoad]
public static class NeonVillaEntrySequencePreview
{
    private const string Flag = "NeonVillaEntrySequencePreview.Running";
    static NeonVillaEntrySequencePreview() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        try
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("A graphics device is required; omit -nographics.");
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception ex)
        {
            Debug.LogError("ENTRY PREVIEW NOT STARTED: " + ex);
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
            { Debug.LogError("ENTRY PREVIEW NOT STARTED: test isolation missing"); Finish(false); return; }
            new GameObject("TEMP entry sequence preview").AddComponent<NeonVillaEntrySequencePreviewRunner>();
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }

    public static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonVillaEntrySequencePreviewRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        IEnumerator preview = RunPreview();
        while (true)
        {
            bool more = false;
            Exception failure = null;
            try { more = preview.MoveNext(); } catch (Exception ex) { failure = ex; }
            if (failure != null)
            {
                Debug.LogError("ENTRY PREVIEW FAIL: " + failure);
                NeonVillaEntrySequencePreview.Finish(false);
                yield break;
            }
            if (!more) yield break;
            yield return preview.Current;
        }
    }

    private IEnumerator RunPreview()
    {
        yield return null;
        yield return null;
        yield return new WaitForFixedUpdate();
        yield return new WaitForSecondsRealtime(2f);
        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) || !NeonSaveSystem.IsDiagnosticRun)
            throw new InvalidOperationException("Preference/save isolation lost.");
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        var body = car != null ? car.GetComponent<Rigidbody>() : null;
        var camera = follow != null ? follow.GetComponent<Camera>() : null;
        if (transition == null || body == null || camera == null || FindFirstObjectByType<NeonVillaExterior>() == null)
            throw new InvalidOperationException("OpenWorld vehicle, camera, transition or villa exterior missing.");
        if (transition.InVilla || transition.IsEntrySequencePlaying)
            throw new InvalidOperationException("Unexpected initial state.");

        // This setup is deliberately explicit: pictures come from the real
        // runtime scene and camera but are not captured from a human drive.
        body.isKinematic = false;
        body.position = new Vector3(-9.5f, .8f, 2f);
        body.rotation = Quaternion.Euler(0f, -90f, 0f);
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        body.linearVelocity = Vector3.left * 2f;
        body.angularVelocity = Vector3.zero;
        Physics.SyncTransforms();
        body.WakeUp();
        float deadline = Time.realtimeSinceStartup + 8f;
        while (!transition.IsEntrySequencePlaying && Time.realtimeSinceStartup < deadline) yield return null;
        if (!transition.IsEntrySequencePlaying || transition.InVilla)
            throw new InvalidOperationException("The automatic sequence did not start.");

        string folder = Path.Combine("Projektmaterial", "Vorschauen", "VillaEinfahrt_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        float started = Time.time;
        float[] moments = { .6f, 1.2f, 1.8f };
        for (int i = 0; i < moments.Length; i++)
        {
            while (Time.time - started < moments[i] && !transition.InVilla && transition.IsEntrySequencePlaying)
                yield return null;
            if (transition.InVilla || !transition.IsEntrySequencePlaying)
                throw new InvalidOperationException("Sequence ended before camera capture " + (i + 1));
            Capture(camera, Path.Combine(folder, "einfahrt_" + (i + 1) + ".png"));
        }
        deadline = Time.realtimeSinceStartup + 10f;
        while (transition.IsEntrySequencePlaying && Time.realtimeSinceStartup < deadline) yield return null;
        if (!transition.InVilla || transition.IsEntrySequencePlaying)
            throw new InvalidOperationException("Preview sequence did not complete normally.");
        Debug.Log("ENTRY PREVIEW PASS: real OpenWorld camera frames; setup position and velocity injected, camera render excludes HUD/fade, no keyboard or human driving test: " + Path.GetFullPath(folder));
        NeonVillaEntrySequencePreview.Finish(true);
    }

    private static void Capture(Camera camera, string path)
    {
        RenderTexture previousTarget = camera.targetTexture;
        RenderTexture previousActive = RenderTexture.active;
        var target = new RenderTexture(1280, 720, 24);
        Texture2D image = null;
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            image.Apply();
            byte[] png = image.EncodeToPNG();
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                stream.Write(png, 0, png.Length);
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            if (image != null) Destroy(image);
            Destroy(target);
        }
    }
}
#endif