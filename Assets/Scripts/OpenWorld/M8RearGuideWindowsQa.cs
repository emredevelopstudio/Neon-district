using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;

// Opt-in, save-protected inspection of the existing M8 in an actual player.
public sealed class M8RearGuideWindowsQa : MonoBehaviour
{
    const string Flag="-neon-m8-rearguide-qa";
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor)return;
        var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,Flag);
        if(i<0||i+1>=args.Length)return;
        new GameObject("M8 rear opt-in Windows visual check").AddComponent<M8RearGuideWindowsQa>().output=args[i+1];
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);Application.runInBackground=true;
        var run=Run();
        while(true)
        {
            bool more;object value=null;Exception error=null;
            try{more=run.MoveNext();if(more)value=run.Current;}catch(Exception e){more=false;error=e;}
            if(error!=null){File.WriteAllText(Path.Combine(output,"result.txt"),"FAIL "+error);Debug.LogError("M8 REAR WINDOWS QA FAIL "+error);Application.Quit(1);yield break;}
            if(!more){File.WriteAllText(Path.Combine(output,"result.txt"),"PASS: save-protected Windows player, static views and vehicle switching; no manual drive.");Debug.Log("M8 REAR WINDOWS QA PASS");Application.Quit(0);yield break;}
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
        Require((bool)apply.Invoke(selection,new object[]{"bmw_m8_f92",false}),"M8 selection failed");
        yield return null;yield return null;
        var holder=car.transform.Find("Selected car - bmw_m8_f92");var adapter=holder!=null?holder.GetComponent<M8OriginalAppearance>():null;
        var visual=holder!=null?holder.GetComponent<M8Gt2VehicleVisuals>():null;
        var rear=holder!=null?holder.GetComponent<M8RearGuideAppearance>():null;
        Require(rear!=null&&rear.Applied,"M8 original rear guides missing");
        var wheels=visual!=null?typeof(M8Gt2VehicleVisuals).GetField("wheels",Private).GetValue(visual) as System.Collections.ICollection:null;
        Require(adapter!=null&&visual!=null&&wheels!=null&&wheels.Count==4,"M8 appearance or wheel binding missing");
        bool glass=false,paint=false,carbon=false;foreach(var r in holder.GetComponentsInChildren<Renderer>(true))foreach(var m in r.sharedMaterials)if(m!=null){if(m.name=="glass"&&m.HasProperty("_Smoothness"))glass|=Mathf.Abs(m.GetFloat("_Smoothness")-.68f)<.001f;if(m.name.Contains("2020Paint_Material")&&m.HasProperty("roughnessFactor"))paint|=Mathf.Abs(m.GetFloat("roughnessFactor")-.22f)<.001f;if(m.name.Contains("2020Carbon1_Material")&&m.HasProperty("roughnessFactor"))carbon|=Mathf.Abs(m.GetFloat("roughnessFactor")-.40f)<.001f;}
        Require(glass&&paint&&carbon,"M8 material settings missing");
        body.linearVelocity=body.angularVelocity=Vector3.zero;body.isKinematic=true;car.enabled=true;car.EngineRunning=true;
        Vector3 position=new Vector3(3.5f,NeonOpenWorldRoads.RoadHeight+.82f,100f);body.position=position;body.rotation=Quaternion.identity;car.transform.SetPositionAndRotation(position,Quaternion.identity);Physics.SyncTransforms();
        var city=FindFirstObjectByType<NeonCityLighting>();if(city!=null)city.SetNight(false);
        yield return NeonWorldLoading.Prepare(position);Require(NeonWorldLoading.Succeeded,"world preparation failed");
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();Require(follow!=null,"camera missing");follow.SetVehicleCockpit("bmw_m8_f92");follow.enabled=false;
        var camera=follow.GetComponent<Camera>();Require(camera!=null,"camera component missing");camera.enabled=true;camera.targetTexture=null;
        var hud=car.GetComponent<PrototypeDrivingHUD>();if(hud!=null)hud.enabled=false;
        var brake=typeof(PrototypeCarController).GetField("braking",Private);var reverse=typeof(PrototypeCarController).GetField("displayReverse",Private);
        Require(brake!=null&&reverse!=null,"vehicle lights telemetry missing");
        foreach(string state in new[]{"aus","licht","bremse","rueckwaerts"})
        {
            lighting.ResetForVehicleSelection();brake.SetValue(car,false);reverse.SetValue(car,false);
            if(state!="aus")lighting.SetControls(false,false,false,true,false);
            if(state=="bremse")brake.SetValue(car,true);if(state=="rueckwaerts")reverse.SetValue(car,true);
            lighting.RefreshLights();typeof(M8RearGuideAppearance).GetMethod("LateUpdate",Private).Invoke(rear,null);typeof(M8Gt2VehicleVisuals).GetMethod("LateUpdate",Private).Invoke(visual,null);
            var guide=(Material)typeof(M8RearGuideAppearance).GetField("guide",Private).GetValue(rear);float emission=guide.GetColor("_EmissionColor").r;
            Require(state=="aus"?emission<.001f:state=="bremse"?emission>.7f:emission>.2f,"rear state "+state+" emission="+emission);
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
        Require((bool)apply.Invoke(selection,new object[]{"bmw_m8_f92",false}),"switch back failed");yield return null;
        var next=car.transform.Find("Selected car - bmw_m8_f92");Require(next!=null&&next.GetComponent<M8RearGuideAppearance>()!=null&&next.GetComponent<M8RearGuideAppearance>().Applied,"wheel reconnect failed");
    }
    void Save(string name)
    {
        var pixels=ScreenCapture.CaptureScreenshotAsTexture();Require(pixels!=null&&pixels.width==1920&&pixels.height==1080,"framebuffer size");
        File.WriteAllBytes(Path.Combine(output,name),pixels.EncodeToPNG());Destroy(pixels);
    }
}
