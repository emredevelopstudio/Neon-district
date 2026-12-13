#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Scripted observations in the original scene under the isolated test harness.
[DefaultExecutionOrder(10000)]
public sealed class NeonVehicleManeuver21Runner : MonoBehaviour
{
    private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    private sealed class Job { public string id,kind; public float target; public bool off,handbrake,abs; public PrototypeCarController.HandlingMode mode; }
    private readonly List<Job> jobs=new List<Job>();
    private int index, settledWheels, offRoadFrames;
    private PrototypeCarController car;
    private Rigidbody body;
    private VehicleAssistSystem assist;
    private VehicleNitro nitro;
    private VehicleTuning tuning;
    private VillaVehicleSelection selection;
    private MethodInfo applyModel, updateBoost;
    private FieldInfo throttle, steering, brake, handbrake, gear, reverse, manual, shift, drive, level, nitroId, charge, mustRelease;
    private enum Phase { Settle, Approach, Maneuver, Recovery, Done }
    private Phase phase;
    private float started, maneuverStart, initialX, maxSide, maxForward, maxYaw, maxAngle, maxSpeed, maxRoll, startBrakeSpeed, brakePath, prevSpeed;
    private Vector3 previousPosition;
    private bool startedBrake, targetReached, lostRoad, initialVisualLogged, gentle, roadOnly;
    private double wallStart;
    private Job Current => jobs[index];

