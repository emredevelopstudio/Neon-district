#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonWorkshop44Build
{
    const string Folder = "Builds/Workshop44Test";
    const string Exe = Folder + "/NeonDistrictWorkshop44QA.exe";
    const string MarkerName = ".neon-workshop44-owner";
    const string ManifestName = ".neon-workshop44-manifest.json";
    const string Marker = "NEON-DISTRICT-WORKSHOP44-QA-V1\ncompany=NeonDistrictQA\nproduct=NeonDistrictWorkshop44QA\nexe=NeonDistrictWorkshop44QA.exe\n";
    const string MainExe = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
    const string MainAssembly = "Builds/OpenWorldWindows/NeonDistrictOpenWorld_Data/Managed/Assembly-CSharp.dll";

    [Serializable] sealed class Proof
    {
        public string testExe, mainExe, mainAssembly, mainExeBefore, mainExeAfter, mainAssemblyBefore, mainAssemblyAfter, result, error;
        public bool mainBuildUnchanged, settingsRestored;
        public string originalCompany, originalProduct;
        public int originalWidth, originalHeight;
        public bool originalTiming;
    }
    [Serializable] sealed class Manifest
    {
        public string owner = "NEON-DISTRICT-WORKSHOP44-QA-V1";
        public List<string> paths = new List<string>();
        public List<string> hashes = new List<string>();
    }

    public static void Build()
    {
        if (!File.Exists(NeonOpenWorldEditor.ScenePath) || Physics.simulationMode != SimulationMode.FixedUpdate)
            throw new InvalidOperationException("Open-world scene or FixedUpdate physics is unavailable.");
        ValidateOrCreateOwnedFolder();
        string oldCompany = PlayerSettings.companyName, oldProduct = PlayerSettings.productName;
        int oldWidth = PlayerSettings.defaultScreenWidth, oldHeight = PlayerSettings.defaultScreenHeight;
        bool oldTiming = PlayerSettings.enableFrameTimingStats;
        var proof = new Proof { testExe=Path.GetFullPath(Exe), mainExe=Path.GetFullPath(MainExe), mainAssembly=Path.GetFullPath(MainAssembly),
            mainExeBefore=Hash(MainExe), mainAssemblyBefore=Hash(MainAssembly), result="FAILED",
            originalCompany=oldCompany, originalProduct=oldProduct, originalWidth=oldWidth, originalHeight=oldHeight, originalTiming=oldTiming };
        Exception failure = null;
        try
        {
            if (proof.mainExeBefore == "MISSING" || proof.mainAssemblyBefore == "MISSING")
                throw new InvalidOperationException("Regular Windows executable or main managed assembly is missing; cannot verify preservation.");
            PlayerSettings.companyName = "NeonDistrictQA"; PlayerSettings.productName = "NeonDistrictWorkshop44QA";
            PlayerSettings.defaultScreenWidth = 1920; PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.enableFrameTimingStats = true;
            BuildReport result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { NeonOpenWorldEditor.ScenePath }, locationPathName = Exe,
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None,
                extraScriptingDefines = new[] { "NEON_WORKSHOP44_QA" }
            });
            if (result.summary.result != BuildResult.Succeeded || !File.Exists(Exe))
                throw new InvalidOperationException("Workshop 4.4 test build failed: " + result.summary.result);
            ValidateTopLevel();
            proof.result = "BUILT";
        }
        catch (Exception ex) { failure = ex; proof.error = ex.ToString(); }
        finally
        {
            PlayerSettings.companyName = oldCompany; PlayerSettings.productName = oldProduct;
            PlayerSettings.defaultScreenWidth = oldWidth; PlayerSettings.defaultScreenHeight = oldHeight;
            PlayerSettings.enableFrameTimingStats = oldTiming;
            proof.settingsRestored = PlayerSettings.companyName == oldCompany && PlayerSettings.productName == oldProduct &&
                PlayerSettings.defaultScreenWidth == oldWidth && PlayerSettings.defaultScreenHeight == oldHeight &&
                PlayerSettings.enableFrameTimingStats == oldTiming;
            proof.mainExeAfter = Hash(MainExe); proof.mainAssemblyAfter = Hash(MainAssembly);
            proof.mainBuildUnchanged = proof.mainExeBefore == proof.mainExeAfter && proof.mainAssemblyBefore == proof.mainAssemblyAfter;
            try { SaveOwnedManifest(); }
            catch (Exception ex) { if (failure == null) failure = ex; proof.error += "\nManifest: " + ex; proof.result = "FAILED"; }
            if (!proof.settingsRestored || !proof.mainBuildUnchanged) proof.result = "FAILED";
            string report = Path.GetFullPath("Projektmaterial/Werkstatt44-Testbuild-Nachweis-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0,8) + ".json");
            try
            {
                using (var file = new StreamWriter(new FileStream(report, FileMode.CreateNew, FileAccess.Write), new UTF8Encoding(false)))
                    file.Write(JsonUtility.ToJson(proof, true));
                Debug.Log("WORKSHOP44 TEST BUILD PROOF: " + report);
            }
            catch (Exception ex) { if (failure == null) failure = ex; Debug.LogException(ex); }
        }
        if (failure != null) throw new InvalidOperationException("Workshop 4.4 test build failed", failure);
        if (!proof.settingsRestored || !proof.mainBuildUnchanged)
            throw new InvalidOperationException("QA build changed main build or did not restore PlayerSettings; inspect proof.");
        Debug.Log("WORKSHOP44 TEST BUILD PASS: " + Path.GetFullPath(Exe));
    }

    static string Hash(string path)
    {
        if (!File.Exists(path)) return "MISSING";
        using (var stream = File.OpenRead(path))
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }
    static void ValidateOrCreateOwnedFolder()
    {
        if (Directory.Exists(Folder)) { ValidateOwnedFolder(); return; }
        Directory.CreateDirectory(Folder);
        string markerPath = Path.Combine(Folder, MarkerName);
        using (var writer = new StreamWriter(new FileStream(markerPath, FileMode.CreateNew, FileAccess.Write), new UTF8Encoding(false))) writer.Write(Marker);
        ValidateOwnedFolder();
    }
    static void ValidateOwnedFolder()
    {
        ValidateTopLevel();
        var paths = OwnedFiles();
        string manifestPath = Path.Combine(Folder, ManifestName);
        if (!File.Exists(manifestPath))
        {
            if (paths.Count != 0) throw new InvalidOperationException("Existing test files have no ownership manifest.");
            return;
        }
        Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
        if (manifest == null || manifest.owner != "NEON-DISTRICT-WORKSHOP44-QA-V1" || manifest.paths == null || manifest.hashes == null ||
            manifest.paths.Count != paths.Count || manifest.hashes.Count != paths.Count)
            throw new InvalidOperationException("Invalid or incomplete Workshop44 ownership manifest.");
        for (int i = 0; i < paths.Count; i++)
            if (paths[i] != manifest.paths[i] || Hash(Path.Combine(Folder, paths[i])) != manifest.hashes[i])
                throw new InvalidOperationException("Unexpected or modified test-build content: " + paths[i]);
    }
    static void ValidateTopLevel()
    {
        if ((File.GetAttributes(Folder) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Test output must not be a directory link.");
        string markerPath = Path.Combine(Folder, MarkerName);
        if (!File.Exists(markerPath) || File.ReadAllText(markerPath) != Marker)
            throw new InvalidOperationException("Existing test folder has no matching Workshop44 owner marker.");
        foreach (string entry in Directory.GetFileSystemEntries(Folder))
        {
            string name = Path.GetFileName(entry);
            bool allowed = name == MarkerName || name == ManifestName || name == "NeonDistrictWorkshop44QA.exe" ||
                name == "NeonDistrictWorkshop44QA_Data" || name == "NeonDistrictWorkshop44QA_BackUpThisFolder_ButDontShipItWithYourGame" ||
                name == "NeonDistrictWorkshop44QA_BurstDebugInformation_DoNotShip" || name == "UnityPlayer.dll" ||
                name == "UnityCrashHandler64.exe" || name == "MonoBleedingEdge" || name == "D3D12" ||
                name == "dstorage.dll" || name == "dstoragecore.dll";
            if (!allowed || (File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Unexpected or linked item in test build folder: " + name);
        }
    }
    static List<string> OwnedFiles()
    {
        var result = new List<string>();
        var pending = new Stack<string>(); pending.Push(Folder);
        string root = Path.GetFullPath(Folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        while (pending.Count > 0)
            foreach (string entry in Directory.GetFileSystemEntries(pending.Pop()))
            {
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Linked content is not permitted in the test build: " + entry);
                if ((attributes & FileAttributes.Directory) != 0) { pending.Push(entry); continue; }
                string absolute = Path.GetFullPath(entry);
                if (!absolute.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Unexpected build file path.");
                string relative = absolute.Substring(root.Length);
                if (relative == MarkerName || relative == ManifestName) continue;
                result.Add(relative);
            }
        result.Sort(StringComparer.Ordinal); return result;
    }
    static void SaveOwnedManifest()
    {
        ValidateTopLevel();
        var manifest = new Manifest();
        foreach (string path in OwnedFiles()) { manifest.paths.Add(path); manifest.hashes.Add(Hash(Path.Combine(Folder,path))); }
        string target = Path.Combine(Folder, ManifestName);
        string temporary = Path.Combine(Folder, ManifestName + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var writer = new StreamWriter(new FileStream(temporary, FileMode.CreateNew, FileAccess.Write),new UTF8Encoding(false)))
                writer.Write(JsonUtility.ToJson(manifest,true));
            if (File.Exists(target)) File.Replace(temporary,target,null); else File.Move(temporary,target);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
#endif
