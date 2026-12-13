using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using NeonDistrict.LivingCity;

// Opt-in integration tests use the production scene, selection, controls and renderers.
[DefaultExecutionOrder(31000)]
public sealed class NeonLightingReviewQa : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    PrototypeCarController car;
    NeonVehicleLightingSystem lamps;
    Camera view;
    NeonCityLighting city;
    Vector3 origin;
    string output;
    bool brake, reverse, handbrake;
    bool driving;
    float drivePedal;
    float driveBrakeScale=1;
    bool failed;
    int failures;
    readonly StringBuilder checks = new StringBuilder("vehicle;check;passed;detail\n");
    readonly StringBuilder surfaces = new StringBuilder("vehicle;renderer;material;enabled;indices;center;size;emission\n");
    readonly StringBuilder performance = new StringBuilder("scenario;vehicles;lights;frames;medianMs;p95Ms;medianGpuMs;gpuSamples\n");
    readonly StringBuilder notes = new StringBuilder("vehicle;unconfirmed\n");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor) return;
        var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args,"-neon-lighting-review");
        if (i < 0 || i + 1 >= args.Length) return;
        var qa = new GameObject("Protected vehicle lighting integration review").AddComponent<NeonLightingReviewQa>();
        qa.output = Path.GetFullPath(args[i + 1]);
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output); Application.runInBackground = true;
        yield return Guard(Run());
    }
    IEnumerator Guard(IEnumerator run)
    {
        while (!failed)
        {
            bool more = false; object next = null; Exception error = null;
            try { more = run.MoveNext(); if (more) next = run.Current; } catch (Exception e) { error = e; }
            if (error != null) { failed=true;File.WriteAllText(Path.Combine(output,"FAILED.txt"),error.ToString()); Flush(); Debug.LogException(error); Application.Quit(1); yield break; }
            if (!more) yield break;
            if (next is IEnumerator nested) yield return Guard(nested); else yield return next;
        }
    }
    void Update(){LateUpdate();}
    void LateUpdate()
    {
        // Workshop traffic has a separate population service. Keep every
        // incidental motor out of fixed comparisons and driving probes.
        foreach(var incidental in FindObjectsByType<CityNpcMotor>(FindObjectsSortMode.None))incidental.gameObject.SetActive(false);
        if (car == null || lamps == null) return;
        Set("braking",brake); Set("handbraking",handbrake);
        if(driving)
        {
            Set("throttle",drivePedal);
            Set("brakePedalScale",driveBrakeScale);
            float error=Mathf.Clamp((origin.x-car.transform.position.x)*2-Mathf.DeltaAngle(0,car.transform.eulerAngles.y)*.4f,-6,6);
            Set("steering",car.SteeringInputForAngle(error));
        }
        else Set("displayReverse",reverse);
        lamps.RefreshLights();
    }
    void Set(string name, object value) { typeof(PrototypeCarController).GetField(name,Private).SetValue(car,value); }
    void Check(string id,string name,bool passed,string detail="")
    {
        checks.AppendLine($"{id};{name};{passed};{detail.Replace(';',',')}"); Flush();
        if (!passed) {failures++;Debug.LogWarning("LIGHTING CHECK FAILED " + id + " " + name + " " + detail);}
    }
    void Flush()
    {
        File.WriteAllText(Path.Combine(output,"checks.csv"),checks.ToString());
        File.WriteAllText(Path.Combine(output,"surfaces.csv"),surfaces.ToString());
        File.WriteAllText(Path.Combine(output,"performance.csv"),performance.ToString());
        File.WriteAllText(Path.Combine(output,"model-notes.csv"),notes.ToString());
    }
    IEnumerator Run()
    {
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
        for (int i=0;i<65;i++) yield return null;
        if (!NeonSaveSystem.IsDiagnosticRun || !NeonAudioOutput.TestMuted) throw new Exception("Diagnostic save/audio protection required");
        if (Screen.width != 1920 || Screen.height != 1080 || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) throw new Exception("Real 1080p framebuffer required");
        QualitySettings.SetQualityLevel(5,true); NeonGraphicsQuality.Apply(5); NeonGraphicsQuality.ApplyFrameLimit(-1,false);
        NeonWeatherSettings.SetRain(false);
        if(NeonWeatherSystem.Instance!=null)typeof(NeonWeatherSystem).GetField("<SurfaceWetness>k__BackingField",Private).SetValue(NeonWeatherSystem.Instance,0f);
        var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        File.WriteAllText(Path.Combine(output,"settings.txt"),$"Build={Application.buildGUID}\nGPU={SystemInfo.graphicsDeviceName}\nAPI={SystemInfo.graphicsDeviceType}\nFramebuffer={Screen.width}x{Screen.height}\nScale={pipeline.renderScale}\nQuality=Ultra\nAdditionalLightsPerObject={pipeline.maxAdditionalLightsCount}\n");
        car = FindFirstObjectByType<PrototypeCarController>();
        var pause = FindFirstObjectByType<NeonPauseMenu>();
        if (NeonPauseMenu.IsPaused) typeof(NeonPauseMenu).GetMethod("Resume",Private).Invoke(pause,null);
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar",Private).Invoke(walker,null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) villa.LeaveVilla();
        Time.timeScale = 1;
        var traffic = FindAnyObjectByType<CityWorldTraffic>(); if (traffic != null) traffic.AutomaticPopulation=false;
        var workshopTraffic=FindAnyObjectByType<CitySimulation>();if(workshopTraffic!=null)workshopTraffic.AutomaticPopulation=false;
        // Keep the single-car comparisons free of incidental moving traffic.
        // The explicit eight-model/load scenarios below create their own cars.
        foreach(var motor in FindObjectsByType<CityNpcMotor>(FindObjectsSortMode.None))motor.gameObject.SetActive(false);
        var body = car.GetComponent<Rigidbody>(); body.linearVelocity=body.angularVelocity=Vector3.zero;body.isKinematic=true;
        car.enabled=true;car.EngineRunning=true;
        origin = new Vector3(3.5f,NeonOpenWorldRoads.RoadHeight+.82f,100f);
        body.position=origin;body.rotation=Quaternion.identity;car.transform.SetPositionAndRotation(origin,Quaternion.identity);Physics.SyncTransforms();
        yield return NeonWorldLoading.Prepare(origin);
        if (!NeonWorldLoading.Succeeded) throw new Exception("Production road not loaded");
        foreach(var ambient in FindObjectsByType<CityVehiclePresentation>(FindObjectsSortMode.None))ambient.gameObject.SetActive(false);
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();follow.enabled=false;view=follow.GetComponent<Camera>();view.enabled=true;view.targetTexture=null;
        city=FindFirstObjectByType<NeonCityLighting>();
        var selection=car.GetComponent<VillaVehicleSelection>();lamps=car.GetComponent<NeonVehicleLightingSystem>();
        bool trafficOnly=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-lighting-traffic-only")>=0;
        var reviewArgs=Environment.GetCommandLineArgs();int filterIndex=Array.IndexOf(reviewArgs,"-neon-lighting-vehicle");
        string[] selected=filterIndex>=0&&filterIndex+1<reviewArgs.Length?reviewArgs[filterIndex+1].Split(','):null;
        var reviewFleet=trafficOnly?new List<string>():new List<string>(GarageVehicleCollection.StandardFleetIds);
        // Put the optical calibration cases first for immediate native review;
        // every current driveable still runs exactly once.
        foreach(string priority in new[]{"ferrari_laferrari","nissan_skyline_rb26"})if(reviewFleet.Remove(priority))reviewFleet.Insert(0,priority);
        foreach (string id in reviewFleet)
        {
            if(selected!=null&&Array.IndexOf(selected,id)<0)continue;
            File.WriteAllText(Path.Combine(output,"progress.txt"),id);
            if (!(bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private).Invoke(selection,new object[]{id,false})) throw new Exception("Selection failed " + id);
            car.enabled=true;car.EngineRunning=true;brake=reverse=handbrake=false;car.ClearDriverInput();
            yield return Frames(4);lamps.ResetForVehicleSelection();
            city.SetNight(false);yield return Reflections();
            lamps.SetControls(false,false,false,true,false);yield return Frames(3);
            View(false);yield return Photo(id+"-day-front");View(true);yield return Photo(id+"-day-rear");
            lamps.ResetForVehicleSelection();yield return Frames(3);View(false);yield return Photo(id+"-day-drl");View(true);yield return Photo(id+"-day-rear-drl");
            if(id=="ferrari_laferrari")
            {
                int count=0;bool dark=true;
                foreach(var renderer in car.GetComponentsInChildren<Renderer>())foreach(var material in renderer.sharedMaterials)
                    if(material!=null&&material.name.StartsWith("Controlled imported lamp base",StringComparison.Ordinal)){count++;dark&=MaterialPower(material)<.001f;}
                Check(id,"imported rear emitters do not remain permanently lit",count>=3&&dark,"Controlled source slots="+count);
            }
            if(id=="nissan_skyline_rb26")
            {
                var mapped=typeof(NeonVehicleLightingSystem).GetField("r34Tail",Private).GetValue(lamps) as Material;
                Check(id,"original rear lens maps retained",mapped!=null&&mapped.HasProperty("normalTexture")&&mapped.GetTexture("normalTexture")!=null&&mapped.HasProperty("emissiveTexture")&&mapped.GetTexture("emissiveTexture")!=null);
            }
            if(id=="bmw_m8_f92")
            {
                Check(id,"original M8 front chambers separated",(bool)typeof(NeonVehicleLightingSystem).GetField("m8OriginalHead",Private).GetValue(lamps));
                Check(id,"original M8 reverse chamber controlled",(bool)typeof(NeonVehicleLightingSystem).GetField("m8OriginalReverse",Private).GetValue(lamps));
            }
            if(id=="bmw_m4_f82")Check(id,"original F82 DRL controlled",(bool)typeof(NeonVehicleLightingSystem).GetField("f82OriginalDrl",Private).GetValue(lamps));
            lamps.SetControls(false,false,false,true,true);lamps.SetControls(false,false,false,true,false);
            lamps.SetControls(false,false,false,true,false);
            Check(id,"light off clears latched high beam",lamps.HeadlightsOn&&!lamps.HighBeamOn);
            lamps.ResetForVehicleSelection();
            lamps.SetControls(false,false,false,true,false);city.TransitionToNight(true);
            yield return new WaitForSecondsRealtime(1.8f);
            View(false);yield return Photo(id+"-dusk-front");View(true);yield return Photo(id+"-dusk-rear");
            while(city.IsTransitioning)yield return null;
            city.SetNight(true);yield return Reflections();yield return Frames(3);
            View(false);yield return Photo(id+"-night-front");View(true);yield return Photo(id+"-night-rear");
            FarView(false);yield return Photo(id+"-night-front-far");FarView(true);yield return Photo(id+"-night-rear-far");
            float lowRange=0;var rig=car.transform.Find("Vehicle lights");
            foreach (string side in new[]{"Left ","Right "})
            {
                var beam=rig.Find(side+"headlight beam").GetComponent<Light>();lowRange=beam.range;
                Check(id,side+"low beam",beam.enabled&&beam.cookie!=null&&beam.range>=65&&Mathf.Abs(beam.color.b-beam.color.r)<.2f);
            }
            RoadView();yield return Photo(id+"-road-low");
            lamps.SetControls(false,false,false,false,true);yield return Frames(3);
            Check(id,"high beam",lamps.HighBeamOn&&rig.Find("Left headlight beam").GetComponent<Light>().range>lowRange);
            yield return Photo(id+"-road-high");View(false);yield return Photo(id+"-night-high");
            lamps.SetControls(false,false,false,false,true);yield return Frames(2);
            float tailPower=EmissionPower(car.transform),centerPower=CenterBrakePower(id);
            brake=true;yield return Frames(4);View(true);Check(id,"service brake",lamps.BrakeLightsOn);yield return Photo(id+"-brake");
            Check(id,"brake changes visible emission",EmissionPower(car.transform)>tailPower+.03f);
            if(centerPower>=0)Check(id,"third brake emission",CenterBrakePower(id)>centerPower+.01f);
            else {notes.AppendLine(id+";No separately identified third-stop source in this import. Visual/OEM validation remains open.");Flush();}
            brake=false;handbrake=true;yield return Frames(4);Check(id,"hard/hand brake",lamps.BrakeLightsOn);yield return Photo(id+"-handbrake");
            handbrake=false;yield return Frames(3);Check(id,"brake release retains tail",!lamps.BrakeLightsOn&&lamps.HeadlightsOn);
            Check(id,"tail restored after braking",Mathf.Abs(EmissionPower(car.transform)-tailPower)<.03f);
            float neutralPower=EmissionPower(car.transform);
            reverse=true;yield return Frames(3);Check(id,"reverse engaged",lamps.ReverseLightsOn);yield return Photo(id+"-reverse");
            Check(id,"reverse changes visible emission",EmissionPower(car.transform)>neutralPower+.03f,lamps.ReverseUsesInferredChamber?"Original continuous optic, reverse segment assignment inferred; OEM chamber validation remains open":"");
            reverse=false;yield return Frames(3);Check(id,"reverse disengaged",!lamps.ReverseLightsOn);
            foreach(int signal in new[]{-1,1,0})
            {
                lamps.ResetForVehicleSelection();lamps.SetControls(signal<0,signal>0,signal==0,true,false);
                yield return BlinkPhase(true);Time.timeScale=0;yield return Frames(2);View(true);yield return Photo(id+"-signal-"+signal+"-rear");View(false);yield return Photo(id+"-signal-"+signal+"-front");Time.timeScale=1;
                Check(id,"indicator "+signal,lamps.LeftIndicatorOn==(signal<=0)&&lamps.RightIndicatorOn==(signal>=0));
                yield return BlinkPhase(false);Time.timeScale=0;yield return Frames(2);yield return Photo(id+"-signal-"+signal+"-off");Time.timeScale=1;
            }
            lamps.ResetForVehicleSelection();lamps.SetControls(false,false,true,true,false);brake=reverse=true;yield return Frames(3);View(true);yield return Photo(id+"-combination");
            Check(id,"combined brake/reverse/hazard/low",lamps.BrakeLightsOn&&lamps.ReverseLightsOn&&lamps.HazardOn&&lamps.HeadlightsOn);
            brake=reverse=false;lamps.ResetForVehicleSelection();
            var parking=lamps.GetType().GetMethod("SetParkingLights");
            if(parking!=null)
            {
                parking.Invoke(lamps,new object[]{true});yield return Frames(3);View(false);yield return Photo(id+"-parking-front");View(true);yield return Photo(id+"-parking-rear");
                Check(id,"parking has no road beams",!rig.Find("Left headlight beam").GetComponent<Light>().enabled);
                lamps.SetControls(false,false,false,true,false);
                var fog=lamps.GetType().GetMethod("SetRearFog");fog?.Invoke(lamps,new object[]{true});yield return Frames(3);yield return Photo(id+"-rear-fog");
                var fogAvailable=lamps.GetType().GetProperty("RearFogAvailable");
                var inferred=lamps.GetType().GetProperty("RearFogUsesInferredChamber");
                Check(id,"rear fog geometry",fogAvailable!=null&&(bool)fogAvailable.GetValue(lamps),inferred!=null&&(bool)inferred.GetValue(lamps)?"Original combination lamp; regional chamber assignment inferred, requires OEM review":"Named/original separate lamp");
                Check(id,"fog cannot survive all lights off",FogInterlock());
            }
            else Check(id,"parking and fog",false,"Not implemented in baseline");
            Audit(id,car.transform);
            lamps.ResetForVehicleSelection();lamps.SetControls(false,false,false,true,false);
            if(NeonWeatherSystem.Instance!=null)
            {
                NeonWeatherSettings.SetRainPercent(60);NeonWeatherSettings.SetRain(true);
                typeof(NeonWeatherSystem).GetField("<SurfaceWetness>k__BackingField",Private).SetValue(NeonWeatherSystem.Instance,.8f);
                yield return new WaitForSeconds(1.1f);
                View(false);yield return Photo(id+"-rain-front");View(true);yield return Photo(id+"-rain-rear");
                Check(id,"rain lighting coexistence",lamps.HeadlightsOn&&NeonWeatherSystem.Wetness>.5f);
                NeonWeatherSettings.SetRain(false);typeof(NeonWeatherSystem).GetField("<SurfaceWetness>k__BackingField",Private).SetValue(NeonWeatherSystem.Instance,0f);
            }
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-lighting-drive-check")>=0)yield return DriveProbe(id,body);
            lamps.ResetForVehicleSelection();car.EngineRunning=false;yield return Frames(3);Check(id,"engine off disables DRL",!lamps.DaytimeRunningLightsOn);
            if(id=="bmw_m4_f82"||id=="bmw_m8_f92")
            {
                float power=0;foreach(var renderer in car.GetComponentsInChildren<Renderer>())foreach(var material in renderer.sharedMaterials)
                    if(material!=null&&(material.name.Contains("original Running")||material.name.StartsWith("Controlled imported lamp base Front DRL",StringComparison.Ordinal)))power+=MaterialPower(material);
                Check(id,"original DRL emitter switches off with engine",power<.001f);
            }
            View(false);yield return Photo(id+"-engine-off-front");car.EngineRunning=true;
            Debug.Log("LIGHTING REVIEW FINISHED " + id);
        }
        if(!trafficOnly&&selected==null)yield return TunnelProbe(body,selection);
        var visiblePlayer=new List<Renderer>();
        foreach(var renderer in car.GetComponentsInChildren<Renderer>())if(renderer.enabled){visiblePlayer.Add(renderer);renderer.enabled=false;}
        body.position=origin+Vector3.right*18;car.transform.position=body.position;Physics.SyncTransforms();lamps.ResetForVehicleSelection();
        yield return Frames(3);
        foreach (string id in CityTrafficVehicleCatalog.Ids)
        {
            if(Array.IndexOf(reviewArgs,"-neon-lighting-skip-traffic")>=0)break;
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-lighting-traffic-before")>=0)
            {yield return OriginalTrafficPhotos(id);continue;}
            var root=new GameObject("Traffic lamp review " + id);root.transform.position=origin;
            var trafficView=CityVehiclePresentation.Create(root.transform,id,4,1.8f);
            city.SetNight(false);yield return Reflections();trafficView.Apply(0,0,false,0,false);yield return Frames(3);
            View(false);yield return Photo(id+"-day-front");View(true);yield return Photo(id+"-day-rear");
            city.SetNight(true);yield return Reflections();trafficView.Apply(0,0,false,0,false);yield return Frames(3);
            View(false);yield return Photo(id+"-night-front");View(true);yield return Photo(id+"-night-rear");
            float tailPower=EmissionPower(root.transform);
            trafficView.Apply(0,0,true,0,false);yield return Frames(3);yield return Photo(id+"-brake");
            Check(id,"traffic brake emission",EmissionPower(root.transform)>tailPower+.03f);
            trafficView.Apply(0,0,false,0,false);yield return Frames(3);
            Check(id,"traffic brake releases to tail",Mathf.Abs(EmissionPower(root.transform)-tailPower)<.03f);
            trafficView.Apply(0,0,false,0,true);yield return Frames(3);yield return Photo(id+"-reverse");
            Check(id,"traffic reverse emission",EmissionPower(root.transform)>tailPower+.03f);
            trafficView.Apply(0,0,true,2,true);yield return BlinkPhase(true);Time.timeScale=0;yield return Frames(2);yield return Photo(id+"-brake-reverse-hazard");Time.timeScale=1;
            foreach(int signal in new[]{-1,1,2})
            {
                trafficView.Apply(0,0,false,signal,false);yield return BlinkPhase(true);Time.timeScale=0;yield return Frames(2);
                float onPower=EmissionPower(root.transform);var quadrants=IndicatorQuadrants(root.transform);View(false);yield return Photo(id+"-signal-"+signal+"-front");View(true);yield return Photo(id+"-signal-"+signal+"-rear");Time.timeScale=1;
                yield return BlinkPhase(false);Time.timeScale=0;yield return Frames(2);
                Check(id,"traffic indicator emission "+signal,onPower>EmissionPower(root.transform)+.03f);
                var dark=IndicatorQuadrants(root.transform);
                for(int q=0;q<4;q++)
                {
                    bool expected=signal==2||(q%2==0?signal<0:signal>0);
                    Check(id,"traffic indicator "+signal+" "+(q<2?"front ":"rear ")+(q%2==0?"left":"right"),expected?quadrants[q]>dark[q]+.03f:Mathf.Abs(quadrants[q]-dark[q])<.03f);
                }
                yield return Photo(id+"-signal-"+signal+"-off");Time.timeScale=1;
            }
            Check(id,"traffic model and lamps",trafficView.ModelAvailable&&trafficView.LampCount>=4);
            Audit(id,root.transform);Destroy(root);yield return Frames(2);
        }
        foreach(var renderer in visiblePlayer)if(renderer!=null)renderer.enabled=true;
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-lighting-captures-only")<0&&failures==0)
        {
            yield return WaitForExclusiveMeasurement();
            yield return TrafficPerformance();
        }
        Flush();File.WriteAllText(Path.Combine(output,"COMPLETE.txt"),"Vehicle review completed. Failed checks="+failures+". See checks.csv; screenshot presence is not visual approval.");
        if(Array.IndexOf(reviewArgs,"-neon-lighting-review-hold")>=0)
        {
            typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private).Invoke(selection,new object[]{"bmw_m4_g82",false});
            body.position=origin;body.rotation=Quaternion.identity;car.transform.SetPositionAndRotation(origin,Quaternion.identity);Physics.SyncTransforms();
            brake=reverse=handbrake=driving=false;car.ClearDriverInput();lamps.ResetForVehicleSelection();car.EngineRunning=true;city.SetNight(true);yield return Reflections();View(true);
            File.WriteAllText(Path.Combine(output,"MANUAL-READY.txt"),"Protected fixed rear camera; QA input overrides disabled. Native F4/F5/L/K/Q/I/X/Space input can now be inspected.");
            enabled=false;yield break;
        }
        Application.Quit(failures==0?0:2);
    }
    bool FogInterlock()
    {
        if(!lamps.HeadlightsOn)lamps.SetControls(false,false,false,true,false);
        lamps.SetControls(false,false,false,true,false);var prop=lamps.GetType().GetProperty("RearFogOn");return !lamps.HeadlightsOn&&prop!=null&&!(bool)prop.GetValue(lamps);
    }
    IEnumerator OriginalTrafficPhotos(string id)
    {
        // Static replay of the pre-overhaul production bindings. No new
        // traffic optics run on this original prepared prefab instance.
        var spec=CityTrafficVehicleCatalog.Get(id);var model=Instantiate(spec.Prefab);model.name="Original traffic lighting replay "+id;model.transform.position=origin;
        foreach(var collider in model.GetComponentsInChildren<Collider>())collider.enabled=false;
        foreach(var script in model.GetComponentsInChildren<MonoBehaviour>())script.enabled=false;
        foreach(var light in model.GetComponentsInChildren<Light>())light.enabled=false;
        foreach(var audio in model.GetComponentsInChildren<AudioSource>())audio.Stop();
        if(spec.PaintVariants!=null&&spec.PaintVariants.Length>1)
        {
            var renderer=model.transform.Find(spec.BodyRendererPath)?.GetComponent<Renderer>();
            if(renderer!=null){var materials=renderer.sharedMaterials;if(spec.PaintMaterialSlot>=0&&spec.PaintMaterialSlot<materials.Length){materials[spec.PaintMaterialSlot]=spec.PaintVariants[1];renderer.sharedMaterials=materials;}}
        }
        foreach(var binding in spec.Lamps)
        {
            var renderer=model.transform.Find(binding.RendererPath)?.GetComponent<Renderer>();if(renderer==null)continue;
            bool on=binding.Kind!=CityTrafficLampKind.Brake&&binding.Kind!=CityTrafficLampKind.Reverse&&binding.Kind!=CityTrafficLampKind.IndicatorLeft&&binding.Kind!=CityTrafficLampKind.IndicatorRight;
            renderer.sharedMaterial=on?binding.OnMaterial:binding.OffMaterial;
        }
        foreach(bool night in new[]{false,true})
        {city.SetNight(night);yield return Reflections();View(false);yield return Photo(id+(night?"-night-front":"-day-front"));View(true);yield return Photo(id+(night?"-night-rear":"-day-rear"));}
        Check(id,"original traffic replay",true,"Unmodified prepared prefab and pre-overhaul binding states; native static before comparison");
        Audit(id,model.transform);Destroy(model);yield return Frames(2);
    }
    IEnumerator DriveProbe(string id,Rigidbody body)
    {
        brake=reverse=handbrake=false;driving=true;drivePedal=0;
        car.ResetDrivetrainForVehicleSelection();Set("manualTransmission",false);car.EngineRunning=true;
        body.isKinematic=false;body.position=origin;body.rotation=Quaternion.identity;body.linearVelocity=body.angularVelocity=Vector3.zero;
        driveBrakeScale=1;brake=true;yield return new WaitForSeconds(1.2f);brake=false;
        float until=Time.time+5,max=0;drivePedal=1;
        while(Time.time<until&&car.SpeedKmh<28){max=Mathf.Max(max,car.SpeedKmh);yield return null;}
        Check(id,"drive without spurious brake",max>8&&!lamps.BrakeLightsOn,"peak km/h="+max.ToString("F1"));
        drivePedal=0;brake=true;driveBrakeScale=.35f;yield return new WaitForSeconds(.7f);
        Check(id,"normal service braking lamps",lamps.BrakeLightsOn);
        driveBrakeScale=1;until=Time.time+4;
        while(Time.time<until&&car.SpeedKmh>.8f)yield return null;
        Check(id,"strong braking and stop",lamps.BrakeLightsOn&&car.SpeedKmh<2);
        Vector3 saved=origin;origin=car.transform.position;View(true);yield return Photo(id+"-driving-brake");origin=saved;
        brake=false;drivePedal=-.45f;until=Time.time+3;
        while(Time.time<until&&(car.GearLabel!="R"||car.SpeedKmh<3))yield return null;
        Check(id,"actual automatic reverse selection",car.GearLabel=="R"&&lamps.ReverseLightsOn&&car.SpeedKmh>1);
        origin=car.transform.position;View(true);yield return Photo(id+"-driving-reverse");origin=saved;
        driving=false;drivePedal=0;brake=reverse=handbrake=false;car.ClearDriverInput();car.ResetDrivetrainForVehicleSelection();
        body.linearVelocity=body.angularVelocity=Vector3.zero;body.isKinematic=true;body.position=origin;body.rotation=Quaternion.identity;car.transform.SetPositionAndRotation(origin,Quaternion.identity);Physics.SyncTransforms();
        yield return Frames(3);
    }
    IEnumerator TunnelProbe(Rigidbody body,VillaVehicleSelection selection)
    {
        var saved=origin;origin=new Vector3(-500,NeonPhase5A3Highway.HighwayY(-500)+.82f,NeonPhase5A3Highway.CenterZ(-500)+6);
        body.position=origin;body.rotation=Quaternion.Euler(0,90,0);car.transform.SetPositionAndRotation(origin,body.rotation);Physics.SyncTransforms();
        yield return NeonWorldLoading.Prepare(origin);if(!NeonWorldLoading.Succeeded)throw new Exception("Tunnel world preparation failed");
        typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private).Invoke(selection,new object[]{"bmw_m4_g82",false});car.enabled=true;car.EngineRunning=true;
        lamps.ResetForVehicleSelection();lamps.SetControls(false,false,false,true,false);city.SetNight(false);yield return Reflections();yield return Frames(15);
        Check("environment","tunnel roof exists",Physics.Raycast(origin+Vector3.up,Vector3.up,12,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore));
        view.fieldOfView=60;Vector3 eye=origin-car.transform.forward*8+Vector3.up*2.2f;view.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(origin+car.transform.forward*10-eye));
        yield return Photo("environment-tunnel-low");lamps.SetControls(false,false,false,false,true);yield return Frames(3);yield return Photo("environment-tunnel-high");
        Check("environment","tunnel low and high controls",lamps.HeadlightsOn&&lamps.HighBeamOn);
        origin=saved;body.position=origin;body.rotation=Quaternion.identity;car.transform.SetPositionAndRotation(origin,Quaternion.identity);Physics.SyncTransforms();
        yield return NeonWorldLoading.Prepare(origin);if(!NeonWorldLoading.Succeeded)throw new Exception("Road return preparation failed");
    }
    static float EmissionPower(Transform root)
    {
        float power=0;
        foreach(var r in root.GetComponentsInChildren<Renderer>())
        {
            if(!r.enabled||!r.gameObject.activeInHierarchy)continue;
            foreach(var m in r.sharedMaterials)
            {
                if(m==null)continue;string p=m.HasProperty("_EmissionColor")?"_EmissionColor":m.HasProperty("emissiveFactor")?"emissiveFactor":null;
                if(p!=null)power+=m.GetColor(p).maxColorComponent;
            }
        }
        return power;
    }
    static float MaterialPower(Material material)
    {
        if(material==null)return 0;
        return material.HasProperty("_EmissionColor")?material.GetColor("_EmissionColor").maxColorComponent:material.HasProperty("emissiveFactor")?material.GetColor("emissiveFactor").maxColorComponent:0;
    }
    static float[] IndicatorQuadrants(Transform root)
    {
        var result=new float[4];
        foreach(var renderer in root.GetComponentsInChildren<Renderer>())
        {
            if(!renderer.enabled||!renderer.gameObject.activeInHierarchy)continue;
            var filter=renderer.GetComponent<MeshFilter>();var mesh=filter!=null?filter.sharedMesh:null;if(mesh==null||!mesh.isReadable)continue;
            var materials=renderer.sharedMaterials;var matrix=root.worldToLocalMatrix*filter.transform.localToWorldMatrix;Vector3[] vertices=null;
            for(int sub=0;sub<mesh.subMeshCount&&sub<materials.Length;sub++)
            {
                var material=materials[sub];if(material==null)continue;
                Color colour=material.HasProperty("_EmissionColor")?material.GetColor("_EmissionColor"):material.HasProperty("emissiveFactor")?material.GetColor("emissiveFactor"):Color.black;
                if(colour.r<.03f||colour.g<colour.r*.05f||colour.g>colour.r*.75f||colour.b>colour.r*.15f)continue;
                if(vertices==null)vertices=mesh.vertices;var triangles=mesh.GetTriangles(sub);var found=new bool[4];
                for(int i=0;i+2<triangles.Length;i+=3)
                {
                    Vector3 point=matrix.MultiplyPoint3x4((vertices[triangles[i]]+vertices[triangles[i+1]]+vertices[triangles[i+2]])/3);
                    if(Mathf.Abs(point.x)<.1f||Mathf.Abs(point.z)<.8f)continue;
                    found[(point.z>0?0:2)+(point.x<0?0:1)]=true;
                }
                for(int q=0;q<4;q++)if(found[q])result[q]+=colour.maxColorComponent;
            }
        }
        return result;
    }
    float CenterBrakePower(string id)
    {
        var central=typeof(NeonVehicleLightingSystem).GetField("centerBrake",Private).GetValue(lamps) as Renderer;
        if(central!=null)return central.enabled?MaterialPower(central.sharedMaterial):0;
        if(id=="bmw")
        {
            var adapter=car.GetComponentInChildren<E92GtsLightVisuals>();
            if(adapter!=null)return MaterialPower(typeof(E92GtsLightVisuals).GetField("center",Private).GetValue(adapter) as Material);
        }
        foreach(var renderer in car.GetComponentsInChildren<Renderer>())
        {
            if(!renderer.enabled)continue;
            if(id=="bmw_m5_f90"&&renderer.name=="Object_126")return MaterialPower(renderer.sharedMaterial);
        }
        return -1;
    }
    IEnumerator Frames(int count){for(int i=0;i<count;i++)yield return null;}
    IEnumerator BlinkPhase(bool on)
    {
        while (true)
        {
            float phase=NeonVehicleLightProfile.BlinkPhase;
            if(on?phase>.02f&&phase<.15f:phase>.55f&&phase<.67f)
            {
                // Freeze in the observing coroutine itself. Returning to the
                // parent first can cross the blink edge on a slow GPU frame.
                Time.timeScale=0;yield break;
            }
            yield return null;
        }
    }
    IEnumerator Reflections()
    {
        double until=Time.realtimeSinceStartupAsDouble+35;do{yield return null;}while(!city.SkyReflectionReady&&Time.realtimeSinceStartupAsDouble<until);
        if(!city.SkyReflectionReady)throw new Exception("Reflection timeout");yield return Frames(3);
    }
    void View(bool rear)
    {
        view.fieldOfView=48;Vector3 eye=origin+(rear?new Vector3(2.35f,1,-4.7f):new Vector3(-2.35f,1.05f,4.7f));
        view.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(origin+new Vector3(0,.05f,rear?-1.4f:1.45f)-eye));
    }
    void RoadView(){view.fieldOfView=60;Vector3 eye=origin+new Vector3(0,2.2f,-8.8f);view.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(origin+new Vector3(0,.35f,8)-eye));}
    void FarView(bool rear){view.fieldOfView=48;Vector3 eye=origin+new Vector3(rear?6:-6,2,rear?-16:16);view.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(origin-eye));}
    IEnumerator Photo(string name)
    {
        yield return new WaitForEndOfFrame();var image=ScreenCapture.CaptureScreenshotAsTexture();
        if(image.width!=1920||image.height!=1080)throw new Exception("Capture resolution changed");
        File.WriteAllBytes(Path.Combine(output,name+".png"),image.EncodeToPNG());Destroy(image);
    }
    void Audit(string id,Transform root)
    {
        foreach(var f in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var r=f.GetComponent<Renderer>();if(r==null||f.sharedMesh==null)continue;
            if(!r.gameObject.activeInHierarchy)continue;
            foreach(var m in r.sharedMaterials)
            {
                if(m==null)continue;string label=(r.name+" "+m.name).ToLowerInvariant();
                if(!label.Contains("light")&&!label.Contains("lamp")&&!label.Contains("tail")&&!label.Contains("brake")&&!label.Contains("signal")&&!label.Contains("indicator")&&!label.Contains("reverse")&&!label.Contains("guide"))continue;
                Color e=m.HasProperty("_EmissionColor")?m.GetColor("_EmissionColor"):m.HasProperty("emissiveFactor")?m.GetColor("emissiveFactor"):Color.black;
                long count=0;for(int s=0;s<f.sharedMesh.subMeshCount;s++)count+=f.sharedMesh.GetIndexCount(s);
                surfaces.AppendLine($"{id};{r.name};{m.name};{r.enabled};{count};{root.InverseTransformPoint(r.bounds.center)};{r.bounds.size};{e}");
            }
        }
        Flush();
    }
    IEnumerator WaitForExclusiveMeasurement()
    {
        int OtherTests()
        {
            int count=0;using(var current=System.Diagnostics.Process.GetCurrentProcess())
            {
                foreach(string name in new[]{current.ProcessName,"Unity","Unity.com"})
                    foreach(var process in System.Diagnostics.Process.GetProcessesByName(name))
                        using(process){if(process.Id!=current.Id)count++;}
            }
            return count;
        }
        if(OtherTests()>0)
        {
            // A paused render avoids contaminating another test's GPU work.
            // Keep this diagnostic session open until the benchmark is valid.
            view.enabled=false;Application.targetFrameRate=2;
            while(OtherTests()>0)
            {
                File.WriteAllText(Path.Combine(output,"waiting-for-measurement.txt"),"Other game/editor processes are active. Main camera disabled; waiting for an uncontended GPU measurement. "+DateTime.UtcNow.ToString("o"));
                yield return new WaitForSecondsRealtime(1);
            }
            view.enabled=true;NeonGraphicsQuality.ApplyFrameLimit(-1,false);
        }
        File.WriteAllText(Path.Combine(output,"measurement-session.txt"),"No other Neon District player or Unity editor at benchmark start; native scale, uncapped. "+DateTime.UtcNow.ToString("o"));
    }
    IEnumerator TrafficPerformance()
    {
        var roots=new List<GameObject>();city.SetNight(true);yield return Reflections();
        var playerBody=car.GetComponent<Rigidbody>();playerBody.position=origin+new Vector3(7,0,-3);car.transform.position=playerBody.position;Physics.SyncTransforms();lamps.ResetForVehicleSelection();lamps.SetControls(false,false,false,true,false);
        for(int i=0;i<8;i++){var root=new GameObject("Lighting load vehicle "+i);root.transform.position=origin+new Vector3((i%2)*3.5f,0,(i/2)*7);var v=CityVehiclePresentation.Create(root.transform,CityTrafficVehicleCatalog.Ids[i%CityTrafficVehicleCatalog.Ids.Length],4,1.8f);v.Apply(0,0,true,0,true);roots.Add(root);}
        var pipeline=QualitySettings.renderPipeline as UniversalRenderPipelineAsset;int originalLimit=pipeline.maxAdditionalLightsCount;
        RoadView();
        foreach(int limit in new[]{4,8})
        {
            pipeline.maxAdditionalLightsCount=limit;
            foreach(var root in roots)foreach(var l in root.GetComponentsInChildren<Light>(true))l.gameObject.SetActive(true);
            yield return Frames(80);yield return Photo("traffic-budget-"+limit+"-lit");yield return Measure("nine-vehicles-limit-"+limit+"-lit",roots);
            foreach(var root in roots)foreach(var l in root.GetComponentsInChildren<Light>())l.gameObject.SetActive(false);
            yield return Frames(40);yield return Photo("traffic-budget-"+limit+"-no-projection");yield return Measure("nine-vehicles-limit-"+limit+"-no-projection",roots);
        }
        pipeline.maxAdditionalLightsCount=originalLimit;
        foreach(var root in roots)Destroy(root);lamps.ResetForVehicleSelection();
    }
    IEnumerator Measure(string scenario,List<GameObject> roots)
    {
        var times=new List<float>();var gpu=new List<double>();var timings=new FrameTiming[1];
        for(int i=0;i<180;i++)
        {
            FrameTimingManager.CaptureFrameTimings();yield return null;times.Add(Time.unscaledDeltaTime*1000);
            if(FrameTimingManager.GetLatestTimings(1,timings)>0&&timings[0].gpuFrameTime>0)gpu.Add(timings[0].gpuFrameTime);
        }
        times.Sort();gpu.Sort();int lights=0;foreach(var root in roots)foreach(var l in root.GetComponentsInChildren<Light>())if(l.enabled&&l.gameObject.activeInHierarchy)lights++;
        foreach(var light in car.GetComponentsInChildren<Light>())if(light.enabled&&light.gameObject.activeInHierarchy)lights++;
        performance.AppendLine(FormattableString.Invariant($"{scenario};{roots.Count+1};{lights};{times.Count};{times[times.Count/2]:F3};{times[(int)(times.Count*.95f)]:F3};{(gpu.Count>0?gpu[gpu.Count/2]:-1):F3};{gpu.Count}"));Flush();
    }
}

