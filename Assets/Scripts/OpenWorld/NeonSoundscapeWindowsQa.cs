using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using NeonDistrict.LivingCity;

// Opt-in runtime diagnostics only; no saved settings or game state are written.
public sealed class NeonSoundscapeWindowsQa : MonoBehaviour
{
    string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor)return;var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-soundscape-qa");
        if(i<0||i+1>=args.Length)return;new GameObject("Soundscape Windows QA").AddComponent<NeonSoundscapeWindowsQa>().output=args[i+1];
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);Application.runInBackground=true;var run=Run();
        while(true){bool more;object item=null;Exception error=null;try{more=run.MoveNext();if(more)item=run.Current;}catch(Exception e){more=false;error=e;}
            if(error!=null){File.WriteAllText(Path.Combine(output,"result.txt"),"FAIL "+error);Debug.LogError("SOUNDSCAPE WINDOWS FAIL "+error);Application.Quit(1);yield break;}
            if(!more){File.WriteAllText(Path.Combine(output,"result.txt"),"PASS: save-protected runtime, ambience, slow/fast speed response, 3D traffic distance and load, horn decision scenarios; no listening or manual driving.");Debug.Log("SOUNDSCAPE WINDOWS PASS");Application.Quit(0);yield break;}yield return item;}
    }
    static void Check(bool b,string message){if(!b)throw new InvalidOperationException(message);}
    IEnumerator Run()
    {
        for(int i=0;i<50;i++)yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun,"save protection missing");
        var car=FindAnyObjectByType<PrototypeCarController>();var settings=NeonGameSettings.Instance;
        Check(car!=null&&settings!=null,"vehicle or audio menu missing");
        var ambience=FindAnyObjectByType<NeonWorldAmbience>();Check(ambience!=null&&ambience.GetComponentsInChildren<AudioSource>().Length==6,"world ambience missing");
        var own=car.GetComponent<NeonDrivingSound>();Check(own!=null&&own.WindSource!=null&&own.RollingSource!=null,"own vehicle road sounds missing");
        var body=car.GetComponent<Rigidbody>();Check(body!=null,"own car body missing");
        var applyOwn=typeof(NeonDrivingSound).GetMethod("Update",BindingFlags.NonPublic|BindingFlags.Instance);Check(applyOwn!=null,"own sound update unavailable");
        var savedVelocity=body.linearVelocity;body.linearVelocity=car.transform.forward*5f;applyOwn.Invoke(own,null);float slowWind=own.WindTarget;
        body.linearVelocity=car.transform.forward*40f;applyOwn.Invoke(own,null);float fastWind=own.WindTarget;body.linearVelocity=savedVelocity;
        if(NeonDrivingSound.EnvironmentGain>0 && !NeonPauseMenu.IsPaused && Time.timeScale>0 && (car.GetComponent<VillaGarageTransition>()==null||!car.GetComponent<VillaGarageTransition>().InVilla))Check(fastWind>slowWind,"own wind did not increase with speed");
        var listener=FindAnyObjectByType<AudioListener>();Check(listener!=null,"listener missing");
        var config=CityVehicleConfiguration.For(0);Check(config!=null,"traffic configuration missing");
        var go=new GameObject("QA temporary traffic vehicle");go.transform.position=listener.transform.position+listener.transform.forward*8f;
        var motor=go.AddComponent<CityNpcMotor>();motor.Initialize(config);
        var visual=CityVehiclePresentation.Create(go.transform,config.ResourceId,config.Length,config.Width,0);Check(visual!=null&&visual.EngineAudioAvailable,"traffic engine missing");
        var sources=visual.GetComponentsInChildren<AudioSource>();Check(sources.Length>=3,"traffic voices missing");
        AudioSource engine=null,rolling=null,horn=null;foreach(var source in sources){Check(Mathf.Approximately(source.spatialBlend,1f),"traffic audio is not 3D");if(source.loop&&source.clip!=null&&source.clip.name.Contains("engine"))engine=source;else if(source.loop)rolling=source;else horn=source;}
        Check(engine!=null&&rolling!=null&&rolling.clip!=null&&horn!=null,"traffic engine, rolling or horn unavailable");
        visual.Apply(0,0,false,0,false,0);float idle=engine.pitch;
        for(int i=0;i<24;i++){visual.Apply(20,0,false,0,false,1);yield return null;}
        Check(engine.pitch>idle+.1f,"traffic pitch does not respond to speed");
        Check(!CityTrafficAudio.ShouldHonk(true,true,2,0,false,10,4,3),"horn at red");
        Check(!CityTrafficAudio.ShouldHonk(false,false,2,0,false,10,4,3),"horn on another obstacle");
        Check(!CityTrafficAudio.ShouldHonk(true,false,2,0,false,2,4,3),"horn too early");
        Check(CityTrafficAudio.ShouldHonk(true,false,2,0,false,5,4,3),"blocked player not detected");
        Check(CityTrafficAudio.ShouldHonk(true,false,5,12,true,0,4,3),"dangerous braking not detected");
        Check(!CityTrafficAudio.ShouldHonk(true,false,30,12,true,0,4,3),"distant braking false alarm");
        Check(NeonGameSettings.TrafficAudioVolume<=0||engine.volume>0,"traffic gain missing");
        Check(engine.maxDistance<=50f&&rolling.maxDistance<=50f,"traffic sources are not distance bounded");
        var poll=typeof(CityVehiclePresentation).GetField("nextAudioPoll",BindingFlags.NonPublic|BindingFlags.Instance);var near=typeof(CityVehiclePresentation).GetField("nearListener",BindingFlags.NonPublic|BindingFlags.Instance);Check(poll!=null&&near!=null,"traffic distance state missing");
        go.transform.position=listener.transform.position-listener.transform.forward*8f;poll.SetValue(visual,0f);visual.Apply(20,0,false,0,false,1);Check((bool)near.GetValue(visual),"traffic behind listener was culled");
        go.transform.position=listener.transform.position+listener.transform.right*90f;poll.SetValue(visual,0f);visual.Apply(20,0,false,0,false,1);Check(!(bool)near.GetValue(visual),"distant traffic remained active");
        var ahead=car.GetComponent<Collider>();if(ahead!=null)Check(CityTrafficAudio.PlayerAhead(ahead,out var detected)&&detected==car,"player obstacle identity");
        Destroy(go);
    }
}
