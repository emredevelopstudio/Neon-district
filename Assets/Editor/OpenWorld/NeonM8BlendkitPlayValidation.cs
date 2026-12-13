#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

[InitializeOnLoad]
public static class NeonM8BlendkitPlayValidation
{
    const string Key="NeonM8BlendkitPlayValidation.Running";
    static NeonM8BlendkitPlayValidation(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run()
    {
        try { NeonPhase5AIsolatedPrefs.Begin(Key); EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single); EditorApplication.isPlaying=true; }
        catch(Exception e){Debug.LogError("M8 BLENDKIT TEST START FAIL " + e);if(SessionState.GetBool(Key,false))NeonPhase5AIsolatedPrefs.End(Key);EditorApplication.Exit(1);}
    }
    static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("M8 Blendkit validation").AddComponent<NeonM8BlendkitPlayRunner>();
        else if(state==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    public static void Finish(bool pass)=>NeonPhase5AIsolatedPrefs.Complete(Key,pass);
}
[DefaultExecutionOrder(10000)]
public sealed class NeonM8BlendkitPlayRunner:MonoBehaviour
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    const string Output="Projektmaterial/M8BlendkitUmbau/PlayAudit";
    PrototypeCarController drivingCar;
    bool accelerate;
    void FixedUpdate()
    {
        if (accelerate && drivingCar != null)
            typeof(PrototypeCarController).GetField("throttle",Hidden).SetValue(drivingCar,1f);
    }
    static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    IEnumerator Start()
    {
        var test=Run();while(true){bool more=false;Exception error=null;try{more=test.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Time.timeScale=1f;Debug.LogError("M8 BLENDKIT PLAY FAIL " + error);NeonM8BlendkitPlayValidation.Finish(false);yield break;}
            if(!more)yield break;yield return test.Current;}
    }
    IEnumerator Run()
    {
        yield return null;yield return null;yield return new WaitForFixedUpdate();
        var car=FindFirstObjectByType<PrototypeCarController>();Check(car!=null,"Car missing");
        var selection=car.GetComponent<VillaVehicleSelection>();var lighting=car.GetComponent<NeonVehicleLightingSystem>();
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);Check(selection!=null&&lighting!=null&&apply!=null,"Vehicle systems missing");
        car.GetComponent<Rigidbody>().isKinematic=true;
        Check((bool)apply.Invoke(selection,new object[]{"bmw_m8_f92",false}),"M8 selection failed");car.EngineRunning=true;yield return null;yield return null;
        var model=car.transform.Find("Selected car - bmw_m8_f92");Check(model!=null&&model.Find("M8 F92 donor interior")!=null,"New M8 cabin not attached");
        var visuals=model.GetComponent<M8Gt2VehicleVisuals>();Check(visuals!=null&&visuals.ConnectedWheelCount==4&&visuals.SteeringConnected,"Wheels or steering not bound");
        var steering=(Transform)typeof(M8Gt2VehicleVisuals).GetField("steering",Hidden).GetValue(visuals);
        var steerField=typeof(PrototypeCarController).GetField("currentSteeringAngle",Hidden);steerField.SetValue(car,18f);
        var updateVisuals=typeof(M8Gt2VehicleVisuals).GetMethod("LateUpdate",Hidden);
        for(int i=0;i<60;i++)updateVisuals.Invoke(visuals,null);
        Check(steering!=null&&Quaternion.Angle(steering.localRotation,Quaternion.identity)>5f,"Steering wheel did not rotate");steerField.SetValue(car,0f);
        var guide=model.GetComponent<M8RearGuideAppearance>();Check(guide!=null&&guide.Applied,"Rear light tubes not bound");
        Check(model.GetComponent<M8Gt2Dashboard>()?.Ready==true&&model.GetComponent<M8CockpitDisplay>()?.Ready==true,"Cockpit displays missing");
        var controls=model.GetComponent<NeonTwoCarCockpitControls>();var screen=model.GetComponent<M8CockpitDisplay>();
        Check(controls!=null&&controls.Perform(NeonTwoCarCockpitControls.Control.Display)&&screen.Page==1,"Cockpit display control failed");
        Check(controls.Perform(NeonTwoCarCockpitControls.Control.Display)&&screen.Page==0,"Cockpit display return failed");
        var tuning=car.GetComponent<NeonTuningProfile>();Check(tuning!=null&&tuning.VehicleId=="bmw_m8_f92"&&tuning.Available(10),"M8 paint tuning unavailable");
        tuning.BeginPreview();tuning.SetPreviewLevel(10,1);Check(tuning.GetLevel(10)==1,"M8 paint preview failed");
        bool bluePaint=false;foreach(var renderer in model.GetComponentsInChildren<Renderer>())foreach(var material in renderer.sharedMaterials)
            if(material!=null&&material.name.StartsWith("Black Carpaint",StringComparison.OrdinalIgnoreCase)&&material.HasProperty("baseColorFactor"))bluePaint|=material.GetColor("baseColorFactor").b>.7f;
        Check(bluePaint,"M8 paint preview did not change the body material");tuning.Cancel();
        var engine=car.GetComponent<M8S63FmodEngine>();float until=Time.realtimeSinceStartup+25;
        while(engine!=null&&!engine.PlaybackReady&&Time.realtimeSinceStartup<until)yield return null;
        Check(engine!=null&&engine.PlaybackReady,"M8 engine events not playing");
        lighting.ResetForVehicleSelection();lighting.SetControls(false,false,false,true,false);lighting.RefreshLights();
        typeof(M8RearGuideAppearance).GetMethod("LateUpdate",Hidden).Invoke(guide,null);
        foreach(string name in new[]{"heads","dippedProjectors","highProjectors","frontIndicators","rearIndicators","reverses"})
        {
            var field=typeof(NeonVehicleLightingSystem).GetField(name,Hidden);Check(field!=null,"Missing " + name);
            var nodes=(Renderer[])field.GetValue(lighting);
            for(int i=0;i<2;i++)
            {
                var mesh=nodes[i]!=null?nodes[i].GetComponent<MeshFilter>()?.sharedMesh:null;
                Debug.Log("M8 BLENDKIT LENS " + name + " " + i + " vertices=" + (mesh!=null?mesh.vertexCount:0));
                Check(mesh!=null&&mesh.vertexCount>0,"Empty light geometry " + name + " side " + i);
            }
        }
        Directory.CreateDirectory(Output);
        foreach(var t in car.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
        var sun=new GameObject("M8 test light").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.1f;sun.cullingMask=1<<30;sun.transform.rotation=Quaternion.Euler(50,-35,0);
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.28f,.28f,.28f);
        var camera=new GameObject("M8 test camera").AddComponent<Camera>();camera.enabled=false;camera.cullingMask=1<<30;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.08f,.14f,.16f);camera.allowHDR=false;
        Capture(camera,car.transform,"front-low.png",new Vector3(0,.55f,5),Vector3.zero,32);
        Capture(camera,car.transform,"rear-tail.png",new Vector3(0,.55f,-5),Vector3.zero,32);
        var braking=typeof(PrototypeCarController).GetField("braking",Hidden);braking.SetValue(car,true);lighting.RefreshLights();typeof(M8RearGuideAppearance).GetMethod("LateUpdate",Hidden).Invoke(guide,null);Check(lighting.BrakeLightsOn,"Brake state failed");
        Capture(camera,car.transform,"rear-brake.png",new Vector3(0,.55f,-5),Vector3.zero,32);braking.SetValue(car,false);
        var reverse=typeof(PrototypeCarController).GetField("displayReverse",Hidden);reverse.SetValue(car,true);lighting.RefreshLights();typeof(M8RearGuideAppearance).GetMethod("LateUpdate",Hidden).Invoke(guide,null);Check(lighting.ReverseLightsOn,"Reverse state failed");
        Capture(camera,car.transform,"rear-reverse.png",new Vector3(0,.55f,-5),Vector3.zero,32);reverse.SetValue(car,false);
        lighting.ResetForVehicleSelection();lighting.SetControls(false,false,false,false,true);lighting.RefreshLights();Check(lighting.HighBeamOn,"High beam state failed");
        Capture(camera,car.transform,"front-high.png",new Vector3(0,.55f,5),Vector3.zero,32);
        lighting.ResetForVehicleSelection();while(Mathf.Repeat(Time.time,2f/3f)>=1f/3f)yield return null;
        lighting.SetControls(true,false,false,false,false);lighting.RefreshLights();Check(lighting.LeftIndicatorOn&&!lighting.RightIndicatorOn,"Left indicator state failed");
        Capture(camera,car.transform,"front-left-indicator.png",new Vector3(0,.55f,5),Vector3.zero,32);
        Capture(camera,car.transform,"rear-left-indicator.png",new Vector3(0,.55f,-5),Vector3.zero,32);
        Capture(camera,car.transform,"cockpit.png",new Vector3(-.36f,.35f,-.23f),new Vector3(-.36f,.26f,1.5f),65);
        // Exercise the existing calibrated drivetrain on the same test road
        // used by the project's physics validation; don't change its setup.
        var body=car.GetComponent<Rigidbody>();body.isKinematic=false;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
        body.position=new Vector3(0f,.8f,200f);body.rotation=Quaternion.identity;Physics.SyncTransforms();car.ClearDriverInput();car.EngineRunning=true;
        drivingCar=car;Time.timeScale=4f;yield return new WaitForSeconds(3f);accelerate=true;yield return new WaitForSeconds(7f);accelerate=false;
        var dashboard=model.GetComponent<M8Gt2Dashboard>();
        Debug.Log("M8 BLENDKIT DRIVE speed="+car.SpeedKmh+" km/h, dashboard="+dashboard.DisplaySpeed+" rpm="+dashboard.DisplayRpm);
        Check(car.SpeedKmh>10f,"M8 did not accelerate on test road");
        Check(dashboard.DisplaySpeed>10&&dashboard.DisplayRpm>1000,"Dashboard did not follow driving telemetry");Time.timeScale=1f;
        car.EngineRunning=false;yield return null;yield return null;Check(!engine.PlaybackReady,"Engine did not stop");
        Debug.Log("M8 BLENDKIT PLAY PASS: wheel binding, original steering, screens, lights and engine start/stop");NeonM8BlendkitPlayValidation.Finish(true);
    }
    static void Capture(Camera c,Transform target,string name,Vector3 eye,Vector3 look,float fov)
    {
        c.fieldOfView=fov;c.nearClipPlane=.015f;c.transform.position=target.TransformPoint(eye);c.transform.LookAt(target.TransformPoint(look));
        var rt=new RenderTexture(1280,720,24);c.targetTexture=rt;c.Render();RenderTexture.active=rt;var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);
        tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(Output,name),tex.EncodeToPNG());
        RenderTexture.active=null;c.targetTexture=null;Destroy(tex);Destroy(rt);
    }
}
#endif
