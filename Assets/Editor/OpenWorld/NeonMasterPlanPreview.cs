#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Captures the plan-based world map and minimap from play mode.
// Windowed editor (IMGUI needs a game view): -executeMethod NeonMasterPlanPreview.Run
// Output: Projektmaterial/Weltkarte-Plan/*.png
[InitializeOnLoad]
public static class NeonMasterPlanPreview
{
    private const string Running = "NeonMasterPlanPreview.Running";
    static NeonMasterPlanPreview() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Running, true);
        EditorApplication.isPlaying = true;
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Master plan preview (temporary)").AddComponent<NeonMasterPlanPreviewRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.SetBool(Running, false);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
            EditorApplication.Exit(0);
        }
    }
}

public sealed class NeonMasterPlanPreviewRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    private IEnumerator Start()
    {
        string output = Path.Combine(Directory.GetCurrentDirectory(), "Projektmaterial", "Weltkarte-Plan");
        Directory.CreateDirectory(output);
        NeonWorldMap map = null;
        float deadline = Time.realtimeSinceStartup + 240f;
        while (Time.realtimeSinceStartup < deadline)
        {
            map = map != null ? map : FindFirstObjectByType<NeonWorldMap>();
            if (map != null && map.CanOpenMap && Time.timeScale > 0f && !NeonWorldLoading.IsLoading) break;
            yield return null;
        }
        if (map == null || !map.CanOpenMap) { Debug.LogError("PLAN PREVIEW: map could not be opened"); EditorApplication.isPlaying = false; yield break; }
        for (int i = 0; i < 90; i++) yield return null;
        yield return Shot(output, "Minimap");
        if (!map.TryOpenMap()) { Debug.LogError("PLAN PREVIEW: TryOpenMap failed"); EditorApplication.isPlaying = false; yield break; }
        for (int i = 0; i < 20; i++) yield return null;
        yield return Shot(output, "Weltkarte-Gesamt");
        Type type = typeof(NeonWorldMap);
        FieldInfo center = type.GetField("center", Private), span = type.GetField("worldSpan", Private);
        center.SetValue(map, new Vector2(-800f, 300f)); span.SetValue(map, 5200f);
        for (int i = 0; i < 10; i++) yield return null;
        yield return Shot(output, "Weltkarte-Innenstadt");
        center.SetValue(map, new Vector2(3600f, -3200f)); span.SetValue(map, 4200f);
        for (int i = 0; i < 10; i++) yield return null;
        yield return Shot(output, "Weltkarte-Suedost");
        map.SetWaypoint(new Vector2(840f, 1000f));
        center.SetValue(map, new Vector2(300f, 500f)); span.SetValue(map, 2600f);
        for (int i = 0; i < 10; i++) yield return null;
        yield return Shot(output, "Weltkarte-Route");
        Debug.Log("PLAN PREVIEW: PASS " + output);
        EditorApplication.isPlaying = false;
    }

    private static IEnumerator Shot(string output, string name)
    {
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
        yield return null; yield return null; yield return null;
    }
}
#endif
