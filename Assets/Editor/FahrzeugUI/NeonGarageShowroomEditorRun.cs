#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Starts the open-world scene in Play Mode for the garage showroom check:
//   Unity.exe -projectPath <worktree> -executeMethod NeonGarageShowroomEditorRun.Run
//             -neon-skip-menu -neon-fahrzeug-ui-qa <output folder>
// Preferences are isolated in memory (NeonEditorTestPlayerPrefs), so the run
// never reads or writes a real player's garage, tuning or settings.
public static class NeonGarageShowroomEditorRun
{
    public static void Run()
    {
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        PlayModeWindow.SetViewType(PlayModeWindow.PlayModeViewTypes.GameView);
        PlayModeWindow.SetCustomRenderingResolution(1920, 1080, "Fahrzeug-UI 1080p");
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.EnterPlaymode();
    }
}
#endif
