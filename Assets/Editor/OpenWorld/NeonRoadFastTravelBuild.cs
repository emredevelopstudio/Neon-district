#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonRoadFastTravelBuild
{
    public static void Run()
    { Build(true); }

    // For fixture-only rebuilds after a successful selector check. Runtime road
    // selection and source network must be unchanged when using this entry.
    public static void RebuildVerified()
    { Build(false); }

    private static void Build(bool validate)
    {
        try
        {
            if (validate && !NeonRoadFastTravelValidation.Check()) throw new InvalidOperationException("Road selection validation failed");
            if (!validate && (!File.Exists("Projektmaterial/Schnellreise/Strassenauswahl-Validierung.json") ||
                !JsonUtility.FromJson<NeonRoadFastTravelValidation.Report>(File.ReadAllText("Projektmaterial/Schnellreise/Strassenauswahl-Validierung.json")).passed))
                throw new InvalidOperationException("Prior successful selector report required");
            const string output = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = output, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            Directory.CreateDirectory("Projektmaterial/Schnellreise");
            File.WriteAllText("Projektmaterial/Schnellreise/Windows-Build.txt",
                $"Result: {report.summary.result}\nOutput: {Path.GetFullPath(output)}\nErrors: {report.summary.totalErrors}\nWarnings: {report.summary.totalWarnings}\nSeconds: {report.summary.totalTime.TotalSeconds:F1}\n");
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Windows build failed");
            Debug.Log("ROAD FAST TRAVEL WINDOWS BUILD PASS: " + Path.GetFullPath(output));
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogError(e); EditorApplication.Exit(1); }
    }
}
#endif
