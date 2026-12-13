#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class NeonRoadUniformityBuild
{
    public static void Run()
    {
        const string evidence="Projektmaterial/Asphalt-Einheitlich-20261104";
        Directory.CreateDirectory(evidence);
        try
        {
            EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
            NeonRoadSurfaceValidation.BindingsOnly();
            NeonRaceAsphaltValidation.Run();
            AssetDatabase.SaveAssets();
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
                scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},
                locationPathName="Builds/AsphaltUniformityStage/NeonDistrictOpenWorld.exe",
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
            File.WriteAllText(evidence+"/Build.txt",$"{result.summary.result}\nErrors={result.summary.totalErrors}\nWarnings={result.summary.totalWarnings}\nSeconds={result.summary.totalTime.TotalSeconds}\n");
            if(result.summary.result!=BuildResult.Succeeded)throw new Exception("Windows asphalt build failed");
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);File.WriteAllText(evidence+"/Build-Failed.txt",e.ToString());EditorApplication.Exit(1);}
    }
}
#endif
