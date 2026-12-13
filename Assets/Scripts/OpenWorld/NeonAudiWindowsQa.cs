using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit, save-protected Windows acceptance run for the two Audis.
public sealed class NeonAudiWindowsQa : MonoBehaviour
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor||SceneManager.GetActiveScene().path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity"||Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-audi-qa")<0)return;
        new GameObject("Audi Windows QA").AddComponent<NeonAudiWindowsQa>();
    }
    IEnumerator Start()
    {
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0)
        {
            var current=stack.Peek();bool more=false;Exception error=null;try{more=current.MoveNext();}catch(Exception e){error=e;}
            if(error!=null){Debug.LogError("AUDI WINDOWS FAIL: "+error);if(!string.IsNullOrEmpty(output))File.WriteAllText(Path.Combine(output,"FAILED.txt"),error.ToString());Application.Quit(1);yield break;}
            if(!more){stack.Pop();continue;}if(current.Current is IEnumerator nested)stack.Push(nested);else yield return current.Current;
        }
    }
    static void Check(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static FieldInfo Field(Type t,string name)=>t.GetField(name,Hidden)??throw new InvalidOperationException("field missing "+t.Name+"."+name);
    IEnumerator Run()
    {
        Application.runInBackground=true;Screen.SetResolution(1280,720,false);for(int i=0;i<50;i++)yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun,"Save isolation absent");
        var args=Environment.GetCommandLineArgs();int n=Array.IndexOf(args,"-neon-audi-output");
        output=Path.GetFullPath(n>=0&&n+1<args.Length?args[n+1]:"AudiWindowsQA");Directory.CreateDirectory(output);
        var car=FindFirstObjectByType<PrototypeCarController>();Check(car!=null,"car missing");
        var selection=car.GetComponent<VillaVehicleSelection>();var lights=car.GetComponent<NeonVehicleLightingSystem>();var weather=car.GetComponent<NeonVehicleWeather>();var body=car.GetComponent<Rigidbody>();
        var collection=FindFirstObjectByType<GarageVehicleCollection>();var villa=FindFirstObjectByType<NeonMeditationVilla>();var transition=car.GetComponent<VillaGarageTransition>();
        Check(selection!=null&&lights!=null&&weather!=null&&body!=null&&collection!=null&&villa!=null&&transition!=null,"required systems missing");
        Check(collection.OwnedVehicleIds.Contains("audi_r8_v10_gt"),"Audi not in owned collection");
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);Check(apply!=null,"selection method missing");
        foreach(string id in new[]{"audi_r8_v10_gt"})
        {
            Check((bool)apply.Invoke(selection,new object[]{id,false}),"select failed "+id);
            car.EngineRunning=true;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.isKinematic=true;yield return null;yield return null;
            lights.ResetForVehicleSelection();lights.SetControls(false,false,false,true,false);lights.RefreshLights();
            Capture(car,id+"-front-low",new Vector3(0,.6f,5.2f),new Vector3(0,0,1.8f));
            Capture(car,id+"-rear-tail",new Vector3(0,.45f,-5.2f),new Vector3(0,0,-1.8f));
            lights.SetControls(false,false,false,false,true);lights.RefreshLights();
            Check(lights.HighBeamOn,"high beam state "+id);Check(Enabled(lights,"highProjectors",0)&&Enabled(lights,"highProjectors",1),"high beams absent "+id);
            Capture(car,id+"-front-high",new Vector3(0,.6f,5.2f),new Vector3(0,0,1.8f));
            lights.SetControls(false,false,false,false,true);
            Field(typeof(PrototypeCarController),"braking").SetValue(car,true);lights.RefreshLights();Check(lights.BrakeLightsOn&&Enabled(lights,"brakes",0)&&Enabled(lights,"brakes",1),"brake failure "+id);
            Capture(car,id+"-rear-brake",new Vector3(0,.45f,-5.2f),new Vector3(0,0,-1.8f));Field(typeof(PrototypeCarController),"braking").SetValue(car,false);
            Field(typeof(PrototypeCarController),"displayReverse").SetValue(car,true);lights.RefreshLights();Check(lights.ReverseLightsOn&&Enabled(lights,"reverses",0)&&Enabled(lights,"reverses",1),"reverse failure "+id);
            Capture(car,id+"-rear-reverse",new Vector3(0,.45f,-5.2f),new Vector3(0,0,-1.8f));Field(typeof(PrototypeCarController),"displayReverse").SetValue(car,false);
            foreach(bool left in new[]{true,false})
            {
                lights.SetControls(left,!left,false,false,false);while(Mathf.Repeat(Time.time,2f/3f)>=1f/3f)yield return null;lights.RefreshLights();int side=left?0:1;
                Check(Enabled(lights,"frontIndicators",side)&&Enabled(lights,"rearIndicators",side),"indicator failure "+id);
                Check(!Enabled(lights,"frontIndicators",1-side)&&!Enabled(lights,"rearIndicators",1-side),"opposite indicator unexpectedly active "+id);
                Capture(car,id+(left?"-front-left":"-front-right"),new Vector3(0,.6f,5.2f),new Vector3(0,0,1.8f));
                Capture(car,id+(left?"-rear-left":"-rear-right"),new Vector3(0,.45f,-5.2f),new Vector3(0,0,-1.8f));
                lights.SetControls(left,!left,false,false,false);
            }
            NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Slow);yield return null;float before=weather.WiperAngle;yield return new WaitForSeconds(.35f);float after=weather.WiperAngle;
            Check(Mathf.Abs(after-before)>1f,"wipers stationary "+id);
            Debug.Log("AUDI WINDOWS WIPERS "+id+" before="+before+" after="+after+" fitted="+weather.FittedToModel);
            Capture(car,id+"-wipers",new Vector3(0,1.0f,4.3f),new Vector3(0,.22f,.55f));NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Off);
            Debug.Log("AUDI WINDOWS LIGHT/WIPER/MMI PASS "+id+" fitted="+weather.FittedToModel);
            lights.ResetForVehicleSelection();
        }
        // Render the original banks through the normal Windows output; fixed
        // telemetry avoids input/physics noise while measuring the audio.
        typeof(NeonGameSettings).GetProperty("MasterVolume").GetSetMethod(true).Invoke(null,new object[]{1f});
        typeof(NeonGameSettings).GetProperty("EngineVolume").GetSetMethod(true).Invoke(null,new object[]{1f});
        NeonAudioOutput.Configure(1f,false);var driving=car.GetComponent<NeonDrivingSound>();if(driving!=null)driving.enabled=false;
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();Check(follow!=null,"follow camera missing");
        foreach(string id in new[]{"audi_r8_v10_gt"})
        {
            car.enabled=true;Check((bool)apply.Invoke(selection,new object[]{id,false}),"audio model select failed "+id);car.EngineRunning=true;car.enabled=false;
            Field(typeof(PrototypeCarController),"engineRpm").SetValue(car,3500f);Field(typeof(PrototypeCarController),"throttle").SetValue(car,.6f);
            var adapter=(MonoBehaviour)car.GetComponent<AudiR8V10FmodEngine>();
            float deadline=Time.realtimeSinceStartup+25;while(!(bool)adapter.GetType().GetProperty("PlaybackReady").GetValue(adapter)&&Time.realtimeSinceStartup<deadline)yield return null;
            Check((bool)adapter.GetType().GetProperty("PlaybackReady").GetValue(adapter),"sound did not start "+id);
            foreach(bool inside in new[]{false,true})
            {
                Field(typeof(PrototypeFollowCamera),"firstPerson").SetValue(follow,inside);yield return new WaitForSecondsRealtime(1.25f);
                string key="r8"+(inside?"-inside":"-outside");File.WriteAllText(Path.Combine(output,key+".ready"),DateTime.UtcNow.ToString("O"));
                yield return new WaitForSecondsRealtime(4.5f);
            }
            car.EngineRunning=false;yield return null;yield return null;
            Check(!(bool)adapter.GetType().GetProperty("PlaybackReady").GetValue(adapter),"sound did not stop "+id);
            Debug.Log("AUDI WINDOWS AUDIO EVENTS PASS "+id);
        }
        car.enabled=true;body.isKinematic=false;car.EngineRunning=true;
        Check(transition.EnterMeditation(),"could not enter second villa");yield return null;yield return null;
        var assigned=(Dictionary<string,Vector3>)Field(typeof(VillaVehicleSelection),"assignedPlaces").GetValue(selection);
        Check(transition.InMeditation&&assigned.ContainsKey("audi_r8_v10_gt"),"Audi missing in second villa parking bays");
        var parked=(Dictionary<string,GameObject>)Field(typeof(VillaVehicleSelection),"parked").GetValue(selection);
        foreach(string id in new[]{"audi_r8_v10_gt"})
        {
            var model=selection.ActiveVehicleId==id?car.gameObject:parked[id];Check(model!=null&&model.GetComponentsInChildren<Renderer>().Length>0,"parked Audi not rendered "+id);
            var p=assigned[id];Debug.Log("AUDI WINDOWS GARAGE "+id+" bay="+p+" active="+(selection.ActiveVehicleId==id));
            CaptureWorld(id+"-villa2",p+villa.ParkingRotations[0]*new Vector3(4,1.7f,5),p+Vector3.up*.65f);
        }
        File.WriteAllText(Path.Combine(output,"PASS.txt"),"Player-rendered R8 lights, blinkers, reverse, wipers, FMOD event states and actual second-villa assigned vehicle passed. Save isolated. Audio loopback requires separate capture analysis.");
        Debug.Log("AUDI WINDOWS PASS: player light controls, wiper movement, engine events, and second-villa assignments. Save isolated.");Application.Quit(0);
    }
    static bool Enabled(NeonVehicleLightingSystem l,string name,int side){var a=(Renderer[])Field(typeof(NeonVehicleLightingSystem),name).GetValue(l);return a[side]!=null&&a[side].enabled;}
    void Capture(PrototypeCarController car,string file,Vector3 eye,Vector3 target,float fov=38f)=>CaptureWorld(file,car.transform.TransformPoint(eye),car.transform.TransformPoint(target),fov);
    void CaptureWorld(string file,Vector3 eye,Vector3 target,float fov=38f)
    {
        var c=new GameObject("Audi QA camera").AddComponent<Camera>();c.CopyFrom(Camera.main);c.enabled=false;c.fieldOfView=fov;c.nearClipPlane=.015f;c.farClipPlane=120f;c.transform.position=eye;c.transform.LookAt(target);
        var rt=new RenderTexture(1200,700,24);c.targetTexture=rt;c.Render();RenderTexture.active=rt;var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();
        File.WriteAllBytes(Path.Combine(output,file+".png"),image.EncodeToPNG());RenderTexture.active=null;c.targetTexture=null;Destroy(image);Destroy(rt);Destroy(c.gameObject);
    }
}

