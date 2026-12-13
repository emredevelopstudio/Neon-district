#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonRidgeVehicleValidation
{
    private const string Flag = "NeonRidgeVehicleValidation.Active";
    static NeonRidgeVehicleValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory();
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Ridge vehicle test").AddComponent<NeonRidgeVehicleValidationRunner>();
        if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup()
    {
        SessionState.SetBool(Flag, false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false); NeonEditorTestPlayerPrefs.ClearMemory();
    }
}
public sealed class NeonRidgeVehicleValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        try
        {
            var selection = FindFirstObjectByType<VillaVehicleSelection>();
            var collection = FindFirstObjectByType<GarageVehicleCollection>();
            var save = FindFirstObjectByType<NeonSaveSystem>();
            if (selection == null || collection == null || save == null) throw new Exception("missing scene components");
            string original = selection.ActiveVehicleId;
            const string key = "NeonDistrict.Garage.ActiveVehicle.v1";
            string saved = NeonEditorTestPlayerPrefs.GetString(key, "bmw");
            if (!selection.BeginRaceSelection() || selection.BeginRaceSelection()) throw new Exception("session guard");
            var canCapture = typeof(NeonSaveSystem).GetMethod("CanCapture", BindingFlags.NonPublic | BindingFlags.Instance);
            object[] args = { null };
            if ((bool)canCapture.Invoke(save, args) || !((string)args[0]).Contains("Rennsession")) throw new Exception("save guard");
            int tested = 0;
            foreach (string id in collection.OwnedVehicleIds)
            {
                if (!selection.TrySelectRaceVehicle(id, collection) || selection.ActiveVehicleId != id) throw new Exception("vehicle " + id);
                if (NeonEditorTestPlayerPrefs.GetString(key, "bmw") != saved) throw new Exception("persistent selection changed");
                tested++;
            }
            if (tested < 4 || selection.TrySelectRaceVehicle("not_owned", collection)) throw new Exception("ownership check");
            if (!selection.EndRaceSelection() || selection.ActiveVehicleId != original || selection.RaceSelectionActive) throw new Exception("restore");
            if (NeonEditorTestPlayerPrefs.GetString(key, "bmw") != saved) throw new Exception("persisted original changed");
            Debug.Log("NEON RIDGE VEHICLE PASS count=" + tested + " save-guard and restore");
        }
        catch (Exception e)
        {
            Debug.LogError("NEON RIDGE VEHICLE FAIL " + e);
            NeonRidgeVehicleValidation.Cleanup(); EditorApplication.Exit(1); yield break;
        }
        NeonRidgeVehicleValidation.Cleanup(); EditorApplication.Exit(0);
    }
}
#endif
