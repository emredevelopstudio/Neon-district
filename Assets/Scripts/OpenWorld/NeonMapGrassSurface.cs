using System;
using System.Collections.Generic;
using UnityEngine;

// Binds the exact native collider triangle to its original terrain submesh.
// Road names/material guesses never grant permission to grow grass.
[DisallowMultipleComponent]
public sealed class NeonMapGrassSurface:MonoBehaviour
{
    MeshCollider source;Mesh mesh;byte[] covers;Transform root;
    Rect bounds;
    readonly List<Vector2Int> keys=new List<Vector2Int>();
    static readonly Dictionary<Vector2Int,List<NeonMapGrassSurface>> owners=new Dictionary<Vector2Int,List<NeonMapGrassSurface>>();
    const float Cell=128;
    sealed class Group{public long expected,actual;}
    static readonly Dictionary<Transform,Group> groups=new Dictionary<Transform,Group>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetState(){owners.Clear();groups.Clear();NeonMapGrassMask.Reset();}
    internal void Bind(MeshCollider collider,Transform terrainRoot,byte[] sourceCovers)
    {
        if(collider==null||collider.gameObject!=gameObject||collider.sharedMesh==null||collider.sharedMesh.subMeshCount!=1||terrainRoot==null||sourceCovers==null||sourceCovers.Length!=(long)collider.sharedMesh.GetIndexCount(0)/3)
            throw new InvalidOperationException("Native grass surface needs exact collider/source-triangle attributes");
        Unregister();source=collider;mesh=collider.sharedMesh;root=terrainRoot;covers=(byte[])sourceCovers.Clone();
        foreach(byte cover in covers)if(cover>(byte)NeonExactMapTerrain.Cover.Pier)throw new InvalidOperationException("Unexpected terrain source submesh");
        var b=mesh.bounds;var low=Vector3.positiveInfinity;var high=Vector3.negativeInfinity;
        for(int i=0;i<8;i++){var p=collider.transform.TransformPoint(new Vector3((i&1)==0?b.min.x:b.max.x,(i&2)==0?b.min.y:b.max.y,(i&4)==0?b.min.z:b.max.z));low=Vector3.Min(low,p);high=Vector3.Max(high,p);}
        bounds=Rect.MinMaxRect(low.x,low.z,high.x,high.z);Register();
    }
    void Register()
    {
        if(source==null||root==null||keys.Count!=0)return;
        for(int z=Mathf.FloorToInt(bounds.yMin/Cell);z<=Mathf.FloorToInt(bounds.yMax/Cell);z++)for(int x=Mathf.FloorToInt(bounds.xMin/Cell);x<=Mathf.FloorToInt(bounds.xMax/Cell);x++)
        {var key=new Vector2Int(x,z);if(!owners.TryGetValue(key,out var list))owners.Add(key,list=new List<NeonMapGrassSurface>());list.Add(this);keys.Add(key);}
        if(!groups.TryGetValue(root,out var group)){var filter=root.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)throw new InvalidOperationException("Actual native terrain render source missing");group=new Group();for(int sub=0;sub<filter.sharedMesh.subMeshCount;sub++)group.expected+=(long)filter.sharedMesh.GetIndexCount(sub)/3;groups.Add(root,group);}group.actual+=covers.Length;
    }
    void Unregister(){if(keys.Count>0&&root!=null&&groups.TryGetValue(root,out var group)){group.actual-=covers.Length;if(group.actual==0)groups.Remove(root);}foreach(var key in keys)if(owners.TryGetValue(key,out var list)){list.Remove(this);if(list.Count==0)owners.Remove(key);}keys.Clear();}
    void OnEnable()=>Register();
    void OnDisable()=>Unregister();
    public static bool IsTerrainCollider(Collider collider)
    {return collider is MeshCollider source&&source.TryGetComponent<NeonMapGrassSurface>(out var tag)&&tag.source==source&&tag.mesh==source.sharedMesh&&tag.covers!=null;}
    public static bool IsGroundHit(RaycastHit hit,out byte cover)
    {
        cover=255;if(!(hit.collider is MeshCollider collider)||!collider.TryGetComponent<NeonMapGrassSurface>(out var tag)||tag.source!=collider||tag.mesh!=collider.sharedMesh||tag.covers==null||hit.triangleIndex<0||hit.triangleIndex>=tag.covers.Length)return false;
        cover=tag.covers[hit.triangleIndex];return cover!=(byte)NeonExactMapTerrain.Cover.Pier;
    }
    public static bool TryOwner(Vector2 p,out Transform owner)
    {
        owner=null;if(!owners.TryGetValue(new Vector2Int(Mathf.FloorToInt(p.x/Cell),Mathf.FloorToInt(p.y/Cell)),out var list))return false;
        foreach(var tag in list)
        {
            if(tag==null||tag.source==null||!tag.source.enabled||!tag.isActiveAndEnabled||tag.root==null||!tag.root.gameObject.activeInHierarchy||!tag.bounds.Contains(p))continue;
            if(!OwnerReady(tag.root)||Application.isPlaying&&NeonWorldStreamer.IsPreparingTransform(tag.transform))continue;
            owner=tag.root;return true;
        }
        return false;
    }
    public static Vector2Int RawCell(Vector2 p)=>new Vector2Int(Mathf.FloorToInt((p.x+5000)/1000),Mathf.FloorToInt((p.y+5000)/1000));
    static bool PhysicalCell(int x,int z)
    {
        if(NeonWorldBounds.StreamsChunk(x,z))return true;
        var site=NeonSuzukaSite.Bounds;site=Rect.MinMaxRect(site.xMin-200,site.yMin-200,site.xMax+200,site.yMax+200);
        return new Rect(-5000+x*1000,-5000+z*1000,1000,1000).Overlaps(site);
    }
    public static bool OwnerReady(Transform owner)=>owner!=null&&owner.gameObject.activeInHierarchy&&groups.TryGetValue(owner,out var group)&&group.actual==group.expected&&group.expected>0;
    static Rect Clip(Rect a,Rect b)=>Rect.MinMaxRect(Mathf.Max(a.xMin,b.xMin),Mathf.Max(a.yMin,b.yMin),Mathf.Min(a.xMax,b.xMax),Mathf.Min(a.yMax,b.yMax));
    public static bool IntersectsPhysical(Rect area)=>PhysicalOverlaps(area,false,out _,null);
    public static bool TileOwners(Rect area,out Transform owner,List<Transform> capture=null)=>PhysicalOverlaps(area,true,out owner,capture);
    static bool PhysicalOverlaps(Rect area,bool requireOwners,out Transform owner,List<Transform> capture)
    {
        owner=null;area=Clip(area,NeonMasterPlan.Frame);if(area.width<=0||area.height<=0)return false;
        var first=RawCell(area.min);int x1=Mathf.CeilToInt((area.xMax+5000)/1000)-1,z1=Mathf.CeilToInt((area.yMax+5000)/1000)-1;bool found=false;
        for(int z=first.y;z<=z1;z++)for(int x=first.x;x<=x1;x++)
        {
            if(!PhysicalCell(x,z))continue;var overlap=Clip(area,new Rect(-5000+x*1000,-5000+z*1000,1000,1000));if(overlap.width<=0||overlap.height<=0)continue;found=true;
            if(!requireOwners)return true;
            if(!TryOwner(overlap.center,out var actual)||!OwnerReady(actual))return false;
            if(owner==null)owner=actual;if(capture!=null&&!capture.Contains(actual))capture.Add(actual);
        }
        return found;
    }
    // Pure numerical physical-domain test; safe inside existing grass workers.
    // The whole conservative source/LOD box must remain in real native terrain.
    public static bool ContainsPhysicalBounds(Rect area)
    {
        var frame=NeonMasterPlan.Frame;if(area.xMin<frame.xMin||area.yMin<frame.yMin||area.xMax>frame.xMax||area.yMax>frame.yMax)return false;
        var first=RawCell(area.min);int x1=Mathf.CeilToInt((area.xMax+5000)/1000)-1,z1=Mathf.CeilToInt((area.yMax+5000)/1000)-1;
        for(int z=first.y;z<=z1;z++)for(int x=first.x;x<=x1;x++)if(!PhysicalCell(x,z))return false;return true;
    }
    public static bool InPhysicalDomain(Vector2 p)
    {
        if(!NeonMasterPlan.Frame.Contains(p))return false;
        var cell=RawCell(p);return PhysicalCell(cell.x,cell.y);
    }
}

