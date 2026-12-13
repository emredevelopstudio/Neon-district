using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit, save-protected player check; inert in ordinary gameplay.
public sealed class NeonM8BlendkitWindowsQa : MonoBehaviour
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor || SceneManager.GetActiveScene().path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity" || Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-m8-blendkit-qa")<0)return;
        new GameObject("M8 Blendkit Windows QA").AddComponent<NeonM8BlendkitWindowsQa>();
    }
    IEnumerator Start()
    {
        var test=Run();while(true){bool more=false;Exception error=null;try{more=test.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Debug.LogError("M8 BLENDKIT WINDOWS FAIL " + error);if(!string.IsNullOrEmpty(output))File.WriteAllText(Path.Combine(output,"FAILED.txt"),error.ToString());Application.Quit(1);yield break;}
            if(!more)yield break;yield return test.Current;}
    }
    static void Check(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    IEnumerator Run()
    {
        var args=Environment.GetCommandLineArgs();int arg=Array.IndexOf(args,"-neon-m8-blendkit-output");
        output=Path.GetFullPath(arg>=0&&arg+1<args.Length?args[arg+1]:"M8BlendkitWindowsQA");Directory.CreateDirectory(output);
        Application.runInBackground=true;for(int i=0;i<60;i++)yield return null;Check(NeonSaveSystem.IsDiagnosticRun,"Save isolation absent");
        var car=FindFirstObjectByType<PrototypeCarController>();Check(car!=null,"Car missing");
        var selection=car.GetComponent<VillaVehicleSelection>();var lighting=car.GetComponent<NeonVehicleLightingSystem>();var collection=FindFirstObjectByType<GarageVehicleCollection>();
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);
        Check(selection!=null&&lighting!=null&&collection!=null&&apply!=null&&collection.OwnedVehicleIds.Contains("bmw_m8_f92"),"M8 selection or ownership missing");
        car.GetComponent<Rigidbody>().isKinematic=true;Check((bool)apply.Invoke(selection,new object[]{"bmw_m8_f92",false}),"Select failed");car.EngineRunning=true;yield return null;yield return null;
        var model=car.transform.Find("Selected car - bmw_m8_f92");Check(model!=null&&model.Find("M8 F92 donor interior")!=null,"Donor interior missing");
        var visual=model.GetComponent<M8Gt2VehicleVisuals>();Check(visual!=null&&visual.ConnectedWheelCount==4&&visual.SteeringConnected,"Wheel binding failed");
        Check(model.GetComponent<M8RearGuideAppearance>()?.Applied==true,"Rear guide missing");
        Check(model.GetComponent<M8Gt2Dashboard>()?.Ready==true&&model.GetComponent<M8CockpitDisplay>()?.Ready==true,"Live displays missing");
        var engine=car.GetComponent<M8S63FmodEngine>();float limit=Time.realtimeSinceStartup+30;
        while(engine!=null&&!engine.PlaybackReady&&Time.realtimeSinceStartup<limit)yield return null;
        Check(engine!=null&&engine.PlaybackReady,"S63 FMOD engine did not start");
        lighting.ResetForVehicleSelection();lighting.SetControls(false,false,false,true,false);lighting.RefreshLights();Check(lighting.HeadlightsOn,"Headlights failed");
        var brakes=typeof(PrototypeCarController).GetField("braking",Hidden);brakes.SetValue(car,true);lighting.RefreshLights();Check(lighting.BrakeLightsOn,"Brake lights failed");
        brakes.SetValue(car,false);var reverse=typeof(PrototypeCarController).GetField("displayReverse",Hidden);reverse.SetValue(car,true);lighting.RefreshLights();Check(lighting.ReverseLightsOn,"Reverse lights failed");reverse.SetValue(car,false);
        lighting.ResetForVehicleSelection();lighting.SetControls(true,false,false,false,false);lighting.RefreshLights();Check(lighting.LeftIndicatorOn&&!lighting.RightIndicatorOn,"Indicator failed");
        car.EngineRunning=false;yield return null;yield return null;Check(!engine.PlaybackReady,"S63 FMOD engine did not stop");
        File.WriteAllText(Path.Combine(output,"PASS.txt"),"Windows player: M8 garage ownership and selection, new exterior and donor interior, four wheels and steering, dashboard screens, light control states, S63 start/stop passed; save isolated.");
        Debug.Log("M8 BLENDKIT WINDOWS PASS: vehicle, cockpit, wheels, lights and S63 start/stop");Application.Quit(0);
    }
}
