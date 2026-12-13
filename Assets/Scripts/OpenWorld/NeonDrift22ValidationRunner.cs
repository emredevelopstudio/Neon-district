#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// One runtime-only asphalt fixture in the existing open-world scene. It is
// created solely after an occupancy check and is never saved to the scene.
[DefaultExecutionOrder(10000)]
public sealed class NeonDrift22ValidationRunner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private sealed class Job { public string id; public float speed; public PrototypeCarController.HandlingMode mode; public VehicleAssistSystem.DriveMode assist; public bool handbrake; }
    private readonly List<Job> jobs = new List<Job>();
    private PrototypeCarController car;
    private Rigidbody body;
    private VehicleAssistSystem assists;
    private VillaVehicleSelection selection;
    private NeonTyreEffects effects;
    private NeonDrivingSound sounds;
    private GameObject pad;
    private Collider padCollider;
    private FieldInfo throttle, steering, braking, handbraking, gear, reverse, manual, shift, drive, smokeField, marksField, meshField;
    private MethodInfo applyModel;
    private int index, minContacts, espSteps, tcsSteps, peakParticles, marksBefore, marksAfter, controlMarks, stableSteps, lastControlMark, lowSlipMarks, consecutiveLowSlip;
    private float phaseAt, initiatedAt, counterAt, maxBeta, peakYaw, peakSideSlip, peakLongSlip, maxSteer, targetBeta, holdTime, longestHold, recoveryTime, speedAtDrift, normalSmoke, normalSound, peakSound, controlPeakSlip;
    private double wallStarted;
    private float maxTiltDeg, maxRollDeg;
    private int airborneSteps, wheelLiftSteps, twoOrFewerContactSteps, consecutiveWheelLiftSteps, longestWheelLiftSteps;
    private Vector3 originalPosition, originalVelocity, originalAngularVelocity;
    private Quaternion originalRotation;
    private PrototypeCarController.DrivetrainState originalDrivetrain;
    private bool driver31, handbrakeDiagnostic31, gripAwareYaw31;
    private int tuningLevel = -1;
    private PrototypeCarController.DrivetrainMode? drivetrainOverride;
    private string DriveRequestLabel => drivetrainOverride.HasValue ? drivetrainOverride.Value.ToString() : "native";
    private MethodInfo angleToInput;
    private FieldInfo countersteerState;
    private float speedAtInitiate, handbrakeSeconds, maxRequestedSteer, minimumForwardSpeed;
    private int driverCommandCount, saturatedCommandCount;
    private enum Initiation31 { BuildTurn, ReleaseRear, PowerCatch }
    private Initiation31 initiation31;
    private float initiationPhaseAt, entryAngle31, turnBuildSeconds, nextDriverTraceAt;
    private float holdThrottleIntegral, holdSampleSeconds;
    private float frontAxleDistance31, frontSlipSeed31, steeringIntegral31, requestedAngle31, requestedInput31;
    private bool angleLimited31;
    private const float MaximumHandbrakePulseSeconds31 = .48f;
    private const float MaximumFrontSlipCompensation31 = 12f, SteeringIntegralGain31 = .8f;
    private const float MinimumTurnBuildSeconds31 = .25f, MaximumTurnBuildSeconds31 = .65f;
    private enum Stage { Settle, Accelerate, Control, Initiate, Hold, Recover, Done }
    private Stage stage;
    private Job Current => jobs[index];
    private const float PadY = 1500f;
    private const float HalfWidth = 800f, HalfLength = 1600f;

    private void Start()
    {
        car=FindFirstObjectByType<PrototypeCarController>(); body=car!=null?car.GetComponent<Rigidbody>():null;
        assists=car!=null?car.GetComponent<VehicleAssistSystem>():null; selection=car!=null?car.GetComponent<VillaVehicleSelection>():null;
        effects=car!=null?car.GetComponent<NeonTyreEffects>():null; sounds=car!=null?car.GetComponent<NeonDrivingSound>():null;
        var collection=FindFirstObjectByType<GarageVehicleCollection>();
        Type t=typeof(PrototypeCarController);
        throttle=t.GetField("throttle",Private); steering=t.GetField("steering",Private); braking=t.GetField("braking",Private); handbraking=t.GetField("handbraking",Private);
        gear=t.GetField("displayGear",Private); reverse=t.GetField("displayReverse",Private); manual=t.GetField("manualTransmission",Private); shift=t.GetField("shiftTimeRemaining",Private); drive=t.GetField("driveInput",Private);
        applyModel=typeof(VillaVehicleSelection).GetMethod("ApplyModel",Private);
        smokeField=typeof(NeonTyreEffects).GetField("smoke",Private); marksField=typeof(NeonTyreEffects).GetField("nextSegment",Private); meshField=typeof(NeonTyreEffects).GetField("markMesh",Private);
        var path=typeof(VillaVehicleSelection).GetMethod("ResourcePath",BindingFlags.Static|BindingFlags.NonPublic);
        if(car==null||body==null||assists==null||selection==null||collection==null||effects==null||sounds==null||throttle==null||steering==null||braking==null||handbraking==null||gear==null||reverse==null||manual==null||shift==null||drive==null||applyModel==null||smokeField==null||marksField==null||meshField==null||path==null)
        { Finish(false,"missing vehicle, inventory, effects or test controls"); return; }
        var nearby=new Collider[128];
        int count=Physics.OverlapBoxNonAlloc(new Vector3(0f,PadY,0f),new Vector3(HalfWidth+5f,8f,HalfLength+5f),nearby,Quaternion.identity,~0,QueryTriggerInteraction.Collide);
        if(count!=0) { Finish(false,"test-airspace occupied or overlap buffer full: "+count); return; }
        originalPosition=body.position; originalRotation=body.rotation; originalVelocity=body.linearVelocity; originalAngularVelocity=body.angularVelocity; originalDrivetrain=car.CaptureDrivetrainState();
        pad=new GameObject("Temporary Test Road Asphalt"); pad.hideFlags=HideFlags.DontSave;
        pad.transform.position=new Vector3(0f,PadY-.5f,0f);
        var box=pad.AddComponent<BoxCollider>(); box.size=new Vector3(HalfWidth*2f,1f,HalfLength*2f); padCollider=box;
        var ids=new List<string>();
        foreach(string id in collection.OwnedVehicleIds)
            if(!string.IsNullOrEmpty(id)&&!ids.Contains(id)&&(id=="bmw"||Resources.Load<GameObject>((string)path.Invoke(null,new object[]{id}))!=null))ids.Add(id);
        string[] args = Environment.GetCommandLineArgs();
        try { ConfigureDriver31(args); }
        catch (Exception e) { Finish(false, e.Message); return; }
        int filterIndex = Array.IndexOf(args, "-astra-drift-vehicle");
        if (filterIndex >= 0)
        {
            if (filterIndex + 1 >= args.Length || Array.LastIndexOf(args, "-astra-drift-vehicle") != filterIndex)
            { Finish(false, "-astra-drift-vehicle requires exactly one vehicle ID"); return; }
            string selected = args[filterIndex + 1];
            if (Array.IndexOf(new[] { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" }, selected) < 0)
            { Finish(false, "unknown -astra-drift-vehicle ID: " + selected); return; }
            if (!ids.Contains(selected)) { Finish(false, "requested drift vehicle not available: " + selected); return; }
            ids.Clear(); ids.Add(selected);
        }
        bool sportOnly=SessionState.GetBool("NeonDrift22.SportOnly",false);
        SessionState.SetBool("NeonDrift22.SportOnly",false);
        foreach(string id in ids) foreach(float speed in new[]{55f,90f,135f}) foreach(bool hb in new[]{false,true})
        {
            if(handbrakeDiagnostic31 && (!hb || speed>90f))continue;
            if(!sportOnly && !handbrakeDiagnostic31) jobs.Add(new Job{id=id,speed=speed,mode=PrototypeCarController.HandlingMode.Arcade,assist=VehicleAssistSystem.DriveMode.Normal,handbrake=hb});
            jobs.Add(new Job{id=id,speed=speed,mode=PrototypeCarController.HandlingMode.Sport,assist=VehicleAssistSystem.DriveMode.Off,handbrake=hb});
            if(!sportOnly && !handbrakeDiagnostic31) jobs.Add(new Job{id=id,speed=speed,mode=PrototypeCarController.HandlingMode.Simulation,assist=VehicleAssistSystem.DriveMode.Off,handbrake=hb});
        }
        if(jobs.Count==0){Finish(false,"no selectable vehicles");return;}
        Debug.Log("PHYSICS22 FIXTURE: temporary collision-checked elevated asphalt; loaded OpenWorld; not an actual road or keyboard test; inventory="+string.Join(",",ids)+" jobs="+jobs.Count);
        bool realTime = Array.IndexOf(args, "-astra-drift-realtime") >= 0;
        Time.timeScale=realTime ? 1f : 4f;
        Debug.Log("PHYSICS22 DRIVER: corrected hold feedback; timeScale=" + Time.timeScale +
            " fixedDeltaTime=" + Time.fixedDeltaTime + " vehicleFilter=" + (filterIndex >= 0 ? args[filterIndex + 1] : "all") + " driveRequest=" + DriveRequestLabel);
        if (driver31)
            Debug.Log("PHYSICS31 DRIVER: angle-based controls; true signed sideslip; positive-forward held/catch gate; " +
                "turn build .25-.65s from measured steering/yaw, then handbrake until beta10 or maximum " + MaximumHandbrakePulseSeconds31 + "s; tuningLevel=" + tuningLevel +
                "; angleInputAPI=" + (angleToInput != null) + "; gripAwareYaw=" + gripAwareYaw31 +
                "; front-axle travel-angle feed-forward plus bounded slip PI; same 10-25deg/1s/30kmh held and 6s recovery criteria" +
                (handbrakeDiagnostic31?"; DIAGNOSTIC SUBSET ONLY: HB55/HB90, remaining cases not run":""));
        wallStarted=Time.realtimeSinceStartupAsDouble; Begin();
    }
    private void ConfigureDriver31(string[] args)
    {
        int driverIndex = Array.IndexOf(args, "-astra-drift-driver31");
        if (driverIndex != Array.LastIndexOf(args, "-astra-drift-driver31"))
            throw new Exception("duplicate -astra-drift-driver31");
        driver31 = driverIndex >= 0;
        int diagnosticIndex=Array.IndexOf(args,"-astra-drift-hb-diagnostic");
        if(diagnosticIndex!=Array.LastIndexOf(args,"-astra-drift-hb-diagnostic") || (diagnosticIndex>=0 && !driver31))
            throw new Exception("-astra-drift-hb-diagnostic requires Driver31 and must not be repeated");
        handbrakeDiagnostic31=diagnosticIndex>=0;
        int yawIndex=Array.IndexOf(args,"-astra-drift-grip-yaw31");
        if(yawIndex!=Array.LastIndexOf(args,"-astra-drift-grip-yaw31") || (yawIndex>=0 && !driver31))
            throw new Exception("-astra-drift-grip-yaw31 requires Driver31 and must not be repeated");
        gripAwareYaw31=yawIndex>=0;
        int driveIndex = Array.IndexOf(args, "-astra-drift-drive");
        if (driveIndex >= 0)
        {
            if (driveIndex != Array.LastIndexOf(args, "-astra-drift-drive") || driveIndex + 1 >= args.Length)
                throw new Exception("-astra-drift-drive requires exactly one value: rwd or awd");
            string value = args[driveIndex + 1].ToLowerInvariant();
            if (value != "rwd" && value != "awd")
                throw new Exception("invalid -astra-drift-drive; expected rwd or awd");
            drivetrainOverride = value == "awd" ? PrototypeCarController.DrivetrainMode.Awd : PrototypeCarController.DrivetrainMode.Rwd;
        }
        int levelIndex = Array.IndexOf(args, "-astra-drift-tuning-level");
        if (levelIndex >= 0)
        {
            if (levelIndex != Array.LastIndexOf(args, "-astra-drift-tuning-level") || levelIndex + 1 >= args.Length ||
                !int.TryParse(args[levelIndex + 1], out tuningLevel) || (tuningLevel != 0 && tuningLevel != 3))
                throw new Exception("-astra-drift-tuning-level requires exactly one level, 0 or 3");
        }
        else if (driver31) tuningLevel = 0;
        if ((driver31 || tuningLevel >= 0 || drivetrainOverride.HasValue) && !SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new Exception("Driver31/tuning/drivetrain setup requires the existing isolated temporary PlayerPrefs harness");
        // Optional API permits the identical angle-based driver to run before and
        // after the controller change without duplicating its new steering clamps.
        angleToInput = typeof(PrototypeCarController).GetMethod("SteeringInputForAngle",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(float) }, null);
        countersteerState = typeof(PrototypeCarController).GetField("countersteerBlend", Private);
        if (driver31 && angleToInput == null && countersteerState == null)
            throw new Exception("no steering-angle conversion or legacy countersteer state available");
    }
    private void ApplyTestTuning()
    {
        if (tuningLevel < 0 && !drivetrainOverride.HasValue) return; // Preserve the original fixture unless explicitly requested.
        if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
            throw new Exception("temporary tuning isolation ended");
        var tuning = car.GetComponent<VehicleTuning>();
        var workshop = car.GetComponent<NeonTuningProfile>();
        var load = typeof(NeonTuningProfile).GetMethod("LoadVehicle", Private);
        var apply = typeof(NeonTuningProfile).GetMethod("Apply", Private);
        if (tuning == null || workshop == null || load == null || apply == null || workshop.Categories.Length < 25 ||
            (drivetrainOverride.HasValue && workshop.Categories.Length <= NeonTuningProfile.DrivetrainCategory))
            throw new Exception("drift tuning components missing");
        int stockGears = NeonVehicleCalibration.ForVehicle(Current.id).forwardRatios.Length;
        if (tuningLevel >= 0)
        {
            tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Engine, tuningLevel);
            tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Transmission, tuningLevel);
            tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Tires, tuningLevel);
            tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Nitro, tuningLevel);
            tuning.SetGearCount(stockGears);
            for (int category = 16; category <= 24; category++)
                NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Workshop.Profile.v1." + Current.id + "." + category, tuningLevel);
        }
        // Keep deferred workshop rebinds on the same explicit request. This uses
        // only the existing isolated test prefs, never the player's saved profile.
        if (drivetrainOverride.HasValue)
            NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Workshop.Profile.v1." + Current.id + "." +
                NeonTuningProfile.DrivetrainCategory, (int)drivetrainOverride.Value);
        load.Invoke(workshop, null); apply.Invoke(workshop, null);
        if (tuningLevel < 0) return;
        if (workshop.VehicleId != Current.id || tuning.GearCount != stockGears ||
            tuning.EngineLevel != tuningLevel || tuning.TransmissionLevel != tuningLevel ||
            tuning.TireLevel != tuningLevel || tuning.NitroLevel != tuningLevel)
            throw new Exception("drift tuning/global stock-gearing check failed");
        for (int category = 0; category < workshop.Categories.Length; category++)
        {
            int expected = category == NeonTuningProfile.DrivetrainCategory && drivetrainOverride.HasValue
                ? (int)drivetrainOverride.Value : category >= 16 && category <= 24 ? tuningLevel : 0;
            if (workshop.GetLevel(category) != expected)
                throw new Exception("drift workshop level mismatch at " + category);
        }
        Debug.Log($"PHYSICS31 TUNING id={Current.id} level={tuningLevel} gears={stockGears} massKg={body.mass:F1} " +
            $"workshopPowerRequest={workshop.PowerMultiplier:F3} rawTyreGripRequest={tuning.TireGripMultiplier:F3} " +
            $"actualRegularTyreGripMultiplier={car.RegularTyreGripMultiplier:F3} gripAwareYaw={gripAwareYaw31}; " +
            "temporary prefs only; stock gearing retained; no nitro input in drift fixture");
    }
    private void Begin()
    {
        // Reuse the already selected visual hierarchy for consecutive runs.
        // Rebuilding large imported models repeatedly adds no physics coverage.
        if(selection.ActiveVehicleId!=Current.id && !(bool)applyModel.Invoke(selection,new object[]{Current.id})){Finish(false,"cannot select "+Current.id);return;}
        try { ApplyTestTuning(); }
        catch (Exception e) { Finish(false, "drift tuning setup: " + e.Message); return; }
        body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero; body.position=new Vector3(0f,PadY+.8f,-500f); body.rotation=Quaternion.identity; Physics.SyncTransforms();
        car.ClearDriverInput(); car.EngineRunning=true; car.SetHandlingMode(Current.mode);
        gear.SetValue(car,1); reverse.SetValue(car,false); manual.SetValue(car,false); shift.SetValue(car,0f); drive.SetValue(car,0f);
        if (drivetrainOverride.HasValue && !car.RequestDrivetrain(drivetrainOverride.Value))
        { Finish(false, "production drivetrain request rejected for " + Current.id + ": " + DriveRequestLabel); return; }
        assists.SetMode(Current.assist);
        var factors=(Dictionary<WheelCollider,float>)typeof(VehicleAssistSystem).GetField("tractionFactors",Private).GetValue(assists);
        foreach(var w in car.wheels) if(w!=null&&w.collider!=null&&factors.ContainsKey(w.collider)) factors[w.collider]=1f;
        var smoke=smokeField.GetValue(effects) as ParticleSystem; if(smoke!=null)smoke.Clear();
        phaseAt=Time.fixedTime; stage=Stage.Settle; targetBeta=0; maxBeta=peakYaw=peakSideSlip=peakLongSlip=maxSteer=holdTime=longestHold=recoveryTime=normalSmoke=normalSound=peakSound=controlPeakSlip=0;
        minContacts=4; espSteps=tcsSteps=peakParticles=stableSteps=controlMarks=lastControlMark=lowSlipMarks=consecutiveLowSlip=0; counterAt=-1; marksBefore=marksAfter=(int)marksField.GetValue(effects);
        speedAtInitiate=handbrakeSeconds=maxRequestedSteer=0f; minimumForwardSpeed=float.PositiveInfinity;
        driverCommandCount=saturatedCommandCount=0;
        maxTiltDeg=maxRollDeg=0f;
        airborneSteps=wheelLiftSteps=twoOrFewerContactSteps=consecutiveWheelLiftSteps=longestWheelLiftSteps=0;
        initiation31=Initiation31.BuildTurn; initiationPhaseAt=entryAngle31=turnBuildSeconds=0f;
        nextDriverTraceAt=holdThrottleIntegral=holdSampleSeconds=0f;
        frontSlipSeed31=steeringIntegral31=requestedAngle31=requestedInput31=0f; angleLimited31=false;
        if(driver31)MeasureFrontAxle31(out frontAxleDistance31,out _);
    }
    private float Beta()
    {
        Vector3 v=car.transform.InverseTransformDirection(body.linearVelocity);
        if (driver31)
            return v.sqrMagnitude < .01f ? 0f : Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        return Mathf.Atan2(v.x,Mathf.Max(.01f,Mathf.Abs(v.z)))*Mathf.Rad2Deg;
    }
    private void FixedUpdate()
    {
        // Driver31 must react on each physics tick, including multiple ticks
        // in one rendered frame. Keep the legacy driver timing unchanged.
        try { StepObservation(); }
        finally { if (driver31) ApplyDriverCommands(); }
    }
    private void StepObservation()
    {
        if(stage==Stage.Done||car==null)return;
        float now=Time.fixedTime,speed=car.SpeedKmh,beta=Beta(),yaw=Vector3.Dot(body.angularVelocity,car.transform.up);
        if(Time.realtimeSinceStartupAsDouble-wallStarted>1100){Finish(false,"wall timeout");return;}
        bool observeStability=stage==Stage.Initiate || stage==Stage.Hold || stage==Stage.Recover;
        if(observeStability)
        {
            // Observation only. The flat fixture's normal is world-up; projected
            // up in the body right/up plane gives absolute roll about its forward axis.
            maxTiltDeg=Mathf.Max(maxTiltDeg,Vector3.Angle(car.transform.up,Vector3.up));
            float roll=Mathf.Atan2(Vector3.Dot(car.transform.right,Vector3.up),
                Vector3.Dot(car.transform.up,Vector3.up))*Mathf.Rad2Deg;
            maxRollDeg=Mathf.Max(maxRollDeg,Mathf.Abs(roll));
        }
        if(Mathf.Abs(body.position.x)>HalfWidth-20f||Mathf.Abs(body.position.z)>HalfLength-20f||body.position.y<PadY-5f){LogAndNext("left test fixture");return;}
        int contacts=0; float controlSlip=0f;
        foreach(var w in car.wheels) if(w!=null&&w.collider!=null&&w.collider.GetGroundHit(out WheelHit hit)&&hit.collider==padCollider)
        { contacts++; controlSlip=Mathf.Max(controlSlip,Mathf.Max(Mathf.Abs(hit.forwardSlip),Mathf.Abs(hit.sidewaysSlip))); if(stage==Stage.Initiate||stage==Stage.Hold||stage==Stage.Recover){peakSideSlip=Mathf.Max(peakSideSlip,Mathf.Abs(hit.sidewaysSlip));peakLongSlip=Mathf.Max(peakLongSlip,Mathf.Abs(hit.forwardSlip));} }
        if(observeStability)
        {
            // Distinguish a wholly airborne car from any lifted wheel. This
            // window matches minPadWheels and excludes the fixture's initial drop.
            if(contacts==0)airborneSteps++;
            if(contacts<=2)twoOrFewerContactSteps++;
            if(contacts<4)
            {
                wheelLiftSteps++; consecutiveWheelLiftSteps++;
                longestWheelLiftSteps=Mathf.Max(longestWheelLiftSteps,consecutiveWheelLiftSteps);
            }
            else consecutiveWheelLiftSteps=0;
        }
        if(stage==Stage.Settle)
        {
            if(now-phaseAt<3f)return;
            if(speed>.5f||contacts<4){Finish(false,$"unsettled {Current.id} speed={speed:F1} padContacts={contacts}");return;}
            if (drivetrainOverride.HasValue && (car.DrivetrainChangePending || car.CurrentDrivetrain != drivetrainOverride.Value))
            { Finish(false, "drivetrain did not settle to " + DriveRequestLabel + " for " + Current.id); return; }
            Debug.Log($"PHYSICS31 DRIVETRAIN id={Current.id} driveRequest={DriveRequestLabel} currentDrive={car.CurrentDrivetrain} frontFraction={car.FrontDriveFraction:F3} pending={car.DrivetrainChangePending}");
            stage=Stage.Accelerate;phaseAt=now;return;
        }
        if (drivetrainOverride.HasValue && (car.DrivetrainChangePending || car.CurrentDrivetrain != drivetrainOverride.Value))
        { Finish(false, "drivetrain changed during active case for " + Current.id); return; }
        if(stage==Stage.Accelerate){if(speed>=Current.speed){stage=Stage.Control;phaseAt=now;var smoke=smokeField.GetValue(effects) as ParticleSystem;if(smoke!=null)smoke.Clear();marksBefore=(int)marksField.GetValue(effects);lastControlMark=marksBefore;} else if(now-phaseAt>75f)LogAndNext("target speed not reached");return;}
        if(stage==Stage.Control)
        {
            var smoke=smokeField.GetValue(effects) as ParticleSystem; if(smoke!=null)normalSmoke=Mathf.Max(normalSmoke,smoke.particleCount);
            normalSound=Mathf.Max(normalSound,sounds.TyreTarget); controlPeakSlip=Mathf.Max(controlPeakSlip,controlSlip);
            int markNow=(int)marksField.GetValue(effects);
            consecutiveLowSlip=controlSlip<.38f?consecutiveLowSlip+1:0;
            if(consecutiveLowSlip>=2) lowSlipMarks+=(markNow-lastControlMark+1024)%1024;
            lastControlMark=markNow;
            if(now-phaseAt>=1.5f)
            {
                controlMarks=((int)marksField.GetValue(effects)-marksBefore+1024)%1024;
                stage=Stage.Initiate;phaseAt=initiatedAt=now;marksBefore=(int)marksField.GetValue(effects);
                if (driver31)
                {
                    targetBeta=-17f; speedAtInitiate=speed; initiationPhaseAt=now;
                    // Use the available controller steering authority. Choosing
                    // another artificial g limit here hides its actual turn-in cap.
                    entryAngle31=AvailableTurnAngle31();
                    nextDriverTraceAt=now;
                }
            }
            return;
        }
        minContacts=Mathf.Min(minContacts,contacts); maxBeta=Mathf.Max(maxBeta,Mathf.Abs(beta));peakYaw=Mathf.Max(peakYaw,Mathf.Abs(yaw));maxSteer=Mathf.Max(maxSteer,Mathf.Abs(car.SteeringAngle));
        if(counterAt<0f && Mathf.Abs(beta)>=5f && Mathf.Abs(car.SteeringAngle)>.5f && car.SteeringAngle*beta>0f) counterAt=now-initiatedAt;
        if(assists.EspActive)espSteps++;if(assists.TcsActive)tcsSteps++;
        var particles=smokeField.GetValue(effects) as ParticleSystem; if(particles!=null)peakParticles=Mathf.Max(peakParticles,particles.particleCount);peakSound=Mathf.Max(peakSound,sounds.TyreTarget);
        float forwardMps = Vector3.Dot(body.linearVelocity, car.transform.forward);
        if (driver31)
        {
            minimumForwardSpeed=Mathf.Min(minimumForwardSpeed,forwardMps);
            if(car.HandbrakeInput)handbrakeSeconds+=Time.fixedDeltaTime;
            angleLimited31=IsAngleLimited31(requestedAngle31);
            if(stage==Stage.Hold)
            {
                holdThrottleIntegral+=car.ThrottleInput*Time.fixedDeltaTime;
                holdSampleSeconds+=Time.fixedDeltaTime;
                // Once per physics step. Do not integrate against an angle cap
                // or steering actuator lag in the same direction as the error.
                float error=Mathf.DeltaAngle(targetBeta,beta);
                float trackingError=requestedAngle31-car.SteeringAngle;
                bool pushingLimit=(angleLimited31 && error*requestedAngle31>0f) ||
                    (Mathf.Abs(trackingError)>1.5f && error*trackingError>0f);
                if(forwardMps>0f && contacts>=3 && !pushingLimit)
                {
                    float compensated=Mathf.Clamp(frontSlipSeed31+steeringIntegral31+
                        SteeringIntegralGain31*error*Time.fixedDeltaTime,
                        -MaximumFrontSlipCompensation31,MaximumFrontSlipCompensation31);
                    steeringIntegral31=compensated-frontSlipSeed31;
                }
            }
            if(now>=nextDriverTraceAt)
            {
                MeasureFrontAxle31(out _,out float frontTravelAngle);
                float referenceYaw=DesiredYaw31(stage==Stage.Recover?0f:targetBeta,speed);
                Debug.Log($"PHYSICS31 DRIVER TRACE id={Current.id} level={tuningLevel} entry={Current.speed:F0} handbrake={Current.handbrake} " +
                    $"t={now-initiatedAt:F3} stage={stage} initiation={initiation31} speed={speed:F2} beta={beta:F2} yaw={yaw:F3} " +
                    $"steerDeg={car.SteeringAngle:F2} requestedAngle={requestedAngle31:F2} requestedInput={requestedInput31:F3} angleLimited={angleLimited31} " +
                    $"frontAlphaDeg={Mathf.DeltaAngle(frontTravelAngle,car.SteeringAngle):F2} frontSlipSeed={frontSlipSeed31:F2} steeringIntegral={steeringIntegral31:F2} " +
                    $"desiredYaw={referenceYaw:F3} yawFeedbackDeg={-12f*(yaw-referenceYaw):F3} actualRegularTyreGripMultiplier={car.RegularTyreGripMultiplier:F3} gripAwareYaw={gripAwareYaw31} " +
                    $"throttle={car.ThrottleInput:F3} hbApplied={car.HandbrakeInput} gear={car.GearLabel} rpm={car.EngineRpm:F0}");
                nextDriverTraceAt=now+.5f;
            }
        }
        bool forwardHold = !driver31 || (forwardMps > 0f && stage == Stage.Hold);
        if(forwardHold&&contacts>=3&&speed>=30f&&Mathf.Abs(beta)>=10f&&Mathf.Abs(beta)<=25f&&Mathf.Sign(beta)==Mathf.Sign(targetBeta)) { holdTime+=Time.fixedDeltaTime;longestHold=Mathf.Max(longestHold,holdTime); } else holdTime=0f;
        if(stage==Stage.Initiate)
        {
            if(driver31)
            {
                // Load the front tyres and establish a turn before releasing the
                // rear axle. A timer alone can otherwise lock straight wheels.
                float buildElapsed=now-phaseAt;
                float yawThreshold=.25f*Physics.gravity.magnitude/Mathf.Max(5f,speed/3.6f);
                bool turnReady=buildElapsed>=MinimumTurnBuildSeconds31 &&
                    car.SteeringAngle>=entryAngle31*.8f && yaw>=yawThreshold;
                if(initiation31==Initiation31.BuildTurn && (turnReady || buildElapsed>=MaximumTurnBuildSeconds31))
                {
                    turnBuildSeconds=buildElapsed;
                    MeasureFrontAxle31(out frontAxleDistance31,out float frontTravelAngle);
                    frontSlipSeed31=Mathf.Clamp(Mathf.DeltaAngle(frontTravelAngle,car.SteeringAngle),
                        -MaximumFrontSlipCompensation31,MaximumFrontSlipCompensation31);
                    initiation31=Current.handbrake?Initiation31.ReleaseRear:Initiation31.PowerCatch;
                    initiationPhaseAt=now;
                    Debug.Log($"PHYSICS31 DRIVER INIT id={Current.id} level={tuningLevel} entry={Current.speed:F0} handbrake={Current.handbrake} " +
                        $"buildSeconds={turnBuildSeconds:F3} turnReady={turnReady} requestedAngle={entryAngle31:F2} " +
                        $"actualAngle={car.SteeringAngle:F2} yaw={yaw:F3} beta={beta:F2} frontAxleDistance={frontAxleDistance31:F3} frontSlipSeed={frontSlipSeed31:F2} next={initiation31}");
                }
                if(initiation31==Initiation31.ReleaseRear &&
                    ((beta<=-10f && forwardMps>0f) || now-initiationPhaseAt>=MaximumHandbrakePulseSeconds31 ||
                     handbrakeSeconds+Time.fixedDeltaTime>MaximumHandbrakePulseSeconds31+.0001f))
                {
                    Debug.Log($"PHYSICS31 DRIVER RELEASE id={Current.id} level={tuningLevel} entry={Current.speed:F0} " +
                        $"beta={beta:F2} yaw={yaw:F3} hbAppliedSeconds={handbrakeSeconds:F3} reason={(beta<=-10f && forwardMps>0f?"target sideslip":"bounded pulse expired")}");
                    initiation31=Initiation31.PowerCatch; initiationPhaseAt=now;
                    // Input only: bound the applied pulse on the physics clock,
                    // even if a render frame spans several physics steps.
                    handbraking.SetValue(car,false);
                }
            }
            if(Mathf.Abs(beta)>=10f || now-phaseAt>=1.25f)
            {
                if(!driver31)targetBeta=(Mathf.Abs(beta)>2f?Mathf.Sign(beta):-1f)*17f;
                else handbraking.SetValue(car,false);
                speedAtDrift=speed;stage=Stage.Hold;phaseAt=now;
            }
        }
        else if(stage==Stage.Hold && now-phaseAt>=2.5f){stage=Stage.Recover;phaseAt=now;}
        else if(stage==Stage.Recover)
        {
            if((!driver31||forwardMps>0f)&&Mathf.Abs(beta)<5f&&Mathf.Abs(yaw)<.12f&&contacts>=3&&speed>10f)stableSteps++;else stableSteps=0;
            if(stableSteps*Time.fixedDeltaTime>=.5f){recoveryTime=now-phaseAt;LogAndNext("stabilized");}
            else if(now-phaseAt>=6f){recoveryTime=-1;LogAndNext("not stabilized in 6s");}
        }
    }
    private void LateUpdate() { ApplyDriverCommands(); }
    private void ApplyDriverCommands()
    {
        if(stage==Stage.Done||car==null)return;
        float beta=Beta(),yaw=Vector3.Dot(body.angularVelocity,car.transform.up);
        float steer=0,gas=0;bool brake=stage==Stage.Settle,hb=false;
        if (driver31)
        {
            float angleDeg = 0f;
            float speed = car.SpeedKmh;
            if(stage==Stage.Accelerate)gas=1f;
            if(stage==Stage.Control)gas=Mathf.Clamp(.15f+.02f*(Current.speed-speed),0f,.45f);
            if(stage==Stage.Initiate)
            {
                if(initiation31==Initiation31.BuildTurn)
                {
                    angleDeg=entryAngle31;
                    gas=Mathf.Clamp(.25f+.02f*(speedAtInitiate-speed),0f,.4f);
                }
                else
                {
                    hb=initiation31==Initiation31.ReleaseRear;
                    // Keep loading the turn until real sideslip develops, then
                    // hand over progressively to countersteering. The rear-lock
                    // pulse is short; the subsequent power demand maintains slip.
                    float feedbackBlend=Mathf.InverseLerp(3f,10f,Mathf.Abs(beta));
                    angleDeg=Mathf.Lerp(entryAngle31,DriftAngle31(beta,yaw,targetBeta,speed),feedbackBlend);
                    if(angleDeg>0f)angleDeg=Mathf.Min(angleDeg,entryAngle31);
                    gas=hb?0f:DriftThrottle31(beta,speed);
                }
            }
            if(stage==Stage.Hold){angleDeg=DriftAngle31(beta,yaw,targetBeta,speed);gas=DriftThrottle31(beta,speed);}
            if(stage==Stage.Recover){angleDeg=DriftAngle31(beta,yaw,0f,speed);gas=0f;}
            steer=InputForAngle31(angleDeg);
            requestedAngle31=angleDeg; requestedInput31=steer;
            if(stage==Stage.Initiate||stage==Stage.Hold||stage==Stage.Recover)
            {
                maxRequestedSteer=Mathf.Max(maxRequestedSteer,Mathf.Abs(angleDeg));
                driverCommandCount++;
                if(Mathf.Abs(steer)>=.999f)saturatedCommandCount++;
            }
        }
        else
        {
            if(stage==Stage.Accelerate)gas=1f;
            if(stage==Stage.Initiate){steer=.65f;gas=Current.handbrake?.40f:1f;hb=Current.handbrake;}
            // Positive forward steering increases yaw and reduces beta; feed back
            // beta minus target so the correction points toward the desired slide.
            if(stage==Stage.Hold){steer=Mathf.Clamp(.04f*(beta-targetBeta)-.65f*yaw,-1f,1f);gas=.65f;}
            if(stage==Stage.Recover){steer=Mathf.Clamp(.045f*beta-1.0f*yaw,-1f,1f);gas=0f;}
        }
        throttle.SetValue(car,gas);steering.SetValue(car,steer);braking.SetValue(car,brake);handbraking.SetValue(car,hb);
    }
    private float DriftAngle31(float beta, float yaw, float target, float speedKmh)
    {
        // The front contact travels at (vx + yaw*a, vz), where a is the
        // measured CoM-to-front-axle distance, not the full wheelbase. Merely
        // pointing a rolling tyre along that velocity produces no lateral force.
        // Seed its slip compensation from the loaded turn; bounded PI removes
        // the remaining steady sideslip error. All outputs remain driver input.
        float desiredYaw=DesiredYaw31(target,speedKmh);
        Vector3 localVelocity=car.transform.InverseTransformDirection(body.linearVelocity);
        float frontHeading=Mathf.Atan2(localVelocity.x+desiredYaw*frontAxleDistance31,localVelocity.z)*Mathf.Rad2Deg;
        float frontSlip=target==0f?0f:Mathf.Clamp(frontSlipSeed31+steeringIntegral31,
            -MaximumFrontSlipCompensation31,MaximumFrontSlipCompensation31);
        float error=Mathf.DeltaAngle(target,beta);
        return Mathf.Clamp(frontHeading+frontSlip+.65f*error-12f*(yaw-desiredYaw),-car.maximumSteeringAngle,car.maximumSteeringAngle);
    }
    private float DesiredYaw31(float target,float speedKmh)
    {
        float speedMps=Mathf.Max(5f,speedKmh/3.6f);
        if(!gripAwareYaw31)
            return target==0f?0f:-Mathf.Sign(target)*Mathf.Min(.65f,.85f*Physics.gravity.magnitude/speedMps);
        if(target==0f)return 0f;
        // Opt-in test-driver reference, not an added vehicle force or a claim
        // about measured road mu. The existing .85g stock-driver target scales
        // with the compound actually delivered by the shared tyre calibration;
        // electronic aid switches do not select a separate tyre compound.
        // At constant lateral acceleration, r = ay/v rises as speed falls:
        // a fixed .65rad/s cap otherwise spends the bounded slip PI on fighting
        // normal low-speed corner yaw. Existing physical steering limits still apply.
        var profile=car.CurrentVehicleProfile;
        float lateralScale=car.RegularTyreGripMultiplier*car.CurrentHandlingParameters.sideGrip*
            Mathf.Min(profile.frontGrip,profile.rearGrip);
        return -Mathf.Sign(target)*.85f*Physics.gravity.magnitude*lateralScale/speedMps;
    }
    private float DriftThrottle31(float beta,float speedKmh)
    {
        if(Mathf.Abs(beta)>45f)return 0f;
        // A drift is sustained by rear-axle power, not by a cruise regulator
        // that closes the throttle at 85% of entry speed. Ask for power while
        // below the sideslip target, ease it as the rear rotates out, and still
        // reduce demand if speed grows well beyond the actual entry speed.
        float excessSpeed=Mathf.Max(0f,speedKmh-speedAtInitiate-5f);
        return Mathf.Clamp01(.70f+.025f*(17f-Mathf.Abs(beta))-.01f*excessSpeed);
    }
    private void MeasureFrontAxle31(out float distance,out float travelAngle)
    {
        float sumDistance=0f; Vector3 sumVelocity=Vector3.zero; int count=0;
        foreach(var wheel in car.wheels)
        {
            if(wheel==null || wheel.collider==null || !wheel.steering)continue;
            Vector3 point=wheel.collider.transform.TransformPoint(wheel.collider.center);
            sumDistance+=Vector3.Dot(point-body.worldCenterOfMass,car.transform.forward);
            sumVelocity+=car.transform.InverseTransformDirection(body.GetPointVelocity(point));
            count++;
        }
        if(count==0)throw new InvalidOperationException("Driver31 requires a real steering axle");
        distance=sumDistance/count;
        travelAngle=Mathf.Atan2(sumVelocity.x,sumVelocity.z)*Mathf.Rad2Deg;
    }
    private float AvailableTurnAngle31()
    {
        // Invert the optional monotonic input mapping at its plateau, so the
        // driver requests the controller's cap rather than inventing another cap.
        if(angleToInput==null)return car.maximumSteeringAngle;
        float low=0f,high=car.maximumSteeringAngle;
        float limitInput=InputForAngle31(high);
        for(int i=0;i<18;i++)
        {
            float mid=(low+high)*.5f;
            if(InputForAngle31(mid)<limitInput-.00001f)low=mid;else high=mid;
        }
        return high;
    }
    private bool IsAngleLimited31(float angleDeg)
    {
        if(Mathf.Abs(angleDeg)<.01f)return false;
        float input=InputForAngle31(angleDeg);
        float largerInput=InputForAngle31(angleDeg+Mathf.Sign(angleDeg)*.25f);
        return Mathf.Abs(largerInput-input)<.00001f;
    }
    private float InputForAngle31(float angleDeg)
    {
        if(Mathf.Abs(angleDeg)<.001f)return 0f;
        if(angleToInput!=null)return Mathf.Clamp((float)angleToInput.Invoke(car,new object[]{angleDeg}),-1f,1f);
        // Exact pre-3.1 input scale. The old controller clamps its resulting
        // target angle separately, so never divide by the Normal stability cap.
        float speed=car.SpeedKmh;
        float scale=car.maximumSteeringAngle/(1f+car.CurrentHandlingParameters.steeringSensitivity*speed*speed);
        Vector3 local=car.transform.InverseTransformDirection(body.linearVelocity);
        float legacyBeta=Mathf.Atan2(local.x,Mathf.Max(.1f,Mathf.Abs(local.z)))*Mathf.Rad2Deg;
        bool counter=car.CurrentHandlingMode!=PrototypeCarController.HandlingMode.Arcade&&speed>18f&&angleDeg*legacyBeta>0f;
        if(counter)scale=Mathf.Min(car.maximumSteeringAngle,scale*Mathf.Lerp(1f,1.65f,(float)countersteerState.GetValue(car)));
        return Mathf.Clamp(angleDeg/Mathf.Max(.01f,scale),-1f,1f);
    }
    private void LogAndNext(string detail)
    {
        marksAfter=(int)marksField.GetValue(effects);
        bool held=longestHold>=1f; bool caught=held&&recoveryTime>0;
        var mesh=meshField.GetValue(effects) as Mesh;
        int badMarkVertices=0;
        if(mesh!=null)
        {
            Vector3[] vertices=mesh.vertices; Color32[] colors=mesh.colors32;
            for(int i=0;i<vertices.Length&&i<colors.Length;i++)
                if(colors[i].a>0 && (Mathf.Abs(vertices[i].y-(PadY+.012f))>.05f || Mathf.Abs(vertices[i].x)>HalfWidth || Mathf.Abs(vertices[i].z)>HalfLength)) badMarkVertices++;
        }
        Debug.Log($"PHYSICS22 DRIFT id={Current.id} entry={Current.speed:F0} mode={Current.mode} assist={Current.assist} handbrake={Current.handbrake} driveRequest={DriveRequestLabel} currentDrive={car.CurrentDrivetrain} frontFraction={car.FrontDriveFraction:F3} maxAngle={maxBeta:F1} hold10to25={longestHold:F2}s held={held} catch={caught} recovery={recoveryTime:F2}s counterAfter={counterAt:F2}s speedAtHold={speedAtDrift:F1} endSpeed={car.SpeedKmh:F1} yawPeak={peakYaw:F2} steerPeak={maxSteer:F1} sideSlip={peakSideSlip:F2} forwardSlip={peakLongSlip:F2} minPadWheels={minContacts} maxTilt={maxTiltDeg:F3} maxRoll={maxRollDeg:F3} airborneSteps={airborneSteps} wheelLiftSteps={wheelLiftSteps} twoOrFewerContactSteps={twoOrFewerContactSteps} longestWheelLiftSteps={longestWheelLiftSteps} longestWheelLiftSeconds={longestWheelLiftSteps*Time.fixedDeltaTime:F3} espSteps={espSteps} tcsSteps={tcsSteps} particles={peakParticles} marks={(marksAfter-marksBefore+1024)%1024} tyreAudio={peakSound:F3} normalParticles={normalSmoke:F0} normalMarks={controlMarks} controlPeakSlip={controlPeakSlip:F2} lowSlipMarks={lowSlipMarks} misplacedMarkVertices={badMarkVertices} normalAudio={normalSound:F3} outcome={detail}");
        if(driver31)
            Debug.Log($"PHYSICS31 DRIVER RESULT id={Current.id} level={tuningLevel} entry={Current.speed:F0} handbrake={Current.handbrake} " +
                $"actualEntry={speedAtInitiate:F2} turnBuildSeconds={turnBuildSeconds:F3} hbAppliedSeconds={handbrakeSeconds:F3} minimumForwardMps={minimumForwardSpeed:F3} " +
                $"holdThrottleMean={(holdSampleSeconds>0f?holdThrottleIntegral/holdSampleSeconds:0f):F3} " +
                $"requestedAnglePeakDeg={maxRequestedSteer:F2} saturatedCommands={saturatedCommandCount}/{driverCommandCount} " +
                $"finalGear={car.GearLabel} finalEngineRpm={car.EngineRpm:F1} gripAwareYaw={gripAwareYaw31} driveRequest={DriveRequestLabel} currentDrive={car.CurrentDrivetrain} frontFraction={car.FrontDriveFraction:F3} held={held} catch={caught}; " +
                "true signed beta; held interval restricted to Hold phase and forward motion; " +
                "stability observation window=Initiate/Hold/Recover; maxTilt/maxRoll in degrees; airborneSteps means zero pad contacts");
        if(++index>=jobs.Count){Finish(true,"all scripted fixture observations completed; inspect each held/catch result");return;} Begin();
    }
    private void Finish(bool success,string reason)
    {
        if(stage==Stage.Done)return; stage=Stage.Done;
        if(body!=null&&pad!=null){body.position=originalPosition;body.rotation=originalRotation;body.linearVelocity=originalVelocity;body.angularVelocity=originalAngularVelocity;car.RestoreDrivetrainState(originalDrivetrain);}
        if(pad!=null)Destroy(pad);
        if(success)Debug.Log("PHYSICS22 DRIFT COMPLETE: "+reason);else Debug.LogError("PHYSICS22 DRIFT FAIL: "+reason);
        EditorApplication.Exit(success?0:1);
    }
}
#endif
