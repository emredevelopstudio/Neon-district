using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Bounded facade-only signage. One shared mesh/material and one instanced draw;
// no sign GameObjects, colliders, shadows or real-time light are introduced.
public sealed class NeonMapFacadeSigns:MonoBehaviour
{
    public const int MaximumVisible=32;
    public const float VisibleDistance=165;
    public static int VisibleSigns {get;private set;}
    public static int DrawCalls {get;private set;}
    static NeonMapFacadeSigns active;
    NeonMapFacadeBank bank;NeonWorldStreamer streamer;Camera view;
    readonly Dictionary<Vector2Int,List<NeonMapFacadeBank.Sign>> bins=new Dictionary<Vector2Int,List<NeonMapFacadeBank.Sign>>();
    readonly List<NeonMapFacadeBank.Sign> candidates=new List<NeonMapFacadeBank.Sign>(96);
    readonly Matrix4x4[] matrices=new Matrix4x4[MaximumVisible];readonly float[] labels=new float[MaximumVisible];
    readonly Plane[] planes=new Plane[6];MaterialPropertyBlock properties;int labelId;Vector3 sortEye;System.Comparison<NeonMapFacadeBank.Sign> distanceComparer;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]static void Reset(){active=null;VisibleSigns=DrawCalls=0;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]static void Subscribe(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void First()=>Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity"||!NeonMapRebuildMode.Enabled||active!=null)return;
        var owner=new GameObject("Native shared facade signs");SceneManager.MoveGameObjectToScene(owner,scene);active=owner.AddComponent<NeonMapFacadeSigns>();
    }
    void Awake(){properties=new MaterialPropertyBlock();labelId=Shader.PropertyToID("_NeonSignLabel");distanceComparer=CompareDistance;}
    IEnumerator Start()
    {
        while(!NeonMapUrbanLayout.Ready)yield return null;
        bank=NeonMapFacadeTreatment.ActiveBank;if(bank==null){enabled=false;yield break;}
        if(!SystemInfo.supportsInstancing||bank.signMesh==null||bank.signMaterial==null)throw new System.InvalidOperationException("Facade sign instancing bank is incomplete");
        streamer=FindAnyObjectByType<NeonWorldStreamer>();view=Camera.main;
        foreach(var sign in bank.signs)
        {
            var key=Cell(sign.center);if(!bins.TryGetValue(key,out var list))bins.Add(key,list=new List<NeonMapFacadeBank.Sign>());list.Add(sign);
        }
        OnEnable();
    }
    static Vector2Int Cell(Vector3 p)=>new Vector2Int(Mathf.FloorToInt(p.x/128),Mathf.FloorToInt(p.z/128));
    internal static void CollectWetSigns(NeonWetLightEmitters capture)
    {
        var owner=active;
        if (!owner || !owner.isActiveAndEnabled || !owner.bank || !owner.streamer) return;
        owner.candidates.Clear();
        var low=Cell(capture.Eye-Vector3.one*capture.Range);
        var high=Cell(capture.Eye+Vector3.one*capture.Range);
        for (int z=low.y;z<=high.y;z++) for (int x=low.x;x<=high.x;x++)
        {
            if (!owner.bins.TryGetValue(new Vector2Int(x,z),out var signs)) continue;
            foreach (var sign in signs)
                if ((sign.center-capture.Eye).sqrMagnitude <= capture.Range*capture.Range &&
                    owner.streamer.IsChunkLoaded(new Vector2Int(sign.chunkX,sign.chunkZ))) owner.candidates.Add(sign);
        }
        owner.sortEye=capture.Eye; owner.candidates.Sort(owner.distanceComparer);
        for (int i=0;i<Mathf.Min(12,owner.candidates.Count);i++)
        {
            var sign=owner.candidates[i];
            Vector3 right=sign.matrix.GetColumn(0), up=sign.matrix.GetColumn(1);
            Color hue=Mathf.Repeat(sign.label*.38197f,1)<.5f ? new Color(.10f,1.1f,1.25f) : new Color(1.35f,.19f,.53f);
            capture.Panel(sign.center,right,right.magnitude,up.magnitude*.55f,hue*2.4f);
        }
    }
    internal static void SubmitMirror(ScriptableRenderContext context,Camera mirror)
    {
        if (active && active.isActiveAndEnabled) active.Draw(context,mirror);
    }
    void Draw(ScriptableRenderContext context,Camera camera)
    {
        if(view==null&&camera!=null&&camera.cameraType==CameraType.Game&&camera.CompareTag("MainCamera"))view=camera;
        if(bank==null||streamer==null||camera==null||(camera!=NeonRoadMirror.Current && (camera!=view || camera.cameraType!=CameraType.Game))||!isActiveAndEnabled)return;
        Vector3 eye=camera.transform.position;GeometryUtility.CalculateFrustumPlanes(camera,planes);candidates.Clear();var low=Cell(eye-Vector3.one*VisibleDistance);var high=Cell(eye+Vector3.one*VisibleDistance);
        for(int z=low.y;z<=high.y;z++)for(int x=low.x;x<=high.x;x++)if(bins.TryGetValue(new Vector2Int(x,z),out var list))foreach(var sign in list)
        {
            if(!streamer.IsChunkLoaded(new Vector2Int(sign.chunkX,sign.chunkZ))||(sign.center-eye).sqrMagnitude>VisibleDistance*VisibleDistance||!GeometryUtility.TestPlanesAABB(planes,new Bounds(sign.center,Vector3.one*sign.radius*2)))continue;
            candidates.Add(sign);
        }
        sortEye=eye;candidates.Sort(distanceComparer);int count=Mathf.Min(MaximumVisible,candidates.Count);VisibleSigns=count;DrawCalls=count>0?1:0;
        for(int i=0;i<count;i++){matrices[i]=candidates[i].matrix;labels[i]=candidates[i].label;}
        if(count==0)return;properties.SetFloatArray(labelId,labels);
        Graphics.DrawMeshInstanced(bank.signMesh,0,bank.signMaterial,matrices,count,properties,ShadowCastingMode.Off,false,0,camera,LightProbeUsage.Off);
    }
    int CompareDistance(NeonMapFacadeBank.Sign a,NeonMapFacadeBank.Sign b)=>((a.center-sortEye).sqrMagnitude).CompareTo((b.center-sortEye).sqrMagnitude);
    void OnEnable(){if(bank!=null){RenderPipelineManager.beginCameraRendering-=Draw;RenderPipelineManager.beginCameraRendering+=Draw;}}
    void OnDisable(){RenderPipelineManager.beginCameraRendering-=Draw;VisibleSigns=DrawCalls=0;}
    void OnDestroy(){if(active==this)active=null;}
}
