#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonSaveButtonValidation
{
    internal const string Flag = "NeonSaveButtonValidation.Running";
    internal const string SavePathKey = "NeonDistrict.MapUi.SavePath";
    static NeonSaveButtonValidation()
    {
        EditorApplication.playModeStateChanged += change =>
        {
            if (!SessionState.GetBool(Flag, false)) return;
            if (change == PlayModeStateChange.EnteredPlayMode)
                new GameObject("Isolated save button test").AddComponent<NeonSaveButtonValidationRunner>();
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                string path = SessionState.GetString(SavePathKey, "");
                SessionState.EraseString(SavePathKey);
                SessionState.EraseBool("NeonDistrict.MapUi.Isolated");
                if (!string.IsNullOrEmpty(path))
                {
                    File.Delete(path);
                    File.Delete(path + ".bak");
                    string directory = Path.GetDirectoryName(path);
                    var onlineDirectory = Path.Combine(directory, "online-spielstaende");
                    if (Directory.Exists(onlineDirectory))
                    {
                        foreach (string file in Directory.GetFiles(onlineDirectory)) File.Delete(file);
                        Directory.Delete(onlineDirectory);
                    }
                    Directory.Delete(directory);
                }
                NeonPhase5AIsolatedPrefs.ReturnToEditMode(Flag);
            }
        };
    }
    public static void Run()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-ui-isolated") < 0)
            throw new InvalidOperationException("Pass -neon-ui-isolated.");
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
            !SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new InvalidOperationException("Isolated batch play mode is required.");
        string folder = Path.Combine(Path.GetFullPath("Logs"), "save-button-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        SessionState.SetString(SavePathKey, Path.Combine(folder, "singleplayer.json"));
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
}

public sealed class NeonSaveButtonValidationRunner : MonoBehaviour
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        bool passed = false;
        try
        {
            Run();
            passed = true;
            Debug.Log("SAVE BUTTON PASS: one click at speed and inside the villa, nine gears, account save and isolation");
        }
        catch (Exception error) { Debug.LogException(error); }
        NeonPhase5AIsolatedPrefs.Complete(NeonSaveButtonValidation.Flag, passed);
    }

    private static void Run()
    {
        Check(NeonSaveSystem.IsIsolatedUiTest && !NeonSaveSystem.IsDiagnosticRun, "isolated storage guard");
        var save = NeonSaveSystem.Instance;
        var car = FindFirstObjectByType<PrototypeCarController>();
        var body = car.GetComponent<Rigidbody>();
        var menu = FindFirstObjectByType<NeonPauseMenu>();
        var selection = car.GetComponent<VillaVehicleSelection>();
        var transition = car.GetComponent<VillaGarageTransition>();
        var walker = car.GetComponent<GarageFirstPerson>();
        var pause = typeof(NeonPauseMenu).GetMethod("Pause", Hidden);
        var resume = typeof(NeonPauseMenu).GetMethod("Resume", Hidden);
        var activate = typeof(NeonPauseMenu).GetMethod("Activate", Hidden);
        string path = SessionState.GetString(NeonSaveButtonValidation.SavePathKey, "");
        string gears = "NeonDistrict.VehicleTuning.GearCount." + selection.ActiveVehicleId;
        NeonEditorTestPlayerPrefs.SetInt(gears, VehicleTuning.MaxGearCount);
        save.BeginSession();
        body.linearVelocity = Vector3.forward * 12f;
        pause.Invoke(menu, null);
        Check(NeonPauseMenu.IsPaused, "pause unavailable");
        activate.Invoke(menu, new object[] { 1 });
        Check(save.LastSaveSucceeded && save.HasValidSave, "singleplayer save at speed: " + save.LastMessage);
        resume.Invoke(menu, null);
        body.linearVelocity = Vector3.zero;
        Check(transition.EnterMeditationForMultiplayer(), "test villa entry");
        pause.Invoke(menu, null);
        activate.Invoke(menu, new object[] { 1 });
        Check(save.LastSaveSucceeded && File.Exists(path + ".bak"), "singleplayer villa save: " + save.LastMessage);
        string offline = File.ReadAllText(path);
        resume.Invoke(menu, null);
        save.EndSession();

        // Provide an authenticated identity fixture without contacting Firebase.
        var presence = menu.gameObject.AddComponent<NeonVillaPresence>();
        presence.enabled = false;
        typeof(NeonVillaPresence).GetField("session", Hidden).SetValue(presence,
            new NeonFirebaseAuth.Session { localId = "isolated-account-a" });
        typeof(NeonVillaPresence).GetProperty("Active", BindingFlags.Static | BindingFlags.NonPublic)
            .GetSetMethod(true).Invoke(null, new object[] { presence });
        presence.ToggleGhost();
        save.BeginSession();
        pause.Invoke(menu, null);
        activate.Invoke(menu, new object[] { 1 });
        Check(save.LastSaveSucceeded, "online save from pause menu: " + save.LastMessage);
        Check(File.ReadAllText(path) == offline && !save.TryReadOnlineCheckpoint("isolated-account-b", out _),
            "an online save touched another account or the singleplayer file");
        Check(save.TryReadOnlineCheckpoint("isolated-account-a", out var checkpoint) &&
            checkpoint.vehicle == selection.ActiveVehicleId && checkpoint.ghost && !checkpoint.onRoad &&
            checkpoint.interior.homeId == NeonMeditationVilla.PropertyId && checkpoint.interior.onFoot && walker.IsOnFoot,
            "online checkpoint was not restored from disk");
        save.EndSession();
    }

    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
    }
}
#endif
