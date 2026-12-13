#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Build the shared Windows player and retain the exact reviewed source identity.</summary>
public static class NeonUrpEnvironmentBuild
{
    public const string Evidence = "Projektmaterial/URP-Suedreise-20261104";

    public static void Run()
    {
        Directory.CreateDirectory(Evidence);
        try
        {
            // PBR lighting and texture blending must happen in linear light.
            // Albedo imports stay sRGB; normals, masks and HDR remain data.
            PlayerSettings.colorSpace = ColorSpace.Linear;
            NeonRingTerrainBake.BakeMenu();
            NeonEnvironmentPbrValidation.Validate();
            Debug.Log(NeonInstancedGrass.ValidateMeadowDistribution());
            Debug.Log("Vegetation interpolation cases=" + NeonInstancedGrass.ValidateInterpolationGrid());
            AssetDatabase.SaveAssets();
            WriteSourceManifest();
            const string player = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = player,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            File.WriteAllText(Evidence + "/Build.txt",
                $"Result={result.summary.result}\nUnity={Application.unityVersion}\n" +
                $"Output={Path.GetFullPath(player)}\nColourSpace={PlayerSettings.colorSpace}\n" +
                $"Errors={result.summary.totalErrors}\nWarnings={result.summary.totalWarnings}\n" +
                $"Seconds={result.summary.totalTime.TotalSeconds:F3}\nBytes={result.summary.totalSize}\n");
            if (result.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Environment Windows build failed");
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            File.WriteAllText(Evidence + "/Build-Failed.txt", error.ToString());
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }

    static void WriteSourceManifest()
    {
        var lines = new StringBuilder();
        using (var hash = SHA256.Create())
        {
            foreach (string path in Directory.EnumerateFiles("Assets", "*", SearchOption.AllDirectories)
                .Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ||
                            p.EndsWith(".shader", StringComparison.OrdinalIgnoreCase) ||
                            p.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.Ordinal))
            {
                string digest = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
                lines.Append(digest).Append("  ").AppendLine(path.Replace('\\', '/'));
            }
        }
        File.WriteAllText(Evidence + "/Built-Sources.sha256", lines.ToString());
    }
}
#endif
