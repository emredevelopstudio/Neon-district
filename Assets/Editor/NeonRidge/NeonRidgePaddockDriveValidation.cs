#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonRidgePaddockDriveValidation
{
    private const string Flag="NeonRidgePaddockDriveValidation.Active";
    static NeonRidgePaddockDriveValidation(){EditorApplication.playModeStateChanged+=Changed;}
    public static void Run()
    {
        if(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false)) throw new InvalidOperationException("Another isolated test is active");
        NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);SessionState.SetBool(Flag,true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Flag,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("Ridge paddock drive validation").AddComponent<NeonRidgePaddockDriveRunner>();
        if(state==PlayModeStateChange.EnteredEditMode)Cleanup();
    }
    public static void Cleanup(){Time.timeScale=1;SessionState.SetBool(Flag,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();}
}
[DefaultExecutionOrder(10000)]
public sealed class NeonRidgePaddockDriveRunner:MonoBehaviour
{
    private static readonly string[] Vehicles={"bmw","c63_coupe","bmw_m4_f82","bmw_m4_g82"};
    private PrototypeCarController car;private Rigidbody body;private NeonRidgeSession session;private NeonRidgeCircuit circuit;
    private FieldInfo throttle,steering,brake,handbrake,selected,mode;
    private Vector3 startPoint,side;private float began;private double wallStart;private int vehicle,steps,threeWheels,minWheels=4;
    private bool ready,stopping,done;
    private void Start()
    {
        try
        {
            Time.timeScale=2;car=FindFirstObjectByType<PrototypeCarController>();body=car.GetComponent<Rigidbody>();session=car.GetComponent<NeonRidgeSession>();
            body.position=NeonRidgeEntrance.Center+Vector3.up*.8f;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();
            if(!session.OpenEntrance())throw new Exception("Could not open session at entrance");
            const BindingFlags f=BindingFlags.Instance|BindingFlags.NonPublic;
            selected=typeof(NeonRidgeSession).GetField("selectedId",f);mode=typeof(NeonRidgeSession).GetField("mode",f);
            throttle=typeof(PrototypeCarController).GetField("throttle",f);steering=typeof(PrototypeCarController).GetField("steering",f);
            brake=typeof(PrototypeCarController).GetField("braking",f);handbrake=typeof(PrototypeCarController).GetField("handbraking",f);
            if(selected==null||mode==null||throttle==null||steering==null||brake==null||handbrake==null)throw new Exception("Input fields missing");
            wallStart=Time.realtimeSinceStartupAsDouble;NextVehicle();
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    private void NextVehicle()
    {
        if(vehicle>=Vehicles.Length){Finish(true,"all four vehicles crossed from pit lane onto paddock");return;}
        selected.SetValue(session,Vehicles[vehicle]);mode.SetValue(session,NeonRidgeTiming.RaceMode.Training);
        if(!session.StartRace())throw new Exception("Could not select "+Vehicles[vehicle]);
        circuit=FindFirstObjectByType<NeonRidgeCircuit>();startPoint=circuit.Point(0);
        Vector3 forward=circuit.Forward(0);forward.y=0;forward.Normalize();side=new Vector3(-forward.z,0,forward.x);
        body.position=circuit.PitSpawn;body.rotation=Quaternion.LookRotation(-side,Vector3.up);
        body.linearVelocity=body.angularVelocity=Vector3.zero;Physics.SyncTransforms();body.WakeUp();car.EngineRunning=true;
        car.ClearDriverInput();began=Time.time;steps=threeWheels=0;minWheels=4;stopping=false;ready=true;
    }
    private void LateUpdate()
    {
        if(!ready||done)return;
        try
        {
            float elapsed=Time.time-began,lateral=Vector3.Dot(body.position-startPoint,-side);
            bool settling=elapsed<1.5f;
            if(lateral>=26.2f)stopping=true;
            throttle.SetValue(car,settling||stopping||car.SpeedKmh>8f?0f:.38f);
            steering.SetValue(car,0f);brake.SetValue(car,settling||stopping||car.SpeedKmh>10f);handbrake.SetValue(car,false);
            if(body.position.y<startPoint.y-.25f)throw new Exception(Vehicles[vehicle]+" fell at seam; lateral="+lateral);
            if(stopping&&car.SpeedKmh<1.5f)
            {
                if(steps<10||threeWheels<steps*.9f)throw new Exception(Vehicles[vehicle]+" lost three-wheel contact "+threeWheels+"/"+steps);
                Debug.Log($"NEON RIDGE PADDOCK VEHICLE PASS id={Vehicles[vehicle]} lateral={lateral:F2} minWheels={minWheels} threeOrMore={threeWheels}/{steps}");
                ready=false;vehicle++;NextVehicle();return;
            }
            if(Time.realtimeSinceStartupAsDouble-wallStart>120)throw new Exception("Timed out at "+Vehicles[vehicle]+" lateral="+lateral);
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    private void FixedUpdate()
    {
        if(!ready||done||Time.time-began<1.5f)return;int count=0;
        foreach(var w in car.wheels)if(w!=null&&w.collider!=null&&w.collider.GetGroundHit(out _))count++;
        minWheels=Mathf.Min(minWheels,count);steps++;if(count>=3)threeWheels++;
    }
    private void Finish(bool pass,string reason)
    {
        if(done)return;done=true;Debug.Log("NEON RIDGE PADDOCK DRIVE "+(pass?"PASS ":"FAIL ")+reason+"; one setup teleport per vehicle; automated controller input");
        NeonRidgePaddockDriveValidation.Cleanup();EditorApplication.Exit(pass?0:1);
    }
}
#endif
