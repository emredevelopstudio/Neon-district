#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Draft test: verifies the SVJ FMOD adapter against live Unity components;
// selection is switched in memory only, no SVJ model or saved state required.
[InitializeOnLoad]
public static class NeonSvjFmodValidation
{
    const string Running = "NeonSvjFmodValidation.Running";
    static NeonSvjFmodValidation() => EditorApplication.playModeStateChanged += OnState;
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
            new GameObject("SVJ FMOD validation").AddComponent<NeonSvjFmodValidationRunner>();
    }
    public static void Finish(bool ok, string detail)
    {
        SessionState.SetBool(Running, false);
        Debug.Log("SVJ FMOD VALIDATION " + (ok ? "PASS: " : "FAIL: ") + detail);
        EditorApplication.Exit(ok ? 0 : 1);
    }
}

public sealed class NeonSvjFmodValidationRunner : MonoBehaviour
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
        SVJFmodEngine adapter = null;
        string originalId = null;
        bool originalCarEnabled = false, originalFirstPerson = false, originalRunning = false;
        try
        {
            Require(NeonAudioOutput.TestMuted && NeonAudioOutput.OutputMuted, "test must be muted");
            car = FindFirstObjectByType<PrototypeCarController>();
            Require(car != null, "car missing");
            selection = car.GetComponent<VillaVehicleSelection>();
            follow = FindFirstObjectByType<PrototypeFollowCamera>();
            adapter = car.GetComponent<SVJFmodEngine>();
            Require(selection != null && follow != null && adapter != null, "selection, camera or SVJ adapter missing");
            originalId = selection.ActiveVehicleId;
            originalCarEnabled = car.enabled;
            originalFirstPerson = follow.IsFirstPerson;
            originalRunning = car.EngineRunning;
            car.enabled = false; car.EngineRunning = true;
            Write(selection, "activeId", "lamborghini_svj");
            Write(follow, "firstPerson", false);
            Write(car, "engineRpm", 3500f);
            Write(car, "throttle", .7f);
        }
        catch (Exception e) { NeonSvjFmodValidation.Finish(false, e.Message); yield break; }

        float deadline = Time.realtimeSinceStartup + 15f;
        while (!adapter.PlaybackReady && Time.realtimeSinceStartup < deadline) yield return null;
        if (!adapter.PlaybackReady) { NeonSvjFmodValidation.Finish(false, "SVJ events did not start within 15 seconds; inspect FMOD log"); yield break; }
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
            adapter.SetGamePaused(true);
            Check(outside.getPaused(out bool p1), "outside pause"); Check(inside.getPaused(out bool p2), "inside pause");
            Require(p1 && p2, "pause not applied to both events");
            adapter.SetGamePaused(false);
            Check(outside.getPaused(out p1), "outside resume"); Check(inside.getPaused(out p2), "inside resume");
            Require(!p1 && !p2, "resume not applied to both events");
            Write(follow, "firstPerson", true);
            Write(car, "engineRpm", 6000f); Write(car, "throttle", .25f);
        }
        catch (Exception e) { NeonSvjFmodValidation.Finish(false, e.Message); yield break; }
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
            car.EngineRunning = false;
        }
        catch (Exception e) { NeonSvjFmodValidation.Finish(false, e.Message); yield break; }
        yield return null;
        try
        {
            Require(!adapter.PlaybackReady, "engine shutdown did not stop instances");
            adapter.enabled = false;
            Require(!(bool)Read(adapter, "initialized") && !(bool)Read(adapter, "pluginLoaded") && !(bool)Read(adapter, "gainPluginLoaded"), "cleanup not complete");
            Write(selection, "activeId", originalId);
            Write(follow, "firstPerson", originalFirstPerson);
            car.EngineRunning = originalRunning;
            car.enabled = originalCarEnabled;
            NeonSvjFmodValidation.Finish(true, "silent SVJ bank, both events and rpm/load, camera blend, pause/resume, shutdown and cleanup; no audible listening test");
        }
        catch (Exception e) { NeonSvjFmodValidation.Finish(false, e.Message); }
    }
}
#endif
