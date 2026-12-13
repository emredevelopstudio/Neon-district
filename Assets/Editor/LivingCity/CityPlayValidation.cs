#if UNITY_EDITOR
using System;
using System.IO;
using NeonDistrict.LivingCity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class CityPlayValidation
{
    private const string Key="LivingCity.PlayValidation";
    private const string Pilot="LivingCity.PilotRequested";
    static CityPlayValidation() { EditorApplication.playModeStateChanged+=Changed; EditorApplication.update+=Timeout; }
    [MenuItem("Neon District/Living City/Pilot spielen")]
    public static void PlayPilot()
    {
        if(EditorApplication.isPlaying) { if(UnityEngine.Object.FindAnyObjectByType<CitySimulation>()==null) new GameObject("Living City pilot").AddComponent<CitySimulation>(); return; }
        if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath); SessionState.SetBool(Pilot,true); EditorApplication.isPlaying=true;
    }
    public static void Run()
    {
        if(!Application.isBatchMode) throw new InvalidOperationException("Automated validation requires batch mode.");
        CityLogicValidation.Run();
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath);
        SessionState.SetBool(Key,true); SessionState.SetFloat(Key+"Start",(float)EditorApplication.timeSinceStartup);
        EditorApplication.isPlaying=true;
    }
    private static void Timeout()
    {
        if(!SessionState.GetBool(Key,false)) return;
        if(EditorApplication.timeSinceStartup-SessionState.GetFloat(Key+"Start",0f)>240f) { Debug.LogError("LIVING CITY PLAY FAIL: wall timeout"); SessionState.SetBool(Key,false); EditorApplication.Exit(1); }
    }
    private static void Changed(PlayModeStateChange state)
    {
        if(state!=PlayModeStateChange.EnteredPlayMode) return;
        if(SessionState.GetBool(Pilot,false)) { SessionState.SetBool(Pilot,false); if(UnityEngine.Object.FindAnyObjectByType<CitySimulation>()==null) new GameObject("Living City pilot").AddComponent<CitySimulation>(); }
        if(SessionState.GetBool(Key,false)) { new GameObject("Living City actual physics QA").AddComponent<CityPlayProbe>(); }
    }
}

