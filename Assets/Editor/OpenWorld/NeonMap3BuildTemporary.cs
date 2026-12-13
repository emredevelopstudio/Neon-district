#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

public static class NeonMap3BuildTemporary
{
    public static void Build()
    {
        const string folder = "Builds/MapGPS20Test";
        if (!File.Exists(folder + "/NeonDistrictMapQA.exe"))
            throw new InvalidOperationException("Expected the previously created map test build; refusing other output.");
        var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
            locationPathName = folder + "/NeonDistrictMapQA.exe", target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        });
        if (result.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Map 3 test build failed: " + result.summary.result);
        UnityEngine.Debug.Log("MAP 3 BUILD PASS: " + result.summary.outputPath);
    }
}
#endif
