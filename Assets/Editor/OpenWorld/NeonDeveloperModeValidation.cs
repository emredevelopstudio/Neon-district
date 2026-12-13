#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonDeveloperModeValidation
{
    private const string Running = "NeonDistrict.DeveloperValidation.Running";
    private const string MapIsolation = "NeonDistrict.MapUi.Isolated";
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static IEnumerator checks;

    static NeonDeveloperModeValidation() => EditorApplication.playModeStateChanged += PlayModeChanged;

    public static void Run()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
            !Environment.GetCommandLineArgs().Contains("-neon-ui-isolated") ||
            !Environment.GetCommandLineArgs().Contains("-neon-menu-load-validation"))
            throw new InvalidOperationException("Use isolated batch mode with -neon-ui-isolated -neon-menu-load-validation.");

        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(MapIsolation, true);
        SessionState.SetBool(Running, true);
        NeonCareerTestFiles.SavePath = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"), "career.json");
        Debug.Log("NEON DEVELOPER QA: loading world. Test save: " + NeonCareerTestFiles.SavePath);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void PlayModeChanged(PlayModeStateChange change)
    {
        if (!SessionState.GetBool(Running, false) || change != PlayModeStateChange.EnteredPlayMode) return;
        checks = CheckFlow();
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        try
        {
            if (checks.MoveNext()) return;
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.update -= Tick;
            EditorApplication.Exit(1);
            return;
        }
        EditorApplication.update -= Tick;
        Debug.Log("NEON DEVELOPER MODE VALIDATION PASS");
        EditorApplication.Exit(0);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static NeonPauseMenu Menu() => UnityEngine.Object.FindAnyObjectByType<NeonPauseMenu>();
    private static NeonVillaTablet Tablet() => UnityEngine.Object.FindAnyObjectByType<NeonVillaTablet>();
    private static void Activate(int item) => typeof(NeonPauseMenu).GetMethod("Activate", PrivateInstance).Invoke(Menu(), new object[] { item });

    private static IEnumerator CheckFlow()
    {
        Check(NeonSaveSystem.IsIsolatedUiTest, "Test preference and save isolation required.");
        string careerPath = NeonCareerTestFiles.SavePath;
        string developerPath = careerPath + ".developer";
        var careerReady = new WaitUntil(() => Menu() != null && Menu().MainMenuOpen);
        var developerReady = new WaitUntil(() => NeonDeveloperMode.Active && File.Exists(developerPath) &&
            Tablet() != null && Tablet().NearTablet() && NeonSaveSystem.SessionRunning && !NeonWorldLoading.IsLoading);
        float deadline = Time.realtimeSinceStartup + 240f;
        while (careerReady.keepWaiting && Time.realtimeSinceStartup < deadline) yield return null;
        Check(!careerReady.keepWaiting, "Career menu unavailable.");
        Debug.Log("NEON DEVELOPER QA: career menu ready.");

        Check(NeonSaveSystem.Instance.TryStartLegacyQaGame(out string message), "Career fixture failed. " + message);
        var originalCareer = File.ReadAllBytes(careerPath);
        NeonEditorTestPlayerPrefs.SetInt(NeonSaveSystem.TrialBestKey, 25000);
        var items = (string[])typeof(NeonPauseMenu).GetProperty("MainItems", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        int developerItem = Array.IndexOf(items, "Entwicklermodus");
        Check(developerItem >= 0, "Developer mode is missing in the main menu.");
        Activate(developerItem);

        deadline = Time.realtimeSinceStartup + 240f;
        while (developerReady.keepWaiting && Time.realtimeSinceStartup < deadline) yield return null;
        Check(!developerReady.keepWaiting, "Developer session did not start at the tablet.");
        var collection = UnityEngine.Object.FindAnyObjectByType<GarageVehicleCollection>();
        var selection = UnityEngine.Object.FindAnyObjectByType<VillaVehicleSelection>();
        Check(collection.OwnedVehicleIds.SequenceEqual(GarageVehicleCollection.StandardFleetIds), "Incomplete developer fleet.");
        Check(selection.ParkedCount == collection.OwnedVehicleIds.Count - 1, "Developer fleet is missing physical displays.");
        Check(NeonEditorTestPlayerPrefs.GetInt(NeonSaveSystem.TrialBestKey, 0) == 0, "Career record leaked into developer preferences.");
        var wallet = JsonUtility.FromJson<NeonGarageInventory>(collection.CaptureOwnershipJson());
        wallet.credits = 0;
        Check(wallet.MissingCredits(int.MaxValue) == 0 && wallet.TrySpend(int.MaxValue) && wallet.TrySpend(int.MaxValue) &&
            !wallet.TrySpend(-1) && wallet.PayFine(100) == 100 && wallet.credits == 0 &&
            NeonGarageInventory.FormatCredits(wallet.credits) == "∞ Cr", "The developer wallet is not unlimited.");
        Debug.Log($"NEON DEVELOPER QA: {collection.OwnedVehicleIds.Count} vehicles ready by the tablet.");

        string next = collection.OwnedVehicleIds.Last();
        Check(Tablet().TryOpen() && Tablet().Presentation.Entries.Count == collection.OwnedVehicleIds.Count,
            "Developer tablet does not offer the full fleet.");
        Check(Tablet().SelectVehicle(next) && Tablet().ConfirmSelection() && selection.ActiveVehicleId == next,
            "Could not activate a developer vehicle through the tablet.");
        float departureDeadline = Time.realtimeSinceStartup + 30f;
        var garage = selection.GetComponent<VillaGarageTransition>();
        while (garage.IsDirectDrivePending && Time.realtimeSinceStartup < departureDeadline) yield return null;
        Check(!garage.InVilla, "Developer tablet departure did not reach the road.");
        NeonEditorTestPlayerPrefs.SetInt(NeonSaveSystem.TrialBestKey, 42000);

        typeof(NeonPauseMenu).GetMethod("Pause", PrivateInstance).Invoke(Menu(), null);
        Check(NeonPauseMenu.IsPaused, "Developer pause menu unavailable.");
        Activate(5);
        deadline = Time.realtimeSinceStartup + 240f;
        while (careerReady.keepWaiting && Time.realtimeSinceStartup < deadline) yield return null;
        Check(!careerReady.keepWaiting && !NeonDeveloperMode.Active, "Return to the career menu failed.");
        Check(wallet.MissingCredits(100) == 100 && !wallet.TrySpend(100) &&
            NeonGarageInventory.FormatCredits(wallet.credits) == "0 Cr", "Unlimited credits leaked into the career.");
        Check(File.ReadAllBytes(careerPath).SequenceEqual(originalCareer), "Developer session rewrote the career save.");
        Check(NeonEditorTestPlayerPrefs.GetInt(NeonSaveSystem.TrialBestKey) == 25000, "Developer session rewrote a career preference.");

        var developerSave = File.ReadAllBytes(developerPath);
        Check(NeonSaveSystem.Instance.TryStartLegacyQaGame(out message), "Career reset failed. " + message);
        Check(File.ReadAllBytes(developerPath).SequenceEqual(developerSave), "Career reset rewrote the developer save.");
        Activate(developerItem);
        deadline = Time.realtimeSinceStartup + 240f;
        while (developerReady.keepWaiting && Time.realtimeSinceStartup < deadline) yield return null;
        Check(!developerReady.keepWaiting && Tablet().ActiveVehicleId == next, "Developer vehicle choice did not survive the career reset.");
        Check(NeonEditorTestPlayerPrefs.GetInt(NeonSaveSystem.TrialBestKey) == 42000, "Developer record did not survive the career reset.");
    }
}
#endif