public sealed class CityPlayProbe : MonoBehaviour
{
    private CitySimulation simulation;
    private GameObject obstacle;
    private float started, nextLog, groundSamples, grounded, stoppedRed, obstacleStop, crossingSamples, redViolation;
    private bool populated, removedObstacle, pedestrianCrossed, done;
    private int steps;
    private bool corePassed,impactStarted,physicalBreakBeforeStream,streamOff,streamOn,tierStarted,tierReturned,tierDormant;
    private GameObject distantObserver;
    private string coreResult;
    private GameObject westChunk,eastChunk;
    private Vector3 heldPosition;
    private readonly System.Collections.Generic.HashSet<Vector2Int> cells=new System.Collections.Generic.HashSet<Vector2Int>();
    private void Start()
    {
        simulation=FindAnyObjectByType<CitySimulation>(); if(simulation==null) simulation=new GameObject("Living City test simulation").AddComponent<CitySimulation>(); simulation.AutomaticPopulation=false;
        started=Time.time; Time.timeScale=3f;
        Debug.Log("LIVING CITY PLAY START: actual OpenWorld scene, actual procedural colliders and NPC WheelColliders; scripted checks, not keyboard/GPU-FPS benchmark");
    }
    private void Update()
    {
        if(done) return;
        if(!simulation.Ready)
        {
            if(Time.time-started>40f) Finish(false,"Pilot road validation never ready: "+simulation.Status);
            return;
        }
        if(!populated)
        {
            simulation.Populate(false); populated=true; started=Time.time;
            obstacle=GameObject.CreatePrimitive(PrimitiveType.Cube); obstacle.name="QA fixed obstacle";
            obstacle.transform.position=new Vector3(3.5f,.85f,61f); obstacle.transform.localScale=new Vector3(2.5f,1.6f,1.5f);
            Physics.SyncTransforms();
            Debug.Log("LIVING CITY POPULATED vehicles="+simulation.Vehicles.Count+" peds="+simulation.Pedestrians.Count);
        }
        float elapsed=Time.time-started;
        if(elapsed>12f && !removedObstacle) { Destroy(obstacle); removedObstacle=true; }
        foreach(var p in simulation.Pedestrians) if(p!=null && p.InCrossing) { crossingSamples++; }
        foreach(var p in simulation.Pedestrians) if(p!=null && p.CompletedCrossings>0) pedestrianCrossed=true;
        if(elapsed>nextLog)
        {
            nextLog=elapsed+10f;
            string line="LIVING CITY SAMPLE t="+elapsed.ToString("F1")+" phase="+simulation.Intersection.PhaseName;
            foreach(var v in simulation.Vehicles) line+=$" | {v.Route.Id} p={v.Progress:F1}/{v.Route.Length:F1} v={v.Motor.Speed:F1} y={v.transform.position.y:F2} g={v.Motor.GroundedWheels} lateral={v.MaxLateralError:F2} {v.State}";
            foreach(var p in simulation.Pedestrians) line+=$" | pedestrian {p.State} at={p.transform.position}";
            Debug.Log(line);
        }
        if(elapsed>135f && !impactStarted)
        {
            int completed=0,pedCompleted=0,collisions=0; float travel=0,lateral=0; foreach(var p in simulation.Pedestrians) if(p.CompletedCrossings>0) pedCompleted++; foreach(var v in simulation.Vehicles) { if(v.Completed) completed++; travel+=v.Travelled; collisions+=v.CollisionCount; lateral=Mathf.Max(lateral,v.MaxLateralError); }
            bool ok=simulation.Vehicles.Count>=4 && simulation.Pedestrians.Count>=2 && stoppedRed>20 && obstacleStop>10 && groundSamples>0 && grounded/groundSamples>.95f && pedestrianCrossed && pedCompleted>=2 && collisions==0 && completed>=3 && redViolation==0 && lateral<2.5f;
            string result=$"completed={completed},travel={travel:F1}m,red_stops={stoppedRed},obstacle_stops={obstacleStop},grounded={grounded}/{groundSamples},pedestrian_samples={crossingSamples},red_violations={redViolation},max_lateral={lateral:F2}m,completed_pedestrians={pedCompleted},collisions={collisions}";
            corePassed=ok; coreResult=result; impactStarted=true;
            var hit=GameObject.CreatePrimitive(PrimitiveType.Cube);
            hit.name="QA real signal impact"; hit.transform.position=new Vector3(10f,1f,88.3f);
            var body=hit.AddComponent<Rigidbody>(); body.mass=900f; body.useGravity=false;
            body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            Physics.SyncTransforms();
            foreach(var overlap in Physics.OverlapBox(hit.transform.position,Vector3.one*.5f,hit.transform.rotation,~0,QueryTriggerInteraction.Ignore))
            {
                if(overlap.attachedRigidbody==body)continue;
                Finish(false,"QA signal striker spawn obstructed: "+overlap.name+" ("+overlap.GetType().Name+")"); return;
            }
            // Exercise the same pre-solver impact adapter used by real NPC chassis.
            // Its sweep requires a BoxCollider on the Rigidbody root.
            bool adapted=CityEnvironmentBridge.AddVehicle(hit);
            if(CityEnvironmentBridge.Available&&!adapted) { Finish(false,"QA signal striker could not bind the shared environment vehicle adapter"); return; }
            body.linearVelocity=Vector3.forward*11f;
            Debug.Log("LIVING CITY IMPACT STRIKER: shape=Box,start_clear=True,start_z=88.3,mass=900,speed=11,shared_adapter="+adapted);
        }
        if(elapsed>139f && !streamOff)
        {
            var signals=simulation.GetComponent<CitySignalPresentation>();
            physicalBreakBeforeStream=signals!=null&&signals.BrokenMasts>0&&simulation.Intersection.Failed;
            Debug.Log("LIVING CITY PHYSICAL IMPACT: before_stream="+physicalBreakBeforeStream+",broken_masts="+(signals==null?0:signals.BrokenMasts));
            streamOff=true; westChunk=GameObject.Find("Chunk 04-05"); eastChunk=GameObject.Find("Chunk 05-05"); if(westChunk!=null)westChunk.SetActive(false); if(eastChunk!=null)eastChunk.SetActive(false);
            heldPosition=simulation.Vehicles[1].transform.position;
        }
        if(elapsed>142f && !streamOn)
        {
            streamOn=true; bool held=Vector3.Distance(heldPosition,simulation.Vehicles[1].transform.position)<.2f; corePassed &= held && westChunk!=null && eastChunk!=null;
            if(westChunk!=null)westChunk.SetActive(true); if(eastChunk!=null)eastChunk.SetActive(true);
            Debug.Log("LIVING CITY STREAM COLLIDER CYCLE held="+held+" chunks="+(westChunk!=null)+","+(eastChunk!=null));
        }
        if(elapsed>147f && !tierStarted)
        {
            tierStarted=true; distantObserver=new GameObject("QA distant observer"); distantObserver.transform.position=new Vector3(0,10,1000); var camera=distantObserver.AddComponent<Camera>(); camera.enabled=true; camera.cullingMask=0; camera.depth=-100; simulation.SetObserver(distantObserver.transform,camera);
        }
        if(elapsed>149f && !tierReturned)
        {
            tierReturned=true; Debug.Log("LIVING CITY TIER distant="+simulation.Vehicles[1].Tier+" kinematic="+simulation.Vehicles[1].Motor.Body.isKinematic); tierDormant=simulation.Vehicles[1].Tier==CitySimulationTier.Dormant && simulation.Vehicles[1].Motor.Body.isKinematic; simulation.SetObserver(FindAnyObjectByType<PrototypeCarController>().transform,Camera.main); Destroy(distantObserver);
        }
        if(elapsed>152f)
        {
            var signals=simulation.GetComponent<CitySignalPresentation>(); bool broken=signals!=null && signals.BrokenMasts>0 && simulation.Intersection.Failed;
            bool resumed=!simulation.Vehicles[1].Motor.Body.isKinematic;
            Finish(corePassed && physicalBreakBeforeStream && broken && resumed && cells.Count>=2 && tierDormant && simulation.Vehicles[1].Tier==CitySimulationTier.Full,coreResult+$", physical_signal_break={broken},physical_break_before_stream={physicalBreakBeforeStream},stream_resume={resumed},crossed_cells={cells.Count},dormant_resume={tierDormant}");
        }
    }
    private void FixedUpdate()
    {
        if(!populated || done) return; steps++;
        foreach(var v in simulation.Vehicles)
        {
            cells.Add(NeonWorldStreamer.Cell(v.transform.position));
            if(steps>100 && !streamOff) { groundSamples++; if(v.Motor.GroundedWheels>=3) grounded++; }
            if(v.Motor.Speed<.3f && v.Progress>v.Route.StopDistance-6f && v.Progress<v.Route.StopDistance && simulation.Intersection.Signal(v.Route.Approach)==CitySignal.Red) stoppedRed++;
            if(v.Route.Approach==CityApproach.South && v.Motor.Speed<.3f && !removedObstacle && Time.time-started>5f) obstacleStop++;
            if(!v.HasReservation && v.Progress>v.Route.StopDistance+1f && v.Progress<v.Route.ExitDistance-1f && !v.Completed) redViolation++;
            if(v.transform.position.y<-.5f || v.transform.position.y>3f) { Finish(false,"Lost road contact or unstable physics: "+v.Route.Id); return; }
        }
    }
    private void Finish(bool ok,string message)
    {
        if(done)return; done=true; SessionState.SetBool("LivingCity.PlayValidation",false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false); NeonEditorTestPlayerPrefs.ClearMemory(); Time.timeScale=1f;
        string result="LIVING CITY PLAY "+(ok?"PASS: ":"FAIL: ")+message;
        Directory.CreateDirectory("Projektmaterial/LivingCity"); File.WriteAllText("Projektmaterial/LivingCity/PlayResult.txt",result+Environment.NewLine);
        if(ok)Debug.Log(result);else Debug.LogError(result);
        EditorApplication.Exit(ok?0:1);
    }
}
#endif
