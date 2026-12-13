#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using Unity.Collections;
using Unity.Jobs;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Explicit fresh batch-only lifecycle controls. No scene/source/asset is saved.
// Reflection enters the installed production private state machine; expectations
// use independent native component snapshots, not source text or regex checks.
[InitializeOnLoad]
public static class NeonPerformanceStagedControls
{
    const string Active="Neon.PerformanceControls.Active", Phase="Neon.PerformanceControls.Phase", Data="Neon.PerformanceControls.Data", Output="Neon.PerformanceControls.Output";
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic;
    static readonly Type PendingType=typeof(NeonWorldStreamer).GetNestedType("PendingChunk",BindingFlags.NonPublic);
    static readonly List<GameObject> owned=new List<GameObject>();
    static IEnumerator tests;static Report report;static double deadline;static bool expectUnconfiguredAwake;
    [Serializable] public sealed class Pin{public string path,sha256;}
    [Serializable] public sealed class Row{public string name,evidence;public bool passed;}
    [Serializable] public sealed class NativeLog{public string type,message,stack;public int frame;}
    [Serializable] public sealed class Kind{public string type;public int count;}
    [Serializable] public sealed class Inventory{public string id,path,category;public int renderers,lights,unknownBehaviours;public bool eligible;public List<Kind> behaviours=new List<Kind>();}
    [Serializable] public sealed class Report{public int format=1;public string utc,error,scope="Native pending-publication, exact renderer/light-state, cancellation and generated-mesh job ownership controls only; not world geometry/physics or Windows/FPS approval.";public bool completed,passed,enteredActualPlayMode,worldPhysicsApproval=false,fpsMeasured=false;public int expectedUnconfiguredAwakeErrors;public List<NativeLog> unexpectedLogs=new List<NativeLog>();public List<Pin> sourcePins=new List<Pin>();public List<Row> controls=new List<Row>();public List<Inventory> prefabs=new List<Inventory>();}
    static NeonPerformanceStagedControls(){Application.logMessageReceived+=ObserveLog;EditorApplication.playModeStateChanged+=Changed;if(SessionState.GetBool(Active,false))EditorApplication.delayCall+=Resume;}
    public static void Run()
    {
        if(!Application.isBatchMode||Application.isPlaying||SessionState.GetBool(Active,false))throw new InvalidOperationException("Fresh batch Editor invocation required");
        string output=Arg("-neon-performance-controls-report");string prefix=Path.GetFullPath("WorldRecovery20261115").TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if(string.IsNullOrEmpty(output)||!Path.GetFullPath(output).StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||File.Exists(output))throw new InvalidOperationException("Fresh WorldRecovery20261115 report path required");
        for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Refuse to replace an unsaved scene");
        report=new Report{utc=DateTime.UtcNow.ToString("o")};
        foreach(string p in new[]{"Assets/OpenWorld/NeonWorldStreamer.cs","Assets/Scripts/OpenWorld/NeonMapUrbanLayout.Buildings.cs","Assets/Scripts/OpenWorld/NeonMapVegetation.cs","Assets/Scripts/OpenWorld/OpenWorldLandscape.cs","Assets/Editor/OpenWorld/NeonPerformanceStagedControls.cs"})report.sourcePins.Add(new Pin{path=p,sha256=Hash(p)});
        SessionState.SetString(Output,output);SessionState.SetString(Data,JsonUtility.ToJson(report));SessionState.SetString(Phase,"run");SessionState.SetBool(Active,true);
        // This process is an explicit disposable native fixture. Enter an empty
        // unsaved scene so the real game bootstrap scene is never started.
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);EditorApplication.EnterPlaymode();
    }
    static void ObserveLog(string message,string stack,LogType type)
    {
        if(!SessionState.GetBool(Active,false)||(type!=LogType.Error&&type!=LogType.Exception&&type!=LogType.Assert))return;
        if(report==null)report=JsonUtility.FromJson<Report>(SessionState.GetString(Data,""));
        if(expectUnconfiguredAwake&&type==LogType.Error&&message=="Open world requires a player and shared ground and road materials.")report.expectedUnconfiguredAwakeErrors++;
        else report.unexpectedLogs.Add(new NativeLog{type=type.ToString(),message=message,stack=stack,frame=Time.frameCount});
        SessionState.SetString(Data,JsonUtility.ToJson(report));
    }
    static void Changed(PlayModeStateChange state){if(!SessionState.GetBool(Active,false))return;if(state==PlayModeStateChange.EnteredPlayMode)Resume();if(state==PlayModeStateChange.EnteredEditMode&&SessionState.GetString(Phase,"")=="finish")FinalizeReport();}
    static void Resume()
    {
        if(!SessionState.GetBool(Active,false))return;
        if(SessionState.GetString(Phase,"")=="finish"){if(!EditorApplication.isPlayingOrWillChangePlaymode)FinalizeReport();return;}
        if(!Application.isPlaying||tests!=null)return;
        if(report==null)report=JsonUtility.FromJson<Report>(SessionState.GetString(Data,""));report.enteredActualPlayMode=true;deadline=EditorApplication.timeSinceStartup+120;tests=Controls();EditorApplication.update+=Tick;
    }
    static void Tick()
    {
        try{if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("Native lifecycle controls exceeded120seconds");if(tests.MoveNext())return;report.completed=true;report.passed=report.unexpectedLogs.Count==0;if(!report.passed)report.error="Unexpected native Error/Exception/Assert logged";Finish();}
        catch(Exception e){report.error=e.ToString();report.passed=false;Finish();}
    }
    static void Finish()
    {
        EditorApplication.update-=Tick;try{(tests as IDisposable)?.Dispose();}catch(Exception e){report.error+="\nDispose: "+e;report.passed=false;}tests=null;
        foreach(var go in owned)if(go!=null)Object.DestroyImmediate(go);owned.Clear();SessionState.SetString(Data,JsonUtility.ToJson(report));SessionState.SetString(Phase,"finish");EditorApplication.ExitPlaymode();
    }
    static void FinalizeReport()
    {
        report=JsonUtility.FromJson<Report>(SessionState.GetString(Data,""));try{foreach(var p in report.sourcePins)Require(Hash(p.path)==p.sha256,"Installed source changed during native controls: "+p.path);}catch(Exception e){report.error+="\n"+e;report.passed=false;}
        if(report.unexpectedLogs.Count!=0){report.passed=false;report.error+="\nUnexpected native Error/Exception/Assert count="+report.unexpectedLogs.Count;}
        string output=SessionState.GetString(Output,"");Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(report,true));SessionState.SetBool(Active,false);SessionState.EraseString(Phase);EditorApplication.Exit(report.completed&&report.passed?0:1);
    }
    static IEnumerator Controls()
    {
        Require(NeonMapRebuildMode.Enabled&&!NeonMapUrbanGeometryCache.DiagnosticLiveGeometry&&!NeonUrbanSpatialStaticBatching.Enabled,"Normal registered-city optimization conditions required");
        InventoryPrefabs();
        foreach(bool emergency in new[]{false,true})
        {
            var f=new Fixture();var city=f.Child("Registered passive city");var sibling=f.Child("Earlier landscape sibling");
            var states=new List<State>();for(int i=0;i<4;i++)states.Add(State.Render(city.transform,"State"+i,(i&1)==0,(i&2)!=0));states.Add(State.Lamp(city.transform,"Enabled lamp",true,13.25f));states.Add(State.Lamp(city.transform,"Disabled lamp",false,7.75f));
            NeonWorldStreamer.RegisterPendingUrbanRoot(city.transform);foreach(var s in states)s.Hidden();Require(!Get<bool>(f.work,"requiresFullVisibilityScan"),"Passive city unexpectedly ineligible");
            var delivered=State.Render(city.transform,"Delivered facade",true,false);NeonWorldStreamer.RegisterPendingUrbanContent(delivered.component.transform);delivered.Hidden();states.Add(delivered);
            var laterSibling=State.Render(sibling.transform,"Deferred earlier sibling",false,false);var lateLamp=State.Lamp(sibling.transform,"Deferred sibling lamp",false,23.5f);Hide(f.work,false);laterSibling.Hidden();lateLamp.Hidden();states.Add(laterSibling);states.Add(lateLamp);
            // Prove the narrow fast path actually omitted the registered branch.
            var unregistered=State.Render(city.transform,"Private unregistered negative probe",true,false);Hide(f.work,false);Require(!((Renderer)unregistered.component).forceRenderingOff,"Registered passive branch was rescanned; optimization control not exercised");Object.DestroyImmediate(unregistered.component.gameObject);
            Set(f.work,"stage",12);Set(f.work,"reconciliation",new ProbeIterator("reconcile",null));
            if(emergency)Call(f.streamer,"BuildProfiled",1,1,false);else Call(f.streamer,"AdvancePending",false);
            Require(!f.streamer.HasPendingBuild&&f.streamer.IsChunkLoaded(new Vector2Int(1,1)),"Half-built chunk published or publication missing");foreach(var s in states)s.Restored();Require(f.streamer.EmergencySupportCount==(emergency?1:0),"Emergency accounting changed");
            var r=(Renderer)states[0].component;bool prior=r.enabled;r.enabled=!prior;Require(!states[0].Matches(),"Native state comparator accepted changed enabled bit");r.enabled=prior;bool off=r.forceRenderingOff;r.forceRenderingOff=!off;Require(!states[0].Matches(),"Native state comparator accepted changed forceRenderingOff bit");r.forceRenderingOff=off;
            var l=(Light)states[4].component;float range=l.range;l.range=range+1;Require(!states[4].Matches(),"Native state comparator accepted changed light range");l.range=range;
            Pass(emergency?"EMERGENCY_PUBLICATION":"PENDING_PUBLICATION","Real final publication preserved original enabled/disabled/force-off renderers and enabled/disabled light ranges; delivered facade and deferred earlier sibling were hidden; private state mutations rejected.");Object.Destroy(f.owner);while(f.owner!=null)yield return null;
        }
        {
            var f=new Fixture();var city=f.Child("Unknown city");var unknown=city.AddComponent<Camera>();unknown.enabled=false;NeonWorldStreamer.RegisterPendingUrbanRoot(city.transform);Require(Get<bool>(f.work,"requiresFullVisibilityScan"),"Unknown Behaviour failed to retain full scan");var deferred=State.Render(city.transform,"Unknown deferred renderer",true,false);var lamp=State.Lamp(city.transform,"Unknown deferred light",false,19);Hide(f.work,false);deferred.Hidden();lamp.Hidden();Require(!unknown.enabled,"Unknown Behaviour state changed");Pass("UNKNOWN_BEHAVIOUR","Disabled native Camera (Behaviour other than Light) forced original full scan; later descendants hidden without enabling the unknown component.");Object.Destroy(f.owner);while(f.owner!=null)yield return null;
        }
        {
            var f=new Fixture();var city=f.Child("Exception city");NeonWorldStreamer.RegisterPendingUrbanRoot(city.transform);var deferred=State.Render(city.transform,"Unregistered before throw",true,false);Set(f.work,"city",new ThrowIterator());var coroutine=(IEnumerator)Call(f.streamer,"Stream");bool threw=false;try{coroutine.MoveNext();}catch(InvalidOperationException){threw=true;}finally{(coroutine as IDisposable)?.Dispose();}Require(threw,"Native iterator exception negative control did not throw");deferred.Hidden();Require(f.streamer.HasPendingBuild&&!f.streamer.IsChunkLoaded(new Vector2Int(1,1)),"Exception published incomplete chunk");Pass("EXCEPTION_FORCE_SCAN","Real Stream finally forced full visibility hide after a throwing city iterator; no partial publication.");Object.Destroy(f.owner);while(f.owner!=null)yield return null;
        }
        {
            var f=new Fixture();var order=new List<string>();foreach(string field in new[]{"landscape","roads","city","expansion","reconciliation"})Set(f.work,field,new ProbeIterator(field,order));f.streamer.player.position=new Vector3(4500,0,4500);Call(f.streamer,"StreamStep");Require(!f.streamer.HasPendingBuild&&!f.root.activeSelf&&!NeonWorldStreamer.IsPreparingTransform(f.root.transform),"Cancellation retained pending/readiness visibility");Require(string.Join("|",order)=="landscape|roads|city|expansion|reconciliation","Cancellation disposed an outer iterator out of order");while(f.root!=null)yield return null;Pass("CANCEL_PENDING","Real distant-target StreamStep cancelled and disposed all five outer iterators before deferred GameObject destruction.");Object.Destroy(f.owner);while(f.owner!=null)yield return null;
        }
        for(int mode=0;mode<3;mode++)
        {
            bool withStreamer=mode!=0;var f=withStreamer?new Fixture():null;var owner=withStreamer?f.owner:New("Whole hierarchy job owner");var child=new GameObject("Generated collision mesh child");child.transform.SetParent(withStreamer?f.root.transform:owner.transform,false);
            var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");Require(bank!=null&&bank.species.Length>0,"Actual forest source bank missing");var mesh=NeonForestCollisionMesh.Build(new[]{new NeonForestLayout.Tree{position=Vector3.zero,height=10,width=1,yaw=17,species=0}},bank);var generated=child.AddComponent<OpenWorldGeneratedMesh>();generated.mesh=mesh;
            var witness=new NativeArray<int>(1,Allocator.Persistent);JobHandle handle=default;
            try
            {
                var bake=(JobHandle)typeof(OpenWorldLandscape).GetMethod("BakeCollider",Hidden).Invoke(null,new object[]{mesh});var slow=new OwnershipWitness{completed=witness}.Schedule();handle=JobHandle.CombineDependencies(bake,slow);generated.TrackCollisionPreparation(handle);
                bool rejected=false;try{int read=witness[0];}catch(InvalidOperationException){rejected=true;}Require(rejected,"Unity native safety did not reject reading an uncompleted worker witness");
                var order=new List<string>();if(withStreamer){Set(f.work,"landscape",new ProbeIterator("landscape",order));Set(f.work,"roads",new ProbeIterator("roads",order));}
                var destroyTarget=mode==2?f.root:owner;if(mode==2){f.streamer.player.position=new Vector3(4500,0,4500);Call(f.streamer,"StreamStep");Require(!f.streamer.HasPendingBuild,"Worker cancellation retained pending state");}else Object.Destroy(owner);while(destroyTarget!=null)yield return null;
                // Do not call Complete before these checks: the production SAME
                // OpenWorldGeneratedMesh OnDestroy must have completed it.
                Require(handle.IsCompleted&&witness[0]==1,"Whole owner destruction failed to complete tracked worker fence");if(withStreamer)Require(string.Join("|",order)=="landscape|roads","Whole owner/cancellation failed to dispose production outer iterators");while(mesh!=null||child!=null)yield return null;Require(mesh==null&&child==null,"Generated native mesh/child leaked after whole owner destruction");Pass(mode==2?"CANCEL_WORKER_MESH_OWNER":withStreamer?"STREAMER_WHOLE_OWNER_JOB":"DIRECT_WHOLE_OWNER_JOB","Actual Physics.BakeMesh plus queued native worker witness completed before same-owner generated Mesh destruction; no reliance on parent/child callback order.");if(mode==2){Object.Destroy(owner);while(owner!=null)yield return null;}
            }
            finally{handle.Complete();if(witness.IsCreated)witness.Dispose();if(owner!=null)Object.DestroyImmediate(owner);if(mesh!=null)Object.DestroyImmediate(mesh);}
        }
    }
    struct OwnershipWitness:IJob{public NativeArray<int> completed;public void Execute(){System.Threading.Thread.Sleep(50);completed[0]=1;}}
    sealed class ProbeIterator:IEnumerator,IDisposable{readonly string name;readonly List<string> order;public ProbeIterator(string n,List<string> o){name=n;order=o;}public object Current=>null;public bool MoveNext()=>false;public void Reset()=>throw new NotSupportedException();public void Dispose(){order?.Add(name);}}
    sealed class ThrowIterator:IEnumerator{public object Current=>null;public bool MoveNext()=>throw new InvalidOperationException("Owned fixture city failure");public void Reset()=>throw new NotSupportedException();}
    sealed class Fixture
    {
        public GameObject owner,root;public NeonWorldStreamer streamer;public object work;
        public Fixture(){owner=New("Owned native streamer lifecycle fixture");int errorsBefore=report.expectedUnconfiguredAwakeErrors;expectUnconfiguredAwake=true;try{streamer=owner.AddComponent<NeonWorldStreamer>();}finally{expectUnconfiguredAwake=false;}Require(report.expectedUnconfiguredAwakeErrors==errorsBefore+1,"Expected exactly one narrowly scoped unconfigured Awake error");streamer.enabled=false;var target=new GameObject("Owned observation target");target.transform.SetParent(owner.transform,false);target.transform.position=new Vector3(-3500,0,-3500);streamer.player=target.transform;root=new GameObject("Preparing fixture chunk");root.transform.SetParent(owner.transform,false);work=Activator.CreateInstance(PendingType,true);Set(work,"root",root);Set(work,"rootKey",root.transform);Set(work,"cell",new Vector2Int(1,1));Set(work,"stage",5);Set(streamer,"pending",work);((HashSet<Transform>)typeof(NeonWorldStreamer).GetField("preparingRoots",Hidden).GetValue(null)).Add(root.transform);((IDictionary)typeof(NeonWorldStreamer).GetField("preparingChunks",Hidden).GetValue(null)).Add(root.transform,work);}
        public GameObject Child(string name){var go=new GameObject(name);go.transform.SetParent(root.transform,false);return go;}
    }
    sealed class State
    {
        public Component component;bool enabled,forceOff;float range;
        public static State Render(Transform parent,string name,bool enabled,bool forceOff){var go=new GameObject(name);go.transform.SetParent(parent,false);var r=go.AddComponent<MeshRenderer>();r.enabled=enabled;r.forceRenderingOff=forceOff;return new State{component=r,enabled=enabled,forceOff=forceOff};}
        public static State Lamp(Transform parent,string name,bool enabled,float range){var go=new GameObject(name);go.transform.SetParent(parent,false);var l=go.AddComponent<Light>();l.enabled=enabled;l.range=range;return new State{component=l,enabled=enabled,range=range};}
        public bool Matches(){if(component is Renderer r)return r.enabled==enabled&&r.forceRenderingOff==forceOff;var l=(Light)component;return l.enabled==enabled&&Bits(l.range)==Bits(range);}
        public void Hidden(){if(component is Renderer r)Require(r.enabled==enabled&&r.forceRenderingOff,"Pending renderer became visible or changed enabled state");else{var l=(Light)component;Require(l.enabled==enabled&&l.range==0,"Pending light became visible or changed enabled state");}}
        public void Restored()=>Require(Matches(),"Original native component state was not restored");
    }
    static void InventoryPrefabs()
    {
        var bank=Resources.Load<NeonMapExternalBuildingBank>("NeonReferenceWorld/ModernBuildings");Require(bank!=null&&bank.Entries.Length==7,"Actual seven-family source bank required");foreach(var e in bank.Entries)InventoryOne(e.Id,e.Prefab,"current-seven-source");
        var ids=AssetDatabase.FindAssets("t:NeonMapUrbanGeometryBank");Array.Sort(ids,StringComparer.Ordinal);bool found=false;foreach(string id in ids){var b=AssetDatabase.LoadAssetAtPath<NeonMapUrbanGeometryBank>(AssetDatabase.GUIDToAssetPath(id));if(b==null||b.entries==null||b.entries.Length==0)continue;foreach(var e in b.entries)if(e.prefab!=null)InventoryOne(e.id,e.prefab,"representative-cached-cell"+b.x+"_"+b.z);found=true;break;}Require(found,"Representative retained native facade cache bank required");
        int eligible=0;foreach(var p in report.prefabs)if(p.eligible)eligible++;Pass("ACTUAL_PREFAB_BEHAVIOUR_INVENTORY","Read-only native prefab inspection: "+report.prefabs.Count+"prefabs; "+eligible+"eligible passive prefabs; every non-Light Behaviour is unknown. Eligibility is not an FPS gain claim.");
    }
    static void InventoryOne(string id,GameObject prefab,string category){Require(prefab!=null,"Prefab inventory missing: "+id);var row=new Inventory{id=id,path=AssetDatabase.GetAssetPath(prefab),category=category,renderers=prefab.GetComponentsInChildren<Renderer>(true).Length,lights=prefab.GetComponentsInChildren<Light>(true).Length};var counts=new SortedDictionary<string,int>(StringComparer.Ordinal);foreach(var b in prefab.GetComponentsInChildren<Behaviour>(true)){string name=b.GetType().FullName;if(!counts.ContainsKey(name))counts[name]=0;counts[name]++;if(!(b is Light))row.unknownBehaviours++;}foreach(var p in counts)row.behaviours.Add(new Kind{type=p.Key,count=p.Value});row.eligible=row.unknownBehaviours==0;report.prefabs.Add(row);}
    static GameObject New(string name){var go=new GameObject(name);owned.Add(go);return go;}
    static void Hide(object work,bool force)=>typeof(NeonWorldStreamer).GetMethod("HidePending",Hidden).Invoke(null,new[]{work,(object)force});
    static object Call(object owner,string method,params object[] args){try{return owner.GetType().GetMethod(method,Hidden).Invoke(owner,args);}catch(TargetInvocationException e){throw e.InnerException??e;}}
    static void Set(object owner,string name,object value)=>owner.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).SetValue(owner,value);
    static T Get<T>(object owner,string name)=>(T)owner.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(owner);
    static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static void Pass(string name,string evidence)=>report.controls.Add(new Row{name=name,evidence=evidence,passed=true});
    static int Bits(float value)=>BitConverter.SingleToInt32Bits(value);
    static string Arg(string key){var a=Environment.GetCommandLineArgs();for(int i=0;i+1<a.Length;i++)if(a[i]==key)return a[i+1];return null;}
    static string Hash(string p){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(p))).Replace("-","").ToLowerInvariant();}
}
#endif
