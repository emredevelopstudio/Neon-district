#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Identical key-path fixture for R2/R3 comparisons. Initial placement/velocity
// are seeded once per case; subsequent movement is solely Rigidbody/WheelCollider.
[InitializeOnLoad]
public static class NeonSteeringR3Validation
{
    private const string Pending = "NeonSteeringR3Validation.Pending";
    static NeonSteeringR3Validation() { EditorApplication.playModeStateChanged += OnPlayMode; }
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("STEERING R3 FAIL: edit mode required"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, false);
        NeonNitroAccelerationValidation.RunInteractive();
        if (!EditorApplication.isPlayingOrWillChangePlaymode)
        { Debug.LogError("STEERING R3 FAIL: isolated bootstrap refused"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(Pending, true);
    }
    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        { SessionState.SetBool(Pending, false); NeonInputBindings.EndValidationInput(); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
        SessionState.SetBool(Pending, false);
        new GameObject("TEMP R3 keyboard steering measurement").AddComponent<NeonSteeringR3Runner>();
    }
}

[DefaultExecutionOrder(20000)]
public sealed class NeonSteeringR3Runner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    private static readonly string[] Vehicles = { "bmw_m4_f82", "bmw", "c63_coupe", "bmw_m4_g82" };
    private static readonly string[] Scenarios = { "short", "hold", "left_right", "lane", "curve", "straight", "counter" };
    private const float PadY = 500f, PreRoll = .4f;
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
    private MethodInfo selectModel, steeringLimits;
    private FieldInfo rawSteering;
    private PropertyInfo requestedAngle;
    private string vehicle, scenario, requestedKeys = "none";
    private float entryKmh, frontGrip = 1f, rearSlipScale = 1f, oldStep, oldScale;
    private int oldTarget, oldVsync;
    private bool settingsCaptured, active, done;
    private double wallStart, caseStart, issueAt = double.NaN;
    private float observedInputAt = -1f, angleAt = -1f, yawAt = -1f;
    private int completed, samples, minContacts, espSteps, signChanges;
    private float maxYaw, maxAy, maxBeta, maxTilt, maxAngle, maxDesired, maxOffset, minSpeed, maxSpeed, lastInput;
    private Vector3 lastVelocity, initialPosition;
    private VehicleAssistSystem.DriveMode mode;

