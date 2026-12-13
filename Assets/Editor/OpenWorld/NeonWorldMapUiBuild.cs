#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Builds only the existing main player. Holds Unity's project lock while the
// matching player supplies screenshots and metrics; no temporary build folder.
[InitializeOnLoad]
public static class NeonWorldMapUiBuild
{
    static NeonWorldMapUiBuild() { EditorApplication.update += CheckRequest; }
    static void CheckRequest()
    {
        const string request = "Projektmaterial/Weltkarte-20261107/BuildAndVerify.request";
        const string existing = "Projektmaterial/Weltkarte-20261107/VerifyExisting.request";
        if ((!File.Exists(request) && !File.Exists(existing)) || EditorApplication.isCompiling || EditorApplication.isUpdating || BuildPipeline.isBuildingPlayer ||
            SessionState.GetBool("NeonWorkshopDesignBuild.Session", false)) return;
        // The shared main player must be idle before it can be replaced.
        if (Process.GetProcessesByName("NeonDistrictOpenWorld").Length > 0) return;
        if (File.Exists(request)) { File.Delete(request); Run(); }
        else { File.Delete(existing); VerifyExisting(); }
    }
    static void Finish(int result)
    {
        UnityEngine.Debug.Log("WORLD MAP BUILD/PLAYER EXIT " + result);
        if (Application.isBatchMode) EditorApplication.Exit(result);
    }
    [MenuItem("Neon District/World Map/Build and verify main player")]
    public static void Run()
    {
        try
        {
            const string repair = "Projektmaterial/Weltkarte-20261107/RepairSkyline.request";
            if (File.Exists(repair))
            {
                // The fatal build identified this asset's virtual primary artifact.
                // Reimport the original source; never delete or replace the model.
                AssetDatabase.ImportAsset("Assets/Resources/GarageVehicles/nissan_skyline_rb26.glb",
                    ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                File.Delete(repair);
                UnityEngine.Debug.Log("MAP BUILD CACHE REPAIR: Skyline source reimported");
            }
            PrepareAssets();
            if (!NeonRoadFastTravelValidation.Check()) throw new InvalidOperationException("Road selector regression");
            const string output = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/OpenWorld/NeonDistrictOpenWorld.unity" },
                locationPathName = output, target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.CompressWithLz4 });
            string proof = Path.GetFullPath("Projektmaterial/Weltkarte-20261107"); Directory.CreateDirectory(proof);
            File.WriteAllText(Path.Combine(proof, "Build.txt"), "Result=" + result.summary.result + "\nErrors=" + result.summary.totalErrors +
                "\nWarnings=" + result.summary.totalWarnings + "\nSeconds=" + result.summary.totalTime.TotalSeconds + "\nOutput=" + Path.GetFullPath(output));
            if (result.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Map build failed");
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-map-ui-build-only") >= 0) { Finish(0); return; }
            LaunchPlayer(proof);
        }
        catch (Exception e) { UnityEngine.Debug.LogException(e); Finish(1); }
    }
    [MenuItem("Neon District/World Map/Verify existing main player")]
    public static void VerifyExisting()
    {
        try
        {
            const string output = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
            var report = BuildReport.GetLatestReport();
            if (report == null || report.summary.result != BuildResult.Succeeded ||
                !string.Equals(Path.GetFullPath(report.summary.outputPath), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("A successful current main-player build report is required.");
            string proof = Path.GetFullPath("Projektmaterial/Weltkarte-20261107"); Directory.CreateDirectory(proof);
            File.WriteAllText(Path.Combine(proof, "Build.txt"), "Result=" + report.summary.result +
                "\nSource=Verified latest main-player build, shared editor\nGUID=" + report.summary.guid +
                "\nOutput=" + Path.GetFullPath(output));
            LaunchPlayer(proof);
        }
        catch (Exception e) { UnityEngine.Debug.LogException(e); Finish(1); }
    }
    private static void LaunchPlayer(string proof)
    {
            const string output = "Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe";
            var player = Process.Start(new ProcessStartInfo {
                FileName = Path.GetFullPath(output), WorkingDirectory = Directory.GetCurrentDirectory(), UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Normal,
                Arguments = "-neon-skip-menu -neon-mute-audio -neon-worldmap-ui-qa -neon-worldmap-output \"" + proof +
                    "\" -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -popupwindow -logFile \"" + Path.Combine(proof, "Player.log") + "\"" });
            EditorApplication.update += Watch;
            void Watch()
            {
                if (!player.HasExited) return;
                EditorApplication.update -= Watch;
                Finish(player.ExitCode);
            }
    }
    public static void PrepareAssets()
    {
        const string folder = "Assets/Resources/NeonMap";
        Directory.CreateDirectory(folder);
        var config = AssetDatabase.LoadAssetAtPath<NeonMapMarkerConfig>(folder + "/MarkerConfig.asset");
        if (config == null) { config = ScriptableObject.CreateInstance<NeonMapMarkerConfig>(); AssetDatabase.CreateAsset(config, folder + "/MarkerConfig.asset"); }
        if (AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/MapMarker.prefab") == null)
        {
            var owner = new GameObject("Neon District Map Marker");
            owner.AddComponent<NeonMapMarkerView>().configuration = config;
            PrefabUtility.SaveAsPrefabAsset(owner, folder + "/MapMarker.prefab");
            UnityEngine.Object.DestroyImmediate(owner);
        }
        AssetDatabase.SaveAssets();
        UnityEngine.Debug.Log("MAP MARKER ASSETS READY: one IMGUI prefab and shared catalogue");
    }
}
#endif
