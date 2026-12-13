#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Isolated runtime inspection of the selected, already-integrated GT2 RS.
[InitializeOnLoad]
public static class NeonGt2AppearanceAudit
{
    const string Key="NeonGt2AppearanceAudit.Running";
    static NeonGt2AppearanceAudit(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run(){NeonPhase5AIsolatedPrefs.Begin(Key);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}
    static void Changed(PlayModeStateChange s){if(!SessionState.GetBool(Key,false))return;if(s==PlayModeStateChange.EnteredPlayMode)new GameObject("GT2 visual audit").AddComponent<NeonGt2AppearanceAuditRunner>();else if(s==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);}
    public static void Finish(bool success)=>NeonPhase5AIsolatedPrefs.Complete(Key,success);
}
public sealed class NeonGt2AppearanceAuditRunner:MonoBehaviour
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Check(bool ok,string msg){if(!ok)throw new InvalidOperationException(msg);}
    IEnumerator Start(){var t=Run();while(true){bool more=false;Exception err=null;try{more=t.MoveNext();}catch(Exception e){err=e;}if(err!=null){Debug.LogError("GT2 APPEARANCE AUDIT FAIL "+err);NeonGt2AppearanceAudit.Finish(false);yield break;}if(!more)yield break;yield return t.Current;}}
    IEnumerator Run()
    {
        yield return null;yield return null;yield return new WaitForFixedUpdate();
        var car=FindFirstObjectByType<PrototypeCarController>();Check(car!=null,"car");
        var selector=car.GetComponent<VillaVehicleSelection>();var lights=car.GetComponent<NeonVehicleLightingSystem>();var rb=car.GetComponent<Rigidbody>();
        var swap=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);Check(selector!=null&&lights!=null&&rb!=null&&swap!=null,"runtime components");
        rb.position=new Vector3(0,1000,0);rb.rotation=Quaternion.identity;rb.isKinematic=true;rb.transform.SetPositionAndRotation(rb.position,rb.rotation);
        Check((bool)swap.Invoke(selector,new object[]{"porsche_911_gt2_rs",false}),"selection");yield return null;
        var model=car.transform.Find("Selected car - porsche_911_gt2_rs");var visuals=model!=null?model.GetComponent<M8Gt2VehicleVisuals>():null;
        Check(model!=null&&visuals!=null&&visuals.ConnectedWheelCount==4&&visuals.SteeringConnected,"wheel/steering bindings");
        var unique=new HashSet<Material>();
        foreach(var r in model.GetComponentsInChildren<Renderer>(true))foreach(var m in r.sharedMaterials)
        {
            if(m==null||!unique.Add(m))continue;
            var line=new System.Text.StringBuilder("GT2 MATERIAL ").Append(m.name).Append(" shader=").Append(m.shader!=null?m.shader.name:"NONE");
            foreach(string property in new[]{"_BaseMap","baseColorTexture","_MetallicGlossMap","metallicRoughnessTexture","_BumpMap","normalTexture","_EmissionMap","emissiveTexture"})
                if(m.HasProperty(property)){var tex=m.GetTexture(property);if(tex!=null)line.Append(" ").Append(property).Append("=").Append(tex.name).Append(":").Append(tex.width).Append("x").Append(tex.height);}
            foreach(string property in new[]{"_Metallic","metallicFactor","_Smoothness","roughnessFactor","_Surface","_Cull"})if(m.HasProperty(property))line.Append(" ").Append(property).Append("=").Append(m.GetFloat(property).ToString("F3",System.Globalization.CultureInfo.InvariantCulture));
            Debug.Log(line.ToString());
        }
        // An unoccupied car's Update automatically applies a brake. Make the
        // off-state baseline explicit so a lit brake is not mistaken for red glass.
        car.enabled=false;
        typeof(PrototypeCarController).GetField("braking",Hidden).SetValue(car,false);
        typeof(PrototypeCarController).GetField("handbraking",Hidden).SetValue(car,false);
        typeof(PrototypeCarController).GetField("throttle",Hidden).SetValue(car,0f);
        lights.ResetForVehicleSelection();lights.RefreshLights();
        Check(!lights.BrakeLightsOn && !lights.ReverseLightsOn && !lights.HeadlightsOn,"baseline lights are not off");
        var rig=car.transform.Find("Vehicle lights");Check(rig!=null,"light rig");
        foreach(var side in new[]{"Left ","Right "})foreach(var part in new[]{"tail","brake","reverse","rear indicator"}){var node=rig.Find(side+part);Check(node!=null&&node.GetComponent<MeshFilter>()?.sharedMesh!=null&&node.GetComponent<MeshFilter>().sharedMesh.vertexCount>0,"missing light "+side+part);}
        Check(car.wheels!=null&&car.wheels.Length==4,"physics wheel count");
        foreach(var t in car.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
        var sun=new GameObject("GT2 audit neutral key").AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.1f;sun.cullingMask=1<<30;sun.transform.rotation=Quaternion.Euler(42,-35,0);
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.36f,.36f,.36f);
        var camera=new GameObject("GT2 audit camera").AddComponent<Camera>();camera.enabled=false;camera.cullingMask=1<<30;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.48f,.48f,.48f);camera.allowHDR=true;
        string dir=Path.Combine("Projektmaterial","GT2-Appearance-QA");Directory.CreateDirectory(dir);
        Capture(camera,car.transform,dir,"rear-original-angle",new Vector3(0,3.5f,-7.3f),new Vector3(0,.05f,0),33f);
        Capture(camera,car.transform,dir,"rear-reference-close",new Vector3(0,2.45f,-7.3f),new Vector3(0,-.20f,0),22f);
        Capture(camera,car.transform,dir,"rear",new Vector3(0,1.1f,-6.4f),new Vector3(0,-.05f,0),36f);
        Capture(camera,car.transform,dir,"front",new Vector3(2.0f,1.4f,6.5f),Vector3.zero,36f);
        Capture(camera,car.transform,dir,"side",new Vector3(6.4f,1.0f,0),Vector3.zero,38f);
        lights.SetControls(false,false,false,true,false);lights.RefreshLights();
        Capture(camera,car.transform,dir,"rear-lights",new Vector3(0,1.1f,-6.4f),new Vector3(0,-.05f,0),36f);
        Check(lights.HeadlightsOn,"headlight controls");
        // Explicitly exercise the existing lights in the same frame: the real
        // gameplay Update would otherwise recompute inputs for an empty car.
        while(Mathf.Repeat(Time.time,2f/3f)>=1f/3f)yield return null;
        car.enabled=true;
        var braking=typeof(PrototypeCarController).GetField("braking",Hidden);
        var reverse=typeof(PrototypeCarController).GetField("displayReverse",Hidden);
        Check(braking!=null&&reverse!=null,"light telemetry");
        braking.SetValue(car,true);reverse.SetValue(car,false);lights.RefreshLights();
        Check(lights.BrakeLightsOn,"brake state");
        foreach(string side in new[]{"Left ","Right "})Check(rig.Find(side+"brake").GetComponent<Renderer>().enabled,"brake renderer "+side);
        Capture(camera,car.transform,dir,"rear-brake",new Vector3(0,1.1f,-6.4f),new Vector3(0,-.05f,0),36f);
        braking.SetValue(car,false);reverse.SetValue(car,true);lights.RefreshLights();
        Check(lights.ReverseLightsOn,"reverse state");
        foreach(string side in new[]{"Left ","Right "})Check(rig.Find(side+"reverse").GetComponent<Renderer>().enabled,"reverse renderer "+side);
        Capture(camera,car.transform,dir,"rear-reverse",new Vector3(0,1.1f,-6.4f),new Vector3(0,-.05f,0),36f);
        reverse.SetValue(car,false);lights.SetControls(true,false,false,false,false);lights.RefreshLights();
        Check(lights.LeftIndicatorOn&&!lights.RightIndicatorOn,"left indicator state");
        Check(rig.Find("Left rear indicator").GetComponent<Renderer>().enabled,"left indicator renderer");
        Capture(camera,car.transform,dir,"rear-left-indicator",new Vector3(0,1.1f,-6.4f),new Vector3(0,-.05f,0),36f);
        lights.ResetForVehicleSelection();lights.SetControls(false,true,false,false,false);lights.RefreshLights();
        Check(lights.RightIndicatorOn&&!lights.LeftIndicatorOn,"right indicator state");
        Check(rig.Find("Right rear indicator").GetComponent<Renderer>().enabled,"right indicator renderer");
        Capture(camera,car.transform,dir,"rear-right-indicator",new Vector3(0,1.1f,-6.4f),new Vector3(0,-.05f,0),36f);
        Debug.Log("GT2 APPEARANCE AUDIT PASS materials="+unique.Count+" wheels="+visuals.ConnectedWheelCount+" steering="+visuals.SteeringConnected+" rear light meshes and controls preserved");NeonGt2AppearanceAudit.Finish(true);
    }
    static void Capture(Camera camera,Transform target,string dir,string name,Vector3 eye,Vector3 look,float fov)
    {
        camera.transform.position=target.TransformPoint(eye);camera.transform.LookAt(target.TransformPoint(look));camera.fieldOfView=fov;
        var previous=RenderTexture.active;var rt=new RenderTexture(1280,720,24);var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
        try{camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,1280,720),0,0);image.Apply();File.WriteAllBytes(Path.Combine(dir,name+".png"),image.EncodeToPNG());}
        finally{RenderTexture.active=previous;camera.targetTexture=null;Destroy(image);Destroy(rt);}
    }
}
#endif
