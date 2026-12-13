#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build.Reporting;

public static class NeonF82SoundReviewBuild
{
    public static void Run()
    {
        var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},
            locationPathName="Builds/F82SoundReviewWindows/NeonDistrictOpenWorld.exe",
            target=BuildTarget.StandaloneWindows64,options=BuildOptions.CompressWithLz4
        });
        EditorApplication.Exit(result.summary.result==BuildResult.Succeeded?0:1);
    }
}
#endif
