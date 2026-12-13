#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// ENTWURF: Vor Integration kompilieren und fachlich prüfen. Nur Editor/Playmode.
// Bootstraps through the existing fail-closed, isolated PlayerPrefs harness.
[InitializeOnLoad]
public static class F82RepairDiagnostic
{
    // Not named Flag or Running: the existing harness detects other active tests
    // by those names. Set only AFTER its own preflight has succeeded.
    const string PendingKey = "F82RepairDiagnostic.Pending";
    static F82RepairDiagnostic() { EditorApplication.playModeStateChanged += OnPlayMode; }
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("F82 DIAG requires edit mode"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(PendingKey, false);
        NeonNitroAccelerationValidation.RunInteractive();
        if (!EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("F82 DIAG: isolated harness did not start"); EditorApplication.Exit(1); return; }
        SessionState.SetBool(PendingKey, true);
    }
    static void OnPlayMode(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(PendingKey, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            SessionState.SetBool(PendingKey, false);
            new GameObject("TEMP F82 diagnostic").AddComponent<F82RepairDiagnosticRunner>();
        }
        else if (state == PlayModeStateChange.EnteredEditMode) SessionState.SetBool(PendingKey, false);
    }
}

[DefaultExecutionOrder(10000)]
public sealed class F82RepairDiagnosticRunner : MonoBehaviour
{
    const BindingFlags P=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly CultureInfo C=CultureInfo.InvariantCulture;
    PrototypeCarController car; Rigidbody body; VehicleAssistSystem assist; VehicleNitro nitro;
    VillaVehicleSelection selection; NeonBakedWorldStreamer baked;
    FieldInfo throttle,steering,brake,handbrake,gear,reverse,manual,shift,drive;
    MethodInfo select,stockTorque;
    StreamWriter csv;
    int phase, scenario, groundedSteps, offRoadSteps, totalSteps, bumpContactSteps, airborneWheelSteps;
    bool done, braking; float gas,turn,startTime,stageTime,lastSpeed,brakePath,maxLateral,maxYaw,maxRoll,maxPitch,maxVerticalSpeed,nextPadSafetyCheck;
    const float PadHeight=500f;
    GameObject pad,bump;
    Mesh bumpMesh;
    Vector3 startPosition,lastPosition; double wallStart;
    bool userSnapshot;
    bool brakeOnly;
    bool reverseOnly;
    bool loadStepsOnly;
    bool hardSteer;
    bool astraRun, astraNitro, astraNitroHighSpeed, scriptedHandbrake;
    bool nitroHighSpeedDepleted;
    int astraTuningLevel;
    bool heldFirstRun;
    string longitudinalScenario;
    bool astraLongSuite, astraCompleteSuite;
    float createdPadLength;
    float longitudinalPeakKmh;
    int heldLimiterSteps, heldPropulsiveLimiterSteps;
    float heldPeakSpeed, heldPeakWheelRpm, heldFirstLimit;
    bool astraFixedDtChanged, astraTimeScaleChanged;
    float originalAstraTimeScale;
    float originalAstraFixedDt, requestedAstraFixedDt;
    MethodInfo nitroUpdate;
    int nitroBoostSteps;
    int nativeSubstepProbe;
    F82ChassisCollisionProbe chassisProbe;
    Vector3 chassisImpulse;
    int chassisContactCount, maxChassisContactCount;
    float maxChassisImpulseNs, maxChassisForceN;
    float maxTilt;
    Vector3 previousVelocity, netForce;
    float brakeStartSpeed;
    string[] names={"zero_steer_0_100", "brake_100_to_zero", "lane_120", "slalom_50", "slalom_100", "circle_increasing", "corner_accel", "corner_lift", "bump_6cm"};
    string Format(float f)=>f.ToString("F5",C);
    void Start()
    {
        try
        {
            car=FindFirstObjectByType<PrototypeCarController>();
            body=car!=null?car.GetComponent<Rigidbody>():null;
            assist=car!=null?car.GetComponent<VehicleAssistSystem>():null;
            nitro=car!=null?car.GetComponent<VehicleNitro>():null;
            selection=car!=null?car.GetComponent<VillaVehicleSelection>():null;
            baked=FindFirstObjectByType<NeonBakedWorldStreamer>();
            Type t=typeof(PrototypeCarController);
            throttle=t.GetField("throttle",P);steering=t.GetField("steering",P);brake=t.GetField("braking",P);handbrake=t.GetField("handbraking",P);
            gear=t.GetField("displayGear",P);reverse=t.GetField("displayReverse",P);manual=t.GetField("manualTransmission",P);shift=t.GetField("shiftTimeRemaining",P);drive=t.GetField("driveInput",P);
            select=typeof(VillaVehicleSelection).GetMethod("ApplyModel",P);stockTorque=t.GetMethod("StockEngineTorqueNm",P);
            if(car==null||body==null||assist==null||selection==null||throttle==null||steering==null||brake==null||handbrake==null||gear==null||reverse==null||manual==null||shift==null||drive==null||select==null||stockTorque==null)
                throw new Exception("missing vehicle component or reflected field");
            if (car.GetComponent<F82ChassisCollisionProbe>() != null)
                throw new Exception("another chassis collision probe is already attached");
            chassisProbe = car.gameObject.AddComponent<F82ChassisCollisionProbe>();
            Debug.Log("F82 CHASSIS PROBE: Collision.impulse in N*s and contact count from the preceding physics step; body-level values repeat on each wheel CSV row; no WheelHit.force is added; contact-pair discoveries include child colliders and contactOffset");
            hardSteer = Array.IndexOf(Environment.GetCommandLineArgs(), "-f82-hard-steer") >= 0;
            bool c63Snapshot = Array.IndexOf(Environment.GetCommandLineArgs(), "-c63-user-snapshot") >= 0;
            bool f82Snapshot = Array.IndexOf(Environment.GetCommandLineArgs(), "-f82-user-snapshot") >= 0;
            if (c63Snapshot && f82Snapshot) throw new Exception("F82 and C63 snapshots cannot be combined");
            if ((c63Snapshot || f82Snapshot) && !SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
                throw new Exception("snapshot requires isolated temporary PlayerPrefs before vehicle selection");
            string[] cli = Environment.GetCommandLineArgs();
            int vehicleFlag = Array.IndexOf(cli, "-astra-vehicle");
            astraRun = vehicleFlag >= 0;
            astraNitro = Array.IndexOf(cli, "-astra-nitro") >= 0;
            if (astraNitro && !astraRun) throw new Exception("-astra-nitro requires -astra-vehicle");
            int highSpeedNitroIndex = Array.IndexOf(cli, "-astra-nitro-high-speed");
            astraNitroHighSpeed = highSpeedNitroIndex >= 0;
            int highSpeedOnlyIndex = Array.IndexOf(cli, "-astra-only");
            if (astraNitroHighSpeed && (!astraRun || astraNitro ||
                highSpeedNitroIndex != Array.LastIndexOf(cli, "-astra-nitro-high-speed") ||
                highSpeedOnlyIndex < 0 || highSpeedOnlyIndex + 1 >= cli.Length ||
                cli[highSpeedOnlyIndex + 1] != "accel_100_200" ||
                Array.IndexOf(cli, "-astra-long-suite") >= 0 || Array.IndexOf(cli, "-astra-complete-suite") >= 0))
                throw new Exception("-astra-nitro-high-speed requires -astra-vehicle and -astra-only accel_100_200; cannot combine with -astra-nitro or a long/complete suite");
            int tuningFlag = Array.IndexOf(cli, "-astra-tuning-level");
            if (tuningFlag >= 0 && (!astraRun || tuningFlag != Array.LastIndexOf(cli, "-astra-tuning-level") ||
                tuningFlag + 1 >= cli.Length || !int.TryParse(cli[tuningFlag + 1], NumberStyles.Integer, C, out astraTuningLevel) ||
                astraTuningLevel < 0 || astraTuningLevel > 3))
                throw new Exception("-astra-tuning-level requires one integer from 0 to 3 and -astra-vehicle");
            if (astraRun && (c63Snapshot || f82Snapshot)) throw new Exception("Astra vehicle run cannot use a user snapshot");
            if (astraRun && (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false) || vehicleFlag + 1 >= cli.Length))
                throw new Exception("-astra-vehicle requires isolated prefs and a vehicle ID");
            string selectedId = astraRun ? cli[vehicleFlag + 1] : c63Snapshot ? "c63_coupe" : "bmw_m4_f82";
            if (astraRun && Array.IndexOf(new[] { "bmw", "c63_coupe", "bmw_m4_f82", "bmw_m4_g82" }, selectedId) < 0)
                throw new Exception("unrecognized Astra vehicle ID: " + selectedId);
            if(!(bool)select.Invoke(selection,new object[]{selectedId})) throw new Exception("diagnostic vehicle selection failed: "+selectedId);
            if(selection.ActiveVehicleId!=selectedId) throw new Exception("selected vehicle mismatch: "+selectedId);
            userSnapshot = c63Snapshot || f82Snapshot;
            if (userSnapshot)
            {
                if (!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false))
                    throw new Exception("user snapshot requires isolated temporary PlayerPrefs");
                var tuning = car.GetComponent<VehicleTuning>();
                var workshop = car.GetComponent<NeonTuningProfile>();
                var load = typeof(NeonTuningProfile).GetMethod("LoadVehicle", P);
                var apply = typeof(NeonTuningProfile).GetMethod("Apply", P);
                if (tuning == null || workshop == null || load == null || apply == null)
                    throw new Exception("user snapshot tuning interfaces missing");
                tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Engine, 3);
                tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Transmission, 3);
                tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Tires, 3);
                tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Nitro, 3);
                tuning.SetGearCount(8);
                for (int index=16; index<=24; index++)
                    NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Workshop.Profile.v1."+selectedId+"."+index,
                        c63Snapshot ? ((index==18 || index==19) ? 3 : 0) : 3);
                load.Invoke(workshop, null); apply.Invoke(workshop, null);
                if (tuning.GearCount != 8 || tuning.EngineLevel != 3 || tuning.TransmissionLevel != 3 || tuning.TireLevel != 3 || tuning.NitroLevel != 3)
                    throw new Exception("user snapshot global values were not applied");
                for (int index=16; index<=24; index++)
                {
                    int expected = c63Snapshot ? ((index==18 || index==19) ? 3 : 0) : 3;
                    if (workshop.GetLevel(index) != expected) throw new Exception("user snapshot workshop mismatch at "+index);
                }
                Debug.Log((c63Snapshot ? "C63" : "F82")+" USER SNAPSHOT temporary only: vehicle="+selectedId+" gears="+tuning.GearCount+
                    " engine="+tuning.EngineLevel+" transmission="+tuning.TransmissionLevel+" tyres="+tuning.TireLevel+
                    " workshopPower="+workshop.PowerMultiplier.ToString("F3",C)+" tyreMultiplier="+tuning.TireGripMultiplier.ToString("F3",C)+
                    " speedLimit="+tuning.MaxSpeedKmh.ToString("F1",C)+" bodyKg="+body.mass.ToString("F1",C)+
                    "; actual PlayerPrefs and save untouched; Nitro disabled for this acceleration test");
            }
            if (astraRun)
            {
                var tuning = car.GetComponent<VehicleTuning>();
                var workshop = car.GetComponent<NeonTuningProfile>();
                var load = typeof(NeonTuningProfile).GetMethod("LoadVehicle", P);
                var apply = typeof(NeonTuningProfile).GetMethod("Apply", P);
                if (tuning == null || workshop == null || load == null || apply == null || nitro == null)
                    throw new Exception("Astra components missing");
                int expectedGears = selectedId == "c63_coupe" ? 9 : selectedId == "bmw_m4_g82" ? 8 : 6;
                // Opt-in performance fixture only. Without this option retain the
                // original fail-closed stock setup rather than silently resetting it.
                if (tuningFlag >= 0)
                {
                    tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Engine, astraTuningLevel);
                    tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Transmission, astraTuningLevel);
                    tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Tires, astraTuningLevel);
                    tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Nitro, astraTuningLevel);
                    tuning.SetGearCount(expectedGears);
                    for (int index = 16; index <= 24; index++)
                        NeonEditorTestPlayerPrefs.SetInt("NeonDistrict.Workshop.Profile.v1." + selectedId + "." + index, astraTuningLevel);
                }
                load.Invoke(workshop, null); apply.Invoke(workshop, null);
                if (workshop.VehicleId != selectedId || tuning.EngineLevel != astraTuningLevel ||
                    tuning.TransmissionLevel != astraTuningLevel || tuning.TireLevel != astraTuningLevel || tuning.NitroLevel != astraTuningLevel)
                    throw new Exception("Astra global tuning does not match requested level " + astraTuningLevel);
                for (int index = 0; index < workshop.Categories.Length; index++)
                {
                    int expected = index >= 16 && index <= 24 ? astraTuningLevel : 0;
                    if (workshop.GetLevel(index) != expected) throw new Exception("Astra workshop tuning mismatch at " + index);
                }
                if (tuning.GearCount != expectedGears) throw new Exception("unexpected isolated stock gear count");
                nitroUpdate = typeof(VehicleNitro).GetMethod("UpdateBoost", P);
                if (nitroUpdate == null) throw new Exception("nitro update method missing");
                Debug.Log((astraTuningLevel == 0 ? "ASTRA STOCK" : "ASTRA TUNED") + " vehicle=" + selectedId +
                    " tuningLevel=" + astraTuningLevel + " gears=" + tuning.GearCount + " massKg=" + Format(body.mass) +
                    " engineTuningStage=" + Format(car.EngineTuningStage) + " regularPeakTorqueNm=" + Format(car.RegularPeakTorqueNm) +
                    " regularPeakPowerKw=" + Format(car.RegularPeakPowerKw) + " boostRequested=" + (astraNitro || astraNitroHighSpeed) +
                    " highSpeedNitro=" + astraNitroHighSpeed +
                    "; isolated temporary prefs; stock gear count retained; stock gearing is an existing project assumption");
            }
            if(nitro!=null)nitro.enabled=false;
            car.SetHandlingMode(PrototypeCarController.HandlingMode.Sport);
            var requestedAssist = Array.IndexOf(Environment.GetCommandLineArgs(), "-f82-assist-off") >= 0
                ? VehicleAssistSystem.DriveMode.Off : VehicleAssistSystem.DriveMode.Normal;
            assist.SetMode(requestedAssist);
            Debug.Log("F82 DIAG ASSIST MODE " + assist.Mode);
            car.absEnabled=true; Time.timeScale=1f;
            string[] a=Environment.GetCommandLineArgs();
            brakeOnly=Array.IndexOf(a,"-f82-brake-repeat")>=0;
            reverseOnly=Array.IndexOf(a,"-f82-reverse-test")>=0;
            loadStepsOnly=Array.IndexOf(a,"-f82-load-steps")>=0;
            if (loadStepsOnly && (brakeOnly || reverseOnly || Array.IndexOf(a,"-f82-diag-fps")>=0))
                throw new Exception("load steps test incompatible with reverse/brake/FPS modes");
            if (reverseOnly && (brakeOnly || Array.IndexOf(a,"-f82-diag-fps")>=0)) throw new Exception("reverse test incompatible with brake/FPS modes");
            if(brakeOnly) names=new[]{"brake_abs_1","brake_abs_2","brake_abs_3","brake_noabs_1","brake_noabs_2","brake_noabs_3"};
            if(reverseOnly)
            {
                names=new[]{"reverse_start"};
                Debug.Log("F82 REVERSE FIXTURE: injected negative throttle in automatic mode; not evidence for keyboard/manual N-R selection");
            }
            if(loadStepsOnly) names=new[]{"load_steps"};
            if (astraRun && (brakeOnly || reverseOnly || loadStepsOnly || Array.IndexOf(a, "-f82-diag-fps") >= 0))
                throw new Exception("Astra runs cannot combine with repeat/reverse/load/FPS shortcuts");
            if (astraRun) names = new[] { "zero_steer_0_100", "brake_100_to_zero", "lane_120", "slalom_50", "slalom_100", "circle_increasing", "corner_accel", "corner_lift", "bump_6cm", "lane_150", "drift_counter_60" };
            // Add this dedicated manual-gear scenario only when explicitly
            // selected; existing full and short Astra suites remain unchanged.
            int onlyIndex = Array.IndexOf(a, "-astra-only");
            astraCompleteSuite = Array.IndexOf(a, "-astra-complete-suite") >= 0;
            astraLongSuite = astraCompleteSuite || Array.IndexOf(a, "-astra-long-suite") >= 0;
            if (astraCompleteSuite && Array.IndexOf(a, "-astra-long-suite") >= 0)
                throw new Exception("select only one Astra suite");
            if (astraLongSuite && (!astraRun || astraNitro || onlyIndex >= 0 ||
                Array.IndexOf(a, "-astra-short") >= 0 || Array.IndexOf(a, "-astra-accel-only") >= 0 ||
                Array.IndexOf(a, "-f82-diag-fps") >= 0))
                throw new Exception("-astra-long-suite requires an Astra vehicle and cannot combine with single/short/nitro/FPS modes");
            if (astraLongSuite)
            {
                var list = new List<string>(names);
                list.AddRange(new[] { "accel_100_200", "brake_50", "brake_200", "top_speed" });
                names = list.ToArray();
            }
            heldFirstRun = astraRun && onlyIndex >= 0 && onlyIndex + 1 < a.Length && a[onlyIndex + 1] == "held_first_limiter";
            if (heldFirstRun) { Array.Resize(ref names, names.Length + 1); names[names.Length - 1] = "held_first_limiter"; }
            // Additional long tests are opt-in only; the existing Astra suite
            // and each scenario's ordinary setup remain unchanged.
            if (astraRun && onlyIndex >= 0 && onlyIndex + 1 < a.Length)
            {
                string requested = a[onlyIndex + 1];
                if (Array.IndexOf(new[] { "accel_100_200", "brake_50", "brake_200", "top_speed" }, requested) >= 0)
                {
                    longitudinalScenario = requested;
                    Array.Resize(ref names, names.Length + 1);
                    names[names.Length - 1] = requested;
                }
            }
            int i=Array.IndexOf(a,"-f82-diag-out");
            if(i<0||i+1>=a.Length)throw new Exception("pass a new absolute CSV filename after -f82-diag-out");
            string output=Path.GetFullPath(a[i+1]);
            string allowed=Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(),"Projektmaterial"))+Path.DirectorySeparatorChar;
            if(!output.StartsWith(allowed,StringComparison.OrdinalIgnoreCase))throw new Exception("CSV must be within Projektmaterial");
            ConfigureFpsMode(a,output);
            if (astraNitro || (astraRun && Array.IndexOf(a, "-astra-accel-only") >= 0)) scenarioLimit = 1; // Compare to zero_steer_0_100 with the identical vehicle and tuning level.
            ConfigureAstraTiming(a);
            int probeIndex = Array.IndexOf(a, "-astra-native-substeps-probe");
            if (probeIndex >= 0)
            {
                if (!astraRun || probeIndex + 1 >= a.Length || !int.TryParse(a[probeIndex + 1], out nativeSubstepProbe) || nativeSubstepProbe < 1 || nativeSubstepProbe > 64)
                    throw new Exception("native substep probe requires 1..64 and isolated Astra run");
                Debug.Log("ASTRA EXPERIMENT ONLY native wheel substeps=" + nativeSubstepProbe + "; overrides normal solver configuration; not a production acceptance run");
            }
            ConfigureAstraScenarioSelection(a);
            if (astraLongSuite)
            {
                scenario = astraCompleteSuite ? 0 : 11;
                scenarioLimit = names.Length;
                Debug.Log("ASTRA LONG SUITE: isolated standing-start scenarios=" + (scenarioLimit - scenario) +
                    " fixedDt=" + Time.fixedDeltaTime.ToString("R", C) + "; repeated setup, not a continuous drive");
            }
            if (Array.IndexOf(a, "-astra-handling-suite") >= 0)
            {
                if (!astraRun || astraNitro || astraLongSuite || onlyIndex >= 0 ||
                    Array.IndexOf(a,"-astra-short")>=0 || Array.IndexOf(a,"-astra-accel-only")>=0 ||
                    Array.IndexOf(a,"-f82-diag-fps")>=0)
                    throw new Exception("-astra-handling-suite requires an Astra vehicle without another suite selection");
                scenario=2; scenarioLimit=11;
                Debug.Log("ASTRA HANDLING SUITE: original scenarios 2 through 10; fresh first setup");
            }
            csv=new StreamWriter(new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.Read));
            csv.WriteLine("scenario,phase,t_s,throttle_input,brake_input,pos_x_m,pos_y_m,pos_z_m,yaw_rate_rad_s,speed_kmh,accel_mps2,gear,rpm,stock_full_throttle_curve_nm,steer_input,steer_angle_deg,pitch_deg,yaw_deg,roll_deg,tcs,esp,abs_enabled,abs_candidate,wheel,driven,grounded,road_contact,surface,body_vertical_speed_mps,forward_slip,side_slip,load_n,motor_nm,brake_nm,wheel_rpm,wheel_travel_proxy_m,stream_hold,tilt_deg,body_mass_kg,com_local_x_m,com_local_y_m,com_local_z_m,inertia_x_kgm2,inertia_y_kgm2,inertia_z_kgm2,inertia_rotation_x,inertia_rotation_y,inertia_rotation_z,inertia_rotation_w,gravity_force_x_n,gravity_force_y_n,gravity_force_z_n,net_force_x_n,net_force_y_n,net_force_z_n,nitro_active,nitro_charge,local_forward_speed_mps,local_side_speed_mps,slip_angle_deg,handbrake_input,engine_torque_nm,regular_peak_torque_nm,regular_peak_power_kw,engine_tuning_stage,chassis_impulse_x_ns,chassis_impulse_y_ns,chassis_impulse_z_ns,chassis_contact_count,regular_tyre_grip_multiplier");
            wallStart=Time.realtimeSinceStartupAsDouble; BeginScenario();
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    void BeginScenario()
    {
        if(scenario>=scenarioLimit){Finish(true,"all scripted observations completed; inspect metrics and telemetry");return;}
        if (astraLongSuite)
        {
            longitudinalScenario=scenario>=11 ? names[scenario] : null;
            longitudinalPeakKmh=0f;
            // top_speed requires a larger collision-checked runtime pad. Disable
            // the old pad before deferred destruction so it cannot block preflight.
            if (pad!=null && Mathf.Abs(createdPadLength-PadLength)>.01f)
            {
                pad.SetActive(false); Destroy(pad); pad=null; Physics.SyncTransforms();
            }
        }
        if(!brakeOnly && scenario>=2 && pad==null)
        {
            try { CreatePad(); } catch(Exception e) { Finish(false,"temporary pad unsafe: "+e.Message); return; }
        }
        RemoveBump();
        // One setup placement only per scenario; no pose/velocity injection in the run.
        body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.position=new Vector3(0,!brakeOnly && scenario>=2?PadHeight+.8f:.8f,200);body.rotation=Quaternion.identity;
        car.ClearDriverInput();car.EngineRunning=true;
        if(brakeOnly) car.absEnabled=scenario<3;
        gear.SetValue(car,1);reverse.SetValue(car,false);manual.SetValue(car,heldFirstRun);shift.SetValue(car,0f);drive.SetValue(car,0f);Physics.SyncTransforms();
        gas=turn=0;braking=true;scriptedHandbrake=false;phase=0;stageTime=Time.fixedTime;groundedSteps=offRoadSteps=totalSteps=bumpContactSteps=airborneWheelSteps=0;maxLateral=maxYaw=maxRoll=maxPitch=maxVerticalSpeed=brakePath=maxTilt=0;
        nitroBoostSteps=0; nitroHighSpeedDepleted=false; previousVelocity=body.linearVelocity; netForce=Vector3.zero;
        chassisImpulse=Vector3.zero; chassisContactCount=maxChassisContactCount=0;
        maxChassisImpulseNs=maxChassisForceN=0f;
        if (chassisProbe != null) chassisProbe.ResetScenario();
        heldLimiterSteps=heldPropulsiveLimiterSteps=0; heldPeakSpeed=heldPeakWheelRpm=0f;
        longitudinalPeakKmh=0f;
        if (heldFirstRun)
        {
            MethodInfo firstLimit = typeof(PrototypeCarController).GetMethod("GearLimitKmh", P);
            if (firstLimit == null) { Finish(false, "first-gear limit method missing"); return; }
            heldFirstLimit = (float)firstLimit.Invoke(car, new object[] { 1 });
            if (float.IsNaN(heldFirstLimit) || float.IsInfinity(heldFirstLimit) || heldFirstLimit <= 0f)
            { Finish(false, "invalid first-gear geometric reference"); return; }
        }
        startPosition=lastPosition=body.position;lastSpeed=0;
        Debug.Log("F82 DIAG SETUP "+names[scenario]);
    }
    void FixedUpdate()
    {
        // Supply the next physics-step command even if several fixed steps run
        // before a rendered frame. LateUpdate also reapplies it after live-input
        // Update, but is no longer the only scripted input delivery point.
        try { StepDiagnostic(); }
        finally { ApplyDriverCommands(); }
    }
    void StepDiagnostic()
    {
        // Always consume before early returns, including settling, so callbacks
        // never accumulate across several physics steps or scenario boundaries.
        ConsumeChassisContacts();
        if(done||car==null)return;
        // Last-order diagnostic override for a controlled native-solver A/B only.
        if (nativeSubstepProbe > 0)
            foreach (var item in car.wheels)
                if (item != null && item.collider != null) item.collider.ConfigureVehicleSubsteps(5f, nativeSubstepProbe, nativeSubstepProbe);
        if (astraFixedDtChanged && Mathf.Abs(Time.fixedDeltaTime - requestedAstraFixedDt) > .0000001f)
        { Finish(false, "Astra comparison invalid: fixedDeltaTime changed during run"); return; }
        float now=Time.fixedTime,speed=car.SpeedKmh;bool held=baked!=null&&baked.isActiveAndEnabled&&baked.SafetyHeld;
        if(Time.realtimeSinceStartupAsDouble-wallStart>900||body.position.y<(!brakeOnly && scenario>=2?PadHeight-3f:-3f)){Finish(false,"timeout/fall");return;}
        int road=0;
        foreach(var w in car.wheels)
        {
            if(w==null||w.collider==null)continue;
            bool contact=w.collider.GetGroundHit(out WheelHit h);
            if(contact&&h.collider!=null&&h.collider.name.IndexOf("road",StringComparison.OrdinalIgnoreCase)>=0)road++;
            if(phase!=0 && !contact)airborneWheelSteps++;
            if(phase!=0 && bump!=null && contact && h.collider!=null && h.collider.gameObject==bump)bumpContactSteps++;
        }
        if(phase==0)
        {
            if(now-stageTime<3f||held||road<4||speed>.5f){if(now-stageTime>25f)Finish(false,"car did not settle on four road wheels");return;}
            float sprungSum=0f, contactSum=0f;
            foreach(var w in car.wheels) if(w!=null && w.collider!=null) {
                sprungSum+=w.collider.sprungMass;
                w.collider.GetWorldPose(out Vector3 wheelPose, out _);
                Debug.Log("ASTRA WHEEL centre="+w.collider.center+" localPosition="+car.transform.InverseTransformPoint(w.collider.transform.position)+
                    " currentPose="+car.transform.InverseTransformPoint(wheelPose)+" radius="+w.collider.radius.ToString("F3",C)+
                    " forceHeight="+w.collider.forceAppPointDistance.ToString("F3",C)+" travel="+w.collider.suspensionDistance.ToString("F3",C)+
                    " spring="+w.collider.suspensionSpring.spring.ToString("F1",C)+" damper="+w.collider.suspensionSpring.damper.ToString("F1",C)+
                    " target="+w.collider.suspensionSpring.targetPosition.ToString("F3",C));
                if(w.collider.GetGroundHit(out WheelHit massHit)) contactSum+=massHit.force;
            }
            var workshop=car.GetComponent<NeonTuningProfile>();
            Collider chassis=car.GetComponent<Collider>();
            int overlapCount=0;
            if(chassis!=null && chassis.enabled) {
                foreach(Collider other in Physics.OverlapBox(chassis.bounds.center, chassis.bounds.extents+Vector3.one*.02f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) {
                    if(other==null || other.attachedRigidbody==body || !other.enabled) continue;
                    if(Physics.ComputePenetration(chassis,chassis.transform.position,chassis.transform.rotation,
                        other,other.transform.position,other.transform.rotation,out Vector3 direction,out float depth)) {
                        overlapCount++;
                        Debug.Log("F82 CHASSIS OVERLAP collider="+other.name+" depth="+depth.ToString("F5",C));
                    }
                }
            }
            Debug.Log("F82 MASS CHECK scenario="+names[scenario]+" bodyKg="+body.mass.ToString("F2",C)+
                " gravity="+Physics.gravity.ToString("F2")+" useGravity="+body.useGravity+
                " constraints="+body.constraints+" sprungKg="+sprungSum.ToString("F2",C)+
                " wheelContactForceN="+contactSum.ToString("F2",C)+" tuningVehicle="+(workshop!=null?workshop.VehicleId:"none")+
                " chassisOverlaps="+overlapCount+"; contact force is not asserted to be normal load");
            phase=1;startTime=stageTime=now;startPosition=lastPosition=body.position;lastSpeed=speed;previousVelocity=body.linearVelocity;gas=1;braking=false;
            string wheelRpms=string.Join("/",Array.ConvertAll(car.wheels,w=>w!=null&&w.collider!=null?w.collider.rpm.ToString("F1",C):"NA"));
            Debug.Log("F82 DIAG START "+names[scenario]+" initialEngineRpm="+car.EngineRpm.ToString("F0",C)+" initialWheelRpm="+wheelRpms+" initialTcs="+assist.TcsIntervention.ToString("F3",C)+"; drivetrain and wheel state are not explicitly reset");
            if(loadStepsOnly) Debug.Log("F82 LOAD PHASE 1 full throttle toward 40 km/h; injected controls, not keyboard");
            if(!brakeOnly)StartFrameSegment(scenario==0?"zero_to_100":"brake_approach");
        }
        if(held){Finish(false,"streaming safety hold invalidated measurement");return;}
        if(loadStepsOnly && road<3){Finish(false,"load steps invalid: fewer than three road contacts");return;}
        if(!brakeOnly && scenario>=2 && now>=nextPadSafetyCheck)
        {
            try { CheckPadClearance(); } catch(Exception e) { Finish(false,"temporary pad became occupied: "+e.Message); return; }
            nextPadSafetyCheck=now+1f;
        }
        totalSteps++; if(road>=3)groundedSteps++; else offRoadSteps++;
        maxLateral=Mathf.Max(maxLateral,Mathf.Abs(body.position.x-startPosition.x));
        maxYaw=Mathf.Max(maxYaw,Mathf.Abs(Vector3.Dot(body.angularVelocity,car.transform.up)));
        maxRoll=Mathf.Max(maxRoll,Mathf.Abs(Mathf.DeltaAngle(0,body.rotation.eulerAngles.z)));
        maxPitch=Mathf.Max(maxPitch,Mathf.Abs(Mathf.DeltaAngle(0,body.rotation.eulerAngles.x)));
        maxVerticalSpeed=Mathf.Max(maxVerticalSpeed,Mathf.Abs(body.linearVelocity.y));
        maxTilt=Mathf.Max(maxTilt,Vector3.Angle(body.transform.up,Vector3.up));
        netForce = (body.linearVelocity - previousVelocity) * (body.mass / Mathf.Max(.001f, Time.fixedDeltaTime));
        previousVelocity = body.linearVelocity;
        if (astraRun && scenario == 0)
        {
            nitroUpdate.Invoke(nitro, new object[] { astraNitro, Time.fixedDeltaTime });
            if (nitro.IsBoosting) nitroBoostSteps++;
            if (astraNitro && car.ThrottleInput > .05f && !nitro.IsBoosting)
            { Finish(false, "requested Astra nitro did not activate or depleted before 100 km/h"); return; }
        }
        float acceleration=(speed-lastSpeed)/3.6f/Mathf.Max(.001f,Time.fixedDeltaTime);lastSpeed=speed;
        WriteTelemetry(now-startTime,acceleration,held);
        float elapsed=now-stageTime;gas=1;turn=0;braking=false;scriptedHandbrake=false;
        if(loadStepsOnly)
        {
            // FixedUpdate observes the previous control output; the commands
            // below are applied in LateUpdate for the following simulation step.
            // CSV phase: 1=accelerate, 2=30% gas, 3=gas released, 4=30% gas again.
            if(phase==1 && speed>=40f)
            { phase=2; stageTime=now; elapsed=0f; Debug.Log("F82 LOAD PHASE 2: 30% throttle for 3 seconds at "+speed.ToString("F2",C)+" km/h"); }
            if(phase==2 && elapsed>=3f)
            { phase=3; stageTime=now; elapsed=0f; Debug.Log("F82 LOAD PHASE 3: throttle released for 1 second at "+speed.ToString("F2",C)+" km/h"); }
            if(phase==3 && elapsed>=1f)
            { phase=4; stageTime=now; elapsed=0f; Debug.Log("F82 LOAD PHASE 4: 30% throttle for 3 seconds at "+speed.ToString("F2",C)+" km/h"); }
            gas=phase==1?1f:phase==3?0f:.30f; turn=0f; braking=false;
            if(phase==4 && elapsed>=3f) Next("open-loop throttle steps completed; inspect phases and actual wheel telemetry");
            else if(phase==1 && now-startTime>45f) Finish(false,"40 km/h not reached for load steps");
        }
        else if(reverseOnly)
        {
            gas=-1f; turn=0f; braking=false;
            if(speed>=20f) Next("reverse 0-20="+(now-startTime).ToString("F2",C)+"s gear="+car.GearLabel);
            else if(now-startTime>20f) Finish(false,"reverse 20 km/h not reached");
        }
        else if(!brakeOnly && scenario==0)
        {
            // No centering or other steering correction: exposes straight-line drift.
            if(speed>=100f)Next("0-100="+(now-startTime).ToString("F2",C)+"s boostRequested="+astraNitro+" boostSteps="+nitroBoostSteps);
            else if(now-startTime>60f)Finish(false,"100 km/h not reached");
        }
        else if(brakeOnly || scenario==1)
        {
            if(phase==1&&speed>=100f){phase=2;stageTime=now;elapsed=0;lastPosition=body.position;brakeStartSpeed=speed;if(!brakeOnly)StartFrameSegment("braking");}
            if(phase==2){gas=0;braking=true;brakePath+=Vector3.ProjectOnPlane(body.position-lastPosition,Vector3.up).magnitude;lastPosition=body.position;if(speed<.5f)Next("braking start="+brakeStartSpeed.ToString("F2",C)+"kmh time="+elapsed.ToString("F2",C)+"s distance="+brakePath.ToString("F2",C)+"m");else if(elapsed>25f)Finish(false,"braking timeout");}
        }
        else if(scenario==2)
        {
            if(phase==1&&speed>=120f){phase=2;stageTime=now;elapsed=0;}
            if(phase==2){gas=0;turn=(hardSteer ? 1f : .30f)*(elapsed<.55f?1f:elapsed<1.10f?-1f:0f);if(elapsed>=3f)Next("open-loop steering; no claimed fixed lane offset");}
        }
        else if(scenario==3||scenario==4)
        {
            float target=scenario==3?50f:100f;
            if(phase==1&&speed>=target){phase=2;stageTime=now;elapsed=0;}
            if(phase==2){turn=(hardSteer ? 1f : .20f)*Mathf.Sin(2f*Mathf.PI*elapsed/2.2f);gas=speed<target?1f:0f;if(elapsed>=8f)Next("open-loop slalom; inspect road contact and speed");}
        }
        else if(scenario==5)
        {
            // Exploratory circle: constant steer, rising throttle; radius is not controlled.
            turn=hardSteer ? 1f : .20f;gas=Mathf.Clamp01(.25f+elapsed/20f);
            if (elapsed>=20f || ((userSnapshot || (astraRun && astraTuningLevel > 0)) && speed>=120f))
                Next("constant steer, increasing throttle; tuned run stops after reaching 120 km/h; inspect yaw, path and wheel slip");
        }
        else if(scenario==6||scenario==7)
        {
            float target=scenario==6?50f:70f;
            if(phase==1&&speed>=target){phase=2;stageTime=now;elapsed=0;}
            if(phase==2)
            {
                turn=scenario==6?.18f:.12f;
                gas=scenario==6?(elapsed<1.5f?.35f:1f):(elapsed<2f?.55f:0f);
                if(elapsed>=5f)Next(scenario==6?"corner hold then accelerate":"corner hold then throttle lift");
            }
        }
        else if(scenario==8)
        {
            if(phase==1&&speed>=60f)
            {
                try{CreateBump();}catch(Exception e){Finish(false,"unsafe bump placement: "+e.Message);return;}
                phase=2;stageTime=now;elapsed=0;
            }
            if(phase==2)
            {
                gas=speed<60f?.65f:0f;
                if(elapsed>=6f){if(bumpContactSteps==0){Finish(false,"bump traversal invalid: no WheelCollider contact with bump");return;}Next("6 cm smooth bump, wheel contact steps="+bumpContactSteps);}
            }
        }
        else if (astraRun && scenario == 9)
        {
            if (phase==1 && speed>=150f) { phase=2; stageTime=now; elapsed=0f; }
            if (phase==2) { gas=0f; turn=(hardSteer?1f:.30f)*(elapsed<.55f?1f:elapsed<1.10f?-1f:0f);
                if (elapsed>=3f) Next("150 km/h open-loop steering; inspect speed, yaw, tilt and contacts"); }
        }
        else if (astraRun && scenario == 10)
        {
            if (phase==1 && speed>=60f) { phase=2; stageTime=now; elapsed=0f; }
            if (phase==2)
            {
                // Deliberate RWD slide stimulus, then opposite steering and release.
                // Whether a drift occurs or is caught must be evaluated from telemetry.
                turn=elapsed<1.25f?.55f:elapsed<2.75f?-.55f:0f;
                gas=elapsed<1.25f?1f:0f;
                scriptedHandbrake=elapsed>=.30f && elapsed<.55f;
                if (elapsed>=4f) Next("scripted handbrake stimulus and countersteer; inspect slip angle and recovery, not an assertion of drift");
            }
        }
        else if (astraRun && heldFirstRun && scenario == names.Length - 1)
        {
            // Full-throttle, manual first gear on the same isolated flat pad.
            // No speed/pose injection occurs after the ordinary setup placement.
            if (!car.ManualTransmission || car.GearLabel != "1")
            { Finish(false, "held-first validation left manual first gear"); return; }
            heldPeakSpeed = Mathf.Max(heldPeakSpeed, speed);
            bool propulsionWhileLimited = false;
            foreach (var wheel in car.wheels)
            {
                if (wheel == null || !wheel.driven || wheel.collider == null) continue;
                heldPeakWheelRpm = Mathf.Max(heldPeakWheelRpm, Mathf.Abs(wheel.collider.rpm));
                if (wheel.collider.motorTorque > .5f) propulsionWhileLimited = true;
            }
            if (car.IsRevLimiterActive)
            {
                heldLimiterSteps++;
                if (propulsionWhileLimited) heldPropulsiveLimiterSteps++;
            }
            gas = 1f; turn = 0f; braking = false;
            if (now - startTime >= 20f)
            {
                string observations = "manual first full-throttle 20s; firstGearGeometric=" + heldFirstLimit.ToString("F2", C) +
                    "kmh maxSpeed=" + heldPeakSpeed.ToString("F2", C) + "kmh maxDrivenWheelRpm=" + heldPeakWheelRpm.ToString("F1", C) +
                    " limiterSteps=" + heldLimiterSteps + " propulsiveLimiterSteps=" + heldPropulsiveLimiterSteps;
                // Allow one metre per second of numerical/solver tolerance on
                // top of the geometric reference; never clamp vehicle speed.
                if (heldLimiterSteps == 0) { Finish(false, observations + "; limiter did not engage"); return; }
                if (heldPropulsiveLimiterSteps != 0) { Finish(false, observations + "; limiter left propulsion on"); return; }
                if (heldPeakSpeed > heldFirstLimit + 3.6f) { Finish(false, observations + "; geometric first-gear speed substantially exceeded"); return; }
                Next(observations);
            }
        }
        else if (astraRun && longitudinalScenario != null && (astraLongSuite || scenario == names.Length - 1))
        {
            // Dedicated opt-in tests use the same isolated, collision-checked
            // pad and ordinary standing start. No vehicle velocity is injected.
            // Long tests use the collision-checked 8 km pad; reserve 400 m for stopping.
            if (Mathf.Abs(body.position.x) > 350f || body.position.z < -350f)
            { Finish(false, "longitudinal test left safe pad corridor"); return; }
            longitudinalPeakKmh = Mathf.Max(longitudinalPeakKmh, speed);
            if (longitudinalScenario == "accel_100_200")
            {
                gas=1f; turn=0f; braking=false;
                if (phase==1 && speed>=100f)
                {
                    phase=2; stageTime=now; elapsed=0f;
                    if (astraNitroHighSpeed)
                        Debug.Log("ASTRA HIGH-SPEED NITRO: unboosted approach completed; request starts at " +
                            speed.ToString("F2",C) + "kmh charge=" + nitro.Charge01.ToString("F5",C));
                }
                if (astraNitroHighSpeed)
                {
                    // Use the existing boost API once per physics step. Never add
                    // torque here; held input keeps an exhausted bottle latched off.
                    nitroUpdate.Invoke(nitro, new object[] { phase==2, Time.fixedDeltaTime });
                    if (phase==2 && nitro.IsBoosting) nitroBoostSteps++;
                    if (phase==2 && !nitroHighSpeedDepleted && nitro.Charge01<=0f)
                    {
                        nitroHighSpeedDepleted=true;
                        Debug.Log("ASTRA HIGH-SPEED NITRO exhausted after " + elapsed.ToString("F2",C) +
                            "s at " + speed.ToString("F2",C) + "kmh; continue acceleration without boost");
                    }
                }
                if (phase==2 && speed>=200f)
                {
                    if (astraNitroHighSpeed && nitroBoostSteps==0)
                    { Finish(false, "requested high-speed Nitro never activated before 200 km/h"); return; }
                    string boostNote = astraNitroHighSpeed ? " boostRequested=True boostSteps=" + nitroBoostSteps +
                        " nitroDepleted=" + nitroHighSpeedDepleted + " chargeEnd=" + nitro.Charge01.ToString("F5",C) : "";
                    Next("100-200=" + elapsed.ToString("F2",C) + "s crossing=" + speed.ToString("F2",C) +
                        "kmh" + boostNote + "; standing-start measurement; high-speed boost, when requested, starts only at 100 km/h");
                }
                else if (body.position.z>=PadForwardLimit+200f)
                { Finish(false, "100-200 not completed before safe pad limit"); return; }
            }
            else if (longitudinalScenario == "brake_50" || longitudinalScenario == "brake_200")
            {
                float target = longitudinalScenario == "brake_50" ? 50f : 200f;
                if (phase==1 && body.position.z>=PadForwardLimit)
                { Finish(false, "braking target not reached with sufficient pad remaining"); return; }
                if (phase==1 && speed>=target)
                {
                    phase=2; stageTime=now; elapsed=0f; lastPosition=body.position; brakeStartSpeed=speed;
                }
                if (phase==2)
                {
                    gas=0f; turn=0f; braking=true;
                    brakePath+=Vector3.ProjectOnPlane(body.position-lastPosition,Vector3.up).magnitude;
                    lastPosition=body.position;
                    if (speed<.5f)
                        Next("braking start=" + brakeStartSpeed.ToString("F2",C) + "kmh time=" + elapsed.ToString("F2",C) +
                            "s distance=" + brakePath.ToString("F2",C) + "m; standing-start measurement");
                    else if (body.position.z>=PadForwardLimit+200f || elapsed>25f)
                    { Finish(false, "braking did not stop within safe pad/time limit"); return; }
                }
            }
            else if (longitudinalScenario == "top_speed")
            {
                gas=1f; turn=0f; braking=false;
                if (now-startTime>=60f || body.position.z>=PadForwardLimit)
                {
                    string reason = body.position.z>=PadForwardLimit ? "pad safety margin" : "60 second cap";
                    Next("highest observed=" + longitudinalPeakKmh.ToString("F2",C) + "kmh end=" + speed.ToString("F2",C) +
                        "kmh duration=" + (now-startTime).ToString("F2",C) + "s; stopped by " + reason +
                        "; not proof that terminal speed was reached");
                }
            }
        }
        if(now-startTime>75f)Finish(false,"scenario timeout");
    }
int fpsTarget, originalVsync, originalFrameTarget;
int scenarioLimit;
bool fpsSettingsChanged;
float initialFixedDt, initialMaximumDt, initialTimeScale;
StreamWriter fpsCsv;
readonly List<double> frameIntervalsMs = new List<double>();
double previousFrameTime = -1, phaseWallStart;
string fpsSegment = "";

void ConfigureFpsMode(string[] args, string physicsCsvPath)
{
    int index = Array.IndexOf(args, "-f82-diag-fps");
    scenarioLimit = names.Length;
    if (index < 0) return; // bisheriger vollständiger Diagnosemodus
    if (brakeOnly) throw new Exception("-f82-diag-fps cannot be combined with -f82-brake-repeat");
    if (index + 1 >= args.Length ||
        !int.TryParse(args[index + 1], NumberStyles.Integer, C, out fpsTarget) ||
        (fpsTarget != 30 && fpsTarget != 60 && fpsTarget != 120))
        throw new Exception("-f82-diag-fps requires 30, 60 or 120");
    int outputIndex = Array.IndexOf(args, "-f82-fps-out");
    if (outputIndex < 0 || outputIndex + 1 >= args.Length)
        throw new Exception("-f82-fps-out requires a new CSV path");
    string output = Path.GetFullPath(args[outputIndex + 1]);
    string allowed = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Projektmaterial")) + Path.DirectorySeparatorChar;
    if (!output.StartsWith(allowed, StringComparison.OrdinalIgnoreCase))
        throw new Exception("frame CSV must be within Projektmaterial");
    if (string.Equals(output, physicsCsvPath, StringComparison.OrdinalIgnoreCase))
        throw new Exception("frame CSV and physics CSV must have distinct filenames");
    // Close this stream on every normal or abnormal runner exit.
    fpsCsv = new StreamWriter(new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
    fpsCsv.WriteLine("scenario,segment,frame_interval_ms,elapsed_wall_s,target_fps");
    originalVsync = QualitySettings.vSyncCount;
    originalFrameTarget = Application.targetFrameRate;
    initialFixedDt = Time.fixedDeltaTime;
    initialMaximumDt = Time.maximumDeltaTime;
    initialTimeScale = Time.timeScale;
    fpsSettingsChanged = true;
    QualitySettings.vSyncCount = 0;
    Application.targetFrameRate = fpsTarget;
    scenarioLimit = 2;
    Debug.Log("F82 FPS CONFIG target=" + fpsTarget +
        " vsync=" + QualitySettings.vSyncCount +
        " fixedDt=" + Time.fixedDeltaTime.ToString("F6", C) +
        " maxDt=" + Time.maximumDeltaTime.ToString("F4", C) +
        " timeScale=" + Time.timeScale.ToString("F2", C) +
        "; target is not measured FPS; Update loop, not guaranteed rendering");
}

// Runtime-only Astra timing: changing a project setting on disk is unnecessary.
// Restore idempotently on both normal/failed exit and runner destruction.
void ConfigureAstraTiming(string[] args)
{
    int dtIndex = Array.IndexOf(args, "-astra-fixed-dt");
    int shortIndex = Array.IndexOf(args, "-astra-short");
    if ((dtIndex >= 0 || shortIndex >= 0) && !astraRun)
        throw new Exception("-astra-fixed-dt and -astra-short require -astra-vehicle");
    if (dtIndex != Array.LastIndexOf(args, "-astra-fixed-dt") || shortIndex != Array.LastIndexOf(args, "-astra-short"))
        throw new Exception("duplicate Astra timing option");
    if (shortIndex >= 0 && (astraNitro || Array.IndexOf(args, "-astra-accel-only") >= 0))
        throw new Exception("-astra-short cannot be combined with acceleration-only or nitro runs");
    if (dtIndex >= 0)
    {
        if (dtIndex + 1 >= args.Length ||
            !float.TryParse(args[dtIndex + 1], NumberStyles.Float, C, out float parsed) ||
            float.IsNaN(parsed) || float.IsInfinity(parsed) || parsed <= 0f)
            throw new Exception("-astra-fixed-dt requires 0.01, 0.02 or 0.033333333 seconds");
        float[] allowed = { .01f, .02f, .033333333f };
        int match = Array.FindIndex(allowed, value => Mathf.Abs(parsed - value) <= .00000001f);
        if (match < 0)
            throw new Exception("-astra-fixed-dt requires 0.01, 0.02 or 0.033333333 seconds");
        requestedAstraFixedDt = allowed[match];
        originalAstraFixedDt = Time.fixedDeltaTime;
        astraFixedDtChanged = true;
        Time.fixedDeltaTime = requestedAstraFixedDt;
        if (Mathf.Abs(Time.fixedDeltaTime - requestedAstraFixedDt) > .0000001f)
            throw new Exception("requested fixedDeltaTime was not applied");
    }
    int scaleIndex = Array.IndexOf(args, "-astra-time-scale");
    if (scaleIndex >= 0)
    {
        if (!astraRun || scaleIndex != Array.LastIndexOf(args, "-astra-time-scale") || scaleIndex + 1 >= args.Length ||
            !int.TryParse(args[scaleIndex + 1], out int scale) || (scale != 1 && scale != 4))
            throw new Exception("-astra-time-scale requires 1 or 4 and Astra isolated physics input");
        originalAstraTimeScale=Time.timeScale; astraTimeScaleChanged=true; Time.timeScale=scale;
        Debug.Log("ASTRA SCRIPTED DRIVER RATE timeScale="+scale+"; fixed-step commands and unchanged fixedDeltaTime; not a rendering or human-input test");
    }
    if (shortIndex >= 0) scenarioLimit = 3; // acceleration, braking, lane change
    if (astraRun)
        Debug.Log("ASTRA TIMING fixedDtActual=" + Time.fixedDeltaTime.ToString("R", C) +
            " fixedDtRequested=" + (astraFixedDtChanged ? requestedAstraFixedDt.ToString("R", C) : "unchanged") +
            " maxDt=" + Time.maximumDeltaTime.ToString("R", C) +
            " timeScale=" + Time.timeScale.ToString("R", C) +
            " scenarios=" + scenarioLimit + "; runtime only; physics-step comparison, not FPS");
}

// Run one existing Astra scenario with the normal fresh setup and unchanged
// inputs, avoiding state carried from preceding scenarios in comparisons.
void ConfigureAstraScenarioSelection(string[] args)
{
    int index = Array.IndexOf(args, "-astra-only");
    if (index < 0) return;
    if (!astraRun) throw new Exception("-astra-only requires -astra-vehicle");
    if (index != Array.LastIndexOf(args, "-astra-only")) throw new Exception("duplicate -astra-only option");
    if (astraNitro || Array.IndexOf(args, "-astra-short") >= 0 ||
        Array.IndexOf(args, "-astra-accel-only") >= 0 || Array.IndexOf(args, "-f82-diag-fps") >= 0)
        throw new Exception("-astra-only cannot be combined with nitro, short, acceleration-only or FPS modes");
    if (index + 1 >= args.Length || string.IsNullOrEmpty(args[index + 1]) || args[index + 1].StartsWith("-", StringComparison.Ordinal))
        throw new Exception("-astra-only requires an existing scenario name");
    string name = args[index + 1];
    int selected = Array.IndexOf(names, name);
    if (selected < 0) throw new Exception("unknown Astra scenario: " + name);
    scenario = selected;
    scenarioLimit = selected + 1;
    Debug.Log("ASTRA SCENARIO SELECT name=" + name + " index=" + selected +
        " fixedDtActual=" + Time.fixedDeltaTime.ToString("R", C) +
        "; single existing scenario with fresh setup");
}
void RestoreAstraTiming()
{
    if (astraTimeScaleChanged) { Time.timeScale=originalAstraTimeScale; astraTimeScaleChanged=false; }
    if (!astraFixedDtChanged) return;
    Time.fixedDeltaTime = originalAstraFixedDt;
    astraFixedDtChanged = false;
    Debug.Log("ASTRA TIMING RESTORED fixedDtActual=" + Time.fixedDeltaTime.ToString("R", C));
}
void StartFrameSegment(string segment)
{
    if (fpsTarget == 0) return;
    EndFrameSegment();
    fpsSegment = segment;
    frameIntervalsMs.Clear();
    previousFrameTime = -1;
    phaseWallStart = System.Diagnostics.Stopwatch.GetTimestamp() /
        (double)System.Diagnostics.Stopwatch.Frequency;
}

void Update()
{
    if (done || fpsTarget == 0 || phase == 0 || fpsSegment.Length == 0) return;
    if (QualitySettings.vSyncCount != 0 || Application.targetFrameRate != fpsTarget ||
        !Mathf.Approximately(Time.fixedDeltaTime, initialFixedDt) ||
        !Mathf.Approximately(Time.maximumDeltaTime, initialMaximumDt) ||
        !Mathf.Approximately(Time.timeScale, initialTimeScale))
    { Finish(false, "FPS comparison invalid: timing settings changed"); return; }
    double now = System.Diagnostics.Stopwatch.GetTimestamp() /
        (double)System.Diagnostics.Stopwatch.Frequency;
    if (previousFrameTime >= 0 && now > previousFrameTime)
    {
        double ms = (now - previousFrameTime) * 1000.0;
        frameIntervalsMs.Add(ms);
        fpsCsv.WriteLine(string.Join(",", names[scenario], fpsSegment,
            ms.ToString("F4", C), (now - phaseWallStart).ToString("F4", C),
            fpsTarget.ToString(C)));
    }
    previousFrameTime = now;
}

void EndFrameSegment()
{
    if (fpsTarget == 0 || fpsSegment.Length == 0) return;
    int count = frameIntervalsMs.Count;
    if (count == 0)
        Debug.LogWarning("F82 FPS NO SAMPLES scenario=" + names[scenario] + " segment=" + fpsSegment);
    else
    {
        double sumMs = 0;
        foreach (double value in frameIntervalsMs) sumMs += value;
        frameIntervalsMs.Sort();
        int p95 = Math.Max(0, Math.Min(count - 1, (int)Math.Ceiling(count * .95) - 1));
        int p99 = Math.Max(0, Math.Min(count - 1, (int)Math.Ceiling(count * .99) - 1));
        double measuredFps = count * 1000.0 / sumMs;
        Debug.Log("F82 FPS OBSERVED scenario=" + names[scenario] + " segment=" + fpsSegment +
            " target=" + fpsTarget + " samples=" + count +
            " meanFps=" + measuredFps.ToString("F2", C) +
            " meanFrameMs=" + (sumMs / count).ToString("F3", C) +
            " p95FrameMs=" + frameIntervalsMs[p95].ToString("F3", C) +
            " p99FrameMs=" + frameIntervalsMs[p99].ToString("F3", C) +
            " maxFrameMs=" + frameIntervalsMs[count - 1].ToString("F3", C) +
            "; Update timing, inspect individual intervals");
    }
    fpsSegment = "";
    previousFrameTime = -1;
    frameIntervalsMs.Clear();
}

void CloseFpsMode()
{
    if (fpsTarget != 0) EndFrameSegment();
    if (fpsCsv != null) { fpsCsv.Flush(); fpsCsv.Dispose(); fpsCsv = null; }
    if (fpsSettingsChanged)
    {
        QualitySettings.vSyncCount = originalVsync;
        Application.targetFrameRate = originalFrameTarget;
        fpsSettingsChanged = false;
    }
    fpsTarget = 0;
}

    void LateUpdate() { ApplyDriverCommands(); }
    void ApplyDriverCommands(){if(done||car==null)return;throttle.SetValue(car,gas);steering.SetValue(car,turn);brake.SetValue(car,braking);handbrake.SetValue(car,scriptedHandbrake);}
    void WriteTelemetry(float t,float acceleration,bool held)
    {
        float stock=(float)stockTorque.Invoke(car,new object[]{car.EngineRpm});
        Vector3 localVelocity=body.transform.InverseTransformDirection(body.linearVelocity);
        Vector3 gravityForce=body.useGravity?Physics.gravity*body.mass:Vector3.zero;
        float slipAngle=Mathf.Atan2(localVelocity.x,Mathf.Max(.1f,Mathf.Abs(localVelocity.z)))*Mathf.Rad2Deg;
        for(int i=0;i<car.wheels.Length;i++)
        {
            var w=car.wheels[i];if(w==null||w.collider==null)continue; WheelCollider wc=w.collider;
            bool hit=wc.GetGroundHit(out WheelHit h);wc.GetWorldPose(out Vector3 pos,out _);
            float travel=Vector3.Dot(wc.transform.TransformPoint(wc.center)-pos,wc.transform.up);
            bool absCandidate=car.absEnabled&&car.BrakeInput&&car.SpeedKmh>8f&&hit&&Mathf.Abs(h.forwardSlip)>.22f;
            string surface=!hit||h.collider==null?"none":bump!=null&&h.collider.gameObject==bump?"bump":pad!=null&&h.collider.gameObject==pad?"pad":h.collider.name.IndexOf("road",StringComparison.OrdinalIgnoreCase)>=0?"world_road":"other";
            csv.WriteLine(string.Join(",",new[]{names[scenario],phase.ToString(C),Format(t),Format(car.ThrottleInput),car.BrakeInput?"1":"0",Format(body.position.x),Format(body.position.y),Format(body.position.z),Format(Vector3.Dot(body.angularVelocity,car.transform.up)),Format(car.SpeedKmh),Format(acceleration),car.GearLabel,Format(car.EngineRpm),Format(stock),Format(turn),Format(car.SteeringAngle),Format(Mathf.DeltaAngle(0,body.rotation.eulerAngles.x)),Format(body.rotation.eulerAngles.y),Format(Mathf.DeltaAngle(0,body.rotation.eulerAngles.z)),Format(assist.TcsIntervention),Format(assist.EspIntervention),car.absEnabled?"1":"0",absCandidate?"1":"0",i.ToString(C),w.driven?"1":"0",hit?"1":"0",hit&&h.collider!=null&&h.collider.name.IndexOf("road",StringComparison.OrdinalIgnoreCase)>=0?"1":"0",surface,Format(body.linearVelocity.y),Format(hit?h.forwardSlip:0),Format(hit?h.sidewaysSlip:0),Format(hit?h.force:0),Format(wc.motorTorque),Format(wc.brakeTorque),Format(wc.rpm),Format(travel),held?"1":"0",
                Format(Vector3.Angle(body.transform.up,Vector3.up)),Format(body.mass),
                Format(body.centerOfMass.x),Format(body.centerOfMass.y),Format(body.centerOfMass.z),
                Format(body.inertiaTensor.x),Format(body.inertiaTensor.y),Format(body.inertiaTensor.z),
                Format(body.inertiaTensorRotation.x),Format(body.inertiaTensorRotation.y),Format(body.inertiaTensorRotation.z),Format(body.inertiaTensorRotation.w),
                Format(gravityForce.x),Format(gravityForce.y),Format(gravityForce.z),
                Format(netForce.x),Format(netForce.y),Format(netForce.z),nitro!=null && nitro.IsBoosting?"1":"0",nitro!=null?Format(nitro.Charge01):"0",
                Format(localVelocity.z),Format(localVelocity.x),Format(slipAngle),car.HandbrakeInput?"1":"0",
                Format(car.CurrentEngineTorqueNm),Format(car.RegularPeakTorqueNm),Format(car.RegularPeakPowerKw),Format(car.EngineTuningStage),
                Format(chassisImpulse.x),Format(chassisImpulse.y),Format(chassisImpulse.z),chassisContactCount.ToString(C),Format(car.RegularTyreGripMultiplier)}));
        }
    }
    void Next(string note)
    {
        if(groundedSteps==0){Finish(false,"no valid grounded samples");return;}
        Debug.Log("F82 DIAG OBSERVED "+names[scenario]+" "+note+" maxLateral="+maxLateral.ToString("F2",C)+"m maxYaw="+maxYaw.ToString("F2",C)+"rad/s maxRoll="+maxRoll.ToString("F1",C)+"deg maxPitch="+maxPitch.ToString("F1",C)+"deg maxTilt="+maxTilt.ToString("F1",C)+"deg maxVerticalSpeed="+maxVerticalSpeed.ToString("F2",C)+"m/s roadSteps="+groundedSteps+"/"+totalSteps+" offRoadSteps="+offRoadSteps+" airborneWheelSteps="+airborneWheelSteps+" bumpContactWheelSteps="+bumpContactSteps+" maxChassisImpulseNs="+maxChassisImpulseNs.ToString("F3",C)+" maxChassisContactForceN="+maxChassisForceN.ToString("F2",C)+" maxChassisContactCount="+maxChassisContactCount+"; collision force=impulse/fixedDt, active samples only; scripted inputs, not keyboard/visual");
        EndFrameSegment();
        scenario++;BeginScenario();
    }
    float PadLength => longitudinalScenario != null ? 8000f : 1800f;
    float PadCenterZ => longitudinalScenario != null ? 3000f : 400f;
    float PadForwardLimit => PadCenterZ + PadLength * .5f - 400f;
    void CreatePad()
    {
        // Check an inflated 3-D box before adding a runtime-only dry test surface.
        // No world colliders are disabled or destroyed. Ignore triggers, but fail
        // closed on every solid collider already occupying the measurement volume.
        CheckPadClearance();
        pad=new GameObject("F82 TEMP ROAD PAD");pad.transform.position=new Vector3(0,PadHeight-.5f,PadCenterZ);
        pad.AddComponent<BoxCollider>().size=new Vector3(1000f,1f,PadLength);
        createdPadLength=PadLength;
        Physics.SyncTransforms();
        Debug.Log("F82 DIAG PAD runtime only; y=500m length="+PadLength.ToString("F0",C)+"m; solid-overlap check passed; world streamer retained");
    }
    void CheckPadClearance()
    {
        Vector3 center=new Vector3(0,PadHeight,PadCenterZ), halfCheck=new Vector3(505,10,PadLength*.5f+5f);
        foreach(Collider existing in Physics.OverlapBox(center,halfCheck,Quaternion.identity,~0,QueryTriggerInteraction.Ignore))
        {
            if(existing==null||!existing.enabled || existing.gameObject==pad || existing.gameObject==bump)continue;
            if(car!=null && existing.transform.IsChildOf(car.transform))continue;
            throw new InvalidOperationException("solid collider "+existing.name);
        }
    }
    void CreateBump()
    {
        if(pad==null)throw new InvalidOperationException("temporary pad absent");
        Vector3 forward=Vector3.ProjectOnPlane(body.transform.forward,Vector3.up).normalized;
        if(forward.sqrMagnitude<.99f)throw new InvalidOperationException("invalid vehicle heading");
        Vector3 center=body.position+forward*35f;center.y=PadHeight;
        // Check a generous region in the planned obstacle volume. The pad is
        // expected; any other existing solid collider makes the setup invalid.
        foreach(Collider existing in Physics.OverlapBox(center+Vector3.up*.5f,new Vector3(8f,2f,8f),Quaternion.identity,~0,QueryTriggerInteraction.Ignore))
            if(existing!=null&&existing.enabled&&existing.gameObject!=pad)throw new InvalidOperationException("obstacle region occupied by "+existing.name);
        bump=new GameObject("F82 TEMP ROAD BUMP");bump.transform.position=center;bump.transform.rotation=Quaternion.LookRotation(forward,Vector3.up);
        const int n=32;var vertices=new Vector3[(n+1)*2];var tris=new int[n*6];
        for(int i=0;i<=n;i++)
        {
            float z=-4f+8f*i/n, y=.03f*(1f+Mathf.Cos(Mathf.PI*z/4f));
            vertices[2*i]=new Vector3(-5f,y,z);vertices[2*i+1]=new Vector3(5f,y,z);
        }
        for(int i=0;i<n;i++){int k=i*6;tris[k]=2*i;tris[k+1]=2*i+2;tris[k+2]=2*i+1;tris[k+3]=2*i+1;tris[k+4]=2*i+2;tris[k+5]=2*i+3;}
        bumpMesh=new Mesh();bumpMesh.vertices=vertices;bumpMesh.triangles=tris;bumpMesh.RecalculateBounds();bumpMesh.RecalculateNormals();
        bump.AddComponent<MeshCollider>().sharedMesh=bumpMesh;Physics.SyncTransforms();
        Debug.Log("F82 DIAG BUMP runtime only; smooth cosine height 0.06m, length 8m, width 10m; 35m ahead at placement");
    }
    void ConsumeChassisContacts()
    {
        chassisImpulse=Vector3.zero; chassisContactCount=0;
        if (chassisProbe == null) return;
        chassisProbe.Consume(out chassisImpulse, out chassisContactCount);
        if (done || phase == 0) return;
        float magnitude=chassisImpulse.magnitude;
        maxChassisImpulseNs=Mathf.Max(maxChassisImpulseNs,magnitude);
        maxChassisForceN=Mathf.Max(maxChassisForceN,magnitude/Mathf.Max(.000001f,Time.fixedDeltaTime));
        maxChassisContactCount=Mathf.Max(maxChassisContactCount,chassisContactCount);
    }
    void CleanupChassisProbe()
    {
        if (chassisProbe == null) return;
        chassisProbe.StopCollecting(); Destroy(chassisProbe); chassisProbe=null;
        chassisImpulse=Vector3.zero; chassisContactCount=0;
    }
    void RemoveBump(){if(bump!=null)Destroy(bump);if(bumpMesh!=null)Destroy(bumpMesh);bump=null;bumpMesh=null;}
    void Finish(bool pass,string detail){if(done)return;done=true;CleanupChassisProbe();RestoreAstraTiming();CloseFpsMode();if(csv!=null){csv.Flush();csv.Dispose();csv=null;}Debug.Log("F82 DIAG "+(pass?"COMPLETE ":"FAIL ")+detail+"; completion is not a handling acceptance");EditorApplication.Exit(pass?0:1);}
    void OnDestroy(){CleanupChassisProbe();RestoreAstraTiming();CloseFpsMode();RemoveBump();if(pad!=null)Destroy(pad);if(csv!=null){csv.Dispose();csv=null;}}
}

// Observer only, attached to the chassis Rigidbody's GameObject. Compound child
// collider contacts are delivered here by Unity; WheelCollider raycast contacts
// are not synthesized into collision impulses or counted a second time.
public sealed class F82ChassisCollisionProbe : MonoBehaviour
{
    private Vector3 pendingImpulse;
    private int pendingContacts;
    private bool collecting=true;
    private readonly HashSet<string> reportedPairs=new HashSet<string>();
    private void OnCollisionEnter(Collision collision) { Record(collision); }
    private void OnCollisionStay(Collision collision) { Record(collision); }
    private void Record(Collision collision)
    {
        if (!collecting || collision == null) return;
        // Collision.impulse already sums the pair's contact impulses; add once
        // per callback, not once per ContactPoint.
        pendingImpulse+=collision.impulse;
        pendingContacts+=collision.contactCount;
        for (int i=0;i<collision.contactCount;i++)
        {
            ContactPoint contact=collision.GetContact(i);
            Collider own=contact.thisCollider, other=contact.otherCollider;
            string pair=(own!=null?own.GetEntityId().ToString():"none")+":"+(other!=null?other.GetEntityId().ToString():"none");
            if (!reportedPairs.Add(pair)) continue;
            Debug.Log("F82 CHASSIS CONTACT own="+ColliderPath(own)+" other="+ColliderPath(other)+
                " ownOffset="+(own!=null?own.contactOffset:0f).ToString("F5",CultureInfo.InvariantCulture)+
                " otherOffset="+(other!=null?other.contactOffset:0f).ToString("F5",CultureInfo.InvariantCulture)+
                " separation="+contact.separation.ToString("F5",CultureInfo.InvariantCulture)+
                " normal="+contact.normal.ToString("F3")+"; first observed pair in this scenario, may include settling");
        }
    }
    private static string ColliderPath(Collider collider)
    {
        if (collider==null) return "none";
        Transform node=collider.transform;
        string path=node.name;
        while (node.parent!=null) { node=node.parent; path=node.name+"/"+path; }
        return path+"#"+collider.GetEntityId().ToString();
    }
    public void Consume(out Vector3 impulse, out int contactCount)
    {
        impulse=pendingImpulse; contactCount=pendingContacts;
        pendingImpulse=Vector3.zero; pendingContacts=0;
    }
    public void ResetScenario()
    {
        pendingImpulse=Vector3.zero; pendingContacts=0; reportedPairs.Clear();
    }
    public void StopCollecting() { collecting=false; ResetScenario(); }
}
#endif
