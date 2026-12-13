#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonGt3RsBuild
{
    public static void Run()
    {
        const string output = "Builds/GT3RSWindowsQA/NeonDistrictOpenWorld.exe";
        string previousProduct = PlayerSettings.productName;
        try
        {
            PlayerSettings.productName = "NeonDistrictUnity";
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = output, target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.CompressWithLz4 |
                    (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-gt3rs-scripts-only") >= 0 ? BuildOptions.BuildScriptsOnly : BuildOptions.None)
            });
            File.WriteAllText("Projektmaterial/Porsche992GT3RS/Windows-Build.txt", $"{result.summary.result}; errors={result.summary.totalErrors}; warnings={result.summary.totalWarnings}; seconds={result.summary.totalTime.TotalSeconds:F1}");
            Debug.Log("GT3 WINDOWS BUILD " + result.summary.result + " " + output);
            if (Application.isBatchMode) EditorApplication.Exit(result.summary.result == BuildResult.Succeeded ? 0 : 1);
        }
        catch (Exception e) { Debug.LogException(e); if (Application.isBatchMode) EditorApplication.Exit(1); }
        finally { PlayerSettings.productName = previousProduct; }
    }
}
#endif
