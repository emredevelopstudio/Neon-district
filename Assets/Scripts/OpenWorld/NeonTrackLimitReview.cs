#if NEON_ROAD_REVIEW_QA && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

// Diagnostic driver only. No forces, velocity, wheel angles or road geometry
// are changed during a run. Controls use the existing raw XInput game path.
public sealed partial class NeonHandlingRoadReviewRunner
{
    [Serializable] sealed class LimitBrake
    {
        public float entryKmh,exitKmh,metres,seconds,peakDecelerationG,peakLateralG;
        public int minContacts=4,absSteps;
    }
    [Serializable] sealed class LimitResult
    {
        public string route,mode,kind,issue="",input="synthetic XInput pedals and steering",drive;
        public string driver;
        public string controlsVersion="original Stanley reference / production correction";
        public bool aids,abs,nitroDisabled,completed,requestedSpeedReached,stopped;
        public float ps,mass,ecuLimitKmh,tireGrip,tireLongGrip,requestedLateralG,plannedBrakeG;
        public float trackLengthM,straightLengthM,requestedKmh,maxSpeedKmh,maxSpeedStationM;
        public float driverLookaheadSeconds,driverYawDamping,nominalBrakeCapacityG=1.8f;
        public float seconds,distanceM,progressM,maxLateralM,maxBetaDeg,maxRollDeg,maxPitchDeg;
        public float maxLateralG,maxAccelerationG,maxDecelerationG,maxAirborneS,maxSteeringErrorDeg;
        public float maxWheelRpm,maxForwardSlip,maxSideSlip,maxEngineKw,maxSuspensionCompressionM;
        public float fullThrottleSeconds,brakeSeconds,coastSeconds,limiterSeconds,steeringSaturationSeconds;
        public float minPlannedLateralG=10f,maxPlannedLateralG,minPlannedBrakingG=10f;
        public int gripLimitedPlannerCalls;
        public int samples,minContacts=4,sideCollisions,boostSteps,absModulationSteps,tcsSteps,espSteps;
        public List<float> lapSeconds=new List<float>();
        public List<LimitBrake> brakeEvents=new List<LimitBrake>();
    }
    [Serializable] sealed class LimitReport
    {
        public string method="Windows native PhysX; existing actual circuit collision meshes; full workshop RWD M4; dry. Raw synthetic XInput through normal gameplay. Uncapped driver requests ECU limit plus 2 km/h on straights. Curvature/braking preview only controls pedals and steering. Setup placement only between runs; no mid-run velocity injection, track extension or physics force override. Hotlaps include a standing first lap and rolling subsequent lap(s). Failed boundary probes remain failed.";
        public bool finished;
        public List<LimitResult> results=new List<LimitResult>();
    }
    readonly List<Vector3> limitLine=new List<Vector3>();
    readonly List<float> limitStations=new List<float>();
    float limitLength,limitStraightStart,limitStraightLength,limitHalfWidth;
    LimitResult limitActive;
    VehicleNitro limitNitro;
    float limitLastPedal,limitLastBrake,limitLastSteer,limitLastTarget;
    bool limitCapture;
    Camera limitCamera;
    float limitGripCeiling=1f,limitCrossIntegral;
    readonly CultureInfo limitCulture=CultureInfo.InvariantCulture;

