#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
public static class NeonLandscapeReview
{
    public static void Before(){Begin(true);}
    public static void After(){Begin(false);}
    public static void CheckAfter()
    {
        try{NeonLandscapeValidation.Check();NeonRoadSurfaceAssets.RefreshIdenticalTerrainManifest();Begin(false);}
        catch(System.Exception error){Debug.LogError(error);EditorApplication.Exit(1);}
    }
    public static void PrepareAfter()
    {
        try{NeonLandscapeAssets.Prepare();NeonLandscapeValidation.Check();Begin(false);}
        catch(System.Exception error){Debug.LogError(error);EditorApplication.Exit(1);}
    }
    static void Begin(bool before)
    {
        SessionState.SetBool("LandscapeBaseline",before);
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
        EditorApplication.playModeStateChanged+=Entered;
        EditorApplication.isPlaying=true;
    }
    [InitializeOnLoadMethod] static void Restore(){EditorApplication.playModeStateChanged-=Entered;EditorApplication.playModeStateChanged+=Entered;}
    static void Entered(PlayModeStateChange state)
    {
        if(state!=PlayModeStateChange.EnteredPlayMode)return;
        var args=System.Environment.GetCommandLineArgs();
        if(System.Array.IndexOf(args,"NeonLandscapeReview.Before")<0&&System.Array.IndexOf(args,"NeonLandscapeReview.After")<0&&System.Array.IndexOf(args,"NeonLandscapeReview.PrepareAfter")<0&&System.Array.IndexOf(args,"NeonLandscapeReview.CheckAfter")<0)return;
        if(Object.FindAnyObjectByType<NeonLandscapeQa>()!=null)return;
        NeonLandscapeQa.Baseline=SessionState.GetBool("LandscapeBaseline",true);
        NeonLandscapeQa.Completed=code=>EditorApplication.Exit(code);
        new GameObject("Landscape comparison capture").AddComponent<NeonLandscapeQa>();
    }
}
#endif
