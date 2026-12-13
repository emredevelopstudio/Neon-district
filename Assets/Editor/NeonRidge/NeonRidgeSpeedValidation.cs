#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Each scenario has one explicit starting placement and velocity. Afterwards
// only the production car controller and WheelColliders move the vehicle.
[InitializeOnLoad]
public static class NeonRidgeSpeedValidation
{
    private const string Flag="NeonRidgeSpeedValidation.Active";
    private const string SettledFlag="NeonRidgeSpeedValidation.SettledStart";
    public static bool SettledStart => SessionState.GetBool(SettledFlag,false);
    static NeonRidgeSpeedValidation(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run() => Start(false);
    // Independent comparison: settle on the real suspension before injecting speed.
    public static void RunSettled() => Start(true);
    private static void Start(bool settled)
    {
        SessionState.SetBool(SettledFlag,settled);
        if(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false))throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);SessionState.SetBool(Flag,true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Flag,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("Ridge speed validation").AddComponent<NeonRidgeSpeedValidationRunner>();
        if(state==PlayModeStateChange.EnteredEditMode)Cleanup();
    }
    public static void Cleanup(){Time.timeScale=1;SessionState.SetBool(Flag,false);SessionState.SetBool(SettledFlag,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();}
}
[DefaultExecutionOrder(10000)]
public sealed class NeonRidgeSpeedValidationRunner:MonoBehaviour
{
    private static readonly string[] Vehicles={"bmw","c63_coupe","bmw_m4_f82","bmw_m4_g82"};
    private static readonly int[] Speeds={80,120,160,200};
    private PrototypeCarController car;private Rigidbody body;private NeonRidgeSession session;private NeonRidgeCircuit circuit;
    private FieldInfo throttle,steering,brake,handbrake,selected,mode;
    private int scenario,steps,contact3,contact4,lowest=4,startIndex,endIndex,progress,failures,settledContactSteps;
    private float target,maxSpeed,minSpeed,maxDeviation,maxTilt,releaseAt,startedAt;
    private bool ready,released,done,downhill,settledStart;private double wallStart;
    private RigidbodyConstraints normalConstraints;
    private void Start()
    {
        try
        {
            settledStart=NeonRidgeSpeedValidation.SettledStart;Time.timeScale=2;car=FindFirstObjectByType<PrototypeCarController>();body=car.GetComponent<Rigidbody>();session=car.GetComponent<NeonRidgeSession>();
            body.position=NeonRidgeEntrance.Center+Vector3.up*.8f;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();
            if(!session.OpenEntrance())throw new Exception("could not open at entrance");
            const BindingFlags f=BindingFlags.Instance|BindingFlags.NonPublic;
            selected=typeof(NeonRidgeSession).GetField("selectedId",f);mode=typeof(NeonRidgeSession).GetField("mode",f);
            throttle=typeof(PrototypeCarController).GetField("throttle",f);steering=typeof(PrototypeCarController).GetField("steering",f);
            brake=typeof(PrototypeCarController).GetField("braking",f);handbrake=typeof(PrototypeCarController).GetField("handbraking",f);
            if(selected==null||mode==null||throttle==null||steering==null||brake==null||handbrake==null)throw new Exception("missing control fields");
            wallStart=Time.realtimeSinceStartupAsDouble;NextScenario();
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    private void NextScenario()
    {
        if(scenario>=Vehicles.Length*Speeds.Length*2){Finish(failures==0,"completed all 32 scenarios; failures="+failures);return;}
        int carIndex=(scenario/4)%Vehicles.Length;target=Speeds[scenario%4];downhill=scenario>=Vehicles.Length*Speeds.Length;
        startIndex=downhill?418:35;endIndex=downhill?438:58;progress=startIndex;
        selected.SetValue(session,Vehicles[carIndex]);mode.SetValue(session,NeonRidgeTiming.RaceMode.Training);
        if(!session.StartRace())throw new Exception("could not select "+Vehicles[carIndex]);
        circuit=FindFirstObjectByType<NeonRidgeCircuit>();normalConstraints=body.constraints;body.constraints=RigidbodyConstraints.FreezeAll;
        Vector3 fwd=circuit.Forward(startIndex);body.position=circuit.Point(startIndex)+Vector3.up*.85f;
        body.rotation=Quaternion.LookRotation(settledStart?fwd:Vector3.ProjectOnPlane(fwd,Vector3.up).normalized,Vector3.up);
        body.linearVelocity=body.angularVelocity=Vector3.zero;Physics.SyncTransforms();car.EngineRunning=true;car.ClearDriverInput();
        if(settledStart)
        {
            // A frozen, horizontally aligned car starts airborne on a steep road.
            // Release it onto its suspension with the brakes applied, before the
            // one-time velocity injection; never move it again during a run.
            throttle.SetValue(car,0f);steering.SetValue(car,0f);brake.SetValue(car,true);handbrake.SetValue(car,false);
            body.constraints=normalConstraints;body.WakeUp();
        }
        steps=contact3=contact4=0;lowest=4;maxSpeed=0;minSpeed=float.PositiveInfinity;maxDeviation=maxTilt=0;
        settledContactSteps=0;released=false;ready=true;releaseAt=Time.time+(settledStart?1.2f:.8f);startedAt=0;
    }
    private void LateUpdate()
    {
        if(!ready||done)return;
        try
        {
            if(!released)
            {
                // PrototypeCarController.Update reads keyboard input every frame.
                // Keep the test brake applied after that update until the next
                // physics step instead of setting it only once at placement.
                if(settledStart)
                {
                    throttle.SetValue(car,0f);steering.SetValue(car,0f);
                    brake.SetValue(car,true);handbrake.SetValue(car,false);
                }
                if(Time.time<releaseAt)return;
                if(settledStart && settledContactSteps<15)
                {
                    if(Time.time>releaseAt+3f)EndScenario(false,"could not settle on suspension before injection");
                    return;
                }
                body.constraints=normalConstraints;
                Vector3 f=circuit.Forward(startIndex);float horizontal=new Vector2(f.x,f.z).magnitude;
                body.linearVelocity=f*(target/3.6f/Mathf.Max(.01f,horizontal));body.WakeUp();
                released=true;startedAt=Time.time;return;
            }
            Vector3 p=body.position;int nearest=startIndex;float best=float.PositiveInfinity;
            for(int n=startIndex-3;n<=endIndex+3;n++)
            {
                Vector3 a=circuit.Point(n),b=circuit.Point(n+1);Vector2 ab=new Vector2(b.x-a.x,b.z-a.z),ap=new Vector2(p.x-a.x,p.z-a.z);
                float k=Mathf.Clamp01(Vector2.Dot(ap,ab)/Mathf.Max(.001f,ab.sqrMagnitude));float distance=(ap-ab*k).sqrMagnitude;
                if(distance<best){best=distance;nearest=n;}
            }
            progress=Mathf.Max(progress,nearest);float deviation=Mathf.Sqrt(best);maxDeviation=Mathf.Max(maxDeviation,deviation);
            float speed=car.SpeedKmh;maxSpeed=Mathf.Max(maxSpeed,speed);minSpeed=Mathf.Min(minSpeed,speed);
            maxTilt=Mathf.Max(maxTilt,Vector3.Angle(body.transform.up,Vector3.up));
            Vector3 goal=circuit.Point(Mathf.Min(endIndex+3,nearest+6))-p;goal.y=0;
            float heading=Mathf.Atan2(goal.x,goal.z)*Mathf.Rad2Deg,alpha=Mathf.DeltaAngle(body.rotation.eulerAngles.y,heading)*Mathf.Deg2Rad;
            float angle=Mathf.Atan2(2f*2.7f*Mathf.Sin(alpha),Mathf.Max(1,goal.magnitude))*Mathf.Rad2Deg;
            float steeringLimit=car.maximumSteeringAngle/(1f+.00012f*speed*speed);
            steering.SetValue(car,Mathf.Clamp(angle/Mathf.Max(1,steeringLimit),-.9f,.9f));
            if(downhill){throttle.SetValue(car,speed<35f?.5f:0f);brake.SetValue(car,speed>48f);}
            else {throttle.SetValue(car,speed<target-5f?.7f:0f);brake.SetValue(car,speed>target+5f);}
            handbrake.SetValue(car,false);
            if(p.y<circuit.Point(nearest).y-1f || deviation>7.5f || maxTilt>65f) { EndScenario(false,"left pavement or excessive tilt"); return; }
            if(progress>=endIndex)
            {
                bool pass=steps>0 && contact3>=steps*.95f && maxDeviation<=4.6f && maxTilt<35f && maxSpeed>=target-3f;
                EndScenario(pass,pass?"section completed":"safety threshold exceeded");return;
            }
            if(Time.time-startedAt>25f){EndScenario(false,"scenario timed out");return;}
            if(Time.realtimeSinceStartupAsDouble-wallStart>420){Finish(false,"overall timeout");return;}
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    private void FixedUpdate()
    {
        if(!ready||done)return;int count=0;
        foreach(var wheel in car.wheels)if(wheel!=null&&wheel.collider!=null&&wheel.collider.GetGroundHit(out _))count++;
        if(!released)
        {
            if(settledStart)settledContactSteps=count>=3 && car.SpeedKmh<3f?settledContactSteps+1:0;
            return;
        }
        lowest=Mathf.Min(lowest,count);steps++;if(count>=3)contact3++;if(count==4)contact4++;
    }
    private void EndScenario(bool pass,string reason)
    {
        string id=Vehicles[(scenario/4)%Vehicles.Length];
        if(!pass)failures++;
        Debug.Log($"NEON RIDGE SPEED {(pass?"PASS":"FAIL")} vehicle={id} section={(downhill?"downhill-braking":"straight")} startSetup={(settledStart?"settled":"frozen")} injectedStart={target:F0}kmh measuredMin={minSpeed:F1} measuredMax={maxSpeed:F1}kmh progress={progress}/{endIndex} maxLateral={maxDeviation:F2}m maxTilt={maxTilt:F1}deg grounded3={contact3}/{steps} grounded4={contact4}/{steps} minWheels={lowest} reason={reason}");
        ready=false;scenario++;NextScenario();
    }
    private void Finish(bool pass,string reason)
    {
        if(done)return;done=true;Debug.Log("NEON RIDGE SPEED SUITE "+(pass?"PASS ":"FAIL ")+reason+"; startSetup="+(settledStart?"settled":"frozen")+"; initial speed is injected once; automated inputs; no manual drive");
        NeonRidgeSpeedValidation.Cleanup();EditorApplication.Exit(pass?0:1);
    }
}
#endif
