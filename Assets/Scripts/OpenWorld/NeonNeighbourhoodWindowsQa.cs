using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Opt-in native-player acceptance, using ordinary physics at time scale one.
[DefaultExecutionOrder(-10000)]
public sealed partial class NeonNeighbourhoodWindowsQa : MonoBehaviour
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    string output;PrototypeCarController car;Rigidbody body;Camera view;PrototypeFollowCamera follow;
    FieldInfo gas,turn,brake,hand;bool activeDrive;Vector3 start,end;float goalSpeed,driveStarted,top,peakError;
    int steps,contact;List<double> driveTimes;double lastFrame;string driveFailure;
    NeonPerformanceHitchTrace trace;NeonWorldStreamer streamer;NeonInstancedGrass grass;
    static bool PhotosOnly=>Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-neighbourhood-photos-only")>=0;
    static bool DrivesOnly=>Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-neighbourhood-drives-only")>=0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var args=Environment.GetCommandLineArgs();int flag=Array.IndexOf(args,"-neon-neighbourhood-qa");
        if(Application.isEditor || flag<0 || flag+1>=args.Length || SceneManager.GetActiveScene().name!="NeonDistrictOpenWorld")return;
        var qa=new GameObject("Opt-in neighbourhood Windows acceptance").AddComponent<NeonNeighbourhoodWindowsQa>();qa.output=Path.GetFullPath(args[flag+1]);
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);Application.runInBackground=true;
        File.WriteAllText(Path.Combine(output,"Kameras.csv"),"label,carX,carY,carZ,eyeX,eyeY,eyeZ,targetX,targetY,targetZ,fov\n");
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0)
        {
            object next=null;bool more=false;Exception error=null;
            try{more=stack.Peek().MoveNext();if(more)next=stack.Peek().Current;}catch(Exception e){error=e;}
            if(error!=null){Report("FAIL "+error);Application.Quit(1);yield break;}
            if(!more){stack.Pop();continue;}
            if(next is IEnumerator nested && !(next is CustomYieldInstruction))stack.Push(nested);else yield return next;
        }
        Report(PhotosOnly?"PASS native photographs only; no performance or driving acceptance claimed":DrivesOnly?"PASS physical private-court access, surface checks and three connecting roads":"PASS native photographs, surface checks and physical drives");Application.Quit(0);
    }
    IEnumerator Run()
    {
        for(int i=0;i<45;i++)yield return null;
        if(!PhotosOnly)yield return WaitForForeground();
        Require(NeonSaveSystem.IsDiagnosticRun,"Save isolation missing");
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
        int q=QualitySettings.names.Length-1;QualitySettings.SetQualityLevel(q,true);NeonGraphicsQuality.Apply(q);NeonGraphicsQuality.ApplyFrameLimit(-1,false);
        Time.timeScale=1f;
        var pipeline=QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        Require(pipeline!=null && pipeline.renderScale==1f,"Native scale missing");
        car=FindFirstObjectByType<PrototypeCarController>();Require(car!=null,"Car missing");body=car.GetComponent<Rigidbody>();
        NeonWeatherSettings.SetRain(false);NeonWeatherSettings.SetFog(false);
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Sport);
        var selector=car.GetComponent<VillaVehicleSelection>();Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden).Invoke(selector,new object[]{TestVehicle(),false}),"Test car missing");
        gas=typeof(PrototypeCarController).GetField("throttle",Hidden);turn=typeof(PrototypeCarController).GetField("steering",Hidden);
        brake=typeof(PrototypeCarController).GetField("braking",Hidden);hand=typeof(PrototypeCarController).GetField("handbraking",Hidden);
        typeof(PrototypeCarController).GetField("manualTransmission",Hidden).SetValue(car,false);
        view=Camera.main;follow=view.GetComponent<PrototypeFollowCamera>();
        view.allowDynamicResolution=false;
        streamer=FindFirstObjectByType<NeonWorldStreamer>();grass=FindFirstObjectByType<NeonInstancedGrass>();
        trace=new NeonPerformanceHitchTrace();
        FindFirstObjectByType<NeonCityLighting>().SetNight(false);
        for(int i=0;i<10;i++)yield return null;
        Require(Screen.width==1920 && Screen.height==1080,"Framebuffer is not native 1080p");
        File.WriteAllText(Path.Combine(output,"Einstellungen.txt"),$"Build={Application.buildGUID}\nMode={(NeonWorldQualityPackage.Enabled?"updated":"reference")}\nVehicle={TestVehicle()}\nCPU={SystemInfo.processorType}\nRAM={SystemInfo.systemMemorySize}MB\nGPU={SystemInfo.graphicsDeviceName}\nAPI={SystemInfo.graphicsDeviceType}\nProfile={QualitySettings.names[q]}\n1920x1080\nRenderScale={pipeline.renderScale}\nUpscale={pipeline.upscalingFilter} (inactive at native scale)\nMSAA={pipeline.msaaSampleCount}\nVsync={QualitySettings.vSyncCount}\nCap={Application.targetFrameRate}\n");
        int added=0,total=0;
        for(int x=4;x<=5;x++)for(int z=4;z<=5;z++)foreach(var site in NeonCityBuildings.GetSites(x,z))
        {total++;if(Mathf.Abs(site.center.x)<=500 && Mathf.Abs(site.center.y)<=500 && !NeonCity40Architecture.IsLegacyPilot(site) && site.kind!=NeonCityBuildings.BuildingKind.FuelStation)added++;}
        Report($"CITY PLOTS originalFootprints={total}, additionalDetailed={added}");
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-neighbourhood-profile")>=0)
        {yield return ProfileWorld();trace.WriteAll(output);trace.Dispose();yield break;}

        if(DrivesOnly)
        {
            yield return Place(new Vector3(3.5f,0,70));
            yield return CheckCourts();
            yield return Drive("Wohnstrasse-Sued",new Vector3(-246.5f,.025f,-460),new Vector3(-246.5f,.025f,-160),50f);
            yield return Drive("Wohnhoefe-West",new Vector3(-1996.5f,.025f,720),new Vector3(-1996.5f,.025f,1270),70f);
            yield return Drive("Wohnhoefe-Nord",new Vector3(-996.5f,.025f,1480),new Vector3(-996.5f,.025f,1870),65f);
            trace.WriteAll(output);trace.Dispose();yield break;
        }
        yield return Photo("01-Villa-Strassenseite",new Vector3(3.5f,0,-20),new Vector3(6.5f,1.7f,-17),new Vector3(-27,6.6f,2));
        yield return Photo("02-Villa-Seitenfassade",new Vector3(3.5f,0,-20),new Vector3(-43,1.7f,-23),new Vector3(-44,3.5f,0));
        yield return Photo("03-Villa-Gartenfassade",new Vector3(3.5f,0,-20),new Vector3(-83,1.7f,12),new Vector3(-68,7.4f,2));
        yield return Photo("04-Stadtblick-Fassade",new Vector3(3.5f,0,70),new Vector3(114,1.7f,45),new Vector3(150,5.5f,70));
        yield return Photo("05-Stadtblick-Seitenfassade",new Vector3(3.5f,0,70),new Vector3(148,1.7f,95),new Vector3(150,3.7f,70));
        yield return Photo("06-Wohnblock-West",new Vector3(-425,0,3.5f),new Vector3(-425,1.7f,3.5f),new Vector3(-425,6.5f,45));
        yield return Photo("07-Wohnblock-Suedwest",new Vector3(-246.5f,0,-175),new Vector3(-246.5f,1.7f,-175),new Vector3(-205,7,-160));
        yield return Photo("08-Wohnblock-Suedost",new Vector3(246.5f,0,-175),new Vector3(246.5f,1.7f,-175),new Vector3(205,7,-160));
        // Comparable close driver-height views of the actual private courts.
        var courtsForPhotos=new List<MeshRenderer>();
        foreach(var court in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            if(court.name=="Neighbourhood shared main-road asphalt" && court.GetComponent<Collider>()!=null && Mathf.Abs(court.bounds.center.x)<250 && Mathf.Abs(court.bounds.center.z)<250)courtsForPhotos.Add(court);
        courtsForPhotos.Sort((a,b)=>{int x=a.bounds.center.x.CompareTo(b.bounds.center.x);return x!=0?x:a.bounds.center.z.CompareTo(b.bounds.center.z);});
        for(int i=0;i<Mathf.Min(2,courtsForPhotos.Count);i++)
        {
            var court=courtsForPhotos[i];Vector3 center=court.bounds.center;
            Vector3 forward=Vector3.ProjectOnPlane(center-court.transform.parent.position,Vector3.up).normalized;
            float half=Mathf.Abs(forward.x)*court.bounds.extents.x+Mathf.Abs(forward.z)*court.bounds.extents.z;
            Vector3 road=center+forward*(half+1.6f);road.y=0;
            yield return Photo("Hof-Nah-"+(i+1),road,road+Vector3.up*1.7f,center+Vector3.up*1.2f);
        }
        if(NeonNeighbourhoodDetail.Enabled && !PhotosOnly)yield return CheckCourts();
        int index=9;
        foreach(var site in OpenWorldLandscape.Frontages)
        {
            if(site.Kind!=OpenWorldLandscape.FrontageKind.Housing)continue;
            Vector3 road=new Vector3(site.RoadX+3.5f,0,site.Station-29f);
            Vector3 target=new Vector3(site.RoadX+site.Side*50f,4.2f,site.Station+4f);
            yield return Photo($"{index++:00}-{site.Name}",road,road+Vector3.up*1.7f,target);
        }
        if(PhotosOnly){trace.Dispose();yield break;}
        // Same measured physical routes in both comparison modes.
        yield return Drive("Wohnstrasse-Sued",new Vector3(-246.5f,.025f,-460),new Vector3(-246.5f,.025f,-160),50f);
        yield return Drive("Wohnhoefe-West",new Vector3(-1996.5f,.025f,720),new Vector3(-1996.5f,.025f,1270),70f);
        yield return Drive("Wohnhoefe-Nord",new Vector3(-996.5f,.025f,1480),new Vector3(-996.5f,.025f,1870),65f);
        trace.WriteAll(output);trace.Dispose();
    }
    static string TestVehicle()
    {
        var args=Environment.GetCommandLineArgs();int flag=Array.IndexOf(args,"-neon-neighbourhood-vehicle");
        return flag>=0 && flag+1<args.Length ? args[flag+1] : "bmw_m4_f82";
    }
    IEnumerator CheckCourts()
    {
        // Inspect the city while its chunks are resident, before travelling out.
        int courts=0,probes=0,planted=0;
        File.WriteAllText(Path.Combine(output,"Gepruefte-Hoefe.csv"),"x,z,pilotPlanted\n");
        var drives=new List<Vector3[]>();
        var surfaces=new List<MeshRenderer>();
        foreach(var candidate in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            if(candidate.name=="Neighbourhood shared main-road asphalt")surfaces.Add(candidate);
        surfaces.Sort((a,b)=>{
            Vector3 ap=a.transform.parent.position,bp=b.transform.parent.position;
            bool centralA=Mathf.Abs(ap.x)<250 && Mathf.Abs(ap.z)<250,centralB=Mathf.Abs(bp.x)<250 && Mathf.Abs(bp.z)<250;
            int central=centralB.CompareTo(centralA);if(central!=0)return central;
            int x=a.bounds.center.x.CompareTo(b.bounds.center.x);return x!=0?x:a.bounds.center.z.CompareTo(b.bounds.center.z);
        });
        foreach(var mesh in surfaces)
        {
            if(mesh.name!="Neighbourhood shared main-road asphalt")continue;courts++;
            bool pilot=mesh.transform.parent.Find("Paket1 planted private court")!=null;if(pilot)planted++;
            Vector3 at=mesh.transform.parent.position;
            File.AppendAllText(Path.Combine(output,"Gepruefte-Hoefe.csv"),FormattableString.Invariant($"{at.x:F3},{at.z:F3},{pilot}\n"));
            Require(mesh.sharedMaterial==NeonRoadSurface.Shared,"Duplicated/different driveway asphalt");
            var collider=mesh.GetComponent<MeshCollider>();Require(collider!=null,"Court lacks physical surface");
            var source=mesh.GetComponent<MeshFilter>().sharedMesh;
            var vertices=source.vertices;var triangles=source.triangles;
            for(int i=0;i<triangles.Length;i+=3)
            {
                Vector3 point=mesh.transform.TransformPoint((vertices[triangles[i]]+vertices[triangles[i+1]]+vertices[triangles[i+2]])/3f);
                Require(collider.Raycast(new Ray(point+Vector3.up*.5f,Vector3.down),out var hit,1f) && Mathf.Abs(hit.point.y-point.y)<.025f,"Court surface gap");probes++;
            }
            if(drives.Count<2)
            {
                Vector3 first=Vector3.zero,last=Vector3.zero;
                for(int i=0;i<6;i++){first+=mesh.transform.TransformPoint(vertices[i])/6f;last+=mesh.transform.TransformPoint(vertices[vertices.Length-1-i])/6f;}
                Vector3 outwards=last-first;outwards.y=0;outwards.Normalize();
                drives.Add(new[]{last+outwards*1.2f,first+outwards*2.3f});
            }
        }
        Require(courts>0,"No serviced courts loaded");
        Report($"ASPHALT loadedCourts={courts}, pilotPlantedCourts={planted}, supportedVertices={probes}, exactSharedMaterial=true");
        for(int i=0;i<drives.Count;i++)yield return Drive("Neue-Hofzufahrt-"+(i+1),drives[i][0],drives[i][1],18f);
    }
    IEnumerator Place(Vector3 road)
    {
        Inputs(0,0,true);body.constraints=RigidbodyConstraints.FreezeAll;body.linearVelocity=body.angularVelocity=Vector3.zero;
        body.position=road+Vector3.up*.84f;body.rotation=Quaternion.identity;car.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
        yield return NeonWorldLoading.Prepare(body.position);Require(NeonWorldLoading.Succeeded,"Streaming failed: "+NeonWorldLoading.Error);
        for(int i=0;i<35;i++)yield return null;
    }
    IEnumerator Photo(string label,Vector3 road,Vector3 camera,Vector3 target)
    {
        yield return Place(road);if(follow!=null)follow.enabled=false;
        if(!PhotosOnly)yield return WaitForForeground();
        // Fixed eye-height driver-side views, identical pose/lens in both runs.
        view.fieldOfView=60;view.transform.position=camera;view.transform.LookAt(target);
        File.AppendAllText(Path.Combine(output,"Kameras.csv"),FormattableString.Invariant($"{label},{road.x:F3},{road.y:F3},{road.z:F3},{camera.x:F3},{camera.y:F3},{camera.z:F3},{target.x:F3},{target.y:F3},{target.z:F3},60\n"));
        GC.Collect();yield return new WaitForSecondsRealtime(3f);
        if(PhotosOnly){yield return SavePhoto(label);yield break;}
        var frameTimes=new List<double>(4096);double began=Time.realtimeSinceStartupAsDouble,last=began;
        trace.Begin();
        bool focused=true;double gpu=0,cpu=0;int timings=0;var timing=new FrameTiming[1];
        float deadline=Time.realtimeSinceStartup+120f;
        while(last-began<8.0)
        {
            if(!Application.isFocused)
            {
                Require(Time.realtimeSinceStartup<deadline,"Foreground measurement timed out");
                yield return WaitForForeground();
                for(int i=0;i<18;i++)yield return null;
                trace.End(label+"-discarded-focus");trace.Begin();
                frameTimes.Clear();gpu=cpu=0;timings=0;began=last=Time.realtimeSinceStartupAsDouble;focused=true;
            }
            FrameTimingManager.CaptureFrameTimings();yield return new WaitForEndOfFrame();
            double now=Time.realtimeSinceStartupAsDouble;frameTimes.Add((now-last)*1000);last=now;focused&=Application.isFocused;
            trace.Capture(streamer,grass,body.position,0,0);
            if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0){gpu+=timing[0].gpuFrameTime;cpu+=timing[0].cpuMainThreadFrameTime;timings++;}
        }
        Require(focused,"Player was not foreground during "+label);Metric(label,frameTimes,$"gpuMs={(timings>0?gpu/timings:0):F2}, cpuMainMs={(timings>0?cpu/timings:0):F2}, timingSamples={timings}, focused={focused}");
        trace.End(label);
        yield return SavePhoto(label);
    }
    IEnumerator SavePhoto(string label)
    {
        yield return new WaitForEndOfFrame();var image=ScreenCapture.CaptureScreenshotAsTexture();
        Require(image.width==1920 && image.height==1080 && view.scaledPixelWidth==1920,"Native image requirement failed");
        File.WriteAllBytes(Path.Combine(output,label+".jpg"),image.EncodeToJPG(95));Destroy(image);
    }
    IEnumerator Drive(string label,Vector3 a,Vector3 b,float speed,int attempt=0)
    {
        yield return Place(a);if(follow!=null)follow.enabled=true;
        yield return WaitForForeground();
        start=a;end=b;goalSpeed=speed;top=peakError=0;steps=contact=0;driveFailure=null;
        body.rotation=Quaternion.LookRotation(b-a);car.transform.rotation=body.rotation;car.ResetDrivetrainForVehicleSelection();car.EngineRunning=true;
        body.constraints=RigidbodyConstraints.None;body.WakeUp();
        for(int i=0;i<35;i++){Inputs(0,0,true);yield return new WaitForFixedUpdate();}
        driveTimes=new List<double>();lastFrame=Time.realtimeSinceStartupAsDouble;driveStarted=Time.realtimeSinceStartup;activeDrive=true;
        while(activeDrive)
        {
            yield return new WaitForEndOfFrame();double now=Time.realtimeSinceStartupAsDouble;driveTimes.Add((now-lastFrame)*1000);lastFrame=now;
            if(!Application.isFocused)
            {
                activeDrive=false;Inputs(0,0,true);body.constraints=RigidbodyConstraints.FreezeAll;
                Report("DISCARD interrupted foreground drive "+label);
                Require(attempt<3,"Foreground repeatedly interrupted drive "+label);
                yield return WaitForForeground();
                yield return Drive(label,a,b,speed,attempt+1);
                yield break;
            }
        }
        Require(driveFailure==null,driveFailure??"Drive failed");Require(contact>=steps*.94f,"Wheel contact failed");
        Metric("DRIVE "+label,driveTimes,$"length={Vector3.Distance(a,b):F1}, topKmh={top:F1}, contact={contact}/{steps}, maxError={peakError:F2}, timeScale={Time.timeScale:F2}");
    }
    void FixedUpdate()
    {
        if(!activeDrive)return;
        Vector3 direction=end-start;direction.y=0;float length=direction.magnitude;direction/=length;
        Vector3 offset=body.position-start;offset.y=0;float station=Vector3.Dot(offset,direction),remaining=length-station;
        peakError=Mathf.Max(peakError,(offset-direction*station).magnitude);top=Mathf.Max(top,car.SpeedKmh);steps++;
        int grounded=0;foreach(var wheel in car.wheels)if(wheel?.collider!=null && wheel.collider.isGrounded)grounded++;if(grounded>=3)contact++;
        if(remaining<3f && car.SpeedKmh<2.8f){activeDrive=false;Inputs(0,0,true);return;}
        if(peakError>3.8f || body.position.y<-.6f || Time.realtimeSinceStartup-driveStarted>90f)
        {driveFailure=$"Drive failed at {body.position}, deviation={peakError:F2}, remaining={remaining:F1}";activeDrive=false;Inputs(0,0,true);return;}
        Vector3 aim=start+direction*Mathf.Min(length,station+Mathf.Clamp(car.SpeedKmh*.22f,4,14));
        Vector3 delta=aim-body.position;delta.y=0;
        float heading=Vector3.SignedAngle(body.transform.forward,delta,Vector3.up)*Mathf.Deg2Rad;
        float wheelAngle=Mathf.Atan2(2*car.Wheelbase*Mathf.Sin(heading),Mathf.Max(1,delta.magnitude))*Mathf.Rad2Deg;
        float target=Mathf.Min(goalSpeed,Mathf.Sqrt(7.6f*Mathf.Max(.6f,remaining-.8f))*3.6f);
        Inputs(car.SpeedKmh<target-1f?1:0,car.SteeringInputForAngle(wheelAngle),car.SpeedKmh>target+1f || remaining<2.5f);
    }
    void Inputs(float throttle,float steering,bool braking)
    {gas?.SetValue(car,throttle);turn?.SetValue(car,steering);brake?.SetValue(car,braking);hand?.SetValue(car,false);}
    void Metric(string label,List<double> times,string extra)
    {
        times.Sort();double total=0,tail=0;int slow=Mathf.Max(1,Mathf.CeilToInt(times.Count*.01f));
        for(int i=0;i<times.Count;i++){total+=times[i];if(i>=times.Count-slow)tail+=times[i];}
        Report(FormattableString.Invariant($"FPS {label}: avg={1000*times.Count/total:F2}, low1={1000*slow/tail:F2}, p95ms={times[(times.Count-1)*95/100]:F2}, maxMs={times[times.Count-1]:F2}, samples={times.Count}, {extra}"));
    }
    void Report(string text){Debug.Log("NEIGHBOURHOOD QA "+text);File.AppendAllText(Path.Combine(output,"Windows-Pruefung.txt"),text+Environment.NewLine);}
    static void Require(bool good,string message){if(!good)throw new InvalidOperationException(message);}
    IEnumerator WaitForForeground()
    {
        if(Application.isFocused)yield break;
        Report("WAIT foreground window required");float deadline=Time.realtimeSinceStartup+120f;
        while(!Application.isFocused){Require(Time.realtimeSinceStartup<deadline,"Test window was not activated");yield return null;}
        for(int i=0;i<12;i++)yield return null;
    }
}
