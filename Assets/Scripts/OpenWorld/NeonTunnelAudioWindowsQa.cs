using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using NeonDistrict.LivingCity;

// Opt-in diagnostics use disposable scene state and never write player saves.
public sealed class NeonTunnelAudioWindowsQa : MonoBehaviour
{
    string output;
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor)return;
        var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-tunnel-audio-qa");
        if(i>=0&&i+1<args.Length)new GameObject("Tunnel audio QA").AddComponent<NeonTunnelAudioWindowsQa>().output=args[i+1];
    }
    public static void BeginTest(string directory)
    { new GameObject("Tunnel audio QA").AddComponent<NeonTunnelAudioWindowsQa>().output=directory; }
    static void FinishTest(int result)
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.Exit(result);
#else
        Application.Quit(result);
#endif
    }
    static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);Application.runInBackground=true;var run=Run();
        while(true)
        {
            bool more;object current=null;Exception error=null;
            try{more=run.MoveNext();if(more)current=run.Current;}catch(Exception ex){more=false;error=ex;}
            if(error!=null){File.WriteAllText(Path.Combine(output,"result.txt"),"FAIL "+error);Debug.LogError("TUNNEL AUDIO QA FAIL "+error);FinishTest(1);yield break;}
            if(!more){File.WriteAllText(Path.Combine(output,"result.txt"),"PASS: save-protected simulated portal, both motorway tunnels, custom future zone, cockpit blend, nearby traffic filter and SVJ FMOD DSP controls and simulated RPM, throttle and gear inputs; no listening or manual drive.");Debug.Log("TUNNEL AUDIO QA PASS");FinishTest(0);yield break;}
            yield return current;
        }
    }
    IEnumerator Run()
    {
        for(int i=0;i<60;i++)yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun,"save protection missing");
        var car=FindAnyObjectByType<PrototypeCarController>();var env=FindAnyObjectByType<NeonAutobahnEnvironment>();
        var select=car!=null?car.GetComponent<VillaVehicleSelection>():null;
        var follow=FindAnyObjectByType<PrototypeFollowCamera>();var svj=car!=null?car.GetComponent<SVJFmodEngine>():null;
        Check(car!=null&&env!=null&&select!=null&&svj!=null&&follow!=null,"audio fixture incomplete");
        typeof(VillaVehicleSelection).GetField("activeId",Private).SetValue(select,"lamborghini_svj");
        car.EngineRunning=true;
        var body=car.GetComponent<Rigidbody>();body.isKinematic=true;
        Vector3 Place(float x)=>new Vector3(x,NeonPhase5A3Highway.HighwayY(x)+1f,NeonPhase5A3Highway.CenterZ(x)+6f);
        car.transform.position=Place(-950f);Physics.SyncTransforms();
        float deadline=Time.realtimeSinceStartup+25f;
        while(!svj.PlaybackReady&&Time.realtimeSinceStartup<deadline)yield return null;
        Check(svj.PlaybackReady,"SVJ FMOD engine did not initialize");
        var rpmField=typeof(PrototypeCarController).GetField("engineRpm",Private);
        var throttleField=typeof(PrototypeCarController).GetField("throttle",Private);
        var gearField=typeof(PrototypeCarController).GetField("displayGear",Private);
        var engineUpdate=typeof(SVJFmodEngine).GetMethod("LateUpdate",Private);
        var ev=(FMOD.Studio.EventInstance)typeof(SVJFmodEngine).GetField("outside",Private).GetValue(svj);
        var rpmParameter=(FMOD.Studio.PARAMETER_DESCRIPTION)typeof(SVJFmodEngine).GetField("outsideRpm",Private).GetValue(svj);
        var loadParameter=(FMOD.Studio.PARAMETER_DESCRIPTION)typeof(SVJFmodEngine).GetField("outsideThrottle",Private).GetValue(svj);
        rpmField.SetValue(car,1500f);throttleField.SetValue(car,.1f);gearField.SetValue(car,2);engineUpdate.Invoke(svj,null);
        Check(ev.getParameterByID(rpmParameter.id,out float lowRpm)==FMOD.RESULT.OK,"low RPM parameter unavailable");
        Check(ev.getParameterByID(loadParameter.id,out float lowLoad)==FMOD.RESULT.OK,"low load parameter unavailable");
        rpmField.SetValue(car,6000f);throttleField.SetValue(car,.9f);engineUpdate.Invoke(svj,null);
        Check(ev.getParameterByID(rpmParameter.id,out float highRpm)==FMOD.RESULT.OK&&highRpm>lowRpm,"high RPM not delivered");
        Check(ev.getParameterByID(loadParameter.id,out float highLoad)==FMOD.RESULT.OK&&highLoad>lowLoad,"full acceleration not delivered");
        // Simulate a downshift and rev-matching blip and verify the actual
        // Lamborghini event receives both changes without replacing its bank.
        gearField.SetValue(car,1);rpmField.SetValue(car,4000f);throttleField.SetValue(car,.05f);engineUpdate.Invoke(svj,null);
        Check(ev.getParameterByID(loadParameter.id,out float liftLoad)==FMOD.RESULT.OK&&liftLoad<highLoad,"lift not delivered");
        rpmField.SetValue(car,5500f);throttleField.SetValue(car,.8f);engineUpdate.Invoke(svj,null);
        Check(ev.getParameterByID(rpmParameter.id,out float blipRpm)==FMOD.RESULT.OK&&blipRpm>4000f,"blip RPM not delivered");
        Check(ev.getParameterByID(loadParameter.id,out float blipLoad)==FMOD.RESULT.OK&&blipLoad>liftLoad,"blip load not delivered");
        yield return new WaitForSecondsRealtime(1.2f);
        Check(env.AcousticBlend<.02f,"outside tunnel should be dry");
        car.transform.position=Place(-888f);Physics.SyncTransforms();yield return new WaitForSecondsRealtime(.6f);
        Check(env.AcousticBlend>.05f&&env.AcousticBlend<.95f,"portal transition not gradual");
        car.transform.position=Place(-500f);Physics.SyncTransforms();yield return new WaitForSecondsRealtime(1.5f);
        Check(env.AcousticBlend>.95f,"Nordberg not active");
        rpmField.SetValue(car,1500f);throttleField.SetValue(car,.1f);engineUpdate.Invoke(svj,null);
        Check(ev.getParameterByID(rpmParameter.id,out float tunnelLow)==FMOD.RESULT.OK&&tunnelLow<2000f,"tunnel low RPM missing");
        gearField.SetValue(car,1);rpmField.SetValue(car,5500f);throttleField.SetValue(car,.8f);engineUpdate.Invoke(svj,null);
        Check(ev.getParameterByID(loadParameter.id,out float tunnelBlip)==FMOD.RESULT.OK&&tunnelBlip>.7f,"tunnel blip missing");
        gearField.SetValue(car,2);rpmField.SetValue(car,7000f);throttleField.SetValue(car,1f);engineUpdate.Invoke(svj,null);
        Check(ev.getParameterByID(rpmParameter.id,out float tunnelHigh)==FMOD.RESULT.OK&&tunnelHigh>tunnelLow,"tunnel high RPM missing");
        Check(ev.getParameterByID(loadParameter.id,out float tunnelFull)==FMOD.RESULT.OK&&tunnelFull>.9f,"tunnel full throttle missing");
        var reverbs=(IList)typeof(NeonAutobahnEnvironment).GetField("reverbs",Private).GetValue(env);
        Check(reverbs.Count>0,"FMOD reverb was not attached");
        bool foundSvj=false;
        foreach(var item in reverbs)
        {
            var type=item.GetType();if(type.GetField("Owner").GetValue(item)!=svj)continue;
            var dsp=(FMOD.DSP)type.GetField("Dsp").GetValue(item);var echo=(FMOD.DSP)type.GetField("Echo").GetValue(item);
            Check(dsp.hasHandle()&&echo.hasHandle(),"SVJ reverb or echo missing");
            Check(dsp.getParameterFloat((int)FMOD.DSP_SFXREVERB.WETLEVEL,out float outside)==FMOD.RESULT.OK&&outside>-30f,"SVJ reverb not active");
            typeof(PrototypeFollowCamera).GetField("firstPerson",Private).SetValue(follow,true);
            yield return new WaitForSecondsRealtime(.7f);
            Check(dsp.getParameterFloat((int)FMOD.DSP_SFXREVERB.WETLEVEL,out float inside)==FMOD.RESULT.OK&&inside<outside,"cockpit reverb not reduced");
            typeof(PrototypeFollowCamera).GetField("firstPerson",Private).SetValue(follow,false);foundSvj=true;break;
        }
        Check(foundSvj,"SVJ FMOD system not connected");
        var config=CityVehicleConfiguration.For(0);var npc=new GameObject("Tunnel QA traffic");npc.transform.position=car.transform.position+Vector3.forward*8;
        var npcMotor=npc.AddComponent<CityNpcMotor>();npcMotor.Initialize(config);npcMotor.Body.isKinematic=true;
        var traffic=CityVehiclePresentation.Create(npc.transform,config.ResourceId,config.Length,config.Width,0);
        yield return new WaitForSecondsRealtime(1.8f);
        var trafficFilter=traffic.GetComponentInChildren<AudioReverbFilter>();
        Check(trafficFilter!=null&&trafficFilter.enabled,"traffic reverb missing");
        npcMotor.Body.position=Place(-905f);npc.transform.position=Place(-905f);Physics.SyncTransforms();yield return new WaitForSecondsRealtime(2.6f);
        Check(trafficFilter==null||!trafficFilter.enabled,"traffic outside tunnel retained reverb");
        Destroy(npc);
        car.transform.position=Place(2200f);Physics.SyncTransforms();yield return new WaitForSecondsRealtime(1.4f);
        Check(env.AcousticBlend>.95f,"Waldhoehe not active");
        car.transform.position=Place(2450f);Physics.SyncTransforms();yield return new WaitForSecondsRealtime(1.4f);
        Check(env.AcousticBlend<.02f,"exit did not fade out");
        var zone=new GameObject("Future tunnel QA");zone.transform.position=car.transform.position;
        var volume=zone.AddComponent<NeonTunnelAcousticVolume>();volume.size=new Vector3(120,12,16);volume.portalFadeDistance=20;
        yield return new WaitForSecondsRealtime(1.4f);Check(env.AcousticBlend>.95f,"future tunnel volume not active");
        Destroy(zone);yield return new WaitForSecondsRealtime(1.4f);Check(env.AcousticBlend<.02f,"future tunnel exit did not fade");
    }
}
