#if UNITY_EDITOR || NEON_ROAD_REVIEW_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

// The pad, car and loadout are prepared before each run. Once underway, this
// driver sends ordinary digital keys through the production binding backend.
public sealed class NeonRwdDriftReviewRunner : MonoBehaviour
{
    private const float PadY = 500f;
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private float entrySpeedKmh, speedGain, driverLock;
    private float holdSpeedKmh,minimumHoldSpeedKmh,driftRadiusM;
    private bool automaticDrift;
    private int engineStage;
    private string lastHoldGear;
    private int handlingStyle, tireSelection;
    private float inputLatency, driverSampleAt;
    private bool analogInput, visual, reactionOnly;
    private bool servoDriver;
    private readonly Queue<DriverCommand> driverCommands = new Queue<DriverCommand>();
    private struct DriverCommand { internal float at, gas, angle; }

    [Serializable] private sealed class Result
    {
        public string vehicle, mode, issue;
        public int direction, gear, minContacts = 4, assistFrames;
        public float entryKmh, longestHoldS, poweredHoldS, rearSlipHoldS, holdArcDeg, recoveryS = -1f;
        public float peakBetaDeg, peakTiltDeg, minHeldSpeedKmh = 999f, peakRearSlip;
        public bool initiated, caught, passed, continued;
        public int handlingStyle, tireSelection;
        public string input;
        public string delayKind;
        public float inputLatencyS, holdGoalS, maxYawDegS;
        public bool spun;
        public string transmission,entryGear,exitGear;
        public string driver;
        public int engineStage,holdGearChanges;
        public float requestedHoldSpeedKmh,minimumHoldSpeedKmh,requestedRadiusM,meanHeldSpeedKmh,ps,mass;
        public bool maintained,nitroDisabled;
    }

    [Serializable] private sealed class Report
    {
        public string method = "Stationary start on dry elevated asphalt, production input backend, RWD, ESP/TCS OFF; loadout, transmission and delayed feedback per result";
        public bool finished, baseline;
        public List<Result> results = new List<Result>();
    }

    private readonly Report report = new Report();
    private PrototypeCarController car;
    private Rigidbody body;
    private VehicleAssistSystem assists;
    private Collider pad;
    private StreamWriter trace;
    private string output;
    private float holdGoal, targetBeta, logAt;
    private double deadline;
    private bool done;
    private Result current;
    private Camera captureCamera;
    private RenderTexture captureTarget;
    private Texture2D capturePixels;
    private int captureIndex;
    private float nextCaptureAt;
    private string captureFolder;

