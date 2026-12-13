#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonWorldAppearanceBuild
{
    public static void Run()
    {
        try
        {
            string[] args = Environment.GetCommandLineArgs();
            int requestedOutput = Array.IndexOf(args, "-neon-world-appearance-output");
            string output = Path.GetFullPath(requestedOutput >= 0 && requestedOutput + 1 < args.Length
                ? args[requestedOutput + 1] : "Builds/WorldAppearanceStaging/NeonDistrictOpenWorld.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = output, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0)
                throw new Exception("Windows appearance build failed: " + report.summary.result);
            Debug.Log("WORLD APPEARANCE WINDOWS BUILD PASS " + output);
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogError("WORLD APPEARANCE WINDOWS BUILD FAIL " + e); EditorApplication.Exit(1); }
    }
}
#endif
