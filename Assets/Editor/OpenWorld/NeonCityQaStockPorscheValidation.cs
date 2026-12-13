#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

// Explicit asynchronous native Editor initialization control. It uses normal
// saved-world Play Mode/Awake/Start, not a hand-built vehicle or manual lifecycle.
// This does not render/certify Windows Full14, driving, pixels or frame rate.
[InitializeOnLoad]
public static class NeonCityQaStockPorscheValidation
{
    const string Marker="NeonDistrict.CityStockPorsche.NativeValidation",StateKey=Marker+".State";
    const string World="Assets/OpenWorld/NeonDistrictOpenWorld.unity",OutputFlag="-neon-city-stock-porsche-validation";
    [Serializable] public sealed class SceneRow{public string path;public bool loaded,active;}
    [Serializable] public sealed class Pin{public string path,sha256;}
    [Serializable] public sealed class State
    {
        public string utc,output,error;public bool passed,runtimeCompleted,restored,sourceUnchanged,priorIsolation;
        public bool ordinaryForwardingSpyPassed,isolatedSpyPassed,invalidRequestFailedClosed;
        public int actualInitializationControls,negativeControls,dampingPositiveTransitions,dampingRejectedControls;public bool dampingPhasePolicyPassed,startupNormalLifecycleSettled;public int startupFrameBefore,startupFrameAfter;public long startupPhysicsBefore,startupPhysicsAfter;public string startupProfileVehicleId,startupSelectedVehicleId;public long runtimeForwardedPreferenceCalls;
        public List<string> cases=new List<string>();public List<SceneRow> scenes=new List<SceneRow>();public List<Pin> pins=new List<Pin>();
        public NeonCityQaVehicleWitness.Snapshot initial,final,activePhysics,refrozenPhysics;public string scope="Actual canonical saved-world native Play Mode initialization and spy preference controls only. No Windows Full14, pixel or FPS acceptance.";
    }
    static NeonCityQaStockPorscheValidation()
    {EditorApplication.playModeStateChanged-=Changed;EditorApplication.playModeStateChanged+=Changed;if(SessionState.GetBool(Marker,false)&&!EditorApplication.isPlayingOrWillChangePlaymode)EditorApplication.delayCall+=Finish;}
    static void Need(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
    static string Hash(string file){using(var sha=SHA256.Create())using(var stream=File.OpenRead(file))return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
    static void Save(State state){SessionState.SetString(StateKey,JsonUtility.ToJson(state));File.WriteAllText(Path.Combine(state.output,"Stock-Porsche-Native-Initialization.json"),JsonUtility.ToJson(state,true));}
    public static void Run()
    {
        State state=null;
        try
        {
            NeonMapEditorProjectGuard.Require();Need(Application.isBatchMode&&!Application.isPlaying&&!EditorApplication.isPlayingOrWillChangePlaymode,"Cold nonplaying batch Editor required");
            Need(!SessionState.GetBool(Marker,false)&&!SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false),"Existing validation isolation must not be disturbed");
            var args=Environment.GetCommandLineArgs();Need(Array.IndexOf(args,"-quit")<0&&Array.IndexOf(args,"-nographics")<0,"Asynchronous native Play Mode fixture requires no -quit and real graphics");Need(NeonCityQaPlayerPrefs.CheckArguments(args,out var reason),reason);int at=Array.IndexOf(args,OutputFlag);
            Need(at>=0&&at+1<args.Length&&Path.IsPathRooted(args[at+1]),"Absolute fresh native validation output required");
            var output=Path.GetFullPath(args[at+1]);var project=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            Need(output.StartsWith(Path.Combine(project,"Projektmaterial")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&!Directory.Exists(output),"Fresh MAIN/Projektmaterial output required");
            for(int i=0;i<SceneManager.sceneCount;i++)Need(!SceneManager.GetSceneAt(i).isDirty,"Dirty scene prevents initialization validation");
            var setup=EditorSceneManager.GetSceneManagerSetup();if(setup.Length==0){EditorSceneManager.OpenScene(World,OpenSceneMode.Single);setup=EditorSceneManager.GetSceneManagerSetup();}
            Need(setup.Length>0&&setup.All(s=>!string.IsNullOrEmpty(s.path)),"Saved restorable source scene setup required");Directory.CreateDirectory(output);
            state=new State{utc=DateTime.UtcNow.ToString("o"),output=output,priorIsolation=false};foreach(var s in setup)state.scenes.Add(new SceneRow{path=s.path,loaded=s.isLoaded,active=s.isActive});
            var paths=new HashSet<string>(StringComparer.Ordinal){World};foreach(var s in setup)paths.Add(s.path);
            foreach(var file in Directory.GetFiles("Assets/Scripts","*.cs",SearchOption.AllDirectories))paths.Add(file.Replace('\\','/'));
            foreach(var file in Directory.GetFiles("Assets/Editor/OpenWorld","*.cs",SearchOption.TopDirectoryOnly))paths.Add(file.Replace('\\','/'));
            var prefab=Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(NeonCityQaPlayerPrefs.VehicleId));Need(prefab!=null,"Existing canonical Porsche prefab missing");
            foreach(string dependency in AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(prefab),true))if(File.Exists(dependency))paths.Add(dependency);
            foreach(string file in paths.OrderBy(p=>p,StringComparer.Ordinal))state.pins.Add(new Pin{path=file,sha256=Hash(file)});
            SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);SpyControls(state);Save(state);
            SessionState.SetBool(Marker,true);EditorSceneManager.OpenScene(World,OpenSceneMode.Single);EditorApplication.EnterPlaymode();
        }
        catch(Exception e)
        {
            Debug.LogException(e);if(state!=null){state.error=e.ToString();Save(state);SessionState.SetBool(Marker,true);Finish();}
            else EditorApplication.Exit(1);
        }
    }
    sealed class Spy:NeonCityQaPlayerPrefs.Backend
    {
        public readonly Dictionary<string,object> data=new Dictionary<string,object>();public int calls,saves;
        public int GetInt(string k,int d){calls++;return data.TryGetValue(k,out var v)&&v is int n?n:d;}
        public float GetFloat(string k,float d){calls++;return data.TryGetValue(k,out var v)&&v is float n?n:d;}
        public string GetString(string k,string d){calls++;return data.TryGetValue(k,out var v)&&v is string n?n:d;}
        public bool HasKey(string k){calls++;return data.ContainsKey(k);}public void SetInt(string k,int v){calls++;data[k]=v;}public void SetFloat(string k,float v){calls++;data[k]=v;}public void SetString(string k,string v){calls++;data[k]=v;}
        public void DeleteKey(string k){calls++;data.Remove(k);}public void DeleteAll(){calls++;data.Clear();}public void Save(){calls++;saves++;}
    }
    static void SpyControls(State state)
    {
        var args=Environment.GetCommandLineArgs();var plain=args.Where(a=>a!=NeonCityQaPlayerPrefs.Flag).ToArray();var spy=new Spy();spy.data[NeonCityQaPlayerPrefs.ActiveKey]="bmw_m4_g82";
        using(NeonCityQaPlayerPrefs.BeginNativeValidation(plain,spy))
        {
            Need(!NeonCityQaPlayerPrefs.Isolated,"Normal forwarding was isolated");Need(NeonEditorTestPlayerPrefs.GetString(NeonCityQaPlayerPrefs.ActiveKey)=="bmw_m4_g82","Normal Editor wrapper did not forward exact spy value");
            NeonEditorTestPlayerPrefs.SetInt("integer",7);Need(NeonEditorTestPlayerPrefs.GetInt("integer")==7,"Normal int roundtrip changed");
            NeonCityQaPlayerPrefs.SetFloat("float",1.25f);Need(NeonCityQaPlayerPrefs.GetFloat("float")==1.25f,"Normal float roundtrip changed");NeonEditorTestPlayerPrefs.SetString("string","x");Need(NeonEditorTestPlayerPrefs.GetString("string")=="x"&&NeonEditorTestPlayerPrefs.HasKey("string"),"Normal string/HasKey forwarding changed");
            NeonEditorTestPlayerPrefs.DeleteKey("string");Need(!NeonEditorTestPlayerPrefs.HasKey("string"),"Normal delete changed");NeonEditorTestPlayerPrefs.Save();NeonCityQaPlayerPrefs.DeleteAll();Need(spy.calls>0&&spy.saves==1&&spy.data.Count==0,"Normal forward spy did not observe exact APIs");
        }
        state.ordinaryForwardingSpyPassed=true;state.cases.Add("normal-forwarding-all-preference-APIs-spy-only");
        spy=new Spy();spy.data[NeonCityQaPlayerPrefs.ActiveKey]="bmw_m4_g82";spy.data["NeonDistrict.VehicleTuning.Engine"]=3;
        using(NeonCityQaPlayerPrefs.BeginNativeValidation(args,spy))
        {
            Need(NeonCityQaPlayerPrefs.Isolated&&NeonCityQaPlayerPrefs.LaunchValid,"Explicit supported QA isolation missing");Need(NeonEditorTestPlayerPrefs.GetString(NeonCityQaPlayerPrefs.ActiveKey)==NeonCityQaPlayerPrefs.VehicleId,"Porsche was not seeded before reads");
            Need(NeonEditorTestPlayerPrefs.GetInt("NeonDistrict.VehicleTuning.Engine",0)==0,"Contaminated backend engine read leaked");NeonEditorTestPlayerPrefs.SetInt("integer",9);Need(NeonEditorTestPlayerPrefs.GetInt("integer")==9,"Memory int failed");NeonCityQaPlayerPrefs.SetFloat("float",2.5f);Need(NeonCityQaPlayerPrefs.GetFloat("float")==2.5f,"Memory float failed");NeonEditorTestPlayerPrefs.SetString("string","memory");Need(NeonEditorTestPlayerPrefs.GetString("string")=="memory"&&NeonEditorTestPlayerPrefs.HasKey("string"),"Memory string failed");NeonEditorTestPlayerPrefs.DeleteKey("string");Need(!NeonEditorTestPlayerPrefs.HasKey("string"),"Memory delete failed");NeonEditorTestPlayerPrefs.Save();NeonCityQaPlayerPrefs.DeleteAll();Need(!NeonCityQaPlayerPrefs.HasKey("integer")&&spy.calls==0,"Isolated API forwarded to backend");
        }
        state.isolatedSpyPassed=true;state.cases.Add("isolated-all-preference-APIs-contaminated-backend-zero-calls");
        using(NeonCityQaPlayerPrefs.BeginNativeValidation(new[]{NeonCityQaPlayerPrefs.Flag},spy))
        {Need(NeonCityQaPlayerPrefs.Isolated&&!NeonCityQaPlayerPrefs.LaunchValid,"Malformed explicit request did not fail closed");Need(NeonEditorTestPlayerPrefs.GetString(NeonCityQaPlayerPrefs.ActiveKey)==NeonCityQaPlayerPrefs.VehicleId&&spy.calls==0,"Malformed request fell back to backend");}
        state.invalidRequestFailedClosed=true;state.cases.Add("missing-mode-and-mute-rejected-with-zero-backend-calls");
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void InstallRuntime()
    {if(Application.isEditor&&Application.isBatchMode&&Application.isPlaying&&SessionState.GetBool(Marker,false))new GameObject("Owned native stock Porsche initialization control").AddComponent<NeonCityQaStockPorscheRuntimeValidation>();}
    public static State Current()=>JsonUtility.FromJson<State>(SessionState.GetString(StateKey,""));
    public static void RuntimeFinished(State state){Save(state);EditorApplication.isPlaying=false;}
    static void Changed(PlayModeStateChange change){if(change==PlayModeStateChange.EnteredEditMode&&SessionState.GetBool(Marker,false))EditorApplication.delayCall+=Finish;}
    static void Finish()
    {
        if(!SessionState.GetBool(Marker,false)||EditorApplication.isPlayingOrWillChangePlaymode)return;
        var state=Current();bool ok=state!=null&&state.runtimeCompleted&&state.passed;
        try
        {
            Need(state!=null,"Retained native validation state missing");
            EditorSceneManager.RestoreSceneManagerSetup(state.scenes.Select(s=>new SceneSetup{path=s.path,isLoaded=s.loaded,isActive=s.active}).ToArray());
            var actual=EditorSceneManager.GetSceneManagerSetup();state.restored=actual.Length==state.scenes.Count&&actual.Select((s,i)=>s.path==state.scenes[i].path&&s.isLoaded==state.scenes[i].loaded&&s.isActive==state.scenes[i].active).All(v=>v);Need(state.restored,"Original scene setup not restored");
            state.sourceUnchanged=state.pins.All(p=>File.Exists(p.path)&&Hash(p.path)==p.sha256);Need(state.sourceUnchanged,"Pinned source/vehicle dependencies changed");
        }
        catch(Exception e){ok=false;if(state!=null)state.error=(state.error??"")+"\nCleanup: "+e;Debug.LogException(e);}
        finally
        {
            SessionState.SetBool(Marker,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,state!=null&&state.priorIsolation);NeonEditorTestPlayerPrefs.ClearMemory();
            if(state!=null){state.passed=ok&&state.restored&&state.sourceUnchanged;Save(state);}EditorApplication.Exit(state!=null&&state.passed?0:1);
        }
    }
}
public sealed class NeonCityQaStockPorscheRuntimeValidation:MonoBehaviour
{
    IEnumerator Start()
    {
        var state=NeonCityQaStockPorscheValidation.Current();var stack=new Stack<IEnumerator>();stack.Push(Check(state));
        while(stack.Count>0)
        {
            object value=null;bool more=false;Exception error=null;try{more=stack.Peek().MoveNext();if(more)value=stack.Peek().Current;}catch(Exception e){error=e;}
            if(error!=null){state.error=error.ToString();state.passed=false;Debug.LogException(error);break;}if(!more){stack.Pop();continue;}if(value is IEnumerator nested)stack.Push(nested);else yield return value;
        }
        state.runtimeCompleted=true;state.runtimeForwardedPreferenceCalls=NeonCityQaPlayerPrefs.ForwardedCalls;state.passed&=state.runtimeForwardedPreferenceCalls==0;NeonCityQaStockPorscheValidation.RuntimeFinished(state);
    }
    static void Need(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
    static void Rejected(Action action,NeonCityQaStockPorscheValidation.State state,string name)
    {bool rejected=false;try{action();}catch(InvalidOperationException){rejected=true;}Need(rejected,"Negative control was accepted: "+name);state.negativeControls++;state.cases.Add(name);}
    static void DampingRejected(Action action,NeonCityQaStockPorscheValidation.State state,string name)
    {bool rejected=false;try{action();}catch(InvalidOperationException){rejected=true;}Need(rejected,"Damping phase negative control was accepted: "+name);state.dampingRejectedControls++;state.cases.Add(name);}
    IEnumerator Check(NeonCityQaStockPorscheValidation.State state)
    {
        double deadline=Time.realtimeSinceStartupAsDouble+420;PrototypeCarController car=null;
        while(NeonWorldLoading.IsLoading||(car=FindFirstObjectByType<PrototypeCarController>())==null||!car.enabled||Time.timeScale<=0)
        {Need(Time.realtimeSinceStartupAsDouble<deadline,"Native actual-world startup timeout");yield return null;}
        state.startupFrameBefore=Time.frameCount;state.startupPhysicsBefore=car.PhysicsStepIndex;
        yield return NeonCityQaVehicleWitness.AwaitNormalStockStartup(car,deadline);
        state.startupFrameAfter=Time.frameCount;state.startupPhysicsAfter=car.PhysicsStepIndex;state.startupProfileVehicleId=car.GetComponent<NeonTuningProfile>().VehicleId;state.startupSelectedVehicleId=car.GetComponent<VillaVehicleSelection>().ActiveVehicleId;
        state.startupNormalLifecycleSettled=state.startupFrameAfter>=state.startupFrameBefore+2&&state.startupPhysicsAfter>=state.startupPhysicsBefore+2&&state.startupProfileVehicleId==NeonCityQaPlayerPrefs.VehicleId&&state.startupSelectedVehicleId==state.startupProfileVehicleId&&!NeonWorldLoading.IsLoading&&Time.timeScale>0&&car.isActiveAndEnabled;
        Need(state.startupNormalLifecycleSettled,"Normal Start/Update profile and native physics startup did not settle");
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();var camera=follow!=null?follow.GetComponent<Camera>():null;Need(camera!=null,"Actual production camera missing");
        for(int i=0;i<8;i++)yield return null;
        car.ClearDriverInput();car.enabled=false;var body=car.GetComponent<Rigidbody>();body.isKinematic=true;body.linearVelocity=body.angularVelocity=Vector3.zero;
        state.initial=NeonCityQaVehicleWitness.Capture(car,camera);NeonCityQaVehicleWitness.AssertInitializedStock(state.initial,true,false);state.actualInitializationControls++;state.cases.Add("actual-saved-world-Awake-Start-stock-Porsche-source-mesh-four-wheels");
        // Exercise normal lifecycle instead of invoking private callbacks or
        // replacing WheelCollider physics. The QA fixture keeps its stopped
        // Rigidbody kinematic; actual production FixedUpdate still executes.
        Need(!state.initial.controllerActiveAndEnabled&&state.initial.dampingPolicyVerified,"Initial frozen authored damping missing");
        long beforeStep=car.PhysicsStepIndex;car.enabled=true;
        DampingRejected(()=>NeonCityQaVehicleWitness.AssertInitializedStock(NeonCityQaVehicleWitness.Capture(car,camera),true,false),state,"enabled-before-first-native-fixed-step-damping-rejected");
        double physicsDeadline=Time.realtimeSinceStartupAsDouble+15;
        while(car.PhysicsStepIndex<beforeStep+2){Need(car.enabled&&Time.timeScale>0&&Time.realtimeSinceStartupAsDouble<physicsDeadline,"Actual production fixed-step damping initialization timeout");yield return new WaitForFixedUpdate();}
        state.activePhysics=NeonCityQaVehicleWitness.Capture(car,camera);NeonCityQaVehicleWitness.AssertSameInitializedConfig(state.initial,state.activePhysics,true,false);
        Need(state.activePhysics.controllerActiveAndEnabled&&state.activePhysics.physicsStepIndex>=beforeStep+2&&state.activePhysics.dampingPolicyVerified,"Actual enabled stock fixed-step damping missing");state.dampingPositiveTransitions++;state.cases.Add("actual-production-fixed-step-applied-stock-damping-canonical-config-identical");
        var dampingWheel=car.wheels[0].collider;float activeDamping=dampingWheel.wheelDampingRate;dampingWheel.wheelDampingRate=activeDamping+.001f;
        DampingRejected(()=>NeonCityQaVehicleWitness.AssertSameInitializedConfig(state.initial,NeonCityQaVehicleWitness.Capture(car,camera),true,false),state,"actual-enabled-wheel-damping-tamper-rejected");dampingWheel.wheelDampingRate=activeDamping;
        car.enabled=false;state.refrozenPhysics=NeonCityQaVehicleWitness.Capture(car,camera);NeonCityQaVehicleWitness.AssertSameInitializedConfig(state.initial,state.refrozenPhysics,true,false);
        Need(!state.refrozenPhysics.controllerActiveAndEnabled&&state.refrozenPhysics.dampingPolicyVerified,"Actual OnDisable authored damping restoration missing");state.dampingPositiveTransitions++;state.cases.Add("actual-controller-OnDisable-restored-authored-damping-canonical-config-identical");
        float frozenDamping=dampingWheel.wheelDampingRate;dampingWheel.wheelDampingRate=frozenDamping+.001f;
        DampingRejected(()=>NeonCityQaVehicleWitness.AssertSameInitializedConfig(state.initial,NeonCityQaVehicleWitness.Capture(car,camera),true,false),state,"actual-disabled-wheel-damping-tamper-rejected");dampingWheel.wheelDampingRate=frozenDamping;
        state.dampingPhasePolicyPassed=state.dampingPositiveTransitions==2&&state.dampingRejectedControls==3;
        var tuning=car.GetComponent<VehicleTuning>();tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Engine,1);
        Rejected(()=>NeonCityQaVehicleWitness.AssertInitializedStock(NeonCityQaVehicleWitness.Capture(car,camera),true,false),state,"actual-legacy-engine-memory-mutation-rejected");tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Engine,0);
        float brake=car.brakeTorque;car.brakeTorque=brake+1;Rejected(()=>NeonCityQaVehicleWitness.AssertSameInitializedConfig(state.initial,NeonCityQaVehicleWitness.Capture(car,camera),true,false),state,"actual-controller-physics-config-drift-rejected");car.brakeTorque=brake;
        var selected=car.transform.Find("Selected car - "+NeonCityQaPlayerPrefs.VehicleId);var renderer=selected.GetComponentsInChildren<MeshRenderer>().First(r=>r.enabled);renderer.enabled=false;
        Rejected(()=>NeonCityQaVehicleWitness.AssertSameInitializedConfig(state.initial,NeonCityQaVehicleWitness.Capture(car,camera),true,false),state,"actual-source-renderer-hidden-drift-rejected");renderer.enabled=true;
        var filters=selected.GetComponentsInChildren<MeshFilter>(true);var filter=filters.First(f=>f.sharedMesh!=null);var original=filter.sharedMesh;var other=filters.First(f=>f.sharedMesh!=null&&f.sharedMesh!=original).sharedMesh;filter.sharedMesh=other;
        Rejected(()=>NeonCityQaVehicleWitness.AssertSameInitializedConfig(state.initial,NeonCityQaVehicleWitness.Capture(car,camera),true,false),state,"actual-source-mesh-reference-variant-drift-rejected");filter.sharedMesh=original;
        bool cameraEnabled=camera.enabled;camera.enabled=false;Rejected(()=>NeonCityQaVehicleWitness.AssertInitializedStock(NeonCityQaVehicleWitness.Capture(car,camera),true,false),state,"actual-camera-disabled-rejected");camera.enabled=cameraEnabled;
        state.final=NeonCityQaVehicleWitness.Capture(car,camera);NeonCityQaVehicleWitness.AssertSameInitializedConfig(state.initial,state.final,true,false);state.actualInitializationControls++;state.cases.Add("all-native-negative-control-state-restored-to-original-stock");
        var selection=car.GetComponent<VillaVehicleSelection>();var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",BindingFlags.Instance|BindingFlags.NonPublic);Need((bool)apply.Invoke(selection,new object[]{"bmw_m4_g82",false}),"Existing alternate source vehicle unavailable for late drift control");for(int i=0;i<3;i++)yield return null;
        Rejected(()=>NeonCityQaVehicleWitness.AssertInitializedStock(NeonCityQaVehicleWitness.Capture(car,camera),true,false),state,"actual-existing-selector-late-vehicle-change-rejected");
        Need(NeonCityQaPlayerPrefs.ForwardedCalls==0,"Native initialization touched preference backend");state.passed=state.ordinaryForwardingSpyPassed&&state.isolatedSpyPassed&&state.invalidRequestFailedClosed&&state.actualInitializationControls==2&&state.negativeControls==6&&state.dampingPhasePolicyPassed&&state.dampingPositiveTransitions==2&&state.dampingRejectedControls==3&&state.startupNormalLifecycleSettled;
    }
}
#endif
