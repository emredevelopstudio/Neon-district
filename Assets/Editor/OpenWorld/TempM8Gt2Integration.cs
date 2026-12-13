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
public static class TempM8Gt2Integration
{
    const string Key="TempM8Gt2Integration.active";
    static TempM8Gt2Integration(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run(){NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);SessionState.SetBool(Key,true);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}
    static void Changed(PlayModeStateChange s){if(s==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool(Key,false))new GameObject("TEMP new vehicle integration").AddComponent<TempM8Gt2Runner>();}
    public static void Finish(bool ok,string detail){Debug.Log("M8 GT2 INTEGRATION "+(ok?"PASS ":"FAIL ")+detail);SessionState.SetBool(Key,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();EditorApplication.Exit(ok?0:1);}
}
public sealed class TempM8Gt2Runner : MonoBehaviour
{
    const BindingFlags Priv=BindingFlags.Instance|BindingFlags.NonPublic;
    IEnumerator Start()
    {
        yield return null;yield return new WaitForFixedUpdate();
        var car=FindFirstObjectByType<PrototypeCarController>();var select=FindFirstObjectByType<VillaVehicleSelection>();
        if(car==null||select==null){TempM8Gt2Integration.Finish(false,"missing scene");yield break;}
        foreach(var n in FindObjectsByType<NeonNaturePresentation>(FindObjectsSortMode.None))Destroy(n.gameObject);
        foreach(var n in FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None))Destroy(n.gameObject);
        yield return null;
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Priv);
        var body=car.GetComponent<Rigidbody>();body.isKinematic=true;car.enabled=false;car.EngineRunning=true;
        var sun=new GameObject("TEMP vehicle sun").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.2f;sun.cullingMask=1<<30;sun.transform.rotation=Quaternion.Euler(50,-35,0);
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.26f,.26f,.26f);
        var camera=new GameObject("TEMP vehicle camera").AddComponent<Camera>();camera.enabled=false;camera.cullingMask=1<<30;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.06f,.5f,.35f);camera.allowHDR=false;
        string dir=Path.Combine("Projektmaterial","NeueFahrzeuge","Integration-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(dir);
        foreach(string id in new[]{"bmw_m8_f92","porsche_911_gt2_rs"})
        {
            typeof(PrototypeCarController).GetField("currentSteeringAngle",Priv).SetValue(car,0f);
            if(!(bool)apply.Invoke(select,new object[]{id,false})){TempM8Gt2Integration.Finish(false,"selection "+id);yield break;}
            yield return null;yield return null;
            var selected=car.transform.Find("Selected car - "+id);var visual=selected!=null?selected.GetComponent<M8Gt2VehicleVisuals>():null;
            if(visual==null||visual.ConnectedWheelCount!=4||!visual.SteeringConnected){TempM8Gt2Integration.Finish(false,"wheel/steering "+id+" wheels="+(visual!=null?visual.ConnectedWheelCount:-1)+" steering="+(visual!=null&&visual.SteeringConnected));yield break;}
            var dashboard=selected.GetComponent<M8Gt2Dashboard>();if(dashboard==null||!dashboard.Ready){TempM8Gt2Integration.Finish(false,"dashboard "+id);yield break;}
            typeof(PrototypeCarController).GetField("engineRpm",Priv).SetValue(car,4000f);
            typeof(M8Gt2Dashboard).GetMethod("UpdateReadings",Priv).Invoke(dashboard,null);
            if(Mathf.Abs(dashboard.DisplayRpm-4000)>100){TempM8Gt2Integration.Finish(false,"dashboard rpm "+id);yield break;}
            foreach(var t in car.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
            var follow=FindFirstObjectByType<PrototypeFollowCamera>();
            Capture(camera,car.transform,dir,id+"-front",new Vector3(3,1.4f,7),new Vector3(0,0,0),36);
            Capture(camera,car.transform,dir,id+"-rear",new Vector3(-3,1.2f,-7),new Vector3(0,0,0),36);
            Capture(camera,car.transform,dir,id+"-cockpit",follow.DriverEyeLocal,follow.DriverEyeLocal+new Vector3(0,-.08f,1),65);
            var lighting=car.GetComponent<NeonVehicleLightingSystem>();var rig=car.transform.Find("Vehicle lights");
            foreach(string side in new[]{"Left ","Right "})foreach(string part in new[]{"headlamp","tail","brake","reverse","front indicator","rear indicator"})
            {
                var node=rig!=null?rig.Find(side+part):null;var mesh=node!=null?node.GetComponent<MeshFilter>():null;
                if(mesh==null||mesh.sharedMesh==null||mesh.sharedMesh.vertexCount==0){TempM8Gt2Integration.Finish(false,"missing light geometry "+id+" "+side+part);yield break;}
            }
            lighting.SetControls(false,false,false,true,false);lighting.RefreshLights();
            Capture(camera,car.transform,dir,id+"-lights-front",new Vector3(0,.5f,5),Vector3.zero,36);
            Capture(camera,car.transform,dir,id+"-lights-rear",new Vector3(0,.5f,-5),Vector3.zero,36);
            lighting.ResetForVehicleSelection();
            var angle=typeof(PrototypeCarController).GetField("currentSteeringAngle",Priv);angle.SetValue(car,20f);
            var update=typeof(M8Gt2VehicleVisuals).GetMethod("LateUpdate",Priv);for(int i=0;i<15;i++)update.Invoke(visual,null);
            var steering=selected.Find("New car cockpit steering pivot");if(steering==null||Quaternion.Angle(steering.localRotation,Quaternion.identity)<1f){TempM8Gt2Integration.Finish(false,"steering animation "+id);yield break;}
            Capture(camera,car.transform,dir,id+"-cockpit-steering",follow.DriverEyeLocal,follow.DriverEyeLocal+new Vector3(0,-.08f,1),65);
            float deadline=Time.realtimeSinceStartup+20f;
            while(Time.realtimeSinceStartup<deadline)
            {
                bool ready=id=="bmw_m8_f92" ? car.GetComponent<M8S63FmodEngine>()?.PlaybackReady==true : car.GetComponent<PorscheGabeFmodEngine>()?.PlaybackReady==true;
                if(ready)break;yield return null;
            }
            bool sound=id=="bmw_m8_f92" ? car.GetComponent<M8S63FmodEngine>()?.PlaybackReady==true : car.GetComponent<PorscheGabeFmodEngine>()?.PlaybackReady==true;
            if(!sound){TempM8Gt2Integration.Finish(false,"sound "+id);yield break;}
            var engine=(object)(id=="bmw_m8_f92" ? (object)car.GetComponent<M8S63FmodEngine>() : car.GetComponent<PorscheGabeFmodEngine>());
            typeof(PrototypeCarController).GetField("engineRpm",Priv).SetValue(car,4200f);typeof(PrototypeCarController).GetField("throttle",Priv).SetValue(car,.35f);
            engine.GetType().GetMethod("LateUpdate",Priv).Invoke(engine,null);
            var soundEvent=(FMOD.Studio.EventInstance)engine.GetType().GetField("outside",Priv).GetValue(engine);
            if(soundEvent.getParameterByName("rpms",out float testRpm)!=FMOD.RESULT.OK||soundEvent.getParameterByName("throttle",out float testThrottle)!=FMOD.RESULT.OK||Mathf.Abs(testRpm-4200f)>5f||Mathf.Abs(testThrottle-.35f)>.03f)
            {TempM8Gt2Integration.Finish(false,"sound telemetry "+id);yield break;}
            Debug.Log("NEW VEHICLE PASS "+id);
        }
        TempM8Gt2Integration.Finish(true,dir);
    }
    static void Capture(Camera camera,Transform car,string dir,string name,Vector3 eye,Vector3 look,float fov)
    {
        camera.transform.position=car.TransformPoint(eye);camera.transform.LookAt(car.TransformPoint(look));camera.fieldOfView=fov;
        var rt=new RenderTexture(1280,720,24);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(dir,name+".png"),tex.EncodeToPNG());RenderTexture.active=null;camera.targetTexture=null;Destroy(tex);Destroy(rt);
    }
}
#endif
