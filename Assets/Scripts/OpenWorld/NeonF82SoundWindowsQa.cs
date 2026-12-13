using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit isolated Windows diagnostic: no normal save writes, no sound output.
public sealed class NeonF82SoundWindowsQa : MonoBehaviour
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    string folder;
    static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (!Application.isEditor && SceneManager.GetActiveScene().path == "Assets/OpenWorld/NeonDistrictOpenWorld.unity" &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-f82-sound-qa") >= 0)
            new GameObject("F82 isolated sound QA").AddComponent<NeonF82SoundWindowsQa>();
    }
    IEnumerator Start()
    {
        var run=Run();
        while(true)
        {
            bool next=false;Exception error=null;
            try{next=run.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Debug.LogError("F82 SOUND QA FAIL "+error);if(folder!=null)File.WriteAllText(Path.Combine(folder,"FAILED.txt"),error.ToString());Application.Quit(1);yield break;}
            if(!next)yield break;yield return run.Current;
        }
    }
    IEnumerator Run()
    {
        var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-neon-f82-sound-output");
        Require(index>=0 && index+1<args.Length && Array.IndexOf(args,"-neon-mute-audio")>=0,"Missing isolated output or mute");
        folder=Path.GetFullPath(args[index+1]);Directory.CreateDirectory(folder);Application.runInBackground=true;
        for(int i=0;i<60;i++)yield return null;
        Require(NeonSaveSystem.IsDiagnosticRun && NeonAudioOutput.TestMuted,"Diagnostic save/audio isolation missing");
        var car=FindFirstObjectByType<PrototypeCarController>();var collection=FindFirstObjectByType<GarageVehicleCollection>();
        Require(car!=null && collection!=null && collection.TryAddOwnedVehicle("bmw_m4_f82"),"F82 ownership setup failed");
        var selection=car.GetComponent<VillaVehicleSelection>();var select=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);
        Require(selection!=null && select!=null && (bool)select.Invoke(selection,new object[]{"bmw_m4_f82",false}),"F82 selection failed");
        car.EngineRunning=true;var engine=car.GetComponent<M4F82FmodEngine>();Require(engine!=null,"F82 FMOD component missing");
        float deadline=Time.realtimeSinceStartup+25f;
        while(!engine.PlaybackReady && Time.realtimeSinceStartup<deadline)yield return null;
        Require(engine.PlaybackReady,"Original M4 sound bank failed to start");
        var rpmField=typeof(PrototypeCarController).GetField("engineRpm",Hidden);
        var throttleField=typeof(PrototypeCarController).GetField("throttle",Hidden);
        var gearField=typeof(PrototypeCarController).GetField("displayGear",Hidden);
        var reverseField=typeof(PrototypeCarController).GetField("displayReverse",Hidden);
        Require(rpmField!=null && throttleField!=null && gearField!=null && reverseField!=null,"Vehicle telemetry fields missing");
        car.enabled=false;reverseField.SetValue(car,false);gearField.SetValue(car,1);rpmField.SetValue(car,3600f);throttleField.SetValue(car,.7f);
        yield return new WaitForSecondsRealtime(.5f);
        var outside=(FMOD.Studio.EventInstance)typeof(M4F82FmodEngine).GetField("outside",Hidden).GetValue(engine);
        var rpm=(FMOD.Studio.PARAMETER_DESCRIPTION)typeof(M4F82FmodEngine).GetField("outsideRpm",Hidden).GetValue(engine);
        var load=(FMOD.Studio.PARAMETER_DESCRIPTION)typeof(M4F82FmodEngine).GetField("outsideThrottle",Hidden).GetValue(engine);
        Require(outside.getParameterByID(rpm.id,out float rpm1)==FMOD.RESULT.OK && rpm1>3200f && rpm1<4000f,"RPM did not follow telemetry");
        Require(outside.getParameterByID(load.id,out float load1)==FMOD.RESULT.OK && load1>.5f,"Throttle did not follow telemetry");
        rpmField.SetValue(car,6100f);throttleField.SetValue(car,.2f);yield return new WaitForSecondsRealtime(.7f);
        Require(outside.getParameterByID(rpm.id,out float rpm2)==FMOD.RESULT.OK && rpm2>5600f,"RPM transition failed");
        Require(outside.getParameterByID(load.id,out float load2)==FMOD.RESULT.OK && load2<.35f,"Throttle lift failed");
        var effects=(M4F82OriginalEffects)typeof(M4F82FmodEngine).GetField("originalEffects",Hidden).GetValue(engine);
        Require(effects!=null,"M4 shift effects unavailable");
        var shift=(AudioSource)typeof(M4F82OriginalEffects).GetField("shiftAudio",Hidden).GetValue(effects);
        Require(shift!=null && shift.clip!=null,"Recorded shift accent missing");
        gearField.SetValue(car,2);yield return null;yield return null;
        Require(shift.isPlaying,"Forward gear change did not trigger recorded shift");
        shift.Stop();gearField.SetValue(car,0);yield return null;yield return null;
        Require(!shift.isPlaying,"Neutral incorrectly triggered a shift sound");
        reverseField.SetValue(car,true);yield return null;yield return null;
        Require(!shift.isPlaying,"Reverse incorrectly triggered a shift sound");
        Require(M4F82OriginalEffects.EngineReaction(1f,0f)>=.44f && M4F82OriginalEffects.EngineReaction(0f,.1f)>=.64f,"Engine reaction dropped out");
        Time.timeScale=0f;yield return null;yield return null;
        Require(outside.getPaused(out bool paused)==FMOD.RESULT.OK && paused,"FMOD did not pause");
        Time.timeScale=1f;yield return null;yield return null;
        Require(outside.getPaused(out paused)==FMOD.RESULT.OK && !paused,"FMOD did not resume");
        File.WriteAllText(Path.Combine(folder,"RESULT.txt"),$"F82BankPlaying=True\nRpmBefore={rpm1:F0}\nRpmAfter={rpm2:F0}\nThrottleBefore={load1:F3}\nThrottleAfter={load2:F3}\nForwardShift=True\nNeutralAndReverseSilent=True\nPauseResume=True\nSaveIsolated=True\n");
        Debug.Log("F82 SOUND QA PASS");Application.Quit(0);
    }
}
