#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonSuzukaBuild
{
    public static void Validate()
    {
        try
        {
            EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
            NeonSuzukaValidation.Run();
            NeonSuzukaNavigationValidation.Run();
            File.WriteAllText("Projektmaterial/Suzuka/Validation-PASS.txt",DateTime.Now.ToString("s")+"\nCircuit physics, scenery, exact texture bindings, navigation and original GPS regressions passed.\n");
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);File.WriteAllText("Projektmaterial/Suzuka/Validation-FAILED.txt",e.ToString());EditorApplication.Exit(1);}
    }
    public static void Run()
    {
        try
        {
            EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
            NeonSuzukaValidation.Run();
            NeonSuzukaNavigationValidation.Run();
            AssetDatabase.SaveAssets();
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{"Assets/OpenWorld/NeonDistrictOpenWorld.unity"},
                locationPathName="Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.None });
            File.WriteAllText("Projektmaterial/Suzuka/Build.txt",$"{report.summary.result}\nErrors={report.summary.totalErrors}\nWarnings={report.summary.totalWarnings}\nSeconds={report.summary.totalTime.TotalSeconds:F1}\nBytes={report.summary.totalSize}\n");
            if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Suzuka Windows build failed");
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
#endif
