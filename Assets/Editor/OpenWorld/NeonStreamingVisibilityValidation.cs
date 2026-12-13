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
public static class NeonStreamingVisibilityValidation
{
    const string Flag="NeonStreamingVisibilityValidation.Running";
    const BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags Methods=BindingFlags.Instance|BindingFlags.NonPublic;
    [Serializable] sealed class SceneState { public string path;public bool isLoaded,isActive; }
    [Serializable] sealed class Setup { public SceneState[] scenes;public string[] paths,hashes;public bool cleanBlank; }
    [Serializable] sealed class Case { public string name,detail;public bool passed;public int baselineScans,currentScans; }
    [Serializable] sealed class Report
    {
        public string utc,sourceSha256,scope="Actual Unity Play Mode renderer/light state with explicitly advanced production coroutine and private cleanup. No full-world, road-mesh parity, FPS or automatic streamer OnDestroy callback-delivery certificate.";
        public bool passed,completed,casesCompleted,cleanupCompleted,preferencesRestored,sceneFilesUnchanged,sceneSetupRestored,sceneDtoRoundTripVerified,cleanBlankReconstructed,automaticStreamerOnDestroyDeliveryVerified=false;
        public string finishedUtc;public SceneState[] initialSceneSetup;
        public List<Case> cases=new List<Case>();public List<string> failures=new List<string>();
    }
    static Report report;static IEnumerator exercise;static int lastFrame=-1;static double started;
    static readonly List<Fixture> fixtures=new List<Fixture>();static bool previousForce;
    static NeonStreamingVisibilityValidation(){EditorApplication.playModeStateChanged+=Changed;EditorApplication.update+=Tick;}
    public static void Run()
    {
        Setup setup=null;bool changedScene=false;
        try
        {
            NeonMapEditorProjectGuard.Require();SessionState.SetString(Flag+".Output",Output());
            setup=CaptureSetup();string json=JsonUtility.ToJson(setup);Require(SameSetup(setup.scenes,JsonUtility.FromJson<Setup>(json).scenes),"Explicit scene DTO did not round-trip before any scene change");
            NeonPhase5AIsolatedPrefs.Begin(Flag);SessionState.SetString(Flag+".Setup",json);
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
            previousForce=NeonExactRoadWorld.AuditForce;NeonExactRoadWorld.AuditForce=true;
            started=EditorApplication.timeSinceStartup;lastFrame=-1;exercise=Exercise();
        }
        if(state==PlayModeStateChange.EnteredEditMode)
        {
            bool casePass=SessionState.GetBool(Flag+".Passed",false),restored=false;Setup setup=null;
            try
            {
                setup=JsonUtility.FromJson<Setup>(SessionState.GetString(Flag+".Setup",""));
                report=JsonUtility.FromJson<Report>(SessionState.GetString(Flag+".Report",""));
                if(report==null)throw new InvalidOperationException("Visibility case report missing after Play Mode");
                if(setup==null||setup.scenes==null)throw new InvalidOperationException("Explicit saved scene setup missing after Play Mode");
                RestoreSetup(setup);report.sceneSetupRestored=SameSetup(setup.scenes,CaptureSceneStates());report.cleanBlankReconstructed=setup.cleanBlank&&report.sceneSetupRestored;restored=report.sceneSetupRestored;
                if(!restored)report.failures.Add("Final scene setup does not exactly match saved path/load/active DTO.");
            }
            catch(Exception e){if(report==null)report=new Report{utc=DateTime.UtcNow.ToString("o")};report.failures.Add("Scene teardown/restore: "+e);report.sceneSetupRestored=false;Debug.LogException(e);}
            finally
            {
                try{if(setup==null)throw new InvalidOperationException("No captured scene-file hash inventory");report.sceneFilesUnchanged=SceneFilesUnchanged(setup);if(!report.sceneFilesUnchanged)report.failures.Add("An original saved scene asset changed.");}catch(Exception e){report.sceneFilesUnchanged=false;report.failures.Add("Final scene file check: "+e);}
                try{NeonPhase5AIsolatedPrefs.End(Flag);report.preferencesRestored=true;}catch(Exception e){report.preferencesRestored=false;report.failures.Add("Preference teardown: "+e);}
                report.completed=report.casesCompleted&&report.cleanupCompleted&&restored&&report.sceneSetupRestored&&report.sceneFilesUnchanged&&report.preferencesRestored;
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
            if(EditorApplication.timeSinceStartup-started>60)throw new TimeoutException("Visibility cases exceeded60s");
            if(exercise==null)throw new InvalidOperationException("Fixture iterator missing");
            if(!exercise.MoveNext())Finish();
        }
        catch(Exception e){if(report==null)report=new Report{utc=DateTime.UtcNow.ToString("o")};report.failures.Add(e.ToString());Debug.LogException(e);Finish();}
    }
    static void Finish()
    {
        bool cleanup=true;try{(exercise as IDisposable)?.Dispose();}catch(Exception e){cleanup=false;report.failures.Add("Iterator cleanup: "+e);}exercise=null;
        foreach(var f in fixtures)try{f.Cleanup();}catch(Exception e){cleanup=false;report.failures.Add("Fixture cleanup: "+e);}fixtures.Clear();NeonExactRoadWorld.AuditForce=previousForce;
        report.casesCompleted=report.cases.Count==6;report.cleanupCompleted=cleanup;bool casePass=report.failures.Count==0&&report.casesCompleted&&cleanup;
        // Case success is provisional until Edit Mode restores the exact setup,
        // scene-file hashes and isolated preferences. Never persist early PASS.
        report.completed=false;report.passed=false;SessionState.SetString(Flag+".Report",JsonUtility.ToJson(report));Save();NeonPhase5AIsolatedPrefs.Complete(Flag,casePass);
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
    static IEnumerator Exercise()
    {
        var old=new Fixture("old-normal",3);var current=new Fixture("normal",3);
        for(int i=0;i<3;i++)
        {
            int a=old.Scans,b=current.Scans;
            Invoke(old.Streamer,"AdvancePending",false);Hide(old.Work); // exact former normal control flow
            Require(current.Stream.MoveNext(),"Current production Stream stopped");
            Require(old.Scans-a==2&&current.Scans-b==1,"Normal scan multiplicity differs");
            Require(old.Snapshot()==current.Snapshot(),"Old/new native visibility state differs");
            Require(current.AllHidden(),"Native preparing renderer/light leaked");yield return null;
        }
        Check("normal/growing native hierarchy",true,"Three production Stream advances: old2/new1 scans; all renderer/light state and original-state snapshots equal.",old.Scans,current.Scans);
        var burst=new Fixture("burst",1,true);burst.Streamer.CoveredBurst=true;
        Require(burst.Stream.MoveNext(),"Burst coroutine stopped");
        Check("covered burst",burst.Probe.Calls>1&&burst.Scans==1&&burst.AllHidden(),"Many actual AdvancePending calls, exactly one frame-boundary hierarchy scan.",1,burst.Scans);
        var emergency=new Fixture("emergency",2);
        Invoke(emergency.Streamer,"AdvancePending",true);Invoke(emergency.Streamer,"AdvancePending",true);
        Require(emergency.Scans==2&&emergency.AllHidden(),"Standalone emergency steps lost their inner hide");
        Set(emergency.Work,"stage",12);Set(emergency.Work,"reconciliation",new Probe(null,0));
        Invoke(emergency.Streamer,"Build",4,4);
        Check("emergency finish/original state publication",emergency.Streamer.EmergencySupportCount==1&&emergency.Streamer.IsChunkLoaded(new Vector2Int(4,4))&&emergency.OriginalStatesRestored(),"Actual Build pending-finalizer path publishes original forceRenderingOff/ranges and preserves native ownership.",2,emergency.Scans);
        var cancel=new Fixture("cancel",1,true);Require(cancel.Stream.MoveNext(),"Cancel setup stopped");
        int scans=cancel.Scans;cancel.Player.position=new Vector3(4500,1,2500);Require(cancel.Stream.MoveNext(),"Cancel coroutine stopped");
        Require(!NeonWorldStreamer.IsPreparingTransform(cancel.Root.transform)&&cancel.Probe.Disposed&&cancel.Scans==scans,"Cancellation changed bookkeeping/hide/disposal");
        yield return null;yield return null;
        Check("cancel/actual Unity destruction",cancel.ReferencesDestroyed(),"Production cancellation schedules Destroy; after two Player frames every native root/renderer/light reference is Unity-null.");
        var teardown=new Fixture("teardown",1,true);Require(teardown.Stream.MoveNext(),"Teardown setup stopped");
        Invoke(teardown.Streamer,"OnDestroy");Require(teardown.Probe.Disposed,"Production cleanup did not dispose child iterator");
        yield return null;yield return null;
        Check("explicit production cleanup/native teardown",teardown.ReferencesDestroyed(),"Production OnDestroy body explicitly invoked; native Destroy observed after two frames. Automatic streamer callback delivery is not claimed.");
        var failed=new Fixture("exception",1);failed.Probe.ThrowAfterCreate=true;bool caught=false;
        try{failed.Stream.MoveNext();}catch(InvalidOperationException){caught=true;}catch(TargetInvocationException e){if(e.InnerException is InvalidOperationException)caught=true;else throw;}
        Check("exception/finally boundary",caught&&failed.Scans==1&&failed.AllHidden()&&!(bool)Get(failed.Streamer,"deferHide"),"A failed construction slice still hides once and resets the frame scope.");
    }
    sealed class Fixture
    {
        public readonly NeonWorldStreamer Streamer;public readonly GameObject Owner,Master,Root;public readonly Transform Player;public readonly object Work;public readonly Probe Probe;public readonly IEnumerator Stream;
        readonly List<Renderer> renderers=new List<Renderer>();readonly List<Light> lights=new List<Light>();readonly List<bool> originalOff=new List<bool>();readonly List<float> originalRanges=new List<float>();
        public int Scans=>(int)Get(Work,"visibilityScans");
        public Fixture(string name,int steps,bool infinite=false)
        {
            Master=new GameObject("Visibility fixture "+name);Owner=new GameObject("Inactive component owner");Owner.SetActive(false);Owner.transform.SetParent(Master.transform,false);Streamer=Owner.AddComponent<NeonWorldStreamer>();
            // Keep the explicitly driven test root active without starting the
            // normal scene component's nine-cell Awake generator.
            Root=new GameObject("Native pending fixture");Root.transform.SetParent(Master.transform,false);
            var player=new GameObject("Fixture focus");player.transform.SetParent(Master.transform,false);Player=player.transform;Player.position=new Vector3(-500,1,-500);Streamer.player=Player;
            var type=typeof(NeonWorldStreamer).GetNestedType("PendingChunk",BindingFlags.NonPublic);Require(type!=null,"Actual PendingChunk absent");Work=Activator.CreateInstance(type,true);
            Set(Work,"cell",new Vector2Int(4,4));Set(Work,"root",Root);Set(Work,"rootKey",Root.transform);Set(Work,"stage",5);
            Probe=new Probe(this,steps,infinite);Set(Work,"city",Probe);Set(Streamer,"pending",Work);
            var preparing=(HashSet<Transform>)typeof(NeonWorldStreamer).GetField("preparingRoots",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);preparing.Add(Root.transform);
            Add(false,17);Add(true,0);Stream=(IEnumerator)Invoke(Streamer,"Stream");fixtures.Add(this);
        }
        public void Add(bool off,float range)
        {
            var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);cube.name="Fixture face "+renderers.Count;cube.transform.SetParent(Root.transform,false);
            var renderer=cube.GetComponent<Renderer>();renderer.forceRenderingOff=off;renderers.Add(renderer);originalOff.Add(off);
            var lamp=new GameObject("Fixture light "+lights.Count);lamp.transform.SetParent(cube.transform,false);var light=lamp.AddComponent<Light>();light.range=range;lights.Add(light);originalRanges.Add(range);
        }
        public bool AllHidden(){foreach(var r in renderers)if(r==null||!r.forceRenderingOff)return false;foreach(var l in lights)if(l==null||l.range!=0)return false;return true;}
        public bool OriginalStatesRestored(){for(int i=0;i<renderers.Count;i++)if(renderers[i]==null||renderers[i].forceRenderingOff!=originalOff[i]||lights[i].range!=originalRanges[i])return false;return true;}
        public string Snapshot(){var s="";for(int i=0;i<renderers.Count;i++)s+=renderers[i].forceRenderingOff+"/"+lights[i].range+"/"+originalOff[i]+"/"+originalRanges[i]+";";return s;}
        public bool ReferencesDestroyed(){if(Root!=null)return false;foreach(var r in renderers)if(r!=null)return false;foreach(var l in lights)if(l!=null)return false;return true;}
        public void Cleanup(){(Stream as IDisposable)?.Dispose();if(Streamer!=null){Invoke(Streamer,"OnDestroy");Set(Streamer,"pending",null);}if(Master!=null)UnityEngine.Object.Destroy(Master);}
    }
    sealed class Probe:IEnumerator,IDisposable
    {
        readonly Fixture fixture;readonly int steps;readonly bool infinite;public int Calls;public bool Disposed,ThrowAfterCreate;
        public Probe(Fixture f,int n,bool forever=false){fixture=f;steps=n;infinite=forever;}
        public object Current=>"Visibility fixture building";
        public bool MoveNext(){Calls++;if(Calls>steps)return infinite;if(fixture!=null)fixture.Add(Calls%2==0,11+Calls);if(ThrowAfterCreate)throw new InvalidOperationException("Expected fixture construction exception");return true;}
        public void Reset()=>throw new NotSupportedException();public void Dispose(){Disposed=true;}
    }
    static object Get(object value,string field)=>value.GetType().GetField(field,Fields).GetValue(value);
    static void Set(object value,string field,object data)=>value.GetType().GetField(field,Fields).SetValue(value,data);
    static object Invoke(object value,string method,params object[] args)=>value.GetType().GetMethod(method,Methods).Invoke(value,args);
    static void Hide(object work)=>typeof(NeonWorldStreamer).GetMethod("HidePending",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new[]{work});
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    static void Check(string name,bool pass,string detail,int baseline=0,int current=0){report.cases.Add(new Case{name=name,passed=pass,detail=detail,baselineScans=baseline,currentScans=current});if(!pass)report.failures.Add(name+": "+detail);}
    static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static string Output(){var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-streaming-visibility-output");return i>=0&&i+1<args.Length?Path.GetFullPath(args[i+1]):Path.GetFullPath("Projektmaterial/Strassenausbau/PerformanceRepair20261112B/Streaming-Visibility-Proof.json");}
    static void Save(){string p=SessionState.GetString(Flag+".Output",Output());Directory.CreateDirectory(Path.GetDirectoryName(p));File.WriteAllText(p,JsonUtility.ToJson(report,true));}
}
#endif
