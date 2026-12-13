using System;
using System.Collections;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Explicit diagnostic run: save protection is mandatory and the player exits afterwards.
[DefaultExecutionOrder(15001)]
public sealed class NeonFleetLedWindowsQa : MonoBehaviour
{
    const string Flag="-neon-fleet-led-qa";
    const string AppearanceFlag="-neon-fleet-appearance-qa";
    internal static readonly bool UseOriginalMaterials = Array.IndexOf(Environment.GetCommandLineArgs(),
        "-neon-fleet-legacy-materials") >= 0;
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    string output;
    bool appearance;
    private PrototypeCarController inspectedCar;
    private NeonVehicleLightingSystem inspectedLights;
    private bool inspectedBrake;
    private void LateUpdate()
    {
        if (!inspectedBrake || inspectedCar == null) return;
        typeof(PrototypeCarController).GetField("braking",Private).SetValue(inspectedCar,true);
        inspectedLights.RefreshLights();
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor)return;
        var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,Flag);
        bool full=i<0;
        if(full)i=Array.IndexOf(args,AppearanceFlag);
        if(i<0||i+1>=args.Length)return;
        var qa=new GameObject("Opt-in fleet Windows QA").AddComponent<NeonFleetLedWindowsQa>();
        qa.output=args[i+1];qa.appearance=full;
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);Application.runInBackground=true;var run=appearance?RunAppearance():Run();
        while(true)
        {
            bool more;object value=null;Exception error=null;
            try{more=run.MoveNext();if(more)value=run.Current;}catch(Exception e){more=false;error=e;}
            if(error!=null){File.WriteAllText(Path.Combine(output,"result.txt"),"FAIL "+error);Debug.LogError("FLEET LED WINDOWS FAIL "+error);Application.Quit(1);yield break;}
            if(!more){File.WriteAllText(Path.Combine(output,"result.txt"),appearance
                ? "Complete. Inspect materials.csv, drive.csv and the 1080p images for individual results."
                : "PASS " + GarageVehicleCollection.StandardFleetIds.Count + " current vehicles; native Ultra day/night images, low/high beams, tail/brake/turn states; save protection; static inspection, no manual drive.");Debug.Log("FLEET WINDOWS QA COMPLETE");Application.Quit(0);yield break;}
            yield return value;
        }
    }
    IEnumerator RunAppearance()
    {
        var traffic=FindAnyObjectByType<NeonDistrict.LivingCity.CityWorldTraffic>();
        if(traffic!=null)traffic.AutomaticPopulation=false;
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
        for(int i=0;i<45;i++)yield return null;
        Require(NeonSaveSystem.IsDiagnosticRun&&Screen.width==1920&&Screen.height==1080,"Protected 1080p framebuffer required");
        int quality = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-fleet-appearance-native") >= 0
            ? QualitySettings.names.Length - 1 : 2;
        QualitySettings.SetQualityLevel(quality,true);NeonGraphicsQuality.Apply(quality);
        var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        File.WriteAllText(Path.Combine(output,"settings.txt"),FormattableString.Invariant(
            $"Build={Application.buildGUID}\nGPU={SystemInfo.graphicsDeviceName}\nProfile={QualitySettings.names[quality]}\nFramebuffer={Screen.width}x{Screen.height}\nRenderScale={pipeline.renderScale:F2}\nUpscaler={pipeline.upscalingFilter}\n"));
        var car=FindFirstObjectByType<PrototypeCarController>();
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();
        var cam=follow.GetComponent<Camera>();
        var body=car.GetComponent<Rigidbody>();
        var selection=car.GetComponent<VillaVehicleSelection>();
        var lighting=FindFirstObjectByType<NeonCityLighting>();
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private);
        var gas=typeof(PrototypeCarController).GetField("throttle",Private);
        var steer=typeof(PrototypeCarController).GetField("steering",Private);
        var brake=typeof(PrototypeCarController).GetField("braking",Private);
        var manual=typeof(PrototypeCarController).GetField("manualTransmission",Private);
        var materials=new StringBuilder("vehicle;renderer;material;shader;albedoSize;normalSize;albedoProperty;normalProperty;albedoFormat;normalFormat;albedoMips;normalMips;metallic;roughness;alpha;keywords\n");
        var driving=new StringBuilder("vehicle;maxKmh;metres;groundedSamples;totalSamples;rollingImage\n");
        var start=new Vector3(3.5f,NeonOpenWorldRoads.RoadHeight+.82f,1220);
        body.linearVelocity=body.angularVelocity=Vector3.zero;body.isKinematic=true;
        body.position=start;body.rotation=Quaternion.identity;car.transform.SetPositionAndRotation(start,Quaternion.identity);
        car.enabled=false;follow.enabled=false;lighting.SetNight(false);
        SetView(new Vector3(3,1.3f,4.3f));
        yield return NeonWorldLoading.Prepare(start);
        Require(NeonWorldLoading.Succeeded,"Fleet road preparation failed");
        follow.enabled=false;
        bool materialFocus = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-fleet-appearance-focus") >= 0;
        var vehicles = materialFocus ? new[] { "bmw_m4_f82", "bmw_m4_g82", "ferrari_laferrari" } : GarageVehicleCollection.StandardFleetIds;
        foreach(string id in vehicles)
        {
            car.enabled=true;
            Require((bool)apply.Invoke(selection,new object[]{id,false}),"vehicle select "+id);
            car.ResetDrivetrainForVehicleSelection();manual.SetValue(car,false);
            car.EngineRunning=true;follow.SetVehicleCockpit(id);
            yield return null;
            var model=car.transform.Find("Selected car - "+id);
            foreach(var renderer in (model!=null?model:car.transform).GetComponentsInChildren<Renderer>())
            foreach(var material in renderer.sharedMaterials)
            {
                if(material==null)continue;
                Texture albedo = FindTexture(material, out string albedoProperty, "_BaseMap", "baseColorTexture", "_MainTex");
                Texture normal = FindTexture(material, out string normalProperty, "_BumpMap", "normalTexture");
                Color colour = material.HasProperty("baseColorFactor") ? material.GetColor("baseColorFactor") :
                    material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : Color.white;
                materials.AppendLine(FormattableString.Invariant($"{id};{renderer.name};{material.name};{material.shader.name};{Size(albedo)};{Size(normal)};{albedoProperty};{normalProperty};{albedo?.graphicsFormat};{normal?.graphicsFormat};{albedo?.mipmapCount};{normal?.mipmapCount};{Scalar(material,"metallicFactor","_Metallic")};{Scalar(material,"roughnessFactor")};{colour.a};{string.Join("|", material.shaderKeywords)}"));
            }
            SetView(new Vector3(3,1.3f,4.3f));
            yield return new WaitForEndOfFrame();Save(id+"-Front.png");
            SetView(new Vector3(-3,1.3f,-4.3f));
            yield return new WaitForEndOfFrame();Save(id+"-Heck.png");
            if(!follow.ForceChaseView)
            {
                cam.fieldOfView=PrototypeFollowCamera.CockpitFieldOfView;
                cam.transform.SetPositionAndRotation(car.transform.TransformPoint(follow.DriverEyeLocal),car.transform.rotation*Quaternion.Euler(3,0,0));
                yield return new WaitForEndOfFrame();Save(id+"-Cockpit.png");
            }
            if(materialFocus && id=="bmw_m4_f82")
            {
                MeshRenderer pane=null;
                foreach(var candidate in car.GetComponentsInChildren<MeshRenderer>())if(candidate.name=="Mesh.088"){pane=candidate;break;}
                Require(pane!=null,"F82 mirror close-up source missing");
                cam.fieldOfView=38;Vector3 target=pane.bounds.center;
                float side=Mathf.Sign(car.transform.InverseTransformPoint(target).x);
                cam.transform.position=target+car.transform.TransformDirection(new Vector3(side*.65f,.28f,-1.1f));
                cam.transform.LookAt(target);
                yield return new WaitForEndOfFrame();Save(id+"-Spiegel.png");cam.fieldOfView=60;
            }
            if (materialFocus)
            {
                var sun = RenderSettings.sun;
                Require(sun != null, "Material comparison needs a directional sun");
                Quaternion originalRotation = sun.transform.rotation;
                float originalIntensity = sun.intensity;
                if (id == "bmw_m4_g82") SetView(new Vector3(-2.2f, 1.75f, -4f));
                sun.transform.rotation = Quaternion.Euler(48f, id == "bmw_m4_g82" ? 25f : 157f, 0f);
                yield return new WaitForEndOfFrame(); Save(id + "-Material-Sonne.png");
                sun.intensity = 0f;
                yield return new WaitForEndOfFrame(); Save(id + "-Material-Umgebungslicht.png");
                sun.transform.rotation = originalRotation;
                sun.intensity = originalIntensity;
            }
            if(materialFocus && id=="bmw_m4_g82")
            {
                // A frozen on/off pair verifies that the new glass actually
                // contributes pixels, rather than mistaking a culled pane for
                // an improvement. These diagnostic images are not FPS probes.
                float savedScale=Time.timeScale;Time.timeScale=0;
                SetView(new Vector3(-2.2f,1.75f,-4f));
                var panes=new System.Collections.Generic.List<MeshRenderer>();
                foreach(var r in model.GetComponentsInChildren<MeshRenderer>())if(r.name=="Mesh.232" || r.name=="Mesh.233")panes.Add(r);
                yield return new WaitForEndOfFrame();Save(id+"-Glasdiagnose-An.png");
                foreach(var pane in panes)pane.forceRenderingOff=true;
                yield return new WaitForEndOfFrame();Save(id+"-Glasdiagnose-Aus.png");
                foreach(var pane in panes)pane.forceRenderingOff=false;
                Time.timeScale=savedScale;
            }
            body.isKinematic=false;
            float startTime=Time.realtimeSinceStartup,maxSpeed=0;int grounded=0,samples=0;
            string rolling="";
            while(Time.realtimeSinceStartup-startTime<6f&&body.position.z<start.z+105f)
            {
                gas.SetValue(car,car.SpeedKmh<55f?1f:0f);
                steer.SetValue(car,car.SteeringInputForAngle(Mathf.Clamp((start.x-body.position.x)*2f-
                    Mathf.DeltaAngle(0f,body.rotation.eulerAngles.y)*.5f,-8f,8f)));
                brake.SetValue(car,car.SpeedKmh>58f);
                maxSpeed=Mathf.Max(maxSpeed,car.SpeedKmh);
                int wheels=0;foreach(var wheel in car.wheels)
                    if(wheel?.collider!=null&&wheel.collider.GetGroundHit(out _))wheels++;
                if(wheels>=3)grounded++;
                samples++;
                SetView(new Vector3(-2.7f,1.4f,-6f));
                if(rolling.Length==0&&car.SpeedKmh>=40f)
                {
                    rolling=id+"-Fahrt.png";
                    yield return new WaitForEndOfFrame();Save(rolling);
                }
                yield return null;
            }
            float distance=body.position.z-start.z;
            driving.AppendLine(FormattableString.Invariant($"{id};{maxSpeed:F1};{distance:F1};{grounded};{samples};{rolling}"));
            File.WriteAllText(Path.Combine(output,"drive.csv"),driving.ToString());
            File.WriteAllText(Path.Combine(output,"materials.csv"),materials.ToString());
            car.ClearDriverInput();body.linearVelocity=body.angularVelocity=Vector3.zero;body.isKinematic=true;
            body.position=start;body.rotation=Quaternion.identity;car.transform.SetPositionAndRotation(start,Quaternion.identity);Physics.SyncTransforms();
        }

        void SetView(Vector3 localOffset)
        {
            Vector3 eye=car.transform.TransformPoint(localOffset);
            cam.fieldOfView=45;
            cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(car.transform.TransformPoint(Vector3.up*.15f)-eye));
        }
    }
    static string TextureSize(Material material,string property)
    {
        Texture texture=material.HasProperty(property)?material.GetTexture(property):null;
        return texture!=null?texture.width.ToString(CultureInfo.InvariantCulture)+"x"+texture.height:"";
    }
    static Texture FindTexture(Material material, out string property, params string[] properties)
    {
        foreach (string key in properties)
            if (material.HasProperty(key) && material.GetTexture(key) is Texture texture) { property = key; return texture; }
        property = ""; return null;
    }
    static string Size(Texture texture) => texture != null ? texture.width + "x" + texture.height : "";
    static float Scalar(Material material, params string[] properties)
    {
        foreach (string key in properties) if (material.HasProperty(key)) return material.GetFloat(key);
        return -1f;
    }
    static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    IEnumerator Run()
    {
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
        QualitySettings.SetQualityLevel(5,true);NeonGraphicsQuality.Apply(5);
        NeonGraphicsQuality.ApplyFrameLimit(-1,false);
        for(int i=0;i<50;i++)yield return null;
        Require(NeonSaveSystem.IsDiagnosticRun&&Screen.width==1920&&Screen.height==1080,"protected native framebuffer missing");
        var pipeline=QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
        Require(pipeline!=null&&pipeline.renderScale==1f,"native render scale missing");
        File.WriteAllText(Path.Combine(output,"settings.txt"),$"Build={Application.buildGUID}\nAPI={SystemInfo.graphicsDeviceType}\nGPU={SystemInfo.graphicsDeviceName}\nFramebuffer={Screen.width}x{Screen.height}\nRenderScale={pipeline.renderScale}\nProfile=Ultra\nMSAA={pipeline.msaaSampleCount}\nCars={GarageVehicleCollection.StandardFleetIds.Count}\n");
        var car=FindFirstObjectByType<PrototypeCarController>();Require(car!=null,"vehicle missing");
        var sel=car.GetComponent<VillaVehicleSelection>();var lights=car.GetComponent<NeonVehicleLightingSystem>();var rb=car.GetComponent<Rigidbody>();
        inspectedCar=car;inspectedLights=lights;
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private);Require(sel!=null&&lights!=null&&rb!=null&&apply!=null,"vehicle systems missing");
        var pause=FindFirstObjectByType<NeonPauseMenu>();if(pause!=null&&NeonPauseMenu.IsPaused)typeof(NeonPauseMenu).GetMethod("Resume",Private).Invoke(pause,null);
        rb.linearVelocity=rb.angularVelocity=Vector3.zero;rb.isKinematic=true;car.enabled=true;car.EngineRunning=true;
        var position=new Vector3(3.5f,NeonOpenWorldRoads.RoadHeight+.82f,100f);rb.position=position;rb.rotation=Quaternion.identity;car.transform.SetPositionAndRotation(position,Quaternion.identity);Physics.SyncTransforms();
        var city=FindFirstObjectByType<NeonCityLighting>();Require(city!=null,"night lighting missing");city.SetNight(true);
        yield return NeonWorldLoading.Prepare(position);Require(NeonWorldLoading.Succeeded,"world preparation failed");
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();Require(follow!=null,"driving camera missing");follow.enabled=false;
        var cam=follow.GetComponent<Camera>();Require(cam!=null,"camera missing");cam.enabled=true;cam.targetTexture=null;
        foreach(string id in GarageVehicleCollection.StandardFleetIds)
        {
            Require((bool)apply.Invoke(sel,new object[]{id,false}),"vehicle select "+id);yield return null;yield return null;
            car.enabled=true;car.EngineRunning=true;lights.ResetForVehicleSelection();lights.RefreshLights();
            city.SetNight(false);yield return WaitForReflections();
            Front();yield return new WaitForEndOfFrame();Save(id+"-01-Tag-Tagfahrlicht.png");
            city.SetNight(true);lights.SetControls(false,false,false,true,false);lights.RefreshLights();
            yield return WaitForReflections();
            Front();yield return new WaitForEndOfFrame();Save(id+"-02-Nacht-Abblendlicht.png");
            var rig=car.transform.Find("Vehicle lights");Require(rig!=null,"lights rig "+id);
            foreach(string side in new[]{"Left ","Right "}){var t=rig.Find(side+"headlight beam");var l=t!=null?t.GetComponent<Light>():null;Require(l!=null&&l.enabled&&l.intensity>=1200f&&l.range>=75f&&Mathf.Abs(l.color.b-l.color.r)<=.03f,"low beam "+id+" "+side);}
            if(!follow.ForceChaseView)
            {
                cam.fieldOfView=65;cam.transform.SetPositionAndRotation(car.transform.TransformPoint(follow.DriverEyeLocal),car.transform.rotation*Quaternion.Euler(3,0,0));yield return new WaitForEndOfFrame();Save(id+"-cockpit-low.png");
                cam.fieldOfView=60;var pos=position+new Vector3(0,2.2f,-8.8f);cam.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(position+new Vector3(0,.35f,8f)-pos));yield return new WaitForEndOfFrame();Save(id+"-chase-low.png");
            }
            lights.SetControls(false,false,false,false,true);lights.RefreshLights();Require(lights.HighBeamOn,"high state "+id);
            Front();yield return new WaitForEndOfFrame();Save(id+"-03-Nacht-Fernlicht.png");
            Rear();yield return new WaitForEndOfFrame();Save(id+"-04-Nacht-Ruecklicht.png");
            inspectedBrake=true;typeof(PrototypeCarController).GetField("braking",Private).SetValue(car,true);
            lights.RefreshLights();Require(lights.BrakeLightsOn,"brake state "+id);
            yield return new WaitForEndOfFrame();Save(id+"-05-Nacht-Bremslicht.png");
            inspectedBrake=false;typeof(PrototypeCarController).GetField("braking",Private).SetValue(car,false);
            lights.SetControls(true,false,false,false,false);lights.RefreshLights();
            while(Mathf.Repeat(Time.time,2f/3f)>=1f/3f)yield return null;
            lights.RefreshLights();
            yield return new WaitForEndOfFrame();Save(id+"-06-Nacht-Blinker.png");
            foreach(string side in new[]{"Left ","Right "}){var l=rig.Find(side+"headlight beam").GetComponent<Light>();Require(l.enabled&&l.intensity>=2300f&&l.range>=125f,"high beam "+id+" "+side);}
            if(id=="bmw_m8_f92"){var m=car.transform.Find("Selected car - bmw_m8_f92");var rear=m!=null?m.GetComponent<M8RearGuideAppearance>():null;Require(rear!=null&&rear.Applied,"M8 rear guide missing");}
            Debug.Log("FLEET LED WINDOWS VEHICLE PASS "+id);
        }
        void Front(){cam.fieldOfView=48;Vector3 eye=position+new Vector3(-2.35f,1.05f,4.7f);cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(position+new Vector3(0,.05f,1.45f)-eye));}
        void Rear(){cam.fieldOfView=48;Vector3 eye=position+new Vector3(2.35f,1.0f,-4.7f);cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(position+new Vector3(0,.05f,-1.4f)-eye));}
        IEnumerator WaitForReflections()
        {
            double deadline=Time.realtimeSinceStartupAsDouble+30;
            do {yield return null;} while((!city.SkyReflectionReady||!NeonCity50.ProbeReady)&&Time.realtimeSinceStartupAsDouble<deadline);
            Require(city.SkyReflectionReady,"day/night sky reflection incomplete");
        }
    }
    void Save(string name){var pixels=ScreenCapture.CaptureScreenshotAsTexture();Require(pixels!=null&&pixels.width==1920&&pixels.height==1080,"framebuffer size");File.WriteAllBytes(Path.Combine(output,name),pixels.EncodeToPNG());Destroy(pixels);}
}
