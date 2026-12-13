using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// One bounded owner; no prefab/Collider/Light creation or per-prop Update.
public sealed class NeonMapParcelProps:MonoBehaviour
{
    public const int MaximumVisible=32;
    public const long MaximumTriangles=50000;
    public const float MaximumDistance=65;
    public static int VisibleProps {get;private set;}
    public static int DrawCalls {get;private set;}
    public static long SubmittedTriangles {get;private set;}
    static NeonMapParcelProps active;
    NeonMapParcelPropsBank bank;NeonWorldStreamer streamer;Camera view;bool ready;
    readonly Dictionary<Vector2Int,List<NeonMapParcelPropsBank.Placement>> bins=new Dictionary<Vector2Int,List<NeonMapParcelPropsBank.Placement>>();
    readonly List<Candidate> candidates=new List<Candidate>(128);
    readonly Plane[] planes=new Plane[6];readonly Matrix4x4[] matrices=new Matrix4x4[MaximumVisible];
    readonly List<Group> groups=new List<Group>();
    struct Candidate {public NeonMapParcelPropsBank.Placement p;public int level;public float distance;}
    sealed class Group {public NeonMapParcelPropsBank.Part part;public readonly List<Matrix4x4> poses=new List<Matrix4x4>(MaximumVisible);}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]static void Reset(){active=null;VisibleProps=DrawCalls=0;SubmittedTriangles=0;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]static void Subscribe(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void First()=>Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity"||!NeonMapRebuildMode.Enabled||active!=null)return;
        var source=Resources.Load<NeonMapParcelPropsBank>(NeonMapParcelPropsBank.ResourcePath);
        if(source==null||source.format!=NeonMapParcelPropsBank.Format||!source.approvedForRuntime||!source.actualGeometryReviewed)return;
        if(string.IsNullOrEmpty(source.geometrySha256)||source.entries.Length==0||source.placements.Length==0){Debug.LogError("Reviewed parcel-prop bank is empty");return;}
        NeonMapBuildingVariants.Prepare();
        var urban=NeonMapUrbanLayout.Shared;string producers=NeonMapParcelFrontageBank.CurrentProducerPins(out string terrain);
        var frontage=Resources.Load<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.ResourcePath);
        if(frontage==null||!frontage.approvedForRuntime||source.frontageGeometrySha256!=frontage.geometrySha256||
            source.mapSha256!=urban.MapSha256||source.parcelGeometrySha256!=urban.GeometrySha256||source.buildingSha256!=urban.BuildingSha256||source.externalBankSha256!=urban.ExternalBankSha256||
            source.terrainGeometrySha256!=NeonExactMapTerrain.SourceGeometryHash||source.terrainPolicyId!=NeonExactMapTerrain.PolicyId||source.profileHash!=NeonExactRoadProfiles.CurrentProfileHash||source.urbanProducerPinsSha256!=producers||source.terrainProducerSha256!=terrain||source.visualReplacementGeometrySha256!=NeonMapBuildingVariants.SelectedGeometryHash)
        {Debug.LogError("Parcel prop bank is stale; refusing runtime decoration");return;}
        var go=new GameObject("Reviewed licensed native parcel props");SceneManager.MoveGameObjectToScene(go,scene);active=go.AddComponent<NeonMapParcelProps>();active.bank=source;
    }
    void Start()
    {
        if(bank==null||!SystemInfo.supportsInstancing){enabled=false;return;}
        streamer=FindAnyObjectByType<NeonWorldStreamer>();view=Camera.main;
        foreach(var p in bank.placements)
        {
            var key=Cell(p.bounds.center);if(!bins.TryGetValue(key,out var list))bins.Add(key,list=new List<NeonMapParcelPropsBank.Placement>());list.Add(p);
        }
        foreach(var e in bank.entries)foreach(var level in e.levels)foreach(var part in level.parts)
        {
            if(part.mesh==null||part.material==null||!part.material.enableInstancing||part.triangles<=0)throw new InvalidOperationException("Original parcel-prop mesh/instancing binding missing");
            groups.Add(new Group{part=part});
        }
        ready=true;OnEnable();
    }
    static Vector2Int Cell(Vector3 p)=>new Vector2Int(Mathf.FloorToInt(p.x/64),Mathf.FloorToInt(p.z/64));
    void Draw(ScriptableRenderContext context,Camera camera)
    {
        if(view==null&&camera!=null&&camera.cameraType==CameraType.Game&&camera.CompareTag("MainCamera"))view=camera;
        if(bank==null||streamer==null||camera==null||camera!=view||!isActiveAndEnabled||NeonWorldLoading.SuppressCameraRendering(camera))return;
        VisibleProps=DrawCalls=0;SubmittedTriangles=0;candidates.Clear();foreach(var g in groups)g.poses.Clear();
        Vector3 eye=camera.transform.position;GeometryUtility.CalculateFrustumPlanes(camera,planes);var low=Cell(eye-Vector3.one*MaximumDistance);var high=Cell(eye+Vector3.one*MaximumDistance);
        for(int z=low.y;z<=high.y;z++)for(int x=low.x;x<=high.x;x++)
        {
            if(!bins.TryGetValue(new Vector2Int(x,z),out var list))continue;
            foreach(var p in list)
            {
                if(!streamer.IsChunkLoaded(new Vector2Int(p.chunkX,p.chunkZ))||!GeometryUtility.TestPlanesAABB(planes,p.bounds))continue;
                float d=(p.bounds.center-eye).sqrMagnitude;if(d>MaximumDistance*MaximumDistance)continue;
                int level=-1;var e=bank.entries[p.entry];for(int i=0;i<e.levels.Length;i++)if(d<=e.levels[i].maximumDistance*e.levels[i].maximumDistance){level=i;break;}
                if(level>=0)candidates.Add(new Candidate{p=p,level=level,distance=d});
            }
        }
        candidates.Sort((a,b)=>{int c=a.distance.CompareTo(b.distance);return c==0?StringComparer.Ordinal.Compare(a.p.id,b.p.id):c;});
        foreach(var c in candidates)
        {
            if(VisibleProps>=MaximumVisible)break;var level=bank.entries[c.p.entry].levels[c.level];
            if(SubmittedTriangles+level.triangles>MaximumTriangles)continue;
            foreach(var part in level.parts)foreach(var g in groups)if(ReferenceEquals(g.part,part)){g.poses.Add(c.p.matrix*part.localMatrix);break;}
            SubmittedTriangles+=level.triangles;VisibleProps++;
        }
        foreach(var g in groups)
        {
            if(g.poses.Count==0)continue;g.poses.CopyTo(matrices);
            Graphics.DrawMeshInstanced(g.part.mesh,g.part.submesh,g.part.material,matrices,g.poses.Count,null,ShadowCastingMode.Off,true,0,camera,LightProbeUsage.Off);DrawCalls++;
        }
    }
    void OnEnable(){if(ready){RenderPipelineManager.beginCameraRendering-=Draw;RenderPipelineManager.beginCameraRendering+=Draw;}}
    void OnDisable(){RenderPipelineManager.beginCameraRendering-=Draw;VisibleProps=DrawCalls=0;SubmittedTriangles=0;}
    void OnDestroy(){if(active==this)active=null;}
}
