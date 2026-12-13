using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Scene-owned environment registry. No save-file changes, no detached debris.
/// Session pose history is an LRU cache; unloaded old damage may reset after eviction.</summary>
[DefaultExecutionOrder(500)]
public sealed class NeonEnvironmentSystem : MonoBehaviour
{
    public const int MaximumSimulatedBodies=64, MaximumRememberedProps=2048;
    private static NeonEnvironmentSystem instance;
    private static readonly Dictionary<Collider,NeonEnvironmentProp> lookup=new Dictionary<Collider,NeonEnvironmentProp>();
    private static readonly List<NeonEnvironmentProp> props=new List<NeonEnvironmentProp>();
    private sealed class Pose
    {
        public Vector3 position,velocity,angular; public Quaternion rotation; public bool suspended;
        public LinkedListNode<string> node;
    }
    private static readonly Dictionary<string,Pose> history=new Dictionary<string,Pose>();
    private static readonly LinkedList<string> recency=new LinkedList<string>();
    private static PhysicsMaterial material;
    public static event Action<string,bool> SignalOperationalChanged;
    public static IReadOnlyList<NeonEnvironmentProp> Props=>props;
    public static int RememberedCount=>history.Count;
    public static int LastPhysicsFrame { get; private set; } = -1;
    public static double LastPhysicsMs { get; private set; }
    public static int LastMaintenanceFrame { get; private set; } = -1;
    public static double LastMaintenanceMs { get; private set; }
    public static int SimulatedCount
    { get {int n=0;foreach(var p in props)if(p!=null&&p.Simulating)n++;return n;} }
    public static PhysicsMaterial PropMaterial
    {
        get
        {
            if(material==null) material=new PhysicsMaterial("Yielding street furniture")
            {dynamicFriction=.32f,staticFriction=.38f,bounciness=0,frictionCombine=PhysicsMaterialCombine.Minimum,bounceCombine=PhysicsMaterialCombine.Minimum};
            return material;
        }
    }
    private NeonWorldStreamer streamer;
    private int scannedChunkRevision=-1;
    private Transform publicRealmChunk,pendingPublicRealm;
    private Transform observer;
    private float nextTick;
    private readonly HashSet<Scene> scannedScenes=new HashSet<Scene>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance=null;lookup.Clear();props.Clear();history.Clear();recency.Clear();SignalOperationalChanged=null;material=null;
        LastPhysicsFrame=LastMaintenanceFrame=-1;LastPhysicsMs=LastMaintenanceMs=0;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded-=InstallLoaded;SceneManager.sceneLoaded+=InstallLoaded;
        if(SceneManager.GetActiveScene().path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity" || instance!=null) return;
        new GameObject("Neon environment physics").AddComponent<NeonEnvironmentSystem>();
    }
    private static void InstallLoaded(Scene scene,LoadSceneMode mode)
    { if(scene.path=="Assets/OpenWorld/NeonDistrictOpenWorld.unity" && instance==null) Install(); }
    private void Awake()
    {
        instance=this;
        streamer=FindFirstObjectByType<NeonWorldStreamer>();
        var car=FindFirstObjectByType<PrototypeCarController>();
        if(car!=null)
        {
            observer=car.transform;
            if(car.GetComponent<NeonEnvironmentVehicle>()==null) car.gameObject.AddComponent<NeonEnvironmentVehicle>();
        }
        SceneManager.sceneLoaded+=Loaded;
        SceneManager.sceneUnloaded+=Unloaded;
    }
    private void Start()
    {
        // Authored roots are inspected after runtime world decorators have started.
        for(int i=0;i<SceneManager.sceneCount;i++) ScanScene(SceneManager.GetSceneAt(i));
        ScanChunks();Physics.SyncTransforms();NeonEnvironmentEffects.Prewarm();
    }
    private void Loaded(Scene scene,LoadSceneMode mode) { ScanScene(scene);Physics.SyncTransforms(); }
    private void Unloaded(Scene scene) { scannedScenes.Remove(scene); }
    private void ScanScene(Scene scene)
    {
        if(!scannedScenes.Add(scene))return;
        foreach(var root in scene.GetRootGameObjects())
        {
            if(root.name=="Baked Chunk") NeonEnvironmentAdapter.Process(root.transform);
            else if(root.name=="Neon District Environment") NeonEnvironmentAdapter.ProcessAuthored(root.transform);
        }
    }
    private bool ScanChunks()
    {
        bool changed=false;
        Scene ridge=SceneManager.GetSceneByName("Neon Ridge Raceway runtime");
        if(ridge.IsValid()&&ridge.isLoaded&&!scannedScenes.Contains(ridge))
            foreach(var root in ridge.GetRootGameObjects())if(root.name=="Neon Ridge Raceway")
            {NeonEnvironmentAdapter.ProcessRidge(root.transform);scannedScenes.Add(ridge);changed=true;break;}
        if(streamer==null) return changed;
        if(scannedChunkRevision!=streamer.ChunkRevision)
        {
            scannedChunkRevision=streamer.ChunkRevision;
            foreach(Transform chunk in streamer.transform)
                if(chunk.name.StartsWith("Chunk ",StringComparison.Ordinal))
                {
                    if(chunk.GetComponent<NeonEnvironmentAdapter>()==null){NeonEnvironmentAdapter.Process(chunk);changed=true;}
                    if(chunk.name=="Chunk 05-05"&&publicRealmChunk!=chunk)
                    {publicRealmChunk=chunk;pendingPublicRealm=chunk;}
                }
        }
        // City decorators finish after the original chunk. Keep checking only
        // their owner until its complete collision adapter has been installed.
        if(pendingPublicRealm!=null&&NeonEnvironmentAdapter.ProcessPublicRealm(pendingPublicRealm))
        {pendingPublicRealm=null;changed=true;}
        // Optional City50 can replace its shared mesh independently of chunk
        // generation; collision visibility must still follow it immediately.
        changed|=NeonEnvironmentMeshBatch.RefreshExternalMeshes();
        return changed;
    }
    private void FixedUpdate()
    {
        bool trace=NeonSaveSystem.IsDiagnosticRun;
        long started=trace?System.Diagnostics.Stopwatch.GetTimestamp():0;
        if(ScanChunks())Physics.SyncTransforms();
        if(trace)
        {
            if(LastPhysicsFrame!=Time.frameCount)LastPhysicsMs=0;
            LastPhysicsFrame=Time.frameCount;
            LastPhysicsMs+=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000d/System.Diagnostics.Stopwatch.Frequency;
        }
    }
    private void LateUpdate()
    {
        if(Time.unscaledTime<nextTick)return;
        bool trace=NeonSaveSystem.IsDiagnosticRun;
        long started=trace?System.Diagnostics.Stopwatch.GetTimestamp():0;
        nextTick=Time.unscaledTime+.25f;
        if(NeonDroneMode.IsActive && ScanChunks())Physics.SyncTransforms();
        Vector3 p=observer!=null?observer.position:Vector3.zero;
        for(int i=props.Count-1;i>=0;i--) if(props[i]!=null)props[i].Tick(.25f,p);
        if(trace)
        {
            LastMaintenanceFrame=Time.frameCount;
            LastMaintenanceMs=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000d/System.Diagnostics.Stopwatch.Frequency;
        }
        // Imported lamps are generated in another component's Start.
        NeonEnvironmentAdapter.ProcessImportedLamps();
    }
    public static void Register(NeonEnvironmentProp prop,Collider[] shapes)
    {
        if(!props.Contains(prop))props.Add(prop);
        foreach(var c in shapes)if(c!=null&&!c.isTrigger)lookup[c]=prop;
    }
    public static void Unregister(NeonEnvironmentProp prop,Collider[] shapes)
    {
        props.Remove(prop);
        if(shapes!=null)foreach(var c in shapes)if(!ReferenceEquals(c,null))lookup.Remove(c);
    }
    public static bool TryGet(Collider collider,out NeonEnvironmentProp prop)=>lookup.TryGetValue(collider,out prop);
    public static void MakeRoom(NeonEnvironmentProp incoming)
    {
        if(incoming.Simulating || SimulatedCount<MaximumSimulatedBodies)return;
        NeonEnvironmentProp farthest=null;float distance=-1f;
        Vector3 center=instance!=null&&instance.observer!=null?instance.observer.position:incoming.transform.position;
        foreach(var p in props)
        {
            if(p==null||p==incoming||!p.Simulating)continue;
            float d=(p.transform.position-center).sqrMagnitude;
            if(d>distance){distance=d;farthest=p;}
        }
        // Even the overflow prop remains visibly present and collidable.
        if(farthest!=null)farthest.Freeze(true);
    }
    public static void Remember(NeonEnvironmentProp prop)
    {
        if(!prop.IsBroken || string.IsNullOrEmpty(prop.persistentId))return;
        if(!history.TryGetValue(prop.persistentId,out var pose))
        {
            if(history.Count>=MaximumRememberedProps)
            { string oldest=recency.First.Value;recency.RemoveFirst();history.Remove(oldest); }
            pose=new Pose {node=recency.AddLast(prop.persistentId)};history.Add(prop.persistentId,pose);
        }
        else {recency.Remove(pose.node);recency.AddLast(pose.node);}
        pose.position=prop.transform.position;pose.rotation=prop.transform.rotation;
        pose.suspended=prop.Suspended||prop.Simulating;
        pose.velocity=prop.Simulating?prop.Body.linearVelocity:prop.SavedVelocity;
        pose.angular=prop.Simulating?prop.Body.angularVelocity:prop.SavedAngularVelocity;
    }
    public static void Restore(NeonEnvironmentProp prop)
    {
        if(!string.IsNullOrEmpty(prop.persistentId)&&history.TryGetValue(prop.persistentId,out var pose))
            prop.RestorePose(pose.position,pose.rotation,pose.suspended,pose.velocity,pose.angular);
    }
    public static bool IsSignalOperational(string stableId)
    {
        foreach(var p in props)if(p!=null&&p.kind==NeonEnvironmentProp.Kind.Signal&&p.persistentId==stableId)return p.IsOperational;
        return !history.ContainsKey(stableId);
    }
    public static void PublishSignal(NeonEnvironmentProp prop)=>SignalOperationalChanged?.Invoke(prop.persistentId,prop.IsOperational);
    private void OnDestroy()
    {
        SceneManager.sceneLoaded-=Loaded;
        SceneManager.sceneUnloaded-=Unloaded;
        if(instance!=this)return;
        instance=null;lookup.Clear();props.Clear();history.Clear();recency.Clear();SignalOperationalChanged=null;
        NeonEnvironmentAdapter.ResetScene();
        if(material!=null)Destroy(material);material=null;
    }
}





