#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Reporting;

public static class NeonG82ReplacementBuild
{
    public static void Run()
    {
        try
        {
            string executable = Path.GetFullPath("Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe");
            string assembly = Path.Combine(Path.GetDirectoryName(executable), "NeonDistrictOpenWorld_Data/Managed/Assembly-CSharp.dll");
            if (!File.Exists(executable) || !File.Exists(assembly)) throw new InvalidOperationException("Existing Windows player missing");
            foreach (Process process in Process.GetProcessesByName("NeonDistrictOpenWorld"))
            {
                using (process)
                    if (string.Equals(process.MainModule.FileName, executable, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("The target Windows player is running");
            }
            string expected = Argument("-neon-g82-before-sha");
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(assembly))
            {
                string actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                if (string.IsNullOrEmpty(expected) || !string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Windows player changed since backup");
            }
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = executable,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Windows build failed: " + report.summary.result);
            UnityEngine.Debug.Log("G82 REPLACEMENT WINDOWS BUILD PASS " + executable);
            EditorApplication.Exit(0);
        }
        catch (Exception exception)
        {
            UnityEngine.Debug.LogError("G82 REPLACEMENT WINDOWS BUILD FAIL " + exception);
            EditorApplication.Exit(1);
        }
    }

    private static string Argument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == name) return args[i + 1];
        return null;
    }
}
#endif
