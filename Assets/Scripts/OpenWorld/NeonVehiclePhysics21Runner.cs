#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Invoked by NeonNitroAccelerationValidation.RunPhysics21, which checks and
// isolates preferences before loading the existing open-world scene.
[DefaultExecutionOrder(10000)]
public sealed class NeonVehiclePhysics21Runner : MonoBehaviour
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly List<string> ids = new List<string>();
    private PrototypeCarController car;
    private VehicleAssistSystem assist;
    private VehicleNitro nitro;
    private VehicleTuning tuning;
    private VillaVehicleSelection selection;
    private Rigidbody body;
    private MethodInfo applyModel, updateBoost;
    private FieldInfo throttle, steering, brake, handbrake, gear, reverse, manual, shift, drive, level, nitroId, charge, mustRelease;
    private enum Phase { Settle, Accelerate, Brake, Done }
    private Phase phase;
    private int vehicle, sample, sampleType, targetIndex, stopSteps, limiterSteps, tcsSteps;
    private readonly float[] targets = { 60f, 100f, 120f, 160f };
    private readonly float[] crossing = new float[4];
    private float started, phaseStarted, prevSpeed, prevTime, brakeDistance, brakeSpeed, maxBrakeSlip, slipSeconds, normalLoad, peakYaw, netForce;
    private Vector3 previousPosition;
    private bool brakeMeasuring, isBoost, brakeQuick, brake150;
    private bool powertrainComparison;
    private PrototypeCarController.HandlingMode comparisonMode = PrototypeCarController.HandlingMode.Sport;
    private float firstGearPeakRpm, firstGearMaxDrop;
    private float nextLaunchTelemetry, peakDrivenSlip, drivenSecondsOverPeak;
    private string previousGear;
    private readonly float[,] comparisonTimes = new float[4, 4];
    private double wallStart;
    private string Id => ids[vehicle];

    private void Start()
    {
        car = FindFirstObjectByType<PrototypeCarController>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        assist = car != null ? car.GetComponent<VehicleAssistSystem>() : null;
        nitro = car != null ? car.GetComponent<VehicleNitro>() : null;
        tuning = car != null ? car.GetComponent<VehicleTuning>() : null;
        selection = car != null ? car.GetComponent<VillaVehicleSelection>() : null;
        var inventory = FindFirstObjectByType<GarageVehicleCollection>();
        var type = typeof(PrototypeCarController);
        throttle=type.GetField("throttle",Private); steering=type.GetField("steering",Private); brake=type.GetField("braking",Private); handbrake=type.GetField("handbraking",Private);
        gear=type.GetField("displayGear",Private); reverse=type.GetField("displayReverse",Private); manual=type.GetField("manualTransmission",Private);
        shift=type.GetField("shiftTimeRemaining",Private); drive=type.GetField("driveInput",Private);
        level=typeof(VehicleTuning).GetField("vehicleNitroLevel",Private); nitroId=typeof(VehicleTuning).GetField("nitroVehicleId",Private);
        charge=typeof(VehicleNitro).GetField("charge",Private); mustRelease=typeof(VehicleNitro).GetField("mustRelease",Private);
        updateBoost=typeof(VehicleNitro).GetMethod("UpdateBoost",Private); applyModel=typeof(VillaVehicleSelection).GetMethod("ApplyModel",Private);
        var resourcePath=typeof(VillaVehicleSelection).GetMethod("ResourcePath",BindingFlags.Static|BindingFlags.NonPublic);
        if (car==null||body==null||assist==null||nitro==null||tuning==null||selection==null||inventory==null||throttle==null||steering==null||brake==null||handbrake==null||gear==null||reverse==null||manual==null||shift==null||drive==null||level==null||nitroId==null||charge==null||mustRelease==null||updateBoost==null||applyModel==null||resourcePath==null)
        { Finish(false,"scene component or test field unavailable"); return; }
        foreach (string id in inventory.OwnedVehicleIds)
            if (!string.IsNullOrEmpty(id) && !ids.Contains(id) && (id=="bmw" || Resources.Load<GameObject>((string)resourcePath.Invoke(null,new object[]{id}))!=null)) ids.Add(id);
        if(ids.Count==0) { Finish(false,"no selectable vehicles"); return; }
        Debug.Log("PHYSICS21 MATRIX INVENTORY: "+string.Join(",",ids));
        brakeQuick = SessionState.GetBool("NeonPhysics21.BrakeQuick", false);
        SessionState.SetBool("NeonPhysics21.BrakeQuick", false);
        brake150=SessionState.GetBool("NeonPhysics21.Brake150",false);
        SessionState.SetBool("NeonPhysics21.Brake150",false);
        powertrainComparison=SessionState.GetBool("NeonPowertrain.Comparison",false);
        SessionState.SetBool("NeonPowertrain.Comparison",false);
        string comparisonVehicle=SessionState.GetString("NeonPowertrain.Vehicle", "");
        SessionState.SetString("NeonPowertrain.Vehicle", "");
        string modeName=SessionState.GetString("NeonPowertrain.Mode", "Sport");
        SessionState.SetString("NeonPowertrain.Mode", "");
        if(powertrainComparison && !Enum.TryParse(modeName, out comparisonMode)) { Finish(false,"unknown comparison handling mode"); return; }
        if(powertrainComparison && !string.IsNullOrEmpty(comparisonVehicle)) ids.RemoveAll(id=>id!=comparisonVehicle);
        if(ids.Count==0) { Finish(false,"requested comparison vehicle is not available"); return; }
        if (brakeQuick) { ids.RemoveRange(1, ids.Count-1); sampleType=1; }
        if (brake150) sampleType=2;
        nitro.enabled=false; nitro.levelOneDuration=120f; Time.timeScale=4f; wallStart=Time.realtimeSinceStartupAsDouble;
        BeginRun();
    }

    private void BeginRun()
    {
        if (!(bool)applyModel.Invoke(selection,new object[]{Id})) { Finish(false,"select failed: "+Id); return; }
        body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero;
        body.position=new Vector3(0f,.8f,200f); body.rotation=Quaternion.identity; Physics.SyncTransforms();
        car.EngineRunning=true; car.ClearDriverInput(); car.SetHandlingMode(powertrainComparison?comparisonMode:PrototypeCarController.HandlingMode.Sport);
        gear.SetValue(car,1); reverse.SetValue(car,false); manual.SetValue(car,false); shift.SetValue(car,0f); drive.SetValue(car,0f);
        assist.SetMode(VehicleAssistSystem.DriveMode.Normal);
        var factors=(Dictionary<WheelCollider,float>)typeof(VehicleAssistSystem).GetField("tractionFactors",Private).GetValue(assist);
        foreach(var w in car.wheels) if(w!=null&&w.collider!=null&&factors.ContainsKey(w.collider)) factors[w.collider]=1f;
        nitroId.SetValue(tuning,Id); level.SetValue(tuning,powertrainComparison?0:1); charge.SetValue(nitro,1f); mustRelease.SetValue(nitro,false);
        isBoost=sampleType==0 && sample>=2;
        car.absEnabled=sampleType==0 || sample<2;
        targetIndex=stopSteps=limiterSteps=tcsSteps=0; brakeDistance=brakeSpeed=maxBrakeSlip=slipSeconds=normalLoad=peakYaw=netForce=0f;
        firstGearPeakRpm=firstGearMaxDrop=0f; previousGear="1";
        nextLaunchTelemetry=peakDrivenSlip=drivenSecondsOverPeak=0f;
        brakeMeasuring=false; previousPosition=body.position; phase=Phase.Settle; phaseStarted=Time.fixedTime;
    }

    private void FixedUpdate()
    {
        if(phase==Phase.Done || car==null) return;
        float speed=car.SpeedKmh, now=Time.fixedTime;
        if (Time.realtimeSinceStartupAsDouble-wallStart>600 || body.position.y < -3f) { Finish(false,"timeout or vehicle fell: "+Id+" "+phase); return; }
        updateBoost.Invoke(nitro,new object[]{phase==Phase.Accelerate && isBoost,Time.fixedDeltaTime});
        if(powertrainComparison && phase==Phase.Accelerate && now-started>.2f &&
            ((!isBoost && nitro.IsBoosting) || (isBoost && nitro.Charge01>.01f && !nitro.IsBoosting)))
        { Finish(false,$"unexpected nitro state id={Id} boost={isBoost} charge={nitro.Charge01:F2} active={nitro.IsBoosting}"); return; }
        if(phase==Phase.Settle)
        {
            if(now-phaseStarted<3f) return;
            int grounded=0;
            foreach(var w in car.wheels) if(w!=null&&w.collider!=null&&w.collider.GetGroundHit(out WheelHit h)&&h.collider!=null&&h.collider.name.IndexOf("road",StringComparison.OrdinalIgnoreCase)>=0) grounded++;
            if(speed>.5f||grounded<4) { Finish(false,$"unsettled start id={Id} speed={speed:F2} roadWheels={grounded}"); return; }
            var p=car.CurrentVehicleProfile;
            Debug.Log($"PHYSICS21 PROFILE id={Id} mass={body.mass:F0}kg wb={car.Wheelbase:F3} frontTrack={p.frontTrack:F3} rearTrack={p.rearTrack:F3} radius={p.wheelRadius:F3} COM={body.centerOfMass} springFront={p.frontSpring:F2} springRear={p.rearSpring:F2} gripFront={p.frontGrip:F2} gripRear={p.rearGrip:F2} brakeBias={car.frontBrakeBias:F2}");
            phase=Phase.Accelerate; started=now; prevTime=now; prevSpeed=speed; return;
        }
        if(phase==Phase.Accelerate)
        {
            if (powertrainComparison && speed >= 3f && speed <= 60f)
            {
                bool logSample = sample == 0 && now >= nextLaunchTelemetry;
                if (logSample) nextLaunchTelemetry = now + .25f;
                for (int i = 0; i < car.wheels.Length; i++)
                {
                    var w = car.wheels[i];
                    if (w == null || !w.driven || w.collider == null) continue;
                    bool grounded = w.collider.GetGroundHit(out WheelHit h);
                    if (grounded)
                    {
                        float slip = Mathf.Abs(h.forwardSlip);
                        peakDrivenSlip = Mathf.Max(peakDrivenSlip, slip);
                        if (slip > w.collider.forwardFriction.extremumSlip) drivenSecondsOverPeak += Time.fixedDeltaTime;
                    }
                    if (logSample) Debug.Log($"LAUNCH TELEMETRY id={Id} t={now-started:F2}s speed={speed:F1} gear={car.GearLabel} rpm={car.EngineRpm:F0} wheel={i} grounded={grounded} slip={(grounded?h.forwardSlip:0f):F3} load={(grounded?h.force:0f):F0}N sprung={w.collider.sprungMass:F1}kg torque={w.collider.motorTorque:F0}Nm wheelRpm={w.collider.rpm:F0} peakSlip={w.collider.forwardFriction.extremumSlip:F2} tcs={assist.TcsIntervention:F2}");
                }
            }
            if(car.IsRevLimiterActive) limiterSteps++; if(assist.TcsActive) tcsSteps++;
            if(powertrainComparison)
            {
                if(car.GearLabel=="1" && speed>=3f && speed<=30f)
                {
                    firstGearPeakRpm=Mathf.Max(firstGearPeakRpm,car.EngineRpm);
                    firstGearMaxDrop=Mathf.Max(firstGearMaxDrop,firstGearPeakRpm-car.EngineRpm);
                }
                if(car.GearLabel!=previousGear)
                {
                    Debug.Log($"POWERTRAIN SHIFT id={Id} nitro={isBoost} speed={speed:F1} gear={previousGear}->{car.GearLabel} rpm={car.EngineRpm:F0} shiftRemaining={(float)shift.GetValue(car):F3}");
                    previousGear=car.GearLabel;
                }
            }
            netForce+=body.mass*(speed-prevSpeed)/3.6f/Mathf.Max(.001f,now-prevTime);
            while(targetIndex<targets.Length && speed>=targets[targetIndex])
            {
                float f=Mathf.InverseLerp(prevSpeed,speed,targets[targetIndex]);
                crossing[targetIndex]=Mathf.Lerp(prevTime,now,f); targetIndex++;
            }
            prevSpeed=speed; prevTime=now;
            float stopAt=sampleType==0 ? 160f : sampleType==2 ? 150f : 100f;
            if(speed>=stopAt)
            {
                if(sampleType==0)
                    Debug.Log($"PHYSICS21 ACCEL id={Id} rep={sample%2+1} nitro={isBoost} 0to100={crossing[1]-started:F2}s 60to120={crossing[2]-crossing[0]:F2}s 100to160={crossing[3]-crossing[1]:F2}s limiterSteps={limiterSteps} tcsSteps={tcsSteps} finalRpm={car.EngineRpm:F0} finalGear={car.GearLabel}");
                if(powertrainComparison)
                {
                    Debug.Log($"LAUNCH SLIP id={Id} rep={sample%2+1} nitro={isBoost} speedRange=3-60 peakDrivenSlip={peakDrivenSlip:F3} drivenWheelSecondsOverPeak={drivenSecondsOverPeak:F2}");
                    comparisonTimes[sample,0]=crossing[1]-started;
                    comparisonTimes[sample,1]=crossing[2]-crossing[0];
                    comparisonTimes[sample,2]=crossing[3]-crossing[1];
                    comparisonTimes[sample,3]=crossing[0]-started;
                    Debug.Log($"POWERTRAIN SAMPLE id={Id} rep={sample%2+1} nitro={isBoost} launchMaxRpmDrop={firstGearMaxDrop:F0} remainingCharge={nitro.Charge01:F2} limiterSteps={limiterSteps} tcsSteps={tcsSteps}");
                    NextRun(); return;
                }
                phase=Phase.Brake; phaseStarted=now; previousPosition=body.position;
                if(sampleType!=0) { brakeMeasuring=true; brakeSpeed=speed; }
            }
            else if(now-started>75f || Math.Abs(body.position.x)>12f) { Finish(false,$"acceleration failed id={Id} speed={speed:F1} position={body.position}"); return; }
            return;
        }
        if(phase==Phase.Brake)
        {
            if(!brakeMeasuring && speed<=150f) { brakeMeasuring=true; brakeSpeed=speed; previousPosition=body.position; }
            if(brakeMeasuring)
            {
                brakeDistance+=Vector3.ProjectOnPlane(body.position-previousPosition,Vector3.up).magnitude; previousPosition=body.position;
                peakYaw=Mathf.Max(peakYaw,Mathf.Abs(Vector3.Dot(body.angularVelocity,car.transform.up)));
                foreach(var w in car.wheels) if(w!=null&&w.collider!=null&&w.collider.GetGroundHit(out WheelHit h))
                {
                    float slip=Mathf.Abs(h.forwardSlip); maxBrakeSlip=Mathf.Max(maxBrakeSlip,slip); normalLoad+=h.force*Time.fixedDeltaTime;
                    if(speed>10f && slip>w.collider.forwardFriction.extremumSlip) slipSeconds+=Time.fixedDeltaTime;
                }
            }
            stopSteps=speed<.2f?stopSteps+1:0;
            if(stopSteps>=5)
            {
                Debug.Log($"PHYSICS21 BRAKE id={Id} rep={sample%2+1} start={brakeSpeed:F1}kmh stopBelow=0.2kmh abs={car.absEnabled} path={brakeDistance:F2}m maxSlip={maxBrakeSlip:F2} wheelSecondsOverPeakAbove10={slipSeconds:F2} normalLoadIntegral={normalLoad:F0}Ns maxYaw={peakYaw:F2}rad/s");
                NextRun();
            }
            else if(now-phaseStarted>25f) Finish(false,$"brake timeout id={Id} speed={speed:F1}");
        }
    }
    private void NextRun()
    {
        sample++;
        if(sample>=4)
        {
            if(powertrainComparison)
            {
                float a=(comparisonTimes[0,0]+comparisonTimes[1,0])*.5f, b=(comparisonTimes[2,0]+comparisonTimes[3,0])*.5f;
                float c=(comparisonTimes[0,1]+comparisonTimes[1,1])*.5f, d=(comparisonTimes[2,1]+comparisonTimes[3,1])*.5f;
                float e=(comparisonTimes[0,2]+comparisonTimes[1,2])*.5f, f=(comparisonTimes[2,2]+comparisonTimes[3,2])*.5f;
                float g=(comparisonTimes[0,3]+comparisonTimes[1,3])*.5f, h=(comparisonTimes[2,3]+comparisonTimes[3,3])*.5f;
                Debug.Log($"POWERTRAIN COMPARISON id={Id} mode={comparisonMode} 0to60={g:F2}/{h:F2}s 0to100={a:F2}/{b:F2}s 60to120={c:F2}/{d:F2}s 100to160={e:F2}/{f:F2}s stockNitroDuration={nitro.standardDuration:F1}s (without/with)");
                sample=0; vehicle++;
                if(vehicle>=ids.Count) { Finish(true,"stock nitro and launch comparison completed"); return; }
                BeginRun(); return;
            }
            sample=0;
            if(brake150) vehicle++;
            else { sampleType++; if(sampleType>=2) { sampleType=0; vehicle++; } }
        }
        if(vehicle>=ids.Count) { Finish(true,brake150?"repeated 150 km/h braking with and without ABS completed":"repeated acceleration/nitro and 100/150 braking matrix completed"); return; }
        BeginRun();
    }
    private void LateUpdate()
    {
        if(phase==Phase.Done||car==null) return;
        bool gas=phase==Phase.Accelerate, braking=phase==Phase.Settle||phase==Phase.Brake;
        float heading=Mathf.DeltaAngle(0f,body.rotation.eulerAngles.y);
        float turn=Mathf.Clamp(-.035f*body.position.x-.012f*heading-.015f*body.linearVelocity.x,-.35f,.35f);
        throttle.SetValue(car,gas?1f:0f); steering.SetValue(car,turn); brake.SetValue(car,braking); handbrake.SetValue(car,false);
    }
    private void Finish(bool pass,string detail)
    {
        if(phase==Phase.Done) return; phase=Phase.Done;
        if(pass) Debug.Log("PHYSICS21 MATRIX PASS: "+detail); else Debug.LogError("PHYSICS21 MATRIX FAIL: "+detail);
        EditorApplication.Exit(pass?0:1);
    }
}
#endif
