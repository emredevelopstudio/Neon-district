using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
internal static class NeonPrologueQa
{
    private const string Menu = "Neon District/Erste Ausfahrt/Neuen Prolog testen";
    private const string MeetingMenu = "Neon District/Erste Ausfahrt/QA-SVJ zum Treffpunkt stellen";
    private const string HandoffMenu = "Neon District/Erste Ausfahrt/QA-SVJ vor das Zieltor stellen";
    private const string PickupKey = "NeonDistrict.Prologue.QaPickup";
    [MenuItem("Neon District/Erste Ausfahrt/QA – Abholung zum Gebrauchtwagenmarkt", true)]
    private static bool CanPreviewPickup() => CanStart();
    [MenuItem("Neon District/Erste Ausfahrt/QA – Abholung zum Gebrauchtwagenmarkt")]
    private static void PreviewPickup() => Start(true);
    private const string Prefix = "prologue-qa-";
    private static double deadline;
    private static bool SpawnSmoke => Application.isBatchMode &&
        Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-prologue-spawn-smoke") >= 0;

    static NeonPrologueQa()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (!SessionState.GetBool(NeonPrologueData.QaKey, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                deadline = EditorApplication.timeSinceStartup + 180;
                EditorApplication.update += Launch;
            }
            else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
        };
        EditorApplication.quitting += Cleanup;
    }

    [MenuItem(Menu, true)]
    private static bool CanStart() => !EditorApplication.isPlayingOrWillChangePlaymode &&
        !SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);

    [MenuItem(HandoffMenu, true)]
    private static bool CanStageHandoff() => EditorApplication.isPlaying && NeonPrologue.CanStageQaHandoff;

    [MenuItem(HandoffMenu)]
    private static void StageHandoff() => NeonPrologue.StageQaHandoff();

    [MenuItem(MeetingMenu, true)]
    private static bool CanStageMeeting() => EditorApplication.isPlaying && NeonPrologue.CanStageQaMeeting;

    [MenuItem(MeetingMenu)]
    private static void StageMeeting() => NeonPrologue.StageQaMeeting();

    [MenuItem(Menu)]
    private static void Start() => Start(false);
    private static void Start(bool pickup)
    {
        if (!CanStart() || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        SessionState.SetBool(PickupKey, pickup);
        SessionState.SetString(NeonMapUiIsolation.SavePathKey,
            Path.GetFullPath(Path.Combine("Library", Prefix + Guid.NewGuid().ToString("N") + ".json")));
        SessionState.SetBool(NeonPrologueData.QaKey, true);
        SessionState.SetBool(NeonMapUiIsolation.SessionKey, true);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        NeonEditorTestPlayerPrefs.ClearMemory();
        try
        {
            EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }

    private static void Launch()
    {
        var menu = UnityEngine.Object.FindAnyObjectByType<NeonPauseMenu>();
        if (menu == null || !menu.MainMenuOpen || NeonSaveSystem.Instance == null)
        {
            if (EditorApplication.timeSinceStartup <= deadline) return;
            EditorApplication.update -= Launch;
            Debug.LogError("Prologue QA: main menu unavailable.");
            EditorApplication.isPlaying = false;
            return;
        }
        EditorApplication.update -= Launch;
        if (!NeonSaveSystem.IsIsolatedUiTest || NeonDeveloperMode.Active)
        {
            Debug.LogError("Prologue QA: isolated profile unavailable.");
            EditorApplication.isPlaying = false;
            return;
        }
        if (SessionState.GetBool(PickupKey, false))
        {
            if (!NeonSaveSystem.Instance.TryPreparePickupQa())
            { Debug.LogError("Could not prepare isolated pickup checkpoint."); EditorApplication.isPlaying = false; return; }
            menu.SendMessage("ActivateGarageItem", 0);
            menu.SendMessage("LoadGarageSave");
        }
        else menu.SendMessage("StartGarageNewGame");
        if (SpawnSmoke)
        {
            deadline = EditorApplication.timeSinceStartup + 220;
            EditorApplication.update += CheckSpawn;
        }
    }

    private static void CheckSpawn()
    {
        var car = UnityEngine.Object.FindAnyObjectByType<PrototypeCarController>();
        var selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        bool positioned = car != null && Vector3.Distance(car.transform.position, NeonPrologueData.Start) < 3f &&
            selection?.ActiveVehicleId == NeonPrologueData.LoanModel && !car.GetComponent<Rigidbody>().isKinematic;
        int grounded = 0;
        if (positioned && car.wheels != null)
            foreach (var wheel in car.wheels)
                if (wheel?.collider != null && wheel.collider.GetGroundHit(out _)) grounded++;
        if (positioned && grounded == 4 && NeonSaveSystem.SessionRunning && NeonPrologueData.Stage == NeonPrologueData.Phase.Approach &&
            !NeonWorldLoading.IsLoading && !NeonPauseMenu.IsPaused)
        {
            Debug.Log($"NEON PROLOGUE SPAWN PASS · SVJ at {car.transform.position:F3}, 4/4 wheels grounded");
            EditorApplication.Exit(0);
        }
        else if (EditorApplication.timeSinceStartup > deadline)
        {
            Debug.LogError($"Prologue QA spawn timed out (positioned={positioned}, grounded={grounded}, loading={NeonWorldLoading.IsLoading}).");
            EditorApplication.Exit(1);
        }
    }

    private static void Cleanup()
    {
        if (!SessionState.GetBool(NeonPrologueData.QaKey, false)) return;
        EditorApplication.update -= Launch;
        EditorApplication.update -= CheckSpawn;
        string path = SessionState.GetString(NeonMapUiIsolation.SavePathKey, "");
        SessionState.SetBool(NeonPrologueData.QaKey, false);
        SessionState.SetBool(NeonMapUiIsolation.SessionKey, false);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);
        SessionState.SetString(NeonMapUiIsolation.SavePathKey, "");
        NeonEditorTestPlayerPrefs.ClearMemory();
        if (Path.GetDirectoryName(path) != Path.GetFullPath("Library") ||
            !Path.GetFileName(path).StartsWith(Prefix, StringComparison.Ordinal) || !path.EndsWith(".json", StringComparison.Ordinal)) return;
        File.Delete(path);
        File.Delete(path + ".bak");
    }
}
