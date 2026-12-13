#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class NeonRidgeReloadValidation
{
    private const string Flag = "NeonRidgeReloadValidation.Active";
    static NeonRidgeReloadValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true); SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Ridge reload validation").AddComponent<NeonRidgeReloadValidationRunner>();
        if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup() { SessionState.SetBool(Flag, false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false); NeonEditorTestPlayerPrefs.ClearMemory(); }
}
public sealed class NeonRidgeReloadValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        yield return null;
        SceneManager.LoadScene("NeonDistrictOpenWorld");
        yield return null;
        yield return null;
        var car = FindFirstObjectByType<PrototypeCarController>();
        bool pass = car != null && car.GetComponent<NeonRidgeSession>() != null && FindFirstObjectByType<NeonRidgeEntrance>() != null;
        Debug.Log(pass ? "NEON RIDGE RELOAD PASS session and entrance reinstalled" : "NEON RIDGE RELOAD FAIL session or entrance missing");
        NeonRidgeReloadValidation.Cleanup(); EditorApplication.Exit(pass ? 0 : 1);
    }
}
#endif
