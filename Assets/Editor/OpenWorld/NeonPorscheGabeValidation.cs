#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Draft test: verifies the Porsche 3.8TT FMOD adapter against live Unity components;
// selection is switched in memory only, no Porsche 3.8TT model or saved state required.
[InitializeOnLoad]
public static class NeonPorscheGabeValidation
{
    const string Running = "NeonPorscheGabeValidation.Running";
    static NeonPorscheGabeValidation() => EditorApplication.playModeStateChanged += OnState;
    public static void Run()
    {
        SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true);
        SessionState.SetBool(Running, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    static void OnState(PlayModeStateChange state)
    {
        if (SessionState.GetBool(Running, false) && state == PlayModeStateChange.EnteredPlayMode)
            new GameObject("Porsche 3.8TT FMOD validation").AddComponent<NeonPorscheGabeValidationRunner>();
    }
    public static void Finish(bool ok, string detail)
    {
        SessionState.SetBool(Running, false);
        Debug.Log("Porsche 3.8TT FMOD VALIDATION " + (ok ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(ok ? 0 : 1);
    }
}

public sealed class NeonPorscheGabeValidationRunner : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static FieldInfo Field(Type type, string name) => type.GetField(name, Private) ??
        throw new Exception("Missing field " + type.Name + "." + name);
    static object Read(object obj, string name) => Field(obj.GetType(), name).GetValue(obj);
    static void Write(object obj, string name, object value) => Field(obj.GetType(), name).SetValue(obj, value);
    static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
    static void Check(FMOD.RESULT result, string message) { Require(result == FMOD.RESULT.OK, message + ": " + result); }

    IEnumerator Start()
    {
        PrototypeCarController car = null;
        VillaVehicleSelection selection = null;
        PrototypeFollowCamera follow = null;
        PorscheGabeFmodEngine adapter = null;
        string originalId = null;
        bool originalCarEnabled = false, originalFirstPerson = false, originalRunning = false;
        try
        {
            Require(NeonAudioOutput.TestMuted && NeonAudioOutput.OutputMuted, "test must be muted");
            car = FindFirstObjectByType<PrototypeCarController>();
            Require(car != null, "car missing");
            selection = car.GetComponent<VillaVehicleSelection>();
            follow = FindFirstObjectByType<PrototypeFollowCamera>();
            adapter = car.GetComponent<PorscheGabeFmodEngine>();
            Require(selection != null && follow != null && adapter != null, "selection, camera or Porsche 3.8TT adapter missing");
            originalId = selection.ActiveVehicleId;
            originalCarEnabled = car.enabled;
            originalFirstPerson = follow.IsFirstPerson;
            originalRunning = car.EngineRunning;
            car.enabled = false; car.EngineRunning = true;
            Write(selection, "activeId", "porsche_911_turbo_s");
            Write(follow, "firstPerson", false);
            Write(car, "displayReverse", false); Write(car, "displayGear", 1);
            Write(car, "engineRpm", 3500f);
            Write(car, "throttle", .7f);
        }
        catch (Exception e) { NeonPorscheGabeValidation.Finish(false, e.Message); yield break; }

        float deadline = Time.realtimeSinceStartup + 15f;
        while (!adapter.PlaybackReady && Time.realtimeSinceStartup < deadline) yield return null;
        if (!adapter.PlaybackReady) { NeonPorscheGabeValidation.Finish(false, "Porsche 3.8TT events did not start within 15 seconds; inspect FMOD log"); yield break; }
        // Allow parameter update and blend to settle before verifying.
        for (int n = 0; n < 40; n++) yield return null;
        try
        {
            var outside = (FMOD.Studio.EventInstance)Read(adapter, "outside");
            var inside = (FMOD.Studio.EventInstance)Read(adapter, "inside");
            Check(outside.getPlaybackState(out var state), "outside state");
            Require(state == FMOD.Studio.PLAYBACK_STATE.PLAYING, "outside event not playing");
            Check(inside.getPlaybackState(out state), "inside state");
            Require(state == FMOD.Studio.PLAYBACK_STATE.PLAYING, "inside event not playing");
            Check(outside.getParameterByName("rpms", out float rpm), "outside rpm");
            Check(outside.getParameterByName("throttle", out float throttle), "outside throttle");
            Require(Mathf.Abs(rpm - 3500f) < 2f && Mathf.Abs(throttle - .7f) < .02f, "outside controls incorrect: " + rpm + "/" + throttle);
            Check(inside.getParameterByName("rpms", out rpm), "inside rpm");
            Check(inside.getParameterByName("throttle", out throttle), "inside throttle");
            Require(Mathf.Abs(rpm - 3500f) < 2f && Mathf.Abs(throttle - .7f) < .02f, "inside controls incorrect: " + rpm + "/" + throttle);
            Require((float)Read(adapter, "insideBlend") < .05f, "outside view blend incorrect");
            // Light pedal inputs must reach the bank without jumping to 25%.
            // The same exterior event must retain its gain in every view,
            // while the separate interior engine recording remains silent.
            Check(outside.getVolume(out float fullVolume), "outside reference volume");
            Write(car, "throttle", .1f); Write(adapter, "insideBlend", .5f);
            typeof(PorscheGabeFmodEngine).GetMethod("LateUpdate", Private).Invoke(adapter, null);
            Check(outside.getParameterByName("throttle", out throttle), "light outside throttle");
            Require(Mathf.Abs(throttle - .1f) < .02f, "light throttle was artificially raised: " + throttle);
            Check(inside.getParameterByName("throttle", out throttle), "light inside throttle");
            Require(Mathf.Abs(throttle - .1f) < .02f, "cockpit light throttle was artificially raised: " + throttle);
            Check(outside.getVolume(out float outerMix), "outside blend volume");
            Check(inside.getVolume(out float innerMix), "inside blend volume");
            Require(fullVolume > 0f && Mathf.Abs(outerMix - fullVolume) < fullVolume * .001f && Mathf.Abs(innerMix) < .0001f,
                "engine mix changed with the camera view");
            Write(adapter, "insideBlend", 0f); Write(car, "throttle", .7f);
            Require(!car.GetComponent<Porsche992EngineAudio>().enabled, "legacy recording overlaps FMOD bank");
            adapter.SetGamePaused(true);
            Check(outside.getPaused(out bool p1), "outside pause"); Check(inside.getPaused(out bool p2), "inside pause");
            Require(p1 && p2, "pause not applied to both events");
            adapter.SetGamePaused(false);
            Check(outside.getPaused(out p1), "outside resume"); Check(inside.getPaused(out p2), "inside resume");
            Require(!p1 && !p2, "resume not applied to both events");
            object lightEffects = Read(adapter, "effects");
            Write(lightEffects, "lastBackfire", -100f); Write(lightEffects, "throttleArmed", false);
            Write(car, "engineRpm", 6000f); Write(car, "throttle", .3f);
            typeof(PorscheGabeFmodEngine).GetMethod("LateUpdate", Private).Invoke(adapter, null);
            Write(car, "throttle", .05f);
            typeof(PorscheGabeFmodEngine).GetMethod("LateUpdate", Private).Invoke(adapter, null);
            Require((float)Read(lightEffects, "lastBackfire") < 0f, "gentle throttle release triggered a backfire");
            Write(follow, "firstPerson", true);
            Write(car, "engineRpm", 6000f); Write(car, "throttle", .25f);
        }
        catch (Exception e) { NeonPorscheGabeValidation.Finish(false, e.Message); yield break; }
        float settle = Time.realtimeSinceStartup + .5f;
        while (Time.realtimeSinceStartup < settle) yield return null;
        try
        {
            var outside = (FMOD.Studio.EventInstance)Read(adapter, "outside");
            var inside = (FMOD.Studio.EventInstance)Read(adapter, "inside");
            Check(outside.getParameterByName("rpms", out float rpm), "updated rpm");
            Check(inside.getParameterByName("throttle", out float throttle), "updated throttle");
            Require(Mathf.Abs(rpm - 6000f) < 2f && Mathf.Abs(throttle - .25f) < .02f, "updated controls incorrect: " + rpm + "/" + throttle);
            Require((float)Read(adapter, "insideBlend") > .8f, "interior view blend incorrect");
            Write(car, "displayGear", 2);
            Write(car, "throttle", .7f);
        }
        catch (Exception e) { NeonPorscheGabeValidation.Finish(false, e.Message); yield break; }
        yield return null;
        try
        {
            object effects = Read(adapter, "effects");
            Require(effects != null && (string)Read(effects, "lastGear") == "2", "shift was not forwarded to the original effects");
            var effectEvents = (FMOD.Studio.EventInstance[])Read(effects, "events");
            Require(effectEvents.Length == 5 && effectEvents[3].isValid(), "original interior shift event missing");
            Check(effectEvents[3].getParameterByName("state", out float shiftState), "shift state");
            Require(shiftState > .5f, "upshift direction was not forwarded");
            Write(car, "throttle", .05f);
        }
        catch (Exception e) { NeonPorscheGabeValidation.Finish(false, e.Message); yield break; }
        yield return null;
        try
        {
            object effects = Read(adapter, "effects");
            Require((float)Read(effects, "lastBackfire") >= 0f, "throttle release was not forwarded: armed=" + Read(effects, "throttleArmed") + ", primed=" + Read(effects, "primed") + ", throttle=" + Read(car, "throttle") + ", rpm=" + car.EngineRpm + ", shop=" + car.GetComponent<VehicleTuning>().ShopOpen);
            Write(selection, "activeId", "audio_test_other_vehicle");
        }
        catch (Exception e) { NeonPorscheGabeValidation.Finish(false, e.Message); yield break; }
        yield return null;
        try
        {
            Require(!adapter.PlaybackReady, "vehicle switch left Porsche events playing");
            Require(car.GetComponent<Porsche992EngineAudio>().enabled, "vehicle switch did not restore legacy fallback");
            Write(selection, "activeId", "porsche_911_turbo_s");
        }
        catch (Exception e) { NeonPorscheGabeValidation.Finish(false, e.Message); yield break; }
        deadline = Time.realtimeSinceStartup + 15f;
        while (!adapter.PlaybackReady && Time.realtimeSinceStartup < deadline) yield return null;
        if (!adapter.PlaybackReady) { NeonPorscheGabeValidation.Finish(false, "events did not restart after vehicle switch"); yield break; }
        car.EngineRunning = false;
        yield return null;
        try
        {
            Require(!adapter.PlaybackReady, "engine shutdown did not stop instances");
            Require(car.GetComponent<Porsche992EngineAudio>().enabled, "legacy fallback was not restored");
            adapter.enabled = false;
            Require(!(bool)Read(adapter, "initialized") && !(bool)Read(adapter, "pluginLoaded") && !(bool)Read(adapter, "gainPluginLoaded"), "cleanup not complete");
            Write(selection, "activeId", originalId);
            Write(follow, "firstPerson", originalFirstPerson);
            car.EngineRunning = originalRunning;
            car.enabled = originalCarEnabled;
            NeonPorscheGabeValidation.Finish(true, "silent Porsche 3.8TT bank, both events and rpm/load, camera blend, pause/resume, shutdown and cleanup; no audible listening test");
        }
        catch (Exception e) { NeonPorscheGabeValidation.Finish(false, e.Message); }
    }
}
#endif
