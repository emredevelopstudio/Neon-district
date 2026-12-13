#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonRidgePitDriveValidation
{
    private const string Flag = "NeonRidgePitDriveValidation.Active";
    static NeonRidgePitDriveValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey, false)) throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, true); SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single); EditorApplication.isPlaying = true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) new GameObject("Ridge pit drive validation").AddComponent<NeonRidgePitDriveValidationRunner>();
        if (state == PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Cleanup() { Time.timeScale = 1; SessionState.SetBool(Flag, false); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey, false); NeonEditorTestPlayerPrefs.ClearMemory(); }
}
[DefaultExecutionOrder(10000)]
public sealed class NeonRidgePitDriveValidationRunner : MonoBehaviour
{
    private PrototypeCarController car; private Rigidbody body; private NeonRidgeCircuit circuit;
    private FieldInfo throttle, steering, braking, handbrake;
    private readonly List<Vector3> route = new List<Vector3>();
    private int index, grounded, steps; private float maxDeviation, maxSpeed;
    private double start, nextLog; private bool ready, done;
    private void Start()
    {
        try
        {
            Time.timeScale=3; car=FindFirstObjectByType<PrototypeCarController>(); body=car.GetComponent<Rigidbody>(); var session=car.GetComponent<NeonRidgeSession>();
            body.position=NeonRidgeEntrance.Center+Vector3.up*.8f;body.linearVelocity=Vector3.zero;Physics.SyncTransforms();
            if(!session.OpenEntrance()) throw new Exception("entrance");
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            typeof(NeonRidgeSession).GetField("mode",flags).SetValue(session,NeonRidgeTiming.RaceMode.Training);
            if(!session.StartRace()) throw new Exception("start"); circuit=FindFirstObjectByType<NeonRidgeCircuit>();
            for(int n=640;n<655;n++)route.Add(circuit.Point(n));
            for(int n=655;n<=775;n++)route.Add(circuit.PitPoint(n));
            for(int n=776;n<=800;n++)route.Add(circuit.Point(n));
            var type=typeof(PrototypeCarController); throttle=type.GetField("throttle",flags);steering=type.GetField("steering",flags);braking=type.GetField("braking",flags);handbrake=type.GetField("handbraking",flags);
            if(throttle==null||steering==null||braking==null||handbrake==null)throw new Exception("missing control fields");
            body.position=circuit.Point(640)+Vector3.up*.9f; body.rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(circuit.Forward(640),Vector3.up));
            body.linearVelocity=body.angularVelocity=Vector3.zero;Physics.SyncTransforms();body.WakeUp();
            start=Time.realtimeSinceStartupAsDouble;ready=true;
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    private void LateUpdate()
    {
        if(!ready||done)return;
        try
        {
            Vector3 p=body.position;int bestIndex=index;float best=float.PositiveInfinity;
            for(int i=Mathf.Max(0,index-3);i<Mathf.Min(route.Count,index+25);i++)
            {Vector3 d=route[i]-p;d.y=0;if(d.sqrMagnitude<best){best=d.sqrMagnitude;bestIndex=i;}}
            index=Mathf.Max(index,bestIndex);float deviation=Mathf.Sqrt(best);maxDeviation=Mathf.Max(maxDeviation,deviation);maxSpeed=Mathf.Max(maxSpeed,car.SpeedKmh);
            int targetIndex=index;float look=0;while(targetIndex+1<route.Count&&look<22f){look+=Vector3.Distance(route[targetIndex],route[targetIndex+1]);targetIndex++;}
            Vector3 target=route[targetIndex]-p;target.y=0;float heading=Mathf.Atan2(target.x,target.z)*Mathf.Rad2Deg;
            float alpha=Mathf.DeltaAngle(body.rotation.eulerAngles.y,heading)*Mathf.Deg2Rad;
            float angle=Mathf.Atan2(2f*2.7f*Mathf.Sin(alpha),Mathf.Max(1,target.magnitude))*Mathf.Rad2Deg;
            float limit=car.maximumSteeringAngle/(1f+.00012f*car.SpeedKmh*car.SpeedKmh);
            throttle.SetValue(car,car.SpeedKmh<29f?.5f:0f); steering.SetValue(car,Mathf.Clamp(angle/Mathf.Max(1,limit),-.85f,.85f));
            braking.SetValue(car,car.SpeedKmh>34f);handbrake.SetValue(car,false);
            if(Time.realtimeSinceStartupAsDouble>=nextLog){nextLog=Time.realtimeSinceStartupAsDouble+15;Debug.Log($"NEON RIDGE PIT DRIVE progress={index}/{route.Count} speed={car.SpeedKmh:F1} deviation={deviation:F2}");}
            if(p.y<2400||deviation>9f)Finish(false,"left the pit route or fell");
            else if(index>=route.Count-4)Finish(true,"pit entry and exit reached using wheel physics");
            else if(Time.realtimeSinceStartupAsDouble-start>240)Finish(false,"timeout");
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    private void FixedUpdate()
    {
        if(!ready||done)return;steps++;foreach(var wheel in car.wheels)if(wheel!=null&&wheel.collider!=null&&wheel.collider.GetGroundHit(out _)){grounded++;break;}
    }
    private void Finish(bool pass,string reason)
    {
        if(done)return;done=true;Debug.Log($"NEON RIDGE PIT DRIVE {(pass?"PASS":"FAIL")} {reason}; progress={index}/{route.Count}; maxDeviation={maxDeviation:F2}m; maxSpeed={maxSpeed:F1}; grounded={grounded}/{steps}; one setup teleport and automated input");
        NeonRidgePitDriveValidation.Cleanup();EditorApplication.Exit(pass?0:1);
    }
}
#endif