    private static string Arg(string key, string fallback)
    {
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, key);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
    }

    private IEnumerator Start()
    {
        output = Path.Combine(Arg("-neon-drift-output", "Projektmaterial/RWD-Drift-20261105"), Arg("-neon-drift-tag", "baseline"));
        Directory.CreateDirectory(output);
        deadline = Time.realtimeSinceStartupAsDouble + 900f;
        var stack = new Stack<IEnumerator>();
        stack.Push(Suite());
        while (stack.Count > 0 && !done)
        {
            bool moved = false;
            object item = null;
            Exception failure = null;
            try
            {
                moved = stack.Peek().MoveNext();
                if (moved) item = stack.Peek().Current;
                else stack.Pop();
            }
            catch (Exception error) { failure = error; }
            if (failure != null) { Finish(false, failure.ToString()); yield break; }
            if (!moved) continue;
            if (item is IEnumerator nested) stack.Push(nested);
            else yield return item;
        }
        if (!done)
        {
            report.finished = true;
            Finish(true, "Review completed; inspect each drift result");
        }
    }

    private IEnumerator Suite()
    {
#if UNITY_EDITOR
        Require(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "PlayerPrefs isolation missing");
#else
        Require(NeonSaveSystem.IsDiagnosticRun && Application.productName == NeonHandlingRoadReviewRunner.WindowsProduct &&
            Application.companyName == "NeonPhysicsQA1", "Windows drift preferences are not isolated");
        report.method = "Windows main player, " + report.method;
        Application.runInBackground = true;
        Debug.Log("WINDOWS DRIFT REVIEW READY");
#endif
        yield return new WaitForSeconds(3f);
        car = FindAnyObjectByType<PrototypeCarController>();
        Require(car != null, "Player vehicle missing");
        body = car.GetComponent<Rigidbody>();
        assists = car.GetComponent<VehicleAssistSystem>();
        var weather=NeonWeatherSystem.Instance;
        if(weather!=null){weather.enabled=false;typeof(NeonWeatherSystem).GetField("<SurfaceWetness>k__BackingField",Hidden)?.SetValue(weather,0f);}
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) villa.LeaveVilla();
        var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
        platform.name = "Temporary drift asphalt";
        platform.hideFlags = HideFlags.DontSave;
        platform.transform.position = new Vector3(0f, PadY - .5f, 0f);
        platform.transform.localScale = new Vector3(1000f, 1f, 1000f);
        pad = platform.GetComponent<BoxCollider>();
        platform.GetComponent<MeshRenderer>().sharedMaterial = NeonRoadSurface.Shared;
        var baked = FindAnyObjectByType<NeonBakedWorldStreamer>();
        if (baked != null) baked.enabled = false;
        Physics.SyncTransforms();
        Time.fixedDeltaTime = .01f;
        Time.captureDeltaTime = .01f;
        Time.timeScale = 1f;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        holdGoal = float.Parse(Arg("-neon-drift-hold", "3.5"), CultureInfo.InvariantCulture);
        Require(holdGoal >= 3f && holdGoal <= 20f, "Hold goal out of range");
        entrySpeedKmh = float.Parse(Arg("-neon-drift-entry", "54"), CultureInfo.InvariantCulture);
        Require(entrySpeedKmh >= 28f && entrySpeedKmh <= 110f, "Entry speed out of range");
        speedGain = float.Parse(Arg("-neon-drift-speed-gain", ".027"), CultureInfo.InvariantCulture);
        holdSpeedKmh=float.Parse(Arg("-neon-drift-hold-speed","49"),CultureInfo.InvariantCulture);
        minimumHoldSpeedKmh=float.Parse(Arg("-neon-drift-min-hold-speed","30"),CultureInfo.InvariantCulture);
        driftRadiusM=float.Parse(Arg("-neon-drift-radius","32"),CultureInfo.InvariantCulture);
        automaticDrift=Arg("-neon-drift-transmission","manual")=="automatic";
        engineStage=int.Parse(Arg("-neon-drift-stage","0"));
        Require(holdSpeedKmh>=28 && holdSpeedKmh<=110 && minimumHoldSpeedKmh>=25 && minimumHoldSpeedKmh<=entrySpeedKmh && driftRadiusM>=20 && driftRadiusM<=180 && (engineStage==0 || engineStage==4),"Invalid drift comparison setup");
        driverLock = float.Parse(Arg("-neon-drift-driver-lock", "30"), CultureInfo.InvariantCulture);
        Require(driverLock >= 30f && driverLock <= 45f, "Invalid driver steering range");
        Require(speedGain >= .02f && speedGain <= .08f, "Drift speed gain out of range");
        targetBeta = float.Parse(Arg("-neon-drift-angle", "17"), CultureInfo.InvariantCulture);
        Require(targetBeta >= 12f && targetBeta <= 24f, "Slip target out of range");
        handlingStyle = int.Parse(Arg("-neon-drift-style", "2"), CultureInfo.InvariantCulture);
        tireSelection = int.Parse(Arg("-neon-drift-tires", "0"), CultureInfo.InvariantCulture);
        inputLatency = float.Parse(Arg("-neon-drift-input-lag", "0"), CultureInfo.InvariantCulture);
        analogInput = Arg("-neon-drift-input", "keyboard") == "gamepad";
        servoDriver=Arg("-neon-drift-driver","legacy")=="servo";
        visual = Arg("-neon-drift-visual", "false") == "true";
        reactionOnly = Arg("-neon-drift-delay-kind", "continuous") == "reaction";
        Require(handlingStyle >= 0 && handlingStyle <= 4 && inputLatency >= 0f && inputLatency <= .25f, "Invalid style or input delay");
        Require(tireSelection >= 0 && tireSelection <= NeonTuningProfile.MaximumLevel(NeonWorkshopCatalog.Tires), "Invalid tyre selection");
        report.method += "; installed handling style and tyre selection per result; driver corrections delayed per result";
