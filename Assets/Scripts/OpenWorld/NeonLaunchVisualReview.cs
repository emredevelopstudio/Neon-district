#if NEON_ROAD_REVIEW_QA && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed partial class NeonHandlingRoadReviewRunner
{
    Camera launchCamera;
    [Serializable] sealed class LaunchEvidence
    {
        public string vehicle, mode, surface, drive;
        public int stage, particles, marks;
        public bool tcs;
        public float pedal, speedAt2s, torqueDelayS = -1, motionDelayS = -1;
        public float maxDrivenRpm, maxUndrivenRpm, peakSlip, peakScrubMps, visualErrorDeg, intensity, audio;
        public float maxDrivenRpmUnder5Kmh, maxTreadSpeedUnder5Kmh, maxScrubUnder5Kmh;
        public int visualWheels;
    }
    [Serializable] sealed class LaunchEvidenceReport
    {
        public string method = "Windows native PhysX, synthetic XInput pedals through gameplay input, 2s launch, actual rpm/mesh rotation and ground slip. Neutral workshop style, stock chassis. Side/rear render checkpoints when requested.";
        public bool finished;
        public List<LaunchEvidence> results = new List<LaunchEvidence>();
    }
    IEnumerator LaunchVisualSuite()
    {
        Require(NeonSaveSystem.IsDiagnosticRun && Application.companyName == WindowsCompany, "Unisolated player");
        BeginWindowsInput(); Application.runInBackground = true;
        yield return new WaitForSeconds(3f);
        car = FindAnyObjectByType<PrototypeCarController>(); Require(car != null, "No car");
        body = car.GetComponent<Rigidbody>(); assists = car.GetComponent<VehicleAssistSystem>();
        profile = car.GetComponent<NeonTuningProfile>();
        var villa = car.GetComponent<VillaGarageTransition>(); if (villa != null && villa.InVilla) villa.LeaveVilla();
        var baked = FindAnyObjectByType<NeonBakedWorldStreamer>(); if (baked != null) baked.enabled = false;
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube); pad.name = "Launch asphalt road";
        pad.transform.position = new Vector3(0,499.5f,300); pad.transform.localScale = new Vector3(300,1,1200);
        pad.GetComponent<Renderer>().sharedMaterial = NeonRoadSurface.Shared;
        var surface = pad.AddComponent<NeonTyreSurface>();
        Time.fixedDeltaTime = .01f; Time.captureDeltaTime = 1f / float.Parse(Arg("-neon-review-rates","100"));
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        var report = new LaunchEvidenceReport(); var effects = car.GetComponent<NeonTyreEffects>();
        var sound = car.GetComponent<NeonDrivingSound>();
        foreach (string id in Arg("-neon-review-vehicles","bmw_m4_f82").Split(','))
        foreach (string mode in Arg("-neon-review-modes","Arcade,Simulation").Split(','))
        foreach (string ground in Arg("-neon-review-surfaces","asphalt,wet,gravel,grass").Split(','))
        foreach (string drive in Arg("-neon-review-drives","Rwd,Awd").Split(','))
        foreach (string level in Arg("-neon-review-stages","0,4").Split(','))
        foreach (string aid in Arg("-neon-review-tcs","on,off").Split(','))
        foreach (string demand in Arg("-neon-review-pedals",".3,1").Split(','))
        {
            windowsGamepad = default; SetKeys(); PlaceChassis(new Vector3(0,500,0),Quaternion.identity);
            var selection = car.GetComponent<VillaVehicleSelection>();
            if(selection.ActiveVehicleId!=id)
                Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden).Invoke(selection,new object[]{id,false}),"Missing "+id);
            yield return null; yield return null;
            profile.Cancel(); profile.BeginPreview();
            for(int part=16;part<NeonTuningProfile.CategoryCount;part++) profile.SetPreviewLevel(part,NeonTuningProfile.DefaultLevel(id,part));
            profile.Commit(); car.ResetDrivetrainForVehicleSelection();
            typeof(PrototypeCarController).GetField("manualTransmission",Hidden).SetValue(car,false);
            int stage=int.Parse(level);
            Require(car.RequestPowertrainSetup(new PowertrainSetup(id,stage)),"Powertrain rejected");
            car.RequestDrivetrain(Enum.Parse<PrototypeCarController.DrivetrainMode>(drive));
            car.SetHandlingMode(Enum.Parse<PrototypeCarController.HandlingMode>(mode));
            assists.SetAssists(false,aid=="on"); car.absEnabled=true;
            surface.kind = ground=="gravel" ? NeonTyreSurface.Kind.Gravel : ground=="grass" ? NeonTyreSurface.Kind.Grass : NeonTyreSurface.Kind.Asphalt;
            surface.wetness=ground=="wet" ? 1f : 0f;
            yield return SettleChassis(); SetKeys(); car.ClearDriverInput();
            var row=new LaunchEvidence {vehicle=id,mode=mode,surface=ground,drive=drive,stage=stage,tcs=aid=="on",pedal=float.Parse(demand,System.Globalization.CultureInfo.InvariantCulture)};
            var pivots=new List<Transform>();
            foreach(var t in car.GetComponentsInChildren<Transform>()) if(t.name.ToLowerInvariant().Contains("rolling pivot")) pivots.Add(t);
            // Locate each rolling pivot by the nearest physical wheel, independent of importer ordering.
            var wheelPivots=new Dictionary<WheelCollider,Transform>();
            foreach(var w in car.wheels) { Transform best=null;float distance=1f;foreach(var p in pivots){float d=(p.position-w.collider.transform.position).sqrMagnitude;if(d<distance){distance=d;best=p;}}if(best!=null)wheelPivots[w.collider]=best; }
            var previous=new Dictionary<WheelCollider,Quaternion>();
            row.visualWheels=wheelPivots.Count;
            var observer=gameObject.AddComponent<NeonLaunchPoseObserver>();
            observer.Sample=()=>{
                foreach(var w in car.wheels) if(wheelPivots.TryGetValue(w.collider,out var pivot)) {
                    if(previous.TryGetValue(w.collider,out var before)) {
                        float expected=Mathf.Abs(Mathf.DeltaAngle(0,w.collider.rpm*6f*Time.deltaTime));
                        row.visualErrorDeg=Mathf.Max(row.visualErrorDeg,Mathf.Abs(Quaternion.Angle(before,pivot.localRotation)-expected));
                    }
                    previous[w.collider]=pivot.localRotation;
                }
            };
            int particles=effects!=null?effects.EmittedParticles:0, marks=effects!=null?effects.ActiveMarkSegments:0;
            float begin=Time.time; int index=0;
            SetReviewGamepad(0,row.pedal,false);
            while(Time.time-begin<2f)
            {
                yield return null;
                foreach(var w in car.wheels)
                {
                    float rpm=Mathf.Abs(w.collider.rpm);
                    if(w.driven)row.maxDrivenRpm=Mathf.Max(row.maxDrivenRpm,rpm);else row.maxUndrivenRpm=Mathf.Max(row.maxUndrivenRpm,rpm);
                    if(w.driven && car.SpeedKmh<5f) {
                        row.maxDrivenRpmUnder5Kmh=Mathf.Max(row.maxDrivenRpmUnder5Kmh,rpm);
                        row.maxTreadSpeedUnder5Kmh=Mathf.Max(row.maxTreadSpeedUnder5Kmh,rpm*2f*Mathf.PI/60f*w.collider.radius);
                    }
                    if(row.torqueDelayS<0 && w.collider.motorTorque>10f)row.torqueDelayS=Time.time-begin;
                    if(w.collider.GetGroundHit(out var hit)){
                        row.peakSlip=Mathf.Max(row.peakSlip,Mathf.Abs(hit.forwardSlip));
                        float tread=w.collider.rpm*2f*Mathf.PI/60f*w.collider.radius;
                        row.peakScrubMps=Mathf.Max(row.peakScrubMps,Mathf.Abs(tread-Vector3.Dot(body.GetPointVelocity(hit.point),hit.forwardDir)));
                        if(w.driven && car.SpeedKmh<5f)
                            row.maxScrubUnder5Kmh=Mathf.Max(row.maxScrubUnder5Kmh,Mathf.Abs(tread-Vector3.Dot(body.GetPointVelocity(hit.point),hit.forwardDir)));
                    }
                }
                if(row.motionDelayS<0 && car.SpeedKmh>.1f)row.motionDelayS=Time.time-begin;
                if(effects!=null)row.intensity=Mathf.Max(row.intensity,effects.CurrentIntensity);
                if(sound!=null)row.audio=Mathf.Max(row.audio,sound.SlipLevel);
                if(visual && index++%5==0) CaptureLaunch(row,index);
            }
            observer.Sample=null;Destroy(observer);
            row.speedAt2s=car.SpeedKmh; row.particles=effects!=null?effects.EmittedParticles-particles:0;row.marks=effects!=null?effects.ActiveMarkSegments-marks:0;
            windowsGamepad=default; report.results.Add(row);
            File.WriteAllText(Path.Combine(folder,"launch.json"),JsonUtility.ToJson(report,true));
            Debug.Log("LAUNCH VISUAL "+JsonUtility.ToJson(row));
        }
        report.finished=true;File.WriteAllText(Path.Combine(folder,"launch.json"),JsonUtility.ToJson(report,true));
    }
    void CaptureLaunch(LaunchEvidence row,int index)
    {
        if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
        if(launchCamera==null){
            launchCamera=new GameObject("Launch inspection camera").AddComponent<Camera>();
            if(Camera.main!=null)launchCamera.CopyFrom(Camera.main);
            launchCamera.enabled=false;
            UnityEngine.Rendering.Universal.UniversalAdditionalCameraData data=launchCamera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.requiresDepthTexture=true;
        }
        var camera=launchCamera;
        foreach(string side in new[]{"side","rear"}){
            camera.transform.position=car.transform.TransformPoint(side=="side"?new Vector3(5,1,-.3f):new Vector3(3,2,-6));
            camera.transform.LookAt(car.transform.position+Vector3.up*.15f);
            var rt=new RenderTexture(960,540,24);var image=new Texture2D(960,540,TextureFormat.RGB24,false);var old=RenderTexture.active;
            try{
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera,new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest{destination=rt});
                RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,960,540),0,0);image.Apply();
                File.WriteAllBytes(Path.Combine(folder,$"{row.vehicle}-{row.mode}-{row.surface}-{row.drive}-{row.stage}-{row.tcs}-{row.pedal}-{side}-{index:D4}.png"),image.EncodeToPNG());
            }finally{RenderTexture.active=old;Destroy(rt);Destroy(image);}
        }
    }
}
[DefaultExecutionOrder(30000)]
sealed class NeonLaunchPoseObserver : MonoBehaviour
{
    internal Action Sample;
    void LateUpdate()=>Sample?.Invoke();
}
#endif

