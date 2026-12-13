#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Separate, immutable-input Windows investigation builds. Never rebakes caches
// or overwrites the main player. Development capture costs are measured separately
// from release gameplay FPS; no automatic Profiler connection is requested.
public static class NeonPerformanceInvestigationBuild
{
    public static void Run()
    {
        string output = null;
        bool ownsOutput = false;
        bool restoreJobs = false, originalJobs = false;
        try
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Run this builder in a separate batch Editor in Edit Mode.");
            string[] args = Environment.GetCommandLineArgs();
            string requested = Argument(args, "-neon-build-output");
            string project = Path.GetFullPath(".");
            string builds = Path.GetFullPath(Path.Combine(project, "Builds")) + Path.DirectorySeparatorChar;
            output = Path.GetFullPath(Path.Combine(project, requested));
            if (!output.StartsWith(builds, StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(output).StartsWith("PerfRidge-20261111", StringComparison.Ordinal) ||
                Path.GetDirectoryName(output).TrimEnd(Path.DirectorySeparatorChar) != builds.TrimEnd(Path.DirectorySeparatorChar))
                throw new ArgumentException("Choose a direct Builds/PerfRidge-20261111* output directory.");
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new InvalidOperationException("Refusing to overwrite an existing investigation output: " + output);
            Directory.CreateDirectory(output);
            ownsOutput = true;
            string before = SourceManifest();
            File.WriteAllText(Path.Combine(output, "Sources-before.sha256"), before, new UTF8Encoding(false));
            // Validate() exits the Editor, so use the public no-exit build guard.
            // This checks the generator stamp and every stored owned-mesh hash.
            // A stale cache must be explicitly reviewed/revalidated before retrying.
            new NeonRingTerrainBake().OnPreprocessBuild(null);
            NeonGraphicsOptionsValidation.ValidateBeforeBuild();
            if (SourceManifest() != before) throw new InvalidOperationException("Build inputs changed during validation.");
            bool development = Array.IndexOf(args, "-neon-development") >= 0;
            originalJobs = PlayerSettings.graphicsJobs;
            BuildReport result;
            try
            {
                // Native GPU profiling is unsupported with Graphics Jobs.
                // Only the Development investigation changes this setting;
                // release comparison builds retain the user's exact configuration.
                if (development) { restoreJobs = true; PlayerSettings.graphicsJobs = false; }
                result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                    locationPathName = Path.Combine(output, "NeonDistrictOpenWorld.exe"),
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.CompressWithLz4 | (development ? BuildOptions.Development : BuildOptions.None)
                });
            }
            finally
            {
                if (restoreJobs) { PlayerSettings.graphicsJobs = originalJobs; restoreJobs = false; }
            }
            string after = SourceManifest();
            File.WriteAllText(Path.Combine(output, "Sources-after.sha256"), after, new UTF8Encoding(false));
            bool unchanged = before == after;
            string summary = "Result=" + result.summary.result + "\nUnity=" + Application.unityVersion +
                "\nDevelopment=" + development + "\nSourceInputsUnchanged=" + unchanged +
                "\nAuthoredGraphicsJobs=" + originalJobs + "\nBuiltGraphicsJobs=" + (development ? false : originalJobs) +
                "\nFpsComparability=" + (development ? "Development / Graphics Jobs off: attribution only, not comparable to release FPS" : "Release / original Graphics Jobs setting") +
                "\nErrors=" + result.summary.totalErrors + "\nWarnings=" + result.summary.totalWarnings +
                "\nSeconds=" + result.summary.totalTime.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture) +
                "\nBytes=" + result.summary.totalSize + "\nOutput=" + output + "\n";
            File.WriteAllText(Path.Combine(output, "Build-evidence.txt"), summary, new UTF8Encoding(false));
            if (!unchanged) throw new InvalidOperationException("Inputs changed while Unity built the player. Output retained as INVALID evidence; do not benchmark it.");
            if (result.summary.result != BuildResult.Succeeded || result.summary.totalErrors != 0)
                throw new InvalidOperationException("Investigation build failed: " + result.summary.result);
            Debug.Log("PERFORMANCE INVESTIGATION BUILD PASS " + summary);
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            if (restoreJobs) PlayerSettings.graphicsJobs = originalJobs;
            if (ownsOutput)
                File.WriteAllText(Path.Combine(output, "INVALID-Build.txt"), error.ToString());
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }

    static string Argument(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        if (i < 0 || i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1])) throw new ArgumentException("Missing " + name);
        return args[i + 1];
    }

    static string SourceManifest()
    {
        // Include authored graphics/scene/material settings, not only C# code.
        // Large imported textures/models are identified by their import settings;
        // asset files are read and never modified by this builder.
        string[] extensions = { ".cs", ".shader", ".shadergraph", ".shadersubgraph", ".compute", ".hlsl", ".cginc", ".asmdef", ".asmref", ".rsp", ".unity", ".mat", ".prefab", ".asset", ".json", ".meta" };
        var assets = Directory.EnumerateFiles("Assets", "*", SearchOption.AllDirectories)
            .Where(p => extensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase));
        var settings = Directory.EnumerateFiles("ProjectSettings", "*", SearchOption.AllDirectories);
        var packages = new[] { "Packages/manifest.json", "Packages/packages-lock.json" }.Where(File.Exists);
        var result = new StringBuilder();
        using (var sha = SHA256.Create())
            foreach (string path in assets.Concat(settings).Concat(packages).OrderBy(p => p, StringComparer.Ordinal))
            {
                using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    result.Append(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""));
                result.Append("  ").AppendLine(path.Replace('\\', '/'));
            }
        return result.ToString();
    }
}
#endif
