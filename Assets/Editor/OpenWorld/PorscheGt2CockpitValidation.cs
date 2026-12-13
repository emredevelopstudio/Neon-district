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
public static class PorscheGt2CockpitValidation
{
    private const string Key="PorscheGt2CockpitValidation.Running";
    static PorscheGt2CockpitValidation(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run(){NeonPhase5AIsolatedPrefs.Begin(Key);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("GT2 cockpit validation").AddComponent<PorscheGt2CockpitValidationRunner>();
        else if(state==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    public static void Finish(bool ok){NeonPhase5AIsolatedPrefs.Complete(Key,ok);}
}
public sealed class PorscheGt2CockpitValidationRunner:MonoBehaviour
{
    private const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    private static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    private IEnumerator Start()
    {
        var test=RunTest();
        while(true){bool more=false;Exception error=null;try{more=test.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Debug.LogError("GT2 COCKPIT VALIDATION FAIL "+error);PorscheGt2CockpitValidation.Finish(false);yield break;}
            if(!more)yield break;yield return test.Current;}
    }
    private IEnumerator RunTest()
    {
        yield return null;yield return new WaitForFixedUpdate();
        var car=FindFirstObjectByType<PrototypeCarController>();var selection=FindFirstObjectByType<VillaVehicleSelection>();
        Require(car!=null&&selection!=null,"scene unavailable");
        var body=car.GetComponent<Rigidbody>();body.isKinematic=true;car.enabled=false;car.EngineRunning=true;
        Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden).Invoke(selection,new object[]{"porsche_911_gt2_rs",false}),"model selection failed");
        yield return null;yield return null;
        var selected=car.transform.Find("Selected car - porsche_911_gt2_rs");
        Require(selected!=null,"selected car unavailable");
        // During development the shared selection still attaches the old
        // generic faces. Hide only those temporary faces for this preview.
        foreach(Transform child in selected)
            if(child.name.StartsWith("GT2 live dial ",StringComparison.Ordinal))child.gameObject.SetActive(false);
        var display=selected.GetComponent<PorscheGt2CockpitDisplay>();
        if(display==null){display=selected.gameObject.AddComponent<PorscheGt2CockpitDisplay>();display.Configure(car);}
        Require(display.Ready,"display resources failed to load");
        typeof(PrototypeCarController).GetField("engineRpm",Hidden).SetValue(car,5100f);
        typeof(PorscheGt2CockpitDisplay).GetMethod("UpdateReadings",Hidden).Invoke(display,null);
        Require(display.DisplayRpm==5100,"RPM telemetry did not reach tachometer");
        Require(display.DisplayGear==car.GearLabel,"gear telemetry mismatch");
        Require(display.Page==0,"incorrect default PCM page");
        var textures=(Texture2D[])typeof(PorscheGt2CockpitDisplay).GetField("textures",Hidden).GetValue(display);
        var carPage=textures[3].GetPixels32();
        display.SetPage(1);Require(display.Page==1,"PCM page change failed");
        var statusPage=textures[3].GetPixels32();int different=0;
        for(int i=0;i<carPage.Length;i++)if(!carPage[i].Equals(statusPage[i]))different++;
        Require(different>500,"PCM page did not visibly change");
        var lighting=car.GetComponent<NeonVehicleLightingSystem>();lighting.SetControls(false,false,false,true,false);
        typeof(PorscheGt2CockpitDisplay).GetMethod("UpdateReadings",Hidden).Invoke(display,null);
        var litPage=textures[3].GetPixels32();different=0;
        for(int i=0;i<litPage.Length;i++)if(!litPage[i].Equals(statusPage[i]))different++;
        Require(different>10,"PCM status did not respond to lights");
        display.SetPage(10);Require(display.Page==1,"PCM page should be clamped");
        display.SetPage(0);Require(display.Page==0,"PCM page reset failed");
        foreach(var t in car.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
        var sun=new GameObject("GT2 cockpit test light").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.2f;sun.cullingMask=1<<30;sun.transform.rotation=Quaternion.Euler(50,-35,0);
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.26f,.26f,.26f);
        var camera=new GameObject("GT2 cockpit test camera").AddComponent<Camera>();camera.enabled=false;camera.cullingMask=1<<30;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.06f,.5f,.35f);camera.allowHDR=false;
        var eye=FindFirstObjectByType<PrototypeFollowCamera>().DriverEyeLocal;
        camera.transform.position=car.transform.TransformPoint(eye);camera.transform.LookAt(car.transform.TransformPoint(eye+new Vector3(0,-.08f,1)));camera.fieldOfView=65;
        var rt=new RenderTexture(1280,720,24);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
        var image=new Texture2D(1280,720,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1280,720),0,0);image.Apply();
        Directory.CreateDirectory("Projektmaterial/GT2-Cockpit");File.WriteAllBytes("Projektmaterial/GT2-Cockpit/cockpit.png",image.EncodeToPNG());
        RenderTexture.active=null;camera.targetTexture=null;Destroy(image);Destroy(rt);
        Debug.Log("GT2 COCKPIT VALIDATION PASS live rpm, gear and PCM pages; cockpit.png");
        PorscheGt2CockpitValidation.Finish(true);
    }
}
#endif
