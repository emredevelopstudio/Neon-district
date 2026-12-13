#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Isolated visual/state regression: no user preferences are read or written.
// Images represent controlled rendering, not a substitute for in-game review.
[InitializeOnLoad]
public static class NeonM8Gt2LightingValidation
{
    const string Key="NeonM8Gt2LightingValidation.Running";
    static NeonM8Gt2LightingValidation(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run()
    {
        try{NeonPhase5AIsolatedPrefs.Begin(Key);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}
        catch(Exception e){Debug.LogError("M8 GT2 LIGHTS NOT STARTED: "+e);if(SessionState.GetBool(Key,false))NeonPhase5AIsolatedPrefs.End(Key);if(Application.isBatchMode)EditorApplication.Exit(1);}
    }
    static void Changed(PlayModeStateChange s)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(s==PlayModeStateChange.EnteredPlayMode)new GameObject("M8 GT2 lighting validation").AddComponent<NeonM8Gt2LightingValidationRunner>();
        else if(s==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    public static void Finish(bool success){NeonPhase5AIsolatedPrefs.Complete(Key,success);}
}

public sealed class NeonM8Gt2LightingValidationRunner : MonoBehaviour
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly FieldInfo Braking=typeof(PrototypeCarController).GetField("braking",Hidden);
    static readonly FieldInfo Handbraking=typeof(PrototypeCarController).GetField("handbraking",Hidden);
    static readonly FieldInfo Reverse=typeof(PrototypeCarController).GetField("displayReverse",Hidden);
    static readonly FieldInfo Throttle=typeof(PrototypeCarController).GetField("throttle",Hidden);
    static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    IEnumerator Start()
    {
        var test=RunTest();while(true){bool more=false;Exception failure=null;try{more=test.MoveNext();}catch(Exception e){failure=e;}
            if(failure!=null){Debug.LogError("M8 GT2 LIGHTS FAIL: "+failure);NeonM8Gt2LightingValidation.Finish(false);yield break;}
            if(!more)yield break;yield return test.Current;}
    }
    IEnumerator RunTest()
    {
        yield return null;yield return null;yield return new WaitForFixedUpdate();
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false),"preferences are not isolated");
        var car=FindFirstObjectByType<PrototypeCarController>();
        Check(car!=null&&Braking!=null&&Handbraking!=null&&Reverse!=null&&Throttle!=null,"car/telemetry missing");
        var selection=car.GetComponent<VillaVehicleSelection>();var lighting=car.GetComponent<NeonVehicleLightingSystem>();var body=car.GetComponent<Rigidbody>();
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);
        Check(selection!=null&&lighting!=null&&body!=null&&apply!=null,"light rig/selection missing");
        body.isKinematic=true;car.EngineRunning=true;
        var sun=new GameObject("Lighting validation sunlight").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=.9f;sun.cullingMask=1<<30;sun.transform.rotation=Quaternion.Euler(50,-35,0);
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.22f,.22f,.22f);
        var camera=new GameObject("Lighting validation camera").AddComponent<Camera>();camera.enabled=false;camera.cullingMask=1<<30;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.06f,.25f,.20f);camera.allowHDR=false;
        string dir=Path.Combine("Projektmaterial","M8-GT2-Lichtpruefung",DateTime.Now.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(dir);
        foreach(string id in new[]{"bmw_m8_f92","porsche_911_gt2_rs"})
        {
            Check((bool)apply.Invoke(selection,new object[]{id,false}),"selection "+id);yield return null;
            Check(car.transform.Find("Selected car - "+id)!=null,"selected visual "+id);
            foreach(var t in car.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
            // Set every state explicitly and capture it in the same frame, so
            // normal Update cannot overwrite synthetic brake/reverse inputs.
            foreach(string state in new[]{"aus","tagfahrlicht","abblendlicht","fernlicht","bremslicht","rueckfahrlicht","blinker-links","blinker-rechts","warnblinker"})
            {
                if(state.StartsWith("blinker")||state=="warnblinker")
                    while(Mathf.Repeat(Time.time,2f/3f)>=1f/3f)yield return null;
                car.enabled=true;car.EngineRunning=state!="aus";
                Braking.SetValue(car,false);Handbraking.SetValue(car,false);Reverse.SetValue(car,false);Throttle.SetValue(car,0f);
                lighting.ResetForVehicleSelection();
                if(state=="abblendlicht"||state=="bremslicht"||state=="rueckfahrlicht")lighting.SetControls(false,false,false,true,false);
                if(state=="fernlicht")lighting.SetControls(false,false,false,false,true);
                if(state=="bremslicht")Braking.SetValue(car,true);
                if(state=="rueckfahrlicht")Reverse.SetValue(car,true);
                if(state=="blinker-links")lighting.SetControls(true,false,false,false,false);
                if(state=="blinker-rechts")lighting.SetControls(false,true,false,false,false);
                if(state=="warnblinker")lighting.SetControls(false,false,true,false,false);
                lighting.RefreshLights();
                Transform rig=car.transform.Find("Vehicle lights");Check(rig!=null,id+" light rig missing");
                if(id=="porsche_911_gt2_rs")
                {
                    var center=rig.Find("Center brake");
                    Check(center!=null&&center.GetComponent<MeshFilter>()?.sharedMesh!=null&&center.GetComponent<MeshFilter>().sharedMesh.vertexCount>0,id+" center brake geometry missing");
                    Check(center.GetComponent<Renderer>().enabled==(state=="bremslicht"),id+" center brake state "+state);
                }
                foreach(string side in new[]{"Left ","Right "})
                {
                    var tail=rig.Find(side+"tail");var brake=rig.Find(side+"brake");var reverse=rig.Find(side+"reverse");
                    var indicator=rig.Find(side+"front indicator");var low=rig.Find(side+"low beam projector");
                    Check(tail!=null&&brake!=null&&reverse!=null&&indicator!=null&&low!=null,id+" light nodes missing");
                    foreach(var node in new[]{tail,brake,reverse,indicator,low})
                        Check(node.GetComponent<MeshFilter>()?.sharedMesh!=null&&node.GetComponent<MeshFilter>().sharedMesh.vertexCount>0,id+" empty "+node.name);
                    if(state=="bremslicht")Check(tail.GetComponent<Renderer>().enabled&&brake.GetComponent<Renderer>().enabled,id+" tail must remain on while braking");
                    if(state=="rueckfahrlicht")Check(reverse.GetComponent<Renderer>().enabled,id+" reversing light not enabled");
                    if(id=="porsche_911_gt2_rs")
                    {
                        var bounds=low.GetComponent<MeshFilter>().sharedMesh.bounds;
                        Check(bounds.size.x>.03f&&bounds.size.x<.08f&&bounds.size.y>.03f&&bounds.size.y<.08f,id+" projector is not the original round element "+bounds);
                    }
                }
                Check(lighting.BrakeLightsOn==(state=="bremslicht"),id+" brake state "+state);
                Check(lighting.ReverseLightsOn==(state=="rueckfahrlicht"),id+" reverse state "+state);
                Check(lighting.HighBeamOn==(state=="fernlicht"),id+" high-beam state "+state);
                Check(lighting.HazardOn==(state=="warnblinker"),id+" hazard state "+state);
                Check(lighting.LeftIndicatorOn==(state=="blinker-links"||state=="warnblinker"),id+" left state "+state);
                Check(lighting.RightIndicatorOn==(state=="blinker-rechts"||state=="warnblinker"),id+" right state "+state);
                foreach(var t in car.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
                Capture(camera,car.transform,dir,id+"-"+state+"-vorn",new Vector3(0,.55f,5f),Vector3.zero,32);
                Capture(camera,car.transform,dir,id+"-"+state+"-hinten",new Vector3(0,.55f,-5f),Vector3.zero,32);
            }
            Debug.Log("M8 GT2 LIGHTS VEHICLE PASS: "+id);
        }
        Debug.Log("M8 GT2 LIGHTS PASS: separate state checks; visual images at "+dir);
        NeonM8Gt2LightingValidation.Finish(true);
    }
    static void Capture(Camera camera,Transform target,string directory,string name,Vector3 eye,Vector3 look,float fov)
    {
        camera.transform.position=target.TransformPoint(eye);camera.transform.LookAt(target.TransformPoint(look));camera.fieldOfView=fov;
        var old=RenderTexture.active;var rt=new RenderTexture(1280,720,24);var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);
        try{camera.targetTexture=rt;
            if(name=="bmw_m8_f92-aus-hinten")LogM8RearProjection(camera,target);
            camera.Render();RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(directory,name+".png"),tex.EncodeToPNG());}
        finally{RenderTexture.active=old;camera.targetTexture=null;Destroy(tex);Destroy(rt);}
    }
    static void LogM8RearProjection(Camera camera,Transform target)
    {
        // Image coordinates have their origin at the top left. Preserve the
        // exact capture camera and render aspect when mapping chassis points.
        for(int xi=0;xi<=10;xi++)
        {
            float x=.35f+.05f*xi;var row=new System.Text.StringBuilder("M8 REAR PROJECTION x=").Append(x.ToString("F2",System.Globalization.CultureInfo.InvariantCulture));
            for(int yi=0;yi<=7;yi++)
            {
                float y=.10f+.02f*yi;Vector3 p=camera.WorldToViewportPoint(target.TransformPoint(new Vector3(x,y,-2.2f)));
                row.Append(" y=").Append(y.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)).Append(':').Append(Mathf.RoundToInt(p.x*1280)).Append(',').Append(Mathf.RoundToInt((1f-p.y)*720));
            }
            Debug.Log(row.ToString());
        }
    }
}
#endif
