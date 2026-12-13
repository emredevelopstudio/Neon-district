using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

// Explicit opt-in Windows integration checks. Normal play never installs this runner.
[DefaultExecutionOrder(12000)]
public sealed class NeonWeatherWindowsQa : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] public sealed class Result
    {
        public bool passed, diagnostic, shaders, persistence, restartPersistence, density, particles, maskClears, maskRefills, driesGradually, pausedInputBlocked;
        public bool waterPushed, exteriorBeads;
        public bool cabinProtected, roofProtected;
        public int rainUnderRoof, rainBesideRoof;
        public float maskOutsideBefore, maskOutsideAfter;
        public List<string> cabinChecks = new List<string>();
        public float displacedWaterPeak;
        public int wiperRunoffDrops;
        public List<string> beadCoverage = new List<string>();
        public string phase, error, gpu;
        public float dryStopMetres, wetStopMetres, dryMedianMs, wetMedianMs, dryP95Ms, wetP95Ms, maskBefore, maskAfter, maskRefilled;
        public int vehicles, maxRainParticles, maxSprayParticles, reflections;
        public int width, height, quality;
        public string currentWipers;
        public List<string> rigFits = new List<string>();
        public List<string> photos = new List<string>();
    }
    Result result = new Result();
    string output;
    PrototypeCarController car;
    Rigidbody body;
    PrototypeFollowCamera follow;
    Camera cameraView;
    NeonWeatherSystem weather;
    NeonVehicleWeather vehicle;
    FieldInfo wetField, throttle, steer, braking, handbrake;
    bool forceWet, controls, brakeCommand;
    float wetValue;
    Vector3 origin;
    bool done;
    bool fixedCockpit;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor || !NeonWeatherSettings.IsWeatherQa) return;
        new GameObject("Opt-in weather Windows QA").AddComponent<NeonWeatherWindowsQa>();
    }
    IEnumerator Start()
    {
        string[] args = Environment.GetCommandLineArgs();
        int requested = Array.IndexOf(args, "-neon-weather-output");
        output = Path.GetFullPath(requested >= 0 && requested + 1 < args.Length
            ? args[requested + 1] : Path.Combine(Application.dataPath,"../../..", "WeatherQA"));
        Directory.CreateDirectory(output); Application.runInBackground = true;
        yield return Guard(Run());
    }
    IEnumerator Guard(IEnumerator work)
    {
        while (!done)
        {
            bool more=false; object next=null; Exception error=null;
            try { more=work.MoveNext(); if(more)next=work.Current; } catch(Exception e){error=e;}
            if(error!=null){Finish(false,error.ToString());yield break;}
            if(!more)yield break;
            if(next is IEnumerator nested) yield return Guard(nested); else yield return next;
        }
    }
    IEnumerator Run()
    {
        SetPhase("Starting");
        for(int i=0;i<100;i++)yield return null;
        while (NeonMenuPreloader.Running) yield return null;
        Require(NeonMenuPreloader.Error == null,"Main menu preparation failed: " + NeonMenuPreloader.Error);
        result.diagnostic=NeonSaveSystem.IsDiagnosticRun && NeonAudioOutput.TestMuted;
        Require(result.diagnostic,"Diagnostic save protection/audio mute absent");
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-weather-check-persistence")>=0)
        {
            // Values left through the actual settings menu in the preceding Windows process.
            result.restartPersistence=!NeonWeatherSettings.RainEnabled&&NeonWeatherSettings.RainPercent==85&&NeonWeatherSettings.FogEnabled&&NeonWeatherSettings.FogPercent==38&&NeonWeatherSettings.Wipers==NeonWeatherSettings.WiperMode.Off;
            Require(result.restartPersistence,"Settings from the previous Windows process did not survive restart");
        }
        Require(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"A real Windows graphics device is required");
        result.gpu=SystemInfo.graphicsDeviceName+" / "+SystemInfo.graphicsDeviceType;
        result.width=Screen.width;result.height=Screen.height;result.quality=QualitySettings.GetQualityLevel();
        car=FindFirstObjectByType<PrototypeCarController>(); Require(car!=null,"Production car missing");
        body=car.GetComponent<Rigidbody>(); weather=NeonWeatherSystem.Instance; Require(weather!=null,"Weather not installed");
        vehicle=car.GetComponent<NeonVehicleWeather>(); Require(vehicle!=null,"Vehicle rain/wipers not installed");
        wetField=typeof(NeonWeatherSystem).GetField("<SurfaceWetness>k__BackingField",Private);
        throttle=typeof(PrototypeCarController).GetField("throttle",Private); steer=typeof(PrototypeCarController).GetField("steering",Private);
        braking=typeof(PrototypeCarController).GetField("braking",Private); handbrake=typeof(PrototypeCarController).GetField("handbraking",Private);
        foreach(string name in new[]{"WeatherParticle","GlassMask","WetGlass","VehicleBeads"}) Require(Resources.Load<Shader>("Weather/"+name)?.isSupported==true,"Unsupported shader "+name);
        result.shaders=true;
        var pause=FindFirstObjectByType<NeonPauseMenu>(); if(NeonPauseMenu.IsPaused)typeof(NeonPauseMenu).GetMethod("Resume",Private).Invoke(pause,null);
        var walker=car.GetComponent<GarageFirstPerson>(); if(walker!=null&&walker.IsOnFoot)typeof(GarageFirstPerson).GetMethod("EnterCar",Private).Invoke(walker,null);
        var villa=car.GetComponent<VillaGarageTransition>(); if(villa!=null&&villa.InVilla)Require(villa.LeaveVilla(),"Could not leave villa");
        Time.timeScale=1; QualitySettings.vSyncCount=0; Application.targetFrameRate=-1;
        follow=FindFirstObjectByType<PrototypeFollowCamera>(); cameraView=Camera.main; follow.enabled=false;
        var selection=car.GetComponent<VillaVehicleSelection>(); Require(selection!=null,"Vehicle selector missing");
        Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private).Invoke(selection,new object[]{"bmw_m4_f82",false}),"F82 unavailable");
        car.ResetDrivetrainForVehicleSelection(); car.ClearDriverInput(); controls=true; brakeCommand=true;
        origin=new Vector3(3.5f,NeonOpenWorldRoads.RoadHeight+.85f,170);
        Place(origin); cameraView.transform.SetPositionAndRotation(origin+new Vector3(4,1.7f,5),Quaternion.LookRotation(new Vector3(-4,-1.35f,-5)));
        for(int i=0;i<120;i++)yield return null;
        Require(Contacts()>=3,"Insufficient road contact at the QA site");
        SetPhase("Persistence");
        NeonWeatherSettings.SetRain(true); NeonWeatherSettings.SetRainPercent(73); NeonWeatherSettings.SetFog(true); NeonWeatherSettings.SetFogPercent(46); NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Fast);
        NeonWeatherSettings.Reload();
        result.persistence=NeonWeatherSettings.RainEnabled&&NeonWeatherSettings.RainPercent==73&&NeonWeatherSettings.FogEnabled&&NeonWeatherSettings.FogPercent==46&&NeonWeatherSettings.Wipers==NeonWeatherSettings.WiperMode.Fast;
        Require(result.persistence,"Saved weather preferences did not reload");
        NeonWeatherSettings.SetFogPercent(0);yield return null; Require(!RenderSettings.fog,"Zero fog density did not disable fog");
        NeonWeatherSettings.SetFogPercent(100);yield return null; float dense=RenderSettings.fogDensity;
        NeonWeatherSettings.SetFogPercent(20);yield return null; Require(RenderSettings.fog&&RenderSettings.fogDensity<dense,"Fog density did not respond");
        NeonWeatherSettings.SetFog(false);yield return null; Require(!RenderSettings.fog,"Fog off failed"); result.density=true;
        Require(NeonInputBindings.Key(NeonInputBindings.Action.Wipers)==KeyCode.P,"Default wiper binding is not P");
        Require(NeonInputBindings.Key(NeonInputBindings.Action.Assist)!=KeyCode.P,"Wipers conflict with assists");
        float scale=Time.timeScale; Time.timeScale=0; result.pausedInputBlocked=!vehicle.CanControlWipers(); Time.timeScale=scale;
        Require(result.pausedInputBlocked,"Wipers accept input during pause");
        NeonWeatherSettings.SetRain(false);NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Off);
        forceWet=true;wetValue=0; yield return new WaitForSeconds(3);
        SetPhase("Dry braking"); yield return StopTest(false);
        SetPhase("Wet braking"); yield return StopTest(true);
        Require(result.wetStopMetres>result.dryStopMetres*1.12f,"Wet braking distance did not increase enough");
        body.constraints=RigidbodyConstraints.FreezeAll;
        Place(origin); brakeCommand=true;wetValue=0;
        cameraView.transform.SetPositionAndRotation(origin+new Vector3(1.8f,1.1f,4),Quaternion.LookRotation(new Vector3(-1.8f,-.8f,-4)));
        SetPhase("Dry performance");yield return new WaitForSeconds(4);yield return Measure(false);yield return Photo("01-Dry-road");
        wetValue=1;NeonWeatherSettings.SetRainPercent(100);NeonWeatherSettings.SetRain(true);NeonWeatherSettings.SetFog(true);NeonWeatherSettings.SetFogPercent(38);
        SetPhase("Wet performance");yield return new WaitForSeconds(5);yield return Measure(true);yield return Photo("02-Rain-wet-road");
        result.particles=result.maxRainParticles>0 && result.maxRainParticles<=weather.ParticleBudget; Require(result.particles,"Rain pool empty or unbounded");
        SetPhase("Workshop rain shelter"); yield return CheckWorkshopRoof();
        cameraView.transform.SetPositionAndRotation(origin+new Vector3(1.8f,1.1f,4),Quaternion.LookRotation(new Vector3(-1.8f,-.8f,-4)));
        SetPhase("Windshield clearing");
        SetCockpit(true);
        follow.enabled=true;
        cameraView.transform.SetPositionAndRotation(car.transform.TransformPoint(follow.DriverEyeLocal),car.transform.rotation*Quaternion.Euler(3,0,0));
        NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Off);yield return new WaitForSeconds(4);
        result.maskBefore=MaskSample(out result.maskOutsideBefore);yield return Photo("03-Cockpit-wipers-off");
        NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Fast);
        float wipeDeadline = Time.time + 2;
        while (vehicle.WiperAngle < 65 && Time.time < wipeDeadline) yield return null;
        Require(vehicle.WiperAngle >= 65,"Wiper never crossed the windshield");
        result.displacedWaterPeak=RunoffPeak();
        yield return new WaitForSeconds(1.15f);
        result.maskAfter=MaskSample(out result.maskOutsideAfter);
        result.maskClears=result.maskAfter<result.maskBefore*.24f && result.maskOutsideAfter>result.maskOutsideBefore*.85f;
        Require(result.maskClears,"Wipers did not selectively clear the swept glass");yield return Photo("04-Cockpit-wipers-fast");
        result.wiperRunoffDrops=weather.WiperRunoffDrops;
        result.waterPushed=result.displacedWaterPeak>.08f&&result.wiperRunoffDrops>0;Require(result.waterPushed,"Wipers cleared the glass without transporting water to its edges");
        NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Off);yield return new WaitForSeconds(4);
        result.maskRefilled=MaskSample(out _);result.maskRefills=result.maskRefilled>result.maskAfter+.1f;Require(result.maskRefills,"Rain did not refill cleared windshield");
        string[] ids={"bmw","c63_coupe","bmw_m4_f82","bmw_m4_g82","lamborghini_svj","bugatti_chiron","porsche_911_turbo_s","bmw_m8_f92","porsche_911_gt2_rs","bmw_m5_f90","nissan_skyline_rb26"};
        foreach(string id in ids)
        {
            SetPhase("Vehicle "+id);
            Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private).Invoke(selection,new object[]{id,false}),"Cannot select "+id);
            Place(origin);NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Slow);
            for(int i=0;i<12;i++)yield return null;
            Require(vehicle.VehicleId==id&&vehicle.VisibleBladeCount==2,"Missing wipers on "+id);result.vehicles++;
            Require(vehicle.ExteriorBeads!=null&&vehicle.ExteriorBeads.BodyBeadCount>300,"Exterior body water beads missing on "+id);
            result.beadCoverage.Add(id+" | beads="+vehicle.ExteriorBeads.BeadCount+" body="+vehicle.ExteriorBeads.BodyBeadCount+" glass="+vehicle.ExteriorBeads.GlassBeadCount+" surfaces="+vehicle.ExteriorBeads.SurfaceCount);
            CabinShaderCheck(id);
            var fitted = vehicle.Windshield;
            result.rigFits.Add(id+" | fitted="+vehicle.FittedToModel+" | width="+fitted.width+" y="+fitted.bottomY+" z="+fitted.bottomZ+" rise="+fitted.rise+" rake="+fitted.rake);
            SetCockpit(false);
            follow.enabled=false;
            cameraView.transform.SetPositionAndRotation(origin+new Vector3(1.6f,1.1f,3.2f),Quaternion.LookRotation(new Vector3(-1.6f,-.8f,-3.2f)));
            yield return Photo("Vehicle-"+id);
            SetCockpit(true);
            follow.enabled=true;
            cameraView.transform.SetPositionAndRotation(car.transform.TransformPoint(follow.DriverEyeLocal),car.transform.rotation*Quaternion.Euler(3,0,0));
            yield return Photo("Cockpit-"+id);
            SetCockpit(false);follow.enabled=false;
            cameraView.transform.SetPositionAndRotation(car.transform.TransformPoint(new Vector3(.65f,.7f,1.4f)),Quaternion.LookRotation(car.transform.TransformPoint(new Vector3(.15f,.04f,1.15f))-car.transform.TransformPoint(new Vector3(.65f,.7f,1.4f))));
            yield return Photo("Water-beads-"+id);
        }
        result.exteriorBeads=true;
        result.cabinProtected=true;
        SetPhase("Drying");forceWet=false;NeonWeatherSettings.SetRain(false);float before=weather.SurfaceWetness;yield return new WaitForSeconds(4);
        result.driesGradually=weather.SurfaceWetness<before && weather.SurfaceWetness>before-.05f;Require(result.driesGradually,"Road drying was abrupt or absent");
        result.reflections=weather.ReflectionCaptures;
        // Leave a reviewable rainy F82 running when requested; normal builds ignore this flag.
        Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private).Invoke(selection,new object[]{"bmw_m4_f82",false}),"F82 review failed");
        Place(origin);NeonWeatherSettings.SetRain(true);NeonWeatherSettings.SetRainPercent(85);NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Off);
        body.constraints=RigidbodyConstraints.None;
        controls=false;car.ClearDriverInput();follow.enabled=true;
        Finish(true,null);
    }
    IEnumerator StopTest(bool wet)
    {
        wetValue=wet?1:0;Place(origin);brakeCommand=true;
        yield return new WaitForSeconds(2);
        Require(Contacts()>=3,"Braking test missing ground contact");
        Vector3 start=body.position;body.linearVelocity=Vector3.forward*(60/3.6f);body.angularVelocity=Vector3.zero;
        yield return new WaitForFixedUpdate();
        float until=Time.time+12;
        while(car.SpeedKmh>1&&Time.time<until){result.maxSprayParticles=Mathf.Max(result.maxSprayParticles,weather.SprayParticles);yield return null;}
        Require(car.SpeedKmh<2,"Vehicle failed to stop");float distance=Vector3.ProjectOnPlane(body.position-start,Vector3.up).magnitude;
        if(wet)result.wetStopMetres=distance;else result.dryStopMetres=distance;
    }
    IEnumerator Measure(bool wet)
    {
        var values=new List<float>();
        for(int i=0;i<240;i++){yield return null;values.Add(Time.unscaledDeltaTime*1000);result.maxRainParticles=Mathf.Max(result.maxRainParticles,weather.RainParticles);}
        values.Sort();float median=values[values.Count/2],p95=values[(int)(values.Count*.95f)];
        if(wet){result.wetMedianMs=median;result.wetP95Ms=p95;}else{result.dryMedianMs=median;result.dryP95Ms=p95;}
    }
    void LateUpdate()
    {
        if(fixedCockpit&&cameraView!=null&&car!=null&&follow!=null)
            cameraView.transform.SetPositionAndRotation(car.transform.TransformPoint(follow.DriverEyeLocal),car.transform.rotation*Quaternion.Euler(3,0,0));
        if(done && result.currentWipers != NeonWeatherSettings.WiperLabel) { result.currentWipers=NeonWeatherSettings.WiperLabel;Write(); }
        if(forceWet&&weather!=null)wetField.SetValue(weather,wetValue);
        if(!controls||car==null)return;
        throttle.SetValue(car,0f);steer.SetValue(car,0f);braking.SetValue(car,brakeCommand);handbrake.SetValue(car,false);
    }
    void Place(Vector3 p)
    {
        body.linearVelocity=body.angularVelocity=Vector3.zero;body.position=p;body.rotation=Quaternion.identity;Physics.SyncTransforms();
    }
    int Contacts(){int n=0;foreach(var w in car.wheels)if(w?.collider!=null&&w.collider.isGrounded)n++;return n;}
    void SetCockpit(bool value)
    {
        fixedCockpit=value;
        for(int i=0;i<4&&follow.IsFirstPerson!=value;i++)typeof(PrototypeFollowCamera).GetMethod("ToggleView",Private).Invoke(follow,null);
    }
    IEnumerator CheckWorkshopRoof()
    {
        var roof = GameObject.Find("Workshop roof")?.GetComponent<Collider>();
        Require(roof != null && roof.enabled,"Workshop roof collider missing");
        Bounds area = roof.bounds;
        Vector3 eye = new Vector3(area.center.x, area.min.y - 2, area.max.z - 1.5f);
        cameraView.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(new Vector3(.3f,-.35f,1)));
        yield return new WaitForSeconds(2);
        Require(weather.CameraSheltered,"Workshop roof was not detected from indoors");
        var rain = weather.transform.Find("Local rain").GetComponent<ParticleSystem>();
        var particles = new ParticleSystem.Particle[weather.ParticleBudget];
        for (int frame = 0; frame < 12; frame++)
        {
            yield return null;
            int count = rain.GetParticles(particles);
            for (int i = 0; i < count; i++)
            {
                Vector3 p = particles[i].position;
                if (p.y >= area.min.y || p.y < eye.y - 3) continue;
                if (p.x > area.min.x && p.x < area.max.x && p.z > area.min.z && p.z < area.max.z)
                    result.rainUnderRoof++;
                else if (p.z > area.max.z && (p-eye).sqrMagnitude < 18*18) result.rainBesideRoof++;
            }
        }
        result.roofProtected = result.rainUnderRoof == 0 && result.rainBesideRoof > 0;
        Require(result.roofProtected,"Rain entered the workshop or was absent outside");
        yield return Photo("02b-Workshop-rain-shelter");
    }
    float MaskSample(out float outside)
    {
        RenderTexture rt=vehicle.DropMask;var previous=RenderTexture.active;var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false,true);
        RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);tex.Apply();RenderTexture.active=previous;
        var p=vehicle.Windshield;float length=Mathf.Min(.72f,p.Height*.93f),sum=0;int count=0;
        for(int a=40;a<95;a+=8)for(float r=.35f;r<.85f;r+=.1f)
        {
            Vector2 uv=new Vector2(.14f,-.012f)+new Vector2(Mathf.Cos(a*Mathf.Deg2Rad)*length*r/p.width,Mathf.Sin(a*Mathf.Deg2Rad)*length*r/p.Height);
            sum+=tex.GetPixelBilinear(uv.x,uv.y).r;count++;
        }
        outside = tex.GetPixelBilinear(.96f,.92f).r;
        Destroy(tex);return sum/count;
    }
    float RunoffPeak()
    {
        RenderTexture rt=vehicle.DropMask;var previous=RenderTexture.active;var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false,true);
        RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);tex.Apply();RenderTexture.active=previous;
        float peak=0;foreach(var colour in tex.GetPixels())peak=Mathf.Max(peak,colour.g);Destroy(tex);return peak;
    }
    void CabinShaderCheck(string id)
    {
        // Render the real rain shader inside and outside the actual active cabin volume.
        var root=new GameObject("Temporary cabin rain GPU check");
        var viewObject=new GameObject("Temporary cabin rain verification camera");var view=viewObject.AddComponent<Camera>();
        view.enabled=false;view.cullingMask=1<<30;view.clearFlags=CameraClearFlags.SolidColor;view.backgroundColor=Color.black;
        view.orthographic=true;view.orthographicSize=.045f;view.nearClipPlane=.01f;view.farClipPlane=1;
        var quad=new GameObject("Rain verification patch");quad.layer=30;quad.transform.SetParent(root.transform,false);
        var mesh=new Mesh();mesh.vertices=new[]{new Vector3(-.03f,-.03f,0),new Vector3(.03f,-.03f,0),new Vector3(.03f,.03f,0),new Vector3(-.03f,.03f,0)};
        mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};mesh.colors=new[]{Color.white,Color.white,Color.white,Color.white};mesh.triangles=new[]{0,1,2,0,2,3};mesh.RecalculateBounds();
        quad.AddComponent<MeshFilter>().sharedMesh=mesh;
        var material=new Material(Resources.Load<Shader>("Weather/WeatherParticle"));material.SetFloat("_Shape",1);
        quad.AddComponent<MeshRenderer>().sharedMaterial=material;
        var target=new RenderTexture(40,40,16);var texture=new Texture2D(40,40,TextureFormat.RGB24,false,true);
        int maxInside=0,outside=0;
        try
        {
            Vector4 b=vehicle.CabinBounds;Vector3 eye=follow.DriverEyeLocal;
            var points=new[]{eye,new Vector3(-eye.x,eye.y,eye.z),new Vector3(0,eye.y,b.w+.32f),new Vector3(0,b.z-.12f,b.w+.5f),new Vector3(0,b.y+.25f,0)};
            foreach(var local in points)
            {
                Require(vehicle.IsInsideCabin(car.transform.TransformPoint(local)),"Cabin test point outside its vehicle "+id);
                int lit=CabinPixels(car.transform.TransformPoint(local),view,quad,target,texture);
                maxInside=Mathf.Max(maxInside,lit);
            }
            outside=CabinPixels(car.transform.TransformPoint(eye+Vector3.forward*3),view,quad,target,texture);
            Require(maxInside==0&&outside>30,"Rain entered cabin or outside control failed on "+id+": inside="+maxInside+" outside="+outside);
            result.cabinChecks.Add(id+" | 5 cabin regions: "+maxInside+" rain pixels | outside control: "+outside);
        }
        finally
        {
            root.SetActive(false);viewObject.SetActive(false);Destroy(root);Destroy(viewObject);Destroy(mesh);Destroy(material);Destroy(texture);target.Release();Destroy(target);
        }
    }
    int CabinPixels(Vector3 point,Camera view,GameObject quad,RenderTexture target,Texture2D texture)
    {
        quad.transform.SetPositionAndRotation(point,car.transform.rotation);
        view.transform.SetPositionAndRotation(point-car.transform.forward*.2f,car.transform.rotation);
        var previous=RenderTexture.active;
        try
        {
            view.targetTexture=target;view.Render();RenderTexture.active=target;
            texture.ReadPixels(new Rect(0,0,40,40),0,0);texture.Apply();int lit=0;
            foreach(var colour in texture.GetPixels32())if(colour.r+colour.g+colour.b>9)lit++;
            return lit;
        }
        finally{view.targetTexture=null;RenderTexture.active=previous;}
    }
    IEnumerator Photo(string name)
    {
        yield return new WaitForEndOfFrame();string path=Path.Combine(output,name+".png");ScreenCapture.CaptureScreenshot(path);result.photos.Add(path);yield return null;
    }
    void SetPhase(string phase){result.phase=phase;Write();Debug.Log("WEATHER QA "+phase);}
    void Write()=>File.WriteAllText(Path.Combine(output,"Windows-result.json"),JsonUtility.ToJson(result,true));
    void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    void Finish(bool passed,string error)
    {
        done=true;result.passed=passed;result.error=error;result.phase=passed?"Complete":"Failed";Write();
        Debug.Log("WEATHER WINDOWS QA "+(passed?"PASS":"FAIL")+" "+error);
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-weather-interactive")<0){NeonWeatherSettings.ClearDiagnosticPreferences();Application.Quit(passed?0:1);}
    }
}
