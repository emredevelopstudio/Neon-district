#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NeonGarageMenuBuild
{
    const string Evidence = "Projektmaterial/NeonGarageMenu";
    public static void Run()
    {
        try
        {
            Directory.CreateDirectory(Evidence);
            var paths = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string path in AssetDatabase.GetAllAssetPaths())
            {
                int marker = path.LastIndexOf("/Resources/", StringComparison.Ordinal);
                if (marker < 0 || !path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;
                paths.Add(path.Substring(marker + 11, path.Length - marker - 15));
            }
            File.WriteAllText("Assets/Resources/NeonMenu/PreloadPaths.json", JsonUtility.ToJson(new NeonMenuPreloader.Catalog { materials = new List<string>(paths).ToArray() }));
            AssetDatabase.ImportAsset("Assets/Resources/NeonMenu/PreloadPaths.json", ImportAssetOptions.ForceSynchronousImport);
            Validate();
            var texture = AssetImporter.GetAtPath("Assets/Resources/NeonMenu/GarageBackground.png") as TextureImporter;
            if (texture == null) throw new InvalidOperationException("Garage background missing");
            texture.textureType = TextureImporterType.Default;
            texture.sRGBTexture = true; texture.mipmapEnabled = false;
            texture.alphaSource = TextureImporterAlphaSource.None;
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.maxTextureSize = 2048;
            texture.textureCompression = TextureImporterCompression.CompressedHQ;
            texture.SaveAndReimport();
            const string output = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = output, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            string report = "Result=" + result.summary.result + "\nErrors=" + result.summary.totalErrors +
                "\nWarnings=" + result.summary.totalWarnings + "\nSeconds=" + result.summary.totalTime.TotalSeconds.ToString("F1") +
                "\nOutput=" + Path.GetFullPath(output) + "\n";
            File.WriteAllText(Evidence + "/Windows-Build.txt", report);
            if (result.summary.result != BuildResult.Succeeded) throw new InvalidOperationException(report);
            Debug.Log("NEON GARAGE MENU BUILD PASS " + Path.GetFullPath(output));
            EditorApplication.Exit(0);
        }
        catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
    }

    [Serializable] private sealed class Entry { public string key; public int value; public bool exists; }
    [Serializable] private sealed class Fixture
    {
        public int version = 1;
        public string activeVehicle = "bmw", ownedVehiclesJson = "{\"vehicleIds\":[\"bmw\"]}";
        public NeonRaceLeaderboard.State leaderboard = new NeonRaceLeaderboard.State();
        public List<Entry> integers = new List<Entry>();
    }

    private static string Payload(bool complete)
    {
        var data = new Fixture();
        for (int i = 0; i < 31; i++) data.integers.Add(new Entry { key = "NeonDistrict.Workshop.Profile.v1.bmw." + i });
        foreach (string suffix in new[] { "Nitro.bmw", "GearCount.bmw", "PopAndBang.bmw", "PopAndBangCount.bmw", "PopAndBangStrength.bmw", "PopAndBangFlames.bmw", "TurboWhistle.bmw", "Engine", "Transmission", "Tires", "Nitro" })
            data.integers.Add(new Entry { key = "NeonDistrict.VehicleTuning." + suffix });
        foreach (string suffix in new[] { "lap", "race.1", "race.3", "race.5", "race.10" })
            data.integers.Add(new Entry { key = "NeonDistrict.NeonRidge.v1.bmw." + suffix, exists = complete, value = complete ? 120000 : 0 });
        data.integers.Add(new Entry { key = NeonRingSession.RecordPrefix + "bmw.lap", exists = complete, value = complete ? 90000 : 0 });
        data.integers.Add(new Entry { key = NeonSaveSystem.TrialBestKey, exists = complete, value = complete ? 30000 : 0 });
        foreach (var point in NeonFastTravelPoints.All) if (!point.AlwaysUnlocked)
            data.integers.Add(new Entry { key = point.Key, exists = complete, value = complete ? 1 : 0 });
        if (complete) foreach (string course in NeonRaceLeaderboard.Courses)
            data.leaderboard.results.Add(new NeonRaceLeaderboard.Result { driver = "Spieler 1", course = course, vehicle = "bmw", milliseconds = 100000 });
        return JsonUtility.ToJson(data);
    }

    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    public static void Validate()
    {
        Directory.CreateDirectory(Evidence);
        string path = Path.GetFullPath(Evidence + "/fixture-" + Guid.NewGuid().ToString("N") + ".json");
        const string MapIsolation = "NeonDistrict.MapUi.Isolated", SavePath = "NeonDistrict.MapUi.SavePath";
        bool oldIsolation = SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), oldMap = SessionState.GetBool(MapIsolation, false);
        string oldPath = SessionState.GetString(SavePath, "");
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Storage validation requires Edit Mode");
        var oldLeaderboard = NeonRaceLeaderboard.Capture();
        var oldInstance = NeonSaveSystem.Instance;
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var diagnostic = typeof(NeonSaveSystem).GetField("diagnosticRun", flags);
        bool oldDiagnostic = (bool)diagnostic.GetValue(null);
        GameObject owner = null;
        try
        {
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
            SessionState.SetBool(MapIsolation, true); SessionState.SetString(SavePath, path);
            Require((bool)typeof(NeonSaveSystem).GetProperty("IsIsolatedUiTest", flags).GetValue(null), "Launch validation with -neon-ui-isolated");
            diagnostic.SetValue(null, false);
            NeonEditorTestPlayerPrefs.ClearMemory();
            owner = new GameObject("Garage menu storage fixture");
            var save = owner.AddComponent<NeonSaveSystem>();
            var write = typeof(NeonSaveSystem).GetMethod("WriteVerified", flags);
            write.Invoke(null, new object[] { path, path + ".bak", Payload(false) });
            string original = File.ReadAllText(path);
            Require(save.TryGetMenuSummary(out var empty) && empty.Percent == 0 && empty.TotalPlaces == 5 && empty.TotalCourses == 8, "Empty save progress must be zero");
            Require(File.ReadAllText(path) == original, "Menu preview changed the save");
            write.Invoke(null, new object[] { path, path + ".bak", Payload(true) });
            Require(save.TryGetMenuSummary(out var full) && full.Percent == 100 && full.CompletedCourses == 8 && full.DiscoveredPlaces == 5, "Completion must deduplicate legacy and leaderboard records");
            var partial = JsonUtility.FromJson<Fixture>(Payload(false));
            partial.integers.Find(e => e.key == NeonSaveSystem.TrialBestKey).exists = true;
            partial.integers.Find(e => e.key == NeonSaveSystem.TrialBestKey).value = 12345;
            write.Invoke(null, new object[] { path, path + ".bak", JsonUtility.ToJson(partial) });
            Require(save.TryGetMenuSummary(out var one) && one.CompletedCourses == 1 && one.Percent == 7, "One earned objective must produce real fractional completion");
            File.WriteAllText(path, "corrupt");
            Require(save.TryGetMenuSummary(out var backup) && backup.FromBackup && backup.Percent == 100, "Corrupt primary must use verified backup");
            NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Settings.v1.Volume", 76);
            NeonEditorTestPlayerPrefs.SetInt(NeonSaveSystem.TrialBestKey, 12345);
            Require(save.TryStartLegacyQaGame(out string error), "New game reset failed: " + error);
            Require(save.TryGetMenuSummary(out var reset) && reset.Percent == 0 && !reset.FromBackup, "New game did not save zero progress");
            Require(!NeonEditorTestPlayerPrefs.HasKey(NeonSaveSystem.TrialBestKey) && NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.Settings.v1.Volume") == 76, "New game must reset records and preserve settings");
            File.WriteAllText(Evidence + "/Validierung.txt", "PASS: verified saved progress 0/7/100 percent; legacy deduplication; read-only preview; corrupt-primary backup; new-game reset; settings preserved.\n");
            Debug.Log("NEON GARAGE MENU VALIDATION PASS");
        }
        finally
        {
            if (owner != null) UnityEngine.Object.DestroyImmediate(owner);
            typeof(NeonSaveSystem).GetProperty("Instance").GetSetMethod(true).Invoke(null, new object[] { oldInstance });
            diagnostic.SetValue(null, oldDiagnostic);
            NeonRaceLeaderboard.Restore(oldLeaderboard);
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, oldIsolation);
            SessionState.SetBool(MapIsolation, oldMap); SessionState.SetString(SavePath, oldPath);
            NeonEditorTestPlayerPrefs.ClearMemory();
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }
    }
}
#endif
