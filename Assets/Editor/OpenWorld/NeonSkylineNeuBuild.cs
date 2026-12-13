#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonSkylineNeuBuild
{
    public static void Run()
    {
        string previous = PlayerSettings.productName;
        try
        {
            PlayerSettings.productName = "NeonDistrictUnity";
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = "Builds/SkylineNeuWindowsQA/NeonDistrictOpenWorld.exe",
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.CompressWithLz4
            });
            File.WriteAllText("Projektmaterial/Skyline-ZTune-Neu/Windows-Build.txt", $"{result.summary.result}; errors={result.summary.totalErrors}; warnings={result.summary.totalWarnings}; seconds={result.summary.totalTime.TotalSeconds:F1}");
            Debug.Log("SKYLINE NEU WINDOWS BUILD " + result.summary.result);
            EditorApplication.Exit(result.summary.result == BuildResult.Succeeded ? 0 : 1);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        finally { PlayerSettings.productName = previous; }
    }
}
#endif
