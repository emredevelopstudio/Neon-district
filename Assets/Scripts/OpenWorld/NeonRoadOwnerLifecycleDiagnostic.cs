using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in lifetime test only. It never drives/repositions the player, toggles
// production streaming, calls OnDestroy explicitly, or destroys a mesh itself.
public sealed class NeonRoadOwnerLifecycleDiagnostic:MonoBehaviour
{
    const string Flag="-neon-road-owner-check";
    const string AsphaltStop="Exact asphalt upload and collider",SidewalkStop="Exact sidewalk upload and collider";
    const double StartupTimeout=180,CaseTimeout=30;
    [Serializable] public sealed class MeshWitness
    {
        public string ownerName,meshName,filterName,colliderName;
        public int vertices;public long triangles;
        public bool realOwnerReference,realMeshReference,filterBindingMatches,colliderBindingMatches,ownerActiveBeforeDestroy;
        public bool ownerUnityNullAfter,meshUnityNullAfter,filterUnityNullAfter,colliderUnityNullAfter;
    }
    [Serializable] public sealed class Case
    {
        public string stopPhase,phase,error;
        public int yieldedSteps,ownerCount,filterCount,colliderCount,framesAfterDestroy;
        public double seconds,maximumMoveNextMilliseconds;
        public bool completed,passed,roadRootFound,rootMovedBeforeFirstMesh,iteratorDisposed,parentUnityNullAfter,roadRootUnityNullAfter,noEdgeOwnerRegistered;
        public Vector3 roadRootAfterLift;
        public List<MeshWitness> witnesses=new List<MeshWitness>();
    }
    [Serializable] public sealed class Report
    {
        public string utc,finishedUtc,actualBuildGUID,unityVersion,scene,phase,error;
        public bool completed,passed,saveProtected,mapWorld,startupWarm,worldOrVehicleChanged=false,FPSMeasured=false,lifetimeOnly=true;
        public double startupSeconds;
        public int loadedChunksAtStart,chunkRevisionAtStart;
        public List<Case> cases=new List<Case>();public List<string> errors=new List<string>();
        public string scope="Actual production BuildStreamed(5,5) cancelled separately at asphalt and sidewalk upload. Its independent fixture parent is lifted by10000m after the first real root exists and before any mesh/collider exists, then actual OpenWorldGeneratedMesh refs and MeshFilter/MeshCollider bindings are captured. Dispose iterator, Destroy only the fixture parent, wait two normal player frames, verify Unity-null owners/meshes/roots. No explicit OnDestroy invocation, arbitrary mesh deletion, geometry-parity or FPS claim.";
    }
    sealed class Refs
    {public OpenWorldGeneratedMesh owner;public Mesh mesh;public MeshFilter filter;public MeshCollider collider;public MeshWitness witness;}
    Report result=new Report();string output;bool finished;
    GameObject ownParent;IEnumerator activeBuild;
    readonly Stack<IEnumerator> stack=new Stack<IEnumerator>();
    readonly Stack<IEnumerator> builderStack=new Stack<IEnumerator>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor||Array.IndexOf(Environment.GetCommandLineArgs(),Flag)<0)return;
        var go=new GameObject("Diagnostic native road mesh-owner lifetime");DontDestroyOnLoad(go);go.AddComponent<NeonRoadOwnerLifecycleDiagnostic>();
    }
    IEnumerator Start()
    {
        result.utc=DateTime.UtcNow.ToString("o");result.actualBuildGUID=Application.buildGUID;result.unityVersion=Application.unityVersion;result.scene=SceneManager.GetActiveScene().path;result.phase="parse";
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,Flag);
        if(at<0||at+1>=args.Length||!Path.IsPathRooted(args[at+1]))
        {UnityEngine.Debug.LogError("Road-owner diagnostic requires an absolute output directory or JSON path");Application.Quit(2);yield break;}
        string target=Path.GetFullPath(args[at+1]);output=target.EndsWith(".json",StringComparison.OrdinalIgnoreCase)?target:Path.Combine(target,"Road-Owner-Lifecycle.json");
        Directory.CreateDirectory(Path.GetDirectoryName(output));Application.logMessageReceived+=Log;
        Write();stack.Push(Run());Exception failure=null;
        while(stack.Count>0&&failure==null)
        {
            bool more=false;object current=null;
            try{more=stack.Peek().MoveNext();if(more)current=stack.Peek().Current;}
            catch(Exception e){failure=e;}
            if(failure!=null)break;
            if(!more)
            {
                var done=stack.Pop();try{(done as IDisposable)?.Dispose();}catch(Exception e){failure=e;}
                continue;
            }
            if(current is IEnumerator nested)stack.Push(nested);else yield return current;
        }
        // Drain every nested iterator even after an exception. Their finally
        // blocks dispose the real builder and destroy only owned temporary roots.
        Drain();Cleanup();
        if(failure!=null)
        {
            result.error=failure.ToString();result.errors.Add(result.error);
            if(result.cases.Count>0&&!result.cases[result.cases.Count-1].completed)result.cases[result.cases.Count-1].error=result.error;
        }
        yield return null;yield return null;
        result.saveProtected=NeonSaveSystem.IsDiagnosticRun;result.finishedUtc=DateTime.UtcNow.ToString("o");
        result.completed=failure==null&&result.cases.Count==2;
        result.passed=result.completed&&result.saveProtected&&result.startupWarm&&result.errors.Count==0;
        foreach(var c in result.cases)result.passed&=c.completed&&c.passed;
        result.phase=result.passed?"complete":"failed";finished=true;Write();Application.logMessageReceived-=Log;
        UnityEngine.Debug.Log("ROAD OWNER LIFETIME "+(result.passed?"PASS":"FAIL")+" cases="+result.cases.Count+"; geometry/drive/FPS not measured");Application.Quit(result.passed?0:1);
    }
    IEnumerator Run()
    {
        result.phase="startup-wait";Write();result.saveProtected=NeonSaveSystem.IsDiagnosticRun;Require(result.saveProtected,"Diagnostic save protection is not active");
        result.mapWorld=NeonMapRebuildMode.Enabled;Require(result.mapWorld,"Native rebuilt world required");
        double began=Time.realtimeSinceStartupAsDouble,deadline=began+StartupTimeout;NeonWorldStreamer streamer=null;int idleFrames=0;
        while(idleFrames<3)
        {
            Require(Time.realtimeSinceStartupAsDouble<deadline,"World streamer warm/idle startup timeout: "+NeonWorldLoading.Stage);
            if(streamer==null)streamer=FindAnyObjectByType<NeonWorldStreamer>();
            bool idle=streamer!=null&&!NeonWorldLoading.IsLoading&&!streamer.HasPendingBuild&&streamer.ObservationTarget!=null&&streamer.NeighborhoodReadyAt(streamer.ObservationTarget.position,streamer.loadRadius);
            idleFrames=idle?idleFrames+1:0;yield return null;
        }
        result.startupSeconds=Time.realtimeSinceStartupAsDouble-began;result.loadedChunksAtStart=streamer.LoadedCount;result.chunkRevisionAtStart=streamer.ChunkRevision;result.startupWarm=true;result.scene=SceneManager.GetActiveScene().path;
        Require(!string.IsNullOrEmpty(result.actualBuildGUID),"Actual player build GUID missing");Write();
        yield return RunCase(AsphaltStop,1);yield return RunCase(SidewalkStop,2);
    }
    IEnumerator RunCase(string stop,int expectedOwners)
    {
        var measured=new Case{stopPhase=stop,phase="create-independent-parent"};result.cases.Add(measured);result.phase=stop;Write();
        double began=Time.realtimeSinceStartupAsDouble,deadline=began+CaseTimeout;GameObject capturedParent=null;Transform roadRoot=null;var refs=new List<Refs>();
        ownParent=new GameObject("Road-owner diagnostic isolated parent / "+expectedOwners);capturedParent=ownParent;
        Require(ownParent.GetComponentInParent<NeonWorldStreamer>()==null,"Fixture must not belong to the production streamer or edge registry");
        activeBuild=NeonExactRoadWorld.BuildStreamed(ownParent.transform,5,5,2.0);builderStack.Push(activeBuild);bool reached=false;
        try
        {
            while(true)
            {
                Require(Time.realtimeSinceStartupAsDouble<deadline,"Road-owner phase timeout before "+stop);
                long tick=System.Diagnostics.Stopwatch.GetTimestamp();bool more=AdvanceBuilder(out object current);
                measured.maximumMoveNextMilliseconds=Math.Max(measured.maximumMoveNextMilliseconds,(System.Diagnostics.Stopwatch.GetTimestamp()-tick)*1000.0/System.Diagnostics.Stopwatch.Frequency);
                if(!measured.roadRootFound&&ownParent.transform.childCount>0)
                {
                    // Cold canonical preparation can yield before any child
                    // exists. Move only after the real root has set its initial
                    // world origin, otherwise BuildStreamed would undo the lift.
                    Require(ownParent.transform.childCount==1,"Unexpected fixture root hierarchy before the first mesh");roadRoot=ownParent.transform.GetChild(0);measured.roadRootFound=true;
                    Require(ownParent.GetComponentsInChildren<MeshFilter>(true).Length==0&&ownParent.GetComponentsInChildren<Collider>(true).Length==0&&ownParent.GetComponentsInChildren<OpenWorldGeneratedMesh>(true).Length==0,"A mesh/collider existed before fixture isolation; refusing overlap with real world");
                    ownParent.transform.position+=Vector3.up*10000;measured.roadRootAfterLift=roadRoot.position;Require(roadRoot.position.y>=9999,"Fixture root did not inherit the10000m lift");measured.rootMovedBeforeFirstMesh=true;
                }
                if(!more)break;
                measured.yieldedSteps++;measured.phase=current as string??current?.GetType().Name??"null yield";
                Require(!measured.roadRootFound||roadRoot!=null&&roadRoot.position.y>=9999,"Fixture lost its safe offset");
                if(measured.phase==stop){reached=true;break;}
                yield return null;
            }
            Require(reached&&measured.rootMovedBeforeFirstMesh,"Production iterator did not reach the requested real upload phase");
            Capture(ownParent,expectedOwners,measured,refs);measured.noEdgeOwnerRegistered=ownParent.GetComponentsInChildren<NeonExactRoadEdgeOwner>(true).Length==0;Require(measured.noEdgeOwnerRegistered,"Cancelled upload unexpectedly registered an edge owner");
            DisposeBuilders();measured.iteratorDisposed=true;
            // The only Destroy call: let the real component's actual Unity
            // OnDestroy callback release its own mesh on normal player frames.
            Destroy(ownParent);ownParent=null;measured.phase="destroy-parent-wait-two-frames";Write();
            yield return null;measured.framesAfterDestroy++;yield return null;measured.framesAfterDestroy++;
            measured.parentUnityNullAfter=capturedParent==null;measured.roadRootUnityNullAfter=roadRoot==null;
            Require(measured.parentUnityNullAfter&&measured.roadRootUnityNullAfter,"Fixture parent/road root survived actual Destroy");
            foreach(var captured in refs)
            {
                var w=captured.witness;w.ownerUnityNullAfter=captured.owner==null;w.meshUnityNullAfter=captured.mesh==null;w.filterUnityNullAfter=captured.filter==null;w.colliderUnityNullAfter=captured.collider==null;
                Require(w.ownerUnityNullAfter&&w.meshUnityNullAfter&&w.filterUnityNullAfter&&w.colliderUnityNullAfter,"Actual generated owner/mesh/filter/collider reference survived normal teardown: "+w.meshName);
            }
            measured.completed=true;measured.passed=true;measured.phase="actual-lifetime-pass";
        }
        finally
        {
            measured.seconds=Time.realtimeSinceStartupAsDouble-began;Cleanup();Write();
        }
    }
    static void Capture(GameObject parent,int expectedOwners,Case measured,List<Refs> refs)
    {
        var owners=parent.GetComponentsInChildren<OpenWorldGeneratedMesh>(true);var filters=parent.GetComponentsInChildren<MeshFilter>(true);var colliders=parent.GetComponentsInChildren<MeshCollider>(true);
        measured.ownerCount=owners.Length;measured.filterCount=filters.Length;measured.colliderCount=colliders.Length;
        Require(owners.Length==expectedOwners&&filters.Length==expectedOwners&&colliders.Length==expectedOwners,"Actual upload inventories differ from expected asphalt/sidewalk owners");
        bool asphalt=false,sidewalk=false;var unique=new HashSet<Mesh>();
        foreach(var owner in owners)
        {
            var mesh=owner.mesh;var filter=owner.GetComponent<MeshFilter>();var collider=owner.GetComponent<MeshCollider>();
            Require(owner!=null&&mesh!=null&&filter!=null&&collider!=null&&unique.Add(mesh),"Missing or aliased actual generated mesh owner/bindings");
            var w=new MeshWitness{ownerName=owner.name,meshName=mesh.name,filterName=filter.name,colliderName=collider.name,vertices=mesh.vertexCount,realOwnerReference=!ReferenceEquals(owner,null),realMeshReference=!ReferenceEquals(mesh,null),filterBindingMatches=filter.sharedMesh==mesh,colliderBindingMatches=collider.sharedMesh==mesh,ownerActiveBeforeDestroy=owner.gameObject.activeInHierarchy};
            for(int i=0;i<mesh.subMeshCount;i++)w.triangles+=(long)mesh.GetIndexCount(i)/3;
            Require(w.filterBindingMatches&&w.colliderBindingMatches&&w.ownerActiveBeforeDestroy&&w.vertices>0&&w.triangles>0,"Vacant/inactive or incorrectly bound actual generated mesh");
            if(owner.name==NeonExactRoadWorld.AsphaltName)asphalt=true;else if(owner.name==NeonExactRoadWorld.PavementName)sidewalk=true;else throw new InvalidOperationException("Unexpected surface before requested cancellation: "+owner.name);
            Require(owner.transform.position.y>=9999,"Uploaded fixture surface is not safely isolated from actual world");measured.witnesses.Add(w);refs.Add(new Refs{owner=owner,mesh=mesh,filter=filter,collider=collider,witness=w});
        }
        Require(asphalt&&(expectedOwners==1?!sidewalk:sidewalk),"Required actual asphalt/sidewalk surface is missing");
    }
    bool AdvanceBuilder(out object current)
    {
        current=null;
        while(builderStack.Count>0)
        {
            var work=builderStack.Peek();
            if(!work.MoveNext()){builderStack.Pop();(work as IDisposable)?.Dispose();continue;}
            current=work.Current;if(current is IEnumerator nested){builderStack.Push(nested);continue;}return true;
        }
        return false;
    }
    void DisposeBuilders()
    {
        Exception first=null;
        while(builderStack.Count>0)
        {var work=builderStack.Pop();try{(work as IDisposable)?.Dispose();}catch(Exception e){if(first==null)first=e;else result.errors.Add("Nested builder disposal: "+e);}}
        activeBuild=null;if(first!=null)throw new InvalidOperationException("Actual road iterator disposal failed",first);
    }
    void Cleanup()
    {
        try{DisposeBuilders();}catch(Exception e){result.errors.Add("Builder disposal: "+e);}
        if(ownParent!=null)Destroy(ownParent);ownParent=null;
    }
    void Drain()
    {while(stack.Count>0){var work=stack.Pop();try{(work as IDisposable)?.Dispose();}catch(Exception e){result.errors.Add("Nested iterator disposal: "+e);}}}
    void Log(string condition,string trace,LogType type)
    {
        if(finished||type!=LogType.Exception&&type!=LogType.Error&&type!=LogType.Assert)return;
        if(result.errors.Count<50)result.errors.Add(condition+"\n"+trace);
    }
    void Write(){if(!string.IsNullOrEmpty(output))File.WriteAllText(output,JsonUtility.ToJson(result,true),new UTF8Encoding(false));}
    void OnDestroy(){Application.logMessageReceived-=Log;Drain();Cleanup();}
    static void Require(bool condition,string reason){if(!condition)throw new InvalidOperationException(reason);}
}
