#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Root invokes Run explicitly, without -quit. This exercises the production
// coroutine/private finalizer on native Unity renderers/lights in Play Mode.
// No world geometry, scene asset or preferences are saved by this fixture.
[InitializeOnLoad]
public static class NeonUrbanAsyncInstantiationValidation
{
    const string Flag="NeonUrbanAsyncInstantiationValidation.Running";
    const BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags Methods=BindingFlags.Instance|BindingFlags.NonPublic;
    [Serializable] sealed class SceneState { public string path;public bool isLoaded,isActive; }
    [Serializable] sealed class Setup { public SceneState[] scenes;public string[] paths,hashes;public bool cleanBlank; }
    [Serializable] sealed class Case { public string name,detail;public bool passed;public int baselineScans,currentScans; }
    [Serializable] sealed class Report
    {
        public string utc,sourceSha256,scope="Actual native cached-prefab InstantiateIncremental in isolated Play Mode: asynchronous and synchronous clone geometry/hierarchy/LOD/mesh/material/collider/lifecycle equality, real resource prefab, explicit spawn, actually-inflight production emergency, owner cancellation and callback-failure cleanup. Scene/prefs restored. Clone control only; no current-producer/whole-world/FPS acceptance.";
        public bool editModeAuditBeforePlay,auditForcesRestored;
        public bool passed,completed,casesCompleted,cleanupCompleted,preferencesRestored,sceneFilesUnchanged,sceneSetupRestored,sceneDtoRoundTripVerified,cleanBlankReconstructed,automaticStreamerOnDestroyDeliveryVerified=false;
        public string finishedUtc,bankResource,bankAssetPath,bankFileShaBefore,bankFileShaAfter,bankGeometrySha256,cacheSourceSha256,buildingSourceSha256;public int bankEntries;public SceneState[] initialSceneSetup;
        public List<Case> cases=new List<Case>();public List<string> failures=new List<string>();
    }
    static Report report;static IEnumerator exercise;static int lastFrame=-1;static double started;
    static readonly List<Fixture> fixtures=new List<Fixture>();static bool previousForce;
    static NeonUrbanAsyncInstantiationValidation(){EditorApplication.playModeStateChanged+=Changed;EditorApplication.update+=Tick;}
    // Cold batch entry mirrors Root's earlier saved-scene fixture bootstrap.
    // This explicit method refuses dirty scenes, opens the known saved game
    // scene in EDIT mode, then Run captures/restores it and enters an empty
    // Play scene. No saved scene or project asset is written.
    public static void RunFromSavedScene()
    {
        try
        {
            NeonMapEditorProjectGuard.Require();
            for(int i=0;i<SceneManager.sceneCount;i++)Require(!SceneManager.GetSceneAt(i).isDirty,"Dirty initial scene prevents explicit bootstrap");
            EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity",OpenSceneMode.Single);Run();
        }
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Run()
    {
        Setup setup=null;bool changedScene=false;
        try
        {
            NeonMapEditorProjectGuard.Require();if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-exact-world-audit")<0)throw new InvalidOperationException("Explicit -neon-exact-world-audit is required so SubsystemRegistration retains this Editor-only source-clone scope");SessionState.SetString(Flag+".Output",Output());
            setup=CaptureSetup();string json=JsonUtility.ToJson(setup);Require(SameSetup(setup.scenes,JsonUtility.FromJson<Setup>(json).scenes),"Explicit scene DTO did not round-trip before any scene change");
            NeonPhase5AIsolatedPrefs.Begin(Flag);CaptureEditorAuditForces();SessionState.SetString(Flag+".Setup",json);
            SessionState.SetString(Flag+".Source",Hash("Assets/OpenWorld/NeonWorldStreamer.cs"));
            SessionState.SetString(Flag+".Output",Output());SessionState.SetFloat(Flag+".Started",(float)EditorApplication.timeSinceStartup);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);changedScene=true;
            EditorApplication.isPlaying=true;
        }
        catch(Exception e)
        {
            report=new Report{utc=DateTime.UtcNow.ToString("o"),sourceSha256=Hash("Assets/OpenWorld/NeonWorldStreamer.cs"),initialSceneSetup=setup?.scenes};report.failures.Add("Start/preflight: "+e);Debug.LogException(e);
            if(changedScene&&setup!=null)try{RestoreSetup(setup);report.sceneSetupRestored=SameSetup(setup.scenes,CaptureSceneStates());}catch(Exception restore){report.failures.Add("Start restore: "+restore);}
            if(SessionState.GetBool(Flag,false))try{NeonPhase5AIsolatedPrefs.End(Flag);report.preferencesRestored=true;}catch(Exception end){report.failures.Add("Preference restore: "+end);}
            if(setup!=null)try{report.sceneFilesUnchanged=SceneFilesUnchanged(setup);}catch(Exception hash){report.failures.Add("Scene file check: "+hash);}
            RestoreEditorAuditForces();report.auditForcesRestored=!SessionState.GetBool(Flag+".AuditCaptured",false);
            report.passed=false;report.completed=false;report.finishedUtc=DateTime.UtcNow.ToString("o");Save();if(Application.isBatchMode)EditorApplication.Exit(1);else throw;
        }
    }
    static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Flag,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)
        {
            var setup=JsonUtility.FromJson<Setup>(SessionState.GetString(Flag+".Setup",""));
            report=new Report{utc=DateTime.UtcNow.ToString("o"),sourceSha256=SessionState.GetString(Flag+".Source",""),initialSceneSetup=setup?.scenes,sceneDtoRoundTripVerified=setup?.scenes!=null};
            report.editModeAuditBeforePlay=SessionState.GetBool(Flag+".AuditCaptured",false);
            if(!report.editModeAuditBeforePlay)throw new InvalidOperationException("Editor audit mode was not established before ExitingEditMode");
            NeonExactRoadWorld.AuditForce=NeonExactBuildingLayout.AuditForce=NeonExactPoiLayout.AuditForce=true;
            started=EditorApplication.timeSinceStartup;lastFrame=-1;exercise=Exercise();
        }
        if(state==PlayModeStateChange.EnteredEditMode)
        {
            bool casePass=SessionState.GetBool(Flag+".Passed",false),restored=false;Setup setup=null;
            try
            {
                setup=JsonUtility.FromJson<Setup>(SessionState.GetString(Flag+".Setup",""));
                report=JsonUtility.FromJson<Report>(SessionState.GetString(Flag+".Report",""));
                if(report==null)throw new InvalidOperationException("Urban asset IO case report missing after Play Mode");
                if(setup==null||setup.scenes==null)throw new InvalidOperationException("Explicit saved scene setup missing after Play Mode");
                RestoreSetup(setup);report.sceneSetupRestored=SameSetup(setup.scenes,CaptureSceneStates());report.cleanBlankReconstructed=setup.cleanBlank&&report.sceneSetupRestored;restored=report.sceneSetupRestored;
                if(!restored)report.failures.Add("Final scene setup does not exactly match saved path/load/active DTO.");
            }
            catch(Exception e){if(report==null)report=new Report{utc=DateTime.UtcNow.ToString("o")};report.failures.Add("Scene teardown/restore: "+e);report.sceneSetupRestored=false;Debug.LogException(e);}
            finally
            {
                try{if(setup==null)throw new InvalidOperationException("No captured scene-file hash inventory");report.sceneFilesUnchanged=SceneFilesUnchanged(setup);if(!report.sceneFilesUnchanged)report.failures.Add("An original saved scene asset changed.");}catch(Exception e){report.sceneFilesUnchanged=false;report.failures.Add("Final scene file check: "+e);}
                try{NeonPhase5AIsolatedPrefs.End(Flag);report.preferencesRestored=true;}catch(Exception e){report.preferencesRestored=false;report.failures.Add("Preference teardown: "+e);}
                RestoreEditorAuditForces();report.auditForcesRestored=!SessionState.GetBool(Flag+".AuditCaptured",false);
                report.completed=report.editModeAuditBeforePlay&&report.auditForcesRestored&&report.casesCompleted&&report.cleanupCompleted&&restored&&report.sceneSetupRestored&&report.sceneFilesUnchanged&&report.preferencesRestored;
                report.passed=casePass&&report.completed&&report.failures.Count==0;report.finishedUtc=DateTime.UtcNow.ToString("o");SessionState.SetBool(Flag+".Passed",report.passed);Save();
            }
            if(Application.isBatchMode)EditorApplication.Exit(report.passed?0:1);
        }
    }
    static void Tick()
    {
        if(!SessionState.GetBool(Flag,false)||SessionState.GetBool(Flag+".Complete",false))return;
        try
        {
            if(!Application.isPlaying){if(EditorApplication.timeSinceStartup-SessionState.GetFloat(Flag+".Started",0)>60)throw new TimeoutException("Play Mode did not enter");return;}
            if(Time.frameCount==lastFrame)return;lastFrame=Time.frameCount;
            if(EditorApplication.timeSinceStartup-started>60)throw new TimeoutException("Urban asset IO cases exceeded60s");
            if(exercise==null)throw new InvalidOperationException("Fixture iterator missing");
            if(!exercise.MoveNext())Finish();
        }
        catch(Exception e){if(report==null)report=new Report{utc=DateTime.UtcNow.ToString("o")};report.failures.Add(e.ToString());Debug.LogException(e);Finish();}
    }
    static void Finish()
    {
        bool cleanup=true;try{(exercise as IDisposable)?.Dispose();}catch(Exception e){cleanup=false;report.failures.Add("Iterator cleanup: "+e);}exercise=null;
        foreach(var f in fixtures)try{f.Cleanup();}catch(Exception e){cleanup=false;report.failures.Add("Fixture cleanup: "+e);}fixtures.Clear();
        foreach(var p in cloneParents)if(p!=null)UnityEngine.Object.DestroyImmediate(p);cloneParents.Clear();
        foreach(var p in sources)if(p!=null)UnityEngine.Object.DestroyImmediate(p);sources.Clear();
        foreach(var item in transient)if(item!=null)UnityEngine.Object.DestroyImmediate(item);transient.Clear();sourceMeshes.Clear();
        if(NeonMapUrbanGeometryCache.AsyncPending!=0){cleanup=false;report.failures.Add("Native async operation ownership counter leaked");}
        // Keep all three audit forces until EnteredEditMode has restored the saved scene/prefs; the source world is not yet a published candidate.
        report.casesCompleted=report.cases.Count==6;report.cleanupCompleted=cleanup;bool casePass=report.failures.Count==0&&report.casesCompleted&&cleanup;
        // Case success is provisional until Edit Mode restores the exact setup,
        // scene-file hashes and isolated preferences. Never persist early PASS.
        report.completed=false;report.passed=false;SessionState.SetString(Flag+".Report",JsonUtility.ToJson(report));Save();NeonPhase5AIsolatedPrefs.Complete(Flag,casePass);
    }
    static void CaptureEditorAuditForces()
    {
        if(SessionState.GetBool(Flag+".AuditCaptured",false))throw new InvalidOperationException("An earlier fixture audit context was not restored");
        SessionState.SetBool(Flag+".InitialRoadForce",NeonExactRoadWorld.AuditForce);SessionState.SetBool(Flag+".InitialBuildingForce",NeonExactBuildingLayout.AuditForce);SessionState.SetBool(Flag+".InitialPoiForce",NeonExactPoiLayout.AuditForce);
        SessionState.SetBool(Flag+".AuditCaptured",true);
        // These are explicit Editor-only source/clone controls. Establish mode
        // before ExitingEditMode callbacks; RuntimeInitializeOnLoad is too late.
        NeonExactRoadWorld.AuditForce=NeonExactBuildingLayout.AuditForce=NeonExactPoiLayout.AuditForce=true;
    }
    static void RestoreEditorAuditForces()
    {
        if(!SessionState.GetBool(Flag+".AuditCaptured",false))return;
        NeonExactRoadWorld.AuditForce=SessionState.GetBool(Flag+".InitialRoadForce",false);NeonExactBuildingLayout.AuditForce=SessionState.GetBool(Flag+".InitialBuildingForce",false);NeonExactPoiLayout.AuditForce=SessionState.GetBool(Flag+".InitialPoiForce",false);SessionState.SetBool(Flag+".AuditCaptured",false);
    }
    static Setup CaptureSetup()
    {
        for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Unsaved user scene changes: no fixture scene will be opened.");
        var setup=new Setup{scenes=CaptureSceneStates()};if(setup.scenes.Length==0)throw new InvalidOperationException("No restorable initial scene setup. Open a known clean fixture/saved scene before this explicit test.");
        int loaded=0,active=0;var paths=new List<string>();var hashes=new List<string>();
        foreach(var s in setup.scenes)
        {
            if(s.isLoaded)loaded++;if(s.isActive)active++;
            if(string.IsNullOrEmpty(s.path))
            {
                var blank=SceneManager.GetActiveScene();if(setup.scenes.Length!=1||!s.isLoaded||!s.isActive||!blank.IsValid()||!string.IsNullOrEmpty(blank.path)||blank.isDirty||blank.rootCount!=0)throw new InvalidOperationException("Only one genuinely empty clean untitled scene can be safely reconstructed. An unsaved/default scene containing user objects is preserved untouched; open a known saved/empty fixture first.");
                setup.cleanBlank=true;
            }
            else{if(!File.Exists(s.path))throw new InvalidOperationException("Initial saved scene asset is missing: "+s.path);paths.Add(s.path);hashes.Add(Hash(s.path));}
        }
        if(loaded==0||active!=1)throw new InvalidOperationException("Initial setup must have loaded scenes and exactly one active scene.");setup.paths=paths.ToArray();setup.hashes=hashes.ToArray();return setup;
    }
    static SceneState[] CaptureSceneStates()
    {
        var native=EditorSceneManager.GetSceneManagerSetup();var result=new SceneState[native.Length];for(int i=0;i<native.Length;i++)result[i]=new SceneState{path=native[i].path,isLoaded=native[i].isLoaded,isActive=native[i].isActive};return result;
    }
    static bool SameSetup(SceneState[] a,SceneState[] b)
    {
        if(a==null||b==null||a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]==null||b[i]==null||a[i].path!=b[i].path||a[i].isLoaded!=b[i].isLoaded||a[i].isActive!=b[i].isActive)return false;return true;
    }
    static void RestoreSetup(Setup setup)
    {
        if(setup.cleanBlank){var blank=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);if(blank.rootCount!=0||blank.isDirty||!string.IsNullOrEmpty(blank.path))throw new InvalidOperationException("Clean blank reconstruction was not empty/unsaved/clean.");return;}
        var native=new SceneSetup[setup.scenes.Length];for(int i=0;i<native.Length;i++)native[i]=new SceneSetup{path=setup.scenes[i].path,isLoaded=setup.scenes[i].isLoaded,isActive=setup.scenes[i].isActive};EditorSceneManager.RestoreSceneManagerSetup(native);
    }
    static bool SceneFilesUnchanged(Setup setup)
    {
        if(setup.paths==null||setup.hashes==null||setup.paths.Length!=setup.hashes.Length)return false;for(int i=0;i<setup.paths.Length;i++)if(Hash(setup.paths[i])!=setup.hashes[i])return false;return true;
    }
    const string ActualResource="NeonMapUrbanGeometry/Cell3_1";
    static readonly List<GameObject> sources=new List<GameObject>();
    static readonly List<UnityEngine.Object> transient=new List<UnityEngine.Object>();
    static readonly List<GameObject> cloneParents=new List<GameObject>();
    static readonly List<Mesh> sourceMeshes=new List<Mesh>();
    static NeonMapUrbanGeometryBank actualBank;
    static IEnumerator Exercise()
    {
        Require(Application.isPlaying&&NeonMapRebuildMode.Enabled,"Native Play Mode / explicit map force required");
        Require(!NeonMapUrbanGeometryCache.DiagnosticSynchronousPrefabs&&!NeonMapUrbanGeometryCache.SynchronousAssetLoading,"Clean normal async fixture required");
        actualBank=Resources.Load<NeonMapUrbanGeometryBank>(ActualResource);
        Require(actualBank!=null&&actualBank.format==3&&actualBank.actualGeometryReviewed&&actualBank.entries.Length>0,"Existing actual resource prefab bank required");
        report.bankResource=ActualResource;report.bankAssetPath=AssetDatabase.GetAssetPath(actualBank);report.bankFileShaBefore=Hash(report.bankAssetPath);
        report.bankGeometrySha256=actualBank.geometrySha256;report.bankEntries=actualBank.entries.Length;
        report.cacheSourceSha256=Hash("Assets/Scripts/OpenWorld/NeonMapUrbanGeometryCache.cs");report.buildingSourceSha256=Hash("Assets/Scripts/OpenWorld/NeonMapUrbanLayout.Buildings.cs");

        var source=Source("synthetic lifecycle");var parent=Parent("Native synthetic transform parent");
        parent.transform.SetPositionAndRotation(new Vector3(11,4,-8),Quaternion.Euler(7,39,-3));parent.transform.localScale=new Vector3(1.3f,.8f,1.1f);
        var bank=Bank(source,"fixture synthetic source root");var building=new NeonMapUrbanLayout.Building{Id="fixture synthetic"};
        var reference=NeonMapUrbanGeometryCache.Instantiate(bank,building,parent.transform);Physics.SyncTransforms();string referenceHash=Snapshot(reference);
        var originalProbe=reference.GetComponent<NeonUrbanAsyncInstantiationProbe>();Require(originalProbe!=null&&originalProbe.Awakes==1&&originalProbe.Enables==1,"Native synchronous lifecycle reference missing");
        Transform result=null;int callbacks=0,frames=0;var operation=NeonMapUrbanGeometryCache.InstantiateIncremental(bank,building,parent.transform,value=>{result=value;callbacks++;});
        try
        {
            Require(operation.MoveNext()&&result==null,"Normal clone did not genuinely yield before publication");
            var native=ActualOperation(operation);Require(native!=null,"Actual Unity AsyncInstantiateOperation missing");
            foreach(var r in parent.GetComponentsInChildren<Renderer>(true))if(!r.transform.IsChildOf(reference))Require(!r.gameObject.activeInHierarchy,"Incomplete clone visible before publication");
            double deadline=EditorApplication.timeSinceStartup+20;
            while(true){yield return null;frames++;Require(EditorApplication.timeSinceStartup<deadline,"Native synthetic clone timeout");if(!operation.MoveNext())break;}
            Physics.SyncTransforms();var probe=result.GetComponent<NeonUrbanAsyncInstantiationProbe>();
            Check("normal asynchronous local-pose / lifecycle equivalence",frames>=1&&callbacks==1&&result.parent==parent.transform&&Snapshot(result)==referenceHash&&probe.Awakes==1&&probe.Enables==1&&probe.SerializedValue==91&&probe.AwakeParentName==parent.name&&NeonMapUrbanGeometryCache.AsyncPending==0,
                "Native async clone equals native sync clone in full serialized hierarchy/transforms/mesh/material/LOD/Collider signature; Awake/OnEnable occur once with intended parent; no early active renderer.");
        }
        finally{(operation as IDisposable)?.Dispose();}

        var actualParent=Parent("Actual resource prefab comparison parent");actualParent.transform.SetPositionAndRotation(new Vector3(-17,2,51),Quaternion.Euler(0,21,0));
        var actualBuilding=new NeonMapUrbanLayout.Building{Id=actualBank.entries[0].id};
        var exact=NeonMapUrbanGeometryCache.Instantiate(actualBank,actualBuilding,actualParent.transform);Physics.SyncTransforms();string exactHash=Snapshot(exact);
        Transform actual=null;var actualOperation=NeonMapUrbanGeometryCache.InstantiateIncremental(actualBank,actualBuilding,actualParent.transform,value=>actual=value);
        try{double deadline=EditorApplication.timeSinceStartup+20;while(actualOperation.MoveNext()){yield return null;Require(EditorApplication.timeSinceStartup<deadline,"Actual resource clone timeout");}}
        finally{(actualOperation as IDisposable)?.Dispose();}
        Physics.SyncTransforms();Check("actual immutable resource prefab equivalence",actual!=null&&Snapshot(actual)==exactHash&&actual.name==actualBank.entries[0].sourceRootName,"Actual reviewed source prefab, every native shared mesh/material/LOD renderer reference, full local/world matrices, Box/MeshCollider state and original root label preserved.");

        var syncParent=Parent("Explicit synchronous spawn parent");Transform spawn=null;int starts=NeonMapUrbanGeometryCache.AsyncStarted;
        var spawnOp=NeonMapUrbanGeometryCache.InstantiateIncremental(bank,building,syncParent.transform,value=>spawn=value);
        try{using(NeonMapUrbanGeometryCache.BeginSynchronousAssetLoading()){Require(!spawnOp.MoveNext(),"Explicit spawn scope yielded into a native async wait");}}
        finally{(spawnOp as IDisposable)?.Dispose();}
        Check("explicit synchronous initial-spawn scope",spawn!=null&&NeonMapUrbanGeometryCache.AsyncStarted==starts&&!NeonMapUrbanGeometryCache.SynchronousAssetLoading,"Existing immediate Instantiate path completes in the first MoveNext; no async operation or leaked scope.");

        var emergency=new Fixture("inflight async emergency");Transform emergencyClone=null;
        var emergencyOp=NeonMapUrbanGeometryCache.InstantiateIncremental(bank,building,emergency.Root.transform,value=>emergencyClone=value);Set(emergency.Work,"city",emergencyOp);
        Require(emergencyOp.MoveNext()&&emergencyClone==null,"No asynchronous operation was started before takeover");
        var pendingNative=ActualOperation(emergencyOp);Require(pendingNative!=null&&!pendingNative.isDone,"Emergency case must hold an actually unfinished native operation, never a vacuous completed one");
        int emergencyFrame=Time.frameCount,takeovers=NeonMapUrbanGeometryCache.AsyncEmergencyCompletions;
        Invoke(emergency.Streamer,"AdvancePending",true);
        bool hidden=true;foreach(var r in emergency.Root.GetComponentsInChildren<Renderer>(true))hidden&=r.forceRenderingOff;
        Check("actual production immediate same-iterator takeover",emergencyClone!=null&&Time.frameCount==emergencyFrame&&(int)Get(emergency.Work,"stage")==6&&NeonMapUrbanGeometryCache.AsyncEmergencyCompletions==takeovers+1&&!NeonMapUrbanGeometryCache.SynchronousAssetLoading&&hidden,
            "Production AdvancePending(true) uses documented native WaitForCompletion only inside its explicit synchronous scope; no Unity frame advances and all uncommitted renderers remain hidden.");

        var cancelled=new Fixture("owned native cancellation");var cancelBuilding=new NeonMapUrbanLayout.Building{Id="fixture cancellation"};var cancelBank=Bank(Source("cancel source"),"fixture cancelled root");Transform cancelledClone=null;
        var cancelOp=NeonMapUrbanGeometryCache.InstantiateIncremental(cancelBank,cancelBuilding,cancelled.Root.transform,value=>cancelledClone=value);Set(cancelled.Work,"city",cancelOp);
        Require(cancelOp.MoveNext()&&cancelledClone==null,"Cancellation did not start an unpublished native operation");pendingNative=ActualOperation(cancelOp);
        Require(pendingNative!=null&&!pendingNative.isDone,"Cancellation case must hold an actually pending native operation");
        int cancelledAt=NeonMapUrbanGeometryCache.AsyncCancelled;Invoke(cancelled.Streamer,"OnDestroy");Set(cancelled.Streamer,"pending",null);
        for(int i=0;i<5;i++)yield return null;
        Check("production owner disposal cancels pending native clone",cancelledClone==null&&NeonMapUrbanGeometryCache.AsyncCancelled==cancelledAt+1&&NeonMapUrbanGeometryCache.AsyncPending==0&&cancelled.Root==null&&NoStaging(),
            "Actual production owner OnDestroy disposes the city iterator, cancels its real in-flight operation and removes the inactive staging hierarchy; no callback or published clone survives.");

        var failureParent=Parent("Expected callback failure parent");bool observed=false;var failing=NeonMapUrbanGeometryCache.InstantiateIncremental(bank,building,failureParent.transform,value=>{throw new InvalidOperationException("Expected async fixture callback failure");});
        try
        {
            double deadline=EditorApplication.timeSinceStartup+20;
            while(true)
            {
                bool more=false;Exception error=null;try{more=failing.MoveNext();}catch(Exception e){error=e;}
                if(error!=null){Require(error.Message=="Expected async fixture callback failure","Unexpected callback failure: "+error);observed=true;break;}
                Require(more,"Expected callback was not executed");Require(EditorApplication.timeSinceStartup<deadline,"Callback cleanup case timed out");yield return null;
            }
        }
        finally{(failing as IDisposable)?.Dispose();}
        for(int i=0;i<3;i++)yield return null;
        Check("callback exception releases unpublished owned instance",observed&&failureParent.transform.childCount==0&&NeonMapUrbanGeometryCache.AsyncPending==0&&NoStaging()&&!NeonMapUrbanGeometryCache.SynchronousAssetLoading,
            "Genuine callback exception cleaned the completed but undelivered clone and staging parent; the source prefab/shared meshes remain intact.");
        report.bankFileShaAfter=Hash(report.bankAssetPath);Require(report.bankFileShaAfter==report.bankFileShaBefore,"Existing actual bank bytes changed during clone tests");
        foreach(var mesh in sourceMeshes)Require(mesh!=null&&mesh.vertexCount>0,"Source shared mesh destroyed by clone disposal");
    }
    static AsyncInstantiateOperation ActualOperation(IEnumerator iterator)
    {foreach(var field in iterator.GetType().GetFields(Fields))if(field.GetValue(iterator) is AsyncInstantiateOperation value)return value;return null;}
    static bool NoStaging()
    {foreach(var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))if(t.name.StartsWith("Pending immutable urban prefab / ",StringComparison.Ordinal))return false;return true;}
    static GameObject Parent(string name){var p=new GameObject(name);cloneParents.Add(p);return p;}
    static GameObject Source(string label)
    {
        var source=new GameObject("C11 immutable native source "+label);sources.Add(source);source.transform.SetPositionAndRotation(new Vector3(3.5f,.25f,-1.2f),Quaternion.Euler(0,17,0));source.transform.localScale=new Vector3(.7f,1.2f,.9f);
        var probe=source.AddComponent<NeonUrbanAsyncInstantiationProbe>();probe.Awakes=probe.Enables=0;probe.AwakeParentName="";
        var coll=source.AddComponent<BoxCollider>();coll.center=new Vector3(.3f,1,.1f);coll.size=new Vector3(2,3,4);
        var levels=new LOD[3];
        for(int l=0;l<3;l++)
        {
            var face=GameObject.CreatePrimitive(PrimitiveType.Cube);face.name="Real native LOD "+l;face.transform.SetParent(source.transform,false);face.transform.localPosition=new Vector3(l*.1f,l*.2f,0);face.transform.localRotation=Quaternion.Euler(3,5*l,1);face.transform.localScale=new Vector3(1+l*.03f,2,3);
            UnityEngine.Object.DestroyImmediate(face.GetComponent<Collider>());var filter=face.GetComponent<MeshFilter>();sourceMeshes.Add(filter.sharedMesh);
            var renderer=face.GetComponent<Renderer>();renderer.receiveShadows=l!=2;renderer.shadowCastingMode=l==0?UnityEngine.Rendering.ShadowCastingMode.On:UnityEngine.Rendering.ShadowCastingMode.Off;
            levels[l]=new LOD(l==0?.5f:l==1?.2f:0,new[]{renderer});
        }
        var lod=source.AddComponent<LODGroup>();lod.SetLODs(levels);lod.size=5;lod.localReferencePoint=new Vector3(.2f,1,.1f);return source;
    }
    static NeonMapUrbanGeometryBank Bank(GameObject source,string label)
    {var bank=ScriptableObject.CreateInstance<NeonMapUrbanGeometryBank>();bank.entries=new[]{new NeonMapUrbanGeometryBank.Entry{id=label.Contains("cancel")?"fixture cancellation":"fixture synthetic",prefab=source,sourceRootName=label}};transient.Add(bank);return bank;}
    static string Snapshot(Transform root)
    {
        using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
        {
            void V(Vector3 v){writer.Write(v.x);writer.Write(v.y);writer.Write(v.z);}
            void Q(Quaternion q){writer.Write(q.x);writer.Write(q.y);writer.Write(q.z);writer.Write(q.w);}
            void Shared(UnityEngine.Object obj){writer.Write(obj!=null?obj.GetEntityId().ToString():"");}
            string PathOf(Transform node){if(node==root)return "";string p=node.name;while(node.parent!=root&&node.parent!=null){node=node.parent;p=node.name+"/"+p;}return p;}
            void Visit(Transform node)
            {
                writer.Write(PathOf(node));writer.Write(node.name);V(node.localPosition);Q(node.localRotation);V(node.localScale);var matrix=node.localToWorldMatrix;for(int i=0;i<16;i++)writer.Write(matrix[i]);writer.Write(node.gameObject.activeSelf);writer.Write(node.gameObject.layer);writer.Write(node.gameObject.tag);writer.Write(node.gameObject.isStatic);
                foreach(var component in node.GetComponents<Component>())writer.Write(component!=null?component.GetType().FullName:"");writer.Write("end components");
                var mf=node.GetComponent<MeshFilter>();if(mf!=null)Shared(mf.sharedMesh);
                var r=node.GetComponent<Renderer>();if(r!=null){writer.Write(r.enabled);writer.Write((int)r.shadowCastingMode);writer.Write(r.receiveShadows);writer.Write(r.forceRenderingOff);writer.Write((int)r.lightProbeUsage);writer.Write((int)r.reflectionProbeUsage);writer.Write(r.renderingLayerMask);writer.Write(r.sharedMaterials.Length);foreach(var m in r.sharedMaterials)Shared(m);}
                foreach(var c in node.GetComponents<Collider>())
                {writer.Write(c.GetType().FullName);writer.Write(c.enabled);writer.Write(c.isTrigger);writer.Write(c.contactOffset);Shared(c.sharedMaterial);if(c is BoxCollider b){V(b.center);V(b.size);}if(c is SphereCollider sphere){V(sphere.center);writer.Write(sphere.radius);}if(c is CapsuleCollider capsule){V(capsule.center);writer.Write(capsule.radius);writer.Write(capsule.height);writer.Write(capsule.direction);}if(c is MeshCollider mc){Shared(mc.sharedMesh);writer.Write(mc.convex);writer.Write((int)mc.cookingOptions);}}
                var group=node.GetComponent<LODGroup>();if(group!=null){writer.Write(group.size);V(group.localReferencePoint);writer.Write((int)group.fadeMode);writer.Write(group.animateCrossFading);foreach(var l in group.GetLODs()){writer.Write(l.screenRelativeTransitionHeight);writer.Write(l.fadeTransitionWidth);foreach(var lr in l.renderers)writer.Write(lr!=null?PathOf(lr.transform):"");}}
                var probe=node.GetComponent<NeonUrbanAsyncInstantiationProbe>();if(probe!=null)writer.Write(probe.SerializedValue);
                writer.Write(node.childCount);foreach(Transform child in node)Visit(child);
            }
            Visit(root);writer.Flush();using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(stream.ToArray())).Replace("-","").ToLowerInvariant();
        }
    }
    sealed class Fixture
    {
        public readonly NeonWorldStreamer Streamer;public readonly GameObject Master,Owner,Root;public readonly object Work;
        public Fixture(string label)
        {
            Master=new GameObject("Explicit native clone fixture "+label);Owner=new GameObject("Inactive streaming owner");Owner.SetActive(false);Owner.transform.SetParent(Master.transform,false);Streamer=Owner.AddComponent<NeonWorldStreamer>();
            Root=new GameObject("Uncommitted clone test root");Root.transform.SetParent(Master.transform,false);
            var focus=new GameObject("Explicit fixture focus");focus.transform.SetParent(Master.transform,false);focus.transform.position=new Vector3(-500,1,-500);Streamer.player=focus.transform;
            var type=typeof(NeonWorldStreamer).GetNestedType("PendingChunk",BindingFlags.NonPublic);Work=Activator.CreateInstance(type,true);Set(Work,"cell",new Vector2Int(4,4));Set(Work,"root",Root);Set(Work,"rootKey",Root.transform);Set(Work,"stage",5);Set(Streamer,"pending",Work);
            ((HashSet<Transform>)typeof(NeonWorldStreamer).GetField("preparingRoots",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null)).Add(Root.transform);fixtures.Add(this);
        }
        public void Cleanup(){if(Streamer!=null){Invoke(Streamer,"OnDestroy");Set(Streamer,"pending",null);}if(Master!=null)UnityEngine.Object.Destroy(Master);}
    }
    static object Get(object value,string field)=>value.GetType().GetField(field,Fields).GetValue(value);
    static void Set(object value,string field,object data)=>value.GetType().GetField(field,Fields).SetValue(value,data);
    static object Invoke(object value,string method,params object[] args)=>value.GetType().GetMethod(method,Methods).Invoke(value,args);
    static void Hide(object work)=>typeof(NeonWorldStreamer).GetMethod("HidePending",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new[]{work});
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    static void Check(string name,bool pass,string detail,int baseline=0,int current=0){report.cases.Add(new Case{name=name,passed=pass,detail=detail,baselineScans=baseline,currentScans=current});if(!pass)report.failures.Add(name+": "+detail);}
    static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static string Output(){var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-urban-async-clone-output");return i>=0&&i+1<args.Length?Path.GetFullPath(args[i+1]):Path.GetFullPath("Projektmaterial/Strassenausbau/CityCompletion20261113/Performance/Urban-Async-Clone-Proof.json");}
    static void Save(){string p=SessionState.GetString(Flag+".Output",Output());Directory.CreateDirectory(Path.GetDirectoryName(p));File.WriteAllText(p,JsonUtility.ToJson(report,true));}
}
#endif
