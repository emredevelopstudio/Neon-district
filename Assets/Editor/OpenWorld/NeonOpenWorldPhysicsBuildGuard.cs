#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Every entry point writing the shared Windows player must serialize normal
// automatic physics, including builds following manual editor simulations.
public sealed class NeonOpenWorldPhysicsBuildGuard : IPreprocessBuildWithReport
{
    public int callbackOrder => int.MaxValue;

    public void OnPreprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.StandaloneWindows64 &&
            report.summary.platform != BuildTarget.StandaloneWindows) return;

        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string mainPlayer = Path.GetFullPath(Path.Combine(projectRoot,
            "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe"));
        if (!string.Equals(Path.GetFullPath(report.summary.outputPath), mainPlayer,
            StringComparison.OrdinalIgnoreCase)) return;

        SimulationMode previous = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.FixedUpdate;
        if (Physics.simulationMode != SimulationMode.FixedUpdate)
            throw new BuildFailedException("OpenWorld Windows requires automatic FixedUpdate physics.");

        string message = "OPENWORLD BUILD PHYSICS: FixedUpdate (previous editor mode=" + previous + ")";
        if (previous == SimulationMode.FixedUpdate) Debug.Log(message);
        else Debug.LogWarning(message + "; corrected before player serialization.");
        // Keep this state for the entire build. No runtime or diagnostic code
        // repairs a broken player; the physical driving QA still rejects it.
    }
}
#endif
