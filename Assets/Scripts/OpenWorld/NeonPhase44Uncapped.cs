using System;
using UnityEngine;

// Opt-in benchmark configuration. This changes only this player process and
// never saves quality settings, preferences, project assets or game state.
public static class NeonPhase44Uncapped
{
    private static bool requested;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Configure()
    {
        requested = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-phase44-uncapped") >= 0;
        if (!requested) return;

        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        Debug.Log("PHASE44 UNCAPPED CONFIG: vSync=" + QualitySettings.vSyncCount +
            "; targetFrameRate=" + Application.targetFrameRate +
            "; process-only diagnostic; external driver/display limits may still apply");
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Report()
    {
        if (!requested) return;
        Debug.Log("PHASE44 UNCAPPED AFTER LOAD: vSync=" + QualitySettings.vSyncCount +
            "; targetFrameRate=" + Application.targetFrameRate +
            "; player telemetry reports settings again when its test starts");
    }
}
