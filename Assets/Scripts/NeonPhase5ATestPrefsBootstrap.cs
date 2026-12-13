#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// Editor-only test setup is re-created after a domain reload, before scene Awake.
internal static class NeonPhase5ATestPrefsBootstrap
{
    internal const string Marker = "NeonDistrict.Tests.Phase5APrefsBootstrap";
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Seed()
    {
        bool villa = SessionState.GetBool("NeonVillaValidation.Running", false);
        bool menu = SessionState.GetBool("NeonVehicleMenuValidation.Running", false);
        bool drive = SessionState.GetBool("NeonVillaDriveValidation.Running", false);
        bool tuning = SessionState.GetBool("NeonTuningShopValidation.Running", false);
        int count = (villa ? 1 : 0) + (menu ? 1 : 0) + (drive ? 1 : 0) + (tuning ? 1 : 0);
        if (count != 1 || !SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) return;
        string marker = villa ? "villa" : menu ? "menu" : drive ? "drive" : "tuning";
        // A scene reload must keep the in-memory tuning saved during the test.
        if (NeonEditorTestPlayerPrefs.GetString(Marker, "") == marker) return;
        NeonEditorTestPlayerPrefs.ClearMemory();
        NeonEditorTestPlayerPrefs.SetString("NeonDistrict.Garage.OwnedVehicles.v1", "{\"vehicleIds\":[\"bmw\",\"c63_coupe\"]}");
        NeonEditorTestPlayerPrefs.SetString("NeonDistrict.Garage.ActiveVehicle.v1", "bmw");
        NeonEditorTestPlayerPrefs.SetString(Marker, marker);
    }
}
#endif
