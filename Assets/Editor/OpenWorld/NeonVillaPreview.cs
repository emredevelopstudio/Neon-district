#if UNITY_EDITOR
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonVillaPreview
{
    private const string Flag = "NeonVillaPreview.Running";
    static NeonVillaPreview() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        foreach (string key in new[] { "NeonDistrict.Garage.OwnedVehicles.v1", "NeonDistrict.Garage.ActiveVehicle.v1" })
        {
            SessionState.SetBool("Preview.Had." + key, PlayerPrefs.HasKey(key));
            SessionState.SetString("Preview.Value." + key, PlayerPrefs.GetString(key, ""));
        }
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Flag, true);
        EditorApplication.isPlaying = true;
    }
    public static void Restore()
    {
        foreach (string key in new[] { "NeonDistrict.Garage.OwnedVehicles.v1", "NeonDistrict.Garage.ActiveVehicle.v1" })
        {
            if (SessionState.GetBool("Preview.Had." + key, false)) PlayerPrefs.SetString(key, SessionState.GetString("Preview.Value." + key, ""));
            else PlayerPrefs.DeleteKey(key);
        }
        PlayerPrefs.Save();
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        SessionState.SetBool(Flag, false);
        new GameObject("TEMP villa visual preview").AddComponent<NeonVillaPreviewRunner>();
    }
}
public sealed class NeonVillaPreviewRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(2f);
        var transition = FindFirstObjectByType<VillaGarageTransition>();
        if (transition == null || !transition.EnterVilla()) { Debug.LogError("VILLA PREVIEW FAIL: enter"); EditorApplication.Exit(1); yield break; }
        yield return new WaitForSecondsRealtime(2f);
        var camera = Camera.main;
        if (camera == null) { Debug.LogError("VILLA PREVIEW FAIL: camera"); EditorApplication.Exit(1); yield break; }
        string folder = Path.GetFullPath("Projektmaterial/Vorschauen/VillaPreview"); Directory.CreateDirectory(folder);
        Screen.SetResolution(1280, 720, false);
        yield return null;
        camera.transform.SetPositionAndRotation(new Vector3(0f, 1001.7f, 19.7f), Quaternion.Euler(0f, 180f, 0f));
        yield return null;
        Save(camera, Path.Combine(folder, "house.png"));
        yield return new WaitForSecondsRealtime(2f);
        camera.transform.SetPositionAndRotation(new Vector3(0f, 1001.7f, 11f), Quaternion.Euler(0f, 180f, 0f));
        yield return null;
        Save(camera, Path.Combine(folder, "garage.png"));
        yield return new WaitForSecondsRealtime(2f);
        Vector3 livingView = new Vector3(1f, 1001.7f, 20f);
        camera.transform.SetPositionAndRotation(livingView, Quaternion.LookRotation(new Vector3(-7f, 1001.3f, 27f) - livingView));
        Save(camera, Path.Combine(folder, "living.png"));
        Vector3 exteriorView = new Vector3(6f, 5f, -8f);
        camera.transform.SetPositionAndRotation(exteriorView, Quaternion.LookRotation(new Vector3(-18f, 3.2f, 3f) - exteriorView));
        Save(camera, Path.Combine(folder, "exterior.png"));
        Debug.Log("VILLA PREVIEW COMPLETE: " + folder);
        NeonVillaPreview.Restore();
        EditorApplication.Exit(0);
    }
    private static void Save(Camera camera, string path)
    {
        var previous = camera.targetTexture;
        var previousActive = RenderTexture.active;
        var target = new RenderTexture(1280, 720, 24);
        camera.targetTexture = target;
        camera.Render();
        RenderTexture.active = target;
        var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        image.Apply();
        File.WriteAllBytes(path, image.EncodeToPNG());
        camera.targetTexture = previous;
        RenderTexture.active = previousActive;
        Destroy(image); Destroy(target);
    }
}
#endif
