#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
internal static class NeonLateShiftQa
{
    private const string Menu = "Neon District/Spätschicht/Spätschicht sofort freischalten";
    private const string Armed = "NeonDistrict.LateShift.QaArmed";
    private const string IsolatedPreview = "Neon District/Erste Ausfahrt/Probefahrt mit Testspielstand";

    static NeonLateShiftQa()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Armed, false))
                NeonLateShift.QaUnlocked = NeonSaveSystem.IsIsolatedUiTest;
            if (state == PlayModeStateChange.EnteredEditMode) SessionState.EraseBool(Armed);
        };
    }

    [MenuItem(Menu, true)]
    private static bool Available() => EditorApplication.isPlaying ? NeonSaveSystem.IsIsolatedUiTest :
        !EditorApplication.isPlayingOrWillChangePlaymode && SceneManager.GetActiveScene().path ==
            "Assets/OpenWorld/NeonDistrictOpenWorld.unity";

    [MenuItem(Menu)]
    private static void Unlock()
    {
        if (EditorApplication.isPlaying)
        {
            NeonLateShift.QaUnlocked = true;
            return;
        }
        SessionState.SetBool(Armed, true);
        if (!EditorApplication.ExecuteMenuItem(IsolatedPreview))
        {
            SessionState.EraseBool(Armed);
            Debug.LogWarning("Die isolierte Probefahrt konnte nicht gestartet werden.");
        }
    }
}
#endif
