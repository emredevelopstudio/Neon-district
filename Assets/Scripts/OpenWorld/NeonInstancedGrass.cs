using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

// Cached 16 m vegetation tiles. Unity resources and physics stay on the main
// thread; workers only calculate numerical distributions and instance matrices.
public sealed class NeonInstancedGrass : MonoBehaviour
{
    // Adjust only the transition between existing detail meshes. Terrain cover,
    // trees and the world-space plant population remain intact at every level.
    public static float DetailScale { get; set; } = 1f;
    // Diagnostics only: render-cost isolation of grass and its shadows.
    internal static bool DiagnosticHidden { get; set; }
    internal static bool DiagnosticNoShadows { get; set; }

    // Opt-in Ridge A/B only. Resources materials are shared by every grass
    // renderer; change just the keyword, without cloning or replacing them.
    // Callers restore false in finally; normal gameplay never calls this.
    internal static void SetCanopySpecialization(bool enabled)
    {
        var canopies=new Material[2];
        string[] names={"SwardCanopy","DistantGrass"};
        // Validate both before touching either shared material. The static
        // shader branch is equivalent only for precisely these property values.
        for(int index=0;index<names.Length;index++)
        {
            var material=Resources.Load<Material>("NeonNature/"+names[index]);
            if(material==null||material.shader==null||material.shader.name!="NeonDistrict/Instanced Meadow Wind"||
                !material.HasProperty("_VolumeNormals")||material.GetFloat("_VolumeNormals")!=1f||
                !material.HasProperty("_Lawn")||material.GetFloat("_Lawn")!=0f)
                throw new InvalidOperationException("Canopy specialization requires unchanged volume canopy: "+names[index]);
            canopies[index]=material;
        }
        foreach(var material in canopies)
            if(enabled)material.EnableKeyword("NEON_CANOPY_FAST");else material.DisableKeyword("NEON_CANOPY_FAST");
    }
    const int Side=9,MaxCache=3072,InstanceBatchSize=1023,SpeciesCount=8;
    const float Tile=16,Visible=200,RequiredRadius=Visible+Tile,DrawRadius=Visible+12,PreloadCameraAllowance=20;
    const long MaxCacheBytes=384L*1024*1024;
    const float PredictionSeconds=7,PreloadAhead=220f/3.6f*PredictionSeconds;
    const string WorldScene="Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    struct Surface {public float height;public Vector3 normal;public bool valid,native;public byte cover;public ulong sourceId;public int triangle;public MeshCollider collider;public SurfaceGeometry geometry;}
    // Read once on the main thread. Workers only inspect these numerical arrays.
    // Only mixed-ground cells need them; ordinary single-mesh terrain keeps its
    // original bilinear path and incurs no mesh-copy/adjacency work.
    sealed class SurfaceGeometry {public MeshCollider owner;public Mesh mesh;public Matrix4x4 transform;public Vector3[] vertices;public int[] triangles,heads,next;public long bytes,touched;public Task preparation;}
    const long MaxSurfaceGeometryBytes=32L*1024*1024;
    const int MaxSurfaceGeometries=256;
    readonly Dictionary<ulong,SurfaceGeometry> surfaceGeometry=new Dictionary<ulong,SurfaceGeometry>();
    readonly List<ulong> staleGeometry=new List<ulong>();readonly bool[] geometrySamples=new bool[Side*Side];
    long surfaceGeometryBytes,geometryClock;
    sealed class Patch {public Transform owner;public Transform[] sourceOwners;public Bounds bounds;public Matrix4x4[][][] plants;public Matrix4x4[][] distant;public int instances;public double touched;public long bytes;public bool lawn,nativeLawn;public Matrix4x4[][] lawnMiddle,lawnFar;}
    struct Request {public Vector2Int key;public float score;}
    sealed class Work {public Vector2Int key;public Transform owner;public Transform[] sourceOwners;public Surface[] grid=new Surface[81];public int sampled;public double requested;public Task<Patch> task;public bool native;public NeonMapGrassMask mask;public float[] radius,height;}
    // Output matrices belong to the tile cache. Temporary distribution lists
    // can be reused after Batch copies them, avoiding roughly 160KB of short-
    // lived managed arrays for every full meadow tile at driving speed.
    sealed class PopulationBuffers
    {
        public readonly List<Matrix4x4>[] plants=new List<Matrix4x4>[SpeciesCount];
        public readonly List<Matrix4x4> distant=new List<Matrix4x4>(384);
        public PopulationBuffers(){for(int i=0;i<SpeciesCount;i++)plants[i]=new List<Matrix4x4>(i==5?1024:160);}
        public readonly List<Matrix4x4> lawnLod=new List<Matrix4x4>(1024);public readonly Matrix4x4[] lawnCandidates=new Matrix4x4[256];public readonly float[] lawnScores=new float[256];public readonly bool[] lawnFallback=new bool[256];
        public void Clear(){foreach(var list in plants)list.Clear();distant.Clear();lawnLod.Clear();}
    }
    static readonly ConcurrentBag<PopulationBuffers> populationBuffers=new ConcurrentBag<PopulationBuffers>();
    readonly Dictionary<Vector2Int,Patch> patches=new Dictionary<Vector2Int,Patch>();
    readonly List<Patch> orderedDrawPatches=new List<Patch>(2048);
    Comparison<Patch> patchComparison;
    Vector3 orderingEye;
    int CompareDrawPatches(Patch a,Patch b)
    {
        float ax=a.bounds.center.x-orderingEye.x,az=a.bounds.center.z-orderingEye.z;
        float bx=b.bounds.center.x-orderingEye.x,bz=b.bounds.center.z-orderingEye.z;
        return (ax*ax+az*az).CompareTo(bx*bx+bz*bz);
    }
    readonly Dictionary<Vector2Int,double> waiting=new Dictionary<Vector2Int,double>();
    readonly List<Request> requests=new List<Request>();readonly List<Vector2Int> stale=new List<Vector2Int>();
    readonly List<Work> workers=new List<Work>();readonly HashSet<Vector2Int> inFlight=new HashSet<Vector2Int>();
    readonly HashSet<Vector2Int> planned=new HashSet<Vector2Int>();
    readonly HashSet<Vector2Int> requiredArea=new HashSet<Vector2Int>();
    readonly Dictionary<Vector2Int,Transform> owners=new Dictionary<Vector2Int,Transform>();int ownerFrame=-1;
    readonly List<Transform> nativeOwnerScratch=new List<Transform>(4);
    // Adjacent 16m tiles share their 2m sample edges. Reuse only inside one
    // non-yielding Update: colliders cannot change between these samples, while
    // later frames still see newly generated roads and decorative collision.
    readonly Dictionary<Vector2Int,Surface> frameSamples=new Dictionary<Vector2Int,Surface>(2048);
    readonly RaycastHit[] hits=new RaycastHit[64];readonly Plane[] planes=new Plane[6];
    readonly Mesh[] meshes=new Mesh[SpeciesCount],medium=new Mesh[2];readonly Material[] materials=new Material[SpeciesCount];
    readonly Matrix4x4[] nearInstances=new Matrix4x4[InstanceBatchSize];
    // Adjacent tiles share these opaque/cutout meshes, materials and fade values.
    // Fill complete GPU batches across tile boundaries instead of submitting one
    // small draw per tile. Neither the vegetation population nor its LOD changes.
    sealed class InstanceDrawBatch {public readonly Matrix4x4[] instances=new Matrix4x4[InstanceBatchSize];public int count;}
    readonly InstanceDrawBatch swardDraw=new InstanceDrawBatch(),distantDraw=new InstanceDrawBatch(),cityLawnDraw=new InstanceDrawBatch();
    // Only an explicit diagnostic opts in until native matrix/pixel/FPS review.
    // Same geometry, populations, culling, fade, wind, materials and shadows.
    InstanceDrawBatch[] packedStates;
    bool statePacking;
    public bool StatePackingEnabled=>statePacking;
    internal void SetStatePackingForAudit(bool value)
    {
        if(value&&packedStates==null){packedStates=new InstanceDrawBatch[11];for(int i=0;i<packedStates.Length;i++)packedStates[i]=new InstanceDrawBatch();}
        statePacking=value;
    }
    InstanceDrawBatch Packed(int state)=>statePacking?packedStates[state]:null;
    NeonCityGreenBank cityLawnBank;
    Material nativeLawnNearMaterial,nativeLawnCanopyMaterial;
    Mesh nativeLawnNearMesh,nativeLawnCanopyMesh;
    readonly InstanceDrawBatch nativeLawnNearDraw=new InstanceDrawBatch(),nativeLawnMiddleDraw=new InstanceDrawBatch(),nativeLawnFarDraw=new InstanceDrawBatch();
    readonly float[] nativeLawnNearDistances=new float[MaximumNativeLawnNear];
    int nativeLawnNear,nativeLawnMiddle,nativeLawnFar;
    NeonMapGrassMask nativeMask;float[] nativeRadius,nativeHeight;
    MaterialPropertyBlock block;
    Mesh farMesh,swardCanopy;Material farMaterial,swardMaterial;NeonWorldStreamer streamer;Transform target;Rigidbody targetBody;Camera view,preloadCamera,observedCamera,plannedCamera;
    Vector3 plannedCameraPosition;
    bool localSurface;Transform localOwner,localTarget;Bounds localBounds;
    public bool IsLocalSurface=>localSurface;
    public Bounds LocalSurfaceBounds=>localBounds;
    Work sampling;Vector3 previous,velocity,focus,direction,preloadCentre;double lastTime,nextPlan;bool ready,preloading,hasPlan;
    bool profile;double nextProfile;
    bool nativeLawnFarFadeCullEnabled=false,nativeLawnFarFadeCullReady;
    int nativeLawnFarBudgetUsed;
    Bounds nativeLawnFarFadeMeshBounds;double nativeLawnFarFadeWindX,nativeLawnFarFadeWindZ;
    public bool NativeLawnFarFadeCullEnabled=>nativeLawnFarFadeCullEnabled;
    public bool NativeLawnFarFadeCullReady=>nativeLawnFarFadeCullReady;
    public int NativeLawnFarBudgetInstances=>nativeLawnFarBudgetUsed;
    public int NativeLawnDrawFrame {get;private set;}=-1;
    public Camera NativeLawnDrawCamera {get;private set;}
    public int NativeLawnFarFadeCulledInstances {get;private set;}
    public long NativeLawnFarFadeCulledTriangles {get;private set;}
#if UNITY_EDITOR
    // Native fixture only: observe the exact arrays AFTER the production API
    // returns. Absent from Windows builds; no alternate renderer or shader path.
    public static Action<Mesh,Material,Matrix4x4[],int,Vector4,Camera> EditorNativeLawnSubmissionObserver;
    public static Action<Mesh,Material,Matrix4x4[],int,Vector4,float,bool,Camera> EditorMeadowStateSubmissionObserver;
#endif
    public bool ResourcesReady=>ready;
    public bool LoadBudgetActive=>preloading;
    int coverageFrame = -1, requiredVisible, missingVisible;
    public int RequiredVisible { get { RefreshCoverage(); return requiredVisible; } }
    public int MissingVisible { get { RefreshCoverage(); return missingVisible; } }
    void RefreshCoverage()
    {
        if (ready && coverageFrame != Time.frameCount)
            AreaReady(focus, out _, out _);
    }
    public double FrameBudgetMs{get;private set;}
    public bool Settled=>ready&&hasPlan&&RequiredVisible>0&&MissingVisible==0&&requests.Count==0&&sampling==null&&workers.Count==0;
    public int Instances{get;private set;}public int DrawCalls{get;private set;}public int Rejected{get;private set;}
    public int PatchCount=>patches.Count;public int PendingCount=>requests.Count+workers.Count+(sampling==null?0:1);
    public int Completed{get;private set;}public int CacheHits{get;private set;}public int ProbeCalls{get;private set;}
    public float Ahead{get;private set;}public double MainThreadMs{get;private set;}public double LastLatencyMs{get;private set;}public double MaxLatencyMs{get;private set;}
    public double PlanningMs{get;private set;}public double SamplingMs{get;private set;}public double GeometrySnapshotMs{get;private set;}
    public long CacheBytes{get;private set;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]static void HookScenes()
    {
        SceneManager.sceneLoaded-=SceneLoaded;SceneManager.sceneLoaded+=SceneLoaded;
    }
    static void SceneLoaded(Scene scene,LoadSceneMode mode)=>Install(scene);
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void InstallInitial()=>Install(SceneManager.GetActiveScene());
    static void Install(Scene scene)
    {
        if(scene.path!=WorldScene)return;
        foreach(var grass in UnityEngine.Object.FindObjectsByType<NeonInstancedGrass>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(grass.gameObject.scene==scene)return;
        foreach(var r in UnityEngine.Object.FindObjectsByType<Renderer>()){
            if(r.gameObject.scene!=scene)continue;
            var m=r.sharedMaterials;bool changed=false;
            for(int i=0;i<m.Length;i++)if(m[i]!=null&&(m[i].name=="grass005"||m[i].name=="grass_ground"||m[i].name=="Grass")){m[i]=NeonLandscapeSurface.Ground;changed=true;}
            if(changed)r.sharedMaterials=m;
        }
        var owner=new GameObject("Predictive cached meadow");SceneManager.MoveGameObjectToScene(owner,scene);owner.AddComponent<NeonInstancedGrass>();
    }
    void Awake(){integratedGrass=NeonGraphicsQuality.IsIntegratedIntel;block=new MaterialPropertyBlock();patchComparison=CompareDrawPatches;profile=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-grass-profile")>=0;
        nativeLawnFarFadeCullEnabled=NeonSaveSystem.IsDiagnosticRun&&Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-native-lawn-far-fade-cull-on")>=0&&Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-native-lawn-far-fade-cull-off")<0;}
    // Isolated circuits use the identical vegetation bank, sampling, cache and
    // renderer. Only ownership, follow target and the collision domain differ.
    public static NeonInstancedGrass InstallLocalSurface(Transform owner,Transform follow)
    {
        if(owner==null||follow==null)throw new ArgumentNullException(owner==null?nameof(owner):nameof(follow));
        foreach(var existing in owner.GetComponentsInChildren<NeonInstancedGrass>(true))
            if(existing.localSurface&&existing.localOwner==owner){existing.localTarget=follow;return existing;}
        Physics.SyncTransforms();bool found=false;Bounds bounds=default;
        foreach(var collider in owner.GetComponentsInChildren<Collider>()){
            var renderer=collider.GetComponent<Renderer>();
            if(!collider.enabled||collider.isTrigger||renderer==null||renderer.sharedMaterial!=NeonLandscapeSurface.Ground)continue;
            if(!found){bounds=collider.bounds;found=true;}else bounds.Encapsulate(collider.bounds);
        }
        if(!found||bounds.size.x<Tile||bounds.size.z<Tile)throw new InvalidOperationException("Local meadow requires completed source-textured ground colliders");
        var go=new GameObject("Local predictive meadow");go.transform.SetParent(owner,false);
        var meadow=go.AddComponent<NeonInstancedGrass>();meadow.localSurface=true;meadow.localOwner=owner;meadow.localTarget=follow;meadow.localBounds=bounds;
        return meadow;
    }
    void Start()
    {
        SetStatePackingForAudit(NeonSaveSystem.IsDiagnosticRun&&Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-grass-state-packing")>=0);
        for(int i=0;i<SpeciesCount;i++){meshes[i]=Resources.Load<Mesh>("NeonNature/Plant"+i);materials[i]=Resources.Load<Material>("NeonNature/Plant"+i);if(meshes[i]==null||materials[i]==null){Debug.LogError("Nature bank absent: "+i);enabled=false;return;}}
        for(int i=0;i<2;i++)medium[i]=Resources.Load<Mesh>("NeonNature/Medium"+i);
        farMesh=Resources.Load<Mesh>("NeonNature/DistantGrass");farMaterial=Resources.Load<Material>("NeonNature/DistantGrass");
        swardCanopy=Resources.Load<Mesh>("NeonNature/SwardCanopy");swardMaterial=Resources.Load<Material>("NeonNature/SwardCanopy");
        cityLawnBank=Resources.Load<NeonCityGreenBank>("NeonCityGreen/Bank");
        if(!SystemInfo.supportsInstancing||farMesh==null||farMaterial==null||swardCanopy==null||swardMaterial==null||medium[0]==null||medium[1]==null){Debug.LogError("Meadow LOD bank missing");enabled=false;return;}
        if(!localSurface&&NeonMapRebuildMode.Enabled)
        {
            nativeMask=NeonMapGrassMask.Prepare();CaptureNativeGrassFootprints();
            // The existing cut-lawn bank has individually tapered 4-7mm blades,
            // instead of a photograph of a broad, raised Bermuda bed. Keep the
            // exact same checked roots, LOD transforms and fixed draw budgets.
            bool fine=cityLawnBank!=null&&cityLawnBank.lawnNear!=null&&cityLawnBank.lawnFar!=null&&cityLawnBank.lawnNearMaterial!=null&&cityLawnBank.lawnFarMaterial!=null;
            if(fine)
            {
                var envelope=meshes[5].bounds;envelope.Encapsulate(swardCanopy.bounds);envelope.Expand(.0002f);
                fine=envelope.Contains(cityLawnBank.lawnNear.bounds.min)&&envelope.Contains(cityLawnBank.lawnNear.bounds.max)&&
                    envelope.Contains(cityLawnBank.lawnFar.bounds.min)&&envelope.Contains(cityLawnBank.lawnFar.bounds.max);
            }
            nativeLawnNearMesh=fine?cityLawnBank.lawnNear:meshes[5];nativeLawnCanopyMesh=fine?cityLawnBank.lawnFar:swardCanopy;
            nativeLawnNearMaterial=NativeLawnMaterial(fine?cityLawnBank.lawnNearMaterial:materials[5],"Native urban rooted lawn blades",false);
            nativeLawnCanopyMaterial=NativeLawnMaterial(fine?cityLawnBank.lawnFarMaterial:swardMaterial,"Native urban matched blade canopy",true);
        }
        FindStreamer();RenderPipelineManager.beginCameraRendering+=Draw;ready=true;NeonMapWorldQaIsolation.Register(NeonMapWorldQaIsolation.Path.Meadow,this);
        if(preloading){focus=preloadCentre;Physics.SyncTransforms();Plan(Time.realtimeSinceStartupAsDouble);}
    }
    void FindStreamer()
    {
        if(localSurface)return;
        if(streamer!=null)return;
        foreach(var candidate in FindObjectsByType<NeonWorldStreamer>(FindObjectsSortMode.None))
            if(candidate.gameObject.scene==gameObject.scene){streamer=candidate;ownerFrame=-1;break;}
    }
    // The loading gate may call this before Start. The fixed point remains in
    // force until EndPreload, even while the spawn/vehicle is being restored.
    public void BeginPreload(Vector3 centre)
    {
        if(preloading&&(preloadCentre-centre).sqrMagnitude<.0001f)return;
        preloadCentre=centre;preloading=true;preloadCamera=null;focus=centre;velocity=Vector3.zero;hasPlan=false;nextPlan=0;
        requests.Clear();if(sampling!=null){inFlight.Remove(sampling.key);sampling=null;}
        FindStreamer();ownerFrame=-1;
        if(ready){Physics.SyncTransforms();Plan(Time.realtimeSinceStartupAsDouble);}
        AreaReady(centre,out _,out _);
    }
    public void EndPreload(){preloading=false;preloadCamera=null;nextPlan=0;lastTime=Time.realtimeSinceStartupAsDouble;}
    static double Ms(long ticks)=>(Stopwatch.GetTimestamp()-ticks)*1000.0/Stopwatch.Frequency;
    void Update()
    {
        if(!ready)return;FindStreamer();
        Transform followTarget=NeonDroneMode.IsActive?NeonDroneMode.Active.StreamingAnchor:localSurface?localTarget:streamer!=null?streamer.player:null;
        if(localSurface&&!OwnerAlive(localOwner)||!localSurface&&streamer==null||!preloading&&followTarget==null)return;
        long ticks=Stopwatch.GetTimestamp();double now=Time.realtimeSinceStartupAsDouble;
        frameSamples.Clear();PlanningMs=SamplingMs=GeometrySnapshotMs=0;
        if(target!=followTarget){target=followTarget;targetBody=target!=null?target.GetComponent<Rigidbody>():null;previous=target!=null?target.position:preloadCentre;lastTime=now;velocity=Vector3.zero;nextPlan=0;hasPlan=false;}
        if(preloading){focus=preloadCentre;velocity=Vector3.zero;}
        else{
            focus=targetBody!=null?targetBody.position:target.position;
            float dt=(float)(now-lastTime);Vector3 move=focus-previous;
            if(move.sqrMagnitude>40000){velocity=Vector3.zero;nextPlan=0;hasPlan=false;}
            else if(targetBody!=null&&!targetBody.isKinematic)velocity=Vector3.ProjectOnPlane(targetBody.linearVelocity,Vector3.up);
            else if(dt>.001f)velocity=Vector3.Lerp(velocity,Vector3.ProjectOnPlane(move/dt,Vector3.up),.4f);
        }
        previous=focus;lastTime=now;
        // A camera on the isolated Ridge circuit does not need exterior
        // grass work, and the local circuits cannot serve another elevation.
        // Preserve cached tiles so returning to the exterior remains cheap.
        Camera currentCamera=GameplayCamera();
        if(!preloading&&currentCamera!=null&&!CameraInDomain(currentCamera))
        {MainThreadMs=Ms(ticks);return;}
        for(int i=workers.Count-1;i>=0;i--){var w=workers[i];if(!w.task.IsCompleted)continue;workers.RemoveAt(i);inFlight.Remove(w.key);
            if(w.task.IsFaulted){Debug.LogException(w.task.Exception);waiting.Remove(w.key);continue;}
            if(!SourcesReady(w.key,out var owner)||owner!=w.owner||!SourceOwnersAlive(w.sourceOwners)){waiting.Remove(w.key);continue;}var p=w.task.Result;p.owner=w.owner;p.sourceOwners=w.sourceOwners;p.touched=now;
            if(patches.TryGetValue(w.key,out var old))CacheBytes-=old.bytes;
            patches[w.key]=p;CacheBytes+=p.bytes;Completed++;LastLatencyMs=(now-w.requested)*1000;MaxLatencyMs=Math.Max(MaxLatencyMs,LastLatencyMs);waiting.Remove(w.key);
        }
        currentCamera=PlanningCamera();
        // Normal driving moves several metres in one slow frame. Replanning on
        // every 4m movement consumed the entire sampling budget at 220 km/h.
        // The 16m safety ring covers the normal 150ms planning interval.
        if(currentCamera!=plannedCamera||(currentCamera!=null&&FlatDistance(currentCamera.transform.position,plannedCameraPosition)>32))nextPlan=0;
        if(now>=nextPlan){long planTicks=Stopwatch.GetTimestamp();Plan(now);PlanningMs=Ms(planTicks);nextPlan=now+.15;}
        // Preserve a bounded share of real time at 30/60/120 Hz. A slow frame
        // must not cut both update frequency and the per-update sampling budget.
        // A delayed render must not schedule another 24ms main-thread burst.
        // The complete seven-second corridor is still queued; bounded sampling
        // spreads its work over subsequent frames instead of feeding the hitch.
        FrameBudgetMs=preloading?8:Mathf.Clamp(Time.unscaledDeltaTime*180f,1f,6f);
        int probeLimit=preloading?1944:Mathf.Clamp(Mathf.CeilToInt(Time.unscaledDeltaTime*28800f),240,5184),probes=0;
        if(sampling!=null&&(!SourcesReady(sampling.key,out var resumedOwner)||resumedOwner!=sampling.owner||!SourceOwnersAlive(sampling.sourceOwners))){inFlight.Remove(sampling.key);sampling=null;}
        // Sampling receives its own bounded budget; costly planning/completion
        // must never starve it for an entire sequence of driving frames.
        long samplingTicks=Stopwatch.GetTimestamp();
        // At 220 km/h the frontage requires about 100 new tiles per second.
        // Keep capacity per real second even when rendering drops below 12 Hz;
        // a fixed twelve jobs per frame otherwise falls behind deterministically.
        int workerLimit=preloading?16:Mathf.Clamp(Mathf.CeilToInt(Time.unscaledDeltaTime*180f),12,48);
        while(workers.Count<workerLimit&&probes<probeLimit&&Ms(samplingTicks)<FrameBudgetMs){
            if(sampling==null){if(requests.Count==0)break;var r=requests[requests.Count-1];requests.RemoveAt(requests.Count-1);
                if(HasPatch(r.key)||inFlight.Contains(r.key))continue;
                if(!SourcesReady(r.key,out var owner))continue;
                nativeOwnerScratch.Clear();bool nativeWork=!localSurface&&NeonMapRebuildMode.Enabled;
                if(nativeWork&&!NeonMapGrassSurface.TileOwners(new Rect(r.key.x*Tile-.65f,r.key.y*Tile-.65f,Tile+1.3f,Tile+1.3f),out _,nativeOwnerScratch))continue;
                sampling=new Work{key=r.key,owner=owner,sourceOwners=nativeWork?nativeOwnerScratch.ToArray():null,requested=waiting.TryGetValue(r.key,out double queued)?queued:now,native=!localSurface&&NeonMapRebuildMode.Enabled,mask=nativeMask,radius=nativeRadius,height=nativeHeight};inFlight.Add(r.key);
            }
            // Owners cannot change inside this non-yielding main-thread loop.
            var work=sampling;
            int n=work.sampled;var sampleKey=new Vector2Int(work.key.x*(Side-1)+n%Side,work.key.y*(Side-1)+n/Side);
            if(!frameSamples.TryGetValue(sampleKey,out var sample)){
                sample=Sample(sampleKey.x*2,sampleKey.y*2);frameSamples.Add(sampleKey,sample);ProbeCalls++;probes++;
            }
            work.grid[n]=sample;work.sampled++;
            if(work.sampled==81){sampling=null;PrepareSurfaceGeometry(work.grid);bool urbanTrim=!localSurface;work.task=Task.Run(()=>PopulatePrepared(work,urbanTrim));workers.Add(work);}
        }
        SamplingMs=Ms(samplingTicks);TrimCache();coverageFrame=-1;MainThreadMs=Ms(ticks);
        if(profile&&!preloading&&MainThreadMs>8&&now>=nextProfile){
            nextProfile=now+1;
            Debug.Log($"GRASS PROFILE: mainMs={MainThreadMs:F2}; planMs={PlanningMs:F2}; samplingMs={SamplingMs:F2}; snapshotMs={GeometrySnapshotMs:F2}; budgetMs={FrameBudgetMs:F2}; previousFrameMs={Time.unscaledDeltaTime*1000:F2}; probes={probes}; pending={PendingCount}; missing={MissingVisible}; patches={PatchCount}");
        }
    }
    static async Task<Patch> PopulatePrepared(Work work,bool urbanTrim)
    {
        // Mesh access is completed on the main thread before this worker starts.
        // Welding and adjacency construction are numerical work; await their
        // shared task before any tile reads the resulting geometry arrays.
        for(int i=0;i<work.grid.Length;i++){
            Task preparation=work.grid[i].geometry?.preparation;
            if(preparation!=null)await preparation.ConfigureAwait(false);
        }
        return Populate(work.key,work.grid,urbanTrim,work.native,work.mask,work.radius,work.height);
    }
    void Plan(double now)
    {
        PruneSurfaceGeometry();
        Camera camera=PlanningCamera();
        direction=TravelDirection(camera);Ahead=preloading?PreloadAhead:Mathf.Clamp(velocity.magnitude*PredictionSeconds,0,500);
        requests.Clear();planned.Clear();stale.Clear();foreach(var pair in patches)if(!OwnerAlive(pair.Value.owner))stale.Add(pair.Key);
        foreach(var k in stale){CacheBytes-=patches[k].bytes;patches.Remove(k);}
        float playerRadius=preloading?RequiredRadius+PreloadCameraAllowance:RequiredRadius;
        Vector3 cameraPosition=camera!=null?camera.transform.position:focus;
        // Scan the capsule's tight axis-aligned bounds. A square with radius
        // (playerRadius + Ahead) visited about 7,000 cells at 220km/h even
        // though only about 1,800 could belong to its unchanged corridor.
        Vector3 end=focus+direction*Ahead;
        int minX=Mathf.FloorToInt((Mathf.Min(focus.x,end.x)-playerRadius-8)/Tile),maxX=Mathf.CeilToInt((Mathf.Max(focus.x,end.x)+playerRadius-8)/Tile);
        int minZ=Mathf.FloorToInt((Mathf.Min(focus.z,end.z)-playerRadius-8)/Tile),maxZ=Mathf.CeilToInt((Mathf.Max(focus.z,end.z)+playerRadius-8)/Tile);
        for(int z=minZ;z<=maxZ;z++)for(int x=minX;x<=maxX;x++){
            var key=new Vector2Int(x,z);Vector3 p=new Vector3(key.x*Tile+8,focus.y,key.y*Tile+8);if(!WorldTile(key))continue;
            Vector3 delta=p-focus;float along=Mathf.Clamp(Vector3.Dot(delta,direction),0,Ahead);
            if(delta.sqrMagnitude>playerRadius*playerRadius&&(Ahead<1||(delta-direction*along).sqrMagnitude>playerRadius*playerRadius))continue;
            Queue(key);
        }
        // Driving, walking and house views share the gameplay camera. Keep its
        // own circle, rather than assuming it always sits over the stream target.
        if(camera!=null){
            var cameraCell=new Vector2Int(Mathf.FloorToInt(cameraPosition.x/Tile),Mathf.FloorToInt(cameraPosition.z/Tile));int cameraRadius=Mathf.CeilToInt(RequiredRadius/Tile);
            for(int z=-cameraRadius;z<=cameraRadius;z++)for(int x=-cameraRadius;x<=cameraRadius;x++){
                var key=cameraCell+new Vector2Int(x,z);if(!WorldTile(key))continue;
                if(FlatDistance(new Vector3(key.x*Tile+8,0,key.y*Tile+8),cameraPosition)<=RequiredRadius)Queue(key);
            }
        }
        void Queue(Vector2Int key)
        {
            if(!planned.Add(key))return;
            if(HasPatch(key)){patches[key].touched=now;CacheHits++;return;}if(inFlight.Contains(key))return;
            if(!waiting.ContainsKey(key))waiting[key]=now;
            Vector3 point=new Vector3(key.x*Tile+8,0,key.y*Tile+8);float d=FlatDistance(point,focus),cameraDistance=camera!=null?FlatDistance(point,cameraPosition):float.PositiveInfinity;
            // Every currently visible tile precedes speculative look-ahead.
            float priority=d<=playerRadius||cameraDistance<=DrawRadius?Mathf.Min(d,cameraDistance):10000+Mathf.Min(d,cameraDistance);
            requests.Add(new Request{key=key,score=priority});
        }
        requests.Sort((a,b)=>b.score.CompareTo(a.score));
        plannedCamera=camera;plannedCameraPosition=cameraPosition;hasPlan=true;TrimCache();
        stale.Clear();foreach(var pair in waiting)if(now-pair.Value>30&&!inFlight.Contains(pair.Key))stale.Add(pair.Key);foreach(var k in stale)waiting.Remove(k);
    }
    static float FlatDistance(Vector3 a,Vector3 b)=>new Vector2(a.x-b.x,a.z-b.z).magnitude;
    Vector3 TravelDirection(Camera camera)
    {
        Transform follow=localSurface?localTarget:streamer!=null?streamer.player:null;
        Vector3 forward=preloading&&follow!=null?follow.forward:camera!=null?camera.transform.forward:target!=null?target.forward:Vector3.forward;
        forward=Vector3.ProjectOnPlane(forward,Vector3.up).normalized;if(forward.sqrMagnitude<.01f)forward=Vector3.forward;
        return !preloading&&velocity.magnitude>3?(velocity.normalized*.9f+forward*.1f).normalized:forward;
    }
    static bool UsableCamera(Camera camera)=>camera!=null&&camera.gameObject.activeInHierarchy&&camera.cameraType==CameraType.Game;
    Camera GameplayCamera()
    {
        Camera main=Camera.main;
        if(UsableCamera(main)&&main.isActiveAndEnabled)view=main;
        else if(!UsableCamera(view)||(!view.isActiveAndEnabled&&view!=observedCamera)){
            view=null;
            foreach(Camera candidate in Camera.allCameras)if(UsableCamera(candidate)&&candidate.gameObject.scene==gameObject.scene&&candidate.targetTexture==null){view=candidate;break;}
            if(view==null&&UsableCamera(observedCamera))view=observedCamera;
        }
        return view;
    }
    Camera PlanningCamera()
    {
        if(preloading&&UsableCamera(preloadCamera))return preloadCamera;
        Camera camera=GameplayCamera();
        // An isolated circuit is thousands of metres above the streamed world.
        // Its camera must not demand an unrelated circle in the exterior cache.
        if(camera!=null&&!CameraInDomain(camera))return null;
        // Until the loading gate confirms the snapped final camera, a remote
        // old teleport view must not make us prewarm an unrelated world area.
        return preloading&&camera!=null&&FlatDistance(camera.transform.position,preloadCentre)>PreloadCameraAllowance?null:camera;
    }
    bool CameraInDomain(Camera camera)
    {
        Vector3 p=camera.transform.position;
        if(localSurface)
            return Mathf.Abs(p.y-localBounds.center.y)<512&&p.x>=localBounds.min.x-DrawRadius&&p.x<=localBounds.max.x+DrawRadius&&
                p.z>=localBounds.min.z-DrawRadius&&p.z<=localBounds.max.z+DrawRadius;
        if(NeonMapRebuildMode.Enabled){var frame=NeonMasterPlan.Frame;return Mathf.Abs(p.y-focus.y)<512&&p.x>=frame.xMin-DrawRadius&&p.x<=frame.xMax+DrawRadius&&p.z>=frame.yMin-DrawRadius&&p.z<=frame.yMax+DrawRadius;}
        return Mathf.Abs(p.y-focus.y)<512&&Mathf.Abs(p.x)<=5000+DrawRadius&&Mathf.Abs(p.z)<=5000+DrawRadius;
    }
    bool WorldTile(Vector2Int key)=>localSurface?
        key.x*Tile<localBounds.max.x&&(key.x+1)*Tile>localBounds.min.x&&key.y*Tile<localBounds.max.z&&(key.y+1)*Tile>localBounds.min.z:
        NeonMapRebuildMode.Enabled?NeonMapGrassSurface.IntersectsPhysical(new Rect(key.x*Tile,key.y*Tile,Tile,Tile)):
        key.x*Tile<5000&&(key.x+1)*Tile>-5000&&key.y*Tile<5000&&(key.y+1)*Tile>-5000&&StreamedTile(key);
    // Only cells the streamer can ever build carry meadow sources; tiles past
    // the 7 x 7 km boundary would otherwise be awaited forever while loading.
    // A tile also samples its neighbours' ground, so every chunk within one
    // tile of it must exist.
    static bool StreamedTile(Vector2Int key)
    {
        int x0=Mathf.FloorToInt((key.x*Tile-Tile+5000f)/1000f),x1=Mathf.FloorToInt(((key.x+2)*Tile-.01f+5000f)/1000f);
        int z0=Mathf.FloorToInt((key.y*Tile-Tile+5000f)/1000f),z1=Mathf.FloorToInt(((key.y+2)*Tile-.01f+5000f)/1000f);
        for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)if(!NeonWorldBounds.StreamsChunk(x,z))return false;
        return true;
    }
    static bool OwnerAlive(Transform owner)=>owner!=null&&owner.gameObject.activeInHierarchy;
    Transform ChunkOwner(Vector2Int cell)
    {
        if(streamer==null)return null;
        if(ownerFrame!=Time.frameCount){owners.Clear();ownerFrame=Time.frameCount;}
        if(!owners.TryGetValue(cell,out var owner)){owner=streamer.transform.Find($"Chunk {cell.x:D2}-{cell.y:D2}");owners[cell]=owner;}
        return OwnerAlive(owner)?owner:null;
    }
    bool SourcesReady(Vector2Int key,out Transform owner)
    {
        if(localSurface){owner=OwnerAlive(localOwner)&&WorldTile(key)?localOwner:null;return owner!=null;}
        if(NeonMapRebuildMode.Enabled)
        {
            // The centre of a boundary16m tile may be OUTSIDE the world.
            // Resolve an actual interior sample in every intersecting physical
            // source chunk, including the0.65m sampling radius and real Suzuka.
            return NeonMapGrassSurface.TileOwners(new Rect(key.x*Tile-.65f,key.y*Tile-.65f,Tile+1.3f,Tile+1.3f),out owner);
        }
        owner=ChunkOwner(NeonWorldStreamer.Cell(new Vector3(key.x*Tile+8,0,key.y*Tile+8)));
        if(owner==null)return false;
        // The 0.65 m sphere probes at tile edges can touch the adjacent chunk.
        // Never cache an empty seam patch merely because that owner is loading.
        var lo=NeonWorldStreamer.Cell(new Vector3(key.x*Tile-.65f,0,key.y*Tile-.65f));
        var hi=NeonWorldStreamer.Cell(new Vector3((key.x+1)*Tile+.65f,0,(key.y+1)*Tile+.65f));
        for(int z=lo.y;z<=hi.y;z++)for(int x=lo.x;x<=hi.x;x++)if(ChunkOwner(new Vector2Int(x,z))==null)return false;
        return true;
    }
    // Source/neighbour ownership is validated before sampling and when the
    // worker is accepted. A generated chunk is never reused: its owner becomes
    // inactive/destroyed on eviction, which invalidates all of its cached tiles.
    // Repeating nine Transform.Find/Cell queries for every ready tile and every
    // QA coverage sample turned the cache lookup into a streaming bottleneck.
    static bool SourceOwnersAlive(Transform[] sources){if(sources!=null)foreach(var owner in sources)if(!NeonMapGrassSurface.OwnerReady(owner))return false;return true;}
    bool HasPatch(Vector2Int key)=>patches.TryGetValue(key,out var patch)&&OwnerAlive(patch.owner)&&SourceOwnersAlive(patch.sourceOwners);
    void TrimCache()
    {
        while(patches.Count>MaxCache||CacheBytes>MaxCacheBytes){
            Vector2Int oldest=default;double time=double.MaxValue;bool found=false;
            foreach(var pair in patches)if(!planned.Contains(pair.Key)&&pair.Value.touched<time){time=pair.Value.touched;oldest=pair.Key;found=true;}
            // On extreme camera offsets evict the furthest speculative tile,
            // never an arbitrary currently visible tile with an equal timestamp.
            if(!found){
                float farthest=-1;Camera camera=PlanningCamera();Vector3 eye=camera!=null?camera.transform.position:focus;
                foreach(var pair in patches){Vector3 p=pair.Value.bounds.center;float distance=Mathf.Min(FlatDistance(p,focus),FlatDistance(p,eye));
                    if(distance>RequiredRadius&&distance>farthest){farthest=distance;oldest=pair.Key;found=true;}}
            }
            if(!found)break;CacheBytes-=patches[oldest].bytes;patches.Remove(oldest);
        }
    }
    public bool AreaReady(Vector3 centre,out int expected,out int missing)
    {
        return CheckArea(centre,PlanningCamera(),out expected,out missing);
    }
    // Call after positioning the final gameplay camera. This explicit camera
    // also becomes a preload planning requirement, even if a test renders it manually.
    public bool AreaReady(Vector3 centre,Camera finalCamera,out int expected,out int missing)
    {
        if(preloading&&preloadCamera!=finalCamera){preloadCamera=finalCamera;nextPlan=0;}
        bool cameraValid=UsableCamera(finalCamera)&&CameraInDomain(finalCamera)&&
            (!preloading||FlatDistance(finalCamera.transform.position,centre)<=PreloadCameraAllowance);
        bool complete=CheckArea(centre,cameraValid?finalCamera:null,out expected,out missing);
        return cameraValid&&complete;
    }
    bool CheckArea(Vector3 centre,Camera camera,out int expected,out int missing)
    {
        bool inDomain=localSurface?centre.x>=localBounds.min.x&&centre.x<=localBounds.max.x&&centre.z>=localBounds.min.z&&centre.z<=localBounds.max.z&&Mathf.Abs(centre.y-localBounds.center.y)<512:NeonMapRebuildMode.Enabled?NeonMapGrassSurface.InPhysicalDomain(new Vector2(centre.x,centre.z)):Mathf.Abs(centre.x)<=5000&&Mathf.Abs(centre.z)<=5000;
        coverageFrame=Time.frameCount;
        if(!float.IsFinite(centre.x)||!float.IsFinite(centre.y)||!float.IsFinite(centre.z)||!inDomain){expected=missing=requiredVisible=missingVisible=0;return false;}
        requiredArea.Clear();AddRequiredCircle(centre,preloading?RequiredRadius+PreloadCameraAllowance:RequiredRadius);
        if(preloading)AddRequiredStartCorridor(centre,TravelDirection(camera));
        if(camera!=null)AddRequiredCircle(camera.transform.position,DrawRadius);
        expected=requiredArea.Count;missing=0;foreach(var key in requiredArea)if(!ready||!HasPatch(key))missing++;
        requiredVisible=expected;missingVisible=missing;
        return ready&&expected>0&&missing==0;
    }
    // Only queried during a slow loading gate or explicit QA, never per draw.
    // Distinguish unloaded source chunks from a queue/cache failure so a stalled
    // percentage identifies its actual cause in the Windows player log.
    public string LoadingDiagnostic(Vector3 centre,Camera camera)
    {
        CheckArea(centre,camera,out int expected,out int missing);
        int sourceMissing=0,notPlanned=0,busy=0;Vector2Int firstMissing=default;
        bool first=true;
        foreach(var key in requiredArea)
        {
            if(HasPatch(key))continue;
            if(first){firstMissing=key;first=false;}
            if(!SourcesReady(key,out _))sourceMissing++;
            if(!planned.Contains(key))notPlanned++;
            if(inFlight.Contains(key))busy++;
        }
        return $"centre={centre}; camera={(camera!=null?camera.transform.position:Vector3.zero)}; required={expected}; missing={missing}; sourcesMissing={sourceMissing}; unplanned={notPlanned}; inFlight={busy}; firstMissing={firstMissing}; patches={PatchCount}; pending={PendingCount}; completed={Completed}; cacheBytes={CacheBytes}";
    }
    void AddRequiredStartCorridor(Vector3 centre,Vector3 forward)
    {
        if(!float.IsFinite(centre.x)||!float.IsFinite(centre.z))return;
        float width=RequiredRadius+PreloadCameraAllowance;int radius=Mathf.CeilToInt((width+PreloadAhead)/Tile);
        var cell=new Vector2Int(Mathf.FloorToInt(centre.x/Tile),Mathf.FloorToInt(centre.z/Tile));
        for(int z=-radius;z<=radius;z++)for(int x=-radius;x<=radius;x++){
            var key=cell+new Vector2Int(x,z);if(!WorldTile(key))continue;
            Vector3 delta=new Vector3(key.x*Tile+8-centre.x,0,key.y*Tile+8-centre.z);
            float along=Mathf.Clamp(Vector3.Dot(delta,forward),0,PreloadAhead);
            if((delta-forward*along).sqrMagnitude<=width*width)requiredArea.Add(key);
        }
    }
    void AddRequiredCircle(Vector3 centre,float metres)
    {
        if(!float.IsFinite(centre.x)||!float.IsFinite(centre.z))return;
        var cell=new Vector2Int(Mathf.FloorToInt(centre.x/Tile),Mathf.FloorToInt(centre.z/Tile));int radius=Mathf.CeilToInt(metres/Tile);
        for(int z=-radius;z<=radius;z++)for(int x=-radius;x<=radius;x++){
            var key=cell+new Vector2Int(x,z);if(!WorldTile(key))continue;
            if(new Vector2(key.x*Tile+8-centre.x,key.y*Tile+8-centre.z).sqrMagnitude<=metres*metres)requiredArea.Add(key);
        }
    }
    Surface Sample(float x,float z)
    {
        if(!localSurface&&NeonMapRebuildMode.Enabled)return SampleNative(x,z);
        var result=new Surface();
        if(localSurface?NeonVegetationReservations.ExactRoadOccupied(x,z,.7f):NeonVegetationReservations.ExactOccupied(x,z,1f))return result;
        if(!localSurface&&NeonCityGreenPlan.IsPaving(x,z,.4f))return result;
        if(!localSurface&&NeonForestLayout.TrailDistance(x,z)<NeonForestLayout.TrailHalfWidth+.2f)return result;
        if(!localSurface&&NeonVegetationReservations.MayContain(x,z)&&NeonWorldExpansionPlan.Occupies(x,z,1))return result;
        if(localSurface){if(x<localBounds.min.x||x>localBounds.max.x||z<localBounds.min.z||z>localBounds.max.z)return result;}
        else if(Mathf.Abs(x)>4998||Mathf.Abs(z)>4998)return result;
        // Loaded colliders are authoritative. No repeated procedural terrain/
        // road-network queries for each blade. Roofs, roads and paving reject it.
        float top=localSurface?localBounds.max.y+512:512;
        int count=Physics.SphereCastNonAlloc(new Vector3(x,top,z),.65f,Vector3.down,hits,1024,~0,QueryTriggerInteraction.Ignore);
        float nearest=float.PositiveInfinity;RaycastHit selected=default;
        for(int i=0;i<count;i++){var h=hits[i];if(h.collider.attachedRigidbody!=null||NeonCityVegetation.IsTreeStem(h.collider)||localSurface&&!h.collider.transform.IsChildOf(localOwner))continue;if(h.distance<nearest){nearest=h.distance;selected=h;}}
        if(count==hits.Length||!float.IsFinite(nearest)){Rejected++;return result;}
        var renderer=selected.collider.GetComponent<Renderer>();if(renderer==null)return result;Material m=renderer.sharedMaterial;
        // Retain the conservative road/roof clearance from the broad probe.
        if(m!=NeonLandscapeSurface.Ground&&!(m!=null&&m.name=="Neon Ring local ground blend"))return result;
        // A sphere can touch the raised bank beside the requested root while
        // the centre ray lies on the lower hills. Rejecting the entire sample
        // when that first bank collider misses created a long bare seam. Pick
        // the nearest actual centre hit among every broad-phase candidate.
        // Its triangle normal is authoritative; an edge-contact sphere normal
        // can be almost horizontal even on a gently sloping meadow.
        float nearestCentre=float.PositiveInfinity;RaycastHit centre=default;
        var ray=new Ray(new Vector3(x,top,z),Vector3.down);
        for(int i=0;i<count;i++){
            var collider=hits[i].collider;
            if(collider.attachedRigidbody!=null||localSurface&&!collider.transform.IsChildOf(localOwner))continue;
            bool intersects=collider.Raycast(ray,out var actual,1024);
            if(PreferCentreHit(intersects,actual.distance,nearestCentre)){nearestCentre=actual.distance;centre=actual;}
        }
        if(!float.IsFinite(nearestCentre)||centre.normal.y<.6f){Rejected++;return result;}
        renderer=centre.collider.GetComponent<Renderer>();if(renderer==null)return result;m=renderer.sharedMaterial;
        if(m!=NeonLandscapeSurface.Ground&&!(m!=null&&m.name=="Neon Ring local ground blend"))return result;
        result.height=centre.point.y;result.normal=centre.normal;result.valid=true;
        result.sourceId=EntityId.ToULong(centre.collider.GetEntityId());result.collider=centre.collider as MeshCollider;result.triangle=centre.triangleIndex;
        return result;
    }
    Surface SampleNative(float x,float z)
    {
        var result=new Surface();var point=new Vector2(x,z);
        if(!NeonMapGrassSurface.InPhysicalDomain(point))return result;
        var kind=NeonExactMapTerrain.CoverAt(x,z);if(kind==NeonExactMapTerrain.Cover.Water||kind==NeonExactMapTerrain.Cover.Pier)return result;
        if(nativeMask==null)nativeMask=NeonMapGrassMask.Prepare();
        if(!nativeMask.Clear(point,.65f)||NeonDestinations.Reserves(x,z,.65f))return result;
        const float top=512;int count=Physics.SphereCastNonAlloc(new Vector3(x,top,z),.65f,Vector3.down,hits,1024,~0,QueryTriggerInteraction.Ignore);
        float nearest=float.PositiveInfinity;RaycastHit broad=default;
        for(int i=0;i<count;i++){var hit=hits[i];if(hit.collider.attachedRigidbody!=null)continue;if(hit.distance<nearest){nearest=hit.distance;broad=hit;}}
        if(count==hits.Length||!float.IsFinite(nearest)||!NeonMapGrassSurface.IsTerrainCollider(broad.collider)){Rejected++;return result;}
        var ray=new Ray(new Vector3(x,top,z),Vector3.down);float nearestCentre=float.PositiveInfinity;RaycastHit centre=default;
        for(int i=0;i<count;i++){var collider=hits[i].collider;if(collider.attachedRigidbody!=null)continue;if(collider.Raycast(ray,out var hit,1024)&&PreferCentreHit(true,hit.distance,nearestCentre)){nearestCentre=hit.distance;centre=hit;}}
        if(!float.IsFinite(nearestCentre)||centre.normal.y<.6f||!NeonMapGrassSurface.IsGroundHit(centre,out _)){Rejected++;return result;}
        result.height=centre.point.y;result.normal=centre.normal;result.valid=true;result.native=true;result.cover=(byte)kind;
        result.sourceId=EntityId.ToULong(centre.collider.GetEntityId());result.collider=(MeshCollider)centre.collider;result.triangle=centre.triangleIndex;return result;
    }
    void CaptureNativeGrassFootprints()
    {
        nativeRadius=new float[SpeciesCount];nativeHeight=new float[SpeciesCount];
        void Read(int species,Mesh mesh,float width=1)
        {
            if(mesh==null||!mesh.isReadable)throw new InvalidOperationException("Native grass requires readable original source/LOD geometry");
            foreach(var p in mesh.vertices){nativeRadius[species]=Mathf.Max(nativeRadius[species],new Vector2(p.x,p.z).magnitude*width);nativeHeight[species]=Mathf.Max(nativeHeight[species],Mathf.Abs(p.y));}
        }
        for(int s=0;s<SpeciesCount;s++)Read(s,meshes[s]);
        for(int s=0;s<4;s++){Read(s,medium[s%2]);Read(s,farMesh,1.65f);}
        Read(5,swardCanopy);if(cityLawnBank!=null){Read(5,cityLawnBank.lawnNear);Read(5,cityLawnBank.lawnFar);}
    }
    static bool MixedSources(Surface a,Surface b,Surface c,Surface d)=>a.sourceId!=b.sourceId||a.sourceId!=c.sourceId||a.sourceId!=d.sourceId;
    void PrepareSurfaceGeometry(Surface[] grid)
    {
        Array.Clear(geometrySamples,0,geometrySamples.Length);
        for(int z=0;z<Side-1;z++)for(int x=0;x<Side-1;x++){
            int i=z*Side+x;var a=grid[i];var b=grid[i+1];var c=grid[i+Side];var d=grid[i+Side+1];
            if(!a.valid||!b.valid||!c.valid||!d.valid||(!MixedSources(a,b,c,d)&&!(a.native&&b.native&&c.native&&d.native)))continue;
            geometrySamples[i]=geometrySamples[i+1]=geometrySamples[i+Side]=geometrySamples[i+Side+1]=true;
        }
        for(int i=0;i<grid.Length;i++)if(geometrySamples[i]&&grid[i].collider!=null&&grid[i].triangle>=0)grid[i].geometry=GetSurfaceGeometry(grid[i].collider);
    }
    void PruneSurfaceGeometry()
    {
        staleGeometry.Clear();
        foreach(var pair in surfaceGeometry){var g=pair.Value;if(g.owner==null||g.mesh==null||!g.owner.enabled||!g.owner.gameObject.activeInHierarchy)staleGeometry.Add(pair.Key);}
        foreach(ulong id in staleGeometry){surfaceGeometryBytes-=surfaceGeometry[id].bytes;surfaceGeometry.Remove(id);}
    }
    SurfaceGeometry GetSurfaceGeometry(MeshCollider collider)
    {
        Mesh mesh=collider.sharedMesh;if(mesh==null||!mesh.isReadable||collider.convex)return null;
        ulong id=EntityId.ToULong(collider.GetEntityId());Matrix4x4 transform=collider.transform.localToWorldMatrix;
        if(surfaceGeometry.TryGetValue(id,out var old)){
            if(old.mesh==mesh&&old.transform==transform){old.touched=++geometryClock;return old;}
            surfaceGeometryBytes-=old.bytes;surfaceGeometry.Remove(id);
        }
        long indexCount=0;for(int i=0;i<mesh.subMeshCount;i++){if(mesh.GetTopology(i)!=MeshTopology.Triangles)return null;indexCount+=(long)mesh.GetIndexCount(i);}
        long bytes=mesh.vertexCount*16L+indexCount*8L;
        if(bytes>MaxSurfaceGeometryBytes||indexCount>int.MaxValue)return null;
        while(surfaceGeometry.Count>=MaxSurfaceGeometries||surfaceGeometryBytes+bytes>MaxSurfaceGeometryBytes){
            ulong remove=0;long oldest=long.MaxValue;foreach(var pair in surfaceGeometry)if(pair.Value.touched<oldest){oldest=pair.Value.touched;remove=pair.Key;}
            if(surfaceGeometry.Count==0)break;surfaceGeometryBytes-=surfaceGeometry[remove].bytes;surfaceGeometry.Remove(remove);
        }
        long snapshotTicks=Stopwatch.GetTimestamp();var vertices=mesh.vertices;var triangles=mesh.triangles;GeometrySnapshotMs+=Ms(snapshotTicks);
        var geometry=new SurfaceGeometry{owner=collider,mesh=mesh,transform=transform,vertices=vertices,triangles=triangles,bytes=bytes,touched=++geometryClock};
        // Unity object access ends here. The expensive weld dictionary,
        // transformed vertices and adjacency lists are built once on a worker,
        // rather than overrunning the sampling budget in a single frame.
        geometry.preparation=Task.Run(()=>PrepareGeometry(geometry));
        surfaceGeometry[id]=geometry;surfaceGeometryBytes+=bytes;return geometry;
    }
    static void PrepareGeometry(SurfaceGeometry geometry)
    {
        var vertices=geometry.vertices;var triangles=geometry.triangles;var transform=geometry.transform;
        // Exact-position welding joins UV-split vertices and the closed circuit
        // seam, without joining nearby but genuinely separate terrain surfaces.
        var welded=new Dictionary<Vector3,int>(vertices.Length);var canonical=new int[vertices.Length];
        for(int i=0;i<vertices.Length;i++){
            Vector3 point=vertices[i];if(!welded.TryGetValue(point,out int first)){first=i;welded.Add(point,i);}canonical[i]=first;
            vertices[i]=transform.MultiplyPoint3x4(point);
        }
        var heads=new int[vertices.Length];var next=new int[triangles.Length];for(int i=0;i<heads.Length;i++)heads[i]=-1;
        for(int i=0;i<triangles.Length;i++){int vertex=canonical[triangles[i]];triangles[i]=vertex;next[i]=heads[vertex];heads[vertex]=i;}
        geometry.heads=heads;geometry.next=next;
    }
    static bool TryTriangleHeight(Vector3 a,Vector3 b,Vector3 c,float x,float z,out float height)
    {
        height=0;Vector3 ab=b-a,ac=c-a;float determinant=ab.x*ac.z-ab.z*ac.x;
        Vector3 cross=Vector3.Cross(ab,ac);
        if(Math.Abs(determinant)<.0000001f||cross.y<=0||cross.y*cross.y<.36f*cross.sqrMagnitude)return false;
        float dx=x-a.x,dz=z-a.z,u=(dx*ac.z-dz*ac.x)/determinant,v=(ab.x*dz-ab.z*dx)/determinant;
        // A higher bank plane may only lift roots within that actual triangle.
        // Extrapolating its plane across the edge would float grass over hills.
        if(u<-.000001f||v<-.000001f||u+v>1.000001f)return false;
        height=a.y+ab.y*u+ac.y*v;return true;
    }
    static void AccumulateSurfaceHeight(Surface sample,float x,float z,ref float highest)
    {
        var g=sample.geometry;if(g==null||sample.triangle<0||sample.triangle>=g.triangles.Length/3)return;
        int first=sample.triangle*3;
        // Adjacent triangles cover thin curved-bank slivers which none of the
        // four sample corners happens to hit. At a vertex there are normally
        // six; exact footprint checks prevent crossing their outer boundary.
        for(int corner=0;corner<3;corner++)for(int entry=g.heads[g.triangles[first+corner]];entry>=0;entry=g.next[entry]){
            int triangle=entry-entry%3;
            if(TryTriangleHeight(g.vertices[g.triangles[triangle]],g.vertices[g.triangles[triangle+1]],g.vertices[g.triangles[triangle+2]],x,z,out float height))highest=Math.Max(highest,height);
        }
    }
    static float SurfaceHeight(Surface a,Surface b,Surface c,Surface d,float x,float z,float fallback)
    {
        if(!a.valid||!b.valid||!c.valid||!d.valid||(!MixedSources(a,b,c,d)&&!(a.native&&b.native&&c.native&&d.native))||a.geometry==null||b.geometry==null||c.geometry==null||d.geometry==null)return fallback;
        float highest=float.NegativeInfinity;
        AccumulateSurfaceHeight(a,x,z,ref highest);AccumulateSurfaceHeight(b,x,z,ref highest);AccumulateSurfaceHeight(c,x,z,ref highest);AccumulateSurfaceHeight(d,x,z,ref highest);
        return float.IsNegativeInfinity(highest)?fallback:highest;
    }
    static void ValidateSurfaceFootprints()
    {
        var upper=new[]{new Vector3(0,10,0),new Vector3(0,10,2),new Vector3(2,10,0)};
        if(!TryTriangleHeight(upper[0],upper[1],upper[2],.5f,.5f,out float inside)||inside!=10)
            throw new InvalidOperationException("Meadow root did not follow the visible bank triangle");
        if(TryTriangleHeight(upper[0],upper[1],upper[2],1.5f,1.5f,out _))
            throw new InvalidOperationException("Meadow bank plane escaped its triangle footprint");
        var lower=new[]{new Vector3(0,8,0),new Vector3(0,8,4),new Vector3(4,8,0)};
        if(!TryTriangleHeight(lower[0],lower[1],lower[2],1.5f,1.5f,out float below)||below!=8)
            throw new InvalidOperationException("Meadow root missed the lower terrain outside the bank");
        SurfaceGeometry Fixture(Vector3[] vertices,int[] triangles){
            var heads=new int[vertices.Length];var next=new int[triangles.Length];for(int i=0;i<heads.Length;i++)heads[i]=-1;
            for(int i=0;i<triangles.Length;i++){int vertex=triangles[i];next[i]=heads[vertex];heads[vertex]=i;}
            return new SurfaceGeometry{vertices=vertices,triangles=triangles,heads=heads,next=next};
        }
        var bank=new Surface{valid=true,sourceId=1,triangle=0,geometry=Fixture(new[]{upper[0],upper[1],upper[2],new Vector3(2,10,2)},new[]{0,1,2,2,1,3})};
        var hills=new Surface{valid=true,sourceId=2,triangle=0,geometry=Fixture(lower,new[]{0,1,2})};
        // The selected upper triangle misses this point, but its connected
        // triangle owns it. This is the narrow-bank sliver regression.
        if(SurfaceHeight(bank,hills,hills,hills,1.5f,1.5f,9)!=10)
            throw new InvalidOperationException("Meadow missed a connected bank triangle between samples");
        if(SurfaceHeight(bank,hills,hills,hills,2.5f,.5f,9)!=8)
            throw new InvalidOperationException("Meadow floated above lower ground outside the bank");
        if(SurfaceHeight(bank,hills,hills,hills,5,5,7)!=7||SurfaceHeight(bank,bank,bank,bank,1,1,9)!=9)
            throw new InvalidOperationException("Meadow lost its unsupported/single-surface fallback");
        var invalid=new Surface();if(SurfaceHeight(bank,hills,hills,invalid,1,1,7)!=7)
            throw new InvalidOperationException("Meadow footprint processing overrode road/roof rejection");
    }
    static bool PreferCentreHit(bool intersects,float distance,float nearest)=>intersects&&float.IsFinite(distance)&&distance<nearest;
    static void ValidateCentreSelection()
    {
        float nearest=float.PositiveInfinity;int chosen=-1;
        // The broad sphere first touches an upper bank outside its footprint.
        // That collider's centre miss must not hide the valid lower meadow.
        var intersects=new[]{false,true,true};var distance=new[]{0f,512f,514f};
        for(int i=0;i<distance.Length;i++)if(PreferCentreHit(intersects[i],distance[i],nearest)){nearest=distance[i];chosen=i;}
        if(chosen!=1||nearest!=512)throw new InvalidOperationException("Meadow bank centre miss rejected valid lower terrain");
        // A later, genuinely higher centre surface must win regardless of the
        // broad-phase order or the sphere's nearly horizontal edge normal.
        if(!PreferCentreHit(true,510,nearest)||PreferCentreHit(false,0,nearest)||PreferCentreHit(true,float.NaN,nearest))
            throw new InvalidOperationException("Meadow centre-surface selection lost nearest valid hit");
        var edgeNormal=new Vector3(.995f,.1f,0);var centreNormal=new Vector3(.1f,.995f,0);
        if(edgeNormal.y>=.6f||centreNormal.y<.6f)throw new InvalidOperationException("Meadow slope regression fixture is invalid");
    }
    // Explicit diagnostic microbenchmark; excluded from driving frame statistics.
    public string Benchmark(Vector3 p)
    {
        long ticks=Stopwatch.GetTimestamp();int count=0;
        for(int i=0;i<1536;i++){float x=p.x+(i%48)/3f,z=p.z+(i/48)/2f;float h=OpenWorldLandscape.GroundSurfaceHeight(x,z);count+=Physics.SphereCastNonAlloc(new Vector3(x,h+30,z),.72f,Vector3.down,hits,31,~0,QueryTriggerInteraction.Ignore);}
        double oldMs=Ms(ticks);ticks=Stopwatch.GetTimestamp();for(int i=0;i<81;i++)Sample(p.x+(i%9)*2,p.z+(i/9)*2);double gridMs=Ms(ticks);
        return $"Loaded location {p}; old 1536 terrain-height + physics probes {oldMs:F3} ms (candidate validation/matrices not included); new 81 complete collider-grid samples {gridMs:F3} ms. Old physics hits {count}. This is a local CPU microbenchmark, not an FPS comparison.\n";
    }
    static float Hash(int x,int z){unchecked{uint h=(uint)(x*73856093^z*19349663^91283);h^=h>>16;h*=2246822519u;h^=h>>13;return (h&0xffffff)/16777215f;}}
    static float Lerp(float a,float b,float t)=>a+(b-a)*t;
    static float Noise(float x,float z){int ix=(int)Math.Floor(x),iz=(int)Math.Floor(z);float u=x-ix,v=z-iz;u=u*u*(3-2*u);v=v*v*(3-2*v);return Lerp(Lerp(Hash(ix,iz),Hash(ix+1,iz),u),Lerp(Hash(ix,iz+1),Hash(ix+1,iz+1),u),v);}
    static int InterpolationCell(float localX,float localZ,out float u,out float v)
    {
        // Converting Random.NextDouble to float (or adding the stratum offset)
        // can round the final position to exactly 16 m. Use the last CELL,
        // retaining a weight of one at its outer vertex on the 9x9 sample grid.
        int gx=Math.Min(Side-2,Math.Max(0,(int)(localX/2))),gz=Math.Min(Side-2,Math.Max(0,(int)(localZ/2)));
        u=localX/2-gx;v=localZ/2-gz;return gz*Side+gx;
    }
    // Pure numerical regression for the editor build check; no Unity objects,
    // physics or resources are needed. It exercises the production cell helper.
    public static int ValidateInterpolationGrid()
    {
        ValidateCentreSelection();ValidateSurfaceFootprints();ValidateSlopeFootprints();
        float nearUpper=(float)(1.0-1.0/int.MaxValue);
        float roundedX=(47f+nearUpper)/3f,roundedZ=(31f+nearUpper)/2f;
        if(roundedX!=Tile||roundedZ!=Tile)throw new InvalidOperationException("Grass rounding regression did not reach the upper tile edge");
        var positions=new List<float>{0f,Tile,roundedX,roundedZ};
        for(int n=1;n<Side-1;n++){positions.Add(n*2f-.000001f);positions.Add(n*2f);positions.Add(n*2f+.000001f);}
        var heights=new float[Side*Side];for(int z=0;z<Side;z++)for(int x=0;x<Side;x++)heights[z*Side+x]=x*2f*3f+z*2f*7f;
        int cases=0;
        foreach(float x in positions)foreach(float z in positions){
            int id=InterpolationCell(x,z,out float u,out float v);
            if(id<0||id+Side+1>=heights.Length||u<0||u>1||v<0||v>1)throw new InvalidOperationException("Grass interpolation escaped the sample grid");
            float h=Lerp(Lerp(heights[id],heights[id+1],u),Lerp(heights[id+Side],heights[id+Side+1],u),v);
            if(Math.Abs(h-(x*3f+z*7f))>.00005f)throw new InvalidOperationException("Grass interpolation changed the sampled plane");
            if(x==Tile&&u!=1||z==Tile&&v!=1)throw new InvalidOperationException("Grass upper-edge interpolation lost its endpoint");
            cases++;
        }
        return cases;
    }
    // Preserve the horizontal covering footprint while laying its base on the
    // sampled plane. A normal rotation alone shrinks x/z coverage by cos(slope).
    // Vertical projection instead raises/lower roots, without opening gaps in
    // the proven half-metre understorey strata. Valid samples have normal.y>=.6.
    static void RootedFootprint(Vector3 normal,float angle,out Vector3 right,out Vector3 forward)
    {
        float sin=(float)Math.Sin(angle),cos=(float)Math.Cos(angle),inverseY=1f/Math.Max(.01f,normal.y);
        right=new Vector3(cos,-(normal.x*cos-normal.z*sin)*inverseY,-sin);
        forward=new Vector3(sin,-(normal.x*sin+normal.z*cos)*inverseY,cos);
    }
    static void ValidateSlopeFootprints()
    {
        foreach(float slope in new[]{-50f,-35f,0f,20f,35f,50f})foreach(float bearing in new[]{0f,.71f,1.57f}){
            float radians=slope*.0174532925f;var normal=new Vector3(-(float)Math.Sin(radians)*(float)Math.Cos(bearing),(float)Math.Cos(radians),-(float)Math.Sin(radians)*(float)Math.Sin(bearing));
            for(int turn=0;turn<12;turn++)foreach(float width in new[]{1.17f,1.43f}){
                float angle=turn*.523598776f;RootedFootprint(normal,angle,out var right,out var forward);
                if(Math.Abs(Vector3.Dot(normal,right))>.00001f||Math.Abs(Vector3.Dot(normal,forward))>.00001f)
                    throw new InvalidOperationException("Meadow low-cover root plane left the sampled slope");
                foreach(float x in new[]{-.35f,.35f})foreach(float z in new[]{-.35f,.35f}){
                    Vector3 p=(right*x+forward*z)*width;
                    float flatX=((float)Math.Cos(angle)*x+(float)Math.Sin(angle)*z)*width;
                    float flatZ=(-(float)Math.Sin(angle)*x+(float)Math.Cos(angle)*z)*width;
                    if(Math.Abs(p.x-flatX)>.000001f||Math.Abs(p.z-flatZ)>.000001f||Math.Abs(Vector3.Dot(p,normal))>.00001f)
                        throw new InvalidOperationException("Meadow slope compensation shrank or floated its covering footprint");
                }
                float spanX=.70f*width*(Math.Abs(right.x)+Math.Abs(forward.x));
                float spanZ=.70f*width*(Math.Abs(right.z)+Math.Abs(forward.z));
                if(spanX<.819f-.00001f||spanZ<.819f-.00001f)
                    throw new InvalidOperationException("Meadow slope opened a gap between half-metre strata");
            }
        }
    }
    static Patch Populate(Vector2Int key,Surface[] grid,bool urbanTrim=true,bool nativeMap=false,NeonMapGrassMask mask=null,float[] radius=null,float[] sourceHeight=null)
    {
        int worldX=(int)Math.Floor((key.x*Tile+8+5000)/1000),worldZ=(int)Math.Floor((key.y*Tile+8+5000)/1000);
        bool cityLawn=false,woodland=false;
        if(nativeMap){foreach(var sample in grid)if(sample.valid){cityLawn|=sample.cover==(byte)NeonExactMapTerrain.Cover.Urban;woodland|=sample.cover==(byte)NeonExactMapTerrain.Cover.Hills;}woodland&=!cityLawn;if(mask==null||radius==null||sourceHeight==null)throw new InvalidOperationException("Native grass worker masks/source envelopes missing");}
        else{cityLawn=urbanTrim&&NeonCityGreenPlan.Enabled&&NeonCityBuildings.IsCityChunk(worldX,worldZ);woodland=urbanTrim&&worldX>=0&&worldX<10&&worldZ>=0&&worldZ<10&&NeonForestLayout.IsForestChunk(worldX,worldZ);}
        bool grows=false;
        for(int z=0;z<Side-1&&!grows;z++)for(int x=0;x<Side-1;x++){
            int k=z*Side+x;if(grid[k].valid&&grid[k+1].valid&&grid[k+Side].valid&&grid[k+Side+1].valid){grows=true;break;}
        }
        if(!grows){
            var empty=new Patch{plants=new Matrix4x4[SpeciesCount][][],distant=Array.Empty<Matrix4x4[]>(),bounds=new Bounds(new Vector3(key.x*Tile+8,0,key.y*Tile+8),new Vector3(20,3,20))};
            for(int j=0;j<SpeciesCount;j++)empty.plants[j]=Array.Empty<Matrix4x4[]>();return empty;
        }
        if(!populationBuffers.TryTake(out var buffers))buffers=new PopulationBuffers();
        var lists=buffers.plants;var distant=buffers.distant;
        try{
        var random=new System.Random(unchecked(key.x*73856093^key.y*19349663^91283));float low=10000,high=-10000;
        // A continuous low sward is independent of the taller seed grasses. A
        // flower patch therefore never removes the grass carpet underneath it.
        // Each layer is stratified in world space, with no density holes or
        // regular alternating species. The original scanned meshes are retained.
        for(int layer=0;layer<(cityLawn?1:2);layer++){
            int columns=layer==0?32:20,rows=32;
            for(int i=0;i<columns*rows;i++){
                float jitterX=(float)random.NextDouble(),jitterZ=(float)random.NextDouble();
                // Neighbouring half-metre understorey cells may vary naturally,
                // but their centres never separate by the old full metre.
                // Taller grasses/flowers retain unrestricted stratified jitter.
                if(layer==0){jitterX=.25f+.5f*jitterX;jitterZ=.25f+.5f*jitterZ;}
                float lx=((i%columns)+jitterX)*Tile/columns,lz=((i/columns)+jitterZ)*Tile/rows;
                float x=key.x*Tile+lx,z=key.y*Tile+lz;
                if(nativeMap && NeonExteriorPlaces.SuppressGrass(x,z))continue;
                bool city=nativeMap?cityLawn:urbanTrim&&Math.Abs(x)<1000&&Math.Abs(z)<1000;
                if(!nativeMap&&city&&NeonCityGreenPlan.ExcludesGenericGrass(x,z))continue;
                int id=InterpolationCell(lx,lz,out float u,out float v);var a=grid[id];var b=grid[id+1];var c=grid[id+Side];var d=grid[id+Side+1];
                if(!a.valid||!b.valid||!c.valid||!d.valid)continue;
                float h=SurfaceHeight(a,b,c,d,x,z,Lerp(Lerp(a.height,b.height,u),Lerp(c.height,d.height,u),v));
                Vector3 normal=Vector3.Lerp(Vector3.Lerp(a.normal,b.normal,u),Vector3.Lerp(c.normal,d.normal,u),v);
                float ecology=Noise((x+1129)*.043f,(z+3428)*.043f),flowerPatch=Noise((x+271)*.24f,(z-417)*.24f);
                float clump=Noise((x-719)*.43f,(z+196)*.43f);
                float choice=(float)random.NextDouble(),scale=Lerp(.74f,1.2f,(float)random.NextDouble()),angle=(float)random.NextDouble()*6.2831853f;
                int species=5;
                if(layer==1){
                    float flowerChance=woodland?Lerp(.025f,.12f,flowerPatch*flowerPatch):Lerp(.06f,.25f,flowerPatch*flowerPatch);
                    // Flower islands and shaded fern beds follow the same metre-scale patch across tiles.
                    float herbBed=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.42f,.75f,flowerPatch));
                    flowerChance*=Lerp(.25f,2.15f,herbBed);
                    if(woodland && ecology>.57f && choice<.33f*herbBed)species=6;
                    else if(choice<flowerChance)species=4;
                    else if(choice<flowerChance+.10f*ecology)species=6;
                    else if(choice<flowerChance+.10f*ecology+.10f*(1-ecology))species=7;
                    else {
                        // Fine seed-bearing meadow grass dominates. The broad
                        // second scanned species remains in occasional patches,
                        // rather than reading as metre-wide ornamental reeds.
                        float kind=Hash((int)Math.Floor(x*2.1f),(int)Math.Floor(z*2.1f));
                        // Existing pale seed panicles belong to Plant0; the
                        // second fine specimen is leafy. Blend coherent seed
                        // patches instead of alternating disconnected species.
                        float seedChance=Lerp(.48f,.80f,clump);
                        species=kind<seedChance?0:kind<.90f?1:kind<.95f?2:3;
                    }
                }
                if(city&&NeonCityGreenPlan.Enabled&&layer==1)
                    species=flowerPatch>.64f && choice<.27f ? 4 : choice<.12f ? 0 : 1;
                // Plant5 is a dense bed of complete small original Bermuda
                // plants. Keep their natural slender blades upright;
                // stretching one sparse tuft 3.2x created flat ornamental leaves.
                float height=species==5?Lerp(.7f,1.5f,clump*clump)*Lerp(.9f,1.05f,ecology):
                    species==4?Lerp(1.2f,1.65f,flowerPatch):species==7?Lerp(1.3f,1.8f,flowerPatch):
                    species==6?Lerp(.80f,1.20f,flowerPatch):city?.6f:Lerp(.68f,1.02f,clump);
                if(species==0&&!city)height*=Lerp(1.04f,1.14f,clump);
                if(species==2||species==3)height*=.78f;
                if(cityLawn)height=Lerp(.45f,.72f,ecology)*Lerp(.90f,1.10f,clump)*(species==4?1.25f:1f);
                // Woodland has low shade-tolerant cover, with taller grasses and
                // wildflowers in its small openings. Meadows keep their dense sward.
                if(woodland)height*=species==5?.89f:Lerp(.76f,1.12f,ecology);
                // Neighbouring tall leaves lean as a living patch, with local
                // variation. Low cover keeps its proven independent rotation.
                if(species<4)angle=ecology*5f+clump*1.2f+(angle-3.1415927f)*.24f;
                // Shorter patches keep their covering footprint. Coupling width
                // to height scale previously shrank the low bed into separated
                // islands, leaving visible soil channels between live plants.
                float width=species==5?1.3f*Lerp(.9f,1.1f,choice):scale*(species>=6?1.4f:species==4?1.08f:species<2?.86f:.62f);
                if(woodland && species<6)width*=Lerp(1.07f,1.22f,clump);
                Vector3 up=(Vector3.up*.72f+normal*.28f).normalized,forward=new Vector3((float)Math.Sin(angle),0,(float)Math.Cos(angle));forward=(forward-up*Vector3.Dot(forward,up)).normalized;Vector3 right=Vector3.Cross(up,forward);
                // Each original low bed contains many roots across its width.
                // Keeping that bed mostly horizontal on a bank buried its uphill
                // half and floated the downhill edge into repeated green shelves.
                if(species==5){up=normal.normalized;RootedFootprint(normal,angle,out right,out forward);}
                var m=new Matrix4x4();m.SetColumn(0,new Vector4(right.x,right.y,right.z,0)*width);m.SetColumn(1,new Vector4(up.x,up.y,up.z,0)*(height*scale));m.SetColumn(2,new Vector4(forward.x,forward.y,forward.z,0)*width);m.SetColumn(3,new Vector4(x,h-.012f,z,1));
                // Full source/LOD vertex extents plus the bounded shader wind
                // and blade arch protect complete roots, not only sample points.
                if(nativeMap){float extent=radius[species]*width+sourceHeight[species]*(height*scale)*Mathf.Sqrt(up.x*up.x+up.z*up.z)+.55f;if(!mask.Clear(new Vector2(x,z),extent)||!NeonMapGrassSurface.ContainsPhysicalBounds(new Rect(x-extent,z-extent,extent*2,extent*2)))continue;}
                lists[species].Add(m);
                // The albedo-baked canopy covers the entire sward beyond the
                // mesh LOD. All four grass species contribute; it no longer
                // samples only the even-numbered strata of the original grid.
                if(layer==1&&species<4&&Hash(i+key.x*43,key.y*37)>.36f){
                    // The paired original-plant canopy photograph covers a
                    // wider area than one near tuft, at six triangles each.
                    var canopy=m;RootedFootprint(normal,angle,out var canopyRight,out var canopyForward);
                    canopy.SetColumn(0,new Vector4(canopyRight.x,canopyRight.y,canopyRight.z,0)*(width*1.65f));
                    canopy.SetColumn(2,new Vector4(canopyForward.x,canopyForward.y,canopyForward.z,0)*(width*1.65f));distant.Add(canopy);
                }
                low=Math.Min(low,h);high=Math.Max(high,h);
            }
        }
        var patch=new Patch{plants=new Matrix4x4[SpeciesCount][][],distant=Batch(distant),lawn=cityLawn,nativeLawn=nativeMap&&cityLawn};patch.bytes=distant.Count*64L;
        if(patch.nativeLawn){patch.lawnMiddle=NativeLawnLod(lists[5],1,1.55f,mask,radius[5],sourceHeight[5],buffers);patch.lawnFar=NativeLawnLod(lists[5],2,2.65f,mask,radius[5],sourceHeight[5],buffers);foreach(var batch in patch.lawnMiddle)patch.bytes+=batch.Length*64L;foreach(var batch in patch.lawnFar)patch.bytes+=batch.Length*64L;}
        for(int j=0;j<SpeciesCount;j++){patch.plants[j]=Batch(lists[j]);patch.instances+=lists[j].Count;patch.bytes+=lists[j].Count*64L;}
        if(low>high)low=high=0;patch.bounds=new Bounds(new Vector3(key.x*Tile+8,(low+high)*.5f+.5f,key.y*Tile+8),new Vector3(20,high-low+3,20));return patch;
        }
        finally{buffers.Clear();populationBuffers.Add(buffers);}
    }
    // Native city-only presentation LODs retain EVERY original cached root.
    // A coarser photo cluster uses one existing root, never a shifted centre;
    // its entire enlarged source/wind envelope is checked by the SAME mask.
    static Matrix4x4[][] NativeLawnLod(List<Matrix4x4> roots,int metres,float width,NeonMapGrassMask mask,float radius,float height,PopulationBuffers buffers)
    {
        if(roots.Count==0)return Array.Empty<Matrix4x4[]>();
        int side=16/metres,groups=side*side,bx=Mathf.FloorToInt(roots[0].m03/16)*16/metres,bz=Mathf.FloorToInt(roots[0].m23/16)*16/metres;
        var output=buffers.lawnLod;output.Clear();var scores=buffers.lawnScores;var candidates=buffers.lawnCandidates;var fallback=buffers.lawnFallback;
        for(int i=0;i<groups;i++){scores[i]=float.PositiveInfinity;fallback[i]=false;}
        int Group(Matrix4x4 m){int x=Mathf.FloorToInt(m.m03/metres)-bx,z=Mathf.FloorToInt(m.m23/metres)-bz;if((uint)x>=(uint)side||(uint)z>=(uint)side)throw new InvalidOperationException("Original lawn root escaped its exact16m source tile");return z*side+x;}
        foreach(var m in roots)
        {
            int group=Group(m),x=group%side,z=group/side;float dx=m.m03-(bx+x+.5f)*metres,dz=m.m23-(bz+z+.5f)*metres,d=dx*dx+dz*dz;
            if(d<scores[group]){scores[group]=d;candidates[group]=m;}
        }
        for(int group=0;group<groups;group++)
        {
            if(float.IsPositiveInfinity(scores[group]))continue;var m=candidates[group];var right=(Vector3)m.GetColumn(0);var forward=(Vector3)m.GetColumn(2);var up=(Vector3)m.GetColumn(1);
            float extent=radius*width+height*Mathf.Sqrt(up.x*up.x+up.z*up.z)+.55f;
            if(mask.Clear(new Vector2(m.m03,m.m23),extent)&&NeonMapGrassSurface.ContainsPhysicalBounds(new Rect(m.m03-extent,m.m23-extent,extent*2,extent*2))){right=right.normalized*width;forward=forward.normalized*width;m.SetColumn(0,new Vector4(right.x,right.y,right.z,0));m.SetColumn(2,new Vector4(forward.x,forward.y,forward.z,0));output.Add(m);}
            else fallback[group]=true;
            // A narrow real verge cannot safely use an enlarged photo. Keep
            // its original fully checked small clusters instead of crossing it.
        }
        foreach(var m in roots)if(fallback[Group(m)])output.Add(m);
        return Batch(output);
    }
    Material NativeLawnMaterial(Material source,string name,bool canopy)
    {
        var value=new Material(source){name=name,enableInstancing=true};
        bool fine=source.HasProperty("_Lawn")&&source.GetFloat("_Lawn")>.5f;
        var fineTint=new Color(.33f,.34f,.36f,1);
        // Shader Color properties are converted to linear space on upload.
        // The blade/atlas colours are already linear: encode the intended
        // albedo multiplier once, instead of darkening each far patch twice.
        if(QualitySettings.activeColorSpace==ColorSpace.Linear)fineTint=fineTint.gamma;
        value.SetFloat("_Freshness",0);value.SetFloat("_Lawn",fine?1:0);value.SetColor("_BaseColor",fine?fineTint:new Color(.98f,1.01f,.94f,1));
        // The unlit canopy scan averages roughly half the linear albedo of
        // Grass004. Balance that original photograph, rather than painting
        // dark disconnected stamps onto the brighter photographic substrate.
        value.SetFloat("_GroundedSward",1);value.SetFloat("_GroundAlbedoScale",canopy?1.55f:1.1f);
        value.SetFloat("_GroundCanopy",canopy?1:0);
        value.SetFloat("_Transmission",.025f);value.SetFloat("_Wind",canopy||fine?.012f:.025f);value.SetFloat("_SwardBend",0);
        if(canopy){value.SetFloat("_VolumeNormals",1);value.SetFloat("_NormalStrength",0);value.EnableKeyword("NEON_CANOPY_FAST");}
        return value;
    }
    // Actual submitted instances never exceed these original caps. Far fade
    // rejects retain their old budget slots/order, so no later visible root is
    // admitted by this exact invisible-submission optimization. No GPU-time claim.
    public const int MaximumNativeLawnNear=256,MaximumNativeLawnMiddle=4096,MaximumNativeLawnFar=8192;
    public int NativeLawnNearInstances {get;private set;}public int NativeLawnMiddleInstances {get;private set;}public int NativeLawnFarInstances {get;private set;}
    public int NativeLawnBudgetLimited {get;private set;}public long NativeLawnTriangles {get;private set;}
    // Far fade is evaluated from each fragment's world position (_RootFade=0),
    // not its root. Enclose the complete source mesh after the actual matrix and
    // every native wind phase/weather value. Unknown material states fail open.
    // Native calls always DrawProperties(fade,0), so _SwardBend is exactly zero.
    void PrepareNativeLawnFarFadeCull()
    {
        nativeLawnFarFadeCullReady=false;
        if(!nativeLawnFarFadeCullEnabled||swardCanopy==null||nativeLawnCanopyMaterial==null||
            nativeLawnCanopyMaterial.shader==null||nativeLawnCanopyMaterial.shader.name!="NeonDistrict/Instanced Meadow Wind"||
            nativeLawnCanopyMaterial.GetFloat("_RootFade")!=0||nativeLawnCanopyMaterial.GetFloat("_Lawn")!=0)return;
        float wind=nativeLawnCanopyMaterial.GetFloat("_Wind"),rain=Shader.GetGlobalFloat("_NeonWeatherRain");
        if(!float.IsFinite(wind)||!float.IsFinite(rain)||Mathf.Abs(rain)>1)return;
        nativeLawnFarFadeMeshBounds=swardCanopy.bounds;
        var c=nativeLawnFarFadeMeshBounds.center;var e=nativeLawnFarFadeMeshBounds.extents;
        if(!float.IsFinite(c.x)||!float.IsFinite(c.y)||!float.IsFinite(c.z)||
            !float.IsFinite(e.x)||!float.IsFinite(e.y)||!float.IsFinite(e.z)||e.x<0||e.y<0||e.z<0)return;
        // Shader wave is sin + .24*sin, strength is in[0,1]. 1.25 exceeds
        // the1.24 mathematical maximum;1.55 covers every authored rain[0,1]
        // even if weather changes between this callback and a later draw.
        nativeLawnFarFadeWindX=1.25*Math.Abs((double)wind)*1.55;
        nativeLawnFarFadeWindZ=.4*nativeLawnFarFadeWindX;
        nativeLawnFarFadeCullReady=true;
    }
    bool NativeLawnFarFullyFaded(Matrix4x4 matrix,Vector3 eye,Vector4 fade)
    {
        if(!nativeLawnFarFadeCullReady||fade.x<=0||fade.y<=fade.x)return false;
        var c=nativeLawnFarFadeMeshBounds.center;var e=nativeLawnFarFadeMeshBounds.extents;
        double x=(double)matrix.m00*c.x+(double)matrix.m01*c.y+(double)matrix.m02*c.z+matrix.m03;
        double z=(double)matrix.m20*c.x+(double)matrix.m21*c.y+(double)matrix.m22*c.z+matrix.m23;
        double ex=Math.Abs((double)matrix.m00)*e.x+Math.Abs((double)matrix.m01)*e.y+Math.Abs((double)matrix.m02)*e.z;
        double ez=Math.Abs((double)matrix.m20)*e.x+Math.Abs((double)matrix.m21)*e.y+Math.Abs((double)matrix.m22)*e.z;
        // Absolute-operation bounds also cover tilted/nonuniform/negative scale.
        // Extra coordinate-scaled slack protects against float matrix/vertex and
        // shader arithmetic rounding; a nonfinite result can never pass '<'.
        double slackX=.001+.000001*(Math.Abs((double)matrix.m00)*(Math.Abs(c.x)+e.x)+Math.Abs((double)matrix.m01)*(Math.Abs(c.y)+e.y)+Math.Abs((double)matrix.m02)*(Math.Abs(c.z)+e.z)+Math.Abs((double)matrix.m03)+Math.Abs((double)eye.x));
        double slackZ=.001+.000001*(Math.Abs((double)matrix.m20)*(Math.Abs(c.x)+e.x)+Math.Abs((double)matrix.m21)*(Math.Abs(c.y)+e.y)+Math.Abs((double)matrix.m22)*(Math.Abs(c.z)+e.z)+Math.Abs((double)matrix.m23)+Math.Abs((double)eye.z));
        double dx=Math.Abs(x-eye.x)+ex+nativeLawnFarFadeWindX+slackX;
        double dz=Math.Abs(z-eye.z)+ez+nativeLawnFarFadeWindZ+slackZ;
        return dx*dx+dz*dz<(double)fade.x*fade.x;
    }
    static int CompareNativeNear(in Matrix4x4 a,float distanceA,in Matrix4x4 b,float distanceB)
    {
        int order=distanceA.CompareTo(distanceB);if(order!=0)return order;
        order=a.m03.CompareTo(b.m03);if(order!=0)return order;
        order=a.m23.CompareTo(b.m23);if(order!=0)return order;
        // Original roots are unique, but resolve coincident transforms as well
        // so equal-distance submissions never depend on tile iteration order.
        for(int i=0;i<16;i++){order=a[i].CompareTo(b[i]);if(order!=0)return order;}return 0;
    }
    void OfferNativeNear(in Matrix4x4 value,float distanceSquared)
    {
        // A fixed max-heap reuses the existing GPU batch and one 1KB score
        // buffer. No sorting, growth, allocations or population changes per draw.
        var values=nativeLawnNearDraw.instances;var distances=nativeLawnNearDistances;
        int count=nativeLawnNearDraw.count,slot;
        if(count<MaximumNativeLawnNear)
        {
            slot=count;nativeLawnNearDraw.count=count+1;
            while(slot>0)
            {
                int parent=(slot-1)/2;if(CompareNativeNear(value,distanceSquared,values[parent],distances[parent])<=0)break;
                values[slot]=values[parent];distances[slot]=distances[parent];slot=parent;
            }
        }
        else
        {
            NativeLawnBudgetLimited++;
            if(CompareNativeNear(value,distanceSquared,values[0],distances[0])>=0)return;
            slot=0;
            while(slot*2+1<count)
            {
                int child=slot*2+1;
                if(child+1<count&&CompareNativeNear(values[child+1],distances[child+1],values[child],distances[child])>0)child++;
                if(CompareNativeNear(value,distanceSquared,values[child],distances[child])>=0)break;
                values[slot]=values[child];distances[slot]=distances[child];slot=child;
            }
        }
        values[slot]=value;distances[slot]=distanceSquared;
    }
    void RenderNativeLawn(Mesh mesh,Material material,Matrix4x4[][] values,Vector4 fade,Camera camera,float limit,InstanceDrawBatch batch,int maximum,ref int submitted,bool farFadeCull=false)
    {
        limit += GrassDistance(fade.w) - fade.w;
        Vector4 visibleFade = GrassFade(fade);
        float squared=limit*limit;var eye=camera.transform.position;
        long trianglesPerInstance = mesh.GetIndexCount(0) / 3;
        foreach(var valuesBatch in values)foreach(var m in valuesBatch)
        {
            float x=m.m03-eye.x,z=m.m23-eye.z;if(x*x+z*z>squared)continue;
            var centre=new Vector3(m.m03,m.m13+.25f,m.m23);bool visible=true;
            foreach(var plane in planes)if(Vector3.Dot(plane.normal,centre)+plane.distance < -2.4f){visible=false;break;}if(!visible)continue;
            if(batch==nativeLawnNearDraw){OfferNativeNear(m,x*x+z*z);continue;}
            if((farFadeCull?nativeLawnFarBudgetUsed:submitted)>=maximum){NativeLawnBudgetLimited++;continue;}
            if(farFadeCull)
            {
                nativeLawnFarBudgetUsed++;
                if(nativeLawnFarFadeCullEnabled&&NativeLawnFarFullyFaded(m,eye,visibleFade)){NativeLawnFarFadeCulledInstances++;NativeLawnFarFadeCulledTriangles+=trianglesPerInstance;continue;}
            }
            submitted++;batch.instances[batch.count++]=m;NativeLawnTriangles+=trianglesPerInstance;
            if(batch.count==InstanceBatchSize){DrawProperties(fade,0,camera);Submit(mesh,material,batch.instances,batch.count,false,camera);batch.count=0;}
        }
    }
    static Matrix4x4[][] Batch(List<Matrix4x4> matrices)
    {
        var batches=new Matrix4x4[(matrices.Count+InstanceBatchSize-1)/InstanceBatchSize][];
        for(int first=0,i=0;first<matrices.Count;first+=InstanceBatchSize,i++){
            int count=Math.Min(InstanceBatchSize,matrices.Count-first);batches[i]=new Matrix4x4[count];matrices.CopyTo(first,batches[i],0,count);
        }
        return batches;
    }
    // Build-time regression for the denser sward: GPU API limits, empty-road
    // rejection and deterministic populations are correctness requirements.
    public static string ValidateMeadowDistribution()
    {
        var grid=new Surface[Side*Side];for(int i=0;i<grid.Length;i++)grid[i]=new Surface{valid=true,height=0,normal=Vector3.up};
        int total=0,lowCover=0;long largest=0;var speciesSeen=new bool[SpeciesCount];
        foreach(var key in new[]{new Vector2Int(0,0),new Vector2Int(-187,194),new Vector2Int(188,202)}){
            Patch a=Populate(key,grid,false),b=Populate(key,grid,false);int count=0;
            for(int species=0;species<SpeciesCount;species++){
                int speciesCount=0;
                for(int batch=0;batch<a.plants[species].Length;batch++){
                    var matrices=a.plants[species][batch];if(matrices.Length<1||matrices.Length>InstanceBatchSize)throw new InvalidOperationException("Meadow exceeds instanced draw limit");
                    for(int instance=0;instance<matrices.Length;instance++){
                        var m=matrices[instance];if(m!=b.plants[species][batch][instance])throw new InvalidOperationException("Meadow regrowth is nondeterministic");
                        if(m.m03<key.x*Tile||m.m03>(key.x+1)*Tile||m.m23<key.y*Tile||m.m23>(key.y+1)*Tile||!float.IsFinite(m.m11))throw new InvalidOperationException("Meadow transform escaped sampled tile");
                        if(species==5){
                            float width=new Vector3(m.m00,m.m10,m.m20).magnitude;
                            float x=(m.m03-key.x*Tile)*2,z=(m.m23-key.y*Tile)*2;
                            float jitterX=x-(float)Math.Floor(x),jitterZ=z-(float)Math.Floor(z);
                            if(width<1.1699f||width>1.4301f||jitterX<.249f||jitterX>.751f||jitterZ<.249f||jitterZ>.751f)
                                throw new InvalidOperationException("Meadow understorey lost its closed covering footprint");
                        }
                    }
                    speciesCount+=matrices.Length;
                }
                if(speciesCount>0)speciesSeen[species]=true;if(species==5){if(speciesCount!=1024)throw new InvalidOperationException("Continuous meadow understorey contains a density hole");lowCover+=speciesCount;}
                count+=speciesCount;
            }
            foreach(var batch in a.distant)if(batch.Length>InstanceBatchSize)throw new InvalidOperationException("Meadow canopy exceeds instanced draw limit");
            if(count!=1664||a.instances!=count)throw new InvalidOperationException("Meadow population lost a layer");total+=count;largest=Math.Max(largest,a.bytes);
        }
        foreach(bool found in speciesSeen)if(!found)throw new InvalidOperationException("A meadow species never participates");
        Patch empty=Populate(Vector2Int.zero,new Surface[Side*Side]);if(empty.instances!=0||empty.bytes!=0)throw new InvalidOperationException("Invalid road/roof samples grew vegetation");
        return $"Meadow distribution PASS: {total} instances, {lowCover} continuous low-cover plants, {SpeciesCount} species, deterministic transforms, batches <= {InstanceBatchSize}; largest full tile {largest} bytes; rejected ground stays empty.";
    }
    public static string ValidateCityLawnDistribution()
    {
        var grid=new Surface[Side*Side];for(int i=0;i<grid.Length;i++)grid[i]=new Surface{valid=true,height=0,normal=Vector3.up};
        var key=new Vector2Int(20,20);var a=Populate(key,grid);var b=Populate(key,grid);
        if(!a.lawn||a.instances!=1024||a.distant.Length!=0||a.bytes!=1024*64)throw new InvalidOperationException("City lawn lost coverage or retained the unnecessary meadow layer");
        for(int species=0;species<SpeciesCount;species++)
        {
            if(species!=5&&a.plants[species].Length!=0)throw new InvalidOperationException("Tall meadow plants entered a maintained city lawn");
            for(int batch=0;batch<a.plants[species].Length;batch++)for(int i=0;i<a.plants[species][batch].Length;i++)
            {
                var m=a.plants[species][batch][i];
                if(m!=b.plants[species][batch][i]||m.m11<.30f||m.m11>.82f)throw new InvalidOperationException("City lawn is nondeterministic or grew beyond its maintained height");
            }
        }
        return "City lawn distribution PASS: 1024 continuous short-grass roots per clear tile; deterministic, no meadow/flower layer; 65536 cached bytes per full tile.";
    }
    public void Coverage(Camera camera,out int expected,out int missing)
    {
        expected=missing=0;if(camera==null||!CameraInDomain(camera))return;
        if(!preloading&&observedCamera!=camera){observedCamera=camera;nextPlan=0;}
        GeometryUtility.CalculateFrustumPlanes(camera,planes);var pos=camera.transform.position;int cx=Mathf.FloorToInt(pos.x/Tile),cz=Mathf.FloorToInt(pos.z/Tile),radius=Mathf.CeilToInt(DrawRadius/Tile);
        for(int z=-radius;z<=radius;z++)for(int x=-radius;x<=radius;x++){
            var key=new Vector2Int(cx+x,cz+z);if(!WorldTile(key))continue;var centre=new Vector3(key.x*Tile+8,pos.y,key.y*Tile+8);if(Vector3.Distance(centre,pos)>DrawRadius)continue;
            Bounds bounds=new Bounds(centre,new Vector3(20,120,20));
            if(patches.TryGetValue(key,out var patch)&&OwnerAlive(patch.owner)&&patch.bytes>0)bounds=patch.bounds;
            if(!GeometryUtility.TestPlanesAABB(planes,bounds))continue;expected++;if(!ready||!HasPatch(key))missing++;
        }
    }
    float drawDetail,drawFarStart,drawFarEnd;
    bool integratedGrass;
    float nightDistanceScale = 1f;
    // Daylight reach of the grass on High and above (share of every distance beyond ten
    // metres). The dithered fades of all layers move in together and nothing pops; the
    // photographed ground carries the meadow from there. The night keeps its own scale.
    internal static float DayReachHigh = .62f, DayReachUltra = .80f;
    bool dayReach;
    float DayDistanceScale()
    {
        int level = QualitySettings.GetQualityLevel();
        // Grafik-Paket 1: the laptop (Mittel on the Intel iGPU) gets the High reach as well; it pays for
        // the Mittel exposure, glow and halos of the package.
        bool medium = NeonGrafikPaket1.Medium && integratedGrass;
        dayReach = !NeonCityLighting.NightActive && (level >= 3 || medium) && !NeonGraphicsQuality.LegacyProfile;
        return dayReach ? (level >= 4 ? DayReachUltra : level == 3 ? DayReachHigh : NeonGrafikPaket1.MediumDayGrass) : 1f;
    }
    // Submission limits follow the shortened fades by day and stay literal otherwise.
    float Reach(float metres) => dayReach ? GrassDistance(metres) : metres;
    // Preserve the foreground blades. Beyond ten metres forward and depth passes
    // share the same dithered transitions onto the photographed ground.
    float GrassDistance(float metres) => metres - Mathf.Max(0f, metres - 10f) * (1f - nightDistanceScale);
    Vector4 GrassFade(Vector4 fade) => nightDistanceScale == 1f ? fade :
        new Vector4(GrassDistance(fade.x), GrassDistance(fade.y), GrassDistance(fade.z), GrassDistance(fade.w));
    Mesh NativeCoverMesh(bool far) => NeonCityLighting.NightActive ? nativeLawnCanopyMesh : NeonDayLandscape.GrassTuft(far);
    Material NativeCoverMaterial => NeonCityLighting.NightActive ? nativeLawnCanopyMaterial : nativeLawnNearMaterial;

    void Draw(ScriptableRenderContext context,Camera camera)
    {
        bool isolated=NeonMapWorldQaIsolation.BeginDraw(NeonMapWorldQaIsolation.Path.Meadow,this,camera,ready&&camera.cameraType==CameraType.Game&&CameraInDomain(camera)&&!NeonWorldLoading.SuppressCameraRendering(camera),patches.Count);
        if(isolated||NeonPerformanceQa.HideVegetation||DiagnosticHidden||NeonWorldLoading.SuppressCameraRendering(camera)){Instances=DrawCalls=0;return;}
        if(camera.cameraType!=CameraType.Game||!ready||!CameraInDomain(camera))return;
        GeometryUtility.CalculateFrustumPlanes(camera,planes);Instances=DrawCalls=0;swardDraw.count=distantDraw.count=cityLawnDraw.count=0;
        dayReach = false;
        nightDistanceScale = integratedGrass && NeonGraphicsPresentation.OutdoorNight &&
            (NeonGraphicsQuality.DetailedNight(QualitySettings.GetQualityLevel()) || NeonGrafikPaket1.Medium) ? .35f : DayDistanceScale();
        int budget=localSurface?NeonGraphicsPresentation.NativeBudgetLevel:0;
        drawDetail=DetailScale*(budget>=4?.67f:budget>=2?.85f:1f);
        drawFarStart=budget>=4?100f:130f;
        drawFarEnd=budget>=4?150f:Visible;
        nativeLawnNearDraw.count=nativeLawnMiddleDraw.count=nativeLawnFarDraw.count=0;nativeLawnNear=nativeLawnMiddle=nativeLawnFar=0;NativeLawnBudgetLimited=0;NativeLawnTriangles=0;
        NativeLawnDrawFrame=Time.frameCount;NativeLawnDrawCamera=camera;nativeLawnFarBudgetUsed=0;NativeLawnFarFadeCulledInstances=0;NativeLawnFarFadeCulledTriangles=0;
        if(statePacking)foreach(var batch in packedStates)batch.count=0;
        if(nativeLawnFarFadeCullEnabled)PrepareNativeLawnFarFadeCull();else nativeLawnFarFadeCullReady=false;
        Vector3 eye=camera.transform.position;
        if(NeonPerformanceQa.SortGrassPatches)
        {
            // Diagnostic experiment: exact same instances, LODs and shaders,
            // only nearer cutout geometry enters each GPU batch first.
            orderedDrawPatches.Clear();orderingEye=eye;
            foreach(var candidate in patches.Values)
                if(OwnerAlive(candidate.owner)&&GeometryUtility.TestPlanesAABB(planes,candidate.bounds))
                    orderedDrawPatches.Add(candidate);
            orderedDrawPatches.Sort(patchComparison);
            foreach(var patch in orderedDrawPatches)DrawPatch(patch,eye,camera);
        }
        else foreach(var patch in patches.Values)DrawPatch(patch,eye,camera);
        if(statePacking)
        {
            // Group only identical immutable mesh/material/fade/bend/shadow state.
            for(int i=0;i<4;i++)Flush(meshes[i],materials[i],new Vector4(0,0,5*drawDetail,9*drawDetail),true,camera,packedStates[i]);
            for(int i=0;i<2;i++)Flush(medium[i],materials[i],new Vector4(5*drawDetail,9*drawDetail,18,28),false,camera,packedStates[4+i]);
            Flush(meshes[5],materials[5],new Vector4(0,0,3*drawDetail,5*drawDetail),false,camera,packedStates[6],.065f);
            Flush(meshes[4],materials[4],new Vector4(0,0,18,30),false,camera,packedStates[7]);
            Flush(meshes[6],materials[6],new Vector4(0,0,18,26),false,camera,packedStates[8]);
            Flush(meshes[7],materials[7],new Vector4(0,0,18,26),false,camera,packedStates[9]);
            if(cityLawnBank!=null)Flush(cityLawnBank.lawnNear,cityLawnBank.lawnNearMaterial,new Vector4(0,0,3*drawDetail,5*drawDetail),false,camera,packedStates[10]);
        }
        // Keep the nearest original roots across all visible tiles. The fixed
        // budget must not favour whichever tile happened to stream in first.
        nativeLawnNear=nativeLawnNearDraw.count;
        if(nativeLawnNearMesh!=null)NativeLawnTriangles+=(long)nativeLawnNear*nativeLawnNearMesh.GetIndexCount(0)/3;
        Flush(nativeLawnNearMesh,nativeLawnNearMaterial,new Vector4(0,0,6,10),false,camera,nativeLawnNearDraw);
        // Coarse sward starts at zero to remain underneath any capped near
        // specimen. Mid/far dither overlaps; original PBR terrain never vanishes.
        Flush(NativeCoverMesh(false),NativeCoverMaterial,new Vector4(0,0,28,42),false,camera,nativeLawnMiddleDraw);
        Flush(NativeCoverMesh(true),NativeCoverMaterial,new Vector4(28,42,80,105),false,camera,nativeLawnFarDraw);
        NativeLawnNearInstances=nativeLawnNear;NativeLawnMiddleInstances=nativeLawnMiddle;NativeLawnFarInstances=nativeLawnFar;
        Flush(swardCanopy,swardMaterial,new Vector4(3*drawDetail,5*drawDetail,55,85),false,camera,swardDraw,.065f);
        if(cityLawnBank!=null)Flush(cityLawnBank.lawnFar,cityLawnBank.lawnFarMaterial,new Vector4(3*drawDetail,5*drawDetail,80,110),false,camera,cityLawnDraw);
        Flush(farMesh,farMaterial,new Vector4(18,28,drawFarStart,drawFarEnd),false,camera,distantDraw);
    }
    void DrawPatch(Patch patch,Vector3 eye,Camera camera)
    {
            if(patch.instances==0)return;
            float dx=patch.bounds.center.x-eye.x,dz=patch.bounds.center.z-eye.z;
            float radius=GrassDistance(drawFarEnd)+12f;
            if(dx*dx+dz*dz>radius*radius)return;
            if(!GeometryUtility.TestPlanesAABB(planes,patch.bounds)||!OwnerAlive(patch.owner)||!SourceOwnersAlive(patch.sourceOwners))return;
            float d=Mathf.Sqrt(dx*dx+dz*dz);
            if(patch.nativeLawn&&nativeLawnNearMaterial!=null&&nativeLawnCanopyMaterial!=null)
            {
                if(d<23)RenderNativeLawn(nativeLawnNearMesh,nativeLawnNearMaterial,patch.plants[5],new Vector4(0,0,6,10),camera,10.5f,nativeLawnNearDraw,MaximumNativeLawnNear,ref nativeLawnNear);
                if(d<Reach(55))RenderNativeLawn(NativeCoverMesh(false),NativeCoverMaterial,patch.lawnMiddle,new Vector4(0,0,28,42),camera,Reach(44),nativeLawnMiddleDraw,MaximumNativeLawnMiddle,ref nativeLawnMiddle);
                if(d<Reach(119))RenderNativeLawn(NativeCoverMesh(true),NativeCoverMaterial,patch.lawnFar,new Vector4(28,42,80,105),camera,Reach(108),nativeLawnFarDraw,MaximumNativeLawnFar,ref nativeLawnFar,true);
                return;
            }
            if(patch.lawn&&cityLawnBank!=null)
            {
                var lawn=patch.plants[5];
                if(d<18*drawDetail)RenderCulled(cityLawnBank.lawnNear,cityLawnBank.lawnNearMaterial,lawn,new Vector4(0,0,3*drawDetail,5*drawDetail),false,camera,6*drawDetail,0,1.6f,Packed(10));
                if(d<Reach(124))RenderCulled(cityLawnBank.lawnFar,cityLawnBank.lawnFarMaterial,lawn,new Vector4(3*drawDetail,5*drawDetail,80,110),false,camera,Reach(111),0,1.6f,cityLawnDraw);
                return;
            }
            for(int species=0;species<SpeciesCount;species++){
                var plants=patch.plants[species];if(plants.Length==0)continue;
                if(species<4){
                    if(d<21*drawDetail)RenderCulled(meshes[species],materials[species],plants,new Vector4(0,0,5*drawDetail,9*drawDetail),true,camera,10*drawDetail,0,1,Packed(species));
                    if(d<Reach(40))RenderCulled(medium[species%2],materials[species%2],plants,new Vector4(5*drawDetail,9*drawDetail,18,28),false,camera,Reach(29),0,1,Packed(4+species%2));
                }
                else if(species==5){
                    // Dense real leaves only reach the GPU while near and in
                    // view. The same original bed's albedo bake carries cover
                    // through the midfield without millions of unseen vertices.
                    if(d<18*drawDetail)RenderCulled(meshes[5],materials[5],plants,new Vector4(0,0,3*drawDetail,5*drawDetail),false,camera,6*drawDetail,.065f,1.6f,Packed(6));
                    if(d<Reach(98))RenderCulled(swardCanopy,swardMaterial,plants,new Vector4(3*drawDetail,5*drawDetail,55,85),false,camera,Reach(87),.065f,1.6f,swardDraw);
                }
                else{
                    float end=species==4?30:26,start=18;
                    if(d<end+12)RenderCulled(meshes[species],materials[species],plants,new Vector4(0,0,start,end),false,camera,end+1,0,1,Packed(species==4?7:species==6?8:9));
                }
            }
            if(d>6&&patch.distant.Length>0)Render(farMesh,farMaterial,patch.distant,new Vector4(18,28,drawFarStart,drawFarEnd),false,camera,distantDraw);
    }
    void DrawProperties(Vector4 fade,float bend,Camera camera)
    {
        block.SetVector("_Fade",GrassFade(fade));block.SetFloat("_SwardBend",bend);Vector3 p=camera.transform.position;block.SetVector("_FadeOrigin",new Vector4(p.x,p.y,p.z,1));
    }
    void Submit(Mesh mesh,Material material,Matrix4x4[] instances,int count,bool shadow,Camera camera)
    {
        Graphics.DrawMeshInstanced(mesh,0,material,instances,count,block,shadow&&!DiagnosticNoShadows?ShadowCastingMode.On:ShadowCastingMode.Off,true,0,camera,LightProbeUsage.Off);NeonMapWorldQaIsolation.Submit(this,camera,mesh,0,count);DrawCalls++;Instances+=count;
#if UNITY_EDITOR
        EditorNativeLawnSubmissionObserver?.Invoke(mesh,material,instances,count,block.GetVector("_Fade"),camera);
        EditorMeadowStateSubmissionObserver?.Invoke(mesh,material,instances,count,block.GetVector("_Fade"),block.GetFloat("_SwardBend"),shadow&&!DiagnosticNoShadows,camera);
#endif
        // Opt-in picture proof observes the matrices actually passed to the GPU,
        // after culling/LOD/budgets. Normal gameplay has no capture or allocation.
        if(NeonMapGreenWindowsQa.CapturingGrassSubmissions)NeonMapGreenWindowsQa.ObserveGrassSubmission(this,mesh,material,instances,count,block.GetVector("_Fade"),camera);
    }
    void Flush(Mesh mesh,Material material,Vector4 fade,bool shadow,Camera camera,InstanceDrawBatch batch,float bend=0)
    {
        if(batch.count==0)return;
        DrawProperties(fade,bend,camera);Submit(mesh,material,batch.instances,batch.count,shadow,camera);batch.count=0;
    }
    void Render(Mesh mesh,Material material,Matrix4x4[][] batches,Vector4 fade,bool shadow,Camera camera,InstanceDrawBatch combined)
    {
        DrawProperties(fade,0,camera);
        foreach(var plants in batches){
            int first=0;
            while(first<plants.Length){
                int count=Math.Min(InstanceBatchSize-combined.count,plants.Length-first);
                Array.Copy(plants,first,combined.instances,combined.count,count);combined.count+=count;first+=count;
                if(combined.count==InstanceBatchSize){Submit(mesh,material,combined.instances,combined.count,shadow,camera);combined.count=0;}
            }
        }
    }
    void RenderCulled(Mesh mesh,Material material,Matrix4x4[][] batches,Vector4 fade,bool shadow,Camera camera,float radius,float bend=0,float extent=1,InstanceDrawBatch combined=null)
    {
        radius += GrassDistance(fade.w) - fade.w;
        Vector3 eye=camera.transform.position;float squared=radius*radius;
        DrawProperties(fade,bend,camera);
        Matrix4x4[] buffer=combined!=null?combined.instances:nearInstances;
        int count=combined!=null?combined.count:0;
        foreach(var batch in batches)foreach(var m in batch){
            float dx=m.m03-eye.x,dz=m.m23-eye.z;if(dx*dx+dz*dz>squared)continue;
            // Low beds on slopes need 1.6m to enclose raised corners and wind;
            // other plants retain the existing 1m extent. Test value-type planes here
            // instead of calling the native AABB API for every plant.
            var centre=new Vector3(m.m03,m.m13+.3f,m.m23);bool visible=true;
            foreach(var plane in planes)if(Vector3.Dot(plane.normal,centre)+plane.distance < -extent){visible=false;break;}
            if(!visible)continue;buffer[count++]=m;
            if(count==InstanceBatchSize){Submit(mesh,material,buffer,count,shadow,camera);count=0;}
        }
        if(combined!=null)combined.count=count;
        else if(count>0)Submit(mesh,material,buffer,count,shadow,camera);
    }
    void OnDestroy(){NeonMapWorldQaIsolation.Unregister(this);RenderPipelineManager.beginCameraRendering-=Draw;patches.Clear();surfaceGeometry.Clear();surfaceGeometryBytes=0;ready=false;if(nativeLawnNearMaterial!=null)Destroy(nativeLawnNearMaterial);if(nativeLawnCanopyMaterial!=null)Destroy(nativeLawnCanopyMaterial);}
}
