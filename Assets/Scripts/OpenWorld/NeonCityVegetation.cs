using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Shared, bounded downtown tree and lawn renderer. All instances belong to streamed owners.</summary>
public sealed class NeonCityVegetation:MonoBehaviour
{
    static NeonCityVegetation active;
    static NeonCityGreenBank bank;
    static readonly List<NeonCityTreeSet> groups=new List<NeonCityTreeSet>();
    static readonly HashSet<Collider> stems=new HashSet<Collider>();
    readonly List<Matrix4x4>[,] trees=new List<Matrix4x4>[2,3];
    readonly List<Matrix4x4> lawnNear=new List<Matrix4x4>(),lawnFar=new List<Matrix4x4>(),flowers=new List<Matrix4x4>();
    readonly Matrix4x4[] buffer=new Matrix4x4[1023];readonly Plane[] planes=new Plane[6];
    readonly RaycastHit[] groundHits=new RaycastHit[32];
    MaterialPropertyBlock block;
    public static int VisibleTrees{get;private set;}public static int LawnInstances{get;private set;}public static int DrawCalls{get;private set;}
    public static int LawnRootsExamined{get;private set;}public static int LawnTilesSkipped{get;private set;}public static int VisibleStreetTrees{get;private set;}
    public static IReadOnlyList<NeonCityTreeSet> Groups=>groups;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){active=null;bank=null;groups.Clear();stems.Clear();}
    static bool Ready()
    {
        if(!Application.isPlaying||!NeonCityGreenPlan.Enabled)return false;
        if(bank==null)bank=Resources.Load<NeonCityGreenBank>("NeonCityGreen/Bank");
        if(bank==null)return false;
        if(active==null)new GameObject("Instanced downtown lawns and broadleaf trees").AddComponent<NeonCityVegetation>();
        return true;
    }
    public static bool TryRegisterTrees(Transform owner,IReadOnlyList<Matrix4x4> instances,int variant=-1,bool streetRows=false)
    {
        if(owner==null||instances==null||instances.Count==0||!Ready())return false;
        var root=new GameObject(streetRows?"Neighbourhood tree rows":"Downtown tree planting");root.transform.SetParent(owner,false);
        var set=root.AddComponent<NeonCityTreeSet>();var retained=new List<Matrix4x4>();var kinds=new List<int>();var colliders=new List<Collider>();
        for(int i=0;i<instances.Count;i++)
        {
            var m=instances[i];var p=(Vector3)m.GetColumn(3);if(!AllowedTree(p))continue;retained.Add(m);kinds.Add(variant<0?Kind(m):variant);var stem=new GameObject("Urban tree trunk");stem.transform.SetParent(root.transform,false);
            stem.transform.position=m.GetColumn(3);float scale=((Vector3)m.GetColumn(1)).magnitude;
            var collider=stem.AddComponent<CapsuleCollider>();collider.radius=Mathf.Clamp(.21f*scale,.13f,.28f);collider.height=Mathf.Max(1.8f,2.7f*scale);collider.center=Vector3.up*collider.height*.5f;
            stems.Add(collider);colliders.Add(collider);
        }
        set.instances=retained.ToArray();set.kinds=kinds.ToArray();set.colliders=colliders.ToArray();set.streetRows=streetRows;set.groundChecked=!streetRows;
        groups.Add(set);return true;
    }
    static bool AllowedTree(Vector3 p)
    {
        if(NeonCityGreenPlan.IsPaving(p.x,p.z,.35f)&&!NeonCityGreenPlan.OwnsGrass(p.x,p.z))return false;
        if(NeonVegetationReservations.Occupies(p.x,p.z,.5f))return false;
        var cell=NeonWorldStreamer.Cell(p);
        foreach(var site in NeonCityBuildings.GetSites(cell.x,cell.y))
            if(Mathf.Abs(p.x-site.center.x)<site.width*.5f+1.5f&&Mathf.Abs(p.z-site.center.y)<site.depth*.5f+1.5f)return false;
        return true;
    }
    public static bool IsTreeStem(Collider collider)=>stems.Contains(collider);
    internal static void Remove(NeonCityTreeSet set)
    {groups.Remove(set);foreach(var c in set.colliders)stems.Remove(c);}
    public static bool TryTree(Transform owner,Vector3 foot,float height,int seed,bool upright)
    {
        var matrix=Matrix4x4.TRS(foot,Quaternion.Euler(0,Mathf.Repeat(seed*1.73f,360),0),Vector3.one*(height/7f));
        return TryRegisterTrees(owner,new[]{matrix},upright?1:0);
    }
    public static void BuildLawns(Transform owner)
    {
        if(!Ready()||owner.Find("Detailed downtown turf")!=null)return;
        var root=new GameObject("Detailed downtown turf");root.transform.SetParent(owner,false);var set=root.AddComponent<NeonCityTreeSet>();
        set.instances=System.Array.Empty<Matrix4x4>();var lawn=new List<Matrix4x4>();var bloom=new List<Matrix4x4>();
        var random=new System.Random(419251);
        // The rotating canopy's outermost corner, with room for wind motion.
        const float footprintRadius=.53f;
        foreach(var bed in NeonCityGreenPlan.Beds)
        for(float z=bed.bounds.yMin+.53f;z<bed.bounds.yMax-.48f;z+=.32f)for(float x=bed.bounds.xMin+.53f;x<bed.bounds.xMax-.48f;x+=.32f)
        {
            float px=x+((float)random.NextDouble()-.5f)*.10f,pz=z+((float)random.NextDouble()-.5f)*.10f;
            if(!bed.Contains(px,pz,bed.round?.66f:.48f)||NeonCityGreenPlan.IsPaving(px,pz,.50f))continue;
            bool trunk=false;foreach(var group in groups)foreach(var m in group.instances)
                if(new Vector2(m.m03-px,m.m23-pz).sqrMagnitude<.82f*.82f){trunk=true;break;}
            if(trunk)continue;
            float y=float.IsNaN(bed.height)?NeonCity40Landscape.UrbanGroundHeight(px,pz)+.018f:bed.height;
            var p=new Vector3(px,y-.008f,pz);float h=Mathf.Lerp(.42f,.58f,Mathf.PerlinNoise(px*.7f+91,pz*.7f+173));
            float width=Mathf.Min(Mathf.Lerp(1.15f,1.3f,(float)random.NextDouble()),bed.EdgeDistance(px,pz)/footprintRadius);
            if(NeonCityGreenPlan.IsPaving(px,pz,.69f))width=Mathf.Min(width,.50f/footprintRadius);
            lawn.Add(Matrix4x4.TRS(p,Quaternion.Euler(0,(float)random.NextDouble()*360,0),new Vector3(width,h,width)));
            if(bed.flowers&&random.NextDouble()<.03)
                bloom.Add(Matrix4x4.TRS(p,Quaternion.Euler(0,(float)random.NextDouble()*360,0),Vector3.one*Mathf.Lerp(.18f,.27f,(float)random.NextDouble())));
        }
        // Filter only after every original random draw; surviving matrices stay bit-identical.
        if(NeonExactRoadWorld.Enabled)
        {
            lawn=(List<Matrix4x4>)NeonVegetationReservations.FilterExactInstances(lawn,.75f);
            bloom=(List<Matrix4x4>)NeonVegetationReservations.FilterExactInstances(bloom,.3f);
        }
        set.lawn=lawn.ToArray();set.flowers=bloom.ToArray();set.PartitionLawn();groups.Add(set);
        Debug.Log($"CITY GREEN: {lawn.Count} short turf clumps, {bloom.Count} flowering groundcovers; exact garden/path bounds");
    }
    void Awake()
    {
        active=this;block=new MaterialPropertyBlock();NeonMapWorldQaIsolation.Register(NeonMapWorldQaIsolation.Path.City,this);for(int s=0;s<2;s++)for(int l=0;l<3;l++)trees[s,l]=new List<Matrix4x4>();
        RenderPipelineManager.beginCameraRendering+=Draw;
    }
    void LateUpdate()
    {
        bool synced=false;
        foreach(var group in groups)
        {
            if(group==null||!group.streetRows||group.groundChecked||!group.isActiveAndEnabled||NeonWorldStreamer.IsPreparingTransform(group.transform))continue;
            if(!synced){Physics.SyncTransforms();synced=true;}
            var accepted=new List<Matrix4x4>();var kinds=new List<int>();var colliders=new List<Collider>();
            for(int i=0;i<group.instances.Length;i++)
            {
                var m=group.instances[i];var foot=(Vector3)m.GetColumn(3);float nearest=float.PositiveInfinity;Collider surface=null;
                int count=Physics.SphereCastNonAlloc(foot+Vector3.up*2,.75f,Vector3.down,groundHits,4,~0,QueryTriggerInteraction.Ignore);
                for(int h=0;h<count;h++)
                {
                    var c=groundHits[h].collider;if(c.attachedRigidbody!=null||stems.Contains(c))continue;
                    if(groundHits[h].distance<nearest){nearest=groundHits[h].distance;surface=c;}
                }
                var renderer=surface!=null?surface.GetComponent<Renderer>():null;
                if(count<groundHits.Length&&renderer!=null&&renderer.sharedMaterial==NeonLandscapeSurface.Ground)
                {accepted.Add(m);kinds.Add(group.kinds[i]);colliders.Add(group.colliders[i]);continue;}
                var stem=group.colliders[i];stem.enabled=false;stems.Remove(stem);Destroy(stem.gameObject);group.streetRejected++;
                Debug.Log($"CITY GREEN VERGE: omitted tree at {foot}; final surface={(surface!=null?surface.name:"none")}; material={(renderer!=null&&renderer.sharedMaterial!=null?renderer.sharedMaterial.name:"none")}");
            }
            group.instances=accepted.ToArray();group.kinds=kinds.ToArray();group.colliders=colliders.ToArray();group.groundChecked=true;
            Debug.Log($"CITY GREEN VERGE READY: {accepted.Count} street trees on actual grass ground; omitted={group.streetRejected}");
        }
    }
    void OnDestroy(){NeonMapWorldQaIsolation.Unregister(this);RenderPipelineManager.beginCameraRendering-=Draw;if(active==this)active=null;}
    static int Kind(Matrix4x4 m)=>Mathf.Abs(Mathf.RoundToInt(m.m03*7+m.m23*13))%2;
    void Draw(ScriptableRenderContext context,Camera camera)
    {
        bool isolated=NeonMapWorldQaIsolation.BeginDraw(NeonMapWorldQaIsolation.Path.City,this,camera,bank!=null&&camera.cameraType==CameraType.Game&&!NeonWorldLoading.SuppressCameraRendering(camera),groups.Count);
        if(bank==null||camera.cameraType!=CameraType.Game||NeonWorldLoading.SuppressCameraRendering(camera))return;
        VisibleTrees=LawnInstances=DrawCalls=LawnRootsExamined=LawnTilesSkipped=VisibleStreetTrees=0;if(isolated||NeonPerformanceQa.HideVegetation)return;
        foreach(var list in trees)list.Clear();lawnNear.Clear();lawnFar.Clear();flowers.Clear();
        GeometryUtility.CalculateFrustumPlanes(camera,planes);Vector3 eye=camera.transform.position;float detail=NeonNaturePresentation.DetailScale;
        float lawnDetail=NeonInstancedGrass.DetailScale;
        var a=new Vector4(0,0,12*detail,18*detail);var b=new Vector4(12*detail,18*detail,42*detail,58*detail);var c=new Vector4(42*detail,58*detail,420,550);
        foreach(var group in groups)
        {
            if(group==null||!group.isActiveAndEnabled||group.streetRows&&!group.groundChecked||NeonWorldStreamer.IsPreparingTransform(group.transform))continue;
            for(int i=0;i<group.instances.Length;i++)
            {
                var m=group.instances[i];
                var p=(Vector3)m.GetColumn(3);float d=new Vector2(p.x-eye.x,p.z-eye.z).magnitude;
                if(d>550||!GeometryUtility.TestPlanesAABB(planes,new Bounds(p+Vector3.up*4,Vector3.one*13)))continue;
                int kind=group.kinds[i];VisibleTrees++;if(group.streetRows)VisibleStreetTrees++;if(d<a.w+.2f)trees[kind,0].Add(m);if(d>b.x-.2f&&d<b.w+.2f)trees[kind,1].Add(m);if(d>c.x-.2f)trees[kind,2].Add(m);
            }
            foreach(var tile in group.lawnTiles)
            {
                if(tile.bounds.SqrDistance(new Vector3(eye.x,tile.bounds.center.y,eye.z))>112*112||!GeometryUtility.TestPlanesAABB(planes,tile.bounds)){LawnTilesSkipped++;continue;}
                foreach(var m in tile.instances)
                {
                    LawnRootsExamined++;var p=(Vector3)m.GetColumn(3);float d=new Vector2(p.x-eye.x,p.z-eye.z).magnitude;
                    if(d>110||!GeometryUtility.TestPlanesAABB(planes,new Bounds(p+Vector3.up*.2f,Vector3.one*1.5f)))continue;
                    if(d<4.9f*lawnDetail)lawnNear.Add(m);if(d>2.8f*lawnDetail)lawnFar.Add(m);
                }
            }
            foreach(var m in group.flowers)if(new Vector2(m.m03-eye.x,m.m23-eye.z).sqrMagnitude<28*28)flowers.Add(m);
        }
        block.SetVector("_FadeOrigin",new Vector4(eye.x,eye.y,eye.z,1));block.SetFloat("_RootFade",1);
        for(int s=0;s<2;s++)for(int l=0;l<3;l++)
        {
            var species=bank.trees[s];var lod=species.lods[l];var fade=l==0?a:l==1?b:c;var shadow=l<2?ShadowCastingMode.On:ShadowCastingMode.Off;
            Submit(lod.bark,species.bark,trees[s,l],fade,shadow,camera);Submit(lod.branches,species.branches,trees[s,l],fade,shadow,camera);Submit(lod.leaves,species.leaves,trees[s,l],fade,shadow,camera);
        }
        Submit(bank.lawnNear,bank.lawnNearMaterial,lawnNear,new Vector4(0,0,2.8f*lawnDetail,4.6f*lawnDetail),ShadowCastingMode.Off,camera);
        Submit(bank.lawnFar,bank.lawnFarMaterial,lawnFar,new Vector4(2.8f*lawnDetail,4.6f*lawnDetail,80,110),ShadowCastingMode.Off,camera);
        Submit(bank.flower,bank.flowerMaterial,flowers,new Vector4(0,0,20,28),ShadowCastingMode.Off,camera);
        LawnInstances=lawnNear.Count+lawnFar.Count;
    }
    void Submit(Mesh mesh,Material material,List<Matrix4x4> instances,Vector4 fade,ShadowCastingMode shadows,Camera camera)
    {
        block.SetVector("_Fade",fade);
        for(int first=0;first<instances.Count;first+=1023)
        {int n=Mathf.Min(1023,instances.Count-first);instances.CopyTo(first,buffer,0,n);Graphics.DrawMeshInstanced(mesh,0,material,buffer,n,block,shadows,true,0,camera,LightProbeUsage.Off);NeonMapWorldQaIsolation.Submit(this,camera,mesh,0,n);DrawCalls++;}
    }
}
public sealed class NeonCityTreeSet:MonoBehaviour
{
    public struct LawnTile{public Bounds bounds;public Matrix4x4[] instances;}
    public Matrix4x4[] instances=System.Array.Empty<Matrix4x4>(),lawn=System.Array.Empty<Matrix4x4>(),flowers=System.Array.Empty<Matrix4x4>();
    public Collider[] colliders=System.Array.Empty<Collider>();
    public int[] kinds=System.Array.Empty<int>();
    public bool streetRows;
    public bool groundChecked;
    public int streetRejected;
    public LawnTile[] lawnTiles=System.Array.Empty<LawnTile>();
    public void PartitionLawn()
    {
        var cells=new Dictionary<Vector2Int,List<Matrix4x4>>();
        foreach(var m in lawn)
        {
            var key=new Vector2Int(Mathf.FloorToInt(m.m03/8),Mathf.FloorToInt(m.m23/8));
            if(!cells.TryGetValue(key,out var list))cells.Add(key,list=new List<Matrix4x4>());list.Add(m);
        }
        var result=new List<LawnTile>();
        foreach(var cell in cells)
        {
            var bounds=new Bounds((Vector3)cell.Value[0].GetColumn(3),Vector3.zero);
            foreach(var m in cell.Value)bounds.Encapsulate((Vector3)m.GetColumn(3));bounds.Expand(2);
            result.Add(new LawnTile{bounds=bounds,instances=cell.Value.ToArray()});
        }
        lawnTiles=result.ToArray();
    }
    void OnDestroy()=>NeonCityVegetation.Remove(this);
}
