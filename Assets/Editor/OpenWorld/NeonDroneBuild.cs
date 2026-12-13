#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonDroneBuild
{
    [MenuItem("Neon/Build Drone Windows")]
    public static void Run()
    {
        string output = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
        var args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-neon-drone-output");
        if(index >= 0 && index + 1 < args.Length) output = Path.GetFullPath(args[index + 1]);
        else if(File.Exists("DroneBuildOutput.txt")) output = File.ReadAllText("DroneBuildOutput.txt").Trim();
        string previousProduct = PlayerSettings.productName;
        try
        {
            PlayerSettings.productName = "NeonDistrictUnity";
            Directory.CreateDirectory("Projektmaterial/Drohnenmodus");
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = output, target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.CompressWithLz4 | (Array.IndexOf(args, "-neon-drone-full") < 0 && File.Exists(output) ? BuildOptions.BuildScriptsOnly : BuildOptions.None)
            });
            File.WriteAllText("Projektmaterial/Drohnenmodus/Build.txt", $"{result.summary.result}; errors={result.summary.totalErrors}; warnings={result.summary.totalWarnings}; seconds={result.summary.totalTime.TotalSeconds:F1}");
            Debug.Log("DRONE BUILD " + result.summary.result + " " + output);
            if(Application.isBatchMode) EditorApplication.Exit(result.summary.result == BuildResult.Succeeded ? 0 : 1);
        }
        catch (Exception e) { Debug.LogException(e); if(Application.isBatchMode) EditorApplication.Exit(1); }
        finally { PlayerSettings.productName = previousProduct; }
    }
}
#endif
