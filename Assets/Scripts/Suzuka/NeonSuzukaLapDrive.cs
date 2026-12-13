using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

/// <summary>Opt-in continuous GT2 RS inspection lap. Only pedals and steering are commanded once the start pose has settled.</summary>
[DefaultExecutionOrder(13000)]
public sealed class NeonSuzukaLapDrive : MonoBehaviour
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    float startStation=75f,targetDistance=5807f,cornerAcceleration=6.5f;
    string vehicleId="porsche_911_gt2_rs";
    bool inputProbe,recoveryDriver;float probeStarted=-1f;
    bool fleetConfigured,skipStartup,brakeProbe;string fleetCaption;
    Action<bool,string> fleetComplete;Func<IEnumerator> fleetBeforeDrive;float brakeStarted=-1f;Vector3 previousBrakePosition;
    internal void ConfigureFleet(string id,string directory,bool skip,bool probe,string caption,Action<bool,string> complete,Func<IEnumerator> beforeDrive=null)
    {
        fleetConfigured=true;vehicleId=id;output=directory;skipStartup=skip;inputProbe=brakeProbe=probe;
        targetDistance=probe?400f:5807f;cornerAcceleration=6f;fleetCaption=caption;fleetComplete=complete;fleetBeforeDrive=beforeDrive;
    }
    [Serializable] sealed class Report
    {
        public string vehicle,error,method="Continuous engine-driven inspection using production controller, tyres, suspension and assists; automated pedal/steering inputs; start-grid setup before driving, no teleports or resets during the lap.";
        public bool completed,diagnostic,defensiveDriver;
        public float progressM,travelM,lapSeconds,maxSpeedKmh,maxLateralM,maxSlipAngleDeg,maxAirborneSeconds,maxVerticalAccelerationG;
        public float peakVerticalStationM,peakVerticalSpeedKmh,peakVerticalLateralM;
        public float targetDistanceM,maxRollDeg,meanAbsRollDeg,meanAbsLateralM,massKg,frontAntiRoll,rearAntiRoll,steeringLockSeconds;
        public float probePeakRollDeg,probePeakYawDegS,probePeakSteerDeg,probeFirstHalfSteerSeconds=-1f;
        public bool brakeCompleted;
        public float brakeStartSpeedKmh,brakeDistanceM,brakeSeconds,maxBrakeSlip,maxBrakeBetaDeg;
        public Vector3 inertiaTensor,centerOfMass;
        public float frontBrakeBias,maxHighSpeedRearBrakeSlip;
        public int highSpeedRearBrakeOverPeakSteps;
        public int physicsSteps,threeWheelContactSteps,fourWheelContactSteps,brakingSteps,tcsSteps,espSteps;
        public List<string> images=new List<string>();
    }
    readonly Report report=new Report();
    PrototypeCarController car; Rigidbody body; VehicleAssistSystem assists;
    FieldInfo throttle,steering,braking,handbrake;
    string output; StreamWriter csv; bool driving,done,capturePending,brakeHeld;
    float lastStation,lapTime,nextSample,nextImage,airborne,targetSpeed,gas,turn;
    Vector3 previousPosition,previousVelocity;
    float totalRoll,totalLateral;
    double wallStart,nextStatus;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor||Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-suzuka-lap")<0)return;
        new GameObject("Suzuka GT2 RS opt-in continuous inspection lap").AddComponent<NeonSuzukaLapDrive>();
    }
    IEnumerator Start()
    {
        wallStart=Time.realtimeSinceStartupAsDouble;nextStatus=wallStart+15;Application.runInBackground=true;
        var args=Environment.GetCommandLineArgs();
        recoveryDriver=Array.IndexOf(args,"-neon-suzuka-recovery-driver")>=0;
        for(int i=0;i+1<args.Length;i++)if(args[i]=="-neon-suzuka-recovery-vehicles")
            recoveryDriver=Array.IndexOf(args[i+1].Split(','),vehicleId)>=0;
        report.defensiveDriver=recoveryDriver;
        if(!fleetConfigured)inputProbe=Array.IndexOf(args,"-neon-suzuka-steering-probe")>=0;
        for(int i=0;!fleetConfigured&&i+1<args.Length;i++)
        {
            if(args[i]=="-neon-suzuka-lap-output")output=args[i+1];
            if(args[i]=="-neon-suzuka-lap-vehicle")vehicleId=args[i+1];
            if(args[i]=="-neon-suzuka-lap-distance")targetDistance=float.Parse(args[i+1],CultureInfo.InvariantCulture);
            if(args[i]=="-neon-suzuka-lap-start")startStation=float.Parse(args[i+1],CultureInfo.InvariantCulture);
            if(args[i]=="-neon-suzuka-lap-corner-acceleration")cornerAcceleration=float.Parse(args[i+1],CultureInfo.InvariantCulture);
        }
        report.targetDistanceM=targetDistance;
        output=Path.GetFullPath(output??Path.Combine(Application.persistentDataPath,"Suzuka-GT2-Lap"));Directory.CreateDirectory(output);
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0&&!done)
        {
            var work=stack.Peek();bool more=false;object next=null;Exception error=null;
            try{more=work.MoveNext();if(more)next=work.Current;}catch(Exception e){error=e;}
            if(error!=null){Finish(false,error.ToString());break;}
            if(!more){(work as IDisposable)?.Dispose();stack.Pop();continue;}
            if(next is IEnumerator nested)stack.Push(nested);else yield return next;
        }
    }
    IEnumerator Run()
    {
        Screen.SetResolution(1600,900,FullScreenMode.Windowed);yield return null;
        report.diagnostic=NeonSaveSystem.IsDiagnosticRun;Require(report.diagnostic,"Save guard missing");
        if(!skipStartup)
        {
            while(NeonWorldLoading.ReleaseCount<1||NeonWorldLoading.IsLoading)yield return null;
            Require(NeonWorldLoading.Succeeded,"Startup failed: "+NeonWorldLoading.Error);
        }
        else while(NeonWorldLoading.IsLoading)yield return null;
        car=FindFirstObjectByType<PrototypeCarController>();Require(car!=null,"Vehicle missing");body=car.GetComponent<Rigidbody>();
        var pause=FindFirstObjectByType<NeonPauseMenu>();
        if(!skipStartup)while(pause==null||!pause.MainMenuOpen){pause=FindFirstObjectByType<NeonPauseMenu>();yield return null;}
        if(pause!=null&&NeonPauseMenu.IsPaused)typeof(NeonPauseMenu).GetMethod("Resume",Private).Invoke(pause,null);Time.timeScale=1;
        var walker=car.GetComponent<GarageFirstPerson>();
        if(walker!=null&&walker.IsOnFoot)typeof(GarageFirstPerson).GetMethod("EnterCar",Private).Invoke(walker,null);
        var villa=car.GetComponent<VillaGarageTransition>();if(villa!=null&&villa.InVilla)Require(villa.LeaveVilla(),"Could not leave house");
        var selection=car.GetComponent<VillaVehicleSelection>();
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private);
        var parameters=apply.GetParameters();var arguments=new object[parameters.Length];
        arguments[0]=vehicleId;arguments[1]=false;
        for(int i=2;i<arguments.Length;i++)arguments[i]=parameters[i].DefaultValue;
        Require((bool)apply.Invoke(selection,arguments),"Vehicle could not be selected: "+vehicleId);report.vehicle=selection.ActiveVehicleId;
        yield return null;yield return null;yield return null;
        car.ResetDrivetrainForVehicleSelection();car.EngineRunning=true;car.enabled=true;car.ClearDriverInput();
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Sport);
        // Inspection previews stay in memory; diagnostic runs never commit them.
        var workshop=car.GetComponent<NeonTuningProfile>();workshop.BeginPreview();
        foreach(int category in new[]{9,16,17,18,19,20,21,22,23,24,26,27,28,29,30})workshop.SetPreviewLevel(category,0);
        var tuning=car.GetComponent<VehicleTuning>();
        var levels=(int[])typeof(VehicleTuning).GetField("levels",Private).GetValue(tuning);
        Array.Clear(levels,0,levels.Length);car.RequestPowertrainSetup(new PowertrainSetup(vehicleId,0));
        car.RequestDrivetrain(PrototypeCarController.StockDrivetrainForVehicle(vehicleId));
        typeof(PrototypeCarController).GetField("manualTransmission",Private).SetValue(car,false);
        assists=car.GetComponent<VehicleAssistSystem>();assists.SetAssists(true,true);car.absEnabled=true;
        throttle=typeof(PrototypeCarController).GetField("throttle",Private);steering=typeof(PrototypeCarController).GetField("steering",Private);
        braking=typeof(PrototypeCarController).GetField("braking",Private);handbrake=typeof(PrototypeCarController).GetField("handbraking",Private);
        body.isKinematic=false;body.constraints=RigidbodyConstraints.FreezeAll;
        body.linearVelocity=body.angularVelocity=Vector3.zero;
        body.position=NeonSuzukaCircuit.Point(startStation)+Vector3.up*.8f;
        body.rotation=Quaternion.LookRotation(NeonSuzukaCircuit.Forward(startStation));
        car.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
        Require(NeonSuzukaRuntime.EnsureAvailable()&&NeonSuzukaRuntime.Instance.Ready,"Circuit missing");
        yield return NeonWorldLoading.PrepareLocal(NeonSuzukaRuntime.Instance.Grass,body.position);
        Require(NeonWorldLoading.Succeeded,"Circuit load failed");
        body.constraints=RigidbodyConstraints.None;
        float settle=Time.time+2f;while(Time.time<settle){Inputs(0,0,true);yield return new WaitForFixedUpdate();}
        Require(Contacts()>=3,"Vehicle did not settle on track");
        if(fleetBeforeDrive!=null)yield return fleetBeforeDrive();
        report.massKg=body.mass;report.frontAntiRoll=car.ActivePhysicsProfile.frontAntiRollNPerM;
        report.frontBrakeBias=car.frontBrakeBias;
        report.inertiaTensor=body.inertiaTensor;report.centerOfMass=body.centerOfMass;
        report.rearAntiRoll=car.ActivePhysicsProfile.rearAntiRollNPerM;report.steeringLockSeconds=car.ActivePhysicsProfile.digitalSteeringLockSeconds;
        csv=new StreamWriter(Path.Combine(output,"Telemetry.csv"));csv.AutoFlush=true;
        csv.WriteLine("seconds,station_m,progress_m,speed_kmh,target_kmh,lateral_m,beta_deg,steer_deg,requested_deg,gas,brake,gear,rpm,contacts,front_side_slip,rear_side_slip,driven_forward_slip,vertical_g,tcs,esp,x,y,z,roll_deg,roll_rate_deg_s,aero_n,front_forward_slip,rear_forward_slip,front_abs_pressure,rear_abs_pressure,front_load_n,rear_load_n");
        lastStation=startStation;previousPosition=body.position;previousVelocity=body.linearVelocity;
        yield return Capture("Start");driving=true;nextImage=400;Save();
        while(driving&&!done)
        {
            if(!brakeProbe&&report.progressM>=targetDistance){driving=false;break;}
            if(capturePending){capturePending=false;yield return Capture("Strecke-"+(Mathf.FloorToInt(report.progressM/400)*400));}
            yield return null;
        }
        if(done)yield break;
        Inputs(0,0,true);yield return Capture("Zieldurchfahrt");
        Finish(true,null);
    }
    void LateUpdate(){if(driving&&!done)Drive();}
    void FixedUpdate()
    {
        if(!driving||done)return;
        try
        {
            float dt=Time.fixedDeltaTime;lapTime+=dt;report.lapSeconds=lapTime;
            NeonSuzukaCircuit.Nearest(body.position,out float station,out float lateral);
            float delta=Mathf.Repeat(station-lastStation+NeonSuzukaCircuit.Length*.5f,NeonSuzukaCircuit.Length)-NeonSuzukaCircuit.Length*.5f;
            Require(Mathf.Abs(delta)<12f,"Discontinuous station change");report.progressM+=delta;lastStation=station;
            report.travelM+=Vector3.Distance(previousPosition,body.position);previousPosition=body.position;
            var velocity=car.transform.InverseTransformDirection(body.linearVelocity);
            float beta=Mathf.Atan2(velocity.x,Mathf.Max(.1f,Mathf.Abs(velocity.z)))*Mathf.Rad2Deg;
            float verticalG=Mathf.Abs((body.linearVelocity.y-previousVelocity.y)/dt)/9.81f;previousVelocity=body.linearVelocity;
            int contacts=Contacts();report.physicsSteps++;if(contacts>=3)report.threeWheelContactSteps++;if(contacts==4)report.fourWheelContactSteps++;
            Vector3 normal=Vector3.zero;
            foreach(var wheel in car.wheels)if(wheel?.collider!=null&&wheel.collider.GetGroundHit(out var ground))normal+=ground.normal;
            if(normal.sqrMagnitude>.01f)normal.Normalize();else normal=Vector3.up;
            float roll=Mathf.Atan2(Vector3.Dot(car.transform.right,normal),Vector3.Dot(car.transform.up,normal))*Mathf.Rad2Deg;
            totalRoll+=Mathf.Abs(roll);totalLateral+=Mathf.Abs(lateral);
            report.maxRollDeg=Mathf.Max(report.maxRollDeg,Mathf.Abs(roll));report.meanAbsRollDeg=totalRoll/report.physicsSteps;
            report.meanAbsLateralM=totalLateral/report.physicsSteps;
            if(inputProbe&&probeStarted>=0&&lapTime-probeStarted<3f)
            {
                report.probePeakRollDeg=Mathf.Max(report.probePeakRollDeg,Mathf.Abs(roll));
                report.probePeakYawDegS=Mathf.Max(report.probePeakYawDegS,Mathf.Abs(Vector3.Dot(body.angularVelocity,normal))*Mathf.Rad2Deg);
                report.probePeakSteerDeg=Mathf.Max(report.probePeakSteerDeg,Mathf.Abs(car.SteeringAngle));
                if(report.probeFirstHalfSteerSeconds<0&&Mathf.Abs(car.RequestedSteeringAngle)>.1f&&Mathf.Abs(car.SteeringAngle)>=Mathf.Abs(car.RequestedSteeringAngle)*.5f)
                    report.probeFirstHalfSteerSeconds=lapTime-probeStarted;
            }
            airborne=contacts==0?airborne+dt:0;report.maxAirborneSeconds=Mathf.Max(report.maxAirborneSeconds,airborne);
            report.maxSpeedKmh=Mathf.Max(report.maxSpeedKmh,car.SpeedKmh);report.maxLateralM=Mathf.Max(report.maxLateralM,Mathf.Abs(lateral));
            report.maxSlipAngleDeg=Mathf.Max(report.maxSlipAngleDeg,Mathf.Abs(beta));
            if(verticalG>report.maxVerticalAccelerationG)
            {
                report.maxVerticalAccelerationG=verticalG;report.peakVerticalStationM=station;
                report.peakVerticalSpeedKmh=car.SpeedKmh;report.peakVerticalLateralM=lateral;
            }
            if(car.BrakeInput)report.brakingSteps++;if(assists.TcsActive)report.tcsSteps++;if(assists.EspActive)report.espSteps++;
            if(brakeStarted>=0)
            {
                report.brakeSeconds=lapTime-brakeStarted;
                report.brakeDistanceM+=Vector3.Distance(body.position,previousBrakePosition);previousBrakePosition=body.position;
                report.maxBrakeBetaDeg=Mathf.Max(report.maxBrakeBetaDeg,Mathf.Abs(beta));
                foreach(var wheel in car.wheels)if(wheel?.collider!=null&&wheel.collider.GetGroundHit(out var brakeHit))
                    report.maxBrakeSlip=Mathf.Max(report.maxBrakeSlip,Mathf.Abs(brakeHit.forwardSlip));
                if(car.SpeedKmh<1f&&report.brakeSeconds>.3f){report.brakeCompleted=true;driving=false;}
                Require(report.brakeSeconds<12f,"100 km/h braking did not stop within 12 seconds");
            }
            if(lapTime>=nextSample)
            {
                nextSample=lapTime+dt*.5f;float fs=0,rs=0,ls=0,ff=0,rf=0,fa=1,ra=1,fl=0,rl=0;
                foreach(var wheel in car.wheels)if(wheel?.collider!=null&&wheel.collider.GetGroundHit(out var hit))
                {
                    if(wheel.steering){fs=Mathf.Max(fs,Mathf.Abs(hit.sidewaysSlip));ff=Mathf.Max(ff,Mathf.Abs(hit.forwardSlip));fa=Mathf.Min(fa,wheel.AbsPressure);fl+=hit.force;}
                    else {rs=Mathf.Max(rs,Mathf.Abs(hit.sidewaysSlip));rf=Mathf.Max(rf,Mathf.Abs(hit.forwardSlip));ra=Mathf.Min(ra,wheel.AbsPressure);rl+=hit.force;}
                    if(wheel.driven)ls=Mathf.Max(ls,Mathf.Abs(hit.forwardSlip));
                }
                if(car.BrakeInput&&car.SpeedKmh>80f)
                {report.maxHighSpeedRearBrakeSlip=Mathf.Max(report.maxHighSpeedRearBrakeSlip,rf);if(rf>car.ActivePhysicsProfile.longitudinalPeakSlip*2f)report.highSpeedRearBrakeOverPeakSteps++;}
                csv.WriteLine(string.Join(",",new[]{F(lapTime),F(station),F(report.progressM),F(car.SpeedKmh),F(targetSpeed*3.6f),F(lateral),F(beta),F(car.SteeringAngle),F(car.RequestedSteeringAngle),F(gas),car.BrakeInput?"1":"0",car.GearLabel,F(car.EngineRpm),contacts.ToString(),F(fs),F(rs),F(ls),F(verticalG),assists.TcsActive?"1":"0",assists.EspActive?"1":"0",F(body.position.x),F(body.position.y),F(body.position.z),F(roll),F(Vector3.Dot(body.angularVelocity,car.transform.forward)*Mathf.Rad2Deg),F(car.AeroDownforceN),F(ff),F(rf),F(fa),F(ra),F(fl),F(rl)}));
            }
            if(report.progressM>=nextImage){nextImage+=400;capturePending=true;}
            Require(Mathf.Abs(lateral)<7f,"Left the asphalt at station "+F(station)+" lateral "+F(lateral));
            Require(airborne<.5f,"All wheels airborne for more than .5s at "+F(station));
            Require(lapTime<600,"Lap exceeded 10 simulated minutes");
            Drive();
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    void Drive()
    {
        NeonSuzukaCircuit.Nearest(body.position,out float station,out float lateral);
        float speed=car.SpeedKmh/3.6f;
        if(brakeProbe&&probeStarted>=0&&lapTime-probeStarted>=3f)
        {
            if(brakeStarted<0&&car.SpeedKmh>=99.5f)
            {brakeStarted=lapTime;report.brakeStartSpeedKmh=car.SpeedKmh;previousBrakePosition=body.position;}
            if(brakeStarted>=0){gas=turn=0;brakeHeld=true;Inputs(0,0,true);return;}
        }
        if(inputProbe)
        {
            if(probeStarted<0&&car.SpeedKmh>=100f)probeStarted=lapTime;
            if(probeStarted>=0&&lapTime-probeStarted<3f)
            {
                float phase=Mathf.Repeat(lapTime-probeStarted,1f);
                turn=phase<.14f?1f:phase<.28f?-1f:0f;
                targetSpeed=100f/3.6f;gas=0;Inputs(0,turn,false);return;
            }
        }
        float look=Mathf.Clamp(8f+speed*.45f,10f,34f);
        Vector3 target=car.transform.InverseTransformPoint(NeonSuzukaCircuit.Point(station+look));
        float curvature=2f*target.x/Mathf.Max(1f,target.x*target.x+target.z*target.z);
        float wheelAngle=Mathf.Atan(car.Wheelbase*curvature)*Mathf.Rad2Deg;
        turn=car.SteeringInputForAngle(wheelAngle);
        targetSpeed=61.1f;
        if(inputProbe)targetSpeed=100f/3.6f;
        bool defensive=recoveryDriver&&!inputProbe;
        for(float ahead=0;ahead<=(defensive?260f:180f);ahead+=10)
        {
            float s=station+ahead;
            float bend=Vector3.Angle(NeonSuzukaCircuit.Forward(s-10),NeonSuzukaCircuit.Forward(s+10))*Mathf.Deg2Rad/20f;
            float cornerSpeed=Mathf.Sqrt(cornerAcceleration/Mathf.Max(.0001f,bend));
            targetSpeed=Mathf.Min(targetSpeed,Mathf.Sqrt(cornerSpeed*cornerSpeed+2f*(defensive?4f:6f)*Mathf.Max(0,ahead-10)));
        }
        if(defensive)
        {
            // A real driver lifts when the car drifts away from the intended
            // line. Preserve the production grip/steering; reduce demanded pace.
            Vector3 localVelocity=car.transform.InverseTransformDirection(body.linearVelocity);
            float beta=Mathf.Abs(Mathf.Atan2(localVelocity.x,Mathf.Max(.1f,Mathf.Abs(localVelocity.z)))*Mathf.Rad2Deg);
            float lateralFactor=1f-Mathf.Clamp01((Mathf.Abs(lateral)-2.5f)/4.5f)*.35f;
            float slideFactor=1f-Mathf.Clamp01((beta-5f)/10f)*.3f;
            targetSpeed*=Mathf.Min(lateralFactor,slideFactor);
        }
        float error=targetSpeed-speed;
        if(error<-.6f)brakeHeld=true;else if(error>.4f)brakeHeld=false;
        gas=brakeHeld?0:Mathf.Clamp01(error*.35f+.25f);
        Inputs(gas,turn,brakeHeld);
    }
    int Contacts(){int count=0;foreach(var wheel in car.wheels)if(wheel?.collider!=null&&wheel.collider.GetGroundHit(out _))count++;return count;}
    void Inputs(float gasInput,float steerInput,bool brake){throttle.SetValue(car,gasInput);steering.SetValue(car,steerInput);braking.SetValue(car,brake);handbrake.SetValue(car,false);}
    IEnumerator Capture(string name)
    {
        yield return new WaitForEndOfFrame();
        var pixels=ScreenCapture.CaptureScreenshotAsTexture();
        if(pixels!=null){string path=Path.Combine(output,name+".png");File.WriteAllBytes(path,pixels.EncodeToPNG());Destroy(pixels);report.images.Add(path);}
    }
    void Update()
    {
        if(done)return;
        if(Time.realtimeSinceStartupAsDouble>=nextStatus)
        {
            nextStatus=Time.realtimeSinceStartupAsDouble+15;
            Debug.Log($"SUZUKA GT2 LAP progress={report.progressM:F1}/{NeonSuzukaCircuit.Length:F0}m time={lapTime:F1}s speed={car?.SpeedKmh:F1}kmh maxLateral={report.maxLateralM:F2}m driving={driving}");
            if(driving)Save();
        }
        if(Time.realtimeSinceStartupAsDouble-wallStart>900)Finish(false,"Lap wall-clock timeout");
    }
    void OnGUI()
    {
        if(!driving||done)return;
        var style=new GUIStyle(GUI.skin.box){fontSize=18,alignment=TextAnchor.MiddleCenter};
        GUI.Box(new Rect(Screen.width*.5f-235,12,470,64),
            $"{fleetCaption}{VillaVehicleSelection.DisplayName(vehicleId)} · Suzuka\n{(brakeProbe?"Lenk-/Bremstest":$"{report.progressM:F0} / {targetDistance:F0} m")} · {lapTime:F1} s · Gas {gas:P0} · Bremse {(brakeHeld?"AN":"aus")}",style);
    }
    void Save()=>File.WriteAllText(Path.Combine(output,"Suzuka-GT2-Lap.json"),JsonUtility.ToJson(report,true));
    void Finish(bool completed,string error)
    {
        if(done)return;done=true;driving=false;report.completed=completed;report.error=error;
        if(car!=null)car.ClearDriverInput();csv?.Dispose();csv=null;Save();
        Debug.Log("SUZUKA GT2 LAP "+(completed?"COMPLETE ":"STOPPED ")+JsonUtility.ToJson(report));
        if(fleetConfigured)
        {
            if(body!=null){body.linearVelocity=body.angularVelocity=Vector3.zero;body.constraints=RigidbodyConstraints.FreezeAll;}
            fleetComplete?.Invoke(completed,error);Destroy(this);
        }
        else Application.Quit(completed?0:1);
    }
    static string F(float value)=>value.ToString("F4",CultureInfo.InvariantCulture);
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
}
