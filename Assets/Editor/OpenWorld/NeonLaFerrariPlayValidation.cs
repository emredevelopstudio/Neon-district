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
public static class NeonLaFerrariPlayValidation
{
    const string Key="NeonLaFerrariPlayValidation.Running";
    static NeonLaFerrariPlayValidation(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run(){try{NeonPhase5AIsolatedPrefs.Begin(Key);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}catch(Exception e){Debug.LogError("LAFERRARI START FAIL "+e);if(SessionState.GetBool(Key,false))NeonPhase5AIsolatedPrefs.End(Key);EditorApplication.Exit(1);}}
    static void Changed(PlayModeStateChange s){if(!SessionState.GetBool(Key,false))return;if(s==PlayModeStateChange.EnteredPlayMode)new GameObject("LaFerrari validation").AddComponent<NeonLaFerrariPlayRunner>();else if(s==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);}
    public static void Finish(bool pass)=>NeonPhase5AIsolatedPrefs.Complete(Key,pass);
}
[DefaultExecutionOrder(10000)]
public sealed class NeonLaFerrariPlayRunner:MonoBehaviour
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    const string Output="Projektmaterial/LaFerrari-Staging/PlayAudit";
    PrototypeCarController driving;bool accelerate;
    void FixedUpdate(){if(accelerate&&driving!=null)typeof(PrototypeCarController).GetField("throttle",Hidden).SetValue(driving,1f);}
    static void Check(bool ok,string text){if(!ok)throw new InvalidOperationException(text);}
    IEnumerator Start(){var test=Run();while(true){bool more=false;Exception error=null;try{more=test.MoveNext();}catch(Exception e){error=e;}if(error!=null){Time.timeScale=1;Debug.LogError("LAFERRARI PLAY FAIL "+error);NeonLaFerrariPlayValidation.Finish(false);yield break;}if(!more)yield break;yield return test.Current;}}
    IEnumerator Run()
    {
        yield return null;yield return null;yield return new WaitForFixedUpdate();
        var car=FindFirstObjectByType<PrototypeCarController>();Check(car!=null,"No car");
        var selection=car.GetComponent<VillaVehicleSelection>();var lights=car.GetComponent<NeonVehicleLightingSystem>();
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);Check(selection!=null&&lights!=null&&apply!=null,"Vehicle systems missing");
        car.GetComponent<Rigidbody>().isKinematic=true;Check((bool)apply.Invoke(selection,new object[]{"ferrari_laferrari",false}),"Selection failed");car.EngineRunning=true;yield return null;yield return null;
        var model=car.transform.Find("Selected car - ferrari_laferrari");Check(model!=null,"Missing model");
        var visual=model.GetComponent<FerrariLaFerrariVisuals>();Check(visual!=null&&visual.ConnectedWheelCount==4,"Four original wheels not connected");
        lights.ResetForVehicleSelection();lights.SetControls(false,false,false,true,false);lights.RefreshLights();Check(lights.HeadlightsOn,"Headlight state");
        foreach(string name in new[]{"heads","dippedProjectors","frontIndicators","tails","brakes","reverses","rearIndicators"})
        {
            var nodes=(Renderer[])typeof(NeonVehicleLightingSystem).GetField(name,Hidden).GetValue(lights);
            for(int i=0;i<2;i++){var mesh=nodes[i]!=null?nodes[i].GetComponent<MeshFilter>()?.sharedMesh:null;Debug.Log("LAFERRARI LIGHT "+name+" "+i+" vertices="+(mesh!=null?mesh.vertexCount:0));Check(mesh!=null&&mesh.vertexCount>0,"Missing lamp "+name+" "+i);}
        }
        Directory.CreateDirectory(Output);foreach(var t in car.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
        var sun=new GameObject("Ferrari light").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.1f;sun.cullingMask=1<<30;sun.transform.rotation=Quaternion.Euler(50,-35,0);
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.28f,.28f,.28f);
        var c=new GameObject("Ferrari camera").AddComponent<Camera>();c.enabled=false;c.cullingMask=1<<30;c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=new Color(.08f,.14f,.16f);c.allowHDR=false;
        Capture(c,car.transform,"front-low.png",new Vector3(0,.2f,5),Vector3.zero,32);
        Capture(c,car.transform,"rear-tail.png",new Vector3(0,.2f,-5),Vector3.zero,32);
        var brake=typeof(PrototypeCarController).GetField("braking",Hidden);brake.SetValue(car,true);lights.RefreshLights();Check(lights.BrakeLightsOn,"Brake state");
        Capture(c,car.transform,"rear-brake.png",new Vector3(0,.2f,-5),Vector3.zero,32);brake.SetValue(car,false);
        var reverse=typeof(PrototypeCarController).GetField("displayReverse",Hidden);reverse.SetValue(car,true);lights.RefreshLights();Check(lights.ReverseLightsOn,"Reverse state");
        Capture(c,car.transform,"rear-reverse.png",new Vector3(0,.2f,-5),Vector3.zero,32);reverse.SetValue(car,false);
        lights.ResetForVehicleSelection();while(Mathf.Repeat(Time.time,2f/3f)>=1f/3f)yield return null;
        lights.SetControls(true,false,false,false,false);lights.RefreshLights();Check(lights.LeftIndicatorOn,"Indicator state");
        Capture(c,car.transform,"rear-indicator.png",new Vector3(0,.2f,-5),Vector3.zero,32);
        Capture(c,car.transform,"front-indicator.png",new Vector3(0,.2f,5),Vector3.zero,32);
        Capture(c,car.transform,"cockpit.png",new Vector3(-.34f,.15f,-.14f),new Vector3(-.34f,.12f,1.5f),65);
        var body=car.GetComponent<Rigidbody>();body.isKinematic=false;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.position=new Vector3(0,.8f,200);body.rotation=Quaternion.identity;Physics.SyncTransforms();car.ClearDriverInput();car.EngineRunning=true;
        var engine=car.GetComponent<LaFerrariRecordedAudio>();yield return null;
        Check(engine!=null&&engine.Ready&&engine.LoadedLayers==4&&engine.Active,"Four recorded audio layers not ready");
        driving=car;Time.timeScale=4;yield return new WaitForSeconds(3);
        int grounded=0;float ground=0;
        foreach(var wheel in car.wheels)if(wheel.collider.GetGroundHit(out WheelHit hit)){grounded++;ground+=hit.point.y;}
        if(grounded>0)ground/=grounded;
        Renderer bodyMesh=null;foreach(var r in model.GetComponentsInChildren<Renderer>())if(r.sharedMaterial!=null&&r.sharedMaterial.name=="Body"){bodyMesh=r;break;}
        Check(bodyMesh!=null,"Body surface not found");
        float clearance=bodyMesh.bounds.min.y-ground;
        Debug.Log("LAFERRARI RIDE grounded="+grounded+" ground="+ground+" bodyBottom="+bodyMesh.bounds.min.y+" clearance="+clearance);
        Check(grounded>=2&&clearance>.04f&&clearance<.16f,"Low body ground clearance out of range");
        c.cullingMask=-1;Capture(c,car.transform,"side-road.png",new Vector3(6,.25f,0),new Vector3(0,-.15f,0),35);c.cullingMask=1<<30;
        accelerate=true;yield return new WaitForSeconds(7);accelerate=false;
        Debug.Log("LAFERRARI DRIVE speed="+car.SpeedKmh);Check(car.SpeedKmh>10,"Car did not accelerate on test road");Time.timeScale=1;
        Debug.Log("LAFERRARI PLAY PASS");NeonLaFerrariPlayValidation.Finish(true);
    }
    static void Capture(Camera c,Transform t,string name,Vector3 eye,Vector3 target,float fov){c.fieldOfView=fov;c.nearClipPlane=.015f;c.transform.position=t.TransformPoint(eye);c.transform.LookAt(t.TransformPoint(target));var rt=new RenderTexture(1280,720,24);c.targetTexture=rt;c.Render();RenderTexture.active=rt;var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(Output,name),tex.EncodeToPNG());RenderTexture.active=null;c.targetTexture=null;Destroy(tex);Destroy(rt);}
}
#endif
