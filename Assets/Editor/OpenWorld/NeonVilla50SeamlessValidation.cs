#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
[InitializeOnLoad]
public static class NeonVilla50SeamlessValidation
{
    private const string Flag="NeonVilla50SeamlessValidation.Running";
    static NeonVilla50SeamlessValidation() { EditorApplication.playModeStateChanged+=Changed; }
    public static void Run()
    {
        try { NeonPhase5AIsolatedPrefs.Begin(Flag); EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single); EditorApplication.isPlaying=true; }
        catch(Exception ex) { Debug.LogError("VILLA 50 SETUP FAIL: "+ex); if(SessionState.GetBool(Flag,false))NeonPhase5AIsolatedPrefs.End(Flag); if(Application.isBatchMode)EditorApplication.Exit(1); }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Flag,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)
        { var runner=new GameObject("TEMP Villa 5.0 validation").AddComponent<NeonVilla50SeamlessCheck>(); runner.Completed=ok=>NeonPhase5AIsolatedPrefs.Complete(Flag,ok); }
        else if(state==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
    }
}
#endif
