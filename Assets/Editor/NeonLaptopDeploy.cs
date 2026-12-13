#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

// Baut das Spiel und legt es in C:\NeonDistrict-Builds ab, damit der Laptop es ueber Tailscale abholen kann.
// Batch (z. B. durch Claude):
//   Unity.exe -batchmode -quit -projectPath <Projekt> -executeMethod NeonLaptopDeploy.BuildAndDeployBatch -logFile <log>
public static class NeonLaptopDeploy
{
    // 04.12.2026: no longer exports straight into Builds/OpenWorldWindows (that dropped every file the sessions
    // delivered only into the main build); the full build goes through NeonGrafikBuild and is then swapped in.
    [MenuItem("Neon District/Laptop/Bauen und an Laptop bereitstellen")]
    public static void BuildAndDeploy()
    {
        NeonGrafikBuild.BuildInto(NeonGrafikBuild.DefaultOutput);
        NeonGrafikBuild.SwapIntoMain(NeonGrafikBuild.DefaultOutput);
        Deploy();
    }

    [MenuItem("Neon District/Laptop/Nur letzten Build bereitstellen")]
    public static void Deploy()
    {
        string script = Path.GetFullPath("Laptop-Bereitstellen.ps1");
        var info = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\"") {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        using (var process = Process.Start(info))
        {
            string output = process.StandardOutput.ReadToEnd();
            string error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new InvalidOperationException("Bereitstellung fehlgeschlagen:\n" + output + error);
            UnityEngine.Debug.Log("LAPTOP DEPLOY OK\n" + output);
        }
    }

    public static void BuildAndDeployBatch()
    {
        try { BuildAndDeploy(); EditorApplication.Exit(0); }
        catch (Exception e) { UnityEngine.Debug.LogError("LAPTOP DEPLOY FAIL " + e); EditorApplication.Exit(1); }
    }
}
#endif