    private IEnumerator Start()
    {
        var stack = new Stack<IEnumerator>(); stack.Push(Suite());
        while (stack.Count > 0 && !done)
        {
            object wait = null; bool advanced = false; Exception failure = null;
            try
            {
                IEnumerator current = stack.Peek(); advanced = current.MoveNext();
                if (advanced) wait = current.Current; else { (current as IDisposable)?.Dispose(); stack.Pop(); }
            }
            catch (Exception ex) { failure = ex; }
            if (failure != null) { Finish(false, failure.ToString()); yield break; }
            if (!advanced) continue;
            if (wait is IEnumerator nested) { stack.Push(nested); continue; }
            yield return wait;
        }
        if (!done) Finish(true, completed + " measurements completed; inspect responsiveness/stability flags; not a subjective handling acceptance");
    }
    private IEnumerator Suite()
    {
        yield return null; yield return null;
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false), "preferences not isolated");
        car = FindFirstObjectByType<PrototypeCarController>(); Check(car != null, "controller missing");
        body = car.GetComponent<Rigidbody>(); tuning = car.GetComponent<VehicleTuning>();
        workshop = car.GetComponent<NeonTuningProfile>(); selection = car.GetComponent<VillaVehicleSelection>();
        assist = car.GetComponent<VehicleAssistSystem>(); streamer = FindFirstObjectByType<NeonBakedWorldStreamer>();
        Check(body != null && tuning != null && workshop != null && selection != null && assist != null, "vehicle component missing");
        Check(car.enabled && !body.isKinematic && !NeonPauseMenu.IsPaused, "vehicle unavailable");
        var villa=car.GetComponent<VillaGarageTransition>(); var walker=car.GetComponent<GarageFirstPerson>(); var lift=car.GetComponent<GarageWorkshopInteractions>();
        Check((villa==null || !villa.InVilla) && (walker==null || !walker.IsOnFoot) && (lift==null || !lift.LiftRaised) && !tuning.ShopOpen,"protected garage interaction active");
        selectModel = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal", Private, null, new[] { typeof(string), typeof(bool) }, null);
        rawSteering = typeof(PrototypeCarController).GetField("steering", Private);
        steeringLimits = typeof(PrototypeCarController).GetMethod("SteeringLimits", Private);
        requestedAngle = typeof(PrototypeCarController).GetProperty("RequestedSteeringAngle", BindingFlags.Instance | BindingFlags.Public);
        Check(selectModel != null && rawSteering != null, "selection/telemetry API missing");
        Check(requestedAngle != null || steeringLimits != null, "desired-angle telemetry unavailable");
        string[] args = Environment.GetCommandLineArgs();
        string selected = Arg(args, "-r3-vehicle", "bmw_m4_f82");
        Check(selected == "all" || Array.IndexOf(Vehicles, selected) >= 0, "invalid vehicle");
        string selectedScenario = Arg(args, "-r3-scenario", "all");
        string[] selectedScenarios = selectedScenario == "all" ? Scenarios : selectedScenario.Split(',');
        foreach (string test in selectedScenarios)
        {
            Check(Array.IndexOf(Scenarios, test) >= 0, "invalid scenario: " + test);
            Check(Array.IndexOf(selectedScenarios, test) == Array.LastIndexOf(selectedScenarios, test), "duplicate scenario: " + test);
        }
        Check(Enum.TryParse(Arg(args, "-r3-assist", "Normal"), out mode) && Enum.IsDefined(typeof(VehicleAssistSystem.DriveMode), mode), "invalid assist mode");
        frontGrip = float.Parse(Arg(args, "-r3-front-grip", "1"), C);
        Check(frontGrip == 1f || Mathf.Abs(frontGrip-.85f)<.0001f || Mathf.Abs(frontGrip-1.15f)<.0001f, "front-grip probe must be 0.85, 1 or 1.15");
        rearSlipScale = float.Parse(Arg(args, "-r3-rear-slip-scale", "1"), C);
        Check(rearSlipScale == 1f || Mathf.Abs(rearSlipScale-.90f)<.0001f || Mathf.Abs(rearSlipScale-.85f)<.0001f, "rear-slip probe must be 0.85, 0.90 or 1");
        string[] speedText = Arg(args, "-r3-speeds", "50,100,150,200").Split(',');
        var speeds = new List<float>();
        foreach (string item in speedText)
        {
            float speed = float.Parse(item, C);
            Check(Array.IndexOf(new[] { 30f, 50f, 60f, 100f, 150f, 200f, 250f }, speed) >= 0, "unsupported speed");
            Check(!speeds.Contains(speed), "duplicate speed"); speeds.Add(speed);
        }
        oldStep = Time.fixedDeltaTime; oldScale = Time.timeScale; oldTarget = Application.targetFrameRate; oldVsync = QualitySettings.vSyncCount;
        settingsCaptured = true; Time.fixedDeltaTime = .01f; Time.timeScale = 1f; Application.targetFrameRate = 120; QualitySettings.vSyncCount = 0;
        wallStart = Time.realtimeSinceStartupAsDouble;
        OpenCsv(args); CreatePad(); NeonInputBindings.BeginValidationInput();
        Debug.Log("STEERING R3 CONFIG: same KeyCode -> binding -> Controller.Update path; fixedDt=.01; targetUpdateHz=120; timeScale=1; engine off coast isolation; no continuing velocity/yaw/steer injection; frontGripProbe="+F(frontGrip)+" rearSlipScale="+F(rearSlipScale)+" assist="+mode+" requestedAngleAPI="+(requestedAngle != null));
        Debug.Log("STEERING R3 GOALS declared before comparison: steering onset <=.05s, measurable yaw >=.01rad/s within .20s, short-pulse peak yaw >=.015rad/s, long input peak yaw >=.08rad/s at100-200; stability tilt<25deg and >=3 contacts. These are game-response targets, not factory data. COMPLETE does not imply every goal passed.");
        foreach (string id in Vehicles)
        {
            if (selected != "all" && selected != id) continue;
            vehicle = id;
            foreach (float speed in speeds) foreach (string test in Scenarios)
            {
                if (Array.IndexOf(selectedScenarios, test) < 0) continue;
                entryKmh = speed; scenario = test;
                yield return Setup();
                yield return RunCase();
                completed++;
            }
        }
        Check(completed > 0, "no measurements selected");
    }
    private IEnumerator Setup()
    {
        active = false; NeonInputBindings.SetValidationKeys(); requestedKeys = "none";
        Check((bool)selectModel.Invoke(selection, new object[] { vehicle, false }), "model selection failed");
        yield return null; yield return null;
        foreach (VehicleTuning.Upgrade upgrade in Enum.GetValues(typeof(VehicleTuning.Upgrade))) tuning.SetUpgradeLevel(upgrade, 0);
        tuning.SetGearCount(vehicle == "c63_coupe" ? 9 : vehicle == "bmw_m4_g82" ? 8 : 6);
        workshop.BeginPreview();
        for (int index=0; index<workshop.Categories.Length; index++) workshop.SetPreviewLevel(index, 0);
        workshop.Commit();
        car.SetHandlingMode(PrototypeCarController.HandlingMode.Sport);
        assist.SetMode(mode);
        Check(assist.Mode == mode && selection.ActiveVehicleId == vehicle, "profile/mode mismatch");
        car.ClearDriverInput(); car.EngineRunning = false;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        body.position = new Vector3(0f, PadY+.8f, 0f); body.rotation = Quaternion.identity; Physics.SyncTransforms();
        yield return new WaitForSeconds(1.5f);
        Check(PadContacts() == 4 && Mathf.Abs(body.linearVelocity.y)<.1f, "vehicle did not settle on pad");
        // Single initial-state seed. Countersteer begins from a known sideslip
        // and yaw, rather than claiming an unreliable handbrake stimulus drifted.
        Vector3 velocity = Vector3.forward*(entryKmh/3.6f);
        if (scenario == "counter") velocity = Quaternion.Euler(0f, -12f, 0f)*velocity;
        body.linearVelocity = velocity;
        body.angularVelocity = scenario == "counter" ? Vector3.up*.35f : Vector3.zero;
        body.WakeUp();
        caseStart = Time.timeAsDouble; issueAt = double.NaN;
        observedInputAt = angleAt = yawAt = -1f; samples=espSteps=signChanges=0; minContacts=4;
        maxYaw=maxAy=maxBeta=maxTilt=maxAngle=maxDesired=maxOffset=lastInput=0f;
        minSpeed=999f; maxSpeed=0f; lastVelocity=body.linearVelocity; initialPosition=body.position;
        active=true;
        Debug.Log("STEERING R3 CASE vehicle="+vehicle+" scenario="+scenario+" entry="+F(entryKmh)+" initialBeta="+(scenario=="counter"?"-12":"0")+" initialYaw="+(scenario=="counter"?".35":"0")+" massKg="+F(body.mass)+" inertia="+F(body.inertiaTensor.x)+"/"+F(body.inertiaTensor.y)+"/"+F(body.inertiaTensor.z)+" COM="+F(body.centerOfMass.x)+"/"+F(body.centerOfMass.y)+"/"+F(body.centerOfMass.z));
    }
    private IEnumerator RunCase()
    {
        while (Time.timeAsDouble-caseStart < LeadIn()+Duration())
        { Check(!Held() && car.enabled && !NeonPauseMenu.IsPaused, "driving held during observation"); yield return null; }
        active=false; NeonInputBindings.SetValidationKeys(); requestedKeys="none";
        bool straight=scenario=="straight", counter=scenario=="counter";
        bool stable=maxTilt<25f && minContacts>=3 && maxBeta<(counter?50f:35f);
        bool onset=straight || (angleAt>=0f && angleAt<=.05f);
        bool yawResponse=straight || counter || (yawAt>=0f && yawAt<=.20f);
        Vector3 endLocal=car.transform.InverseTransformDirection(body.linearVelocity);
        float endBeta=Mathf.Atan2(endLocal.x,endLocal.z)*Mathf.Rad2Deg;
        bool counterRecovery=!counter || (Mathf.Abs(endBeta)<5f && Mathf.Abs(Vector3.Dot(body.angularVelocity,car.transform.up))<.1f);
        bool amplitude=straight ? maxYaw<=.03f : counter ? true : scenario=="short" ? maxYaw>=.015f : entryKmh>=100f && entryKmh<=200f ? maxYaw>=.08f : true;
        Debug.Log("STEERING R3 OBSERVED vehicle="+vehicle+" scenario="+scenario+" entry="+F(entryKmh)+" assist="+mode+" frontGrip="+F(frontGrip)+" rearSlipScale="+F(rearSlipScale)+" samples="+samples+" inputLatency="+F(observedInputAt)+" angleLatency="+F(angleAt)+" yawLatency="+F(yawAt)+" maxDesiredDeg="+F(maxDesired)+" maxWheelAngleDeg="+F(maxAngle)+" maxYawRadS="+F(maxYaw)+" maxAyMps2="+F(maxAy)+" maxBetaDeg="+F(maxBeta)+" maxOffsetM="+F(maxOffset)+" endOffsetM="+F(body.position.x-initialPosition.x)+" speedMin="+F(minSpeed)+" speedMax="+F(maxSpeed)+" maxTilt="+F(maxTilt)+" minPadContacts="+minContacts+" espSteps="+espSteps+" signChanges="+signChanges+" endBeta="+F(endBeta)+" counterRecoveryGoal="+counterRecovery+" onsetGoal="+onset+" yawLatencyGoal="+yawResponse+" amplitudeGoal="+amplitude+" stableGoal="+stable+"; scripted key path, no subjective handling claim");
        Check(samples>10, "missing samples");
    }
    private float LeadIn() => scenario=="counter"?0f:PreRoll;
    private float Duration() => scenario=="curve"?5f:scenario=="straight"?4f:3f;
    private int Direction(float t)
    {
        if(t<0f) return 0;
        switch(scenario)
        {
            case "short": return t<.1f?1:0;
            case "hold": return t<.8f?1:0;
            case "left_right": return t<.4f?-1:t<.8f?1:0;
            case "lane": return t<.2f?1:t<.6f?-1:t<.8f?1:0;
            case "curve": return t<3f?1:0;
            case "counter": return t<.6f?-1:0;
            default: return 0;
        }
    }
    private void Update()
    {
        if(done || !settingsCaptured) return;
        if(Time.realtimeSinceStartupAsDouble-wallStart>2400f) { Finish(false,"wall timeout"); return; }
        if(!active) return;
        float t=(float)(Time.timeAsDouble-caseStart)-LeadIn(); int dir=Direction(t);
        string keys=dir==0?"none":dir<0?"A":"D";
        if(keys==requestedKeys) return;
        requestedKeys=keys;
        if(dir!=0 && double.IsNaN(issueAt)) issueAt=Time.timeAsDouble;
        NeonInputBindings.SetValidationKeys(dir<0?new[]{KeyCode.A}:dir>0?new[]{KeyCode.D}:Array.Empty<KeyCode>());
    }
    private void FixedUpdate()
    {
        if(done || !active || csv==null) return;
        try
        {
            float t=(float)(Time.fixedTimeAsDouble-caseStart);
            if(frontGrip!=1f) foreach(var wheel in car.wheels) if(wheel!=null && wheel.steering && wheel.collider!=null)
            { var friction=wheel.collider.sidewaysFriction; friction.stiffness*=frontGrip; wheel.collider.sidewaysFriction=friction; }
            // Test-only rear cornering-stiffness probe. BeginStep.ApplyGrip
            // restores the profile curves before this late hook on each step.
            // Shift both slip abscissae together; leave peak/value/stiffness intact.
            if(rearSlipScale!=1f) foreach(var wheel in car.wheels) if(wheel!=null && !wheel.steering && wheel.collider!=null)
            {
                var friction=wheel.collider.sidewaysFriction;
                friction.extremumSlip*=rearSlipScale; friction.asymptoteSlip*=rearSlipScale;
                wheel.collider.sidewaysFriction=friction;
            }
            float input=(float)rawSteering.GetValue(car), desired=DesiredAngle(input);
            float yaw=Vector3.Dot(body.angularVelocity,car.transform.up);
            Vector3 local=car.transform.InverseTransformDirection(body.linearVelocity);
            float beta=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg;
            float ay=Vector3.Dot((body.linearVelocity-lastVelocity)/Time.fixedDeltaTime,car.transform.right);
            lastVelocity=body.linearVelocity;
            float tilt=Vector3.Angle(car.transform.up,Vector3.up), speed=car.SpeedKmh;
            int contacts=PadContacts(); samples++; minContacts=Mathf.Min(minContacts,contacts);
            maxYaw=Mathf.Max(maxYaw,Mathf.Abs(yaw)); maxAy=Mathf.Max(maxAy,Mathf.Abs(ay)); maxBeta=Mathf.Max(maxBeta,Mathf.Abs(beta));
            maxTilt=Mathf.Max(maxTilt,tilt); maxDesired=Mathf.Max(maxDesired,Mathf.Abs(desired)); maxOffset=Mathf.Max(maxOffset,Mathf.Abs(body.position.x-initialPosition.x));
            minSpeed=Mathf.Min(minSpeed,speed); maxSpeed=Mathf.Max(maxSpeed,speed); if(assist.EspActive) espSteps++;
            if(input*lastInput<-.01f) signChanges++; if(Mathf.Abs(input)>.01f) lastInput=input;
            float since=double.IsNaN(issueAt)?-1f:(float)(Time.fixedTimeAsDouble-issueAt);
            if(since>=0f && observedInputAt<0f && Mathf.Abs(input)>.01f) observedInputAt=since;
            if(since>=0f && yawAt<0f && Mathf.Abs(yaw)>=.01f && scenario!="counter") yawAt=since;
            foreach(var wheel in car.wheels)
            {
                if(wheel==null || wheel.collider==null)continue;
                var wc=wheel.collider; bool grounded=wc.GetGroundHit(out WheelHit hit);
                if(wheel.steering) { maxAngle=Mathf.Max(maxAngle,Mathf.Abs(wc.steerAngle)); if(since>=0f && angleAt<0f && Mathf.Abs(wc.steerAngle)>.1f) angleAt=since; }
                Vector3 v=grounded?body.GetPointVelocity(hit.point):Vector3.zero;
                float alpha=grounded?Mathf.Atan2(Vector3.Dot(v,hit.sidewaysDir),Vector3.Dot(v,hit.forwardDir))*Mathf.Rad2Deg:0f;
                csv.WriteLine(string.Join(",",new[]{vehicle,scenario,F(entryKmh),mode.ToString(),F(frontGrip),F(t),F((float)(Time.timeAsDouble-caseStart)),requestedKeys,double.IsNaN(issueAt)?"":F((float)(issueAt-caseStart)),F(input),F(desired),requestedAngle!=null?"api":"r2_limits_fallback",F(car.SteeringAngle),wc.name,wheel.steering?"1":"0",F(wc.steerAngle),F(yaw),F(ay),F(beta),F(alpha),grounded?F(hit.sidewaysSlip):"",grounded?F(hit.forwardSlip):"",F(body.position.x-initialPosition.x),F(body.position.z-initialPosition.z),F(speed),F(assist.EspIntervention),F(assist.TcsIntervention),F(wc.motorTorque),F(wc.brakeTorque),grounded && hit.collider==padCollider?"1":"0",F(tilt),F(wc.sidewaysFriction.stiffness),F(body.mass),F(body.inertiaTensor.y),F(wc.sidewaysFriction.extremumSlip),F(wc.sidewaysFriction.asymptoteSlip),F(rearSlipScale)}));
            }
            Check(body.position.y>PadY-2f && Mathf.Abs(body.position.x)<950f && body.position.z>-600f && body.position.z<1600f,"vehicle left safe pad volume");
        }
        catch(Exception ex) { Finish(false,ex.ToString()); }
    }
    private float DesiredAngle(float input)
    {
        if(requestedAngle!=null)return (float)requestedAngle.GetValue(car);
        object[] values={Mathf.Sign(input),0f,0f}; steeringLimits.Invoke(car,values);
        return Mathf.Clamp(input*(float)values[1],-(float)values[2],(float)values[2]);
    }
    private int PadContacts()
    {
        int n=0; foreach(var wheel in car.wheels)if(wheel!=null && wheel.collider!=null && wheel.collider.GetGroundHit(out WheelHit hit) && hit.collider==padCollider)n++; return n;
    }
    private bool Held()=>streamer!=null && streamer.isActiveAndEnabled && streamer.SafetyHeld;
    private void CreatePad()
    {
        var center=new Vector3(0f,PadY,500f);
        Check(Physics.OverlapBox(center,new Vector3(1005f,10f,1205f),Quaternion.identity,~0,QueryTriggerInteraction.Ignore).Length==0,"pad airspace occupied");
        pad=new GameObject("R3 TEMP ROAD STEERING PAD"); pad.transform.position=center+Vector3.down*.5f;
        var box=pad.AddComponent<BoxCollider>(); box.size=new Vector3(2000f,1f,2400f); padCollider=box; Physics.SyncTransforms();
    }
    private void OpenCsv(string[] args)
    {
        string root=Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(),"Projektmaterial"))+Path.DirectorySeparatorChar;
        string path=Path.GetFullPath(Arg(args,"-r3-out",Path.Combine(root,"R3-Steering-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff",C)+".csv")));
        Check(path.StartsWith(root,StringComparison.OrdinalIgnoreCase),"CSV must stay in Projektmaterial");
        csv=new StreamWriter(new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read));
        csv.WriteLine("vehicle,scenario,entry_kmh,assist,front_grip_probe,fixed_elapsed_s,update_elapsed_s,requested_keys,first_input_request_s,processed_input,desired_angle_deg,desired_angle_source,center_steering_deg,wheel,front,actual_wheel_angle_deg,yaw_rad_s,lateral_accel_mps2,beta_deg,geometric_contact_alpha_deg,native_side_slip,native_forward_slip,offset_x_m,travel_z_m,speed_kmh,esp,tcs,motor_nm,brake_nm,pad_contact,tilt_deg,actual_side_stiffness,mass_kg,yaw_inertia_kgm2,actual_side_peak_slip,actual_side_slide_slip,rear_slip_probe");
        Debug.Log("STEERING R3 CSV "+path);
    }
    private static string Arg(string[] args,string flag,string fallback)
    {
        int i=Array.IndexOf(args,flag); if(i<0)return fallback;
        Check(i==Array.LastIndexOf(args,flag) && i+1<args.Length && !args[i+1].StartsWith("-",StringComparison.Ordinal),"invalid option "+flag); return args[i+1];
    }
    private static string F(float n)=>n.ToString("F6",C);
    private static void Check(bool condition,string detail){if(!condition)throw new InvalidOperationException(detail);}
    private void Finish(bool success,string detail)
    {
        if(done)return; done=true; Cleanup();
        string message="STEERING R3 "+(success?"COMPLETE ":"FAIL ")+detail+" vehicle="+vehicle+" scenario="+scenario+" entry="+entryKmh;
        if(success)Debug.Log(message);else Debug.LogError(message); EditorApplication.Exit(success?0:1);
    }
    private void Cleanup()
    {
        active=false; NeonInputBindings.EndValidationInput();
        if(csv!=null){csv.Flush();csv.Dispose();csv=null;}
        if(settingsCaptured){Time.fixedDeltaTime=oldStep;Time.timeScale=oldScale;Application.targetFrameRate=oldTarget;QualitySettings.vSyncCount=oldVsync;settingsCaptured=false;}
        if(pad!=null){Destroy(pad);pad=null;}
    }
    private void OnDestroy(){Cleanup();}
}
#endif
