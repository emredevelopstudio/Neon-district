#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;

[InitializeOnLoad]
public static class NeonTunnelAudioEditorValidation
{
    const string Running = "NeonTunnelAudioEditorValidation.Running";
    static NeonTunnelAudioEditorValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
        EditorApplication.isPlaying = true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if(state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
        SessionState.SetBool(Running, false);
        NeonTunnelAudioWindowsQa.BeginTest(Path.GetFullPath("../Logs/TunnelAudioValidation"));
    }
}
#endif
