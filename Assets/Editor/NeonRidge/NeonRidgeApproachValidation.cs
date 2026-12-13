#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class NeonRidgeApproachValidation
{
    private const string Flag = "NeonRidgeApproachValidation.Active";
    static NeonRidgeApproachValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false)) throw new InvalidOperationException("isolated test already active");
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);SessionState.SetBool(Flag,true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;
    }
    private static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Flag,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("Ridge entrance drive test").AddComponent<NeonRidgeApproachValidationRunner>();
        if(state==PlayModeStateChange.EnteredEditMode)Cleanup();
    }
    public static void Cleanup(){Time.timeScale=1;SessionState.SetBool(Flag,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();}
}
[DefaultExecutionOrder(10000)]
public sealed class NeonRidgeApproachValidationRunner : MonoBehaviour
{
    private PrototypeCarController car;private Rigidbody body;private NeonRidgeSession session;
    private FieldInfo throttle,steering,braking,handbrake;private RigidbodyConstraints constraints;
    private bool ready,driving,stopping,done;private int steps,grounded;private double start;
    private IEnumerator Start()
    {
        yield return null;
        try
        {
            Time.timeScale=2;car=FindFirstObjectByType<PrototypeCarController>();body=car.GetComponent<Rigidbody>();session=car.GetComponent<NeonRidgeSession>();
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;var t=typeof(PrototypeCarController);
            throttle=t.GetField("throttle",flags);steering=t.GetField("steering",flags);braking=t.GetField("braking",flags);handbrake=t.GetField("handbraking",flags);
            if(session==null||throttle==null||steering==null||braking==null||handbrake==null)throw new Exception("missing components");
            constraints=body.constraints;body.constraints=RigidbodyConstraints.FreezeAll;
            body.position=new Vector3(2000f,.8f,650f);body.rotation=Quaternion.Euler(0,90,0);body.linearVelocity=body.angularVelocity=Vector3.zero;
            Physics.SyncTransforms();car.EngineRunning=true;start=Time.realtimeSinceStartupAsDouble;ready=true;
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    private void LateUpdate()
    {
        if(!ready||done)return;
        try
        {
            if(!driving)
            {
                bool road=false,apron=false;
                foreach(var hit in Physics.RaycastAll(new Vector3(2000f,10,650f),Vector3.down,20)) if(hit.collider.name.StartsWith("Roads "))road=true;
                foreach(var hit in Physics.RaycastAll(new Vector3(2012f,10,650f),Vector3.down,20)) if(hit.collider.name=="Raceway entrance apron")apron=true;
                if(road&&apron){body.constraints=constraints;body.WakeUp();driving=true;Debug.Log("NEON RIDGE APPROACH started: streamed road and apron present");}
                else if(Time.realtimeSinceStartupAsDouble-start>120)Finish(false,"road/apron did not load");
                return;
            }
            if(body.position.x>=2011f)stopping=true;
            throttle.SetValue(car,stopping?0f:.45f);steering.SetValue(car,0f);braking.SetValue(car,stopping);handbrake.SetValue(car,false);
            if(body.position.y < -2)Finish(false,"fell below road");
            else if(stopping && car.SpeedKmh<2f)
            {
                Vector3 atGate=body.position;
                if(grounded==0||!session.OpenEntrance()||!session.StartRace()||!session.Leave()||Vector3.Distance(body.position,atGate)>.05f)Finish(false,"entrance or return failed");
                else Finish(true,"road to apron, session start and return");
            }
            else if(Time.realtimeSinceStartupAsDouble-start>120)Finish(false,"drive timed out");
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    private void FixedUpdate()
    {
        if(!driving||done)return;steps++;foreach(var wheel in car.wheels)if(wheel!=null&&wheel.collider!=null&&wheel.collider.GetGroundHit(out _)){grounded++;break;}
    }
    private void Finish(bool pass,string reason)
    {
        if(done)return;done=true;Debug.Log($"NEON RIDGE APPROACH {(pass?"PASS":"FAIL")} {reason}; x={(body!=null?body.position.x:0):F2}; grounded={grounded}/{steps}; one setup teleport and automated input, no keyboard interaction");
        NeonRidgeApproachValidation.Cleanup();EditorApplication.Exit(pass?0:1);
    }
}
#endif