// Immutable numerical masks can be read by existing grass workers. Source
// paving triangles are included even though their instanced renderers have no
// colliders. Building reservations supplement actual roof/collider rejection.
public sealed class NeonMapGrassMask
{
    struct Face{public Vector2 a,b,c;}
    struct Box{public Vector2 centre,right,front,half;}
    struct Strip{public Vector2 a,b;public float half;}
    readonly Dictionary<Vector2Int,List<Face>> triangles=new Dictionary<Vector2Int,List<Face>>();
    readonly Dictionary<Vector2Int,List<Box>> boxes=new Dictionary<Vector2Int,List<Box>>();
    readonly Dictionary<Vector2Int,List<Strip>> strips=new Dictionary<Vector2Int,List<Strip>>();
    static NeonMapGrassMask shared;
    string visualReplacementGeometrySha256;
    const float Cell=32;
    public int SurfaceTriangles {get;private set;}
    public int BuildingReservations {get;private set;}
    public int EntryReservations {get;private set;}
    public int SourceRoadSegments {get;private set;}
    internal static void Reset()=>shared=null;
    static Vector2Int Key(Vector2 p)=>new Vector2Int(Mathf.FloorToInt(p.x/Cell),Mathf.FloorToInt(p.y/Cell));
    static IEnumerable<Vector2Int> Cells(Rect rect)
    {var lo=Key(rect.min);var hi=Key(rect.max);for(int z=lo.y;z<=hi.y;z++)for(int x=lo.x;x<=hi.x;x++)yield return new Vector2Int(x,z);}
    void Add(Face face)
    {
        float area=(face.b.x-face.a.x)*(face.c.y-face.a.y)-(face.b.y-face.a.y)*(face.c.x-face.a.x);if(Mathf.Abs(area)<1e-8f)return;
        var low=Vector2.Min(face.a,Vector2.Min(face.b,face.c));var high=Vector2.Max(face.a,Vector2.Max(face.b,face.c));
        foreach(var key in Cells(Rect.MinMaxRect(low.x,low.y,high.x,high.y))){if(!triangles.TryGetValue(key,out var list))triangles.Add(key,list=new List<Face>());list.Add(face);}SurfaceTriangles++;
    }
    void Add(Box box)
    {
        Vector2 e=new Vector2(Mathf.Abs(box.right.x)*box.half.x+Mathf.Abs(box.front.x)*box.half.y,Mathf.Abs(box.right.y)*box.half.x+Mathf.Abs(box.front.y)*box.half.y);
        foreach(var key in Cells(new Rect(box.centre-e,e*2))){if(!boxes.TryGetValue(key,out var list))boxes.Add(key,list=new List<Box>());list.Add(box);}
    }
    void Add(Strip strip)
    {
        var low=Vector2.Min(strip.a,strip.b)-Vector2.one*strip.half;var high=Vector2.Max(strip.a,strip.b)+Vector2.one*strip.half;
        foreach(var key in Cells(Rect.MinMaxRect(low.x,low.y,high.x,high.y))){if(!strips.TryGetValue(key,out var list))strips.Add(key,list=new List<Strip>());list.Add(strip);}
    }
    public static NeonMapGrassMask Prepare()
    {
        NeonMapBuildingVariants.Prepare();string selectedVisual=NeonMapBuildingVariants.SelectedGeometryHash;
        if(shared!=null){if(shared.visualReplacementGeometrySha256!=selectedVisual)throw new InvalidOperationException("Cached meadow mask selected model geometry changed");return shared;}
        var result=new NeonMapGrassMask{visualReplacementGeometrySha256=selectedVisual};var layout=NeonMapUrbanLayout.Shared;
        var frontage=Resources.Load<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.ResourcePath);
        string producer=NeonMapParcelFrontageBank.CurrentProducerPins(out string terrainProducer);
        if(!NeonMapParcelFrontageBank.MatchesVisualGeometry(frontage,selectedVisual)||frontage==null||!frontage.approvedForRuntime||frontage.mapSha256!=layout.MapSha256||frontage.buildingSha256!=layout.BuildingSha256||frontage.parcelGeometrySha256!=layout.GeometrySha256||frontage.profileHash!=NeonExactRoadProfiles.CurrentProfileHash||frontage.terrainGeometrySha256!=NeonExactMapTerrain.SourceGeometryHash||frontage.terrainProducerSha256!=terrainProducer||frontage.urbanProducerPinsSha256!=producer)
            throw new InvalidOperationException("Actual reviewed native paving is required for meadow exclusions");
        foreach(var tile in frontage.tiles)foreach(var mesh in new[]{tile.paving,tile.edging,tile.paint})
        {
            if(mesh==null)continue;if(!mesh.isReadable)throw new InvalidOperationException("Native paving mask mesh is not readable");
            var v=mesh.vertices;var t=mesh.triangles;for(int i=0;i<t.Length;i+=3)result.Add(new Face{a=new Vector2(v[t[i]].x,v[t[i]].z),b=new Vector2(v[t[i+1]].x,v[t[i+1]].z),c=new Vector2(v[t[i+2]].x,v[t[i+2]].z)});
        }
        foreach(var fill in NeonMasterPlan.Load().Waters)for(int i=0;i+2<fill.triangles.Length;i+=3)result.Add(new Face{a=fill.triangles[i],b=fill.triangles[i+1],c=fill.triangles[i+2]});
        foreach(var corridor in NeonMapRoadReferences.VisibleCorridors)
        {
            var q=corridor.WorldCorners;if(q==null||q.Length!=4)throw new InvalidOperationException("Mapped reference corridor geometry missing");
            Vector2 P(int i)=>new Vector2(q[i].x,q[i].z);result.Add(new Face{a=P(0),b=P(1),c=P(2)});result.Add(new Face{a=P(0),b=P(2),c=P(3)});
        }
        foreach(var road in NeonExactRoadLayout.Shared.Segments){result.Add(new Strip{a=road.A,b=road.B,half=road.HalfCorridorWidth});result.SourceRoadSegments++;}
        foreach(var b in layout.Buildings)if(b.Placed)
        {
            var physical=NeonMapBuildingPhysicalEnvelope.For(b);var right=physical.Right;result.Add(new Box{centre=physical.Center,right=right,front=physical.Front,half=physical.Size*.5f+Vector2.one*b.FootprintMargin});result.BuildingReservations++;
            // Reserve a2m-wide door approach inside the original parcel only;
            // actual accepted entry paving is independently triangle-masked.
            if(layout.TryGet(b.ParcelId,out var parcel))
            {
                Vector2 start=physical.Center+physical.Front*(physical.Size.y*.5f);float length=0;
                for(float step=.5f;step<=32;step+=.5f){if(!parcel.OriginalMapRect.Contains(start+physical.Front*step))break;length=step;}
                if(length>0){result.Add(new Box{centre=start+physical.Front*(length*.5f),right=right,front=physical.Front,half=new Vector2(1,length*.5f)});result.EntryReservations++;}
            }
        }
        foreach(var r in NeonExactPoiLayout.ProposedReservations)result.Add(new Box{centre=r.center,right=Vector2.right,front=Vector2.up,half=r.size*.5f});
        foreach(var r in new[]{NeonExactPoiLayout.HomeAccessReservation,NeonExactPoiLayout.WorkshopAccessReservation,NeonExactPoiLayout.FontanellesAccessReservation,NeonExactPoiLayout.MeditationAccessReservation})result.Add(new Box{centre=r.center,right=Vector2.right,front=Vector2.up,half=r.size*.5f});
        shared=result;return result;
    }
    static float SegmentDistanceSquared(Vector2 p,Vector2 a,Vector2 b)
    {var d=b-a;float t=Mathf.Clamp01(Vector2.Dot(p-a,d)/Mathf.Max(d.sqrMagnitude,1e-12f));return (p-a-d*t).sqrMagnitude;}
    static bool InTriangle(Vector2 p,Face f)
    {
        float Cross(Vector2 a,Vector2 b)=>(a.x*b.y-a.y*b.x);
        float x=Cross(f.b-f.a,p-f.a),y=Cross(f.c-f.b,p-f.b),z=Cross(f.a-f.c,p-f.c);return x>=0&&y>=0&&z>=0||x<=0&&y<=0&&z<=0;
    }
    public bool Clear(Vector2 p,float radius)
    {
        var low=Key(p-Vector2.one*radius);var high=Key(p+Vector2.one*radius);float square=radius*radius;
        for(int z=low.y;z<=high.y;z++)for(int x=low.x;x<=high.x;x++)
        {
            var key=new Vector2Int(x,z);
            if(triangles.TryGetValue(key,out var faces))foreach(var f in faces)if(InTriangle(p,f)||SegmentDistanceSquared(p,f.a,f.b)<=square||SegmentDistanceSquared(p,f.b,f.c)<=square||SegmentDistanceSquared(p,f.c,f.a)<=square)return false;
            if(strips.TryGetValue(key,out var roads))foreach(var r in roads)if(SegmentDistanceSquared(p,r.a,r.b)<=(r.half+radius)*(r.half+radius))return false;
            if(boxes.TryGetValue(key,out var items))foreach(var box in items)
            {var d=p-box.centre;float a=Mathf.Max(0,Mathf.Abs(Vector2.Dot(d,box.right))-box.half.x),b=Mathf.Max(0,Mathf.Abs(Vector2.Dot(d,box.front))-box.half.y);if(a*a+b*b<=square)return false;}
        }
        return true;
    }
}
