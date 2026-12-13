#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Isolated gameplay-camera API validation; no mouse/keyboard or visual approval.
[InitializeOnLoad]
public static class NeonVillaGalleryCameraValidation
{
    private const string Flag = "NeonVillaGalleryCameraValidation.Running";
    static NeonVillaGalleryCameraValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception ex)
        {
            Debug.LogError("GALLERY CAMERA TEST NOT STARTED: " + ex);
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
            new GameObject("TEMP villa gallery camera validation").AddComponent<NeonVillaGalleryCameraValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
    public static void Finish(bool pass) { NeonPhase5AIsolatedPrefs.Complete(Flag, pass); }
}

public sealed class NeonVillaGalleryCameraValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        IEnumerator test = Test();
        while (true)
        {
            bool more = false;
            Exception failure = null;
            try { more = test.MoveNext(); } catch (Exception error) { failure = error; }
            if (failure != null)
            { Debug.LogError("GALLERY CAMERA FAIL: " + failure); NeonVillaGalleryCameraValidation.Finish(false); yield break; }
            if (!more) yield break;
            yield return test.Current;
        }
    }
    private static void Check(bool ok, string message)
    { if (!ok) throw new InvalidOperationException(message); }
    private IEnumerator Test()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) && NeonSaveSystem.IsDiagnosticRun, "save isolation missing");
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        var selection = FindFirstObjectByType<VillaVehicleSelection>();
        Check(transition != null && walker != null && follow != null && selection != null, "gameplay components missing");
        Camera camera = follow.GetComponent<Camera>();
        Check(camera != null && transition.EnterVilla() && walker.IsOnFoot, "villa entry or gameplay camera missing");
        yield return null;
        camera.fieldOfView = 52f; // Deliberately non-default to check exact restoration.
        camera.aspect = 16f / 9f;
        Check(walker.TryTransferFoot(new Vector3(0f, VillaInteriorEnvironment.Level + .06f, 12.8f), Quaternion.Euler(0f, 180f, 0f)), "gallery observation point blocked");
        yield return null;
        Check(Mathf.Abs(camera.fieldOfView - 78f) < .01f, "gallery FOV not applied");
        foreach (float x in new[] { -13.5f, 13.5f })
        {
            // Conservative corner of the outermost 1.99 x 4.58 m body.
            Vector3 viewport = camera.WorldToViewportPoint(new Vector3(x, VillaInteriorEnvironment.Level + .8f, 2.29f));
            Check(viewport.z > 0f && viewport.x >= .02f && viewport.x <= .98f && viewport.y >= 0f && viewport.y <= 1f,
                "outer body corner is outside the 16:9 gameplay camera: " + viewport);
        }
        Check(walker.TryTransferFoot(VillaInteriorEnvironment.HouseSpawn, Quaternion.identity), "house transfer blocked");
        yield return null;
        Check(Mathf.Abs(camera.fieldOfView - 52f) < .01f, "camera FOV not restored in house");
        Check(selection.TryGetActiveParkingPosition(out Vector3 active), "active vehicle bay unavailable");
        Check(walker.TryTransferFoot(new Vector3(active.x + 1.9f, VillaInteriorEnvironment.Level + .06f, active.z), Quaternion.identity), "car entry point blocked");
        yield return null;
        Check(Mathf.Abs(camera.fieldOfView - 78f) < .01f, "gallery FOV not reapplied");
        Check(walker.TryEnterNearbyVehicle(false) && !walker.IsOnFoot, "normal vehicle entry failed");
        Check(Mathf.Abs(camera.fieldOfView - 52f) < .01f, "camera FOV not restored before vehicle control resumes");
        Debug.Log("GALLERY CAMERA PASS: 78-degree actual gameplay camera only on the villa garage floor, conservative outer body corners within 16:9, exact custom FOV restored in house and before vehicle entry; isolated scripted transforms and API, not a visual or physical input test.");
        NeonVillaGalleryCameraValidation.Finish(true);
    }
}
#endif