    private void Start()
    {
        car=FindFirstObjectByType<PrototypeCarController>(); body=car!=null?car.GetComponent<Rigidbody>():null;
        assist=car!=null?car.GetComponent<VehicleAssistSystem>():null; nitro=car!=null?car.GetComponent<VehicleNitro>():null;
        tuning=car!=null?car.GetComponent<VehicleTuning>():null; selection=car!=null?car.GetComponent<VillaVehicleSelection>():null;
        var collection=FindFirstObjectByType<GarageVehicleCollection>(); var t=typeof(PrototypeCarController);
        throttle=t.GetField("throttle",Private); steering=t.GetField("steering",Private); brake=t.GetField("braking",Private); handbrake=t.GetField("handbraking",Private);
        gear=t.GetField("displayGear",Private); reverse=t.GetField("displayReverse",Private); manual=t.GetField("manualTransmission",Private); shift=t.GetField("shiftTimeRemaining",Private); drive=t.GetField("driveInput",Private);
        level=typeof(VehicleTuning).GetField("vehicleNitroLevel",Private); nitroId=typeof(VehicleTuning).GetField("nitroVehicleId",Private);
        charge=typeof(VehicleNitro).GetField("charge",Private); mustRelease=typeof(VehicleNitro).GetField("mustRelease",Private);
        applyModel=typeof(VillaVehicleSelection).GetMethod("ApplyModel",Private); updateBoost=typeof(VehicleNitro).GetMethod("UpdateBoost",Private);
        var resourcePath=typeof(VillaVehicleSelection).GetMethod("ResourcePath",BindingFlags.Static|BindingFlags.NonPublic);
        if(car==null||body==null||assist==null||nitro==null||tuning==null||selection==null||collection==null||resourcePath==null||applyModel==null||updateBoost==null||throttle==null||steering==null||brake==null||handbrake==null||gear==null||reverse==null||manual==null||shift==null||drive==null||level==null||nitroId==null||charge==null||mustRelease==null)
        { Finish(false,"scene or input unavailable"); return; }
        var ids=new List<string>();
        foreach(string id in collection.OwnedVehicleIds)
            if(!string.IsNullOrEmpty(id)&&!ids.Contains(id)&&(id=="bmw"||Resources.Load<GameObject>((string)resourcePath.Invoke(null,new object[]{id}))!=null)) ids.Add(id);
        roadOnly=SessionState.GetBool("NeonPhysics22.RoadOnly",false);
        SessionState.SetBool("NeonPhysics22.RoadOnly",false);
        gentle=roadOnly || SessionState.GetBool("NeonPhysics21.Gentle",false);
        SessionState.SetBool("NeonPhysics21.Gentle",false);
        foreach(string id in ids)
        {
            if(roadOnly) foreach(float speed in new[]{100f,150f,200f}) jobs.Add(new Job{id=id,kind="lane",target=speed});
            else if(!gentle) foreach(float speed in new[]{100f,150f,200f,250f}) jobs.Add(new Job{id=id,kind="lane",target=speed});
            if(!roadOnly) foreach(float speed in new[]{55f,90f,135f}) foreach(bool off in new[]{false,true}) foreach(bool hb in new[]{false,true})
                jobs.Add(new Job{id=id,kind="drift",target=speed,off=off,handbrake=hb});
            foreach(bool abs in new[]{true,false}) jobs.Add(new Job{id=id,kind="cornerBrake",target=100f,abs=abs});
            if(!gentle && !roadOnly) foreach(var mode in new[]{PrototypeCarController.HandlingMode.Arcade,PrototypeCarController.HandlingMode.Simulation})
                jobs.Add(new Job{id=id,kind="modeNitro",target=120f,mode=mode});
        }
        if(jobs.Count==0){ Finish(false,"no selectable vehicles"); return; }
        Debug.Log("PHYSICS21 MANEUVERS INVENTORY: "+string.Join(",",ids)+" jobs="+jobs.Count);
        nitro.enabled=false; nitro.levelOneDuration=120f; Time.timeScale=4f; wallStart=Time.realtimeSinceStartupAsDouble;
        Begin();
    }
    private void Begin()
    {
        if(!(bool)applyModel.Invoke(selection,new object[]{Current.id})) { Finish(false,"model missing "+Current.id); return; }
        body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero; body.position=new Vector3(0f,.8f,200f); body.rotation=Quaternion.identity; Physics.SyncTransforms();
        car.ClearDriverInput(); car.EngineRunning=true; car.SetHandlingMode(Current.kind=="modeNitro"?Current.mode:PrototypeCarController.HandlingMode.Sport);
        gear.SetValue(car,1); reverse.SetValue(car,false); manual.SetValue(car,false); shift.SetValue(car,0f); drive.SetValue(car,0f);
        assist.SetMode(Current.off ? VehicleAssistSystem.DriveMode.Off : VehicleAssistSystem.DriveMode.Normal);
        var factors=(Dictionary<WheelCollider,float>)typeof(VehicleAssistSystem).GetField("tractionFactors",Private).GetValue(assist);
        foreach(var w in car.wheels) if(w!=null&&w.collider!=null&&factors.ContainsKey(w.collider)) factors[w.collider]=1f;
        nitroId.SetValue(tuning,Current.id); level.SetValue(tuning,1); charge.SetValue(nitro,1f); mustRelease.SetValue(nitro,false); car.absEnabled=Current.kind!="cornerBrake"||Current.abs;
        started=Time.fixedTime; phase=Phase.Settle; maxSide=maxForward=maxYaw=maxAngle=maxSpeed=maxRoll=brakePath=0f;
        startedBrake=targetReached=lostRoad=false; offRoadFrames=settledWheels=0; previousPosition=body.position;
        initialVisualLogged = index>0 && jobs[index-1].id==Current.id;
    }
    private void FixedUpdate()
    {
        if(phase==Phase.Done||car==null) return;
        float speed=car.SpeedKmh, now=Time.fixedTime;
        if(Time.realtimeSinceStartupAsDouble-wallStart>1000||body.position.y < -4f){Finish(false,"timeout or fell at job "+index);return;}
        updateBoost.Invoke(nitro,new object[]{Current.kind=="modeNitro"&&phase==Phase.Approach,Time.fixedDeltaTime});
        int onRoad=0;
        foreach(var w in car.wheels) if(w!=null&&w.collider!=null&&w.collider.GetGroundHit(out WheelHit h))
        {
            if(h.collider!=null && h.collider.name.IndexOf("road",StringComparison.OrdinalIgnoreCase)>=0) onRoad++;
            if(phase==Phase.Maneuver||phase==Phase.Recovery) { maxSide=Mathf.Max(maxSide,Mathf.Abs(h.sidewaysSlip)); maxForward=Mathf.Max(maxForward,Mathf.Abs(h.forwardSlip)); }
        }
        maxSpeed=Mathf.Max(maxSpeed,speed);
        maxYaw=Mathf.Max(maxYaw,Mathf.Abs(Vector3.Dot(body.angularVelocity,car.transform.up)));
        maxRoll=Mathf.Max(maxRoll,Mathf.Abs(Mathf.DeltaAngle(0f,body.rotation.eulerAngles.z)));
        if(speed>2f)
        {
            Vector3 local=car.transform.InverseTransformDirection(body.linearVelocity);
            maxAngle=Mathf.Max(maxAngle,Mathf.Abs(Mathf.Atan2(local.x,Mathf.Abs(local.z))*Mathf.Rad2Deg));
        }
        if(phase==Phase.Settle)
        {
            if(now-started<3f)return;
            if(speed>.5f||onRoad<4){ Finish(false,$"unsettled {Current.id}, speed={speed:F2}, road={onRoad}"); return; }
            if(!initialVisualLogged) LogVisualAlignment();
            phase=Phase.Approach; started=now; return;
        }
        if(phase==Phase.Approach)
        {
            if(speed>=Current.target)
            {
                targetReached=true; initialX=body.position.x; maneuverStart=now; phase=Phase.Maneuver; maxSide=maxForward=maxYaw=maxAngle=maxRoll=0f;
                if(Current.kind=="modeNitro") { LogAndNext("nitroActive="+nitro.IsBoosting); return; }
            }
            else if(now-started>90f || body.position.z>4700f || Mathf.Abs(body.position.x)>6f)
            { LogAndNext("targetNotReached"); return; }
            prevSpeed=speed; return;
        }
        if(onRoad<3 || Mathf.Abs(body.position.x)>6f) offRoadFrames++; else offRoadFrames=0;
        if(offRoadFrames>=3) lostRoad=true;
        if(phase==Phase.Maneuver)
        {
            float elapsed=now-maneuverStart;
            if(Current.kind=="lane" && elapsed>=3f) { LogAndNext("steeringTargetOffset=3.5m"); return; }
            if(Current.kind=="drift" && elapsed>=(gentle?.35f:.65f)) { phase=Phase.Recovery; maneuverStart=now; return; }
            if(Current.kind=="cornerBrake")
            {
                if(elapsed>=.5f && !startedBrake){ startedBrake=true; startBrakeSpeed=speed; previousPosition=body.position; }
                if(startedBrake)
                {
                    brakePath+=Vector3.ProjectOnPlane(body.position-previousPosition,Vector3.up).magnitude; previousPosition=body.position;
                    if(speed<.2f || elapsed>9f || lostRoad) { LogAndNext($"brakeStart={startBrakeSpeed:F1} stopSpeed={speed:F1} brakePath={brakePath:F2} abs={Current.abs}"); return; }
                }
            }
            if(lostRoad){LogAndNext("roadContactLost");return;}
        }
        else if(phase==Phase.Recovery && (now-maneuverStart>=2f || lostRoad)) { LogAndNext("throttleLiftAndCountersteer"); return; }
    }
    private void LateUpdate()
    {
        if(phase==Phase.Done||car==null)return;
        float heading=Mathf.DeltaAngle(0f,body.rotation.eulerAngles.y);
        float turn=Mathf.Clamp(-.035f*body.position.x-.012f*heading-.015f*body.linearVelocity.x,-.35f,.35f);
        bool gas=phase==Phase.Approach, braking=phase==Phase.Settle, hb=false;
        if(phase==Phase.Maneuver)
        {
            if(Current.kind=="lane") { gas=true; turn=Mathf.Clamp(.08f*(3.5f-(body.position.x-initialX))-.025f*heading-.04f*body.linearVelocity.x,-.35f,.35f); }
            if(Current.kind=="drift") { gas=!Current.handbrake; hb=Current.handbrake; turn=gentle?.25f:.50f; }
            if(Current.kind=="cornerBrake") { gas=!startedBrake; braking=startedBrake; turn=gentle?.02f:.10f; }
        }
        else if(phase==Phase.Recovery) { gas=false; turn=Mathf.Clamp(-Vector3.Dot(body.angularVelocity,car.transform.up)*1.5f,-1f,1f); }
        throttle.SetValue(car,gas?1f:0f); steering.SetValue(car,turn); brake.SetValue(car,braking); handbrake.SetValue(car,hb);
    }
    private void LogAndNext(string detail)
    {
        float yaw=Vector3.Dot(body.angularVelocity,car.transform.up);
        Debug.Log($"PHYSICS21 MANEUVER id={Current.id} kind={Current.kind} target={Current.target:F0} reached={targetReached} mode={car.CurrentHandlingMode} assists={(Current.off?"off":"normal")} handbrake={Current.handbrake} speed={car.SpeedKmh:F1} peakSpeed={maxSpeed:F1} lateral={body.position.x-initialX:F2} heading={Mathf.DeltaAngle(0f,body.rotation.eulerAngles.y):F1} yawNow={yaw:F2} yawPeak={maxYaw:F2} slipSidePeak={maxSide:F2} slipForwardPeak={maxForward:F2} slipAnglePeak={maxAngle:F1} rollPeak={maxRoll:F1} leftRoad={lostRoad} {detail}");
        if(++index>=jobs.Count){Finish(true,"scripted observations completed; review each road/target result");return;}
        Begin();
    }
    private void LogVisualAlignment()
    {
        Type kind=Current.id=="bmw"?typeof(BmwWheelVisuals):Current.id=="c63_coupe"?typeof(C63WheelVisuals):Current.id=="bmw_m4_f82"?typeof(F82VorsteinerVisuals):typeof(G82WheelVisuals);
        var component=car.GetComponentInChildren(kind,true);
        string listName=Current.id=="bmw"?"assemblies":"wheels", pivotName=Current.id=="bmw"?"steeringPivot":"steering";
        var field=kind.GetField(listName,Private); var entries=component!=null&&field!=null?field.GetValue(component) as IEnumerable:null;
        int count=0; float maxOffset=0f;
        if(entries!=null) foreach(var entry in entries)
        {
            Type entryType=entry.GetType(); var pivot=entryType.GetField(pivotName).GetValue(entry) as Transform;
            var wheel=entryType.GetField("collider").GetValue(entry) as WheelCollider;
            if(pivot==null||wheel==null)continue;
            wheel.GetWorldPose(out Vector3 wheelPosition,out _);
            Vector3 difference=car.transform.InverseTransformVector(pivot.position-wheelPosition);
            maxOffset=Mathf.Max(maxOffset,new Vector2(difference.x,difference.z).magnitude); count++;
        }
        Debug.Log($"PHYSICS21 VISUAL WHEELS id={Current.id} linked={count} maxHorizontalOffset={maxOffset:F3}m; geometry inspection only, not visual approval");
    }
    private void Finish(bool pass,string reason)
    {
        if(phase==Phase.Done)return; phase=Phase.Done;
        if(pass)Debug.Log("PHYSICS21 MANEUVERS COMPLETE: "+reason); else Debug.LogError("PHYSICS21 MANEUVERS FAIL: "+reason);
        EditorApplication.Exit(pass?0:1);
    }
}
#endif
