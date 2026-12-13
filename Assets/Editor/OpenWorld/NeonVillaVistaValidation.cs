#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonVillaVistaValidation
{
    private const string Flag = "NeonVillaVistaValidation.Running";
    static NeonVillaVistaValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try
        {
            NeonPhase5AIsolatedPrefs.Begin(Flag);
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }
        catch (Exception e)
        {
            Debug.LogError("VILLA VISTA SETUP FAIL: " + e);
            if (SessionState.GetBool(Flag, false)) NeonPhase5AIsolatedPrefs.End(Flag);
            EditorApplication.Exit(1);
        }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            var runner = new GameObject("TEMP villa vista validation").AddComponent<NeonVillaVistaCheck>();
            runner.Completed = ok => NeonPhase5AIsolatedPrefs.Complete(Flag, ok);
        }
        else if (state == PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
}
#endif
