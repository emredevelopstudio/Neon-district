using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// One scene renderer and a quality-scaled pool of real lights. No per-lamp GameObjects,
// prefab hierarchy, Update, collider or physics registration is created.
public sealed class NeonMapStreetLighting:MonoBehaviour
{
    const int IntelLightBudget=4, QualityLightBudget=12;
    // Blue hour only: more shadowless cones along the road ahead, a little wider reach.
    internal static int EveningIntelBudget=8, EveningQualityBudget=16;
    internal static float EveningReach=95, EveningIntensity=380;
    const float NightIntensity=260;
    internal static float NightLampIntensity=400, NightReach=90;   // replace the constant above and the fixed reach 75
    public const int MaximumVisibleInstances=96;
    public static int MaximumRealLights => NeonCityLighting.EveningActive ?
        Mathf.Min(PoolSize, NeonGraphicsQuality.PremiumSurfacesActive ? EveningQualityBudget : EveningIntelBudget) :
        NeonGraphicsQuality.PremiumSurfacesActive ? QualityLightBudget : IntelLightBudget;
    const int PoolSize=16;
    public const float NearDistance=45,MiddleDistance=110,VisibleDistance=220;
    public static int VisibleInstances {get;private set;}
    public static int DrawCalls {get;private set;}
    public static long SubmittedTriangles {get;private set;}
    public static int ActiveRealLights {get;private set;}
    static NeonMapStreetLighting active;
    NeonMapStreetLampBank bank;NeonWorldStreamer streamer;Transform player;
    readonly Light[] pool=new Light[PoolSize];
    readonly List<NeonMapStreetFurniturePlan.Fixture> candidates=new List<NeonMapStreetFurniturePlan.Fixture>(192);
    readonly List<NeonMapStreetFurniturePlan.Fixture> visible=new List<NeonMapStreetFurniturePlan.Fixture>(128);
    // Grafik-Paket 3: the lamps that have a real light; every other visible lamp gets a pool on the road (NeonGrafikPaket3).
    readonly HashSet<NeonMapStreetFurniturePlan.Fixture> realLit=new HashSet<NeonMapStreetFurniturePlan.Fixture>();
    readonly List<Matrix4x4>[] matrices={new List<Matrix4x4>(96),new List<Matrix4x4>(96),new List<Matrix4x4>(96)};
    readonly Plane[] planes=new Plane[6];readonly Matrix4x4[] buffer=new Matrix4x4[1023];
    MaterialPropertyBlock properties;
    float nextPoolUpdate;Vector3 sortEye;
    void Awake(){properties=new MaterialPropertyBlock();}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){active=null;VisibleInstances=DrawCalls=ActiveRealLights=0;SubmittedTriangles=0;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Subscribe(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void First()=>Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity"||!NeonMapRebuildMode.Enabled||active!=null)return;
        var source=Resources.Load<NeonMapStreetLampBank>(NeonMapStreetLampBank.ResourcePath);
#if UNITY_EDITOR
        if(NeonExactRoadWorld.AuditForce)
            source=UnityEditor.AssetDatabase.LoadAssetAtPath<NeonMapStreetLampBank>(NeonMapStreetLampBank.CandidatePath)??source;
#endif
        if(source==null){Debug.LogWarning("Native street lamps: reviewed bank not installed; no placeholder fixtures emitted");return;}
        bool accepted=source.approvedForRuntime;
#if UNITY_EDITOR
        accepted|=NeonExactRoadWorld.AuditForce;
#endif
        if(!accepted){Debug.LogError("Unapproved street-lamp candidate is not a runtime bank");return;}
        if(source.format!=NeonMapStreetLampBank.Format||source.rootHorizontalRadius>NeonMapStreetFurniturePlan.MaximumSourceModelRadius||source.parts.Length==0)
        {Debug.LogError("Street-lamp bank geometry/provenance contract differs");return;}
        var go=new GameObject("Native map instanced PBR street lighting");SceneManager.MoveGameObjectToScene(go,scene);var owner=go.AddComponent<NeonMapStreetLighting>();owner.bank=source;active=owner;
    }
    void Start()
    {
        if(!SystemInfo.supportsInstancing){Debug.LogError("Native PBR street lamps require GPU instancing; no unbounded hierarchy fallback");enabled=false;return;}
        NeonMapStreetFurniturePlan.Prepare();streamer=FindAnyObjectByType<NeonWorldStreamer>();var car=FindAnyObjectByType<PrototypeCarController>();if(car!=null)player=car.transform;
        for(int i=0;i<pool.Length;i++)
        {
            var go=new GameObject("Native street real-light pool "+i);go.transform.SetParent(transform,false);var light=go.AddComponent<Light>();pool[i]=light;
            light.type=LightType.Spot;light.color=new Color(1f,.79f,.57f);light.intensity=NightIntensity;light.range=25;light.spotAngle=112;light.innerSpotAngle=62;light.shadows=LightShadows.None;light.enabled=false;
        }
        RenderPipelineManager.beginCameraRendering+=Draw;
    }
    void LateUpdate()
    {
        if(Time.unscaledTime<nextPoolUpdate)return;nextPoolUpdate=Time.unscaledTime+.2f;ActiveRealLights=0;realLit.Clear();
        if(player==null||streamer==null||!NeonCityLighting.NightActive){foreach(var light in pool)if(light!=null)light.enabled=false;return;}
        bool evening=NeonCityLighting.EveningActive;float reach=evening?EveningReach:NightReach,intensity=evening?EveningIntensity:NightLampIntensity;
        candidates.Clear();NeonMapStreetFurniturePlan.Query(new Vector2(player.position.x,player.position.z),reach,candidates);sortEye=player.position;candidates.Sort(Compare);
        int used=0;foreach(var fixture in candidates)
        {
            if(used>=MaximumRealLights)break;if(!Loaded(fixture))continue;
            Vector3 lens=Matrix(fixture).MultiplyPoint3x4(bank.bulbInRoot);if((lens-player.position).sqrMagnitude>reach*reach)continue;
            var light=pool[used++];light.range=fixture.Range;light.intensity=intensity;light.transform.SetPositionAndRotation(lens,Quaternion.LookRotation((fixture.RoadPoint+Vector3.up*.2f-lens).normalized));light.enabled=true;ActiveRealLights++;realLit.Add(fixture);
        }
        for(int i=used;i<pool.Length;i++)pool[i].enabled=false;
    }
    bool Loaded(NeonMapStreetFurniturePlan.Fixture fixture)=>streamer!=null&&streamer.IsChunkLoaded(new Vector2Int(fixture.ChunkX,fixture.ChunkZ));
    internal static void CollectWetLamps(NeonWetLightEmitters capture)
    {
        var owner=active;
        if (!owner || !owner.isActiveAndEnabled || !owner.bank || !owner.streamer) return;
        owner.candidates.Clear();
        var eye=capture.Eye;
        NeonMapStreetFurniturePlan.Query(new Vector2(eye.x,eye.z),capture.Range,owner.candidates);
        owner.sortEye=eye; owner.candidates.Sort(owner.Compare);
        int start=capture.Count;
        foreach (var fixture in owner.candidates)
        {
            if (capture.Count-start>=16) break;
            if (owner.Loaded(fixture))
                capture.Bulb(owner.Matrix(fixture).MultiplyPoint3x4(owner.bank.bulbInRoot),new Color(4f,3.16f,2.28f));
        }
    }
    int Compare(NeonMapStreetFurniturePlan.Fixture a,NeonMapStreetFurniturePlan.Fixture b)
    {int result=(a.Foot-sortEye).sqrMagnitude.CompareTo((b.Foot-sortEye).sqrMagnitude);return result!=0?result:string.CompareOrdinal(a.Id,b.Id);}
    Matrix4x4 Matrix(NeonMapStreetFurniturePlan.Fixture fixture)=>Matrix4x4.TRS(fixture.Foot-Vector3.up*(bank.rootBounds.min.y*fixture.Scale),Quaternion.Euler(0,fixture.Yaw,0),Vector3.one*fixture.Scale);
    internal static void SubmitMirror(ScriptableRenderContext context,Camera mirror)
    {
        if (active && active.isActiveAndEnabled) active.Draw(context,mirror);
    }
    void Draw(ScriptableRenderContext context,Camera camera)
    {
        if(bank==null||streamer==null||(camera.cameraType!=CameraType.Game && camera!=NeonRoadMirror.Current)||NeonWorldLoading.SuppressCameraRendering(camera))return;
        VisibleInstances=DrawCalls=0;SubmittedTriangles=0;foreach(var list in matrices)list.Clear();candidates.Clear();visible.Clear();GeometryUtility.CalculateFrustumPlanes(camera,planes);sortEye=camera.transform.position;
        NeonMapStreetFurniturePlan.Query(new Vector2(sortEye.x,sortEye.z),VisibleDistance,candidates);
        foreach(var fixture in candidates)
        {
            if(!Loaded(fixture))continue;float distance=(fixture.Foot-sortEye).sqrMagnitude;if(distance>VisibleDistance*VisibleDistance)continue;
            float height=bank.rootBounds.size.y*fixture.Scale;var bounds=new Bounds(fixture.Foot+Vector3.up*height*.5f,new Vector3(2*fixture.Scale,height,2*fixture.Scale));if(GeometryUtility.TestPlanesAABB(planes,bounds))visible.Add(fixture);
        }
        visible.Sort(Compare);int count=Mathf.Min(MaximumVisibleInstances,visible.Count);bool night=NeonCityLighting.NightActive;
        for(int i=0;i<count;i++){var fixture=visible[i];float d=(fixture.Foot-sortEye).sqrMagnitude;int lod=d<NearDistance*NearDistance?0:d<MiddleDistance*MiddleDistance?1:2;matrices[lod].Add(Matrix(fixture));VisibleInstances++;}
        foreach(var part in bank.parts)for(int lod=0;lod<3;lod++)
        {
            Mesh mesh=lod==0?part.near:lod==1?part.middle:part.far;var materials=night?part.night:part.day;var poses=matrices[lod];if(mesh==null||poses.Count==0)continue;
            for(int i=0;i<poses.Count;i++)buffer[i]=poses[i]*part.rootFromMesh;
            for(int sub=0;sub<mesh.subMeshCount;sub++)
            {
                if(sub>=materials.Length||materials[sub]==null||mesh.GetIndexCount(sub)==0)continue;
                Graphics.DrawMeshInstanced(mesh,sub,materials[sub],buffer,poses.Count,properties,ShadowCastingMode.Off,true,0,camera,LightProbeUsage.Off);
                DrawCalls++;SubmittedTriangles+=(long)mesh.GetIndexCount(sub)/3*poses.Count;
            }
        }
        if(night)NeonGrafikPaket3.DrawLampPools(camera,visible,count,realLit);
    }
    void OnDisable(){RenderPipelineManager.beginCameraRendering-=Draw;foreach(var light in pool)if(light!=null)light.enabled=false;ActiveRealLights=0;}
    void OnDestroy(){if(active==this)active=null;}
}
