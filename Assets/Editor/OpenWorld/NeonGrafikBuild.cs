#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Full Windows player build (04.12.2026: the way back from DLL grafts to complete Unity builds).
// It never exports straight into the main build Builds/OpenWorldWindows: since 22.11.2026 the sessions deliver
// parts of the game only into that folder (cars, villas, story texts and sounds in StreamingAssets, the car
// library NeonCabinDonors.dll). Unity would drop them. So the export goes to Builds/OpenWorldWindows-Komplett
// (or -neon-build-output Builds/<folder>), then everything that only exists in the main build is taken over, and
// the folder is swapped in by a separate step after the photo test (Tools/Grafik20261204/komplettbuild_tauschen.py).
// The old audit pipeline's evidence pins are tolerated (NeonExactNavigationBakeTool.EvidenceTolerant): the
// published world and navigation data are still restored and checked.
// Batch mode: -executeMethod NeonGrafikBuild.Run [-neon-build-output Builds/<folder>]
public static class NeonGrafikBuild
{
    // The main build always carries the local developer mode. Its menu entry stays hidden unless this
    // Windows profile has the marker file NeonDeveloperMode.LocalMarkerName in persistentDataPath.
    // Without this define every full export silently dropped the mode (lost again after 24.11.2026).
    public static readonly string[] MainBuildDefines = { "NEON_LOCAL_DEVELOPER" };
    public const string MainFolder = "Builds/OpenWorldWindows", DefaultOutput = "Builds/OpenWorldWindows-Komplett";
    const string DataFolder = "NeonDistrictOpenWorld_Data";

