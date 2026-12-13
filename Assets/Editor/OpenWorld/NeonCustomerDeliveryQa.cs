using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
internal static class NeonCustomerDeliveryQa
{
    private const string Menu = "Neon District/Open World/Kundenüberführung testen";
    private const string StageMenu = "Neon District/Open World/QA-Kundenwagen zum Ziel stellen";
    private const string Prefix = "customer-delivery-qa-";
    private static double deadline;
    private static bool IsQa => SessionState.GetBool(NeonCustomerDeliveryData.QaSessionKey, false);

    static NeonCustomerDeliveryQa()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
        EditorApplication.quitting += Cleanup;
    }

    [MenuItem(Menu, true)]
    private static bool CanStart() => !EditorApplication.isPlayingOrWillChangePlaymode &&
        !SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false);

    [MenuItem(Menu)]
    private static void Start()
        => Start(false);

    internal static void StartMarket() => Start(true);

    private static void Start(bool market)
    {
        if (!CanStart() || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string path = Path.GetFullPath(Path.Combine("Library", Prefix + Guid.NewGuid().ToString("N") + ".json"));
        SessionState.SetString(NeonMapUiIsolation.SavePathKey, path);
        SessionState.SetBool(NeonCustomerDeliveryData.QaSessionKey, true);
        SessionState.SetBool(NeonMapUiIsolation.SessionKey, true);
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        NeonEditorTestPlayerPrefs.ClearMemory();
        try
        {
            NeonSaveSystem.WriteCustomerDeliveryQaSave(NeonFinalEpilogueQa.Martin, path, market);
            EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
            EditorApplication.isPlaying = true;
        }
        catch { Cleanup(); throw; }
    }

    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (!IsQa) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            deadline = EditorApplication.timeSinceStartup + 180;
            EditorApplication.update += Load;
        }
        else if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }

    private static void Load()
    {
        var menu = UnityEngine.Object.FindAnyObjectByType<NeonPauseMenu>();
        if (menu == null || !menu.MainMenuOpen || NeonSaveSystem.Instance == null)
        {
            if (EditorApplication.timeSinceStartup <= deadline) return;
            EditorApplication.update -= Load;
            Debug.LogError("Customer delivery QA: main menu unavailable.");
            EditorApplication.isPlaying = false;
            return;
        }
        EditorApplication.update -= Load;
        if (!NeonSaveSystem.IsIsolatedUiTest || NeonDeveloperMode.Active || !NeonSaveSystem.Instance.HasValidSave)
        {
            Debug.LogError("Customer delivery QA: isolated save unavailable.");
            EditorApplication.isPlaying = false;
            return;
        }
        menu.SendMessage("ActivateGarageItem", 0);
        menu.SendMessage("LoadGarageSave");
    }

    [MenuItem(StageMenu, true)]
    private static bool CanStage() => IsQa && EditorApplication.isPlaying && NeonSaveSystem.IsIsolatedUiTest &&
        NeonCustomerDeliveryController.Active is NeonCustomerDeliveryController delivery && !delivery.Returning &&
        !NeonWorldLoading.IsLoading && !NeonSaveSystem.PositionRestoreActive &&
        !NeonPauseMenu.IsPaused && !NeonWorldMap.TransitionActive &&
        UnityEngine.Object.FindAnyObjectByType<NeonWorldMap>()?.IsOpen != true;

    [MenuItem(StageMenu)]
    private static void Stage()
    {
        if (!CanStage()) return;
        var delivery = NeonCustomerDeliveryController.Active;
        var guidance = UnityEngine.Object.FindAnyObjectByType<NeonWorldMap>()?.ActiveGuidance?.WorldPoints;
        var rotation = NeonCustomerDeliveryData.Current.Departure.rotation;
        if (guidance != null && guidance.Count >= 2)
        {
            var heading = Vector3.ProjectOnPlane(guidance[guidance.Count - 1] - guidance[guidance.Count - 2], Vector3.up);
            if (heading.sqrMagnitude > .01f) rotation = Quaternion.LookRotation(heading);
        }
        delivery.StartCoroutine(StageAtTarget(delivery, delivery.Order.target + .8f * Vector3.up, rotation));
    }

    private static IEnumerator StageAtTarget(NeonCustomerDeliveryController delivery, Vector3 position, Quaternion rotation)
    {
        var restore = delivery.gameObject.AddComponent<NeonSavedPositionRestore>();
        yield return restore.Restore(position, rotation, 90f);
        restore.RestoreInterpolation();
        if (!restore.Succeeded) Debug.LogWarning("Customer delivery QA: staging position could not be loaded safely.");
        UnityEngine.Object.Destroy(restore);
    }

    private static void Cleanup()
    {
        if (!IsQa) return;
        EditorApplication.update -= Load;
        string path = SessionState.GetString(NeonMapUiIsolation.SavePathKey, "");
        SessionState.SetBool(NeonCustomerDeliveryData.QaSessionKey, false);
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
