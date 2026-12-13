#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEditor.Build.Reporting;

public static class NeonRoadReviewWindowsBuild
{
    public static void CompileMainScripts()
    {
        const string output = "Library/RoadResponseMainScripts";
        Directory.CreateDirectory(output);
        var settings = new ScriptCompilationSettings {
            target = BuildTarget.StandaloneWindows64,
            group = BuildTargetGroup.Standalone,
            subtarget = (int)StandaloneBuildSubtarget.Player,
            options = ScriptCompilationOptions.None,
            extraScriptingDefines = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-compile-main-review") >= 0
                ? new[] { "NEON_ROAD_REVIEW_QA" } : Array.Empty<string>()
        };
        PlayerBuildInterface.CompilePlayerScripts(settings, output);
        if (!File.Exists(Path.Combine(output, "Assembly-CSharp.dll")))
            throw new InvalidOperationException("Windows game script compilation failed");
    }
    public static void Build()
    {
        const string folder = "Builds/RoadResponseValidation";
        Directory.CreateDirectory(folder);
        string company = PlayerSettings.companyName;
        string product = PlayerSettings.productName;
        try
        {
            PlayerSettings.companyName = "NeonPhysicsQA1";
            PlayerSettings.productName = NeonHandlingRoadReviewRunner.WindowsProduct;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { NeonOpenWorldEditor.ScenePath },
                locationPathName = Path.Combine(folder, "NeonDistrictResponseQA.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
                extraScriptingDefines = new[] { "NEON_ROAD_REVIEW_QA" }
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Windows road review build failed: " + report.summary.result);
        }
        finally
        {
            PlayerSettings.companyName = company;
            PlayerSettings.productName = product;
            AssetDatabase.SaveAssets();
        }
    }
}
#endif
