#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Exercise the current villa and tuning APIs without intentionally writing
// player preferences. If opening the scene would cause the existing garage
// bootstrap to change ownership or selection, abort before entering play mode.
[InitializeOnLoad]
public static class NeonPhase41VillaTuningValidation
{
    private const string Flag = "NeonPhase41VillaTuning.Running";
    private const string OwnedKey = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string ActiveKey = "NeonDistrict.Garage.ActiveVehicle.v1";
    [Serializable] private sealed class OwnedData { public List<string> vehicleIds; }
    static NeonPhase41VillaTuningValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        var owned = JsonUtility.FromJson<OwnedData>(PlayerPrefs.GetString(OwnedKey, "{}"));
        string active = PlayerPrefs.GetString(ActiveKey, "bmw");
        // GarageVehicleCollection.LoadOwnership writes missing defaults and
        // VillaVehicleSelection.ApplyModel writes non-BMW active selections.
        if (owned == null || owned.vehicleIds == null || !owned.vehicleIds.Contains("bmw") || active != "bmw")
        { Debug.LogError("PHASE41 TUNING SKIP: current garage save would be written during scene bootstrap; no play mode entered"); EditorApplication.Exit(2); return; }
        foreach (string id in new[] { "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" })
            if (!owned.vehicleIds.Contains(id) && Resources.Load<GameObject>("GarageVehicles/" + id) != null)
            { Debug.LogError("PHASE41 TUNING SKIP: bootstrap would add an owned vehicle; no play mode entered"); EditorApplication.Exit(2); return; }
        SessionState.SetString(Flag + ".Owned", PlayerPrefs.GetString(OwnedKey, ""));
        SessionState.SetString(Flag + ".Active", PlayerPrefs.GetString(ActiveKey, ""));
        SessionState.SetBool(Flag + ".HadActive", PlayerPrefs.HasKey(ActiveKey));
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag, false))
            new GameObject("TEMP phase 4.1 villa tuning test").AddComponent<NeonPhase41VillaTuningRunner>();
    }
    public static bool PreferencesUnchanged() => PlayerPrefs.GetString(OwnedKey, "") == SessionState.GetString(Flag + ".Owned", "") &&
        PlayerPrefs.GetString(ActiveKey, "") == SessionState.GetString(Flag + ".Active", "") &&
        PlayerPrefs.HasKey(ActiveKey) == SessionState.GetBool(Flag + ".HadActive", false);
    public static void Finish(bool pass, string detail)
    {
        pass &= PreferencesUnchanged();
        Debug.Log("PHASE41 VILLA TUNING " + (pass ? "PASS: " : "FAIL: ") + detail +
            "; preferences unchanged=" + PreferencesUnchanged() + "; setup teleports and direct API, no keyboard or visual verification");
        SessionState.SetBool(Flag, false);
        EditorApplication.Exit(pass ? 0 : 1);
    }
}

public sealed class NeonPhase41VillaTuningRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var transition = car == null ? null : car.GetComponent<VillaGarageTransition>();
        var walker = car == null ? null : car.GetComponent<GarageFirstPerson>();
        var tuning = car == null ? null : car.GetComponent<VehicleTuning>();
        var workshop = car == null ? null : car.GetComponent<GarageWorkshopInteractions>();
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        var selection = car == null ? null : car.GetComponent<VillaVehicleSelection>();
        if (car == null || transition == null || walker == null || tuning == null || workshop == null || collection == null || selection == null || selection.ActiveVehicleId != "bmw")
        { NeonPhase41VillaTuningValidation.Finish(false, "vehicle or villa components missing"); yield break; }
        if (tuning.TryOpenShop() || !transition.EnterVilla())
        { NeonPhase41VillaTuningValidation.Finish(false, "outside restriction or villa entry failed"); yield break; }
        yield return null;
        var body = car.GetComponent<Rigidbody>();
        var character = walker.PlayerTransform == null ? null : walker.PlayerTransform.GetComponent<CharacterController>();
        if (!transition.InVilla || transition.InteriorFloor == null || !walker.IsOnFoot || body == null || character == null || tuning.TryOpenShop())
        { NeonPhase41VillaTuningValidation.Finish(false, "interior state invalid or shop opened from distant house spawn"); yield break; }
        character.enabled = false;
        character.transform.position = body.position + new Vector3(2.2f, -.74f, 0f);
        character.enabled = true;
        Physics.SyncTransforms();
        yield return null;
        if (!tuning.TryOpenShop() || !tuning.ShopOpen || workshop.TryToggleLift())
        { NeonPhase41VillaTuningValidation.Finish(false, "nearby tuning failed or lift allowed while shop open"); yield break; }
        // Exit the garage zone to exercise the automatic close without keyboard.
        body.position = new Vector3(100f, VillaInteriorEnvironment.Level + .8f, 100f);
        body.transform.position = body.position;
        Physics.SyncTransforms();
        yield return null;
        if (tuning.ShopOpen)
        { NeonPhase41VillaTuningValidation.Finish(false, "shop remained open after vehicle left interior"); yield break; }
        NeonPhase41VillaTuningValidation.Finish(true, "villa entry, distant/near tuning access, lift exclusion and automatic close");
    }
}
#endif
