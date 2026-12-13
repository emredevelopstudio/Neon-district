using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
internal static class NeonFinalEpilogueQa
{
    internal const string Martin = "Tools/Kapitel3-Fahrtest/Kapitel2-Martin.json";
    private const string ScenePath = "Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    private const string Menu = "Neon District/Spätschicht/100-%-Finale testen";
    private const string ProfilePrefix = "finale-qa-";
    private static double loadDeadline;

    static NeonFinalEpilogueQa()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
        EditorApplication.quitting += Cleanup;
    }

    [MenuItem(Menu, true)]
    private static bool CanStart() => !EditorApplication.isPlayingOrWillChangePlaymode &&
        !SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);

    [MenuItem(Menu)]
    private static void Start()
    {
        if (!CanStart() || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string path = Path.GetFullPath(Path.Combine("Library", ProfilePrefix + Guid.NewGuid().ToString("N") + ".json"));
        SessionState.SetString(NeonMapUiIsolation.SavePathKey, path);
        SessionState.SetBool(NeonFinalEpilogue.QaSessionKey, true);
        SessionState.SetBool(NeonMapUiIsolation.SessionKey, true);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        NeonEditorTestPlayerPrefs.ClearMemory();
        try
        {
            NeonSaveSystem.WriteFinaleQaSave(Martin, path, NeonSceneAwakens.FinaleQaPosition);
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.isPlaying = true;
        }
        catch
        {
            Cleanup();
            throw;
        }
    }

    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(NeonFinalEpilogue.QaSessionKey, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            loadDeadline = EditorApplication.timeSinceStartup + 180;
            EditorApplication.update += Load;
        }
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }

    private static void Load()
    {
        var menu = UnityEngine.Object.FindAnyObjectByType<NeonPauseMenu>();
        if (NeonSaveSystem.Instance == null || menu == null || !menu.MainMenuOpen)
        {
            if (EditorApplication.timeSinceStartup <= loadDeadline) return;
            EditorApplication.update -= Load;
            Debug.LogError("Finale QA: the garage menu did not become available.");
            EditorApplication.isPlaying = false;
            return;
        }
        EditorApplication.update -= Load;
        if (!NeonSaveSystem.IsIsolatedUiTest || NeonDeveloperMode.Active || !NeonSaveSystem.Instance.HasValidSave)
        {
            Debug.LogError("Finale QA: isolated save unavailable.");
            EditorApplication.isPlaying = false;
            return;
        }
        menu.SendMessage("ActivateGarageItem", (object)0);
        menu.SendMessage("LoadGarageSave");
    }

    private static void Cleanup()
    {
        if (!SessionState.GetBool(NeonFinalEpilogue.QaSessionKey, false)) return;
        EditorApplication.update -= Load;
        string path = SessionState.GetString(NeonMapUiIsolation.SavePathKey, "");
        SessionState.SetBool(NeonFinalEpilogue.QaSessionKey, false);
        SessionState.SetBool(NeonMapUiIsolation.SessionKey, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        SessionState.SetString(NeonMapUiIsolation.SavePathKey, "");
        NeonEditorTestPlayerPrefs.ClearMemory();
        if (Path.GetDirectoryName(path) != Path.GetFullPath("Library") ||
            !Path.GetFileName(path).StartsWith(ProfilePrefix, StringComparison.Ordinal) ||
            !path.EndsWith(".json", StringComparison.Ordinal)) return;
        File.Delete(path);
        File.Delete(path + ".bak");
    }
}
