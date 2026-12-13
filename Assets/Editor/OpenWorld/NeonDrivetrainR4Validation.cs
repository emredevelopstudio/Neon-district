#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// R3-compatible baseline. Running commands use the normal key backend only.
// Optional R4 telemetry is read, never emulated by modifying wheels or forces.
[InitializeOnLoad]
public static class NeonDrivetrainR4Validation
{
    private const string Pending = "NeonDrivetrainR4Validation.Pending";
    static NeonDrivetrainR4Validation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("DRIVETRAIN R4 FAIL: edit mode required"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, false);
        NeonNitroAccelerationValidation.RunInteractive();
        if (!EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("DRIVETRAIN R4 FAIL: isolated bootstrap refused"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, true);
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        { SessionState.SetBool(Pending, false); NeonInputBindings.EndValidationInput(); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
        SessionState.SetBool(Pending, false);
        new GameObject("TEMP R4 key-path drivetrain baseline").AddComponent<NeonDrivetrainR4Runner>();
    }
}

[DefaultExecutionOrder(20000)]
public sealed class NeonDrivetrainR4Runner : MonoBehaviour
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const float PadY=500f, Lead=1f, Build=.6f, Demand=2f, Counter=1.2f, Recover=6f;
    private const float ModeratePeriod=.4f, ModerateDuty=.4f, AngleBand=.15f;
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    private static readonly string[] Vehicles = { "bmw_m4_f82", "bmw", "c63_coupe", "bmw_m4_g82" };
    private PrototypeCarController car;
    private Rigidbody body;
    private VehicleTuning tuning;
    private NeonTuningProfile workshop;
    private VillaVehicleSelection selection;
    private VehicleAssistSystem assist;
    private NeonBakedWorldStreamer streamer;
    private GameObject pad;
    private Collider padCollider;
    private StreamWriter csv;
    private MethodInfo selectModel, setAssists, requestDrive, gearRatioMethod, finalDriveMethod;
    private FieldInfo manualField, gearField, reverseField, shiftField;
    private readonly Dictionary<Type,Dictionary<string,MemberInfo>> optional = new Dictionary<Type,Dictionary<string,MemberInfo>>();
    private string vehicle, demand, assists, drivetrain, label, phase, keys="none";
    private string suite="baseline", scenario="matched", lastObservedGear, testDriver="v2", brakeStopReason="not_stopped";
    private float maxMovingBeta,brakePreviousSigned,brakeStopAt=-1f,brakeStopLateralMps;
    private Vector3 brakeDirection,brakePreviousVelocity;
    private bool brakeKey, roadEnded, counterLatched, roadBrakeReady;
    private float requestedScale=1f, targetBeta, driverYawReference, counterPulseSign;
    private float roadReached100At, launchAt, brakeAt, brakePath, brakeEntry, lastGearChangeAt;
    private float maxMomentIdentityError, maxAxleTransferError, maxBudgetExcess, maxFractionError;
    private int budgetViolations, offStageViolations, fractionViolations, identityViolations, differentialViolations, auditSamples, auditMissing;
    private int updateSamples; private float updateDuration, maximumUpdateDt, lastUpdateSimDt, lastUpdateWallDt;
    private Vector3 brakeLastPosition;
    private float poweredInitiatedAt=-1f,qualifiedHeldSeconds,longestQualifiedHeld,counterAnchorAngle;
    private int counterCommandDirection;
    private bool counterProbeChecked,counterProbeValid;
    private string counterProbeStatus="NA_no_counter";
    private int level, fixedGear, oldTarget, oldVsync, completed, unavailable, samples, minContacts, demandSamples;
    private int steerKey, commandNumber, espSteps, tcsSteps, offReportedSteps, limiterSteps;
    private float entryKmh, turnAngle, oldStep, oldScale, targetAngle, gasDuty;
    private float maxBeta, maxYaw, maxTilt, maxEngine, maxWheelSum, demandBeta, demandRearSlip, demandYaw;
    private float angleSum, angleErrorSum, speedSum, stableSeconds, recoveryAt, longestHeld, heldSeconds;
    private float poweredSeconds, longestPowered, counterKeyAt, counterWheelAt, peakAy, minForward, peakAngle;
    private bool done, active, settingsCaptured, gasKey, optionalOffAudit;
    private double wallStart, seedAt, commandAt;
    private Vector3 startPosition, previousVelocity;

