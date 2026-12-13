#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

// Produces an independent candidate, so a failed build cannot damage the playable build.
public static class NeonVillaSevenBayBuild
{
    public static void Run()
    {
        string output = Environment.GetEnvironmentVariable("NEON_VILLA_BUILD_OUTPUT");
        if (string.IsNullOrEmpty(output)) throw new InvalidOperationException("NEON_VILLA_BUILD_OUTPUT is required");
        output = Path.GetFullPath(output);
        if (File.Exists(output)) throw new IOException("Refusing to overwrite an existing candidate: " + output);
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { NeonOpenWorldEditor.ScenePath }, locationPathName = output,
            target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Villa Windows build failed: " + report.summary.result);
        UnityEngine.Debug.Log("VILLA WINDOWS CANDIDATE PASS: " + output);
    }
}
#endif