    IEnumerator TrackLimitSuite()
    {
        Require(Application.companyName==WindowsCompany && Application.productName==WindowsProduct && NeonSaveSystem.IsDiagnosticRun,"Track limit test not isolated");
        Require(Physics.simulationMode==SimulationMode.FixedUpdate,"Automatic physics is required");
        Application.runInBackground=true;
        yield return new WaitForSeconds(3f);
        car=FindAnyObjectByType<PrototypeCarController>();Require(car!=null,"No production car");
        body=car.GetComponent<Rigidbody>();profile=car.GetComponent<NeonTuningProfile>();
        assists=car.GetComponent<VehicleAssistSystem>();tuning=car.GetComponent<VehicleTuning>();
        BeginWindowsInput();SetKeys();windowsGamepad=default;
        limitNitro=car.GetComponent<VehicleNitro>();Require(limitNitro!=null,"Nitro adapter missing");
        limitNitro.RestoreState(default);limitNitro.enabled=false;
        var villa=car.GetComponent<VillaGarageTransition>();if(villa!=null && villa.InVilla)Require(villa.LeaveVilla(),"Could not leave villa");
        var weather=NeonWeatherSystem.Instance;
        if(weather!=null){weather.enabled=false;typeof(NeonWeatherSystem).GetField("<SurfaceWetness>k__BackingField",Hidden)?.SetValue(weather,0f);}
        Time.fixedDeltaTime=.01f;Time.captureDeltaTime=.01f;Time.timeScale=1f;
        QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
        limitCapture=Arg("-neon-limit-visual","false")=="true";
        if(limitCapture){limitCamera=Camera.main;foreach(var cam in FindObjectsByType<Camera>(FindObjectsSortMode.None))cam.enabled=false;}
        car.gameObject.AddComponent<NeonHandlingRoadCollisionObserver>().Contact=collision=>{
            if(limitActive==null)return;
            foreach(var contact in collision.contacts)if(Vector3.Dot(contact.normal,Vector3.up)<.5f){limitActive.sideCollisions++;break;}
        };
        var result=new LimitReport();
        foreach(string circuit in Arg("-neon-limit-tracks","Suzuka,Ring,Ridge").Split(','))
        {
            BuildLimitLine(circuit);
            foreach(string modeName in Arg("-neon-review-modes","Arcade,Simulation").Split(','))
            foreach(string aidName in Arg("-neon-limit-aids","on").Split(','))
            {
                bool aid=aidName=="on";
                foreach(string gText in Arg("-neon-limit-lateral-g",".8,1.05,1.3,1.5").Split(','))
                {
                    float g=float.Parse(gText,limitCulture);
                    Require(g>=.4f && g<=2f,"Lateral driver target out of bounds");
                    yield return PrepareLimitCar(modeName,aid);
                    var row=NewLimitResult(circuit,modeName,"hotlap",aid,g);
                    result.results.Add(row);
                    yield return DriveLimit(row,false,0f);
                    SaveLimit(result);
                }
                if(Arg("-neon-limit-straights","true")=="true")
                foreach(string speed in Arg("-neon-limit-brake-speeds","200,300,370").Split(','))
                {
                    yield return PrepareLimitCar(modeName,aid);
                    float target=float.Parse(speed,limitCulture);
                    var row=NewLimitResult(circuit,modeName,"straight acceleration and full stop",aid,0f);
                    row.requestedKmh=target;result.results.Add(row);
                    yield return DriveLimit(row,true,target);
                    SaveLimit(result);
                }
            }
        }
        result.finished=true;SaveLimit(result);
    }
    void BuildLimitLine(string circuit)
    {
        limitLine.Clear();limitStations.Clear();
        var raw=new List<Vector3>();
        if(circuit=="Suzuka"){
            Require(NeonSuzukaRuntime.EnsureAvailable(),"Suzuka missing");limitHalfWidth=NeonSuzukaCircuit.RoadWidth*.5f;
            for(float s=0;s<NeonSuzukaCircuit.Length;s+=2f)raw.Add(NeonSuzukaCircuit.Point(s));
        }else if(circuit=="Ring"){
            Require(NeonRingRuntime.EnsureAvailable(),"Ring missing");limitHalfWidth=NeonRingCircuit.RoadWidth*.5f;
            for(float s=0;s<NeonRingCircuit.Length;s+=2f)raw.Add(NeonRingCircuit.Point(s));
        }else if(circuit=="Ridge"){
            var session=car.GetComponent<NeonRidgeSession>();
            Require(session!=null && (bool)typeof(NeonRidgeSession).GetMethod("EnsureTrack",Hidden).Invoke(session,null),"Ridge missing");
            var ridge=FindAnyObjectByType<NeonRidgeCircuit>();Require(ridge!=null,"Ridge missing");limitHalfWidth=5.5f;
            for(int i=0;i<NeonRidgeCircuit.Samples;i++)raw.Add(ridge.Point(i));
        }else throw new InvalidOperationException("Unknown actual circuit "+circuit);
        raw.Add(raw[0]);var cumulative=new float[raw.Count];
        for(int i=1;i<raw.Count;i++)cumulative[i]=cumulative[i-1]+Vector3.Distance(raw[i-1],raw[i]);
        limitLength=cumulative[cumulative.Length-1];int cursor=0;
        int points=Mathf.CeilToInt(limitLength/2f);
        for(int i=0;i<points;i++){
            float s=i*limitLength/points;
            while(cursor<raw.Count-2 && cumulative[cursor+1]<s)cursor++;
            limitLine.Add(Vector3.Lerp(raw[cursor],raw[cursor+1],Mathf.InverseLerp(cumulative[cursor],cumulative[cursor+1],s)));
            limitStations.Add(s);
        }
        limitStations.Add(limitLength);limitLine.Add(limitLine[0]);
        // Longest geometrically near-straight section, including a wrap across
        // the start line. This surveys existing geometry; no road is fabricated.
        float current=0,best=0,bestEnd=0;
        for(int i=0;i<points*2;i++){
            float s=(i%points)*limitLength/points;
            if(Mathf.Abs(LimitCurvature(s))<.0008f)current=Mathf.Min(current+limitLength/points,limitLength);
            else current=0;
            if(current>best){best=current;bestEnd=(i+1)*limitLength/points;}
        }
        limitStraightLength=best;limitStraightStart=Mathf.Repeat(bestEnd-best,limitLength);
        Require(best>60,"No useful straight section found");
        Debug.Log($"TRACK SURVEY {circuit} length={limitLength:F1} straight={best:F1} start={limitStraightStart:F1}");
    }
    Vector3 LimitPoint(float station)
    {
        float u=Mathf.Repeat(station,limitLength)/limitLength*(limitLine.Count-1);
        int i=Mathf.Min(limitLine.Count-2,Mathf.FloorToInt(u));
        return Vector3.Lerp(limitLine[i],limitLine[i+1],u-i);
    }
    Vector3 LimitForward(float s)=>Vector3.ProjectOnPlane(LimitPoint(s+2)-LimitPoint(s-2),Vector3.up).normalized;
    float LimitCurvature(float s)
    {
        Vector3 a=Vector3.ProjectOnPlane(LimitPoint(s)-LimitPoint(s-10),Vector3.up);
        Vector3 b=Vector3.ProjectOnPlane(LimitPoint(s+10)-LimitPoint(s),Vector3.up);
        float ds=(a.magnitude+b.magnitude)*.5f;
        return Vector3.SignedAngle(a,b,Vector3.up)*Mathf.Deg2Rad/Mathf.Max(1,ds);
    }
    IEnumerator PrepareLimitCar(string mode,bool aid)
    {
        limitActive=null;SetKeys();windowsGamepad=default;
        Vector3 p=LimitPoint(limitStraightStart);
        PlaceChassis(p,Quaternion.LookRotation(LimitForward(limitStraightStart),Vector3.up));
        var selection=car.GetComponent<VillaVehicleSelection>();
        if(selection.ActiveVehicleId!="bmw_m4_f82")Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden).Invoke(selection,new object[]{"bmw_m4_f82",false}),"M4 missing");
        yield return null;yield return null;
        foreach(VehicleTuning.Upgrade upgrade in Enum.GetValues(typeof(VehicleTuning.Upgrade)))tuning.SetUpgradeLevel(upgrade,0);
        tuning.SetGearCount(NeonVehicleCalibration.ForVehicle("bmw_m4_f82").forwardRatios.Length);car.ResetDrivetrainForVehicleSelection();
        profile.Cancel();profile.BeginPreview();profile.ResetEnginePreviewToStock();
        for(int part=16;part<NeonTuningProfile.CategoryCount;part++)profile.SetPreviewLevel(part,NeonTuningProfile.DefaultLevel("bmw_m4_f82",part));
        for(int part=NeonWorkshopCatalog.First;part<=NeonWorkshopCatalog.Clutch;part++)profile.SetPreviewLevel(part,PerformanceVariant(part,part==NeonWorkshopCatalog.Clutch?5:4));
        profile.SetPreviewLevel(19,4);profile.SetPreviewLevel(23,3);
        foreach(int part in new[]{NeonWorkshopCatalog.Suspension,NeonWorkshopCatalog.Differential,NeonWorkshopCatalog.Sway})profile.SetPreviewLevel(part,PerformanceVariant(part,4));
        profile.SetPreviewLevel(NeonWorkshopCatalog.Tires,PerformanceVariant(NeonWorkshopCatalog.Tires,5));
        profile.SetPreviewLevel(NeonWorkshopCatalog.Brakes,PerformanceVariant(NeonWorkshopCatalog.Brakes,2));
        profile.SetPreviewLevel(NeonTuningProfile.DrivetrainCategory,(int)PrototypeCarController.DrivetrainMode.Rwd);
        profile.SetPreviewLevel(NeonWorkshopCatalog.Nitro,1);profile.Commit();
        car.SetHandlingMode(Enum.Parse<PrototypeCarController.HandlingMode>(mode));
        typeof(PrototypeCarController).GetField("manualTransmission",Hidden).SetValue(car,false);
        assists.SetAssists(aid,aid);car.absEnabled=Arg("-neon-limit-abs","on")=="on";
        limitNitro.RestoreState(default);limitNitro.enabled=false;
        float until=Time.realtimeSinceStartup+60;
        while(!Support(p) && Time.realtimeSinceStartup<until)yield return null;
        Require(Support(p),"Native track support missing");
        var streamer=FindAnyObjectByType<NeonBakedWorldStreamer>();
        until=Time.realtimeSinceStartup+60;
        while(streamer!=null && streamer.SafetyHeld && Time.realtimeSinceStartup<until)yield return null;
        yield return SettleChassis();SetKeys();windowsGamepad=default;car.ClearDriverInput();
        Require(Contacts()>=3 && !body.isKinematic && !car.PowertrainChangePending,"Track setup did not settle");
        Require(car.CurrentDrivetrain==PrototypeCarController.DrivetrainMode.Rwd && car.RegularPeakPowerKw>734,"Wrong actual drivetrain/power");
        Require(!limitNitro.enabled && !limitNitro.IsInstalled && !limitNitro.IsBoosting,"Nitro isolation failed");
        foreach(var other in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))if(other!=body){other.isKinematic=true;other.detectCollisions=false;}
        limitLastBrake=limitLastPedal=limitLastSteer=0;limitLastTarget=0;
        limitGripCeiling=LimitAvailableGripG();limitCrossIntegral=0f;
    }
    LimitResult NewLimitResult(string route,string mode,string kind,bool aid,float g)=>new LimitResult {
        route=route,mode=mode,kind=kind,aids=aid,abs=car.absEnabled,drive=car.CurrentDrivetrain.ToString(),
        ps=car.RegularPeakPowerKw/.73549875f,mass=body.mass,ecuLimitKmh=car.EffectiveElectronicSpeedLimitKmh,
        tireGrip=car.RegularTyreGripMultiplier,tireLongGrip=car.WorkshopTireLongitudinalGrip,
        requestedLateralG=g,plannedBrakeG=float.Parse(Arg("-neon-limit-braking-g","1.4"),limitCulture),
        driverLookaheadSeconds=float.Parse(Arg("-neon-limit-lookahead",".6"),limitCulture),
        driverYawDamping=float.Parse(Arg("-neon-limit-yaw-damping","6"),limitCulture),
        driver=Arg("-neon-limit-driver","velocity-yaw"),
        controlsVersion=Arg("-neon-limit-driver","")=="stanley-pedals"?"original Stanley steering and unchanged speed goals; slip-aware driver pedals; different input protocol":Arg("-neon-limit-driver","")=="stanley-traction"?"traction-aware driver; speed goals limited by current tyre budget; not identical commands":"original Stanley reference / production correction",
        trackLengthM=limitLength,straightLengthM=limitStraightLength,requestedKmh=car.EffectiveElectronicSpeedLimitKmh+2,
        nitroDisabled=!limitNitro.enabled && !limitNitro.IsInstalled && !limitNitro.IsBoosting
    };
    float ProjectLimit(float previous,out float lateral)
    {
        int n=limitLine.Count-1;
        float local=Mathf.Repeat(previous+limitStraightStart,limitLength);
        int expected=Mathf.FloorToInt(local/limitLength*n);
        float best=float.PositiveInfinity,found=local;
        for(int delta=-18;delta<=32;delta++){
            int i=(expected+delta+n)%n;
            Vector3 d=limitLine[i+1]-limitLine[i],rel=body.position-limitLine[i];
            float t=Mathf.Clamp01(Vector3.Dot(rel,d)/d.sqrMagnitude);
            Vector3 closest=limitLine[i]+d*t;
            // Include height so Suzuka's overpass cannot jump to its lower road.
            float error=(body.position-closest).sqrMagnitude;
            if(error<best){best=error;found=Mathf.Lerp(limitStations[i],limitStations[i+1],t);}
        }
        float relStation=Mathf.Repeat(found-limitStraightStart,limitLength);
        float cycle=Mathf.Floor(previous/limitLength);
        float station=cycle*limitLength+relStation;
        if(station<previous-limitLength*.5f)station+=limitLength;
        if(station>previous+limitLength*.5f)station-=limitLength;
        Vector3 horizontal=body.position-LimitPoint(found);horizontal.y=0;lateral=horizontal.magnitude;
        return station;
    }
    float LimitTarget(float progress,LimitResult r)
    {
        float speed=car.SpeedKmh/3.6f;
        bool traction=r.driver=="stanley-traction";
        float planningG=traction?Mathf.Min(r.requestedLateralG,limitGripCeiling):r.requestedLateralG;
        float planningBrake=traction?Mathf.Min(r.plannedBrakeG,limitGripCeiling*.85f):r.plannedBrakeG;
        r.minPlannedLateralG=Mathf.Min(r.minPlannedLateralG,planningG);
        r.maxPlannedLateralG=Mathf.Max(r.maxPlannedLateralG,planningG);
        r.minPlannedBrakingG=Mathf.Min(r.minPlannedBrakingG,planningBrake);
        if(planningG<r.requestedLateralG-.01f)r.gripLimitedPlannerCalls++;
        float result=(r.ecuLimitKmh+2f)/3.6f;
        float preview=Mathf.Clamp(speed*speed/(2f*planningBrake*9.81f)+180f,220f,1100f);
        for(float ahead=0;ahead<=preview;ahead+=5f){
            float s=limitStraightStart+progress+ahead;
            float curvature=Mathf.Abs(LimitCurvature(s));
            float corner=Mathf.Sqrt(planningG*9.81f/Mathf.Max(.00001f,curvature));
            float grade=(LimitPoint(s+3).y-LimitPoint(s-3).y)/6f;
            float b=Mathf.Max(3f,planningBrake*9.81f+9.81f*grade);
            float envelope=Mathf.Sqrt(corner*corner+2f*b*Mathf.Max(0,ahead-20f-speed*.15f));
            result=Mathf.Min(result,envelope);
        }
        return result;
    }
    void LimitControls(float progress,float target,bool fullBrake=false,bool forceFullThrottle=false,float brakeFeedForward=0f)
    {
        float speed=car.SpeedKmh/3.6f;
        float look=Mathf.Clamp(10f+speed*(limitActive?.driverLookaheadSeconds??.6f),18f,80f);
        Vector3 targetPoint=LimitPoint(limitStraightStart+progress+look);
        Vector3 local=car.transform.InverseTransformPoint(targetPoint);
        float angle=Mathf.Atan2(2f*car.Wheelbase*local.x,Mathf.Max(1f,local.x*local.x+local.z*local.z))*Mathf.Rad2Deg;
        // Small heading feed-forward at high speed; no wheel-angle assignment.
        float ff=Mathf.Atan(car.Wheelbase*LimitCurvature(limitStraightStart+progress+look*.5f))*Mathf.Rad2Deg;
        angle=Mathf.Lerp(angle,ff,.10f);
        float desiredYaw=speed*LimitCurvature(limitStraightStart+progress+look*.4f);
        float yaw=Vector3.Dot(body.angularVelocity,car.transform.up);
        string driver=limitActive?.driver??"velocity-yaw";
        if(driver=="velocity-yaw") {
            Vector3 localVelocity=car.transform.InverseTransformDirection(body.linearVelocity);
            float beta=Mathf.Atan2(localVelocity.x,Mathf.Max(2f,localVelocity.z));
            float travelX=local.x*Mathf.Cos(beta)-local.z*Mathf.Sin(beta);
            float travelZ=local.x*Mathf.Sin(beta)+local.z*Mathf.Cos(beta);
            float curvature=2f*travelX/Mathf.Max(1f,travelX*travelX+travelZ*travelZ);
            desiredYaw=speed*curvature;
            angle=Mathf.Atan(car.Wheelbase*curvature)*Mathf.Rad2Deg;
        }else if(driver=="stanley" || driver=="stanley-traction" || driver=="stanley-pedals") {
            float s=limitStraightStart+progress;
            Vector3 front=body.position+car.transform.forward*(car.Wheelbase*.5f);
            Vector3 road=LimitPoint(s+car.Wheelbase*.5f),tangent=LimitForward(s+car.Wheelbase*.5f);
            Vector3 side=Vector3.Cross(Vector3.up,tangent);
            float cross=Vector3.Dot(road-front,side);
            float heading=Vector3.SignedAngle(car.transform.forward,tangent,Vector3.up);
            if(driver=="stanley-traction"){
                if(Mathf.Abs(Beta())<10f)limitCrossIntegral=Mathf.Clamp(limitCrossIntegral+cross*.06f*Time.deltaTime,-2f,2f);
                else limitCrossIntegral=Mathf.MoveTowards(limitCrossIntegral,0f,Time.deltaTime);
                angle=ff+.85f*heading+Mathf.Atan2(1.8f*cross,Mathf.Max(8f,speed+4f))*Mathf.Rad2Deg+limitCrossIntegral;
            }else angle=ff+.65f*heading+Mathf.Atan2(.8f*cross,Mathf.Max(8f,speed))*Mathf.Rad2Deg;
        }
        angle+=Mathf.Clamp((desiredYaw-yaw)*(limitActive?.driverYawDamping??6f),-10f,10f);
        float demand=target-speed;
        float brake=fullBrake?1f:Mathf.Clamp01((demand>.25f?0f:brakeFeedForward)-demand/3.5f);
        float gas=fullBrake?0f:forceFullThrottle?1f:Mathf.Clamp01(demand/2f);
        if((driver=="stanley-traction" || driver=="stanley-pedals") && !fullBrake && !forceFullThrottle){
            // These are driver pedal choices, including with TCS/ESP OFF.
            // Never continue demanding 1000 PS through a growing slide.
            brake=Mathf.Clamp01(brakeFeedForward-demand/3.5f);
            float sideUse=0f,forwardUse=0f;
            foreach(var wheel in car.wheels)if(wheel.collider.GetGroundHit(out var hit)){
                sideUse=Mathf.Max(sideUse,Mathf.Abs(hit.sidewaysSlip)/Mathf.Max(.05f,wheel.collider.sidewaysFriction.extremumSlip));
                if(wheel.driven)forwardUse=Mathf.Max(forwardUse,Mathf.Abs(hit.forwardSlip)/Mathf.Max(.05f,wheel.collider.forwardFriction.extremumSlip));
            }
            float slide=Mathf.Max(Mathf.InverseLerp(7f,20f,Mathf.Abs(Beta())),Mathf.InverseLerp(.55f,1.05f,sideUse));
            gas=Mathf.Min(gas,Mathf.Lerp(1f,.02f,slide));
            gas=Mathf.Min(gas,Mathf.Lerp(1f,.05f,Mathf.InverseLerp(.85f,1.8f,forwardUse)));
            gas=Mathf.Min(gas,limitLastPedal+3f*Time.deltaTime);
            brake=Mathf.MoveTowards(limitLastBrake,brake,8f*Time.deltaTime);
        }
        if(brake>.02f)gas=0f;
        SetKeys();SetReviewGamepad(car.SteeringInputForAngle(angle),gas,false,brake);
        limitLastBrake=brake;limitLastPedal=gas;limitLastSteer=angle;limitLastTarget=target*3.6f;
    }
    IEnumerator DriveLimit(LimitResult r,bool straight,float requested)
    {
        int laps=int.Parse(Arg("-neon-limit-laps","2"));Require(laps>=1 && laps<=4,"Lap count out of range");
        string name=$"{r.route}-{r.mode}-{r.kind}-{r.requestedLateralG:F2}-{requested:F0}-{r.aids}";
        string filename=string.Join("_",name.Split(Path.GetInvalidFileNameChars()));
        float start=Time.time,previousLapAt=start,nextLap=limitLength,progress=0,airborne=0,nextLog=0;
        float nextCapture=0,brakeStart=0,previousSpeed=car.SpeedKmh;int shots=0;
        bool straightBrake=false;
        Vector3 previousPosition=body.position,previousVelocity=body.linearVelocity;
        LimitBrake brakeEvent=null;
        limitActive=r;
        using(var writer=new StreamWriter(Path.Combine(folder,filename+".csv"))){
            writer.WriteLine("t,progress,speed,target,lateral,beta,roll,latG,longG,contacts,gas,brake,steering,rack,gear,rpm,engineKw,tcs,esp,x,y,z,signedBeta,yawDegS,frontLoad,rearLoad,frontSideSlip,rearSideSlip,frontForwardSlip,rearForwardSlip,frontBrake,rearBrake,frontEspRequest,rearEspRequest");
            while(Time.time-start<float.Parse(Arg("-neon-limit-seconds","900"),limitCulture)){
                float lateral;progress=ProjectLimit(progress,out lateral);
                float speed=car.SpeedKmh,dt=Time.deltaTime;
                if(r.driver=="stanley-traction")limitGripCeiling=Mathf.Lerp(limitGripCeiling,LimitAvailableGripG(),1f-Mathf.Exp(-dt/.35f));
                Vector3 acceleration=(body.linearVelocity-previousVelocity)/Mathf.Max(.001f,dt);
                Vector3 forward=Vector3.ProjectOnPlane(car.transform.forward,Vector3.up).normalized;
                Vector3 right=Vector3.Cross(Vector3.up,forward);
                float latG=Mathf.Abs(Vector3.Dot(acceleration,right))/9.81f,longG=Vector3.Dot(acceleration,forward)/9.81f;
                int contacts=Contacts();
                float beta=Mathf.Abs(Beta()),roll=Mathf.Abs(Roll());
                r.samples++;r.progressM=progress;r.seconds=Time.time-start;
                r.distanceM+=Vector3.Distance(body.position,previousPosition);
                r.maxLateralM=Mathf.Max(r.maxLateralM,lateral);r.maxRollDeg=Mathf.Max(r.maxRollDeg,roll);
                r.maxPitchDeg=Mathf.Max(r.maxPitchDeg,Mathf.Abs(Mathf.DeltaAngle(0,body.rotation.eulerAngles.x)));
                if(speed>30)r.maxBetaDeg=Mathf.Max(r.maxBetaDeg,beta);
                r.maxLateralG=Mathf.Max(r.maxLateralG,latG);r.maxAccelerationG=Mathf.Max(r.maxAccelerationG,longG);r.maxDecelerationG=Mathf.Max(r.maxDecelerationG,-longG);
                if(speed>r.maxSpeedKmh){r.maxSpeedKmh=speed;r.maxSpeedStationM=Mathf.Repeat(progress+limitStraightStart,limitLength);}
                r.minContacts=Mathf.Min(r.minContacts,contacts);airborne=contacts==0?airborne+dt:0;r.maxAirborneS=Mathf.Max(r.maxAirborneS,airborne);
                r.maxEngineKw=Mathf.Max(r.maxEngineKw,car.CurrentEnginePowerKw);
                r.maxSteeringErrorDeg=Mathf.Max(r.maxSteeringErrorDeg,Mathf.Abs(limitLastSteer-car.SteeringAngle));
                if(limitLastPedal>.98f)r.fullThrottleSeconds+=dt;else if(limitLastBrake<.01f)r.coastSeconds+=dt;
                if(limitLastBrake>.02f)r.brakeSeconds+=dt;
                if(Mathf.Abs(car.SteeringInputForAngle(limitLastSteer))>.99f)r.steeringSaturationSeconds+=dt;
                if(car.IsIgnitionCutActive)r.limiterSeconds+=dt;
                if(assists.TcsActive)r.tcsSteps++;if(assists.EspActive)r.espSteps++;
                if(limitNitro.IsBoosting || limitNitro.TorqueMultiplier!=1f || limitNitro.AccelerationBonus!=0f)r.boostSteps++;
                Require(r.boostSteps==0,"Nitro boost contaminated track test");
                bool absStep=false;
                foreach(var wheel in car.wheels){
                    var wc=wheel.collider;r.maxWheelRpm=Mathf.Max(r.maxWheelRpm,Mathf.Abs(wc.rpm));
                    wc.GetWorldPose(out var pose,out _);
                    float extension=Vector3.Dot(wc.transform.TransformPoint(wc.center)-pose,wc.transform.up);
                    r.maxSuspensionCompressionM=Mathf.Max(r.maxSuspensionCompressionM,wc.suspensionDistance-extension);
                    if(wc.GetGroundHit(out var hit)){r.maxForwardSlip=Mathf.Max(r.maxForwardSlip,Mathf.Abs(hit.forwardSlip));r.maxSideSlip=Mathf.Max(r.maxSideSlip,Mathf.Abs(hit.sidewaysSlip));}
                    absStep|=wheel.AbsPressure<.95f;
                }
                if(absStep)r.absModulationSteps++;
                if(limitLastBrake>.1f && brakeEvent==null){brakeEvent=new LimitBrake{entryKmh=previousSpeed};brakeStart=Time.time-dt;r.brakeEvents.Add(brakeEvent);}
                if(brakeEvent!=null){brakeEvent.exitKmh=speed;brakeEvent.metres+=Vector3.Distance(body.position,previousPosition);brakeEvent.seconds=Time.time-brakeStart;brakeEvent.peakDecelerationG=Mathf.Max(brakeEvent.peakDecelerationG,-longG);brakeEvent.peakLateralG=Mathf.Max(brakeEvent.peakLateralG,latG);brakeEvent.minContacts=Mathf.Min(brakeEvent.minContacts,contacts);if(absStep)brakeEvent.absSteps++;if(limitLastBrake<.05f)brakeEvent=null;}
                if(Time.time>=nextLog){nextLog=Time.time+.05f;writer.WriteLine(FormattableString.Invariant($"{r.seconds:F3},{progress:F2},{speed:F2},{limitLastTarget:F2},{lateral:F3},{beta:F3},{roll:F3},{latG:F3},{longG:F3},{contacts},{limitLastPedal:F3},{limitLastBrake:F3},{limitLastSteer:F3},{car.SteeringAngle:F3},{car.GearLabel},{car.EngineRpm:F1},{car.CurrentEnginePowerKw:F2},{assists.TcsIntervention:F3},{assists.EspIntervention:F3},{body.position.x:F2},{body.position.y:F2},{body.position.z:F2},{Beta():F3},{Vector3.Dot(body.angularVelocity,car.transform.up)*Mathf.Rad2Deg:F3}")+LimitTyreTelemetry());}
                if(limitCapture && shots<8 && Time.time>=nextCapture && (speed>200 || (limitLastBrake>.8f && speed>140) || latG>.9f)){
                    CaptureLimit(filename+"-"+shots.ToString("D2"));shots++;nextCapture=Time.time+8f;
                }
                previousVelocity=body.linearVelocity;previousPosition=body.position;previousSpeed=speed;
                if(lateral>limitHalfWidth+.8f){r.issue="Left asphalt/curb corridor";break;}
                if(roll>30f || airborne>.35f){r.issue="Excess roll or sustained airborne state";break;}
                if(r.sideCollisions>0){r.issue="Side collision with track geometry";break;}
                if(speed>45 && beta>65){r.issue="Spin / excessive body slip";break;}
                if(straight){
                    float remaining=limitStraightLength-progress-12f;
                    float stopDistance=(speed/3.6f)*(speed/3.6f)/(2f*r.plannedBrakeG*9.81f)+speed/3.6f*.07f+10f;
                    if(speed>=requested){r.requestedSpeedReached=true;straightBrake=true;}
                    if(remaining<=stopDistance)straightBrake=true;
                    if(straightBrake && speed<.3f){r.stopped=true;r.completed=true;break;}
                    LimitControls(progress,requested/3.6f,straightBrake,!straightBrake);
                }else{
                    if(progress>=nextLap){r.lapSeconds.Add(Time.time-previousLapAt);previousLapAt=Time.time;nextLap+=limitLength;}
                    if(r.lapSeconds.Count>=laps){r.completed=true;break;}
                    float target=LimitTarget(progress,r),nextTarget=LimitTarget(progress+5f,r);
                    float plannedDecel=Mathf.Max(0,(target*target-nextTarget*nextTarget)/10f);
                    LimitControls(progress,target,brakeFeedForward:plannedDecel/(r.nominalBrakeCapacityG*9.81f));
                }
                yield return null;
            }
        }
        if(!r.completed && string.IsNullOrEmpty(r.issue))r.issue="Driver / route timeout";
        if(!straight && r.completed){
            // Stop on the existing straight following the finish line.
            float until=Time.time+12;
            while(car.SpeedKmh>.3f && Time.time<until){float lateral;progress=ProjectLimit(progress,out lateral);LimitControls(progress,0,true);yield return null;}
            r.stopped=car.SpeedKmh<=.3f;
            if(!r.stopped){r.completed=false;r.issue="Post-lap full stop incomplete";}
        }
        limitActive=null;SetReviewGamepad(0,0,false,1);yield return new WaitForSeconds(.3f);SetKeys();windowsGamepad=default;
        Debug.Log("TRACK LIMIT RESULT "+JsonUtility.ToJson(r));
    }
    void SaveLimit(LimitReport result)=>File.WriteAllText(Path.Combine(folder,"track-limit.json"),JsonUtility.ToJson(result,true));
    float LimitAvailableGripG()
    {
        float front=0,rear=0;int nf=0,nr=0;
        foreach(var wheel in car.wheels){
            var curve=wheel.collider.sidewaysFriction;
            float peak=curve.extremumValue*curve.stiffness;
            if(wheel.steering){front+=peak;nf++;}else{rear+=peak;nr++;}
        }
        // Diagnostic planning estimate from the actual configured tyre curves,
        // not an assertion of measured steady-state lateral acceleration.
        return Mathf.Clamp(.90f*Mathf.Min(front/Mathf.Max(1,nf),rear/Mathf.Max(1,nr)),.45f,1.7f);
    }
    string LimitTyreTelemetry()
    {
        float frontLoad=0,rearLoad=0,frontSide=0,rearSide=0,frontForward=0,rearForward=0,frontBrake=0,rearBrake=0,frontEsp=0,rearEsp=0;
        foreach(var wheel in car.wheels){
            var wc=wheel.collider;if(wc==null)continue;
            if(wheel.steering){frontBrake+=wc.brakeTorque;frontEsp+=assists.GetEspBrakeTorqueNm(wc);}else{rearBrake+=wc.brakeTorque;rearEsp+=assists.GetEspBrakeTorqueNm(wc);}
            if(!wc.GetGroundHit(out var hit))continue;
            if(wheel.steering){frontLoad+=hit.force;frontSide=Mathf.Max(frontSide,Mathf.Abs(hit.sidewaysSlip));frontForward=Mathf.Max(frontForward,Mathf.Abs(hit.forwardSlip));}
            else{rearLoad+=hit.force;rearSide=Mathf.Max(rearSide,Mathf.Abs(hit.sidewaysSlip));rearForward=Mathf.Max(rearForward,Mathf.Abs(hit.forwardSlip));}
        }
        return FormattableString.Invariant($",{frontLoad:F1},{rearLoad:F1},{frontSide:F4},{rearSide:F4},{frontForward:F4},{rearForward:F4},{frontBrake:F1},{rearBrake:F1},{frontEsp:F1},{rearEsp:F1}");
    }
    void CaptureLimit(string name)
    {
        var cam=limitCamera!=null?limitCamera:Camera.main;if(cam==null)return;
        var rt=new RenderTexture(1280,720,24);var pixels=new Texture2D(1280,720,TextureFormat.RGB24,false);var old=RenderTexture.active;
        try{UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam,new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;pixels.ReadPixels(new Rect(0,0,1280,720),0,0);pixels.Apply();File.WriteAllBytes(Path.Combine(folder,name+".png"),pixels.EncodeToPNG());}
        finally{RenderTexture.active=old;rt.Release();Destroy(rt);Destroy(pixels);}
    }
}
#endif
