#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch: -executeMethod NeonPopAndBangValidation.Run (do not pass -quit).
[InitializeOnLoad]
public static class NeonPopAndBangValidation
{
    private const string Prefix = "NeonPopAndBangValidation.";
    private const string Running = Prefix + "Running";
    private const string Active = "NeonDistrict.Garage.ActiveVehicle.v1";
    private const string Owned = "NeonDistrict.Garage.OwnedVehicles.v1";
    private const string E92 = "NeonDistrict.VehicleTuning.PopAndBang.bmw";
    private const string F82 = "NeonDistrict.VehicleTuning.PopAndBang.bmw_m4_f82";
    private const string G82 = "NeonDistrict.VehicleTuning.PopAndBang.bmw_m4_g82";

    static NeonPopAndBangValidation() { EditorApplication.playModeStateChanged += Changed; }

    public static void Run()
    {
        SaveString(Active);
        SaveString(Owned);
        SaveInt(E92);
        SaveInt(F82);
        SaveInt(G82);
        SessionState.SetBool(Running, true);
        PlayerPrefs.SetString(Active, "bmw");
        PlayerPrefs.DeleteKey(E92);
        PlayerPrefs.DeleteKey(F82);
        PlayerPrefs.DeleteKey(G82);
        PlayerPrefs.Save();
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }

    private static void SaveString(string key)
    {
        SessionState.SetBool(Prefix + key + ".exists", PlayerPrefs.HasKey(key));
        SessionState.SetString(Prefix + key + ".value", PlayerPrefs.GetString(key, ""));
    }

    private static void SaveInt(string key)
    {
        SessionState.SetBool(Prefix + key + ".exists", PlayerPrefs.HasKey(key));
        SessionState.SetInt(Prefix + key + ".value", PlayerPrefs.GetInt(key, 0));
    }

    private static void RestoreString(string key)
    {
        if (SessionState.GetBool(Prefix + key + ".exists", false))
            PlayerPrefs.SetString(key, SessionState.GetString(Prefix + key + ".value", ""));
        else PlayerPrefs.DeleteKey(key);
    }

    private static void RestoreInt(string key)
    {
        if (SessionState.GetBool(Prefix + key + ".exists", false))
            PlayerPrefs.SetInt(key, SessionState.GetInt(Prefix + key + ".value", 0));
        else PlayerPrefs.DeleteKey(key);
    }

    public static void Restore()
    {
        if (!SessionState.GetBool(Running, false)) return;
        RestoreString(Active);
        RestoreString(Owned);
        RestoreInt(E92);
        RestoreInt(F82);
        RestoreInt(G82);
        PlayerPrefs.Save();
        SessionState.SetBool(Running, false);
    }

    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("TEMP pop and bang validation").AddComponent<NeonPopAndBangValidationRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode) Restore();
    }
}

public sealed class NeonPopAndBangValidationRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        yield return null;
        var tuning = FindFirstObjectByType<VehicleTuning>();
        var selection = tuning == null ? null : tuning.GetComponent<VillaVehicleSelection>();
        var select = typeof(VillaVehicleSelection).GetMethod("ApplyModel", BindingFlags.Instance | BindingFlags.NonPublic);
        if (tuning == null || selection == null || select == null)
        { Finish(false, "tuning or vehicle selection missing"); yield break; }
        var bubbles = tuning.GetComponent<M4ExhaustBubbles>();
        var clip = Resources.Load<AudioClip>("VehicleAudio/UniversalExhaustBubbles");
        bool audioSourceFound = false;
        foreach (var source in tuning.GetComponents<AudioSource>())
            if (source.clip == clip && !source.loop && !source.playOnAwake) audioSourceFound = true;
        if (bubbles == null || !bubbles.enabled || clip == null || clip.length <= 0f || !audioSourceFound)
        { Finish(false, "M4 bubbles component, sample or configured audio source missing"); yield break; }

        var engine = tuning.GetComponent<NeonM4EngineAudio>();
        var idleClip = Resources.Load<AudioClip>("VehicleAudio/m4_idle");
        var engineClip = Resources.Load<AudioClip>("VehicleAudio/m4_engine");
        bool idleFound = false, engineFound = false;
        foreach (var source in tuning.GetComponentsInChildren<AudioSource>())
        {
            if (source.clip == idleClip && source.loop) idleFound = true;
            if (source.clip == engineClip && source.loop) engineFound = true;
        }
        if (engine == null || idleClip == null || engineClip == null || !idleFound || !engineFound)
        { Finish(false, "M4 engine component or looping clips missing"); yield break; }

        if (selection.ActiveVehicleId != "bmw" || !tuning.PopAndBangAvailable || tuning.PopAndBangEnabled)
        { Finish(false, "E92 option should be available and default off"); yield break; }
        tuning.SetPopAndBangEnabled(true);
        if (!tuning.PopAndBangEnabled || PlayerPrefs.GetInt("NeonDistrict.VehicleTuning.PopAndBang.bmw", 0) != 1)
        { Finish(false, "E92 setting was not saved"); yield break; }
        tuning.SetPopAndBangEnabled(false);

        if (!(bool)select.Invoke(selection, new object[] { "bmw_m4_f82" }))
        { Finish(false, "F82 selection failed"); yield break; }
        if (!tuning.PopAndBangAvailable || tuning.PopAndBangEnabled)
        { Finish(false, "F82 option should be available and default off"); yield break; }
        tuning.SetPopAndBangEnabled(true);
        if (!tuning.PopAndBangEnabled || PlayerPrefs.GetInt("NeonDistrict.VehicleTuning.PopAndBang.bmw_m4_f82", 0) != 1)
        { Finish(false, "F82 setting was not saved"); yield break; }

        if (!(bool)select.Invoke(selection, new object[] { "bmw_m4_g82" }))
        { Finish(false, "G82 selection failed"); yield break; }
        if (!tuning.PopAndBangAvailable || tuning.PopAndBangEnabled)
        { Finish(false, "G82 option should be independent and default off"); yield break; }
        tuning.SetPopAndBangEnabled(true);
        if (!tuning.PopAndBangEnabled || PlayerPrefs.GetInt("NeonDistrict.VehicleTuning.PopAndBang.bmw_m4_g82", 0) != 1)
        { Finish(false, "G82 setting was not saved"); yield break; }

        if (!(bool)select.Invoke(selection, new object[] { "bmw_m4_f82" }) || !tuning.PopAndBangEnabled)
        { Finish(false, "F82 setting did not survive selection changes"); yield break; }
        tuning.SetPopAndBangEnabled(false);
        if (tuning.PopAndBangEnabled || PlayerPrefs.GetInt("NeonDistrict.VehicleTuning.PopAndBang.bmw_m4_f82", 1) != 0)
        { Finish(false, "F82 off setting was not saved"); yield break; }
        if (!(bool)select.Invoke(selection, new object[] { "bmw_m4_g82" }) || !tuning.PopAndBangEnabled)
        { Finish(false, "G82 setting changed when F82 was switched off"); yield break; }

        Finish(true, "M4 defaults, switches, per-car persistence, E92 option and engine and bubbles audio setup");
    }

    private static void Finish(bool passed, string detail)
    {
        NeonPopAndBangValidation.Restore();
        Debug.Log("NEON POP AND BANG VALIDATION " + (passed ? "PASS: " : "FAIL: ") + detail + "; no GUI rendering or sound quality test");
        EditorApplication.Exit(passed ? 0 : 1);
    }
}
#endif
