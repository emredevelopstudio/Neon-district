using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// One owner, spatial tile lookup and bounded instanced shrubs. There are no
// per-feature GameObjects, Lights, Colliders, Updates or scene-tree searches.
public sealed class NeonMapParcelFrontage:MonoBehaviour
{
    public const float SurfaceDistance=180,PlantDistance=50,NearPlantDistance=8;
    public const int MaximumVisiblePlants=20,MaximumNearPlants=2;
    public const long MaximumPlantTriangles=85000;
    public static int DrawCalls {get;private set;}
    public static int VisiblePlants {get;private set;}
    public static long SubmittedTriangles {get;private set;}
    public static bool HideForComparison;
    static NeonMapParcelFrontage active;
    // Opt-in read-only witness. It never changes rendering or creates geometry.
    static Mesh proofPaving;static Camera proofCamera;static int proofFrame=-1;
    public static bool UsesPublishedBank(NeonMapParcelFrontageBank source)=>active!=null&&active.isActiveAndEnabled&&active.bank==source&&active.streamer!=null&&!HideForComparison;
    public static void BeginPavingProof(Mesh mesh){proofPaving=mesh;proofCamera=null;proofFrame=-1;}
    public static bool WasPavingSubmitted(Camera camera,Mesh mesh)=>mesh!=null&&mesh==proofPaving&&camera==proofCamera&&proofFrame>=Time.frameCount-1;
    NeonMapParcelFrontageBank bank;
    NeonWorldStreamer streamer;
    readonly Dictionary<Vector2Int,List<NeonMapParcelFrontageBank.Tile>> bins=new Dictionary<Vector2Int,List<NeonMapParcelFrontageBank.Tile>>();
    readonly List<Candidate> candidates=new List<Candidate>(256);
    readonly List<Matrix4x4> near=new List<Matrix4x4>(MaximumVisiblePlants),middle=new List<Matrix4x4>(MaximumVisiblePlants);
    readonly Matrix4x4[] buffer=new Matrix4x4[MaximumVisiblePlants];
    readonly Plane[] planes=new Plane[6];
    MaterialPropertyBlock properties;
    struct Candidate{public Matrix4x4 matrix;public float distance;public int order;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){active=null;proofPaving=null;proofCamera=null;proofFrame=-1;HideForComparison=false;DrawCalls=VisiblePlants=0;SubmittedTriangles=0;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Subscribe(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void First()=>Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity"||!NeonMapRebuildMode.Enabled||active!=null)return;
        // Same-build visual-cost A/B only; ordinary play keeps every reviewed detail.
        if(NeonSaveSystem.IsDiagnosticRun&&Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-parcel-frontage-baseline")>=0)return;
        var source=Resources.Load<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.ResourcePath);
#if UNITY_EDITOR
        if(NeonExactRoadWorld.AuditForce)source=UnityEditor.AssetDatabase.LoadAssetAtPath<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.CandidatePath)??source;
#endif
        if(source==null)return;
        bool accepted=source.approvedForRuntime;
#if UNITY_EDITOR
        accepted|=NeonExactRoadWorld.AuditForce;
#endif
        if(!accepted||source.format!=NeonMapParcelFrontageBank.Format)return;
        NeonMapBuildingVariants.Prepare();var layout=NeonMapUrbanLayout.Shared;string producers=NeonMapParcelFrontageBank.CurrentProducerPins(out string terrainProducer);
        if(!NeonMapParcelFrontageBank.MatchesVisualGeometry(source,NeonMapBuildingVariants.SelectedGeometryHash)||source.mapSha256!=layout.MapSha256||source.parcelGeometrySha256!=layout.GeometrySha256||source.buildingSha256!=layout.BuildingSha256||source.externalBankSha256!=layout.ExternalBankSha256||source.profileHash!=NeonExactRoadProfiles.CurrentProfileHash||source.terrainGeometrySha256!=NeonExactMapTerrain.SourceGeometryHash||source.terrainPolicyId!=NeonExactMapTerrain.PolicyId||source.terrainProducerSha256!=terrainProducer||source.urbanProducerPinsSha256!=producers)
        {Debug.LogError("Parcel frontage bank inputs changed; refusing stale decoration");return;}
        var go=new GameObject("Reviewed native-parcel frontages and gardens");SceneManager.MoveGameObjectToScene(go,scene);active=go.AddComponent<NeonMapParcelFrontage>();active.bank=source;
    }
    void Awake(){properties=new MaterialPropertyBlock();}
    void Start()
    {
        if(bank==null||!SystemInfo.supportsInstancing){enabled=false;return;}
        streamer=FindAnyObjectByType<NeonWorldStreamer>(); // once, after scene load
        foreach(var tile in bank.tiles)
        {
            var key=new Vector2Int(tile.tileX,tile.tileZ);
            if(!bins.TryGetValue(key,out var list))bins.Add(key,list=new List<NeonMapParcelFrontageBank.Tile>());
            list.Add(tile);
        }
        RenderPipelineManager.beginCameraRendering+=Draw;NeonMapWorldQaIsolation.Register(NeonMapWorldQaIsolation.Path.ParcelPlants,this);
    }
    bool Loaded(NeonMapParcelFrontageBank.Tile tile)=>streamer!=null&&streamer.IsChunkLoaded(new Vector2Int(tile.chunkX,tile.chunkZ));
    void Draw(ScriptableRenderContext context,Camera camera)
    {
        bool isolated=NeonMapWorldQaIsolation.BeginDraw(NeonMapWorldQaIsolation.Path.ParcelPlants,this,camera,bank!=null&&streamer!=null&&camera.cameraType==CameraType.Game&&!NeonWorldLoading.SuppressCameraRendering(camera),bins.Count);
        if(bank==null||streamer==null||camera.cameraType!=CameraType.Game||NeonWorldLoading.SuppressCameraRendering(camera))return;
        DrawCalls=VisiblePlants=0;SubmittedTriangles=0;
        if(HideForComparison)return;
        Vector3 eye=camera.transform.position;GeometryUtility.CalculateFrustumPlanes(camera,planes);candidates.Clear();near.Clear();middle.Clear();int order=0;
        int x0=Mathf.FloorToInt((eye.x-SurfaceDistance-24)/128),x1=Mathf.FloorToInt((eye.x+SurfaceDistance+24)/128),z0=Mathf.FloorToInt((eye.z-SurfaceDistance-24)/128),z1=Mathf.FloorToInt((eye.z+SurfaceDistance+24)/128);
        for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
        {
            if(!bins.TryGetValue(new Vector2Int(x,z),out var tiles))continue;
            foreach(var tile in tiles)
            {
                if(!Loaded(tile)||tile.bounds.SqrDistance(eye)>SurfaceDistance*SurfaceDistance||!GeometryUtility.TestPlanesAABB(planes,tile.bounds))continue;
                Surface(tile.paving,bank.paving,camera);Surface(tile.soil,bank.soil,camera);Surface(tile.edging,bank.edging,camera);Surface(tile.paint,bank.paint,camera);
                if(isolated||NeonPerformanceQa.HideVegetation||tile.bounds.SqrDistance(eye)>PlantDistance*PlantDistance)continue;
                foreach(var matrix in tile.shrubs)
                {
                    Vector3 p=matrix.GetColumn(3);float d=(p-eye).sqrMagnitude;
                    if(d>PlantDistance*PlantDistance)continue;
                    // The baker records bounds from ALL actual mesh vertices.
                    var local=bank.shrubNearBounds;Vector3 scale=matrix.lossyScale;
                    var b=new Bounds(matrix.MultiplyPoint3x4(local.center),Vector3.one*Mathf.Max(local.size.x*scale.x,local.size.y*scale.y,local.size.z*scale.z)*1.75f);
                    if(GeometryUtility.TestPlanesAABB(planes,b))candidates.Add(new Candidate{matrix=matrix,distance=d,order=order++});
                }
            }
        }
        candidates.Sort((a,b)=>{int c=a.distance.CompareTo(b.distance);return c==0?a.order.CompareTo(b.order):c;});
        long nearCost=0,middleCost=0;foreach(var part in bank.plantParts){nearCost+=part.nearTriangles;middleCost+=part.middleTriangles;}
        long used=0;foreach(var c in candidates)
        {
            if(VisiblePlants>=MaximumVisiblePlants)break;
            bool useNear=c.distance<NearPlantDistance*NearPlantDistance&&near.Count<MaximumNearPlants;
            long cost=useNear?nearCost:middleCost;
            if(used+cost>MaximumPlantTriangles){useNear=false;cost=middleCost;if(used+cost>MaximumPlantTriangles)continue;}
            (useNear?near:middle).Add(c.matrix);used+=cost;VisiblePlants++;
        }
        properties.SetVector("_FadeOrigin",new Vector4(eye.x,eye.y,eye.z,1));properties.SetFloat("_RootFade",1);properties.SetVector("_Fade",new Vector4(0,0,PlantDistance-8,PlantDistance));
        foreach(var part in bank.plantParts){Plants(part.near,part.material,near,camera);Plants(part.middle,part.material,middle,camera);}
    }
    void Surface(Mesh mesh,Material material,Camera camera)
    {
        if(mesh==null||material==null)return;
        Graphics.DrawMesh(mesh,Matrix4x4.identity,material,0,camera,0,null,ShadowCastingMode.Off,true,null,LightProbeUsage.Off);
        if(proofPaving!=null&&mesh==proofPaving){proofCamera=camera;proofFrame=Time.frameCount;}
        NeonMapWorldQaIsolation.Submit(this,camera,mesh,0,1,true);DrawCalls++;SubmittedTriangles+=(long)mesh.GetIndexCount(0)/3;
    }
    void Plants(Mesh mesh,Material material,List<Matrix4x4> poses,Camera camera)
    {
        if(mesh==null||material==null||poses.Count==0)return;poses.CopyTo(buffer);
        Graphics.DrawMeshInstanced(mesh,0,material,buffer,poses.Count,properties,ShadowCastingMode.Off,true,0,camera,LightProbeUsage.Off);
        NeonMapWorldQaIsolation.Submit(this,camera,mesh,0,poses.Count);DrawCalls++;SubmittedTriangles+=(long)mesh.GetIndexCount(0)/3*poses.Count;
    }
    void OnDisable(){NeonMapWorldQaIsolation.Unregister(this);RenderPipelineManager.beginCameraRendering-=Draw;}
    void OnDestroy(){NeonMapWorldQaIsolation.Unregister(this);if(active==this)active=null;}
}
