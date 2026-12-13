using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Save-isolated player smoke test; enabled only by the explicit diagnostic flag.
public sealed class NeonLaFerrariWindowsQa : MonoBehaviour
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(!Application.isEditor && SceneManager.GetActiveScene().path=="Assets/OpenWorld/NeonDistrictOpenWorld.unity" && Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-laferrari-qa")>=0)
            new GameObject("LaFerrari Windows QA").AddComponent<NeonLaFerrariWindowsQa>();
    }
    IEnumerator Start()
    {
        var test=Run();while(true){bool more=false;Exception error=null;try{more=test.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Debug.LogError("LAFERRARI WINDOWS FAIL "+error);if(!string.IsNullOrEmpty(output))File.WriteAllText(Path.Combine(output,"FAILED.txt"),error.ToString());Application.Quit(1);yield break;}
            if(!more)yield break;yield return test.Current;}
    }
    static void Check(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    IEnumerator Run()
    {
        var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-laferrari-output");
        output=Path.GetFullPath(i>=0 && i+1<args.Length?args[i+1]:"LaFerrariWindowsQA");Directory.CreateDirectory(output);
        Application.runInBackground=true;for(int frame=0;frame<60;frame++)yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun,"Save isolation missing");
        var car=FindFirstObjectByType<PrototypeCarController>();var collection=FindFirstObjectByType<GarageVehicleCollection>();
        Check(car!=null&&collection!=null&&collection.OwnedVehicleIds.Contains("ferrari_laferrari"),"Ferrari ownership missing");
        var selection=car.GetComponent<VillaVehicleSelection>();var lights=car.GetComponent<NeonVehicleLightingSystem>();
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);
        car.GetComponent<Rigidbody>().isKinematic=true;Check((bool)apply.Invoke(selection,new object[]{"ferrari_laferrari",false}),"Ferrari selection failed");
        car.EngineRunning=true;yield return null;yield return null;
        var model=car.transform.Find("Selected car - ferrari_laferrari");Check(model!=null,"Model missing");
        var visual=model.GetComponent<FerrariLaFerrariVisuals>();Check(visual!=null&&visual.ConnectedWheelCount==4,"Four source wheels not connected");
        lights.ResetForVehicleSelection();lights.SetControls(false,false,false,true,false);lights.RefreshLights();Check(lights.HeadlightsOn,"Headlight control failed");
        var brakes=typeof(PrototypeCarController).GetField("braking",Hidden);brakes.SetValue(car,true);lights.RefreshLights();Check(lights.BrakeLightsOn,"Brake input not reflected");brakes.SetValue(car,false);
        lights.ResetForVehicleSelection();lights.SetControls(true,false,false,false,false);lights.RefreshLights();Check(lights.LeftIndicatorOn&&!lights.RightIndicatorOn,"Indicator control failed");
        Check(NeonVehicleCalibration.TryForVehicle("ferrari_laferrari",out var profile)&&profile.forwardRatios.Length==7,"Vehicle data missing");
        var engine=car.GetComponent<LaFerrariRecordedAudio>();yield return null;
        Check(engine!=null&&engine.Ready&&engine.LoadedLayers==4&&engine.Active&&engine.DrivenRpm>0,"LaFerrari engine samples or RPM binding missing");
        car.EngineRunning=false;yield return null;yield return null;Check(!engine.Active,"Engine did not stop");
        File.WriteAllText(Path.Combine(output,"PASS.txt"),"Save-isolated Windows player: LaFerrari ownership, selection, original wheels, basic light states, seven-speed profile, four recorded engine samples and RPM/start/stop state passed. The muted automated test does not establish perceived sound quality.");
        Debug.Log("LAFERRARI WINDOWS QA PASS");Application.Quit(0);
    }
}

