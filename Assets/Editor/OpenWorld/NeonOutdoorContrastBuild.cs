#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonOutdoorContrastBuild
{
    const string Evidence = "Projektmaterial/Reflexionskorrektur-20261104";
    public static void Run()
    {
        Directory.CreateDirectory(Evidence);
        try
        {
            NeonGraphicsPerformanceBuild.Validate();
            var shader = Resources.Load<Shader>("NeonM4ControlledPaint");
            if (shader == null || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Controlled paint shader missing or failed compilation");
            string[] sourcePaths = {
                "Assets/Scripts/OpenWorld/NeonCityLighting.cs", "Assets/Scripts/OpenWorld/NeonCity50.cs",
                "Assets/Scripts/OpenWorld/NeonTuningProfile.cs", "Assets/Resources/NeonM4ControlledPaint.shader"
            };
            var manifest = new StringBuilder();
            using (var hash = SHA256.Create()) foreach (var path in sourcePaths)
                manifest.Append(BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "")).Append("  ").AppendLine(path);
            File.WriteAllText(Evidence + "/Built-Sources.sha256", manifest.ToString());
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe",
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            File.WriteAllText(Evidence + "/Build.txt", $"Result={report.summary.result}\nErrors={report.summary.totalErrors}\nWarnings={report.summary.totalWarnings}\nSeconds={report.summary.totalTime.TotalSeconds:F2}\nOutput={Path.GetFullPath("Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe")}\n");
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0) throw new InvalidOperationException("Outdoor contrast Windows build failed");
            Debug.Log("OUTDOOR CONTRAST WINDOWS BUILD PASS");
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            File.WriteAllText(Evidence + "/Build-Failed.txt", error.ToString());
            Debug.LogException(error); EditorApplication.Exit(1);
        }
    }
}
#endif
