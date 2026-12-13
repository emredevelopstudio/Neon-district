#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class PrototypeBuild
{
    // Keep one Windows installation. Future builds update this same directory.
    private const string WindowsBuildDirectory = "Builds/Windows";

    [MenuItem("Neon District/Windows-Version aktualisieren")]
    public static void BuildWindows()
    {
        ValidatePhysicsSimulation();
        const string scene = "Assets/NeonDistrictPrototype/TestDriveV4.unity";
        if (!File.Exists(scene)) throw new FileNotFoundException("Create the prototype scene first", scene);
        Directory.CreateDirectory(WindowsBuildDirectory);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { scene },
            locationPathName = WindowsBuildDirectory + "/NeonDistrict.exe",
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Windows build failed: " + report.summary.result);
        UnityEngine.Debug.Log("Prototype Windows build succeeded: " + report.summary.outputPath);
    }

    public static void BuildAndroid()
    {
        ValidatePhysicsSimulation();
        const string scene = "Assets/NeonDistrictPrototype/TestDriveV3.unity";
        if (!File.Exists(scene)) throw new FileNotFoundException("Create the prototype scene first", scene);
        Directory.CreateDirectory("Builds/AndroidV3");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = new[] { scene },
            locationPathName = "Builds/AndroidV3/NeonDistrict.apk",
            target = BuildTarget.Android,
            options = BuildOptions.Development
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Android build failed: " + report.summary.result);
        UnityEngine.Debug.Log("Prototype Android build succeeded: " + report.summary.outputPath);
    }

    private static void ValidatePhysicsSimulation()
    {
        // A manual Physics.Simulate test can persist the global Script setting.
        // The actual game relies on Unity advancing its physics each fixed step.
        if (Physics.simulationMode != SimulationMode.FixedUpdate)
            throw new InvalidOperationException("Vehicle build requires Physics Simulation Mode = Fixed Update. Manual simulation would freeze the car in the player.");
    }
}
#endif
