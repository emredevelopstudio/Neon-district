#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Publishes only to the explicitly verified existing Windows destination.
public static class NeonRaceWindowsBuild
{
    [Serializable] private sealed class Proof
    {
        public string result, output, beforeSha256, afterSha256, sourceCommit;
        public int errors, warnings;
        public double seconds;
        public ulong bytes;
    }
    private static string Argument(string name)
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1];
        return null;
    }
    private static string Hash(string path)
    {
        using (var file = File.OpenRead(path)) using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
    }
    private static void ValidateExistingAssets()
    {
        typeof(NeonRingTerrainBake).GetMethod("ValidateCore", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        const string folder = "Assets/Resources/NeonRingForest/";
        var manifest = JsonUtility.FromJson<NeonRingForestBake.Manifest>(File.ReadAllText(folder + "Manifest.json"));
        if (manifest == null || manifest.version != 1 || manifest.resolution != 512 || manifest.imageHashes == null || manifest.imageHashes.Length != 12)
            throw new InvalidOperationException("Ring forest manifest missing or incomplete");
        for (int species = 0; species < 3; species++) for (int view = 0; view < 4; view++)
        {
            string image = folder + "Tree" + species + "_" + view + ".png";
            if (!File.Exists(image) || Hash(image) != manifest.imageHashes[species * 4 + view])
                throw new InvalidOperationException("Existing Ring forest image differs from its manifest: " + image);
            var importer = AssetImporter.GetAtPath(image) as TextureImporter;
            if (importer == null || !importer.alphaIsTransparency || !importer.mipmapEnabled || !importer.mipMapsPreserveCoverage || importer.wrapMode != TextureWrapMode.Clamp)
                throw new InvalidOperationException("Ring forest image importer changed: " + image);
        }
        if (Physics.simulationMode != SimulationMode.FixedUpdate || !File.Exists(NeonOpenWorldEditor.ScenePath))
            throw new InvalidOperationException("Open-world scene or fixed-update physics unavailable");
        Debug.Log("RACE BUILD PREFLIGHT PASS: Ring terrain and the 12 existing forest image hashes and importers");
    }
    public static void Validate()
    {
        try { ValidateExistingAssets(); EditorApplication.Exit(0); }
        catch (Exception error) { Debug.LogError("RACE BUILD PREFLIGHT FAIL " + error); EditorApplication.Exit(1); }
    }
    // The isolated diagnostic player uses its own Unity preferences and save
    // path, so it can be tested while a different Neon District player runs.
    public static void BuildIsolated()
    {
        string company = PlayerSettings.companyName, product = PlayerSettings.productName;
        try
        {
            ValidateExistingAssets();
            string output = Argument("-neon-race-isolated-output");
            if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output)) throw new InvalidOperationException("Explicit isolated target required");
            output = Path.GetFullPath(output);
            if (Path.GetFileName(output) != "NeonDistrictOpenWorld.exe" || new DirectoryInfo(Path.GetDirectoryName(output)).Name != "RennmenueIsoliert")
                throw new InvalidOperationException("Dedicated RennmenueIsoliert output required");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            PlayerSettings.companyName = "NeonDistrictRaceQA"; PlayerSettings.productName = "RennmenueTest";
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { NeonOpenWorldEditor.ScenePath },
                locationPathName = output, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None });
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0)
                throw new InvalidOperationException("Isolated Windows build failed: " + report.summary.result);
            Debug.Log("RACE ISOLATED WINDOWS BUILD PASS " + output);
        }
        catch (Exception error) { Debug.LogError("RACE ISOLATED WINDOWS BUILD FAIL " + error); EditorApplication.Exit(1); return; }
        finally { PlayerSettings.companyName = company; PlayerSettings.productName = product; }
        EditorApplication.Exit(0);
    }
    public static void Build()
    {
        try
        {
            ValidateExistingAssets();
            string output = Argument("-neon-race-windows-output"), before = Argument("-neon-race-before-sha");
            if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output)) throw new InvalidOperationException("Explicit Windows target required");
            output = Path.GetFullPath(output);
            if (Path.GetFileName(output) != "NeonDistrictOpenWorld.exe" || new DirectoryInfo(Path.GetDirectoryName(output)).Name != "OpenWorldWindows" || !File.Exists(output))
                throw new InvalidOperationException("Existing OpenWorldWindows target required");
            string assembly = Path.Combine(Path.GetDirectoryName(output), "NeonDistrictOpenWorld_Data/Managed/Assembly-CSharp.dll");
            if (string.IsNullOrEmpty(before) || !string.Equals(before, Hash(assembly), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Windows target changed after backup; refusing to overwrite it");
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { NeonOpenWorldEditor.ScenePath }, locationPathName = output,
                target = BuildTarget.StandaloneWindows64, options = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-race-scripts-only") >= 0
                    ? BuildOptions.BuildScriptsOnly : BuildOptions.None });
            var proof = new Proof { result = report.summary.result.ToString(), output = output, beforeSha256 = before,
                afterSha256 = Hash(assembly), sourceCommit = Argument("-neon-race-source-commit"), errors = report.summary.totalErrors,
                warnings = report.summary.totalWarnings, seconds = report.summary.totalTime.TotalSeconds, bytes = report.summary.totalSize };
            File.WriteAllText("Projektmaterial/Rennmenue-Windows-Build.json", JsonUtility.ToJson(proof, true));
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0)
                throw new InvalidOperationException("Windows build failed: " + report.summary.result);
            Debug.Log("RACE WINDOWS BUILD PASS " + JsonUtility.ToJson(proof)); EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogError("RACE WINDOWS BUILD FAIL " + error); EditorApplication.Exit(1); }
    }
}
#endif