    private IEnumerator Start()
    {
        var stack = new Stack<IEnumerator>(); stack.Push(Suite());
        while (stack.Count>0 && !done)
        {
            object wait=null; bool advanced=false; Exception failure=null;
            try
            {
                var current=stack.Peek(); advanced=current.MoveNext();
                if(advanced)wait=current.Current; else { (current as IDisposable)?.Dispose(); stack.Pop(); }
            }
            catch(Exception ex){failure=ex;}
            if(failure!=null){Finish(false,failure.ToString());yield break;}
            if(!advanced)continue;
            if(wait is IEnumerator nested){stack.Push(nested);continue;}
            yield return wait;
        }
        if(!done)Finish(true,"cases="+completed+" notAvailable="+unavailable+"; completed means measured, not all goals passed; no subjective drift acceptance");
    }
    private IEnumerator Suite()
    {
        yield return null; yield return null;
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false),"preferences not isolated");
        car=FindFirstObjectByType<PrototypeCarController>(); Check(car!=null,"controller missing");
        body=car.GetComponent<Rigidbody>(); tuning=car.GetComponent<VehicleTuning>(); workshop=car.GetComponent<NeonTuningProfile>();
        selection=car.GetComponent<VillaVehicleSelection>(); assist=car.GetComponent<VehicleAssistSystem>();
        streamer=FindFirstObjectByType<NeonBakedWorldStreamer>();
        Check(body!=null&&tuning!=null&&workshop!=null&&selection!=null&&assist!=null,"vehicle component missing");
        Check(car.enabled&&!body.isKinematic&&!NeonPauseMenu.IsPaused,"vehicle unavailable");
        var villa=car.GetComponent<VillaGarageTransition>(); var walker=car.GetComponent<GarageFirstPerson>(); var lift=car.GetComponent<GarageWorkshopInteractions>();
        Check((villa==null||!villa.InVilla)&&(walker==null||!walker.IsOnFoot)&&(lift==null||!lift.LiftRaised)&&!tuning.ShopOpen,"protected garage interaction active");
        Type type=typeof(PrototypeCarController);
        selectModel=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Members,null,new[]{typeof(string),typeof(bool)},null);
        setAssists=typeof(VehicleAssistSystem).GetMethod("SetAssists",Members,null,new[]{typeof(bool),typeof(bool)},null);
        requestDrive=type.GetMethod("RequestDrivetrain",Members); gearRatioMethod=type.GetMethod("GearRatio",Members); finalDriveMethod=type.GetMethod("FinalDrive",Members);
        manualField=type.GetField("manualTransmission",Members); gearField=type.GetField("displayGear",Members);
        reverseField=type.GetField("displayReverse",Members); shiftField=type.GetField("shiftTimeRemaining",Members);
        Check(selectModel!=null&&manualField!=null&&gearField!=null&&reverseField!=null&&shiftField!=null,"R3 selection/manual-gear setup API unavailable");
        string[] args=Environment.GetCommandLineArgs();
        suite=Arg(args,"-r4-suite","baseline");
        Check(suite=="baseline"||suite=="road"||suite=="drift","suite must be baseline, road or drift");
        testDriver=Arg(args,"-r4-driver","v2");Check(testDriver=="v2"||testDriver=="v3","driver must be v2 or v3");
        Check(testDriver=="v2"||suite=="drift","v3 is a separately selected drift input driver");
        requestedScale=float.Parse(Arg(args,"-r4-timescale","1"),C);
        Check(requestedScale>=1f&&requestedScale<=4f&&(!float.IsNaN(requestedScale)),"timescale must be 1..4");
        Check(suite!="baseline"||Mathf.Abs(requestedScale-1f)<.000001f,"baseline v1 requires timescale1");
        string selected=Arg(args,"-r4-vehicle",suite=="baseline"?"bmw_m4_f82":"all"); Check(selected=="all"||Array.IndexOf(Vehicles,selected)>=0,"invalid vehicle");
        string[] levels=Options(args,"-r4-levels","0,3",new[]{"0","3"});
        string[] modes=Options(args,"-r4-assists","On,Off",new[]{"On","Off","EspOnly","TcsOnly"});
        string[] drives=Options(args,"-r4-drives","native",new[]{"native","rwd","awd"});
        string[] demands=Options(args,"-r4-demands","coast,moderate,full",new[]{"coast","moderate","full"});
        string[] speeds=Options(args,"-r4-speeds","50,90",new[]{"50","90","130"});
        fixedGear=int.Parse(Arg(args,"-r4-gear","2"),C); Check(fixedGear>=2&&fixedGear<=4,"gear must be2..4; default2 for50/90 baseline");
        Check(suite!="baseline"||Array.IndexOf(speeds,"130")<0||fixedGear>=3,"130kmh requires gear3 or4; never use second-gear limiter as drift evidence");
        turnAngle=float.Parse(Arg(args,"-r4-turn-angle","3"),C); Check(turnAngle>=.5f&&turnAngle<=8f,"turn-angle must be0.5..8 degrees");
        label=Arg(args,"-r4-label","R3-baseline");
        foreach(char c in label)Check(char.IsLetterOrDigit(c)||c=='-'||c=='_',"label must be a simple identifier");
        oldStep=Time.fixedDeltaTime;oldScale=Time.timeScale;oldTarget=Application.targetFrameRate;oldVsync=QualitySettings.vSyncCount;
        settingsCaptured=true;Time.fixedDeltaTime=.01f;Time.timeScale=requestedScale;Application.targetFrameRate=Mathf.RoundToInt(120f*requestedScale);QualitySettings.vSyncCount=0;
        wallStart=Time.realtimeSinceStartupAsDouble; OpenCsv(args);CreatePad();NeonInputBindings.BeginValidationInput();
        if(suite!="baseline"){yield return ExtendedSuite(args,selected);yield break;}
        Debug.Log("DRIVETRAIN R4 CONFIG driver=R4-baseline-key-v1 label="+label+" fixedDt=.01 timeScale=1 targetUpdateHz=120 padY=500 manualGear="+fixedGear+
            " turnTargetDeg="+F(turnAngle)+" leadSeconds=1 buildSeconds=.6 demandSeconds=2 counterDoseSeconds=1.2 recoverySeconds=6 moderateWDuty=.4 periodSeconds=.4"+
            "; one straight speed seed; no beta/yaw seed, handbrake, running input/gear/steer/wheel/Rigidbody override; actual key timing logged");
        Debug.Log("DRIVETRAIN R4 GOALS predeclared: flat-pad tilt<25deg and>=3 contacts; powered initiation beta>=10deg for .25s with rear forward slip beyond current tyre peak;"+
            " held beta10..25deg >=1s at>=30kmh with forward travel; recovery beta<5deg and abs(yaw)<.12rad/s for .5s within6s."+
            " Compact fixed-stimulus baseline, not full hold-driver acceptance. Missing Off stage telemetry=NA, not PASS.");
        foreach(string id in Vehicles)
        {
            if(selected!="all"&&selected!=id)continue;vehicle=id;
            foreach(string lev in levels)foreach(string mode in modes)foreach(string drv in drives)foreach(string speed in speeds)foreach(string power in demands)
            {
                level=int.Parse(lev,C);assists=mode;drivetrain=drv;entryKmh=float.Parse(speed,C);demand=power;
                if(((mode=="EspOnly"||mode=="TcsOnly")&&setAssists==null)||(drv=="awd"&&requestDrive==null))
                {unavailable++;Debug.Log("DRIVETRAIN R4 NOT_AVAILABLE "+Identity()+"; no production API; no emulation");continue;}
                yield return Setup();yield return Observe();completed++;
            }
        }
        Check(completed>0||unavailable>0,"empty selection");
    }
    private IEnumerator Setup()
    {
        active=false;NeonInputBindings.SetValidationKeys();keys="none";steerKey=0;gasKey=false;
        Check((bool)selectModel.Invoke(selection,new object[]{vehicle,false}),"model selection failed");yield return null;yield return null;
        foreach(VehicleTuning.Upgrade upgrade in Enum.GetValues(typeof(VehicleTuning.Upgrade)))tuning.SetUpgradeLevel(upgrade,level);
        tuning.SetGearCount(vehicle=="c63_coupe"?9:vehicle=="bmw_m4_g82"?8:6);
        workshop.BeginPreview();for(int i=0;i<workshop.Categories.Length;i++)workshop.SetPreviewLevel(i,i>=16&&i<=24?level:0);
        workshop.Commit();yield return null;
        Check(selection.ActiveVehicleId==vehicle&&workshop.VehicleId==vehicle&&tuning.EngineLevel==level&&tuning.TireLevel==level,"vehicle/tuning fixture mismatch");
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Sport);ConfigureAssists();car.absEnabled=!(suite=="road"&&scenario=="brake_noabs");car.ClearDriverInput();car.EngineRunning=false;
        body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.position=new Vector3(0f,PadY+.8f,0f);body.rotation=Quaternion.identity;Physics.SyncTransforms();
        if(requestDrive!=null&&drivetrain!="native")
        {
            Type enumType=requestDrive.GetParameters()[0].ParameterType;object wanted=Enum.Parse(enumType,drivetrain=="rwd"?"Rwd":"Awd");
            requestDrive.Invoke(car,new[]{wanted});
            for(int i=0;i<100&&IsTrue(Value(car,"DrivetrainChangePending"));i++)yield return new WaitForFixedUpdate();
            Check(!IsTrue(Value(car,"DrivetrainChangePending")),"drivetrain request never committed");
            Check(string.Equals(Text(car,"CurrentDrivetrain"),wanted.ToString(),StringComparison.OrdinalIgnoreCase),"drivetrain selection mismatch");
        }
        yield return new WaitForSeconds(1.5f);Check(PadContacts()==4&&Mathf.Abs(body.linearVelocity.y)<.1f,"vehicle did not settle on pad");
        if(requestDrive==null&&drivetrain=="rwd")
        {
            int front=0,rear=0;foreach(var w in car.wheels)if(w!=null&&w.driven){if(w.steering)front++;else rear++;}
            Check(front==0&&rear==2,"R3 native drivetrain is not rear-only baseline");
        }
        // Setup only. Never written again while the case is active.
        if(suite!="baseline")fixedGear=ChooseGear(entryKmh);
        manualField.SetValue(car,suite!="road");gearField.SetValue(car,fixedGear);reverseField.SetValue(car,false);shiftField.SetValue(car,0f);
        car.ClearDriverInput();car.EngineRunning=true;
        body.linearVelocity=Vector3.forward*(entryKmh/3.6f);body.angularVelocity=Vector3.zero;body.WakeUp();
        seedAt=Time.timeAsDouble;commandAt=seedAt;startPosition=body.position;previousVelocity=body.linearVelocity;
        phase="lead";samples=demandSamples=espSteps=tcsSteps=offReportedSteps=limiterSteps=commandNumber=0;minContacts=4;
        maxBeta=maxYaw=maxTilt=maxEngine=maxWheelSum=demandBeta=demandRearSlip=demandYaw=0f;
        angleSum=angleErrorSum=speedSum=stableSeconds=heldSeconds=longestHeld=poweredSeconds=longestPowered=peakAy=peakAngle=0f;
        recoveryAt=counterKeyAt=counterWheelAt=-1f;minForward=float.PositiveInfinity;
        optionalOffAudit=Has(car.wheels[0],"TcsCutNm")&&Has(car.wheels[0],"EspBrakeRequestedNm");
        brakeKey=roadEnded=counterLatched=roadBrakeReady=false;
        poweredInitiatedAt=-1f;qualifiedHeldSeconds=longestQualifiedHeld=counterAnchorAngle=0f;counterCommandDirection=0;
        counterProbeChecked=counterProbeValid=false;counterProbeStatus="NA_no_counter";roadReached100At=launchAt=brakeAt=brakeStopAt=-1f;brakePath=brakeEntry=maxMovingBeta=brakePreviousSigned=brakeStopLateralMps=0f;brakeLastPosition=body.position;brakeStopReason="not_stopped";
        lastObservedGear=car.GearLabel;lastGearChangeAt=-10f;
        maxMomentIdentityError=maxAxleTransferError=maxBudgetExcess=maxFractionError=0f;
        budgetViolations=offStageViolations=fractionViolations=identityViolations=differentialViolations=auditSamples=auditMissing=updateSamples=0;
        updateDuration=maximumUpdateDt=targetBeta=driverYawReference=0f;active=true;
        Debug.Log("DRIVETRAIN R4 CASE "+Identity()+" currentDrive="+Text(car,"CurrentDrivetrain")+" frontFraction="+Text(car,"FrontDriveFraction")+
            " regularPeakNm="+F(car.RegularPeakTorqueNm)+" regularPeakKw="+F(car.RegularPeakPowerKw)+" massKg="+F(body.mass)+" inertiaY="+F(body.inertiaTensor.y)+
            " initialBeta=0 initialYaw=0 optionalOffAudit="+optionalOffAudit+"; engine_nm is controller demand before wheel assists, not measured crank torque");
    }
    private void ConfigureAssists()
    {
        bool esp=assists=="On"||assists=="EspOnly",tcs=assists=="On"||assists=="TcsOnly";
        if(setAssists!=null)
        {
            setAssists.Invoke(assist,new object[]{esp,tcs});
            Check(Text(assist,"EspEnabled")==esp.ToString()&&Text(assist,"TcsEnabled")==tcs.ToString(),"independent assist setup mismatch");
        }
        else
        {
            string wanted=assists=="On"?"Normal":"Off";
            for(int i=0;i<4&&assist.Mode.ToString()!=wanted;i++)assist.CycleMode();
            Check(assist.Mode.ToString()==wanted,"R3 assist setup mismatch");
        }
        car.absEnabled=true;
    }
    private IEnumerator Observe()
    {
        if(suite!="baseline"){yield return ObserveExtended();yield break;}
        while(Time.timeAsDouble-seedAt<Lead+Build+Demand+Counter+Recover)
        {
            Check(!Held()&&car.enabled&&!body.isKinematic&&!NeonPauseMenu.IsPaused&&!tuning.ShopOpen,"driving held during measurement");
            Check(car.ManualTransmission&&car.GearLabel==fixedGear.ToString(C),"fixed setup gear changed during measurement");yield return null;
        }
        active=false;NeonInputBindings.SetValidationKeys();keys="none";
        Debug.Log("DRIVETRAIN R4 OBSERVED "+Identity()+" samples="+samples+" demandSamples="+demandSamples+
            " demandMeanAngle="+F(angleSum/Mathf.Max(1,demandSamples))+" demandAngleMeanAbsError="+F(angleErrorSum/Mathf.Max(1,demandSamples))+
            " demandMeanSpeed="+F(speedSum/Mathf.Max(1,demandSamples))+" demandPeakBeta="+F(demandBeta)+" demandPeakYaw="+F(demandYaw)+" demandRearForwardSlip="+F(demandRearSlip)+
            " peakBeta="+F(maxBeta)+" peakYaw="+F(maxYaw)+" peakTilt="+F(maxTilt)+" minPadContacts="+minContacts+" counterKeyAt="+F(counterKeyAt)+" counterWheelAt="+F(counterWheelAt)+
            " longestPoweredSeconds="+F(longestPowered)+" longestHeldSeconds="+F(longestHeld)+" recoverySeconds="+F(recoveryAt)+
            " peakEngineDemandNm="+F(maxEngine)+" peakWheelMotorSumNm="+F(maxWheelSum)+" peakAy="+F(peakAy)+" peakAngle="+F(peakAngle)+" minForwardMps="+F(minForward)+
            " espSteps="+espSteps+" tcsSteps="+tcsSteps+" offNonzeroReportedSteps="+offReportedSteps+" limiterSteps="+limiterSteps+
            " stableGoal="+(maxTilt<25f&&minContacts>=3)+" initiationObserved="+(longestPowered>=.25f)+" heldGoal="+(longestHeld>=1f)+" recoveryGoal="+(recoveryAt>=0f)+
            " offStageAuditAvailable="+optionalOffAudit+"; compare actual matched angles/speeds; COMPLETE is not a drift-success claim");
        Check(samples>20&&demandSamples>20,"missing measurement samples");csv.Flush();
    }
    private string Phase(float t)
    {
        if(suite!="baseline")return ExtendedPhase(t);
        if(t<Lead)return "lead";if(t<Lead+Build)return "build";if(t<Lead+Build+Demand)return "demand";
        if(t<Lead+Build+Demand+Counter)return "counter_dose";return "recover";
    }
    private void Update()
    {
        if(done||!settingsCaptured)return;
        if(Time.realtimeSinceStartupAsDouble-wallStart>5400d){Finish(false,"wall timeout");return;}
        if(!active)return;
        lastUpdateSimDt=Time.deltaTime;lastUpdateWallDt=Time.unscaledDeltaTime;updateSamples++;updateDuration+=lastUpdateSimDt;maximumUpdateDt=Mathf.Max(maximumUpdateDt,lastUpdateSimDt);
        float t=(float)(Time.timeAsDouble-seedAt),beta=Beta(),yaw=Vector3.Dot(body.angularVelocity,car.transform.up);string current=Phase(t);
        targetAngle=current=="build"||current=="demand"?turnAngle:current=="lead"?0f:Mathf.Clamp(.6f*beta-8f*yaw,-12f,12f);
        gasDuty=current=="demand"?(demand=="full"?1f:demand=="moderate"?ModerateDuty:0f):current=="counter_dose"&&t<Lead+Build+Demand+.8f?ModerateDuty:0f;
        float dutyClock=current=="demand"?t-Lead-Build:t-Lead-Build-Demand;
        bool nextBrake=false;
        if(suite!="baseline")ExtendedDriver(t,current,beta,yaw,out dutyClock,out nextBrake);
        bool nextGas=gasDuty>=1f||(gasDuty>0f&&Mathf.Repeat(Mathf.Max(0f,dutyClock),ModeratePeriod)<ModeratePeriod*gasDuty);
        int direction=0;
        if(Mathf.Abs(targetAngle)>.05f)
        {
            int sign=targetAngle>0f?1:-1;float actual=car.SteeringAngle*sign,target=Mathf.Abs(targetAngle);
            direction=actual<target-AngleBand?sign:actual>target+AngleBand?0:steerKey==sign?sign:0;
        }
        if(suite=="drift")ArmCounterProbe(t,current,beta,direction,steerKey);
        if(nextGas==gasKey&&nextBrake==brakeKey&&direction==steerKey&&current==phase)return;
        phase=current;gasKey=nextGas;brakeKey=nextBrake;steerKey=direction;commandAt=Time.timeAsDouble;commandNumber++;
        var pressed=new List<KeyCode>();if(brakeKey)pressed.Add(NeonInputBindings.Key(NeonInputBindings.Action.DriveReverse));if(gasKey)pressed.Add(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
        if(steerKey!=0)pressed.Add(NeonInputBindings.Key(steerKey<0?NeonInputBindings.Action.SteerLeft:NeonInputBindings.Action.SteerRight));
        keys=pressed.Count==0?"none":string.Join("+",pressed);NeonInputBindings.SetValidationKeys(pressed.ToArray());
        if(suite!="drift"&&(current=="counter_dose"||current=="counter")&&counterKeyAt<0f&&Mathf.Abs(beta)>=5f&&steerKey*beta>0f)counterKeyAt=t;
    }
    private void FixedUpdate()
    {
        if(done||!active||csv==null||roadEnded)return;
        try
        {
            float t=(float)(Time.fixedTimeAsDouble-seedAt),speed=car.SpeedKmh;string observed=Phase(t);
            Vector3 local=car.transform.InverseTransformDirection(body.linearVelocity);
            float beta=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg,yaw=Vector3.Dot(body.angularVelocity,car.transform.up),tilt=Vector3.Angle(car.transform.up,Vector3.up);
            Vector3 accel=(body.linearVelocity-previousVelocity)/Time.fixedDeltaTime;previousVelocity=body.linearVelocity;
            float ay=Vector3.Dot(accel,car.transform.right),wheelSum=0f,rearSlip=0f;bool rearBeyondPeak=false;int contacts=PadContacts();samples++;
            if(t>=Lead)
            {
                minContacts=Mathf.Min(minContacts,contacts);maxBeta=Mathf.Max(maxBeta,Mathf.Abs(beta));maxYaw=Mathf.Max(maxYaw,Mathf.Abs(yaw));maxTilt=Mathf.Max(maxTilt,tilt);
                if(speed>=20f)maxMovingBeta=Mathf.Max(maxMovingBeta,Mathf.Abs(beta));
                maxEngine=Mathf.Max(maxEngine,car.CurrentEngineTorqueNm);minForward=Mathf.Min(minForward,local.z);peakAy=Mathf.Max(peakAy,Mathf.Abs(ay));peakAngle=Mathf.Max(peakAngle,Mathf.Abs(car.SteeringAngle));
                if(assist.EspIntervention>.00001f)espSteps++;if(assist.TcsIntervention>.00001f)tcsSteps++;
                if(assists=="Off"&&(assist.EspIntervention>.00001f||assist.TcsIntervention>.00001f))offReportedSteps++;if(car.IsRevLimiterActive)limiterSteps++;
                if(observed=="demand")
                {demandSamples++;angleSum+=car.SteeringAngle;angleErrorSum+=Mathf.Abs(car.SteeringAngle-turnAngle);speedSum+=speed;demandBeta=Mathf.Max(demandBeta,Mathf.Abs(beta));demandYaw=Mathf.Max(demandYaw,Mathf.Abs(yaw));}
                if(suite!="drift"&&(observed=="counter_dose"||observed=="counter")&&counterWheelAt<0f&&Mathf.Abs(beta)>=5f&&car.SteeringAngle*beta>0f)counterWheelAt=t;
                bool held=(observed=="counter_dose"||observed=="hold")&&contacts>=3&&speed>=30f&&local.z>0f&&Mathf.Abs(beta)>=10f&&Mathf.Abs(beta)<=25f&&(suite!="drift"||beta<0f);
                heldSeconds=held?heldSeconds+Time.fixedDeltaTime:0f;longestHeld=Mathf.Max(longestHeld,heldSeconds);
                qualifiedHeldSeconds=held&&poweredInitiatedAt>=0f&&t>=poweredInitiatedAt?qualifiedHeldSeconds+Time.fixedDeltaTime:0f;
                longestQualifiedHeld=Mathf.Max(longestQualifiedHeld,qualifiedHeldSeconds);
                bool settled=observed=="recover"&&contacts>=3&&local.z>0f&&Mathf.Abs(beta)<5f&&Mathf.Abs(yaw)<.12f;
                stableSeconds=settled?stableSeconds+Time.fixedDeltaTime:0f;
                if(stableSeconds>=.5f&&recoveryAt<0f)recoveryAt=suite=="drift"?t-6.9f:suite=="road"?t-3.2f:t-Lead-Build-Demand-Counter;
            }
            if(suite=="drift")ObserveCounterProbe(t);
            if(suite!="baseline")ObserveRoadAndDrift(t,observed,speed);
            float realMotorSum=0f,realRearMotorSum=0f;
            foreach(var item in car.wheels)if(item!=null&&item.collider!=null)
            {realMotorSum+=item.collider.motorTorque;if(!item.steering)realRearMotorSum+=item.collider.motorTorque;}
            float ratio=ActiveRatio(),finalDrive=ActiveFinalDrive(),efficiency=Number(car,"DrivetrainEfficiency",.82f);
            AuditMoments(t,ratio,finalDrive,efficiency);
            bool writeCsv=suite!="road"||observed=="lane_accel"||observed=="lane_brake"||observed=="brake"||observed=="brake_approach"||(observed=="recover"&&t<3.7f)||samples%5==0;
            for(int i=0;i<car.wheels.Length;i++)
            {
                var wheel=car.wheels[i];if(wheel==null||wheel.collider==null)continue;
                WheelCollider wc=wheel.collider;bool hit=wc.GetGroundHit(out WheelHit h);wheelSum+=Mathf.Abs(wc.motorTorque);
                if(hit&&!wheel.steering){rearSlip=Mathf.Max(rearSlip,Mathf.Abs(h.forwardSlip));rearBeyondPeak|=Mathf.Abs(h.forwardSlip)>wc.forwardFriction.extremumSlip;}
                if(!writeCsv)continue;
                Vector3 pv=hit?body.GetPointVelocity(h.point):Vector3.zero;
                float alpha=hit?Mathf.Atan2(Vector3.Dot(pv,h.sidewaysDir),Vector3.Dot(pv,h.forwardDir))*Mathf.Rad2Deg:float.NaN;
                string[] row={label,vehicle,level.ToString(C),drivetrain,Text(car,"CurrentDrivetrain"),Text(car,"RequestedDrivetrain"),Text(car,"DrivetrainChangePending"),assists,
                    F(entryKmh),fixedGear.ToString(C),demand,observed,F(t),F((float)(Time.timeAsDouble-seedAt)),commandNumber.ToString(C),F((float)(commandAt-seedAt)),keys,
                    gasKey?"1":"0",F(gasDuty),steerKey.ToString(C),F(targetAngle),F(car.ThrottleInput),car.BrakeInput?"1":"0",car.HandbrakeInput?"1":"0",Text(car,"RequestedSteeringAngle"),F(car.SteeringAngle),
                    F(speed),F(local.z),F(local.x),F(beta),F(yaw),F(ay),F(tilt),contacts.ToString(C),F(body.position.x-startPosition.x),F(body.position.y-PadY),F(body.position.z-startPosition.z),
                    car.GearLabel,F(car.EngineRpm),car.IsRevLimiterActive?"1":"0",F(car.CurrentEngineTorqueNm),F(car.RegularPeakTorqueNm),F(car.RegularPeakPowerKw),F(car.RegularTyreGripMultiplier),
                    F(ratio),F(finalDrive),F(efficiency),Has(car,"ActiveGearRatio")?"r4_api":"r3_reflection",Has(car,"DrivetrainEfficiency")?"r4_api":"r3_audited_constant",Text(car,"FrontDriveFraction"),
                    F(assist.EspIntervention),F(assist.TcsIntervention),Text(assist,"EspEnabled"),Text(assist,"TcsEnabled"),car.absEnabled?"1":"0",i.ToString(C),wc.name,wheel.steering?"1":"0",wheel.driven?"1":"0",
                    Text(wheel,"DriveFraction"),F(wc.steerAngle),hit?"1":"0",hit&&h.collider==padCollider?"1":"0",hit?F(h.force):"NA",hit?F(h.forwardSlip):"NA",hit?F(h.sidewaysSlip):"NA",F(alpha),F(wc.rpm),F(wc.radius),F(wc.motorTorque),F(wc.brakeTorque),
                    Text(wheel,"MotorBeforeAssistsNm"),Text(wheel,"TcsCutNm"),Text(wheel,"DifferentialTransferNm"),Text(wheel,"EspBrakeRequestedNm"),Text(wheel,"BrakeBeforeAbsNm"),Text(wheel,"AbsPressure"),
                    F(wc.forwardFriction.extremumSlip),F(wc.forwardFriction.asymptoteSlip),F(wc.forwardFriction.extremumValue),F(wc.forwardFriction.stiffness),F(wc.sidewaysFriction.extremumSlip),
                    F(wc.sidewaysFriction.asymptoteSlip),F(wc.sidewaysFriction.extremumValue),F(wc.sidewaysFriction.stiffness),F(body.mass),F(body.inertiaTensor.y),F(body.centerOfMass.y),Held()?"1":"0",Text(car,"ShiftTimeRemaining"),Text(car,"PhysicsStepIndex"),Text(car,"DifferentialDissipatedPowerW"),Text(wheel,"NitroTcsCutNm"),
                    suite,scenario,Text(assist,"ElectronicYawTorqueNm"),F(Time.fixedDeltaTime),F(lastUpdateSimDt),F(lastUpdateWallDt),F(Time.timeScale),F(targetBeta),F(driverYawReference),brakeKey?"1":"0",counterProbeStatus,F(counterAnchorAngle),counterCommandDirection.ToString(C),
                    counterWheelAt>=counterKeyAt&&counterKeyAt>=0f?F(counterWheelAt-counterKeyAt):"NA",F(poweredInitiatedAt),F(heldSeconds),F(qualifiedHeldSeconds),testDriver,F(DriftGearHeadroom()),F(maxMovingBeta),brakeStopReason,F(brakeStopAt>=0f?brakeStopAt-brakeAt:-1f),F(brakeStopLateralMps)};
                Check(row.Length==Columns.Length,"CSV schema mismatch");if(writeCsv)csv.WriteLine(string.Join(",",row));
            }
            if(t>=Lead)
            {
                maxWheelSum=Mathf.Max(maxWheelSum,wheelSum);if(observed=="demand")demandRearSlip=Mathf.Max(demandRearSlip,rearSlip);
                bool powered=(observed=="demand"||observed=="power"||observed=="hold")&&demand!="coast"&&contacts>=3&&local.z>0f&&beta<=-10f&&rearBeyondPeak&&realMotorSum>1f&&realRearMotorSum>1f;
                poweredSeconds=powered?poweredSeconds+Time.fixedDeltaTime:0f;longestPowered=Mathf.Max(longestPowered,poweredSeconds);
                if(poweredSeconds>=.25f&&poweredInitiatedAt<0f)poweredInitiatedAt=t;
            }
            Check(body.position.y>PadY-2f&&Mathf.Abs(body.position.x)<950f&&body.position.z>-600f&&body.position.z<1600f,"vehicle left safe pad volume");
            Check(Mathf.Abs(Time.fixedDeltaTime-.01f)<.0000001f&&Mathf.Abs(Time.timeScale-requestedScale)<.0000001f,"measurement timing changed");
        }
        catch(Exception ex){Finish(false,ex.ToString());}
    }
    // Separate R4 suites. Baseline v1 keeps its original stimulus and timing.
    private IEnumerator ExtendedSuite(string[] args,string selected)
    {
        string[] levels=Options(args,"-r4-levels","0,3",new[]{"0","3"});
        string[] modes=Options(args,"-r4-assists","On,Off",new[]{"On","Off","EspOnly","TcsOnly"});
        string[] drives=Options(args,"-r4-drives","rwd,awd",new[]{"native","rwd","awd"});
        string[] tests=suite=="road"?Options(args,"-r4-road-cases","launch,brake_abs,brake_noabs,lane150,lane200",new[]{"launch","brake_abs","brake_noabs","lane150","lane200"}):
            Options(args,"-r4-speeds","50,90,130",new[]{"50","90","130"});
        Debug.Log("DRIVETRAIN R4 MATRIX CONFIG suite="+suite+" driver=R4-input-"+testDriver+" driftGearHeadroom="+F(DriftGearHeadroom())+" timeScale="+F(requestedScale)+" targetUpdateHz="+Application.targetFrameRate+
            " fixedDt=.01; aggregate/audit100Hz; road straight CSV20Hz, lane/counter/drift CSV100Hz; no seeded beta/yaw, no running state override");
        Debug.Log("DRIVETRAIN R4 MATRIX GOALS predeclared: motor demand<=regularPeak; F82 regularPeak<=1000Nm; RWD front motor0, drive fractions sum1; "+
            "actual motor=beforeAssists-TcsCut+DifferentialTransfer within .02Nm; differential axle transfer sum0 within .02Nm, dissipated power>=-.01W; "+
            "Off TCS/NitroTCS/ESP brake/electronic yaw zero within .01Nm; missing telemetry is NA. Stable tilt<25deg/>=3contacts and moving beta at>=20kmh road<35deg/drift<75deg; raw beta retained; "+
            "drift held10..25deg>=1s/forward/>=30kmh, recovery<5deg/<.12rad/s sustained.5s within6s. COMPLETE never implies PASS.");
        foreach(string id in Vehicles)
        {
            if(selected!="all"&&id!=selected)continue;vehicle=id;
            foreach(string lev in levels)foreach(string drv in drives)foreach(string mode in modes)foreach(string test in tests)
            {
                level=int.Parse(lev,C);drivetrain=drv;assists=mode;demand="full";
                scenario=suite=="road"?test:"powerslide_hold_counter";
                // TCS is inactive under straight service braking. One On run
                // per actual drivetrain still checks its mechanical differential.
                if(suite=="road"&&test.StartsWith("brake_",StringComparison.Ordinal)&&mode!="On"&&Array.IndexOf(modes,"On")>=0)continue;
                entryKmh=suite=="drift"?float.Parse(test,C):test=="launch"?0f:test=="lane150"?150f:test=="lane200"?200f:100f;
                if((drv=="awd"&&requestDrive==null)||((mode=="EspOnly"||mode=="TcsOnly")&&setAssists==null))
                {unavailable++;Debug.Log("DRIVETRAIN R4 NOT_AVAILABLE "+Identity());continue;}
                yield return Setup();yield return Observe();completed++;
            }
        }
        Check(completed>0||unavailable>0,"empty matrix selection");
    }
    private int ChooseGear(float speed)
    {
        if(speed<1f)return 1;
        MethodInfo limit=typeof(PrototypeCarController).GetMethod("GearLimitKmh",Members);
        Check(limit!=null,"mechanical gear-limit API missing");
        for(int g=2;g<=car.GearCount;g++)
            if(Convert.ToSingle(limit.Invoke(car,new object[]{g}),C)>=speed*DriftGearHeadroom())return g;
        throw new InvalidOperationException("no suitable gear with headroomFactor "+DriftGearHeadroom()+" for "+speed);
    }
    private float DriftGearHeadroom()=>suite=="drift"&&testDriver=="v3"?1.6f:1.15f;
    private string ExtendedPhase(float t)
    {
        if(t<Lead)return "lead";
        if(suite=="drift")
        {
            if(t<1.8f)return "build";if(t<3.3f)return "power";if(t<6.3f)return "hold";
            if(t<6.9f)return "counter";return "recover";
        }
        if(scenario=="launch")return roadReached100At<0f?"accel":t<roadReached100At+1f?"coast":"brake";
        if(scenario.StartsWith("brake_",StringComparison.Ordinal))return roadBrakeReady?"brake":"brake_approach";
        if(t<1.8f)return "lane_accel";if(t<2.4f)return "coast";if(t<3.2f)return "lane_brake";return "recover";
    }
    private float DriftHoldAngle(float beta,float yaw,float wantedBeta,float wantedYaw)
    {
        Vector3 v=car.transform.InverseTransformDirection(body.linearVelocity);
        // Common kinematic front-contact direction plus measured beta/yaw
        // feedback. This only chooses ordinary keys, never changes tyre forces.
        float frontTravel=Mathf.Atan2(v.x+yaw*car.Wheelbase*.5f,Mathf.Max(5f,v.z))*Mathf.Rad2Deg;
        return Mathf.Clamp(frontTravel+(wantedBeta==0f?0f:2f)+(suite=="drift"&&testDriver=="v3"?.75f:.45f)*(beta-wantedBeta)-8f*(yaw-wantedYaw),-18f,18f);
    }
    private void ExtendedDriver(float t,string current,float beta,float yaw,out float clock,out bool brake)
    {
        brake=false;clock=Mathf.Max(0f,t-Lead);targetBeta=driverYawReference=0f;
        if(suite=="road")
        {
            targetAngle=0f;gasDuty=current=="accel"||current=="lane_accel"||current=="brake_approach"?1f:0f;brake=current=="brake"||current=="lane_brake";
            if(current=="lane_accel"||current=="lane_brake")
            {
                float u=current=="lane_accel"?t-1f:t-2.4f;
                targetAngle=(u<.2f?1f:u<.6f?-1f:1f)*12f;
            }
            else if(current=="recover")targetAngle=DriftHoldAngle(beta,yaw,0f,0f);
            return;
        }
        float v=Mathf.Max(5f,car.SpeedKmh/3.6f);
        float entryAngle=Mathf.Clamp(2f+Mathf.Atan(.7f*Physics.gravity.magnitude*car.Wheelbase/(entryKmh/3.6f*entryKmh/3.6f))*Mathf.Rad2Deg,2f,12f);
        targetBeta=current=="hold"||current=="power"?-17f:0f;
        driverYawReference=targetBeta==0f?0f:(testDriver=="v3"?.85f:.55f)*Physics.gravity.magnitude/v;
        if(current=="lead"){targetAngle=gasDuty=0f;return;}
        if(current=="build"){targetAngle=entryAngle;gasDuty=.25f;clock=t-1f;return;}
        if(current=="power"||current=="hold")
        {
            float hold=DriftHoldAngle(beta,yaw,-17f,driverYawReference);
            targetAngle=current=="power"?Mathf.Lerp(entryAngle,hold,Mathf.InverseLerp(4f,10f,Mathf.Abs(beta))):hold;
            gasDuty=current=="power"&&Mathf.Abs(beta)<10f?1f:Mathf.Clamp(.65f+.02f*(entryKmh-car.SpeedKmh)-.015f*(Mathf.Abs(beta)-17f),.15f,1f);
            if(testDriver=="v3")gasDuty=Mathf.Clamp(1f-.025f*Mathf.Max(0f,Mathf.Abs(beta)-17f),.55f,1f);
            clock=t-(current=="power"?1.8f:3.3f);return;
        }
        if(current=="counter")
        {
            if(!counterLatched){counterLatched=true;counterPulseSign=Mathf.Abs(beta)>1f?Mathf.Sign(beta):-1f;}
            targetAngle=t<6.5f?counterPulseSign*18f:DriftHoldAngle(beta,yaw,0f,0f);gasDuty=t<6.5f?.4f:0f;clock=t-6.3f;return;
        }
        targetAngle=DriftHoldAngle(beta,yaw,0f,0f);gasDuty=0f;
    }
    private void ArmCounterProbe(float t,string current,float beta,int nextDirection,int previousDirection)
    {
        if(current!="counter"||counterProbeChecked)return;
        counterProbeChecked=true;
        if(t>=6.5f){counterProbeStatus="NA_pulse_missed_by_update";return;}
        if(Mathf.Abs(beta)<5f){counterProbeStatus="NA_no_drift_beta";return;}
        if(nextDirection==0||nextDirection==previousDirection){counterProbeStatus="NA_no_new_key_edge";return;}
        MethodInfo limits=typeof(PrototypeCarController).GetMethod("SteeringLimits",Members);
        if(limits==null){counterProbeStatus="NA_no_limit_api";return;}
        object[] a={Mathf.Sign(nextDirection),0f,0f};limits.Invoke(car,a);
        float available=Mathf.Clamp(nextDirection*(float)a[1],-(float)a[2],(float)a[2]);
        if((available-car.SteeringAngle)*nextDirection<.5f){counterProbeStatus="NA_saturated";return;}
        counterProbeValid=true;counterProbeStatus="armed";counterKeyAt=t;
        counterAnchorAngle=car.SteeringAngle;counterCommandDirection=nextDirection;
    }
    private void ObserveCounterProbe(float t)
    {
        if(!counterProbeValid||counterWheelAt>=0f||t<counterKeyAt)return;
        float processed=Number(car,"steering",0f);
        if(processed*counterCommandDirection<.5f)return;
        if((car.SteeringAngle-counterAnchorAngle)*counterCommandDirection>=.5f)
        {counterWheelAt=t;counterProbeStatus="measured";}
    }
    private void ObserveRoadAndDrift(float t,string observed,float speed)
    {
        if(car.GearLabel!=lastObservedGear){lastObservedGear=car.GearLabel;lastGearChangeAt=t;}
        if(suite!="road")return;
        if(t>=Lead&&scenario.StartsWith("brake_",StringComparison.Ordinal)&&speed>=100f)roadBrakeReady=true;
        if(scenario=="launch"&&launchAt<0f&&car.ThrottleInput>.1f)launchAt=t;
        if(scenario=="launch"&&roadReached100At<0f&&speed>=100f)roadReached100At=t;
        Vector3 velocity=Vector3.ProjectOnPlane(body.linearVelocity,Vector3.up);
        if(car.BrakeInput&&brakeAt<0f)
        {
            brakeAt=t;brakeEntry=speed;brakeLastPosition=body.position;
            brakeDirection=Vector3.ProjectOnPlane(car.transform.forward,Vector3.up).normalized;
            brakePreviousSigned=Vector3.Dot(velocity,brakeDirection);brakePreviousVelocity=velocity;
        }
        // The normal automatic controller changes S from service brake to
        // reverse near standstill. Keep observing the driver's held brake key
        // after braking began, including the speed threshold/zero crossing.
        if(brakeAt<0f||(!car.BrakeInput&&!brakeKey))return;
        float signed=Vector3.Dot(velocity,brakeDirection);
        float segment=Vector3.ProjectOnPlane(body.position-brakeLastPosition,Vector3.up).magnitude;
        bool stopCase=scenario=="launch"||scenario.StartsWith("brake_",StringComparison.Ordinal);
        if(stopCase&&brakePreviousSigned>0f&&signed<=0f)
        {
            float u=Mathf.Clamp01(brakePreviousSigned/(brakePreviousSigned-signed));
            brakePath+=segment*u;brakeStopAt=t-Time.fixedDeltaTime+u*Time.fixedDeltaTime;
            Vector3 atZero=Vector3.Lerp(brakePreviousVelocity,velocity,u);
            brakeStopLateralMps=(atZero-brakeDirection*Vector3.Dot(atZero,brakeDirection)).magnitude;
            brakeStopReason="interpolated_forward_zero_crossing";FinishRoadStop();return;
        }
        brakePath+=segment;brakeLastPosition=body.position;brakePreviousSigned=signed;brakePreviousVelocity=velocity;
        if(stopCase&&speed<.5f)
        {brakeStopAt=t;brakeStopLateralMps=(velocity-brakeDirection*signed).magnitude;brakeStopReason="below_0.5kmh";FinishRoadStop();}
    }
    private void FinishRoadStop()
    {
        roadEnded=true;brakeKey=gasKey=false;keys="none";commandNumber++;commandAt=Time.timeAsDouble;
        // Normal key release only. Do not clamp the body, wheel motion or gear.
        // Further ticks before the next Update do not enter the measurement.
        NeonInputBindings.SetValidationKeys();
    }
    private IEnumerator ObserveExtended()
    {
        float duration=suite=="drift"?12.9f:scenario=="launch"?30f:scenario.StartsWith("brake_",StringComparison.Ordinal)?12f:6.7f;
        while(!roadEnded&&Time.timeAsDouble-seedAt<duration)
        {
            Check(!Held()&&car.enabled&&!body.isKinematic&&!NeonPauseMenu.IsPaused&&!tuning.ShopOpen,"driving held during matrix measurement");
            if(suite=="drift")Check(car.ManualTransmission&&car.GearLabel==fixedGear.ToString(C),"setup drift gear changed");yield return null;
        }
        active=false;NeonInputBindings.SetValidationKeys();keys="none";
        if(counterProbeValid&&counterWheelAt<0f)counterProbeStatus="NA_no_additional_movement";
        bool finished=suite=="drift"||scenario.StartsWith("lane",StringComparison.Ordinal)||roadEnded;
        bool audits=auditSamples>0&&auditMissing==0&&budgetViolations==0&&offStageViolations==0&&fractionViolations==0&&identityViolations==0&&differentialViolations==0;
        Debug.Log("DRIVETRAIN R4 MATRIX OBSERVED "+Identity()+" samples="+samples+" observedUpdateHz="+F(updateSamples/Mathf.Max(.001f,updateDuration))+" maximumUpdateSimDt="+F(maximumUpdateDt)+
            " driver="+testDriver+" driftGearHeadroom="+F(DriftGearHeadroom())+" finished="+finished+" 0to100="+F(roadReached100At>=0f&&launchAt>=0f?roadReached100At-launchAt:-1f)+" brakeEntryKmh="+F(brakeEntry)+" brakePathM="+F(brakePath)+
            " peakBetaRaw="+F(maxBeta)+" peakMovingBeta="+F(maxMovingBeta)+" peakYaw="+F(maxYaw)+" peakTilt="+F(maxTilt)+" minPadContacts="+minContacts+" minForwardMps="+F(minForward)+" peakAy="+F(peakAy)+
            " brakeStopReason="+brakeStopReason+" brakeStopSeconds="+F(brakeStopAt>=0f?brakeStopAt-brakeAt:-1f)+" brakeStopLateralMps="+F(brakeStopLateralMps)+
            " longestPoweredSeconds="+F(longestPowered)+" poweredInitiatedAt="+F(poweredInitiatedAt)+" rawLongestHeldSeconds="+F(longestHeld)+" longestQualifiedHeldSeconds="+F(longestQualifiedHeld)+
            " recoverySeconds="+F(recoveryAt)+" counterKeyAt="+(counterKeyAt>=0f?F(counterKeyAt):"NA")+" counterWheelAt="+(counterWheelAt>=0f?F(counterWheelAt):"NA")+
            " counterProbeStatus="+counterProbeStatus+" counterAnchorAngle="+F(counterAnchorAngle)+" counterCommandDirection="+counterCommandDirection+
            " counterLatency="+(counterWheelAt>=counterKeyAt&&counterKeyAt>=0f?F(counterWheelAt-counterKeyAt):"NA")+
            " limiterSteps="+limiterSteps+" espSteps="+espSteps+" tcsSteps="+tcsSteps+" peakEngineDemandNm="+F(maxEngine)+" peakWheelAbsSumNm="+F(maxWheelSum)+
            " auditSamples="+auditSamples+" auditMissing="+auditMissing+" budgetViolations="+budgetViolations+" offStageViolations="+offStageViolations+" fractionViolations="+fractionViolations+
            " identityViolations="+identityViolations+" differentialViolations="+differentialViolations+" maxMomentIdentityErrorNm="+F(maxMomentIdentityError)+" maxAxleTransferErrorNm="+F(maxAxleTransferError)+
            " maxBudgetExcessNm="+F(maxBudgetExcess)+" maxFractionError="+F(maxFractionError)+" momentAuditGoal="+audits+" stableGoal="+(maxTilt<25f&&minContacts>=3&&maxMovingBeta<(suite=="road"?35f:75f))+
            " initiationObserved="+(poweredInitiatedAt>=0f)+" heldGoal="+(longestQualifiedHeld>=1f)+" recoveryGoal="+(recoveryAt>=0f)+"; scripted normal keys only; COMPLETE is not all-goals PASS");
        Check(samples>20,"missing matrix samples");csv.Flush();
    }
    private void AuditMoments(float t,float ratio,float finalDrive,float efficiency)
    {
        if(t<Lead)return;
        if(!Has(car,"FrontDriveFraction")||!Has(car,"DifferentialDissipatedPowerW")||!Has(assist,"ElectronicYawTorqueNm")||
            !Has(car.wheels[0],"MotorBeforeAssistsNm")||!Has(car.wheels[0],"DifferentialTransferNm")||!Has(car.wheels[0],"DriveFraction")||
            !Has(car.wheels[0],"TcsCutNm")||!Has(car.wheels[0],"NitroTcsCutNm")||!Has(car.wheels[0],"EspBrakeRequestedNm"))
        {auditMissing++;return;}
        auditSamples++;float frontShare=Number(car,"FrontDriveFraction",float.NaN),fractionSum=0f,beforeSum=0f,frontTransfer=0f,rearTransfer=0f;
        int front=0,rear=0;foreach(var w in car.wheels)if(w!=null&&w.collider!=null){if(w.steering)front++;else rear++;}
        bool offBad=false,fractionBad=!Finite(frontShare)||frontShare<0f||frontShare>=.5f,identityBad=false,diffBad=false;
        if(Text(car,"CurrentDrivetrain")=="Rwd"&&Mathf.Abs(frontShare)>.0001f)fractionBad=true;
        foreach(var w in car.wheels)
        {
            if(w==null||w.collider==null)continue;
            float share=Number(w,"DriveFraction",float.NaN),before=Number(w,"MotorBeforeAssistsNm",float.NaN),cut=Number(w,"TcsCutNm",float.NaN),transfer=Number(w,"DifferentialTransferNm",float.NaN);
            float expected=w.steering?frontShare/Mathf.Max(1,front):(1f-frontShare)/Mathf.Max(1,rear);
            float error=Mathf.Abs(w.collider.motorTorque-(before-cut+transfer));maxMomentIdentityError=Mathf.Max(maxMomentIdentityError,error);identityBad|=float.IsNaN(error)||error>.02f;
            float fractionError=Mathf.Abs(share-expected);maxFractionError=Mathf.Max(maxFractionError,fractionError);
            fractionBad|=float.IsNaN(share)||fractionError>.0001f||w.driven!=(expected>.0001f);
            if(w.steering&&frontShare==0f)fractionBad|=Mathf.Abs(w.collider.motorTorque)>.01f;
            fractionSum+=share;beforeSum+=before;if(w.steering)frontTransfer+=transfer;else rearTransfer+=transfer;
            offBad|=assists=="Off"&&(Mathf.Abs(cut)>.01f||Mathf.Abs(Number(w,"NitroTcsCutNm",float.NaN))>.01f||Mathf.Abs(Number(w,"EspBrakeRequestedNm",float.NaN))>.01f);
        }
        fractionBad|=Mathf.Abs(fractionSum-1f)>.0001f;
        // Applied pre-assist axle distribution must agree with the declared
        // shares too. Merely labelling four equally driven wheels is not AWD30:70.
        if(beforeSum>1f&&car.ThrottleInput>.01f)
            foreach(var w in car.wheels)if(w!=null&&w.collider!=null)
                fractionBad|=Mathf.Abs(Number(w,"MotorBeforeAssistsNm",float.NaN)-beforeSum*Number(w,"DriveFraction",float.NaN))>Mathf.Max(.05f,beforeSum*.001f);
        float transferError=Mathf.Max(Mathf.Abs(frontTransfer),Mathf.Abs(rearTransfer));maxAxleTransferError=Mathf.Max(maxAxleTransferError,transferError);
        float dissipated=Number(car,"DifferentialDissipatedPowerW",float.NaN);
        diffBad=!Finite(transferError)||transferError>.02f||!Finite(dissipated)||dissipated<-.01f;
        offBad|=assists=="Off"&&(assist.EspIntervention>.00001f||assist.TcsIntervention>.00001f||Mathf.Abs(Number(assist,"ElectronicYawTorqueNm",float.NaN))>.01f);
        bool budgetBad=!Finite(car.CurrentEngineTorqueNm)||!Finite(car.RegularPeakTorqueNm)||!Finite(ratio)||!Finite(finalDrive)||!Finite(efficiency)||car.CurrentEngineTorqueNm>car.RegularPeakTorqueNm+.5f||(vehicle=="bmw_m4_f82"&&car.RegularPeakTorqueNm>1000.01f);
        if(Number(car,"ShiftTimeRemaining",1f)<=.0001f&&t-lastGearChangeAt>.25f&&car.CurrentEngineTorqueNm>1f)
        {
            float excess=beforeSum-car.RegularPeakTorqueNm*ratio*finalDrive*efficiency;maxBudgetExcess=Mathf.Max(maxBudgetExcess,excess);budgetBad|=excess>1f;
        }
        if(budgetBad)budgetViolations++;if(offBad)offStageViolations++;if(fractionBad)fractionViolations++;if(identityBad)identityViolations++;if(diffBad)differentialViolations++;
    }
    private float Beta(){Vector3 v=car.transform.InverseTransformDirection(body.linearVelocity);return Mathf.Atan2(v.x,v.z)*Mathf.Rad2Deg;}
    private float ActiveRatio()
    {
        if(Has(car,"ActiveGearRatio"))return Number(car,"ActiveGearRatio",float.NaN);
        return gearRatioMethod==null?float.NaN:Convert.ToSingle(gearRatioMethod.Invoke(car,new object[]{int.TryParse(car.GearLabel,out int gear)?gear:fixedGear}),C);
    }
    private float ActiveFinalDrive()
    {
        if(Has(car,"ActiveFinalDriveRatio"))return Number(car,"ActiveFinalDriveRatio",float.NaN);
        float r=0f;int n=0;foreach(var w in car.wheels)if(w!=null&&w.collider!=null&&w.driven){r+=w.collider.radius;n++;}
        return finalDriveMethod==null||n==0?float.NaN:Convert.ToSingle(finalDriveMethod.Invoke(car,new object[]{r/n}),C);
    }
    private MemberInfo Member(object obj,string name)
    {
        if(obj==null)return null;Type t=obj.GetType();
        if(!optional.TryGetValue(t,out var map)){map=new Dictionary<string,MemberInfo>();optional.Add(t,map);}
        if(!map.TryGetValue(name,out var m)){m=(MemberInfo)t.GetProperty(name,Members)??t.GetField(name,Members);map.Add(name,m);}return m;
    }
    private bool Has(object obj,string name)=>Member(obj,name)!=null;
    private object Value(object obj,string name){MemberInfo m=Member(obj,name);return m is PropertyInfo p?p.GetValue(obj):m is FieldInfo f?f.GetValue(obj):null;}
    private string Text(object obj,string name)
    {
        object v=Value(obj,name);if(v==null)return "NA";if(v is float f)return F(f);if(v is double d)return d.ToString("F6",C);return Convert.ToString(v,C);
    }
    private float Number(object obj,string name,float fallback){object v=Value(obj,name);return v==null?fallback:Convert.ToSingle(v,C);}
    private static bool IsTrue(object v)=>v is bool b&&b;
    private static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
    private int PadContacts(){int n=0;foreach(var w in car.wheels)if(w!=null&&w.collider!=null&&w.collider.GetGroundHit(out WheelHit h)&&h.collider==padCollider)n++;return n;}
    private bool Held()=>streamer!=null&&streamer.isActiveAndEnabled&&streamer.SafetyHeld;
    private string Identity()=>"suite="+suite+" scenario="+scenario+" vehicle="+vehicle+" level="+level+" assist="+assists+" drive="+drivetrain+" entry="+F(entryKmh)+" demand="+demand+" gear="+fixedGear;
    private void CreatePad()
    {
        Vector3 center=new Vector3(0f,PadY,500f);
        Check(Physics.OverlapBox(center,new Vector3(1005f,10f,1205f),Quaternion.identity,~0,QueryTriggerInteraction.Ignore).Length==0,"pad airspace occupied");
        pad=new GameObject("R4 TEMP ROAD DRIVETRAIN PAD");pad.hideFlags=HideFlags.DontSave;pad.transform.position=center+Vector3.down*.5f;
        var box=pad.AddComponent<BoxCollider>();box.size=new Vector3(2000f,1f,2400f);padCollider=box;Physics.SyncTransforms();
    }
    private static readonly string[] Columns=("label,vehicle,tuning_level,drive_request,current_drive,requested_drive,drive_pending,assists,entry_kmh,setup_gear,demand,phase,fixed_elapsed_s,update_elapsed_s,command_number,key_requested_at_s,requested_keys,"+
        "gas_key,gas_duty,steer_key,target_angle_deg,processed_throttle,driver_brake,handbrake,requested_angle_deg,actual_center_angle_deg,speed_kmh,forward_mps,side_mps,beta_deg,yaw_rad_s,lateral_accel_mps2,tilt_deg,pad_contacts,offset_x_m,height_over_pad_m,travel_z_m,gear,rpm,limiter,"+
        "engine_demand_nm,regular_peak_nm,regular_peak_kw,regular_tyre_grip,gear_ratio,final_drive,efficiency,ratio_source,efficiency_source,front_drive_fraction,esp,tcs,esp_enabled,tcs_enabled,abs_enabled,wheel,wheel_name,front,driven,drive_fraction,actual_wheel_angle_deg,grounded,pad_contact,"+
        "load_n,native_forward_slip,native_side_slip,contact_alpha_deg,wheel_rpm,radius_m,motor_nm,brake_nm,motor_before_assists_nm,tcs_cut_nm,differential_transfer_nm,esp_brake_requested_nm,brake_before_abs_nm,abs_pressure,"+
        "forward_peak_slip,forward_slide_slip,forward_peak_value,forward_stiffness,side_peak_slip,side_slide_slip,side_peak_value,side_stiffness,mass_kg,yaw_inertia_kgm2,com_y_m,stream_hold,shift_remaining_s,physics_step_index,differential_dissipated_power_w,nitro_tcs_target_cut_nm,harness_suite,scenario,electronic_yaw_nm,fixed_dt_s,observed_frame_sim_dt_s,observed_frame_wall_dt_s,timescale,driver_target_beta_deg,driver_yaw_reference_rad_s,brake_key,counter_probe_status,counter_anchor_angle_deg,counter_command_direction,counter_latency_s,powered_initiated_at_s,raw_hold_run_s,qualified_hold_run_s,test_driver,drift_gear_headroom,peak_moving_beta_deg,brake_stop_reason,brake_stop_elapsed_s,brake_stop_lateral_mps").Split(',');
    private void OpenCsv(string[] args)
    {
        string root=Path.GetFullPath(Path.Combine(Application.dataPath,"..","Projektmaterial"))+Path.DirectorySeparatorChar;
        string path=Path.GetFullPath(Arg(args,"-r4-out",Path.Combine(root,"R4-Drivetrain-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff",C)+".csv")));
        Check(path.StartsWith(root,StringComparison.OrdinalIgnoreCase),"CSV must stay in Projektmaterial");
        csv=new StreamWriter(new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read));csv.WriteLine(string.Join(",",Columns));Debug.Log("DRIVETRAIN R4 CSV "+path);
    }
    private static string[] Options(string[] args,string flag,string fallback,string[] allowed)
    {
        string[] list=Arg(args,flag,fallback).Split(',');
        foreach(string v in list)Check(Array.IndexOf(allowed,v)>=0&&Array.IndexOf(list,v)==Array.LastIndexOf(list,v),"invalid/duplicate "+flag+" value="+v);return list;
    }
    private static string Arg(string[] args,string flag,string fallback)
    {
        int i=Array.IndexOf(args,flag);if(i<0)return fallback;
        Check(i==Array.LastIndexOf(args,flag)&&i+1<args.Length&&!args[i+1].StartsWith("-",StringComparison.Ordinal),"invalid option "+flag);return args[i+1];
    }
    private static string F(float n)=>float.IsNaN(n)||float.IsInfinity(n)?"NA":n.ToString("F6",C);
    private static void Check(bool condition,string detail){if(!condition)throw new InvalidOperationException(detail);}
    private void Finish(bool success,string detail)
    {
        if(done)return;done=true;Cleanup();string message="DRIVETRAIN R4 "+(success?"COMPLETE ":"FAIL ")+detail+" "+Identity();
        if(success)Debug.Log(message);else Debug.LogError(message);EditorApplication.Exit(success?0:1);
    }
    private void Cleanup()
    {
        active=false;NeonInputBindings.EndValidationInput();if(csv!=null){csv.Flush();csv.Dispose();csv=null;}
        if(settingsCaptured){Time.fixedDeltaTime=oldStep;Time.timeScale=oldScale;Application.targetFrameRate=oldTarget;QualitySettings.vSyncCount=oldVsync;settingsCaptured=false;}
        if(pad!=null){Destroy(pad);pad=null;}
    }
    private void OnDestroy(){Cleanup();}
}
#endif
