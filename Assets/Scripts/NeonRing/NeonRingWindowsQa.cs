using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>Opt-in release smoke test. Never installed in ordinary play and never persists a vehicle choice.</summary>
[DefaultExecutionOrder(11000)]
public sealed class NeonRingWindowsQa : MonoBehaviour
{
    const string Flag="-neon-ring-release-qa";
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    [Serializable] sealed class Result
    {
        public bool passed,diagnostic,ringReady,forestReady,resources,gps,gpsReturn,travelIds,sessions,entranceTeleport,gridDeparture,physicalGridDeparture,gridReset,blockedReset,blockedTimedReset,freeRoamReset,minimapRing,mapOpened,mapFocus;
        public string reason,vehicle,graphics,drivingImage,mapImage,focusedMapImage;
        public float distance,maxSpeed,maxLateral,elapsed;
        public int physicsSteps,groundedSteps,terrainClones,roadRays;
    }
    Result result=new Result();string output;double started;
    PrototypeCarController car;Rigidbody body;NeonWorldMap map;
    FieldInfo throttle,steering,braking,handbrake;
    bool driving,done;float lastStation;int airSteps;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),Flag)<0)return;
        var go=new GameObject("Neon Ring opt-in Windows smoke test");go.AddComponent<NeonRingWindowsQa>();
    }
    IEnumerator Start()
    {
        started=Time.realtimeSinceStartupAsDouble;
        Application.runInBackground=true;
        string[] args=Environment.GetCommandLineArgs();
        for(int i=0;i+1<args.Length;i++)if(args[i]=="-neon-ring-qa-output")output=args[i+1];
        if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)){Finish(false,"Supply absolute -neon-ring-qa-output");yield break;}
        output=Path.GetFullPath(output);Directory.CreateDirectory(output);
        result.graphics=SystemInfo.graphicsDeviceName+" / "+SystemInfo.graphicsDeviceType;
        yield return Guard(Run());
    }
    IEnumerator Guard(IEnumerator work)
    {
        try
        {
            while(!done)
            {
                Exception error=null;bool more=false;object next=null;
                try{more=work.MoveNext();if(more)next=work.Current;}catch(Exception e){error=e;}
                if(error!=null){Finish(false,error.ToString());yield break;}
                if(!more)yield break;yield return next;
            }
        }
        finally{(work as IDisposable)?.Dispose();}
    }
    IEnumerator Run()
    {
        Screen.SetResolution(1600,900,FullScreenMode.Windowed);
        yield return null;yield return null;
        result.diagnostic=NeonSaveSystem.IsDiagnosticRun;Require(result.diagnostic,"Save diagnostic guard inactive");
        car=FindFirstObjectByType<PrototypeCarController>();Require(car!=null,"No production vehicle");body=car.GetComponent<Rigidbody>();
        var pause=FindFirstObjectByType<NeonPauseMenu>();
        if(pause!=null&&NeonPauseMenu.IsPaused)typeof(NeonPauseMenu).GetMethod("Resume",Private).Invoke(pause,null);
        Time.timeScale=1f;
        var walker=car.GetComponent<GarageFirstPerson>();
        if(walker!=null&&walker.IsOnFoot)typeof(GarageFirstPerson).GetMethod("EnterCar",Private).Invoke(walker,null);
        var villa=car.GetComponent<VillaGarageTransition>();if(villa!=null&&villa.InVilla)Require(villa.LeaveVilla(),"Could not leave villa for diagnostic");
        var selection=car.GetComponent<VillaVehicleSelection>();Require(selection!=null,"Vehicle selector missing");
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private);
        Require(apply!=null,"Vehicle selector method missing");
        var parameters=apply.GetParameters();
        Require(parameters.Length>=2&&parameters[0].ParameterType==typeof(string)&&parameters[1].ParameterType==typeof(bool),"Vehicle selector signature changed");
        var selectionArgs=new object[parameters.Length];selectionArgs[0]="bmw_m4_f82";selectionArgs[1]=false;
        for(int i=2;i<parameters.Length;i++){Require(parameters[i].HasDefaultValue,"Vehicle selector parameter has no default");selectionArgs[i]=parameters[i].DefaultValue;}
        Require((bool)apply.Invoke(selection,selectionArgs),"F82 model unavailable");
        result.vehicle=selection.ActiveVehicleId;Require(result.vehicle=="bmw_m4_f82","Wrong vehicle");
        car.ResetDrivetrainForVehicleSelection();car.EngineRunning=true;car.ClearDriverInput();car.enabled=true;
        typeof(PrototypeCarController).GetField("manualTransmission",Private)?.SetValue(car,false);
        throttle=typeof(PrototypeCarController).GetField("throttle",Private);steering=typeof(PrototypeCarController).GetField("steering",Private);
        braking=typeof(PrototypeCarController).GetField("braking",Private);handbrake=typeof(PrototypeCarController).GetField("handbraking",Private);
        Require(throttle!=null&&steering!=null&&braking!=null&&handbrake!=null,"Production input interface changed");
        body.isKinematic=false;body.constraints=RigidbodyConstraints.FreezeAll;
        body.position=NeonRingCircuit.Point(250)+Vector3.up*.8f;body.rotation=Quaternion.LookRotation(NeonRingCircuit.Forward(250));
        body.linearVelocity=body.angularVelocity=Vector3.zero;body.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
        // Station 250 is over 400 m from the entrance destination, so no diagnostic discovery is triggered.
        while(NeonRingRuntime.Instance==null||!NeonRingRuntime.Instance.EnvironmentReady)yield return null;
        result.ringReady=true;var environment=NeonRingRuntime.Instance.Circuit.GetComponent<NeonRingEnvironment>();
        result.forestReady=environment!=null&&environment.ForestReady;Require(result.forestReady,"Forest did not complete");
        result.terrainClones=NeonRingTerrainCache.CloneCount;Require(result.terrainClones>0,"Terrain cache not used in player");
        var ground=Resources.Load<Shader>("NeonRing/GroundBlend");var template=Resources.Load<Material>("NeonRingForest/BillboardTemplate");
        result.resources=ground!=null&&ground.isSupported&&template!=null&&template.shader!=null&&template.shader.isSupported&&template.IsKeywordEnabled("_ALPHATEST_ON")&&template.enableInstancing;
        var fence=Resources.Load<Material>("NeonRing/FenceTemplate");var groundTemplate=Resources.Load<Material>("NeonRing/GroundTemplate");
        result.resources &= fence!=null&&fence.shader.isSupported&&fence.IsKeywordEnabled("_ALPHATEST_ON")&&groundTemplate!=null&&groundTemplate.shader==ground&&groundTemplate.IsKeywordEnabled("_METALLICSPECGLOSSMAP")&&groundTemplate.IsKeywordEnabled("_NORMALMAP");
        Require(result.resources,"Player shader or resource variant missing");
        for(int i=0;i<32;i++)foreach(float lateral in new[]{-5f,0f,5f})
        {
            Vector3 p=NeonRingCircuit.Surface(NeonRingCircuit.Length*i/32f,lateral);bool supported=false;
            foreach(var hit in Physics.RaycastAll(p+Vector3.up*.4f,Vector3.down,.8f,~0,QueryTriggerInteraction.Ignore))
                if(hit.collider.GetComponentInParent<NeonRingCircuit>()!=null&&Mathf.Abs(hit.point.y-p.y)<.05f)supported=true;
            Require(supported,"Road collider missing at sample "+i+" / "+lateral);result.roadRays++;
        }
        var gps=new NeonGpsRoute();Vector3 entrance=NeonRingCircuit.Entrance;
        result.gps=gps.Calculate(new Vector3(0,.8f,100),new Vector2(entrance.x,entrance.z))&&gps.Points.Count>2;
        Require(result.gps,"City-to-Ring GPS missing");
        // The published player must also route out from the elevated circuit,
        // through the physically supported pit turn, down to the city.
        Vector3 returnStart=NeonRingCircuit.Point(525f)+Vector3.up*.8f;Vector2 city=new Vector2(0f,100f);
        Require(gps.Calculate(returnStart,city)&&gps.Points.Count>2,"Ring-to-city return GPS missing");
        var pathField=typeof(NeonGpsRoute).GetField("path3D",Private);
        var returnPath=pathField?.GetValue(gps) as List<Vector3>;
        Require(returnPath!=null&&returnPath.Count==gps.Points.Count&&returnPath.Count>2,"Return route 2D/3D points missing or mismatched");
        Require(Mathf.Abs(returnPath[0].y-(returnStart.y-.8f))<1f,"Return route snapped from the elevated Ring onto the ground below");
        Require(Vector2.Distance(gps.Points[gps.Points.Count-1],city)<12.1f&&Mathf.Abs(returnPath[returnPath.Count-1].y-NeonOpenWorldRoads.RoadHeight)<1f,"Return route does not reach the city ground road");
        NeonEuropeanRoadNetwork.Lane exitTurn=null;
        foreach(var lane in NeonEuropeanRoadNetwork.Shared.Lanes)
            if(lane.Road.SourceId=="neon-ring:exit-turn"&&lane.Forward){exitTurn=lane;break;}
        Require(exitTurn!=null&&exitTurn.Points.Count>2,"Ring exit turn missing from the road network");
        Vector3 turnMiddle=exitTurn.Points[exitTurn.Points.Count/2];float nearestTurn=float.PositiveInfinity;
        for(int i=0;i<returnPath.Count;i++)
        {
            Vector3 point=returnPath[i];Vector2 flat=new Vector2(point.x,point.z);
            Require(Vector2.Distance(flat,gps.Points[i])<.01f&&!float.IsNaN(point.y)&&!float.IsInfinity(point.y),"Return route map points or height invalid");
            nearestTurn=Mathf.Min(nearestTurn,Vector3.Distance(point,turnMiddle));
        }
        Require(nearestTurn<.1f,"Ring return route skipped the physical pit exit turn: "+nearestTurn);
        result.gpsReturn=true;
        bool ring=false,ridge=false;foreach(var point in NeonFastTravelPoints.All){ring|=point.Id=="neon_ring";ridge|=point.Id=="raceway";}
        result.travelIds=ring&&ridge;Require(result.travelIds,"Separate track map destination IDs missing");
        map=FindFirstObjectByType<NeonWorldMap>();Require(map!=null,"World map missing");
        var session=car.GetComponent<NeonRingSession>();Require(session!=null,"Ring session missing");
        var update=typeof(NeonRingSession).GetMethod("Update",Private);var fixedUpdate=typeof(NeonRingSession).GetMethod("FixedUpdate",Private);
        Require(update!=null&&fixedUpdate!=null,"Ring input or timing interface changed");
        Vector3 previousPose=body.position;Quaternion previousRotation=body.rotation;
        body.constraints=RigidbodyConstraints.None;
        Vector3 approach=NeonRingCircuit.Entrance+Vector3.up*.8f;
        Vector3 entryForward=(NeonRingCircuit.AccessLine[1]-NeonRingCircuit.AccessLine[0]).normalized;
        body.position=approach;body.rotation=Quaternion.LookRotation(entryForward,Vector3.up);body.transform.SetPositionAndRotation(body.position,body.rotation);
        body.linearVelocity=entryForward*25f;Physics.SyncTransforms();
        var blocker=new GameObject("Neon Ring temporary blocked-start test");
        blocker.layer=2; // Ignore Raycast objects can still physically collide with vehicles.
        blocker.transform.position=NeonRingSession.StartPosition+Vector3.up*.2f;
        blocker.AddComponent<BoxCollider>().size=new Vector3(3f,2.4f,5f);Physics.SyncTransforms();
        try{Require(!session.OpenEntrance()&&!session.MenuOpen&&car.enabled&&Vector3.Distance(body.position,approach)<.02f,"Blocked start moved the car or opened selection");}
        finally{session.enabled=false;Destroy(blocker);}
        yield return null;session.enabled=true;
        body.position=approach;body.rotation=Quaternion.LookRotation(entryForward,Vector3.up);body.transform.SetPositionAndRotation(body.position,body.rotation);
        body.linearVelocity=-entryForward*25f;body.angularVelocity=Vector3.up;Physics.SyncTransforms();
        Require(car.SpeedKmh>=89f,"Entrance speed setup failed");
        update.Invoke(session,null);
        Require(!session.MenuOpen&&Vector3.Distance(body.position,approach)<.02f,"Leaving the entrance incorrectly triggered a teleport");
        body.linearVelocity=entryForward*25f;update.Invoke(session,null);
        Require(session.MenuOpen&&!car.enabled,"Driving into the entrance did not open the selection");
        Require(Vector3.Distance(body.position,NeonRingSession.StartPosition)<.02f&&Quaternion.Angle(body.rotation,NeonRingSession.StartRotation)<.1f,"Entrance did not move the vehicle to the directed start");
        Require(body.linearVelocity.sqrMagnitude<.001f&&body.angularVelocity.sqrMagnitude<.001f,"Velocity was not stopped at the start");
        Require(Vector3.Dot(body.position-NeonRingCircuit.Start,NeonRingCircuit.Forward(0)) < -1f,"Start is not before the timing line");
        bool startGround=false;
        foreach(var hit in Physics.RaycastAll(body.position+Vector3.up*2f,Vector3.down,4f,~0,QueryTriggerInteraction.Ignore))
            if(hit.collider.GetComponentInParent<NeonRingCircuit>()!=null)startGround=true;
        Require(startGround,"No circuit collider supports the start position");
        foreach(var hit in Physics.OverlapBox(body.position+Vector3.up*.7f,new Vector3(.95f,.6f,1.8f),body.rotation,~0,QueryTriggerInteraction.Ignore))
            Require(hit.attachedRigidbody==body||hit.transform.IsChildOf(car.transform),"Unexpected obstacle at start: "+hit.name);
        Require(!session.OpenEntrance(),"An already open entrance reopened");
        Require(session.StartSession(false)&&session.SessionActive&&!session.IsTimed&&!session.MenuOpen&&car.enabled,"Free session unavailable after entrance");
        Require(Vector3.Distance(body.position,NeonRingSession.StartPosition)<.02f,"Free driving moved the vehicle away from the start");
        float gridDeadline=Time.realtimeSinceStartup+3f;
        while(Contacts()<3&&Time.realtimeSinceStartup<gridDeadline)yield return new WaitForFixedUpdate();
        Require(Contacts()>=3,"Vehicle did not settle on the start grid after choosing free driving");
        // Crossing the entrance again in an active session must not reopen or warp.
        typeof(NeonRingSession).GetField("nextMenuAllowed",Private).SetValue(session,0f);
        body.position=approach;body.transform.position=approach;body.linearVelocity=entryForward*25f;Physics.SyncTransforms();
        update.Invoke(session,null);
        Require(session.SessionActive&&!session.MenuOpen&&Vector3.Distance(body.position,approach)<.02f,"Active session re-triggered the entrance teleport");
        var resetBlocker=new GameObject("Neon Ring temporary blocked-reset test");resetBlocker.layer=2;
        resetBlocker.transform.position=NeonRingSession.StartPosition+Vector3.up*.2f;
        resetBlocker.AddComponent<BoxCollider>().size=new Vector3(3f,2.4f,5f);Physics.SyncTransforms();
        try
        {
            Vector3 speedBefore=body.linearVelocity;session.ResetToTrack();
            Require(session.SessionActive&&!session.IsTimed&&session.Timing==null&&Vector3.Distance(body.position,approach)<.02f&&Vector3.Distance(body.linearVelocity,speedBefore)<.02f,"Blocked free reset changed vehicle or session");
            result.blockedReset=true;
        }
        finally{session.enabled=false;body.constraints=RigidbodyConstraints.FreezeAll;Destroy(resetBlocker);}
        yield return null;body.constraints=RigidbodyConstraints.None;session.enabled=true;
        body.position=approach;body.transform.position=approach;body.linearVelocity=body.angularVelocity=Vector3.zero;Physics.SyncTransforms();
        session.ResetToTrack();
        Require(session.SessionActive&&!session.IsTimed&&session.Timing==null&&Vector3.Distance(body.position,NeonRingSession.StartPosition)<.02f&&Quaternion.Angle(body.rotation,NeonRingSession.StartRotation)<.1f&&body.linearVelocity.sqrMagnitude<.001f,"Free reset did not restore the stationary start grid");
        SetInputs(0,0,true);yield return null;
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();
        if(follow!=null&&follow.isActiveAndEnabled&&follow.target==body.transform)Require(Vector3.Distance(follow.transform.position,body.position)<40f,"Camera did not follow the grid reset");
        Require(session.StartSession(true)&&session.Timing!=null&&session.Timing.GateCount==168&&!session.Timing.Started,"Timed session unavailable or started while parked");
        var previousTime=typeof(NeonRingSession).GetField("previousTime",Private);
        SetInputs(.6f,0,false);
        Require(body.constraints==RigidbodyConstraints.FreezeAll && !session.Timing.Started,"Red did not hold the car and clock");
        yield return WaitForGreen(session);
        SetInputs(0,0,true);
        Require(session.Timing.NextCheckpoint==0&&session.Timing.LapsCompleted==0,"Green did not start the timer before the line");
        double sampleTime=NeonRaceClock.Now+5d,elapsedBeforeLine=session.Timing.CurrentLap(sampleTime);
        Vector3 gate=NeonRingCircuit.Start+Vector3.up*.8f,forward=NeonRingCircuit.Forward(0);
        typeof(NeonRingSession).GetField("previousPosition",Private).SetValue(session,gate-forward);
        previousTime.SetValue(session,NeonRaceClock.Now-.02);
        body.position=gate+forward;body.transform.position=body.position;Physics.SyncTransforms();fixedUpdate.Invoke(session,null);
        Require(session.Timing.Started&&session.Timing.NextCheckpoint==1&&session.Timing.LapsCompleted==0&&Math.Abs(session.Timing.CurrentLap(sampleTime)-elapsedBeforeLine)<.001,"First line crossing reset or completed the grid lap");
        result.gridDeparture=true;
        var timedBeforeReset=session.Timing;SetInputs(0,0,true);
        var timedBlocker=new GameObject("Neon Ring temporary blocked-timed-reset test");timedBlocker.layer=2;
        timedBlocker.transform.position=NeonRingSession.StartPosition+Vector3.up*.2f;
        timedBlocker.AddComponent<BoxCollider>().size=new Vector3(3f,2.4f,5f);Physics.SyncTransforms();
        try
        {
            Vector3 positionBefore=body.position,velocityBefore=body.linearVelocity;
            int checkpointBefore=timedBeforeReset.NextCheckpoint,lapsBefore=timedBeforeReset.LapsCompleted;
            bool validBefore=timedBeforeReset.LapValid;session.ResetToTrack();
            Require(session.SessionActive&&session.IsTimed&&session.Timing==timedBeforeReset&&timedBeforeReset.Started&&timedBeforeReset.LapValid==validBefore&&timedBeforeReset.NextCheckpoint==checkpointBefore&&timedBeforeReset.LapsCompleted==lapsBefore&&Vector3.Distance(body.position,positionBefore)<.02f&&Vector3.Distance(body.linearVelocity,velocityBefore)<.02f,"Blocked timed reset changed vehicle or current lap");
            result.blockedTimedReset=true;
        }
        finally{session.enabled=false;body.constraints=RigidbodyConstraints.FreezeAll;Destroy(timedBlocker);}
        yield return null;body.constraints=RigidbodyConstraints.None;session.enabled=true;Physics.SyncTransforms();
        SetInputs(0,0,true);session.ResetToTrack();
        Require(session.SessionActive&&session.IsTimed&&session.Timing==timedBeforeReset&&!session.Timing.Started&&session.Timing.LapValid&&session.Timing.LapsCompleted==0&&session.Timing.CurrentLap(NeonRaceClock.Now+1d)==0d,"Timed reset did not discard and rearm the interrupted attempt");
        Require(Vector3.Distance(body.position,NeonRingSession.StartPosition)<.02f&&Quaternion.Angle(body.rotation,NeonRingSession.StartRotation)<.1f&&body.linearVelocity.sqrMagnitude<.001f,"Timed reset did not return to the stationary start grid");
        yield return WaitForGreen(session);
        Require(session.Timing.NextCheckpoint==0&&session.Timing.LapsCompleted==0,"Timed reset did not restart at green");result.gridReset=true;
        body.linearVelocity=body.angularVelocity=Vector3.zero;
        Require(session.Leave(),"Unable to leave timed session");
        // Also start a fresh timed session and pull away using the production engine.
        SetInputs(0,0,true);body.position=NeonRingSession.StartPosition;body.rotation=NeonRingSession.StartRotation;
        body.transform.SetPositionAndRotation(body.position,body.rotation);body.linearVelocity=body.angularVelocity=Vector3.zero;Physics.SyncTransforms();
        yield return new WaitForFixedUpdate();
        float physicalSettleDeadline=Time.realtimeSinceStartup+4f;
        while(Contacts()<3&&Time.realtimeSinceStartup<physicalSettleDeadline){SetInputs(0,0,true);yield return null;}
        Require(Contacts()>=3,"F82 did not settle before physical grid departure");
        Require(session.StartSession(true)&&!session.Timing.Started,"Physical grid session did not start stationary");
        float physicalDeadline=Time.realtimeSinceStartup+8f;
        while(!session.Timing.Started&&Time.realtimeSinceStartup<physicalDeadline){SetInputs(.7f,0,false);yield return null;}
        SetInputs(0,0,true);
        Require(session.Timing.Started&&Vector3.Dot(body.position-NeonRingCircuit.Start,NeonRingCircuit.Forward(0))<0f,"Engine-driven departure did not start the clock before the line");
        physicalDeadline=Time.realtimeSinceStartup+8f;
        while(session.Timing.AwaitingStartLine && Time.realtimeSinceStartup<physicalDeadline)
        {SetInputs(.7f,0,false);yield return new WaitForFixedUpdate();}
        SetInputs(0,0,true);
        Require(!session.Timing.AwaitingStartLine && session.Timing.LapValid && session.Timing.LapsCompleted==0,
            "First real start-line crossing did not continue the green-started lap");
        result.physicalGridDeparture=true;body.linearVelocity=body.angularVelocity=Vector3.zero;
        Require(session.Leave(),"Unable to leave physical grid test");result.entranceTeleport=true;result.sessions=true;
        body.position=previousPose;body.rotation=previousRotation;body.transform.SetPositionAndRotation(previousPose,previousRotation);body.linearVelocity=body.angularVelocity=Vector3.zero;Physics.SyncTransforms();
        // Test the runtime policy without changing the persistent player preference.
        var minimapSetter=typeof(NeonGameSettings).GetProperty("MinimapEnabled",BindingFlags.Static|BindingFlags.Public)?.GetSetMethod(true);
        var minimapFrame=typeof(NeonWorldMap).GetField("minimapAreaFrame",BindingFlags.Static|BindingFlags.NonPublic);
        Require(minimapSetter!=null&&minimapFrame!=null,"Minimap policy interface changed");
        bool oldMinimap=NeonGameSettings.MinimapEnabled;
        try
        {
            minimapSetter.Invoke(null,new object[]{false});
            minimapFrame.SetValue(null,-1);Require(!session.SessionActive&&NeonWorldMap.MinimapVisibleFor(car),"Minimap missing on Ring surface without session");
            Vector3 under=NeonRingCircuit.Point(250f)-Vector3.up*8f;
            body.position=under;body.transform.position=under;Physics.SyncTransforms();minimapFrame.SetValue(null,-1);
            Require(!NeonWorldMap.MinimapVisibleFor(car),"Ring minimap appeared on road underneath");
            body.position=new Vector3(0f,.8f,0f);body.transform.position=body.position;Physics.SyncTransforms();minimapFrame.SetValue(null,-1);
            Require(!NeonWorldMap.MinimapVisibleFor(car),"Ring minimap appeared far outside the circuit");
            body.position=previousPose;body.rotation=previousRotation;body.transform.SetPositionAndRotation(previousPose,previousRotation);body.linearVelocity=body.angularVelocity=Vector3.zero;Physics.SyncTransforms();
            Require(session.StartSession(false)&&session.SessionActive,"Unable to start minimap session test");
            minimapFrame.SetValue(null,-1);Require(NeonWorldMap.MinimapVisibleFor(car),"Minimap missing during active Ring session");
            // In the same frame, a far-away position isolates the session override
            // from the ordinary Ring-surface proximity check.
            body.position=new Vector3(0f,.8f,0f);body.transform.position=body.position;Physics.SyncTransforms();minimapFrame.SetValue(null,-1);
            Require(NeonWorldMap.MinimapVisibleFor(car),"Active Ring session did not override disabled minimap");
            body.position=previousPose;body.rotation=previousRotation;body.transform.SetPositionAndRotation(previousPose,previousRotation);Physics.SyncTransforms();
            Require(session.Leave(),"Unable to leave minimap test session");result.minimapRing=true;
        }
        finally
        {
            if(session.SessionActive)session.Leave();
            minimapSetter.Invoke(null,new object[]{oldMinimap});minimapFrame.SetValue(null,-1);
            body.position=previousPose;body.rotation=previousRotation;body.transform.SetPositionAndRotation(previousPose,previousRotation);body.linearVelocity=body.angularVelocity=Vector3.zero;Physics.SyncTransforms();
        }
        Require(!session.SessionActive&&session.CanResetOnCircuit,"Free-roam vehicle on Ring cannot reset");
        session.ResetToTrack();Require(!session.SessionActive&&Vector3.Distance(body.position,NeonRingSession.StartPosition)<.02f,"Free-roam reset did not return to start grid");
        Vector3 below=NeonRingCircuit.Point(250f)-Vector3.up*8f;
        body.position=below;body.transform.position=below;Physics.SyncTransforms();
        Require(!session.CanResetOnCircuit,"Ground road beneath Ring incorrectly allows Ring reset");
        session.ResetToTrack();Require(Vector3.Distance(body.position,below)<.02f,"Reset moved vehicle from road beneath Ring");result.freeRoamReset=true;
        body.position=previousPose;body.rotation=previousRotation;body.transform.SetPositionAndRotation(previousPose,previousRotation);body.linearVelocity=body.angularVelocity=Vector3.zero;Physics.SyncTransforms();
        SetInputs(0,0,true);
        float settle=Time.realtimeSinceStartup+3f;while(Contacts()<3&&Time.realtimeSinceStartup<settle)yield return null;
        Require(Contacts()>=3,"F82 did not settle on asphalt");
        lastStation=250;driving=true;
        while(driving&&!done)yield return null;
        if(done)yield break;
        Require(result.distance>=100&&result.maxSpeed>=20,"Production-input drive too short or slow");
        Require(result.physicsSteps>30&&result.groundedSteps>=result.physicsSteps*.98f,"Wheel contact below 98 percent");
        SetInputs(0,0,true);body.linearVelocity=body.angularVelocity=Vector3.zero;body.constraints=RigidbodyConstraints.FreezeAll;
        yield return null;
        result.drivingImage=Path.Combine(output,"NeonRing-Windows-Driving.png");CaptureDriving(result.drivingImage);
        // Exercise the existing map; opening it requests no persistent setting or save.
        Require(map.OpenFastTravel(),"Packaged map could not open");result.mapOpened=map.IsOpen;
        typeof(NeonWorldMap).GetField("fastTravelMode",Private).SetValue(map,false);
        // Hidden players suppress IMGUI repaint; do not report black captures as visual proof.
        result.mapImage=null;result.focusedMapImage=null;
        float overviewSpan=(float)typeof(NeonWorldMap).GetField("worldSpan",Private).GetValue(map);
        typeof(NeonWorldMap).GetField("category",Private).SetValue(map,4);
        typeof(NeonWorldMap).GetMethod("FocusRaceway",Private).Invoke(map,new object[]{true});
        float focusedSpan=(float)typeof(NeonWorldMap).GetField("worldSpan",Private).GetValue(map);
        Vector2 focusedCenter=(Vector2)typeof(NeonWorldMap).GetField("center",Private).GetValue(map);
        result.mapFocus=(int)typeof(NeonWorldMap).GetField("category",Private).GetValue(map)==1&&focusedSpan<overviewSpan&&focusedSpan>1000f;
        Require(result.mapFocus,"Ring focus did not select racing category and track overview");
        Debug.Log("NEON RING MAP FOCUS PASS center="+focusedCenter+" span="+focusedSpan+" category=RENNEN; hidden-window visual capture unavailable");
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-ring-show-map")>=0)
        {
            Debug.Log("NEON RING WINDOWS MAP READY FOR VISUAL CHECK");
            yield return new WaitForSecondsRealtime(35f);
        }
        Finish(true,"Windows player resources, 96 road probes, GPS in both directions with height, separate destinations, blocked start/reset, 90 km/h entrance teleport, free/timed/free-roam resets, Ring minimap, movement-based timing start, map focus and 100 m engine-driven F82 smoke test passed");
    }
    void Update(){if(!done&&Time.realtimeSinceStartupAsDouble-started>85d)Finish(false,"Smoke test exceeded 85 seconds");}
    void LateUpdate()
    {
        if(!driving||done||car==null)return;
        try
        {
            NeonRingCircuit.Nearest(body.position,out float station,out float lateral);
            float delta=Mathf.Repeat(station-lastStation+NeonRingCircuit.Length*.5f,NeonRingCircuit.Length)-NeonRingCircuit.Length*.5f;
            result.distance+=delta;lastStation=station;result.maxSpeed=Mathf.Max(result.maxSpeed,car.SpeedKmh);result.maxLateral=Mathf.Max(result.maxLateral,Mathf.Abs(lateral));
            Require(Mathf.Abs(lateral)<5f&&body.position.y>NeonRingCircuit.Point(station).y-.2f&&airSteps<10,"Vehicle left supported corridor");
            Vector3 target=NeonRingCircuit.Point(station+12f)-body.position;
            float angle=Vector3.SignedAngle(body.transform.forward,Vector3.ProjectOnPlane(target,Vector3.up),Vector3.up);
            SetInputs(car.SpeedKmh<50f?.6f:0f,car.SteeringInputForAngle(angle),car.SpeedKmh>56f);
            if(result.distance>=100f)driving=false;
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    void FixedUpdate()
    {
        if(!driving||done)return;result.physicsSteps++;
        if(Contacts()>=3){result.groundedSteps++;airSteps=0;}else airSteps++;
    }
    int Contacts(){int count=0;if(car!=null)foreach(var wheel in car.wheels)if(wheel!=null&&wheel.collider!=null&&wheel.collider.GetGroundHit(out _))count++;return count;}
    private IEnumerator WaitForGreen(NeonRingSession session)
    {
        float deadline=Time.realtimeSinceStartup+15f;
        while(!session.Timing.Started)
        {
            Require(body.constraints==RigidbodyConstraints.FreezeAll && Time.realtimeSinceStartup < deadline,
                "Grid released before green or countdown timed out");
            yield return new WaitForFixedUpdate();
        }
        Require(body.constraints!=RigidbodyConstraints.FreezeAll,"Green did not release grid constraints");
    }

    void SetInputs(float gas,float turn,bool brake){throttle.SetValue(car,gas);steering.SetValue(car,turn);braking.SetValue(car,brake);handbrake.SetValue(car,false);}
    void CaptureDriving(string path)
    {
        var owner=new GameObject("Windows smoke capture");var camera=owner.AddComponent<Camera>();camera.enabled=false;
        camera.farClipPlane=1800f;camera.nearClipPlane=.1f;camera.fieldOfView=62f;
        var data=owner.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        Vector3 f=body.transform.forward;Vector3 eye=body.position-f*7f+Vector3.up*3.2f;camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(body.position+f*10f-eye));
        var rt=new RenderTexture(1600,900,24);var image=new Texture2D(1600,900,TextureFormat.RGB24,false);RenderTexture previous=RenderTexture.active;
        try{camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,1600,900),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());}
        finally{camera.targetTexture=null;RenderTexture.active=previous;Destroy(owner);Destroy(rt);Destroy(image);}
    }
    static void Require(bool condition,string reason){if(!condition)throw new InvalidOperationException(reason);}
    void Finish(bool passed,string reason)
    {
        if(done)return;done=true;driving=false;result.passed=passed;result.reason=reason;result.elapsed=(float)(Time.realtimeSinceStartupAsDouble-started);
        if(car!=null)car.ClearDriverInput();
        string json=JsonUtility.ToJson(result,true);
        try{if(!string.IsNullOrEmpty(output))File.WriteAllText(Path.Combine(output,"NeonRing-Windows-QA.json"),json);}catch(Exception e){Debug.LogError(e);passed=false;}
        if(passed)Debug.Log("NEON RING WINDOWS QA PASS "+json);else Debug.LogError("NEON RING WINDOWS QA FAIL "+json);
        Application.Quit(passed?0:1);
    }
}