    public static void Run()
    {
        try
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-neon-build-output");
            string folder = index >= 0 && index + 1 < args.Length ? args[index + 1].Replace('\\', '/').TrimEnd('/') : DefaultOutput;
            BuildInto(folder);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError("GRAFIK WINDOWS BUILD FAILED: " + e);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    public static void BuildInto(string folder)
    {
        if (!folder.StartsWith("Builds/", StringComparison.Ordinal))
            throw new ArgumentException("Output must be a folder below Builds/");
        if (string.Equals(Path.GetFullPath(folder), Path.GetFullPath(MainFolder), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Never export straight into " + MainFolder + ": it holds delivered files Unity would drop");
        Directory.CreateDirectory(folder);
        NeonExactNavigationBakeTool.EvidenceTolerant = true;
        try
        {
            NeonReferenceUrbanPhysicalValidation.PreparePublishedReport();
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { NeonOpenWorldEditor.ScenePath },
                locationPathName = folder + "/NeonDistrictOpenWorld.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
                extraScriptingDefines = MainBuildDefines
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Build " + report.summary.result + ", errors=" + report.summary.totalErrors);
            RequireDeveloperMode(folder);
            Debug.Log("GRAFIK WINDOWS BUILD PASS: " + report.summary.outputPath + " size=" + report.summary.totalSize +
                " seconds=" + report.summary.totalTime.TotalSeconds.ToString("F0"));
        }
        finally { NeonExactNavigationBakeTool.EvidenceTolerant = false; }
        if (Directory.Exists(MainFolder)) TakeOverDelivered(MainFolder, folder);
    }

    // Everything the sessions delivered only into the main build: StreamingAssets files the project lacks (or that
    // are newer there), extra managed libraries with their registration, and the build log Build-Info.txt.
    public static void TakeOverDelivered(string main, string fresh)
    {
        int copied = 0, newer = 0;
        string mainAssets = Path.Combine(main, DataFolder, "StreamingAssets"), freshAssets = Path.Combine(fresh, DataFolder, "StreamingAssets");
        if (Directory.Exists(mainAssets))
            foreach (string file in Directory.GetFiles(mainAssets, "*", SearchOption.AllDirectories))
            {
                string rel = file.Substring(mainAssets.Length + 1), target = Path.Combine(freshAssets, rel);
                string source = Path.Combine("Assets/StreamingAssets", rel);
                bool missing = !File.Exists(target);
                bool takeMain = missing || File.Exists(source) && File.GetLastWriteTimeUtc(file) > File.GetLastWriteTimeUtc(source) && Hash(file) != Hash(target);
                if (!takeMain) continue;
                if (!missing) { newer++; Debug.LogWarning("KOMPLETTBUILD: StreamingAssets/" + rel.Replace('\\', '/') + " im Hauptbuild neuer als im Projekt, uebernommen"); }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, true);
                copied++;
            }

        // Extra libraries: copied when missing. Libraries an earlier takeover brought in (listed in the marker file)
        // are refreshed when the main build got a newer delivery meanwhile (the vehicle session swaps
        // NeonCabinDonors.dll on its own), together with their start-up registrations.
        string mainManaged = Path.Combine(main, DataFolder, "Managed"), freshManaged = Path.Combine(fresh, DataFolder, "Managed");
        string marker = Path.Combine(fresh, DataFolder, "Komplettbuild-Bibliotheken.txt");
        var delivered = new List<string>(File.Exists(marker) ? File.ReadAllLines(marker) : new string[0]);
        var mainAssemblies = JsonUtility.FromJson<ScriptingAssemblies>(File.ReadAllText(Path.Combine(main, DataFolder, "ScriptingAssemblies.json")));
        string freshList = Path.Combine(fresh, DataFolder, "ScriptingAssemblies.json");
        var freshAssemblies = JsonUtility.FromJson<ScriptingAssemblies>(File.ReadAllText(freshList));
        var addedAssemblies = new List<string>();
        var names = new List<string>(freshAssemblies.names); var types = new List<int>(freshAssemblies.types);
        for (int i = 0; i < mainAssemblies.names.Length; i++)
        {
            string name = mainAssemblies.names[i], source = Path.Combine(mainManaged, name), target = Path.Combine(freshManaged, name);
            if (!File.Exists(source)) continue;
            bool known = names.Contains(name);
            if (known && !(delivered.Contains(name) && Hash(source) != Hash(target))) continue;
            File.Copy(source, target, true);
            if (!known) { names.Add(name); types.Add(mainAssemblies.types[i]); }
            if (!delivered.Contains(name)) delivered.Add(name);
            addedAssemblies.Add(Path.GetFileNameWithoutExtension(name));
        }
        freshAssemblies.names = names.ToArray(); freshAssemblies.types = types.ToArray();
        File.WriteAllText(freshList, JsonUtility.ToJson(freshAssemblies));
        File.WriteAllLines(marker, delivered);

        string freshInit = Path.Combine(fresh, DataFolder, "RuntimeInitializeOnLoads.json");
        var init = JsonUtility.FromJson<InitList>(File.ReadAllText(freshInit));
        var mainInit = JsonUtility.FromJson<InitList>(File.ReadAllText(Path.Combine(main, DataFolder, "RuntimeInitializeOnLoads.json")));
        var entries = new List<InitEntry>(init.root);
        entries.RemoveAll(entry => addedAssemblies.Contains(entry.assemblyName));
        foreach (InitEntry entry in mainInit.root)
            if (addedAssemblies.Contains(entry.assemblyName)) entries.Add(entry);
        init.root = entries.ToArray();
        File.WriteAllText(freshInit, JsonUtility.ToJson(init));

        foreach (string file in Directory.GetFiles(main))
        {
            string target = Path.Combine(fresh, Path.GetFileName(file));
            if (!File.Exists(target)) File.Copy(file, target);
        }
        Debug.Log("KOMPLETTBUILD UEBERNAHME: StreamingAssets " + copied + " Dateien (" + newer + " neuer als Projekt), Bibliotheken: " +
            (addedAssemblies.Count == 0 ? "keine" : string.Join(", ", addedAssemblies)));
    }

    // Batch mode: -executeMethod NeonGrafikBuild.SwapBatch [-neon-build-output Builds/<folder>]
    public static void SwapBatch()
    {
        try
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-neon-build-output");
            SwapIntoMain(index >= 0 && index + 1 < args.Length ? args[index + 1].Replace('\\', '/').TrimEnd('/') : DefaultOutput);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError("KOMPLETTBUILD TAUSCH FAILED: " + e);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    // Puts a finished full build in place of the main build. Files delivered into the main build since the
    // export are taken over once more; the previous main build stays as Builds/OpenWorldWindows-Vorher (one only).
    public static void SwapIntoMain(string fresh)
    {
        const string previous = "Builds/OpenWorldWindows-Vorher";
        if (!File.Exists(Path.Combine(fresh, "NeonDistrictOpenWorld.exe"))) throw new FileNotFoundException("Kein fertiger Build in " + fresh);
        // A running game from the main build locks its files: the move would stop halfway.
        string mainExe = Path.GetFullPath(Path.Combine(MainFolder, "NeonDistrictOpenWorld.exe"));
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("NeonDistrictOpenWorld"))
        {
            string path = null;
            try { path = process.MainModule?.FileName; } catch (Exception) { /* no access: assume it is the main build */ }
            if (path == null || string.Equals(Path.GetFullPath(path), mainExe, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Das Spiel aus " + MainFolder + " laeuft noch (PID " + process.Id + "): erst beenden");
        }
        if (Directory.Exists(MainFolder)) TakeOverDelivered(MainFolder, fresh);
        if (Directory.Exists(previous)) Directory.Delete(previous, true);
        if (Directory.Exists(MainFolder)) Directory.Move(MainFolder, previous);
        Directory.Move(fresh, MainFolder);
        Debug.Log("KOMPLETTBUILD EINGESETZT: " + fresh + " -> " + MainFolder + " (vorheriger Stand: " + previous + ")");
    }

    [Serializable] sealed class ScriptingAssemblies { public string[] names; public int[] types; }
    [Serializable] sealed class InitList { public InitEntry[] root; }
    [Serializable] sealed class InitEntry { public string assemblyName, nameSpace, className, methodName; public int loadTypes; public bool isUnityClass; }

    static string Hash(string path)
    {
        using (var sha = SHA256.Create()) using (var stream = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream));
    }

    // Fails the export when the player assembly lacks the developer mode type.
    public static void RequireDeveloperMode(string folder)
    {
        string assembly = Path.Combine(folder, DataFolder, "Managed", "Assembly-CSharp.dll");
        byte[] bytes = File.ReadAllBytes(assembly);
        byte[] name = System.Text.Encoding.ASCII.GetBytes(nameof(NeonDeveloperMode));
        for (int i = 0; i + name.Length <= bytes.Length; i++)
        {
            int k = 0;
            while (k < name.Length && bytes[i + k] == name[k]) k++;
            if (k == name.Length) return;
        }
        throw new InvalidOperationException("Developer mode missing in " + assembly + " (NEON_LOCAL_DEVELOPER not compiled in).");
    }
}
#endif
