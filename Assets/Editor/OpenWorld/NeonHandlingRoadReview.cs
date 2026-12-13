#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class NeonHandlingRoadReview
{
    const string Pending = "NeonHandlingRoadReview.Pending";
    static NeonHandlingRoadReview()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-neon-rwd-drift") >= 0)
                new GameObject("Temporary RWD drift review").AddComponent<NeonRwdDriftReviewRunner>();
            else
                new GameObject("Temporary actual-road handling review").AddComponent<NeonHandlingRoadReviewRunner>();
        };
    }
    public static void Run()
    {
        NeonNitroAccelerationValidation.RunInteractive();
        if (!EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, true);
    }
}
#endif
