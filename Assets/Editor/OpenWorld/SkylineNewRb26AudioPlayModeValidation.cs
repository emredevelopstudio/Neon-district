#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Validate the real Skyline controller, mod events and car selection lifecycle
// against isolated editor preferences; no player save is touched.
[InitializeOnLoad]
public static class SkylineNewRb26AudioPlayModeValidation
{
    const string Key = "SkylineNewRb26AudioPlayModeValidation.Active";
    static SkylineNewRb26AudioPlayModeValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        try { NeonPhase5AIsolatedPrefs.Begin(Key); EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single); EditorApplication.isPlaying = true; }
        catch(Exception e) { Debug.LogError("NEW RB26 PLAYMODE START FAIL " + e); if(SessionState.GetBool(Key,false)) NeonPhase5AIsolatedPrefs.End(Key); EditorApplication.Exit(1); }
    }
    static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false)) return;
        if(state==PlayModeStateChange.EnteredPlayMode) new GameObject("RB26 audio playmode validation").AddComponent<SkylineNewRb26AudioPlayModeRunner>();
        else if(state==PlayModeStateChange.EnteredEditMode) NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    public static void Finish(bool ok) => NeonPhase5AIsolatedPrefs.Complete(Key,ok);
}

public sealed class SkylineNewRb26AudioPlayModeRunner : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    static void Require(bool ok,string message) { if(!ok) throw new InvalidOperationException(message); }
    IEnumerator Start()
    {
        var test=RunTest();
        while(true)
        {
            bool more=false; Exception error=null;
            try { more=test.MoveNext(); } catch(Exception e) { error=e; }
            if(error!=null) { Debug.LogError("NEW RB26 PLAYMODE FAIL "+error); SkylineNewRb26AudioPlayModeValidation.Finish(false); yield break; }
            if(!more)yield break;
            yield return test.Current;
        }
    }
    IEnumerator RunTest()
    {
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var car=FindFirstObjectByType<PrototypeCarController>(); Require(car!=null,"car missing");
        var selection=car.GetComponent<VillaVehicleSelection>(); var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);
        Require(selection!=null && apply!=null,"selection unavailable");
        Require((bool)apply.Invoke(selection,new object[]{"nissan_skyline_rb26",false}),"Skyline model unavailable");
        car.EngineRunning=true;
        var audio=car.GetComponent<SkylineRB26FmodEngine>(); Require(audio!=null,"Skyline audio component missing");
        float deadline=Time.realtimeSinceStartup+30f;
        while(!audio.PlaybackReady && Time.realtimeSinceStartup<deadline)yield return null;
        Require(audio.PlaybackReady,"new RB26 engine events did not start");
        var effects=typeof(SkylineRB26FmodEngine).GetField("effects",Hidden).GetValue(audio);
        Require(effects!=null,"new RB26 effects missing");
        var effectType=effects.GetType(); var turbo=(FMOD.Studio.EventInstance)effectType.GetField("turbo",Hidden).GetValue(effects);
        Require(turbo.isValid(),"new mod turbo event invalid");
        yield return null;
        Require(turbo.getPlaybackState(out var state)==FMOD.RESULT.OK && state==FMOD.Studio.PLAYBACK_STATE.PLAYING,"new mod turbo event not playing");
        var update=effectType.GetMethod("Update",Hidden); Require(update!=null,"effects update missing");
        // The same engine/workshop telemetry used in normal driving, applied
        // repeatedly so the approximate boost can build and then discharge.
        object[] args={car.transform,0f,.8f,5000f,8000f,"2",false,false,false,Time.unscaledTime};
        for(int i=0;i<80;i++)update.Invoke(effects,args);
        var dynamics=effectType.GetField("turboDynamics",Hidden).GetValue(effects);
        var boost=(float)dynamics.GetType().GetProperty("Boost").GetValue(dynamics);
        Require(boost>.075f,"new mod turbo did not build boost");
        args[2]=0f;update.Invoke(effects,args);
        var release=(float)dynamics.GetType().GetProperty("Release").GetValue(dynamics);
        Require(release>.99f,"new mod turbo did not release on lift");
        Require(car.GetComponent("SkylineRB26FlutterAudio")==null,"old synthetic flutter component still active");
        Require((bool)apply.Invoke(selection,new object[]{"bmw_m5_f90",false}),"could not switch car");
        yield return null;yield return null;
        Require(!audio.PlaybackReady,"Skyline sound did not stop on vehicle switch");
        Require(turbo.getPlaybackState(out state)==FMOD.RESULT.OK && state==FMOD.Studio.PLAYBACK_STATE.STOPPED,"Skyline turbo did not stop on vehicle switch");
        Require((bool)apply.Invoke(selection,new object[]{"nissan_skyline_rb26",false}),"could not switch back");
        car.EngineRunning=true;deadline=Time.realtimeSinceStartup+10f;
        while(!audio.PlaybackReady && Time.realtimeSinceStartup<deadline)yield return null;
        Require(audio.PlaybackReady,"new RB26 sound did not restart");
        car.EngineRunning=false;yield return null;yield return null;
        Require(!audio.PlaybackReady,"new RB26 sound did not stop with engine");
        Debug.Log("NEW RB26 PLAYMODE PASS: engine and turbo playback, boost/lift, vehicle switch, restart and engine stop");
        SkylineNewRb26AudioPlayModeValidation.Finish(true);
    }
}
#endif
