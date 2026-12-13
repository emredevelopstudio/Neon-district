using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
internal static class NeonPolicePursuitQa
{
    private const string Menu = "Neon District/Nacht-Heat/Polizei-Verfolgung Heat 2 testen";
    private const string WarningMenu = "Neon District/Nacht-Heat/Polizei-Warnbalken testen";
    private const string WarningKey = "NeonDistrict.PolicePursuit.WarningFixture";
    private const string Prefix = "police-pursuit-qa-";
    private static double deadline;
    private static bool Active => SessionState.GetBool(NeonPolicePursuitData.QaKey, false);

    static NeonPolicePursuitQa()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
        EditorApplication.quitting += Cleanup;
    }

    [MenuItem(Menu, true)]
    [MenuItem(WarningMenu, true)]
    private static bool Available() => !EditorApplication.isPlayingOrWillChangePlaymode &&
        !SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);

    [MenuItem(Menu)]
    private static void Start() => StartFixture(false);

    [MenuItem(WarningMenu)]
    private static void StartWarning() => StartFixture(true);

    private static void StartFixture(bool warning)
    {
        if (!Available() || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string path = Path.GetFullPath(Path.Combine("Library", Prefix + Guid.NewGuid().ToString("N") + ".json"));
        SessionState.SetString(NeonMapUiIsolation.SavePathKey, path);
        SessionState.SetBool(NeonMapUiIsolation.SessionKey, true);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(NeonPolicePursuitData.QaKey, true);
        SessionState.SetBool(WarningKey, warning);
        NeonEditorTestPlayerPrefs.ClearMemory();
        try
        {
            NeonSaveSystem.WritePoliceQaSave(NeonFinalEpilogueQa.Martin, path, warning);
            EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }

    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (!Active) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            deadline = EditorApplication.timeSinceStartup + 180;
            EditorApplication.update += Load;
        }
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }

    private static void Load()
    {
        var menu = UnityEngine.Object.FindAnyObjectByType<NeonPauseMenu>();
        var lighting = UnityEngine.Object.FindAnyObjectByType<NeonCityLighting>();
        if (menu == null || !menu.MainMenuOpen || lighting == null || NeonSaveSystem.Instance == null)
        {
            if (EditorApplication.timeSinceStartup <= deadline) return;
            Stop("Police QA: the garage menu did not become available.");
            return;
        }
        EditorApplication.update -= Load;
        if (!NeonSaveSystem.IsIsolatedUiTest || NeonDeveloperMode.Active || !NeonSaveSystem.Instance.HasValidSave)
        { Stop("Police QA: isolated save unavailable."); return; }
        lighting.SetNight(!SessionState.GetBool(WarningKey, false));
        menu.SendMessage("ActivateGarageItem", 0);
        menu.SendMessage("LoadGarageSave");
    }

    private static void Stop(string error)
    {
        EditorApplication.update -= Load;
        Debug.LogError(error);
        EditorApplication.isPlaying = false;
    }

    private static void Cleanup()
    {
        if (!Active) return;
        EditorApplication.update -= Load;
        string path = SessionState.GetString(NeonMapUiIsolation.SavePathKey, "");
        SessionState.SetString(NeonMapUiIsolation.SavePathKey, "");
        SessionState.SetBool(NeonMapUiIsolation.SessionKey, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        SessionState.SetBool(NeonPolicePursuitData.QaKey, false);
        SessionState.SetBool(WarningKey, false);
        NeonEditorTestPlayerPrefs.ClearMemory();
        if (Path.GetDirectoryName(path) != Path.GetFullPath("Library") ||
            !Path.GetFileName(path).StartsWith(Prefix, StringComparison.Ordinal) || !path.EndsWith(".json", StringComparison.Ordinal)) return;
        File.Delete(path);
        File.Delete(path + ".bak");
    }
}
