#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Non-persistent API check for the current workshop. The scene is entered only
// if its existing garage bootstrap will not rewrite ownership/selection.
[InitializeOnLoad]
public static class NeonPhase43SafeTuningValidation
{
    private const string Flag = "NeonPhase43SafeTuning.Running";
    private const string Owned = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string Active = "NeonDistrict.Garage.ActiveVehicle.v1";
    private const string Prefix = "NeonDistrict.Workshop.Profile.v1.bmw.";
    [Serializable] private sealed class OwnedData { public List<string> vehicleIds; }
    static NeonPhase43SafeTuningValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        OwnedData data;
        try { data = JsonUtility.FromJson<OwnedData>(PlayerPrefs.GetString(Owned, "{}")); }
        catch (Exception) { data = null; }
        if (data == null || data.vehicleIds == null || !data.vehicleIds.Contains("bmw") ||
            PlayerPrefs.GetString(Active, "bmw") != "bmw")
        { Debug.LogError("PHASE43 SAFE TUNING SKIP: scene bootstrap could change garage preferences"); EditorApplication.Exit(2); return; }
        foreach (string id in new[] { "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" })
            if (!data.vehicleIds.Contains(id) && Resources.Load<GameObject>("GarageVehicles/" + id) != null)
            { Debug.LogError("PHASE43 SAFE TUNING SKIP: scene bootstrap would change vehicle ownership"); EditorApplication.Exit(2); return; }
        SaveText(Owned, "owned"); SaveText(Active, "active");
        for (int i = 0; i < 25; i++)
        {
            string key = Prefix + i, name = Flag + ".profile." + i;
            SessionState.SetBool(name + ".exists", PlayerPrefs.HasKey(key));
            SessionState.SetInt(name + ".value", PlayerPrefs.GetInt(key, 0));
        }
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    private static void SaveText(string key, string name)
    {
        SessionState.SetBool(Flag + "." + name + ".exists", PlayerPrefs.HasKey(key));
        SessionState.SetString(Flag + "." + name + ".value", PlayerPrefs.GetString(key, ""));
    }
    private static bool SameText(string key, string name) =>
        PlayerPrefs.HasKey(key) == SessionState.GetBool(Flag + "." + name + ".exists", false) &&
        PlayerPrefs.GetString(key, "") == SessionState.GetString(Flag + "." + name + ".value", "");
    private static bool PreferencesUnchanged()
    {
        if (!SameText(Owned, "owned") || !SameText(Active, "active")) return false;
        for (int i = 0; i < 25; i++)
        {
            string key = Prefix + i, name = Flag + ".profile." + i;
            if (PlayerPrefs.HasKey(key) != SessionState.GetBool(name + ".exists", false) ||
                PlayerPrefs.GetInt(key, 0) != SessionState.GetInt(name + ".value", 0)) return false;
        }
        return true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag, false))
            new GameObject("TEMP safe tuning check").AddComponent<NeonPhase43SafeTuningRunner>();
    }
    public static void Finish(bool pass, string detail)
    {
        bool unchanged = PreferencesUnchanged();
        Debug.Log("PHASE43 SAFE TUNING " + (pass && unchanged ? "PASS: " : "FAIL: ") + detail +
            "; garage and BMW profile preferences unchanged=" + unchanged +
            "; setup teleport and API calls, cancel only; no commit, keyboard or manual driving");
        SessionState.SetBool(Flag, false);
        EditorApplication.Exit(pass && unchanged ? 0 : 1);
    }
}

public sealed class NeonPhase43SafeTuningRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null; yield return null; yield return null; yield return new WaitForFixedUpdate();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var selection = car == null ? null : car.GetComponent<VillaVehicleSelection>();
        var tuning = car == null ? null : car.GetComponent<VehicleTuning>();
        var profile = car == null ? null : car.GetComponent<NeonTuningProfile>();
        var body = car == null ? null : car.GetComponent<Rigidbody>();
        var workshop = FindFirstObjectByType<NeonTuningWorkshop>();
        var camera = Camera.main;
        if (car == null || selection == null || selection.ActiveVehicleId != "bmw" || tuning == null ||
            profile == null || profile.VehicleId != "bmw" || body == null || workshop == null || camera == null)
        { NeonPhase43SafeTuningValidation.Finish(false, "required current workshop components unavailable"); yield break; }
        if (tuning.TryOpenShop())
        { NeonPhase43SafeTuningValidation.Finish(false, "shop opened outside workshop bay"); yield break; }
        int initialLevel = profile.GetLevel(16);
        if (!profile.Available(16))
        { NeonPhase43SafeTuningValidation.Finish(false, "engine preview unavailable"); yield break; }
        bool originalKinematic = body.isKinematic;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = NeonTuningWorkshop.BayCenter + new Vector3(0f, .75f, 0f);
        body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        if (!tuning.TryOpenShop() || !tuning.ShopOpen || !body.isKinematic)
        { NeonPhase43SafeTuningValidation.Finish(false, "shop did not open in marked bay"); yield break; }
        int previewLevel = initialLevel == profile.MaxLevel(16) ? 0 : initialLevel + 1;
        profile.SetPreviewLevel(16, previewLevel);
        if (profile.GetLevel(16) != previewLevel)
        { NeonPhase43SafeTuningValidation.Finish(false, "engine preview did not change in memory"); yield break; }
        var close = typeof(VehicleTuning).GetMethod("CloseShop", BindingFlags.Instance | BindingFlags.NonPublic);
        if (close == null)
        { NeonPhase43SafeTuningValidation.Finish(false, "cancel API unavailable"); yield break; }
        close.Invoke(tuning, new object[] { false });
        if (tuning.ShopOpen || profile.GetLevel(16) != initialLevel || body.isKinematic != originalKinematic)
        { NeonPhase43SafeTuningValidation.Finish(false, "cancel did not restore original level and vehicle state"); yield break; }
        NeonPhase43SafeTuningValidation.Finish(true, "bay restriction, in-memory engine preview and cancel restore");
    }
}
#endif
