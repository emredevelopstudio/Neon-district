#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>Deterministic logic/integration checks; simulated gate sweeps are not vehicle drive tests.</summary>
public static class NeonRingIntegrationValidation
{
    private const BindingFlags HiddenStatic=BindingFlags.Static|BindingFlags.NonPublic;
    private const BindingFlags HiddenInstance=BindingFlags.Instance|BindingFlags.NonPublic;
    private static void Check(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    public static void Run()
    {
        try{RunChecks();Debug.Log("NEON RING INTEGRATION PASS timing, GPS, separate saves, travel IDs and preserved foundations");EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogError("NEON RING INTEGRATION FAIL "+e);EditorApplication.Exit(1);}
    }
    public static void TimeStart()
    {
        try { TimingChecks(); Debug.Log("NEON RING GRID TIMING PASS"); EditorApplication.Exit(0); }
        catch(Exception e) { Debug.LogError("NEON RING GRID TIMING FAIL " + e); EditorApplication.Exit(1); }
    }
    public static void RunChecks()
    {
        TimingChecks();GpsChecks();SaveChecks();
        var ids=new HashSet<string>();bool ridge=false,ring=false;
        foreach(var point in NeonFastTravelPoints.All)
        {Check(ids.Add(point.Id),"Duplicate travel ID");ridge|=point.Id=="raceway";ring|=point.Id=="neon_ring";}
        Check(ridge&&ring,"Both circuit travel destinations must remain present");
        foreach(Rect b in NeonRingSite.PreservedBuildings)
            Check(Mathf.Abs(NeonRingSite.AdaptGround(b.center.x,b.center.y,31.25f)-31.25f)<.0001f,"Building foundation changed "+b.center);
        for(int axis=-4000;axis<=-3000;axis+=1000)
        for(float x=4050f;x<=4950f;x+=10f)
            Check(Mathf.Abs(NeonRingSite.AdaptGround(x,axis,-.2f)+.2f)<.0001f,"Existing road foundation changed");
        Debug.Log("NEON RING LOGIC PASS: 48 surveyed building foundations and ground roads preserved");
    }
    private static NeonRingTiming NewTiming()
    {
        var gates=new NeonRingTiming.Gate[24];
        for(int i=0;i<gates.Length;i++){float s=NeonRingCircuit.Length*i/gates.Length;gates[i]=new NeonRingTiming.Gate(NeonRingCircuit.Point(s),NeonRingCircuit.Forward(s));}
        return new NeonRingTiming(gates);
    }
    private static void Cross(NeonRingTiming timer,int gate,double time,bool reverse=false)
    {
        float s=NeonRingCircuit.Length*gate/24f;Vector3 p=NeonRingCircuit.Point(s),d=NeonRingCircuit.Forward(s)*(reverse?-1f:1f);
        timer.Advance(p-d,p+d,time-.01,time+.01);
    }
    private static void TimingChecks()
    {
        foreach(float speed in new[]{80f,100f,200f,300f})
        {
            var timer=NewTiming();double v=speed/3.6,step=v*.02;
            float old=-10f;
            for(int sample=1;-10d+sample*step<NeonRingCircuit.Length+10d;sample++)
            {
                float station=(float)(-10d+sample*step);
                timer.Advance(NeonRingCircuit.Point(old),NeonRingCircuit.Point(station),(sample-1)*.02,sample*.02);
                old=station;
            }
            Check(timer.LapsCompleted==1&&timer.LapValid,"Swept checkpoints missed at "+speed);
            Check(Math.Abs(timer.LastLap-NeonRingCircuit.Length/v)<.015,"Timing interpolation mismatch "+speed+" actual="+timer.LastLap.ToString("F6")+" expected="+(NeonRingCircuit.Length/v).ToString("F6"));
            Check(Math.Abs(timer.LastSectors[0]+timer.LastSectors[1]+timer.LastSectors[2]-timer.LastLap)<.00001,"Completed sector sum differs from lap");
            Debug.Log("NEON RING TIMING SWEEP PASS speed="+speed+"km/h lap="+timer.LastLap.ToString("F3"));
        }
        // Grid departure starts the clock before gate zero, but must not award a
        // completed lap or replace the original departure time on that first crossing.
        var grid=NewTiming();grid.BeginFromGrid(10d);
        Check(grid.Started&&grid.NextCheckpoint==0&&grid.LapsCompleted==0&&Math.Abs(grid.CurrentLap(12d)-2d)<.001,"Grid departure did not start the clock");
        Cross(grid,0,12d);
        Check(grid.Started&&grid.NextCheckpoint==1&&grid.LapsCompleted==0&&Math.Abs(grid.CurrentLap(13d)-3d)<.001,"First start-line crossing reset or awarded the grid lap");
        for(int i=1;i<24;i++)Cross(grid,i,12d+i*10d);Cross(grid,0,252d);
        Check(grid.LapsCompleted==1&&grid.LapValid&&Math.Abs(grid.LastLap-242d)<.001,"Grid lap did not retain departure time through all checkpoints");
        Check(Math.Abs(grid.LastSectors[0]+grid.LastSectors[1]+grid.LastSectors[2]-grid.LastLap)<.001,"Grid sector sum differs from lap");
        grid.Reset();Check(!grid.Started&&grid.NextCheckpoint==0&&grid.LapsCompleted==0&&grid.LapValid,"Grid reset did not clear timing state");
        var aborted=NewTiming();aborted.BeginFromGrid(10d);aborted.Invalidate();Cross(aborted,0,12d);
        Check(!aborted.LapValid&&aborted.LapsCompleted==0,"First crossing revived an invalid grid attempt");
        for(int i=1;i<24;i++)Cross(aborted,i,12d+i*10d);Cross(aborted,0,252d);
        Check(aborted.LapsCompleted==0&&aborted.LapValid,"Invalid grid attempt was awarded or could not recover");
        var missing=NewTiming();Cross(missing,0,0);Cross(missing,2,10);Check(!missing.LapValid,"Skipped checkpoint not invalidated");
        Cross(missing,0,100);Check(missing.LapsCompleted==0&&missing.LapValid,"Invalid lap awarded or no fresh attempt");
        for(int i=1;i<24;i++)Cross(missing,i,100+i*10);Cross(missing,0,340);
        Check(missing.LapsCompleted==1&&Math.Abs(missing.LastLap-240)<.001,"Recovery after invalid lap");
        var reverse=NewTiming();Cross(reverse,0,0);Cross(reverse,1,10,true);Check(!reverse.LapValid,"Reverse checkpoint awarded");
        var warp=NewTiming();Cross(warp,0,0);warp.Advance(NeonRingCircuit.Point(10),NeonRingCircuit.Point(100),1,2);Check(!warp.LapValid,"Teleport not invalidated");
        var outside=NewTiming();Vector3 start=NeonRingCircuit.Point(0),f=NeonRingCircuit.Forward(0),side=NeonRingCircuit.Side(0);
        outside.Advance(start-f+side*12,start+f+side*12,0,1);Check(!outside.Started,"Off-road crossing started time");
        Check(!NewTiming().Started&&missing.LapsCompleted==1,"Independent timing state shared");
        Check(NeonRingSession.RecordPrefix!=NeonRidgeSession.RecordPrefix,"Circuit save keys collide");
    }
    private static bool Includes(NeonGpsRoute route,Vector3 p)
    {foreach(Vector2 q in route.Points)if(Vector2.Distance(q,new Vector2(p.x,p.z))<2f)return true;return false;}
    private static void GpsChecks()
    {
        var gps=new NeonGpsRoute();Vector3 entrance=NeonRingCircuit.Entrance;
        Check(gps.Calculate(new Vector3(0,.8f,100),new Vector2(entrance.x,entrance.z)),"City-to-Ring entrance route unavailable");
        Check(Includes(gps,NeonRingCircuit.AccessLine[0]),"GPS omits the physical access junction");
        Vector2 city=new Vector2(0,100);Vector3 above=NeonRingCircuit.Point(525)+Vector3.up*.8f;
        bool probe = gps.Calculate(above, city);
        float minAccess = float.PositiveInfinity;
        Vector2 junction = new Vector2(NeonRingCircuit.AccessLine[0].x, NeonRingCircuit.AccessLine[0].z);
        foreach (Vector2 point in gps.Points) minAccess = Mathf.Min(minAccess, Vector2.Distance(point, junction));
        var path = (List<Vector3>)typeof(NeonGpsRoute).GetField("path3D", HiddenInstance).GetValue(gps);
        float startHeightError = path.Count > 0 ? Mathf.Abs(path[0].y - (above.y - .8f)) : float.PositiveInfinity;
        Debug.Log($"RING GPS DIAG calculate={probe} ambiguous={gps.DestinationAmbiguous} points={gps.Points.Count} minAccess={minAccess:F3} startHeightError={startHeightError:F3}");
        Check(gps.Calculate(above,city)&&Includes(gps,NeonRingCircuit.AccessLine[0]),"Ring GPS jumps onto a road beneath the deck");
        Check(gps.Calculate(new Vector3(4450,.8f,-4000),city)&&!Includes(gps,NeonRingCircuit.AccessLine[0]),"Ground road incorrectly joins upper circuit");
        Check(gps.Calculate(new Vector3(0,.8f,100),new Vector2(2000,630)),"Ridge GPS regression");
        Check(!gps.Calculate(new Vector3(0,100,100),city),"Unsupported elevated origin snapped to ground");
        Debug.Log("NEON RING GPS PASS city/entrance/pit/circuit routes and independent bridge levels");
    }
    private static void SaveChecks()
    {
        bool previous=SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);
        Check(!previous,"Run save validation before opening a separate isolated play-mode test");
        NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
        try
        {
            var payload=typeof(NeonSaveStorageValidation).GetMethod("Payload",HiddenStatic);
            var validate=typeof(NeonSaveSystem).GetMethod("Validate",HiddenStatic);
            var apply=typeof(NeonSaveSystem).GetMethod("ApplySnapshot",HiddenStatic);
            var type=typeof(NeonSaveSystem).GetNestedType("Snapshot",BindingFlags.NonPublic);
            Check(payload!=null&&validate!=null&&apply!=null&&type!=null,"Save validation interfaces changed");
            string legacy=(string)payload.Invoke(null,new object[]{false,true});
            string ring=NeonRingSession.RecordPrefix+"bmw.lap",ridge=NeonRidgeSession.RecordPrefix+"bmw.lap";
            string suffix=",{\"key\":\""+ring+"\",\"exists\":true,\"value\":123456},{\"key\":\""+ridge+"\",\"exists\":true,\"value\":222222}";
            string record=legacy.Replace("],\"hasWaypoint\"",suffix+"],\"hasWaypoint\"");
            Check(record!=legacy,"Snapshot insertion anchor changed");
            object snapshot=JsonUtility.FromJson(record,type),old=JsonUtility.FromJson(legacy,type);
            Check((bool)validate.Invoke(null,new[]{snapshot}),"Independent circuit records rejected");
            Check((bool)apply.Invoke(null,new object[]{snapshot,false,null}),"Circuit records not restored");
            Check(NeonEditorTestPlayerPrefs.GetInt(ring)==123456&&NeonEditorTestPlayerPrefs.GetInt(ridge)==222222,"Circuit records mixed");
            Check((bool)validate.Invoke(null,new[]{old})&&(bool)apply.Invoke(null,new object[]{old,false,null}),"Legacy save rejected");
            Check(NeonEditorTestPlayerPrefs.GetInt(ring)==123456&&NeonEditorTestPlayerPrefs.GetInt(ridge)==222222,"Legacy save erased circuit record");
            object invalid=JsonUtility.FromJson(record.Replace("123456","86400001"),type);
            Check(!(bool)validate.Invoke(null,new[]{invalid}),"Out-of-range Ring time accepted");
            var diagnostic=typeof(NeonSaveSystem).GetField("diagnosticRun",HiddenStatic);
            bool wasDiagnostic=(bool)diagnostic.GetValue(null);
            try
            {
                // Isolation was asserted above; exercise the production record path only against the in-memory store.
                diagnostic.SetValue(null,false);
                NeonRingSession.SaveBest("bmw",122.001);NeonRingSession.SaveBest("bmw",130);NeonRingSession.SaveBest("bmw",double.NaN);
                Check(NeonEditorTestPlayerPrefs.GetInt(ring)==122001,"Best-lap persistence did not retain only the improved result");
                Check(NeonEditorTestPlayerPrefs.GetInt(ridge)==222222,"Ring write changed Ridge record");
            }
            finally{diagnostic.SetValue(null,wasDiagnostic);}
            Debug.Log("NEON RING SAVE PASS best-time write, independent restore, bounds, legacy compatibility; isolated in-memory preferences only");
        }
        finally{SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,previous);NeonEditorTestPlayerPrefs.ClearMemory();}
    }
    // Call in an isolated open-world Play Mode before the drive tests. Restores the original vehicle pose.
    public static void RunSessionChecks(PrototypeCarController car)
    {
        Check(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false),"Session checks require isolated preferences");
        var body=car.GetComponent<Rigidbody>();var session=car.GetComponent<NeonRingSession>();var map=UnityEngine.Object.FindFirstObjectByType<NeonWorldMap>();
        Check(session!=null&&map!=null,"Ring session or world map not installed");
        Vector3 position=body.position,velocity=body.linearVelocity,angular=body.angularVelocity;Quaternion rotation=body.rotation;var constraints=body.constraints;
        string id=car.GetComponent<VillaVehicleSelection>().ActiveVehicleId;
        try
        {
            Vector3 approach=NeonRingCircuit.Entrance+Vector3.up*.8f;
            Vector3 entryForward=(NeonRingCircuit.AccessLine[1]-NeonRingCircuit.AccessLine[0]).normalized;
            body.constraints=RigidbodyConstraints.None;body.position=approach;body.rotation=Quaternion.LookRotation(entryForward,Vector3.up);
            body.transform.SetPositionAndRotation(body.position,body.rotation);body.linearVelocity=-entryForward*25f;body.angularVelocity=Vector3.up;Physics.SyncTransforms();
            var update=typeof(NeonRingSession).GetMethod("Update",HiddenInstance);Check(update!=null,"Session update interface changed");
            Check(NeonRingRuntime.EnsureAvailable(),"Circuit failed to load for blocked-start test");
            var blocker=new GameObject("Neon Ring temporary blocked-start test");
        blocker.layer=2; // Ignore Raycast objects can still physically collide with vehicles.
            try
            {
                blocker.transform.position=NeonRingSession.StartPosition+Vector3.up*.2f;
                blocker.AddComponent<BoxCollider>().size=new Vector3(3f,2.4f,5f);Physics.SyncTransforms();
                Check(!session.OpenEntrance()&&!session.MenuOpen&&car.enabled&&Vector3.Distance(body.position,approach)<.02f,"Blocked start moved the car or opened selection");
            }
            finally{UnityEngine.Object.DestroyImmediate(blocker);Physics.SyncTransforms();}
            body.linearVelocity=-entryForward*25f;body.angularVelocity=Vector3.up;
            Check(car.SpeedKmh>=89f,"Entrance speed setup failed");update.Invoke(session,null);
            Check(!session.MenuOpen&&Vector3.Distance(body.position,approach)<.02f,"Leaving entrance triggered teleport");
            body.linearVelocity=entryForward*25f;update.Invoke(session,null);
            Check(session.MenuOpen&&!car.enabled,"Drive-in menu not suspending controls");
            Check(Vector3.Distance(body.position,NeonRingSession.StartPosition)<.02f&&Quaternion.Angle(body.rotation,NeonRingSession.StartRotation)<.1f,"Entrance did not teleport to directed start");
            Check(body.linearVelocity.sqrMagnitude<.001f&&body.angularVelocity.sqrMagnitude<.001f,"Entrance did not stop vehicle motion");
            Check(Vector3.Dot(body.position-NeonRingCircuit.Start,NeonRingCircuit.Forward(0)) < -1f,"Start position is not before the timing line");
            bool grounded=false;
            foreach(var hit in Physics.RaycastAll(body.position+Vector3.up*2f,Vector3.down,4f,~0,QueryTriggerInteraction.Ignore))
                if(hit.collider.GetComponentInParent<NeonRingCircuit>()!=null)grounded=true;
            Check(grounded,"No circuit collider under start position");
            foreach(var hit in Physics.OverlapBox(body.position+Vector3.up*.7f,new Vector3(.95f,.6f,1.8f),body.rotation,~0,QueryTriggerInteraction.Ignore))
                Check(hit.attachedRigidbody==body||hit.transform.IsChildOf(car.transform),"Obstacle at start: "+hit.name);
            Check(!session.OpenEntrance(),"An already open entrance reopened");
            var selection=car.GetComponent<VillaVehicleSelection>();
            var collection=UnityEngine.Object.FindFirstObjectByType<GarageVehicleCollection>();
            string alternative=null;
            foreach(string candidate in collection.OwnedVehicleIds)
                if(candidate!=id && selection.CanSelectRaceVehicle(candidate,collection)){alternative=candidate;break;}
            Check(alternative!=null && session.SelectRaceVehicle(alternative) && selection.ActiveVehicleId==alternative && selection.RaceSelectionActive,"Temporary vehicle selection failed");
            Check(!map.CanFastTravel,"Fast travel enabled over circuit menu");
            Check(session.StartSession(false)&&!session.MenuOpen&&car.enabled,"Free driving selection failed");
            Check(Vector3.Distance(body.position,NeonRingSession.StartPosition)<.02f,"Starting free driving moved the car");
            Check(!map.CanFastTravel,"Temporary race vehicle allows fast travel before restoration");
            typeof(NeonRingSession).GetField("nextMenuAllowed",HiddenInstance).SetValue(session,0f);
            body.position=approach;body.transform.position=approach;body.linearVelocity=entryForward*25f;Physics.SyncTransforms();update.Invoke(session,null);
            Check(session.SessionActive&&!session.MenuOpen&&Vector3.Distance(body.position,approach)<.02f,"Active session re-triggered entrance");
            body.position=NeonRingSession.StartPosition;body.rotation=NeonRingSession.StartRotation;body.transform.SetPositionAndRotation(body.position,body.rotation);
            body.linearVelocity=body.angularVelocity=Vector3.zero;Physics.SyncTransforms();
            Check(session.StartSession(true)&&session.Timing!=null&&!session.Timing.Started&&!map.CanFastTravel,"Time session/fast travel guard failed");
            var tick=typeof(NeonRingSession).GetMethod("FixedUpdate",HiddenInstance);
            Check(body.constraints==RigidbodyConstraints.FreezeAll&&!session.Timing.Started,"Red did not hold car and clock");
            int steps=Mathf.CeilToInt(3f/Time.fixedDeltaTime)+1;
            for(int i=0;i<steps&&!session.Timing.Started;i++)tick.Invoke(session,null);
            Check(session.Timing.Started&&session.Timing.AwaitingStartLine&&session.Timing.LapsCompleted==0&&body.constraints==constraints,"Green did not release and start the timer");
            double startTime=NeonRaceClock.Now;
            double sampleTime=startTime+5d,elapsedBeforeLine=session.Timing.CurrentLap(sampleTime);
            Cross(session.Timing,0,startTime+1d);
            Check(session.Timing.Started&&session.Timing.NextCheckpoint==1&&session.Timing.LapsCompleted==0&&Math.Abs(session.Timing.CurrentLap(sampleTime)-elapsedBeforeLine)<.001,"First line crossing reset or completed grid lap");
            typeof(NeonRingSession).GetMethod("OpenMenu",HiddenInstance).Invoke(session,null);
            Check(session.MenuOpen&&!session.Timing.LapValid,"Opening menu did not invalidate stopped lap");
            Check(session.StartSession(true),"Timed restart failed");session.ResetToTrack();
            Check(!session.Timing.Started&&body.constraints==RigidbodyConstraints.FreezeAll&&Vector3.Distance(body.position,NeonRingSession.StartPosition)<.001f,"Reset did not hold a fresh attempt at the starting grid");
            Check(session.Leave()&&!session.SessionActive&&map.CanFastTravel,"Session exit did not restore world state");
            Check(car.GetComponent<VillaVehicleSelection>().ActiveVehicleId==id,"Ring changed selected vehicle");
            Check(car.GetComponent<NeonRidgeSession>()!=null&&!car.GetComponent<NeonRidgeSession>().SessionActive,"Ridge session affected");
            Check(body.constraints==constraints,"Vehicle constraints leaked");
            Debug.Log("NEON RING SESSION PASS blocked start rejected, directional 90 km/h entrance, supported start teleport, vehicle selection, free/timed/reset/exit, original vehicle restored");
        }
        finally
        {
            session.Leave();body.position=position;body.rotation=rotation;body.transform.SetPositionAndRotation(position,rotation);
            body.linearVelocity=velocity;body.angularVelocity=angular;body.constraints=constraints;Physics.SyncTransforms();
        }
    }
}
#endif
