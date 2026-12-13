using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;

// Opt-in, save-protected inspection of the supplied M5 in an actual player.
public sealed class M5OutpistonWindowsQa : MonoBehaviour
{
    const string Flag="-neon-m5-outpiston-qa";
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor)return;
        var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,Flag);
        if(i<0||i+1>=args.Length)return;
        new GameObject("M5 opt-in Windows visual check").AddComponent<M5OutpistonWindowsQa>().output=args[i+1];
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);Application.runInBackground=true;
        var run=Run();
        while(true)
        {
            bool more;object value=null;Exception error=null;
            try{more=run.MoveNext();if(more)value=run.Current;}catch(Exception e){more=false;error=e;}
            if(error!=null){File.WriteAllText(Path.Combine(output,"result.txt"),"FAIL "+error);Debug.LogError("M5 WINDOWS QA FAIL "+error);Application.Quit(1);yield break;}
            if(!more){File.WriteAllText(Path.Combine(output,"result.txt"),"PASS: save-protected Windows player, static views and vehicle switching; no manual drive.");Debug.Log("M5 WINDOWS QA PASS");Application.Quit(0);yield break;}
            yield return value;
        }
    }
    static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    IEnumerator Run()
    {
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
        for(int i=0;i<50;i++)yield return null;
        Require(NeonSaveSystem.IsDiagnosticRun,"save protection missing");
        var car=FindFirstObjectByType<PrototypeCarController>();Require(car!=null,"car missing");
        var selection=car.GetComponent<VillaVehicleSelection>();var lighting=car.GetComponent<NeonVehicleLightingSystem>();var body=car.GetComponent<Rigidbody>();
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private);
        Require(selection!=null&&lighting!=null&&body!=null&&apply!=null,"vehicle systems missing");
        var pause=FindFirstObjectByType<NeonPauseMenu>();if(pause!=null&&NeonPauseMenu.IsPaused)typeof(NeonPauseMenu).GetMethod("Resume",Private).Invoke(pause,null);
        Require((bool)apply.Invoke(selection,new object[]{"bmw_m5_f90",false}),"M5 selection failed");
        yield return null;yield return null;
        var holder=car.transform.Find("Selected car - bmw_m5_f90");var adapter=holder!=null?holder.GetComponent<M5OutpistonVisuals>():null;
        Require(adapter!=null&&adapter.ConnectedWheelCount==4&&adapter.SteeringConnected&&adapter.LampCount==10,"model adapters unavailable");
        for(int wheel=0;wheel<4;wheel++)
        {
            var pivot=holder.Find("M5 original wheel steer "+wheel);
            Require(pivot!=null,"M5 wheel pivot missing "+wheel);
            Vector3 center=car.transform.InverseTransformPoint(pivot.position);
            float expectedZ=car.wheels[wheel].steering?1.6075f:-1.3675f;
            Require(Mathf.Abs(center.z-expectedZ)<.012f&&Mathf.Abs(Mathf.Abs(center.x)-.81174f)<.012f,
                "M5 axle offset from original wheel arch "+wheel+" "+center.ToString("F4"));
        }
        body.linearVelocity=body.angularVelocity=Vector3.zero;body.isKinematic=true;car.enabled=true;car.EngineRunning=true;
        Vector3 position=new Vector3(3.5f,NeonOpenWorldRoads.RoadHeight+.82f,100f);body.position=position;body.rotation=Quaternion.identity;car.transform.SetPositionAndRotation(position,Quaternion.identity);Physics.SyncTransforms();
        var city=FindFirstObjectByType<NeonCityLighting>();if(city!=null)city.SetNight(false);
        yield return NeonWorldLoading.Prepare(position);Require(NeonWorldLoading.Succeeded,"world preparation failed");
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();Require(follow!=null,"camera missing");follow.SetVehicleCockpit("bmw_m5_f90");follow.enabled=false;
        var camera=follow.GetComponent<Camera>();Require(camera!=null,"camera component missing");camera.enabled=true;camera.targetTexture=null;
        var hud=car.GetComponent<PrototypeDrivingHUD>();if(hud!=null)hud.enabled=false;
        var brake=typeof(PrototypeCarController).GetField("braking",Private);var reverse=typeof(PrototypeCarController).GetField("displayReverse",Private);
        Require(brake!=null&&reverse!=null,"vehicle lights telemetry missing");
        foreach(string state in new[]{"aus","licht","bremse","rueckwaerts"})
        {
            lighting.ResetForVehicleSelection();brake.SetValue(car,false);reverse.SetValue(car,false);
            if(state!="aus")lighting.SetControls(false,false,false,true,false);
            if(state=="bremse")brake.SetValue(car,true);if(state=="rueckwaerts")reverse.SetValue(car,true);
            lighting.RefreshLights();typeof(M5OutpistonVisuals).GetMethod("LateUpdate",Private).Invoke(adapter,null);
            camera.fieldOfView=38;camera.transform.SetPositionAndRotation(position+new Vector3(-3f,1f,-7f),Quaternion.LookRotation(position+new Vector3(0,.1f,0)-(position+new Vector3(-3f,1f,-7f))));
            yield return new WaitForEndOfFrame();Save(state+"-heck.png");
            if(state=="licht")
            {
                var front=position+new Vector3(3f,1f,7f);
                camera.transform.SetPositionAndRotation(front,Quaternion.LookRotation(position+new Vector3(0,.1f,0)-front));
                yield return new WaitForEndOfFrame();Save("licht-front.png");
            }
        }
        camera.fieldOfView=65;camera.transform.SetPositionAndRotation(car.transform.TransformPoint(follow.DriverEyeLocal),car.transform.rotation*Quaternion.Euler(3,0,0));
        yield return new WaitForEndOfFrame();Save("cockpit.png");
        Require((bool)apply.Invoke(selection,new object[]{"bmw_m4_g82",false}),"switch away failed");yield return null;
        Require((bool)apply.Invoke(selection,new object[]{"bmw_m5_f90",false}),"switch back failed");yield return null;
        var next=car.transform.Find("Selected car - bmw_m5_f90");Require(next!=null&&next.GetComponent<M5OutpistonVisuals>().ConnectedWheelCount==4,"wheel reconnect failed");
    }
    void Save(string name)
    {
        var pixels=ScreenCapture.CaptureScreenshotAsTexture();Require(pixels!=null&&pixels.width==1920&&pixels.height==1080,"framebuffer size");
        File.WriteAllBytes(Path.Combine(output,name),pixels.EncodeToPNG());Destroy(pixels);
    }
}
