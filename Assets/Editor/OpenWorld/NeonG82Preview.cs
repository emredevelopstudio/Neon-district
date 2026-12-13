#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// -executeMethod NeonG82Preview.Run (without -quit). Restores both PlayerPrefs.
[InitializeOnLoad]
public static class NeonG82Preview
{
    private const string Flag = "NeonG82Preview.Running";
    private const string Owned = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string Active = "NeonDistrict.Garage.ActiveVehicle.v1";
    static NeonG82Preview() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        SavePref(Owned, "Owned");
        SavePref(Active, "Active");
        SessionState.SetBool(Flag, true);
        PlayerPrefs.SetString(Owned, "{\"vehicleIds\":[\"bmw\",\"bmw_m4_g82\"]}");
        PlayerPrefs.SetString(Active, "bmw");
        PlayerPrefs.Save();
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void SavePref(string key, string label)
    {
        SessionState.SetBool("NeonG82Preview.Had" + label, PlayerPrefs.HasKey(key));
        SessionState.SetString("NeonG82Preview.Value" + label, PlayerPrefs.GetString(key, ""));
    }

    private static void RestorePref(string key, string label)
    {
        if (SessionState.GetBool("NeonG82Preview.Had" + label, false))
            PlayerPrefs.SetString(key, SessionState.GetString("NeonG82Preview.Value" + label, ""));
        else PlayerPrefs.DeleteKey(key);
        SessionState.EraseString("NeonG82Preview.Value" + label);
    }

    public static void Restore()
    {
        if (!SessionState.GetBool(Flag, false)) return;
        RestorePref(Owned, "Owned");
        RestorePref(Active, "Active");
        PlayerPrefs.Save();
        SessionState.SetBool(Flag, false);
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP G82 preview").AddComponent<NeonG82PreviewRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
}

public sealed class NeonG82PreviewRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(2f);
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        if (transition == null || !transition.EnterVilla())
        { Finish(false, "could not enter villa"); yield break; }
        yield return new WaitForSecondsRealtime(2f);
        var parked = GameObject.Find("Villa parked - bmw_m4_g82");
        var camera = Camera.main;
        if (parked == null || camera == null)
        { Finish(false, "G82 or camera missing"); yield break; }
        var renderers = parked.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        { Finish(false, "G82 has no renderers"); yield break; }
        Bounds bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        string folder = Path.GetFullPath("Projektmaterial/Vorschauen/G82Preview");
        string error = null;
        try
        {
            Directory.CreateDirectory(folder);
            // Cameras stay towards the garage centre, avoiding the side wall.
            Vector3 centre = bounds.center;
            float inward = parked.transform.position.x >= 0 ? -1f : 1f;
            Save(camera, centre + new Vector3(inward * 4.3f, 2.0f, -4.5f), centre,
                Path.Combine(folder, "g82-front-quarter.png"));
            Save(camera, centre + new Vector3(inward * 4.3f, 2.0f, 4.5f), centre,
                Path.Combine(folder, "g82-rear-quarter.png"));
            Save(camera, centre + new Vector3(inward * 5.8f, 1.3f, 0f), centre,
                Path.Combine(folder, "g82-side.png"));
        }
        catch (Exception e) { error = e.ToString(); }
        if (error != null) { Finish(false, error); yield break; }
        Finish(true, folder);
    }

    private static void Save(Camera camera, Vector3 position, Vector3 target, string path)
    {
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        var previousPosition = camera.transform.position;
        var previousRotation = camera.transform.rotation;
        var previousFov = camera.fieldOfView;
        var output = new RenderTexture(1280, 720, 24);
        var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        try
        {
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
            camera.fieldOfView = 42f;
            camera.targetTexture = output;
            camera.Render();
            RenderTexture.active = output;
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = previousTarget;
            camera.transform.SetPositionAndRotation(previousPosition, previousRotation);
            camera.fieldOfView = previousFov;
            RenderTexture.active = previousActive;
            Destroy(image);
            Destroy(output);
        }
    }

    private static void Finish(bool success, string detail)
    {
        NeonG82Preview.Restore();
        Debug.Log("G82 PREVIEW " + (success ? "COMPLETE: " : "FAIL: ") + detail);
        EditorApplication.Exit(success ? 0 : 1);
    }
}
#endif
