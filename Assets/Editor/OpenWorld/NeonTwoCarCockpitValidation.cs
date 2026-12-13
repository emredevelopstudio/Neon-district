#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonTwoCarCockpitValidation
{
    const string Key="NeonTwoCarCockpitValidation.Running";
    static NeonTwoCarCockpitValidation(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run()
    {
        try { NeonPhase5AIsolatedPrefs.Begin(Key); EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single); EditorApplication.isPlaying=true; }
        catch(Exception e){Debug.LogError("TWO COCKPITS NOT STARTED "+e);if(SessionState.GetBool(Key,false))NeonPhase5AIsolatedPrefs.End(Key);if(Application.isBatchMode)EditorApplication.Exit(1);}
    }
    static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("Cockpit validation").AddComponent<NeonTwoCarCockpitValidationRunner>();
        else if(state==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    public static void Finish(bool ok){NeonPhase5AIsolatedPrefs.Complete(Key,ok);}
}
public sealed class NeonTwoCarCockpitValidationRunner:MonoBehaviour
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Check(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    IEnumerator Start()
    {
        var test=RunTest();while(true){bool more=false;Exception failure=null;try{more=test.MoveNext();}catch(Exception e){failure=e;}
            if(failure!=null){Debug.LogError("TWO COCKPITS FAIL "+failure);NeonTwoCarCockpitValidation.Finish(false);yield break;}
            if(!more)yield break;yield return test.Current;}
    }
    IEnumerator RunTest()
    {
        yield return null;yield return null;yield return new WaitForFixedUpdate();
        var car=FindFirstObjectByType<PrototypeCarController>();Check(car!=null,"car missing");
        var selection=car.GetComponent<VillaVehicleSelection>();var lights=car.GetComponent<NeonVehicleLightingSystem>();var body=car.GetComponent<Rigidbody>();
        Check(selection!=null&&lights!=null&&body!=null,"vehicle systems missing");
        var select=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private);Check(select!=null,"selection missing");
        foreach(string id in new[]{"bmw_m8_f92","porsche_911_gt2_rs"})
        {
            Check((bool)select.Invoke(selection,new object[]{id,false}),"selection "+id);yield return null;
            var holder=car.transform.Find("Selected car - "+id);Check(holder!=null,"model "+id);
            var controls=holder.GetComponent<NeonTwoCarCockpitControls>();Check(controls!=null,"controls "+id);
            var m8=holder.GetComponent<M8CockpitDisplay>();var gt2=holder.GetComponent<PorscheGt2CockpitDisplay>();
            Check(id=="bmw_m8_f92"?m8!=null&&m8.Ready:gt2!=null&&gt2.Ready,"screen "+id);
            Check(controls.Perform(NeonTwoCarCockpitControls.Control.Display)&&controls.Page==1&&
                (m8!=null?m8.Page==1:gt2.Page==1),"screen page "+id);
            bool before=lights.HeadlightsOn;Check(controls.Perform(NeonTwoCarCockpitControls.Control.Headlights)&&lights.HeadlightsOn!=before,"headlights "+id);
            bool hazard=lights.HazardOn;Check(controls.Perform(NeonTwoCarCockpitControls.Control.Hazard)&&lights.HazardOn!=hazard,"hazards "+id);
            Check(controls.Perform(NeonTwoCarCockpitControls.Control.Left)&&lights.LeftIndicatorOn&&!lights.HazardOn,"indicator "+id);
            body.linearVelocity=Vector3.zero;car.EngineRunning=true;
            Check(controls.Perform(NeonTwoCarCockpitControls.Control.Engine)&&!car.EngineRunning,"engine off "+id);
            Check(controls.Perform(NeonTwoCarCockpitControls.Control.Engine)&&car.EngineRunning,"engine on "+id);
            body.linearVelocity=Vector3.forward*5f;
            Check(!controls.Perform(NeonTwoCarCockpitControls.Control.Engine)&&car.EngineRunning,"engine changed while moving "+id);
            body.linearVelocity=Vector3.zero;
            typeof(PrototypeCarController).GetField("engineRpm",Private).SetValue(car,4300f);
            if(m8!=null)
            {
                var cluster=holder.GetComponent<M8Gt2Dashboard>();Check(cluster!=null&&cluster.Ready,"M8 cluster");
                typeof(M8Gt2Dashboard).GetMethod("UpdateReadings",Private).Invoke(cluster,null);
                Check(cluster.DisplayRpm==4300,"M8 cluster telemetry");
            }
            else
            {
                typeof(PorscheGt2CockpitDisplay).GetMethod("UpdateReadings",Private).Invoke(gt2,null);
                Check(gt2.DisplayRpm==4300,"GT2 cluster telemetry");
            }
            Check(controls.Perform(NeonTwoCarCockpitControls.Control.Display)&&controls.Page==0,"screen return "+id);
            Debug.Log("TWO COCKPITS VEHICLE PASS "+id);
        }
        Debug.Log("TWO COCKPITS PASS: installed displays, pages, telemetry, lighting, indicators, ignition and moving guard");NeonTwoCarCockpitValidation.Finish(true);
    }
}
#endif
