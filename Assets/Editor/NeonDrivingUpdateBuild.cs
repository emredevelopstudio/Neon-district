#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

public static class NeonDrivingUpdateBuild
{
    public static void BuildWindows()
    {
        const string output = "Builds/VillaWindows/NeonDistrictVilla.exe";
        Directory.CreateDirectory("Builds/VillaWindows");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
            locationPathName = output, target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Windows build failed: " + report.summary.result);
        UnityEngine.Debug.Log("DRIVING UPDATE BUILD SUCCEEDED: " + output);
    }
}
#endif
