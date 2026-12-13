#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Plain rebuild of the regular Windows player with the current project state.
// Batch mode: -executeMethod NeonMasterPlanBuild.Run
public static class NeonMasterPlanBuild
{
    public static void Run()
    {
        try
        {
            if (Resources.Load<TextAsset>("NeonMap/MasterPlan") == null)
                throw new InvalidOperationException("Resources/NeonMap/MasterPlan.txt is missing");
            Directory.CreateDirectory("Builds/OpenWorldWindows");
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { NeonOpenWorldEditor.ScenePath },
                locationPathName = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Build " + report.summary.result + ", errors=" + report.summary.totalErrors);
            Debug.Log("MASTER PLAN WINDOWS BUILD PASS: " + report.summary.outputPath + " size=" + report.summary.totalSize);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError("MASTER PLAN WINDOWS BUILD FAILED: " + e.Message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
#endif
