#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Build to a separate folder; installation happens only after native validation.
public static class NeonF82GraphicsWindowsBuild
{
    public const string Output = "Builds/F82GraphicsStaged/NeonDistrictOpenWorld.exe";
    public static void Run()
    {
        string evidence = Path.GetFullPath("Projektmaterial/VehicleGraphics20261111/F82/WindowsBuild");
        Directory.CreateDirectory(evidence);
        try
        {
            string[] expected = {
                "40fe848f178e7c552c8f2b6b02b75da05fa96219ec9e5c4fa7baca0739cb697a",
                "711848d8abc2329cc76b951afa0ff3cfcd62ec41217a2583dcf7e789505a24c3",
                "ff7f3d03b8933ad8b87f039d624737796b4b69cbd6ed1108eddf0db4d5f1fa3a"
            };
            for (int i = 0; i < expected.Length; i++)
            {
                string resource = "F82Graphics/f82_lod" + i;
                string path = "Assets/Resources/" + resource + ".glb";
                using (var sha = SHA256.Create())
                {
                    string actual = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
                    if (actual != expected[i]) throw new InvalidOperationException("Validated F82 source changed: " + path);
                }
                var asset = Resources.Load<GameObject>(resource);
                if (asset == null || asset.GetComponentsInChildren<MeshFilter>(true).Length != 359)
                    throw new InvalidOperationException("F82 resource did not import completely: " + resource);
            }
            if (Physics.simulationMode != SimulationMode.FixedUpdate)
                throw new InvalidOperationException("Existing physics simulation mode is not FixedUpdate");
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { NeonOpenWorldEditor.ScenePath },
                locationPathName = Path.GetFullPath(Output),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.CompressWithLz4
            });
            File.WriteAllText(Path.Combine(evidence, "build-result.txt"),
                $"Result={result.summary.result}\nUnity={Application.unityVersion}\nGUID={result.summary.guid}\nOutput={Path.GetFullPath(Output)}\nErrors={result.summary.totalErrors}\nWarnings={result.summary.totalWarnings}\nSeconds={result.summary.totalTime.TotalSeconds}\nBytes={result.summary.totalSize}\n");
            if (result.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Windows build failed");
            Debug.Log("F82 GRAPHICS WINDOWS BUILD PASS " + Path.GetFullPath(Output));
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(evidence, "build-failed.txt"), error.ToString());
            Debug.LogException(error); EditorApplication.Exit(1);
        }
    }
}
#endif