#if UNITY_EDITOR
        report.baseline = Arg("-neon-drift-baseline", "false") == "true";
        NeonRwdSlipCalibration.ValidationBaseline = report.baseline;
        NeonInputBindings.BeginValidationInput();
#else
        NeonHandlingRoadReviewRunner.BeginWindowsInput();
#endif

        bool chain = Arg("-neon-drift-chain", "false") == "true";
        foreach (string vehicle in Arg("-neon-drift-vehicles", "bmw_m4_f82,bmw,bmw_m4_g82,c63_coupe").Split(','))
        foreach (string mode in Arg("-neon-drift-modes", "Arcade,Simulation").Split(','))
        {
            bool continueDriving = false;
            foreach (string turn in Arg("-neon-drift-directions", "1,-1").Split(','))
            {
                // Give the shorter G82/C63 transmissions headroom for rear wheelspin.
                string defaultGear = vehicle == "bmw_m4_g82" || vehicle == "c63_coupe" ? "3" : "2";
                current = new Result { vehicle = vehicle, mode = mode, continued = continueDriving,
                    direction = int.Parse(turn, CultureInfo.InvariantCulture),
                    gear = int.Parse(Arg("-neon-drift-gear", defaultGear), CultureInfo.InvariantCulture),
                    handlingStyle = handlingStyle, tireSelection = tireSelection, input = analogInput ? "gamepad" : "keyboard",
                    delayKind = reactionOnly ? "initial reaction" : "continuous feedback",
                    inputLatencyS = inputLatency, holdGoalS = holdGoal,transmission=automaticDrift?"automatic":"manual",
                    engineStage=engineStage,requestedHoldSpeedKmh=holdSpeedKmh,minimumHoldSpeedKmh=minimumHoldSpeedKmh,requestedRadiusM=driftRadiusM,driver=servoDriver?"servo":"legacy" };
                Require(current.gear == 2 || current.gear == 3, "Drift gear must be 2 or 3");
                report.results.Add(current);
                if (!continueDriving) yield return Prepare(vehicle, Enum.Parse<PrototypeCarController.HandlingMode>(mode));
                current.ps=car.RegularPeakPowerKw/.73549875f;current.mass=body.mass;
                current.tireSelection=car.GetComponent<NeonTuningProfile>().GetSavedLevel(NeonWorkshopCatalog.Tires);
                var bottle=car.GetComponent<VehicleNitro>();
                current.nitroDisabled=bottle!=null && !bottle.enabled && !bottle.IsBoosting;
                Require(current.nitroDisabled,"Drift nitro isolation missing");
                trace = new StreamWriter(Path.Combine(output, $"{vehicle}-{mode}-{turn}.csv"));
                trace.WriteLine("t,phase,speed,beta,yaw,steer,requested,throttle,rearSlip,rearMotor,gear,rpm,contacts,x,z");
                logAt = 0f;
                driverCommands.Clear(); driverSampleAt = 0f;
                captureIndex = 0; nextCaptureAt = 0f;
                captureFolder = Path.Combine(output, vehicle + "-" + mode + "-" + turn + "-frames");
                yield return Drive(current.direction);
                trace.Dispose(); trace = null;
                // Credit a continuous drift with alternating power and lift.
                // Also require measured driving torque and powered rear slip.
                current.passed = current.initiated && current.longestHoldS >= holdGoal && current.caught &&
                    current.poweredHoldS >= .35f * holdGoal && current.rearSlipHoldS >= .25f * holdGoal &&
                    current.minContacts >= 3 && current.assistFrames == 0 && current.peakTiltDeg < 15f && !current.spun;
                current.maintained=current.initiated && current.longestHoldS>=holdGoal && current.caught &&
                    current.minHeldSpeedKmh>=minimumHoldSpeedKmh && current.minContacts>=3 && current.assistFrames==0 && !current.spun;
                if (!current.passed && string.IsNullOrEmpty(current.issue)) current.issue = "Power or stability evidence insufficient";
                continueDriving = chain && current.passed;
                Debug.Log("RWD DRIFT RESULT " + JsonUtility.ToJson(current));
                Save();
            }
        }
    }

    private static int DriftVariant(int item,int tier)
    {
        var variants=NeonWorkshopCatalog.Get(item).Variants;
        int chosen=0,bestStage=-1;float calibration=float.NegativeInfinity;
        for(int i=0;i<variants.Length;i++){
            var v=variants[i];
            if(v.Stage>tier || ((item==NeonWorkshopCatalog.Induction || item==NeonWorkshopCatalog.Tires) && v.Calibration<0f))continue;
            if(v.Stage>bestStage || (v.Stage==bestStage && v.Calibration>=calibration)){chosen=i+1;bestStage=v.Stage;calibration=v.Calibration;}
        }
        return chosen;
    }

    private IEnumerator Prepare(string vehicle, PrototypeCarController.HandlingMode mode)
    {
        Keys(false, 0, true);
        car.EngineRunning = false;
        car.ClearDriverInput();
        body.constraints = RigidbodyConstraints.FreezeAll;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, PadY + .85f, -180f);
        body.rotation = Quaternion.identity;
        car.transform.SetPositionAndRotation(body.position, body.rotation);
        Physics.SyncTransforms();
        var selection = car.GetComponent<VillaVehicleSelection>();
        if (selection.ActiveVehicleId != vehicle)
            Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Hidden).Invoke(selection, new object[] { vehicle, false }), "Model unavailable: " + vehicle);
        yield return null; yield return null;
        var tuning = car.GetComponent<VehicleTuning>();
        foreach (VehicleTuning.Upgrade upgrade in Enum.GetValues(typeof(VehicleTuning.Upgrade))) tuning.SetUpgradeLevel(upgrade, 0);
        tuning.SetGearCount(NeonVehicleCalibration.ForVehicle(vehicle).forwardRatios.Length);
        car.ResetDrivetrainForVehicleSelection();
        var profile = car.GetComponent<NeonTuningProfile>();
        profile.Cancel();
        profile.BeginPreview();
        profile.ResetEnginePreviewToStock();
        for (int part = 16; part < NeonTuningProfile.CategoryCount; part++)
            profile.SetPreviewLevel(part, NeonTuningProfile.DefaultLevel(vehicle, part));
        profile.SetPreviewLevel(NeonTuningProfile.RideHeightCategory, NeonTuningProfile.DefaultRideHeightLevel);
        profile.SetPreviewLevel(NeonTuningProfile.HandlingStyleCategory, handlingStyle);
        profile.SetPreviewLevel(NeonWorkshopCatalog.Tires, tireSelection);
        if(engineStage==4){
            for(int item=NeonWorkshopCatalog.First;item<=NeonWorkshopCatalog.Clutch;item++)profile.SetPreviewLevel(item,DriftVariant(item,item==NeonWorkshopCatalog.Clutch?5:4));
            profile.SetPreviewLevel(19,4);profile.SetPreviewLevel(23,3);
            foreach(int item in new[]{NeonWorkshopCatalog.Suspension,NeonWorkshopCatalog.Differential,NeonWorkshopCatalog.Sway})profile.SetPreviewLevel(item,DriftVariant(item,4));
            profile.SetPreviewLevel(NeonWorkshopCatalog.Brakes,DriftVariant(NeonWorkshopCatalog.Brakes,2));
            if(Arg("-neon-drift-tires","")=="")profile.SetPreviewLevel(NeonWorkshopCatalog.Tires,DriftVariant(NeonWorkshopCatalog.Tires,5));
        }
        profile.SetPreviewLevel(NeonWorkshopCatalog.Nitro,1);
        profile.Commit();
        Require(profile.GetSavedLevel(NeonTuningProfile.HandlingStyleCategory) == handlingStyle &&
            Mathf.Abs(car.WorkshopHandlingBias - (handlingStyle - 2) / 2f) < .001f, "Handling style not installed");
        if(engineStage==0)Require(car.RequestPowertrainSetup(new PowertrainSetup(vehicle, 0)), "Stock powertrain request rejected");
        Require(car.RequestDrivetrain(PrototypeCarController.DrivetrainMode.Rwd), "RWD request rejected");
        car.SetHandlingMode(mode);
        assists.SetAssists(false, false);
        assists.ResetTractionState();
        body.constraints = RigidbodyConstraints.None;
        yield return new WaitForSeconds(1.5f);
        Require(Contacts() == 4 && car.SpeedKmh < .5f && !body.isKinematic && car.FrontDriveFraction == 0f &&
            !car.PowertrainChangePending && !car.DrivetrainChangePending, "Vehicle did not settle on pad");
        // Neutralize setup state, then engage second using the real Shift binding.
        typeof(PrototypeCarController).GetField("displayGear", Hidden).SetValue(car, 1);
        typeof(PrototypeCarController).GetField("displayReverse", Hidden).SetValue(car, false);
        car.EngineRunning = true;
        if(automaticDrift){
            typeof(PrototypeCarController).GetField("manualTransmission",Hidden).SetValue(car,false);
            Keys(false,0,false);yield return new WaitForSeconds(.25f);
            Require(!car.ManualTransmission,"Automatic selection failed");yield break;
        }
        Keys(false, 0, false, true);
        yield return new WaitForSeconds(.04f);
        Keys(false, 0, false);
        yield return new WaitForSeconds(.25f);
        Require(car.ManualTransmission && car.GearLabel == "2", "Shift did not select second");
    }

    private IEnumerator Drive(int direction)
    {
        float start = Time.time;
        // Match the entry speed for the second direction through the normal brake input.
        while (current.continued && car.SpeedKmh > entrySpeedKmh + .2f && Time.time - start < 3f)
        {
            Sample(start, "reentry-brake");
            Keys(false, 0, false, brake: true);
            yield return null;
        }
        bool shifted = car.GearLabel == "3";
        while (car.SpeedKmh < entrySpeedKmh && Time.time - start < 15f)
        {
            bool shift = !automaticDrift && current.gear == 3 && !shifted && car.SpeedKmh >= 42f;
            shifted |= shift;
            Keys(true, 0, false, shift);
            yield return null;
        }
        current.entryKmh = car.SpeedKmh;
        current.entryGear=car.GearLabel;
        if (car.SpeedKmh < entrySpeedKmh) { current.issue = "Entry speed not reached"; yield break; }
        float turnAt = Time.time;
        while (Time.time - turnAt < .32f)
        {
            Sample(start, "turn");
            Keys(false, Steer(direction * 8f), false);
            yield return null;
        }
        float brakeAt = Time.time;
        while (Time.time - brakeAt < .30f && -direction * Beta() < 11f)
        {
            Sample(start, "handbrake");
            Keys(false, Steer(direction * 7f), true);
            yield return null;
        }

        float holdAt = Time.time, streak = 0f, powered = 0f, slipped = 0f, arc = 0f,speedSum=0f;int heldFrames=0;
        lastHoldGear=car.GearLabel;
        float previousBeta=Beta(),previousSpeed=car.SpeedKmh,betaRate=0f,speedRate=0f,speedIntegral=0f;
        driverCommands.Clear(); driverSampleAt = 0f;
        Keys(false, 0, false);
        while (Time.time - holdAt < holdGoal + 5f)
        {
            float beta = Beta(), speed = car.SpeedKmh, yaw = Yaw();
            float dtControl=Mathf.Max(.001f,Time.deltaTime);
            float filter=1f-Mathf.Exp(-dtControl/.06f);
            betaRate=Mathf.Lerp(betaRate,Mathf.Clamp(Mathf.DeltaAngle(previousBeta,beta)/dtControl,-150f,150f),filter);
            speedRate=Mathf.Lerp(speedRate,Mathf.Clamp((speed-previousSpeed)/dtControl,-60f,60f),filter);
            previousBeta=beta;previousSpeed=speed;
            float rearSlip = RearSlip(out float rearMotor);
            Sample(start, "hold");
            current.initiated |= -direction * beta >= 10f && speed >= 30f;
            if (-direction * beta >= 10f && -direction * beta <= 29f && speed >= minimumHoldSpeedKmh && Contacts() >= 3 && !car.HandbrakeInput)
            {
                float dt = Time.deltaTime;
                streak += dt;
                speedSum+=speed;heldFrames++;
                arc += Mathf.Max(0f, direction * yaw) * Mathf.Rad2Deg * dt;
                if (rearMotor > 10f && !car.BrakeInput) powered += dt;
                if (rearMotor > 10f && rearSlip >= 1f) slipped += dt;
                current.minHeldSpeedKmh = Mathf.Min(current.minHeldSpeedKmh, speed);
                if (streak > current.longestHoldS)
                { current.longestHoldS = streak; current.poweredHoldS = powered; current.rearSlipHoldS = slipped; current.holdArcDeg = arc;current.meanHeldSpeedKmh=speedSum/heldFrames; }
                if (streak >= holdGoal) break;
            }
            else {streak = powered = slipped = arc = speedSum = 0f;heldFrames=0;}
            if (Mathf.Abs(beta) > 65f || speed < 25f) break;
            float desiredYaw = direction * (speed / 3.6f) / driftRadiusM;
            float angle = FrontTravelAngle() + direction * 2.5f + .38f * (beta + direction * targetBeta) + 8f * (desiredYaw - yaw);
            float gas = Mathf.Clamp01(.80f + speedGain * (holdSpeedKmh - speed) + .040f * (targetBeta + direction * beta));
            if(servoDriver){
                // A driver anticipates the rate of a slide rather than chasing
                // its angle after every overshoot. The same delayed commands
                // and unchanged pass criteria apply to before/after builds.
                angle+=.16f*betaRate;
                float speedError=holdSpeedKmh-speed;
                float raw=.55f+.07f*speedError+speedIntegral-.015f*speedRate+.02f*(targetBeta+direction*beta);
                if((raw>0f && raw<1f) || (raw>=1f && speedError<0f) || (raw<=0f && speedError>0f))
                    speedIntegral=Mathf.Clamp(speedIntegral+.025f*speedError*dtControl,-.5f,.5f);
                gas=Mathf.Clamp01(raw);
            }
            DriveInput(gas, Mathf.Clamp(angle, -driverLock, driverLock), Time.time - holdAt);
            yield return null;
        }

        float catchAt = Time.time, settled = 0f;
        driverCommands.Clear(); driverSampleAt = 0f;
        while (Time.time - catchAt < 5f)
        {
            Sample(start, "catch");
            float beta = Beta(), yaw = Yaw();
            float elapsed = Time.time - catchAt;
            float angle = FrontTravelAngle() + Mathf.Clamp(6f * (beta * Mathf.Deg2Rad * 1.6f - yaw), -5f, 5f);
            DriveInput(.45f * (1f - Mathf.InverseLerp(0f, .5f, elapsed)), Mathf.Clamp(angle, -driverLock, driverLock), elapsed);
            settled = Mathf.Abs(beta) < 5f && Mathf.Abs(yaw) < .15f && car.SpeedKmh > 25f && Contacts() >= 3
                ? settled + Time.deltaTime : 0f;
            if (settled >= .5f) { current.caught = true; current.recoveryS = elapsed; break; }
            yield return null;
        }
        Keys(false, 0, false);
        ResetAnalogInput();
        current.exitGear=car.GearLabel;
        if (current.longestHoldS < holdGoal) current.issue = "Drift hold shorter than target";
        else if (!current.caught) current.issue = "Drift exit did not settle";
    }

    private static bool Pulse(float duty, float time) => duty > 0f && Mathf.Repeat(time, .18f) < .18f * duty;

    private void DriveInput(float gas, float angle, float phaseTime)
    {
        if (reactionOnly)
        {
            if (phaseTime >= inputLatency) ApplyDriver(gas, angle, phaseTime);
            return;
        }
        if (inputLatency <= .0001f)
        {
            ApplyDriver(gas, angle, phaseTime);
            return;
        }
        if (Time.time >= driverSampleAt)
        {
            driverSampleAt = Time.time + .02f;
            driverCommands.Enqueue(new DriverCommand { at = Time.time + inputLatency, gas = gas, angle = angle });
        }
        while (driverCommands.Count > 0 && driverCommands.Peek().at <= Time.time)
        {
            DriverCommand command = driverCommands.Dequeue();
            ApplyDriver(command.gas, command.angle, phaseTime);
        }
    }

    private void ApplyDriver(float gas, float angle, float phaseTime)
    {
#if !UNITY_EDITOR
        if (analogInput)
        {
            Keys(false, 0, false);
            NeonHandlingRoadReviewRunner.SetReviewGamepad(car.SteeringInputForAngle(angle), gas, false);
            return;
        }
#endif
        Keys(Pulse(gas, phaseTime), Steer(angle), false);
    }

    private static void ResetAnalogInput()
    {
#if !UNITY_EDITOR
        NeonHandlingRoadReviewRunner.SetReviewGamepad(0f, 0f, false);
#endif
    }
    private int Steer(float angle)
    {
        if (Mathf.Abs(angle) <= .1f) return 0;
        int sign = angle > 0f ? 1 : -1;
        return sign * car.SteeringAngle < Mathf.Abs(angle) - .10f ? sign : 0;
    }

    private static void Keys(bool gas, int steer, bool handbrake, bool shift = false, bool brake = false)
    {
        var keys = new List<KeyCode>(4);
        if (gas) keys.Add(NeonInputBindings.Key(NeonInputBindings.Action.DriveForward));
        if (brake) keys.Add(NeonInputBindings.Key(NeonInputBindings.Action.DriveReverse));
        if (steer != 0) keys.Add(NeonInputBindings.Key(steer > 0 ? NeonInputBindings.Action.SteerRight : NeonInputBindings.Action.SteerLeft));
        if (handbrake) keys.Add(NeonInputBindings.Key(NeonInputBindings.Action.Handbrake));
        if (shift) keys.Add(NeonInputBindings.Key(NeonInputBindings.Action.ShiftUp));
        NeonHandlingRoadReviewRunner.SetKeys(keys.ToArray());
    }

    private float Yaw() => Vector3.Dot(body.angularVelocity, car.transform.up);
    private float Beta()
    {
        Vector3 local = car.transform.InverseTransformDirection(body.linearVelocity);
        return Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
    }
    private float FrontTravelAngle()
    {
        Vector3 local = car.transform.InverseTransformDirection(body.linearVelocity);
        return Mathf.Atan2(local.x + Yaw() * car.Wheelbase * .5f, Mathf.Max(1f, local.z)) * Mathf.Rad2Deg;
    }
    private int Contacts()
    {
        int contacts = 0;
        foreach (var wheel in car.wheels)
            if (wheel.collider.GetGroundHit(out WheelHit hit) && hit.collider == pad) contacts++;
        return contacts;
    }
    private float RearSlip(out float motor)
    {
        motor = 0f;
        float slip = 0f;
        foreach (var wheel in car.wheels)
        {
            if (wheel.steering || !wheel.driven) continue;
            motor += wheel.collider.motorTorque;
            if (wheel.collider.GetGroundHit(out WheelHit hit))
                slip = Mathf.Max(slip, Mathf.Abs(hit.forwardSlip) / Mathf.Max(.05f, wheel.collider.forwardFriction.extremumSlip));
        }
        return slip;
    }
    private void Sample(float start, string phase)
    {
        Require(!body.isKinematic && (automaticDrift?!car.ManualTransmission:car.GearLabel == current.gear.ToString(CultureInfo.InvariantCulture)) && car.CurrentDrivetrain == PrototypeCarController.DrivetrainMode.Rwd,
            "Driving configuration changed during drift");
        var bottle=car.GetComponent<VehicleNitro>();Require(bottle!=null && !bottle.IsBoosting && bottle.TorqueMultiplier==1f && bottle.AccelerationBonus==0f,"Nitro contaminated drift");
        if(phase=="hold" && car.GearLabel!=lastHoldGear){current.holdGearChanges++;lastHoldGear=car.GearLabel;}
        int contacts = Contacts();
        float slip = RearSlip(out float motor);
        current.minContacts = Mathf.Min(current.minContacts, contacts);
        current.peakTiltDeg = Mathf.Max(current.peakTiltDeg, Vector3.Angle(Vector3.up, car.transform.up));
        current.peakBetaDeg = Mathf.Max(current.peakBetaDeg, Mathf.Abs(Beta()));
        current.maxYawDegS = Mathf.Max(current.maxYawDegS, Mathf.Abs(Yaw()) * Mathf.Rad2Deg);
        current.spun |= Mathf.Abs(Beta()) > 65f && car.SpeedKmh > 25f;
        current.peakRearSlip = Mathf.Max(current.peakRearSlip, slip);
        if (assists.EspEnabled || assists.TcsEnabled || assists.EspActive || assists.TcsActive) current.assistFrames++;
        if (Time.time < logAt) return;
        logAt = Time.time + .05f;
        trace.WriteLine(FormattableString.Invariant($"{Time.time-start:F3},{phase},{car.SpeedKmh:F3},{Beta():F3},{Yaw():F4},{car.SteeringAngle:F3},{car.RequestedSteeringAngle:F3},{car.ThrottleInput:F2},{slip:F3},{motor:F1},{car.GearLabel},{car.EngineRpm:F1},{contacts},{body.position.x:F2},{body.position.z:F2}"));
        if (visual && Time.time >= nextCaptureAt) CaptureDrive();
    }

    private void CaptureDrive()
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        nextCaptureAt = Time.time + .1f;
        if (captureCamera == null)
        {
            captureCamera = new GameObject("Drift review camera").AddComponent<Camera>();
            captureCamera.enabled = false; captureCamera.fieldOfView = 55f;
            captureTarget = new RenderTexture(960, 540, 24);
            capturePixels = new Texture2D(960, 540, TextureFormat.RGB24, false);
        }
        Vector3 travel = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).normalized;
        if (travel.sqrMagnitude < .5f) travel = car.transform.forward;
        captureCamera.transform.position = body.position - travel * 8f + Vector3.up * 3f;
        captureCamera.transform.LookAt(body.position + Vector3.up * .35f);
        var previous = RenderTexture.active;
        try
        {
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(captureCamera,
                new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = captureTarget });
            RenderTexture.active = captureTarget;
            capturePixels.ReadPixels(new Rect(0f, 0f, 960f, 540f), 0, 0); capturePixels.Apply();
            Directory.CreateDirectory(captureFolder);
            File.WriteAllBytes(Path.Combine(captureFolder, $"{captureIndex++:D4}.png"), capturePixels.EncodeToPNG());
        }
        finally { RenderTexture.active = previous; }
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    private void Update()
    {
        if (!done && deadline > 0 && Time.realtimeSinceStartupAsDouble > deadline) Finish(false, "Review watchdog");
    }
    private void Save() => File.WriteAllText(Path.Combine(output, "review.json"), JsonUtility.ToJson(report, true));
    private void Finish(bool success, string message)
    {
        if (done) return;
        done = true;
        ResetAnalogInput();
        trace?.Dispose();
#if UNITY_EDITOR
        NeonRwdSlipCalibration.ValidationBaseline = false;
        NeonInputBindings.EndValidationInput();
#endif
        Time.captureDeltaTime = 0f;
        Save();
        Debug.Log("RWD DRIFT REVIEW " + message);
#if UNITY_EDITOR
        EditorApplication.Exit(success ? 0 : 1);
#else
        Application.Quit(success ? 0 : 1);
#endif
    }
}
#endif
