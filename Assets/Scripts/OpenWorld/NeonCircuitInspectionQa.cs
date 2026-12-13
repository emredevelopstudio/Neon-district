using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Explicit release-player inspection of one complete circuit. After setup only
// normal controller inputs are changed; no driving pose/velocity corrections.
[DefaultExecutionOrder(14000)]
public sealed class NeonCircuitInspectionQa : MonoBehaviour
{
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
    [Serializable] sealed class Result
    {
        public string company,product;
        public string build,circuit,vehicle,mode,api,gpu,reason,method="Continuous physical lap after preload/grid setup, timeScale 1, normal controller/WheelColliders, no nitro or pose/velocity corrections during driving. Image encoding frames and two subsequent settling frames excluded from frame statistics.";
        public bool passed,focused=true,timingEnabled,performanceValid;
        public string performanceStatus="Not completed";
        public string qualityName;
        public int quality;
        public float cornerAcceleration=3.2f,brakingAcceleration=3.5f;
        public int width,height,vsync,cap,physicsSteps,groundedSteps,excludedCaptureFrames,timedLaps;
        public float renderScale,length,progress,travelled,requestedKmh,maximumKmh,maximumLateralError,maximumAirborneSeconds;
        public double seconds,averageFps,onePercentLow,p95Ms,p99Ms,maximumMs,cpuMedianMs,gpuMedianMs,rawLapSeconds;
        public double[] sectors;
        public Vector3 start,finish;
        public List<Impact> impacts=new List<Impact>();
        public List<SetupStep> setup=new List<SetupStep>();
    }
    [Serializable] sealed class SetupStep { public string phase;public Vector3 body,visual;public bool kinematic;public int constraints,contacts; }
    [Serializable] sealed class Impact { public float requestedKmh,actualKmh,minimumClearance=1000,maximumRise;public int contacts; }
    readonly Result result=new Result();
    readonly List<double> frames=new List<double>(32768),cpu=new List<double>(32768),gpu=new List<double>(32768);
    readonly FrameTiming[] timing=new FrameTiming[1];
    struct FrameRow {public int frame;public double seconds,ms;public float station,kmh,targetKmh,steer,requestedSteer,throttle;public Vector3 position;public bool focused,braking;public int contacts;}
    readonly List<FrameRow> trace=new List<FrameRow>(32768);
    PrototypeCarController car;Rigidbody body;Camera camera;PrototypeFollowCamera follow;
    FieldInfo gas,steer,brake,hand;
    Vector3[] route;float[] station;int segment;float progress,speedTarget,airborne,nextPhoto=400;
    double started,previousFrame;ulong lastTiming;
    bool driving,settling,done;int ignoreFrames;string output;Vector3 lastPosition;
    NeonRingTiming lapTiming;NeonRidgeTiming ridgeTiming;NeonRidgeCircuit inspectedRidge;Vector3 timingPosition;double timingTime;
    PrototypeCarController.HandlingMode expectedMode;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-circuit-inspection-qa");
        if(Application.isEditor||i<0||i+1>=args.Length)return;
        new GameObject("Native complete circuit inspection").AddComponent<NeonCircuitInspectionQa>().output=Path.GetFullPath(args[i+1]);
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0&&!done)
        {
            object next=null;bool more=false;Exception error=null;
            try{more=stack.Peek().MoveNext();if(more)next=stack.Peek().Current;}catch(Exception e){error=e;}
            if(error!=null){Finish(false,error.ToString());yield break;}
            if(!more){stack.Pop();continue;}
            if(next is IEnumerator work)stack.Push(work);else yield return next;
        }
    }
    IEnumerator Run()
    {
        Require(NeonSaveSystem.IsDiagnosticRun,"Save isolation missing");
        result.company=Application.companyName;result.product=Application.productName;
        Require(result.company=="NeonDistrictCircuitQA"&&result.product=="Integrity-20261107","Dedicated QA profile required; player preferences protected");
        Application.runInBackground=true;
        var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-neon-circuit");
        result.circuit=option>=0&&option+1<args.Length?args[option+1]:"suzuka";
        string Argument(string flag,string fallback){int n=Array.IndexOf(args,flag);return n>=0&&n+1<args.Length?args[n+1]:fallback;}
        string vehicle=Argument("-neon-inspection-vehicle","bmw_m4_f82");result.mode=Argument("-neon-inspection-mode","Arcade");
        Require(Enum.TryParse(result.mode,out PrototypeCarController.HandlingMode mode),"Unknown handling mode");
        expectedMode=mode;
        Require(float.TryParse(Argument("-neon-inspection-speed","200"),NumberStyles.Float,CultureInfo.InvariantCulture,out result.requestedKmh)&&result.requestedKmh>=80&&result.requestedKmh<=300,"Speed must be 80–300 km/h");
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
        Require(int.TryParse(Argument("-neon-inspection-quality","5"),out result.quality)&&result.quality>=0&&result.quality<QualitySettings.names.Length,"Unknown inspection quality");
        QualitySettings.SetQualityLevel(result.quality,true);NeonGraphicsQuality.Apply(result.quality);NeonGraphicsQuality.ApplyFrameLimit(-1,false);
        result.qualityName=QualitySettings.names[result.quality];
        for(int i=0;i<50;i++)yield return null;
        while(NeonWorldLoading.IsLoading)yield return null;
        if(sampleSector)
        {
            NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(result.quality);
            NeonGraphicsQuality.ApplyFrameLimit(-1,false);
            result.method=(sampleFullDistance?"Full circuit lap":"First 300 m from the grid")+", normal controller and WheelColliders at native 1080p. Wall time includes all rendered driving frames.";
        }
        car=FindFirstObjectByType<PrototypeCarController>();Require(car!=null,"Reference car missing");
        body=car.GetComponent<Rigidbody>();
        var pause=FindFirstObjectByType<NeonPauseMenu>();
        if(pause!=null&&NeonPauseMenu.IsPaused)typeof(NeonPauseMenu).GetMethod("Resume",Hidden).Invoke(pause,null);
        Time.timeScale=1;
        var walker=car.GetComponent<GarageFirstPerson>();
        if(walker!=null&&walker.IsOnFoot)typeof(GarageFirstPerson).GetMethod("EnterCar",Hidden).Invoke(walker,null);
        var house=car.GetComponent<VillaGarageTransition>();
        if(house!=null&&house.InVilla)Require(house.LeaveVilla(),"Cannot leave villa");
        var selection=car.GetComponent<VillaVehicleSelection>();
        Require(selection!=null,"Vehicle selector missing");
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);Require(apply!=null,"Vehicle selector method missing");
        var parameters=apply.GetParameters();var selectionArgs=new object[parameters.Length];selectionArgs[0]=vehicle;selectionArgs[1]=false;
        for(int i=2;i<parameters.Length;i++){Require(parameters[i].HasDefaultValue,"Vehicle selector parameter has no default");selectionArgs[i]=parameters[i].DefaultValue;}
        Require((bool)apply.Invoke(selection,selectionArgs),"Vehicle unavailable: "+vehicle);
        result.vehicle=selection.ActiveVehicleId;car.SetHandlingMode(mode);
        typeof(PrototypeCarController).GetField("manualTransmission",Hidden).SetValue(car,false);
        gas=Field("throttle");steer=Field("steering");brake=Field("braking");hand=Field("handbraking");
        follow=FindFirstObjectByType<PrototypeFollowCamera>();camera=follow.GetComponent<Camera>();camera.allowDynamicResolution=false;
        NeonWeatherSettings.SetRain(false);NeonWeatherSettings.SetFog(false);FindFirstObjectByType<NeonCityLighting>()?.SetNight(false);
        car.enabled=false;body.isKinematic=true;
        var streamer=FindFirstObjectByType<NeonWorldStreamer>();
        Func<float,Vector3> point=null;float length=0;NeonInstancedGrass meadow=null;
        if(result.circuit=="ring")
        {
            point=NeonRingCircuit.Point;length=NeonRingCircuit.Length;
            streamer.player=car.transform;car.transform.position=point(75)+Vector3.up*.85f;
            double limit=Time.realtimeSinceStartupAsDouble+180;
            while(!NeonRingRuntime.EnsureAvailable()||!NeonRingRuntime.Instance.EnvironmentReady)
            {Require(Time.realtimeSinceStartupAsDouble<limit,"Ring construction timeout");yield return null;}
        }
        else if(result.circuit=="suzuka")
        {
            point=NeonSuzukaCircuit.Point;length=NeonSuzukaCircuit.Length;
            streamer.player=car.transform;car.transform.position=point(75)+Vector3.up*.85f;
            double limit=Time.realtimeSinceStartupAsDouble+180;
            while(!NeonSuzukaRuntime.EnsureAvailable()||!NeonSuzukaRuntime.Instance.Ready||!NeonSuzukaRuntime.Instance.TreesReady)
            {Require(Time.realtimeSinceStartupAsDouble<limit,"Suzuka construction timeout");yield return null;}
            meadow=NeonSuzukaRuntime.Instance.Grass;
        }
        else if(result.circuit=="ridge")
        {
            var session=car.GetComponent<NeonRidgeSession>();
            Require(session!=null&&(bool)typeof(NeonRidgeSession).GetMethod("EnsureTrack",Hidden).Invoke(session,null),"Ridge construction failed");
            var ridge=FindFirstObjectByType<NeonRidgeCircuit>();Require(ridge!=null,"Ridge missing");
            var samples=new Vector3[NeonRidgeCircuit.Samples+1];var lengths=new float[samples.Length];
            for(int i=0;i<samples.Length;i++){samples[i]=ridge.Point(i);if(i>0)lengths[i]=lengths[i-1]+Vector3.Distance(samples[i-1],samples[i]);}
            length=lengths[lengths.Length-1];
            point=d=>SamplePolyline(samples,lengths,Mathf.Repeat(d,length));
            meadow=ridge.GetComponentInChildren<NeonInstancedGrass>();
        }
        else throw new InvalidOperationException("Unknown circuit "+result.circuit);
        const float gridStation=-15;float driveLength=length+30;
        int count=Mathf.CeilToInt(driveLength/2);route=new Vector3[count+1];station=new float[count+1];
        for(int i=0;i<=count;i++){route[i]=point(gridStation+driveLength*i/count);if(i>0)station[i]=station[i-1]+Vector3.Distance(route[i-1],route[i]);}
        result.length=station[count];
        if(result.circuit=="ridge")
        {
            var ridge=inspectedRidge=FindFirstObjectByType<NeonRidgeCircuit>();var gates=new NeonRidgeTiming.Gate[120];
            for(int i=0;i<gates.Length;i++){int n=i*NeonRidgeCircuit.Samples/gates.Length;gates[i]=new NeonRidgeTiming.Gate(ridge.Point(n),ridge.Forward(n));}
            ridgeTiming=new NeonRidgeTiming(NeonRidgeTiming.RaceMode.TimeAttack,1,gates);
        }
        else if(result.circuit=="suzuka")lapTiming=new NeonRingTiming(NeonSuzukaLapTimer.Gates());
        else
        {
            var gates=new NeonRingTiming.Gate[168];for(int i=0;i<gates.Length;i++)
            {float s=NeonRingCircuit.Length*i/gates.Length;gates[i]=new NeonRingTiming.Gate(NeonRingCircuit.Point(s),NeonRingCircuit.Forward(s),8.5f);}
            lapTiming=new NeonRingTiming(gates);
        }
        Vector3 start=route[0]+Vector3.up*.85f;Quaternion rotation=Quaternion.LookRotation(route[3]-route[0]);
        body.position=start;body.rotation=rotation;car.transform.SetPositionAndRotation(start,rotation);Physics.SyncTransforms();
        SetupSnapshot("grid positioned");
        if(result.circuit!="ridge")streamer.player=car.transform;
        if(result.circuit=="suzuka")Debug.Log("CIRCUIT QA LOCAL MEADOW before prepare="+(meadow!=null)+" runtime="+(NeonSuzukaRuntime.Instance!=null&&NeonSuzukaRuntime.Instance.Grass!=null));
        if(meadow!=null)yield return NeonWorldLoading.PrepareLocal(meadow,start);else yield return NeonWorldLoading.Prepare(start);
        Require(NeonWorldLoading.Succeeded,"Track preload failed: "+NeonWorldLoading.Error);
        SetupSnapshot("preload completed");
        Require(Vector3.Distance(body.position,start)<1,"Grid pose changed during preload");
        car.enabled=true;car.ResetDrivetrainForVehicleSelection();car.EngineRunning=true;Inputs(0,0,true);
        // Let the parked car settle with its ordinary free-body constraints.
        // Verify every setup transition before recording a physical lap.
        body.constraints=RigidbodyConstraints.None;body.isKinematic=false;body.linearVelocity=body.angularVelocity=Vector3.zero;
        settling=true;SetupSnapshot("dynamics enabled");
        for(int i=0;i<60;i++)yield return new WaitForFixedUpdate();
        settling=false;SetupSnapshot("suspension settled");
        Require(Vector3.ProjectOnPlane(body.position-start,Vector3.up).magnitude<1,"Grid pose changed while settling");
        Require(ContactCount()>=3,"Grid suspension did not establish road support");
        body.isKinematic=true;follow.enabled=true;SetupSnapshot("held for foreground");
        double focusLimit=Time.realtimeSinceStartupAsDouble+5;
        while(!Application.isFocused&&Time.realtimeSinceStartupAsDouble<focusLimit)yield return null;
        if(!Application.isFocused)result.focused=false;
        var pipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        Require(pipeline!=null,"URP pipeline missing");
        // The chosen preset controls materials/shadows/LOD. The acceptance
        // contract keeps native pixels even if that preset normally upscales.
        pipeline.renderScale=1f;
        yield return null;yield return null;
        result.build=Application.buildGUID;result.api=SystemInfo.graphicsDeviceType.ToString();result.gpu=SystemInfo.graphicsDeviceName;
        result.width=Screen.width;result.height=Screen.height;result.renderScale=pipeline.renderScale;
        result.vsync=QualitySettings.vSyncCount;result.cap=Application.targetFrameRate;result.timingEnabled=FrameTimingManager.IsFeatureEnabled();
        Require(result.width==1920&&result.height==1080&&result.renderScale==1,"Native 1080p required");
        if(Array.IndexOf(args,"-neon-inspection-barriers")>=0)
        {
            result.method="Isolated chassis impact probes at 100/200/300 km/h. Setup poses and launch velocities are diagnostic, not lap driving.";
            yield return BarrierImpacts();Finish(true,"Six solid-barrier impact probes completed");yield break;
        }
        if(!sampleSector)yield return Capture("Start");
        body.isKinematic=false;body.WakeUp();SetupSnapshot("driving released");
        Require(Vector3.ProjectOnPlane(body.position-start,Vector3.up).magnitude<1,"Grid pose changed when released");
        result.start=body.position;lastPosition=timingPosition=body.position;timingTime=NeonRaceClock.Now;started=previousFrame=Time.realtimeSinceStartupAsDouble;driving=true;
        while(driving&&!done)
        {
            yield return new WaitForEndOfFrame();
            double now=Time.realtimeSinceStartupAsDouble,ms=(now-previousFrame)*1000;previousFrame=now;
            if(!Application.isFocused)result.focused=false;
            Require(Time.timeScale==1&&Screen.width==1920&&Screen.height==1080,"Native simulation changed");
            if(ignoreFrames>0){ignoreFrames--;result.excludedCaptureFrames++;}
            else
            {
                frames.Add(ms);FrameTimingManager.CaptureFrameTimings();
                if(FrameTimingManager.GetLatestTimings(1,timing)>0&&timing[0].frameStartTimestamp!=lastTiming)
                {lastTiming=timing[0].frameStartTimestamp;if(timing[0].cpuMainThreadFrameTime>0)cpu.Add(timing[0].cpuMainThreadFrameTime);if(timing[0].gpuFrameTime>0)gpu.Add(timing[0].gpuFrameTime);}
                trace.Add(new FrameRow{frame=Time.frameCount,seconds=now-started,station=progress,position=body.position,kmh=car.SpeedKmh,ms=ms,focused=Application.isFocused,
                    targetKmh=speedTarget*3.6f,steer=car.SteeringAngle,requestedSteer=car.RequestedSteeringAngle,throttle=car.ThrottleInput,braking=car.BrakeInput,contacts=ContactCount()});
            }
            Require(now-started<900,"Lap timeout");
            if(sampleSector)
            {
                Require(pipeline.renderScale==1f&&camera.scaledPixelWidth==1920&&camera.scaledPixelHeight==1080,"Native rendering changed");
                if(!sampleFullDistance && progress>=300)driving=false;
            }
            else if(progress>=nextPhoto){yield return Capture("Station-"+Mathf.FloorToInt(nextPhoto));nextPhoto+=400;ignoreFrames=2;previousFrame=Time.realtimeSinceStartupAsDouble;}
            if(progress>=result.length-4)driving=false;
        }
        result.seconds=Time.realtimeSinceStartupAsDouble-started;result.finish=body.position;
        if(sampleSector && !sampleFullDistance){Finish(true,"Physical 300 m circuit sector complete");yield break;}
        result.timedLaps=ridgeTiming!=null?ridgeTiming.LapsCompleted:lapTiming.LapsCompleted;
        result.rawLapSeconds=ridgeTiming!=null?ridgeTiming.LastRawLap:lapTiming.LastRawLap;
        result.sectors=(double[])(ridgeTiming!=null?ridgeTiming.Sectors:lapTiming.LastSectors).Clone();
        Require(result.timedLaps>=1&&result.rawLapSeconds>0,"Physical lap did not complete the production checkpoint sequence");
        Require(Math.Abs(result.sectors[0]+result.sectors[1]+result.sectors[2]-result.rawLapSeconds)<.001,"Physical sector sum differs from lap time");
        Inputs(0,0,true);if(!sampleFullDistance)yield return Capture("Ziel");Finish(true,"Complete physical circuit lap");
    }
    void LateUpdate()
    {
        if(settling){Inputs(0,0,true);return;}
        if(!driving||done)return;
        try
        {
            Require(car.CurrentHandlingMode==expectedMode,"Handling mode changed during inspection");
            Vector3 p=body.position,closest=p;float best=float.PositiveInfinity;int nearest=segment;float distance=progress;
            for(int i=Mathf.Max(0,segment-4);i<Mathf.Min(route.Length-1,segment+60);i++)
            {
                Vector3 d=route[i+1]-route[i];float t=Mathf.Clamp01(Vector3.Dot(p-route[i],d)/d.sqrMagnitude);
                float error=(p-(route[i]+t*d)).sqrMagnitude;
                if(error<best){best=error;nearest=i;distance=Mathf.Lerp(station[i],station[i+1],t);closest=route[i]+t*d;}
            }
            segment=nearest;progress=distance;result.progress=progress;
            float lateral=Vector3.ProjectOnPlane(p-closest,Vector3.up).magnitude;result.maximumLateralError=Mathf.Max(result.maximumLateralError,lateral);
            float halfWidth=result.circuit=="ridge"?NeonRidgeCircuit.RoadWidth*.5f:result.circuit=="ring"?6.5f:7f;
            Require(lateral<halfWidth+.15f,"Car left track: "+p+" station="+progress);
            result.travelled+=Vector3.Distance(lastPosition,p);lastPosition=p;
            float speed=car.SpeedKmh/3.6f;Vector3 forward=Vector3.ProjectOnPlane(car.transform.forward,Vector3.up).normalized;
            float ahead=Mathf.Clamp(7+speed*.55f,8,35);Vector3 goal=SamplePolyline(route,station,Mathf.Min(result.length,progress+ahead))-p;
            goal.y=0;float angle=Vector3.SignedAngle(forward,goal,Vector3.up)*Mathf.Deg2Rad;
            float wheel=Mathf.Atan2(2*car.Wheelbase*Mathf.Sin(angle),Mathf.Max(1,goal.magnitude))*Mathf.Rad2Deg;
            speedTarget=result.requestedKmh/3.6f;
            // A nearest-point projection can already be on the following
            // straight while the physical car is still completing a hairpin.
            // Keep its required/actual steering within the same lateral-accel
            // envelope instead of applying full gas during that recovery.
            float turning=Mathf.Max(Mathf.Abs(Mathf.Tan(wheel*Mathf.Deg2Rad)),
                Mathf.Abs(Mathf.Tan(car.SteeringAngle*Mathf.Deg2Rad)))/Mathf.Max(1,car.Wheelbase);
            speedTarget=Mathf.Min(speedTarget,Mathf.Sqrt(result.cornerAcceleration/Mathf.Max(.0001f,turning)));
            float preview=Mathf.Clamp(speed*speed/(2*result.brakingAcceleration)+100,180,1000);
            for(float look=8;look<=preview;look+=8)
            {
                Vector3 a=SamplePolyline(route,station,Mathf.Min(result.length,progress+look-4));
                Vector3 b=SamplePolyline(route,station,Mathf.Min(result.length,progress+look));
                Vector3 c=SamplePolyline(route,station,Mathf.Min(result.length,progress+look+4));
                float curvature=Vector3.Angle(b-a,c-b)*Mathf.Deg2Rad/4;
                float corner=Mathf.Sqrt(result.cornerAcceleration/Mathf.Max(.0001f,curvature));
                speedTarget=Mathf.Min(speedTarget,Mathf.Sqrt(corner*corner+2*result.brakingAcceleration*Mathf.Max(0,look-14)));
            }
            Inputs(speed<speedTarget-.4f?Mathf.Clamp01((speedTarget-speed)*.4f):0,car.SteeringInputForAngle(wheel),speed>speedTarget+.6f);
        }
        catch(Exception e){Finish(false,e.Message);}
    }
    void FixedUpdate()
    {
        if(!driving||done)return;
        double now=NeonRaceClock.Now;Vector3 p=body.position;
        if(ridgeTiming!=null&&!ridgeTiming.Started)
        {
            var ridge=inspectedRidge;Vector3 start=ridge.Point(0),f=ridge.Forward(0);f.y=0;f.Normalize();
            float a=Vector3.Dot(timingPosition-start,f),b=Vector3.Dot(p-start,f);
            if(a<0&&b>=0)ridgeTiming.Begin(timingTime+(now-timingTime)*a/(a-b));
        }
        else if(ridgeTiming!=null)ridgeTiming.Advance(timingPosition,p,timingTime,now);
        else lapTiming.Advance(timingPosition,p,timingTime,now);
        timingPosition=p;timingTime=now;
        int contact=ContactCount();
        result.physicsSteps++;if(contact>=3)result.groundedSteps++;
        airborne=contact==0?airborne+Time.fixedDeltaTime:0;
        result.maximumAirborneSeconds=Mathf.Max(result.maximumAirborneSeconds,airborne);
        result.maximumKmh=Mathf.Max(result.maximumKmh,car.SpeedKmh);
        if(airborne>.2f)Finish(false,"Lost road support at "+body.position);
    }
    static Vector3 SamplePolyline(Vector3[] points,float[] distances,float d)
    {
        int lo=0,hi=distances.Length-1;
        while(hi-lo>1){int mid=(hi+lo)/2;if(distances[mid]<=d)lo=mid;else hi=mid;}
        return Vector3.Lerp(points[lo],points[hi],Mathf.InverseLerp(distances[lo],distances[hi],d));
    }
    IEnumerator BarrierImpacts()
    {
        Require(body.collisionDetectionMode==CollisionDetectionMode.ContinuousDynamic,"Production chassis CCD missing");
        var ridge=FindFirstObjectByType<NeonRidgeCircuit>();
        var monitor=car.gameObject.AddComponent<NeonCircuitImpactProbe>();
        car.EngineRunning=false;
        foreach(int sign in new[]{-1,1})foreach(float kmh in new[]{100f,200f,300f})
        {
            Vector3 edge,side;
            if(result.circuit=="ridge")
            {Vector3 f=ridge.Forward(120);side=new Vector3(-f.z,0,f.x).normalized*sign;edge=ridge.Point(120)+side*8;}
            else if(result.circuit=="ring")
            {side=NeonRingCircuit.Side(1500)*sign;edge=NeonRingCircuit.Surface(1500,18*sign);}
            else {side=NeonSuzukaCircuit.Side(144)*sign;edge=NeonSuzukaCircuit.Surface(144,sign<0?-15:17);}
            Vector3 sample=edge-side*5;float ground=float.NegativeInfinity;
            foreach(var hit in Physics.RaycastAll(sample+Vector3.up*4,Vector3.down,8,~0,QueryTriggerInteraction.Ignore))
                if(hit.normal.y>.7f)ground=Mathf.Max(ground,hit.point.y);
            Require(!float.IsNegativeInfinity(ground),"No approach support for barrier impact");sample.y=ground+.85f;
            body.isKinematic=true;body.position=sample;body.rotation=Quaternion.LookRotation(side);
            car.transform.SetPositionAndRotation(sample,body.rotation);Physics.SyncTransforms();
            body.constraints=RigidbodyConstraints.None;body.isKinematic=false;body.linearVelocity=body.angularVelocity=Vector3.zero;Inputs(0,0,true);settling=true;
            for(int i=0;i<60;i++)yield return new WaitForFixedUpdate();
            settling=false;
            Inputs(0,0,false);foreach(var wheel in car.wheels)if(wheel?.collider!=null)wheel.collider.brakeTorque=0;
            monitor.Contacts=0;var impact=new Impact{requestedKmh=kmh};result.impacts.Add(impact);float height=body.position.y;
            body.linearVelocity=side*(kmh/3.6f);impact.actualKmh=body.linearVelocity.magnitude*3.6f;
            for(int i=0;i<80;i++)
            {
                yield return new WaitForFixedUpdate();impact.minimumClearance=Mathf.Min(impact.minimumClearance,Vector3.Dot(edge-body.position,side));
                impact.maximumRise=Mathf.Max(impact.maximumRise,body.position.y-height);
            }
            impact.contacts=monitor.Contacts;
            Require(impact.contacts>0&&impact.minimumClearance>0,"Barrier penetration: "+JsonUtility.ToJson(impact));
            yield return Capture("Barriere-"+sign+"-"+kmh);body.isKinematic=true;
        }
        Destroy(monitor);
    }
    FieldInfo Field(string name)=>typeof(PrototypeCarController).GetField(name,Hidden);
    int ContactCount(){int count=0;foreach(var wheel in car.wheels)if(wheel?.collider!=null&&wheel.collider.isGrounded)count++;return count;}
    void SetupSnapshot(string phase)
    {
        var step=new SetupStep{phase=phase,body=body.position,visual=car.transform.position,kinematic=body.isKinematic,constraints=(int)body.constraints,contacts=ContactCount()};
        result.setup.Add(step);Debug.Log("CIRCUIT QA SETUP "+JsonUtility.ToJson(step));
    }
    void Inputs(float throttle,float steering,bool braking)
    {gas?.SetValue(car,throttle);steer?.SetValue(car,steering);brake?.SetValue(car,braking);hand?.SetValue(car,false);}
    IEnumerator Capture(string name)
    {
        yield return new WaitForEndOfFrame();var image=ScreenCapture.CaptureScreenshotAsTexture();
        Require(image!=null&&image.width==1920&&image.height==1080,"Native screenshot unavailable");
        File.WriteAllBytes(Path.Combine(output,name+".png"),image.EncodeToPNG());Destroy(image);
    }
    static void Require(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}
    void Finish(bool passed,string reason)
    {
        if(done)return;done=true;driving=false;Inputs(0,0,true);result.passed=passed;result.reason=reason;
        result.performanceValid=passed&&result.focused&&frames.Count>0;
        result.performanceStatus=result.performanceValid?(sampleSector && !sampleFullDistance?"Complete foreground 300 m sector":"Complete foreground lap sample"):"Incomplete or unfocused measurement";
        if(frames.Count>0)
        {
            double sum=0;foreach(double t in frames)sum+=t;frames.Sort();int slow=Mathf.CeilToInt(frames.Count*.01f);double worst=0;
            for(int i=frames.Count-slow;i<frames.Count;i++)worst+=frames[i];
            result.averageFps=1000*frames.Count/sum;result.onePercentLow=1000*slow/worst;
            result.p95Ms=frames[Mathf.CeilToInt(frames.Count*.95f)-1];result.p99Ms=frames[Mathf.CeilToInt(frames.Count*.99f)-1];result.maximumMs=frames[frames.Count-1];
            cpu.Sort();gpu.Sort();result.cpuMedianMs=cpu.Count>0?cpu[cpu.Count/2]:-1;result.gpuMedianMs=gpu.Count>0?gpu[gpu.Count/2]:-1;
        }
        if(body!=null)result.finish=body.position;
        File.WriteAllText(Path.Combine(output,"Circuit.json"),JsonUtility.ToJson(result,true));
        using(var csv=new StreamWriter(Path.Combine(output,"Frames.csv")))
        {
            csv.WriteLine("frame,seconds,station,x,y,z,kmh,frameMs,foreground,targetKmh,steer,requestedSteer,throttle,braking,contacts");
            foreach(var row in trace)csv.WriteLine(FormattableString.Invariant($"{row.frame},{row.seconds:F4},{row.station:F3},{row.position.x:F3},{row.position.y:F3},{row.position.z:F3},{row.kmh:F2},{row.ms:F4},{(row.focused?1:0)},{row.targetKmh:F2},{row.steer:F3},{row.requestedSteer:F3},{row.throttle:F3},{(row.braking?1:0)},{row.contacts}"));
        }
        Debug.Log("NATIVE CIRCUIT INSPECTION "+(passed?"PASS ":"FAIL ")+reason);
        if(!passed && camera!=null && Screen.width==1920 && Screen.height==1080)StartCoroutine(FailureCapture());
        else Application.Quit(passed?0:1);
    }
    IEnumerator FailureCapture()
    {
        yield return new WaitForEndOfFrame();Texture2D image=null;
        try
        {
            image=ScreenCapture.CaptureScreenshotAsTexture();
            if(image!=null && image.width==1920 && image.height==1080)
                File.WriteAllBytes(Path.Combine(output,"Fehler.png"),image.EncodeToPNG());
        }
        catch(Exception error){Debug.LogWarning("Failure image unavailable: "+error.Message);}
        finally{if(image!=null)Destroy(image);}
        Application.Quit(1);
    }
    readonly bool sampleFullDistance = Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-inspection-full-distance")>=0;
    readonly bool sampleSector = Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-inspection-sector")>=0;
}

internal sealed class NeonCircuitImpactProbe : MonoBehaviour
{
    public int Contacts;
    void OnCollisionEnter(Collision hit)=>Count(hit);
    void OnCollisionStay(Collision hit)=>Count(hit);
    void Count(Collision hit)
    {
        string name=hit.collider.name;
        if(hit.collider.gameObject.layer==LayerMask.NameToLayer(NeonSuzukaScenery.BarrierLayerName)||name.StartsWith("Ring safety beam ",StringComparison.Ordinal))Contacts++;
    }
}
