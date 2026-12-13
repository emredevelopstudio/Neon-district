#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonAudiIntegrationValidation
{
    const string Key="NeonAudiIntegrationValidation.Active";
    static NeonAudiIntegrationValidation(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run()
    {
        try{NeonPhase5AIsolatedPrefs.Begin(Key);EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;}
        catch(Exception e){Debug.LogError("AUDI START FAIL "+e);if(SessionState.GetBool(Key,false))NeonPhase5AIsolatedPrefs.End(Key);EditorApplication.Exit(1);}
    }
    static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("Audi integration test").AddComponent<NeonAudiIntegrationRunner>();
        else if(state==PlayModeStateChange.EnteredEditMode)NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    public static void Finish(bool ok)=>NeonPhase5AIsolatedPrefs.Complete(Key,ok);
}
public sealed class NeonAudiIntegrationRunner:MonoBehaviour
{
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
    static void Require(bool ok,string why){if(!ok)throw new Exception(why);}
    IEnumerator Start()
    {
        var test=Check();while(true){bool more=false;Exception error=null;try{more=test.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Debug.LogError("AUDI INTEGRATION FAIL "+error);NeonAudiIntegrationValidation.Finish(false);yield break;}
            if(!more)yield break;yield return test.Current;}
    }
    static void Capture(PrototypeCarController car,string id,string view,Vector3 eye,Vector3 target)
    {
        var camera=new GameObject("Audi QA camera").AddComponent<Camera>();
        camera.fieldOfView=view=="cockpit"?65f:38f;camera.nearClipPlane=.015f;camera.farClipPlane=100f;
        camera.transform.position=car.transform.TransformPoint(eye);camera.transform.LookAt(car.transform.TransformPoint(target),car.transform.up);
        var rt=new RenderTexture(1200,700,24);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
        if(view=="cockpit") ProbeCockpit(car,id,camera);
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();
        string dir=System.IO.Path.GetFullPath("Projektmaterial/AudiAudit");System.IO.Directory.CreateDirectory(dir);
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir,id+"-lit-"+view+".png"),image.EncodeToPNG());
        RenderTexture.active=null;camera.targetTexture=null;Destroy(image);Destroy(rt);Destroy(camera.gameObject);
    }
    static void ProbeCockpit(PrototypeCarController car,string id,Camera camera)
    {
        var model=car.transform.Find("Selected car - "+id);
        var proxies=new System.Collections.Generic.List<(MeshCollider c,string name)>();
        foreach(var f in model.GetComponentsInChildren<MeshFilter>())
        {
            var r=f.GetComponent<Renderer>();if(r==null||r.sharedMaterial==null||f.sharedMesh==null||!f.sharedMesh.isReadable)continue;
            string n=r.sharedMaterial.name.ToLowerInvariant();
            if(!(n.Contains("interior")||n.Contains("base_material")||n=="phong2"||n.Contains("coloured")))continue;
            var g=new GameObject("QA original cockpit probe");g.transform.position=f.transform.position;g.transform.rotation=f.transform.rotation;g.transform.localScale=f.transform.lossyScale;
            var c=g.AddComponent<MeshCollider>();c.sharedMesh=f.sharedMesh;proxies.Add((c,n));
        }
        Physics.SyncTransforms();
        foreach(var p in new[]{new Vector2(.63f,.43f),new Vector2(.77f,.43f),new Vector2(.63f,.33f),new Vector2(.77f,.33f),new Vector2(.70f,.38f),new Vector2(.65f,.29f),new Vector2(.77f,.29f),new Vector2(.65f,.20f),new Vector2(.77f,.20f)})
        {
            Ray ray=camera.ViewportPointToRay(p);var hits=new System.Collections.Generic.List<string>();
            foreach(var proxy in proxies)if(proxy.c.Raycast(ray,out var h,10f))hits.Add(proxy.name+" "+car.transform.InverseTransformPoint(h.point)+" dist="+h.distance.ToString("F2"));
            Debug.Log("AUDI SCREEN PROBE "+id+" "+p+" "+string.Join(" | ",hits));
        }
        foreach(var proxy in proxies)Destroy(proxy.c.gameObject);
    }
    IEnumerator Check()
    {
        yield return null;yield return null;yield return new WaitForFixedUpdate();
        var car=FindFirstObjectByType<PrototypeCarController>();Require(car!=null,"car missing");
        var select=car.GetComponent<VillaVehicleSelection>();var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);
        Require(select!=null&&apply!=null,"selection missing");
        var lights=car.GetComponent<NeonVehicleLightingSystem>();Require(lights!=null,"lights missing");
        foreach(string id in new[]{"audi_r8_v10_gt"})
        {
            Require((bool)apply.Invoke(select,new object[]{id,false}),"selection failed "+id);
            car.EngineRunning=true;yield return null;yield return null;
            var model=car.transform.Find("Selected car - "+id);Require(model!=null,"model missing");
            var wheels=model.GetComponent<M8Gt2VehicleVisuals>();Require(wheels!=null&&wheels.ConnectedWheelCount==4,"wheel binding failed "+id);
            Debug.Log("AUDI STEERING "+id+" connected="+wheels.SteeringConnected);
            Require(wheels.SteeringConnected,"original steering-wheel isolation failed "+id);
            var steering=(Transform)typeof(M8Gt2VehicleVisuals).GetField("steering",Hidden).GetValue(wheels);
            Require(steering!=null&&steering.GetComponentsInChildren<Renderer>().Length>0,"steering pieces missing "+id);
            typeof(PrototypeCarController).GetField("currentSteeringAngle",Hidden).SetValue(car,18f);
            var wheelUpdate=typeof(M8Gt2VehicleVisuals).GetMethod("LateUpdate",Hidden);
            for(int step=0;step<50;step++)wheelUpdate.Invoke(wheels,null);
            Require(Quaternion.Angle(steering.localRotation,Quaternion.identity)>5f,"steering did not move "+id);
            Capture(car,id,"steered",new Vector3(-.36f,.24f,-.18f),new Vector3(-.36f,.06f,1f));
            typeof(PrototypeCarController).GetField("currentSteeringAngle",Hidden).SetValue(car,0f);
            for(int step=0;step<50;step++)wheelUpdate.Invoke(wheels,null);
            if(id=="audi_r8_v10_gt")Require(model.GetComponent<AudiR8CockpitDisplay>()?.Ready==true,"R8 original cockpit atlas missing");
            lights.NotifyVehicleVisualChanged();lights.SetControls(false,false,false,true,false);lights.RefreshLights();
            var body=car.GetComponent<Rigidbody>();var originalVelocity=body.linearVelocity;var rpmField=typeof(PrototypeCarController).GetField("engineRpm",Hidden);var savedRpm=(float)rpmField.GetValue(car);
            rpmField.SetValue(car,4300f);body.linearVelocity=car.transform.forward*20f;
            {
                var d=model.GetComponent<AudiR8CockpitDisplay>();typeof(AudiR8CockpitDisplay).GetMethod("Render",Hidden).Invoke(d,null);
                Require((int)typeof(AudiR8CockpitDisplay).GetField("lastSpeed",Hidden).GetValue(d)>=71&&(int)typeof(AudiR8CockpitDisplay).GetField("lastRpm",Hidden).GetValue(d)==4300,"R8 display telemetry mismatch");
            }
            body.linearVelocity=originalVelocity;rpmField.SetValue(car,savedRpm);
            typeof(AudiR8CockpitDisplay).GetMethod("Render",Hidden).Invoke(model.GetComponent<AudiR8CockpitDisplay>(),null);
            var brake=typeof(PrototypeCarController).GetField("braking",Hidden);brake.SetValue(car,true);lights.RefreshLights();
            var brakeViews=(Renderer[])typeof(NeonVehicleLightingSystem).GetField("brakes",Hidden).GetValue(lights);Require(brakeViews[0].enabled&&brakeViews[1].enabled,"brake lights not enabled "+id);
            brake.SetValue(car,false);lights.RefreshLights();
            Debug.Log("AUDI DISPLAY AND BRAKE PASS "+id);
            foreach(string name in new[]{"heads","tails","brakes","reverses","frontIndicators","rearIndicators","dippedProjectors","highProjectors"})
            {
                var field=typeof(NeonVehicleLightingSystem).GetField(name,Hidden);var a=(Renderer[])field.GetValue(lights);
                for(int i=0;i<2;i++){var m=a[i].GetComponent<MeshFilter>().sharedMesh;long count=(long)m.GetIndexCount(0);Debug.Log("AUDI LIGHT TEST "+id+" "+name+" "+i+" indices="+count);Require(count>0,"missing optical surface "+id+" "+name+" "+i);}
            }
            Capture(car,id,"front",new Vector3(0,.60f,5.2f),new Vector3(0,0,1.8f));
            Capture(car,id,"rear",new Vector3(0,.45f,-5.2f),new Vector3(0,0,-1.8f));
            typeof(PrototypeCarController).GetField("displayReverse",Hidden).SetValue(car,true);lights.RefreshLights();
            Capture(car,id,"rear-reverse",new Vector3(0,.45f,-5.2f),new Vector3(0,0,-1.8f));
            typeof(PrototypeCarController).GetField("displayReverse",Hidden).SetValue(car,false);
            lights.SetControls(true,false,false,false,false);while(Mathf.Repeat(Time.time,2f/3f)>=1f/3f)yield return null;lights.RefreshLights();
            Capture(car,id,"rear-indicator",new Vector3(0,.45f,-5.2f),new Vector3(0,0,-1.8f));lights.SetControls(true,false,false,false,false);lights.RefreshLights();
            Capture(car,id,"cockpit",new Vector3(-.36f,.24f,-.18f),new Vector3(-.36f,.06f,1f));
            if(id=="audi_r8_v10_gt")
            {
                var display=model.GetComponent<AudiR8CockpitDisplay>();
                var image=(Texture2D)typeof(AudiR8CockpitDisplay).GetField("texture",Hidden).GetValue(display);
                System.IO.File.WriteAllBytes(System.IO.Path.GetFullPath("Projektmaterial/AudiAudit/r8-live-atlas.png"),image.EncodeToPNG());
            }
            var adapter=(MonoBehaviour)car.GetComponent<AudiR8V10FmodEngine>();
            Require(adapter!=null,"sound adapter missing "+id);
            var ready=adapter.GetType().GetProperty("PlaybackReady");float deadline=Time.realtimeSinceStartup+30;
            while(!(bool)ready.GetValue(adapter)&&Time.realtimeSinceStartup<deadline)yield return null;
            Require((bool)ready.GetValue(adapter),"sound events did not start "+id);
            var outside=(FMOD.Studio.EventInstance)adapter.GetType().GetField("outside",Hidden).GetValue(adapter);
            var inside=(FMOD.Studio.EventInstance)adapter.GetType().GetField("inside",Hidden).GetValue(adapter);
            Require(outside.getPlaybackState(out var astate)==FMOD.RESULT.OK&&astate==FMOD.Studio.PLAYBACK_STATE.PLAYING,"outside sound inactive "+id);
            Require(inside.getPlaybackState(out var bstate)==FMOD.RESULT.OK&&bstate==FMOD.Studio.PLAYBACK_STATE.PLAYING,"inside sound inactive "+id);
            Debug.Log("AUDI INTEGRATION PASS "+id+" sound and four wheels");
            lights.SetControls(false,false,false,true,false);
        }
        var collection=FindFirstObjectByType<GarageVehicleCollection>();Require(collection!=null,"collection missing");
        var saved=NeonVillaGarageStorage.Capture();var realOwned=collection.OwnedVehicleIds;
        try
        {
            var owned=new System.Collections.Generic.List<string>{"bmw","bmw_m8_f92","porsche_911_gt2_rs","mercedes_s65_w222","bmw_m5_f90","nissan_skyline_rb26","audi_r8_v10_gt"};
            var old=new NeonVillaGarageStorage.State();old.skylineAndM5Added=true;old.homes.Add(new NeonVillaGarageStorage.Home{homeId=NeonMeditationVilla.PropertyId,vehicles=new System.Collections.Generic.List<string>{"bmw_m8_f92","porsche_911_gt2_rs","mercedes_s65_w222","bmw_m5_f90","nissan_skyline_rb26"}});
            NeonVillaGarageStorage.Restore(old,owned);var plan=NeonVillaGarageStorage.Plan(NeonMeditationVilla.PropertyId,owned,"bmw",6);
            Require(plan.IndexOf("audi_r8_v10_gt")<6&&plan.IndexOf("audi_r8_v10_gt")>=0,"Audis missing from migrated visible bays");
            NeonVillaGarageStorage.Commit(NeonMeditationVilla.PropertyId,plan.GetRange(0,6),owned);
            var snapshot=NeonVillaGarageStorage.Capture();Require(snapshot.audiRs6AndR8Added,"Audi migration was not saved");
            foreach(string previous in old.homes[0].vehicles)Require(snapshot.homes[0].vehicles.Contains(previous),"migration removed "+previous);
            Debug.Log("AUDI GARAGE SAVE MIGRATION PASS");
        }
        finally{NeonVillaGarageStorage.Restore(saved,realOwned);}
        NeonAudiIntegrationValidation.Finish(true);
    }
}
#endif
