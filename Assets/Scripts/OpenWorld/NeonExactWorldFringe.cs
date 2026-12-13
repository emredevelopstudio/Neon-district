using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Reconstructs only the missing few metres of EXISTING road surfaces outside
// the unchanged 7km core. Never loads a neighbouring 1km terrain/building chunk.
public static class NeonExactWorldFringe
{
    public const float Width=18f;
    const string ScenePath="Assets/OpenWorld/NeonDistrictOpenWorld.unity";
    const string RootName="Exact existing-road boundary fringe";
    sealed class Tile
    {
        public string Id;public Rect Outside,Band;public bool AlreadyStreamed,Empty;
        public Data Geometry;public GameObject Instance;
    }
    struct Vertex {public Vector3 P;public Vector2 U;}
    sealed class Buffer
    {
        public readonly List<Vector3> Vertices=new List<Vector3>();public readonly List<Vector2> UV=new List<Vector2>();public readonly List<int> Triangles=new List<int>();
        public void Polygon(List<Vertex> p)
        {
            if(p.Count<3)return;int first=Vertices.Count;foreach(var v in p){Vertices.Add(v.P);UV.Add(v.U);}
            for(int i=1;i+1<p.Count;i++)
            {float up=Vector3.Cross(p[i].P-p[0].P,p[i+1].P-p[0].P).y;if(Mathf.Abs(up)<1e-9f)continue;Triangles.Add(first);Triangles.Add(first+(up>0?i:i+1));Triangles.Add(first+(up>0?i+1:i));}
        }
        public void Triangle(Vector3 a,Vector3 b,Vector3 c)
        {int start=Vertices.Count;Vertices.Add(a);Vertices.Add(b);Vertices.Add(c);UV.Add(new Vector2(a.x,a.z)/3);UV.Add(new Vector2(b.x,b.z)/3);UV.Add(new Vector2(c.x,c.z)/3);Triangles.Add(start);Triangles.Add(start+1);Triangles.Add(start+2);}
    }
    sealed class Data
    {
        public readonly Buffer Asphalt=new Buffer(),Legacy=new Buffer(),Sidewalks=new Buffer(),Markings=new Buffer(),Islands=new Buffer();
        public readonly List<Vector3[]> SupportedRoads=new List<Vector3[]>();
        readonly Dictionary<Vector2Int,List<Vector3[]>> supportCells=new Dictionary<Vector2Int,List<Vector3[]>>();
        public void Index()
        {
            foreach(var f in SupportedRoads)
            {
                float x0=Mathf.Min(f[0].x,f[1].x,f[2].x),x1=Mathf.Max(f[0].x,f[1].x,f[2].x),z0=Mathf.Min(f[0].z,f[1].z,f[2].z),z1=Mathf.Max(f[0].z,f[1].z,f[2].z);
                for(int z=Mathf.FloorToInt((z0-.001f)/32);z<=Mathf.FloorToInt((z1+.001f)/32);z++)for(int x=Mathf.FloorToInt((x0-.001f)/32);x<=Mathf.FloorToInt((x1+.001f)/32);x++)
                {var key=new Vector2Int(x,z);if(!supportCells.TryGetValue(key,out var list))supportCells.Add(key,list=new List<Vector3[]>());list.Add(f);}
            }
        }
        public IEnumerable<Vector3[]> Candidates(Vector2 p)=>supportCells.TryGetValue(new Vector2Int(Mathf.FloorToInt(p.x/32),Mathf.FloorToInt(p.y/32)),out var list)?list:(IEnumerable<Vector3[]>)Array.Empty<Vector3[]>();
    }
    static readonly List<Tile> tiles=new List<Tile>();static Transform installedRoot;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){tiles.Clear();installedRoot=null;}
    public static void ResetGeometryCache(){tiles.Clear();installedRoot=null;}
    static void Plan()
    {
        if(tiles.Count!=0)return;
        void Add(string id,Rect outside,Rect band,bool existing=false)=>tiles.Add(new Tile{Id=id,Outside=outside,Band=band,AlreadyStreamed=existing});
        for(int z=1;z<=7;z++)
        {float a=-5000+z*1000;Add("west "+z,Rect.MinMaxRect(-2000-Width,a,-2000,a+1000),Rect.MinMaxRect(-2000-Width,a,-2000+Width,a+1000));}
        for(int z=1;z<=7;z++)
        {float a=-5000+z*1000;Add("east "+z,Rect.MinMaxRect(5000,a,5000+Width,a+1000),Rect.MinMaxRect(5000-Width,a,5000+Width,a+1000));}
        for(int x=2;x<=10;x++)
        {float a=Mathf.Max(-2000-Width,-5000+x*1000),b=Mathf.Min(5000+Width,-5000+(x+1)*1000);Add("north "+x,Rect.MinMaxRect(a,3000,b,3000+Width),Rect.MinMaxRect(a,3000-Width,b,3000+Width));}
        for(int x=2;x<=10;x++)
        {
            float a=Mathf.Max(-2000-Width,-5000+x*1000),b=Mathf.Min(5000+Width,-5000+(x+1)*1000);
            // Existing (8,0)/(9,0) Ring streaming already owns these surfaces.
            Add("south "+x,Rect.MinMaxRect(a,-4000-Width,b,-4000),Rect.MinMaxRect(a,-4000-Width,b,-4000+Width),NeonWorldBounds.StreamsChunk(x,0));
        }
    }
    static bool Near(Vector2 p)=>p.x>=-2000-Width&&p.x<=5000+Width&&p.y>=-4000-Width&&p.y<=3000+Width&&
        (p.x<=-2000+Width||p.x>=5000-Width||p.y<=-4000+Width||p.y>=3000-Width);
    public static bool ContainsSupportedRoad(Vector2 point)
    {
        if(!NeonExactRoadWorld.Enabled||NeonExactBuildingLayout.IsReplayingOriginalBuildings||!Near(point))return false;Plan();
        foreach(var tile in tiles)if(Contains(tile.Band,point))foreach(var face in Geometry(tile).Candidates(point))if(InTriangle(point,face))return true;
        return false;
    }
    static float DistanceSquared(Rect r,Vector2 p){float x=Mathf.Max(r.xMin-p.x,p.x-r.xMax,0),z=Mathf.Max(r.yMin-p.y,p.y-r.yMax,0);return x*x+z*z;}
    static bool Contains(Rect r,Vector2 p)=>p.x>=r.xMin&&p.x<=r.xMax&&p.y>=r.yMin&&p.y<=r.yMax;
    static bool InTriangle(Vector2 p,Vector3[] f)
    {
        double Cross(Vector3 a,Vector3 b)=>(double)(b.x-a.x)*(p.y-a.z)-(double)(b.z-a.z)*(p.x-a.x);
        double a=Cross(f[0],f[1]),b=Cross(f[1],f[2]),c=Cross(f[2],f[0]);return (a>=-1e-7&&b>=-1e-7&&c>=-1e-7)||(a<=1e-7&&b<=1e-7&&c<=1e-7);
    }
    static Data Geometry(Tile tile)
    {
        if(tile.Geometry!=null)return tile.Geometry;var result=new Data();
        var canonical=NeonExactRoadWorld.CreateClippedMeshData(tile.Band);
        void Import(NeonExactRoadWorld.SurfaceData surface,Buffer target,bool road)
        {
            for(int i=0;i+2<surface.Triangles.Length;i+=3)
            {
                var p=new List<Vertex>();for(int k=0;k<3;k++){int n=surface.Triangles[i+k];p.Add(new Vertex{P=canonical.Origin+surface.Vertices[n],U=surface.UV[n]});}
                if(road)result.SupportedRoads.Add(new[]{p[0].P,p[1].P,p[2].P});target.Polygon(Clip(p,tile.Outside));
            }
        }
        Import(canonical.Asphalt,result.Asphalt,true);Import(canonical.Sidewalks,result.Sidewalks,false);Import(canonical.Markings,result.Markings,false);Import(canonical.Islands,result.Islands,false);
        // Exact union of the existing retained RoadRects. Emit each cell once,
        // and apply the SAME canonical/island subtraction as the real builder.
        var rects=new List<Rect>();var xs=new List<float>{tile.Band.xMin,tile.Band.xMax};var zs=new List<float>{tile.Band.yMin,tile.Band.yMax};
        foreach(var r in NeonMapRebuildMode.Enabled ? new List<Rect>() : NeonOpenWorldRoads.GetMapRoadSurfaces())if(r.Overlaps(tile.Band))
        {rects.Add(r);xs.Add(Mathf.Clamp(r.xMin,tile.Band.xMin,tile.Band.xMax));xs.Add(Mathf.Clamp(r.xMax,tile.Band.xMin,tile.Band.xMax));zs.Add(Mathf.Clamp(r.yMin,tile.Band.yMin,tile.Band.yMax));zs.Add(Mathf.Clamp(r.yMax,tile.Band.yMin,tile.Band.yMax));}
        for(float x=Mathf.Ceil(tile.Band.xMin/200)*200;x<tile.Band.xMax;x+=200)xs.Add(x);
        for(float z=Mathf.Ceil(tile.Band.yMin/200)*200;z<tile.Band.yMax;z+=200)zs.Add(z);xs.Sort();zs.Sort();
        for(int x=1;x<xs.Count;x++)for(int z=1;z<zs.Count;z++)
        {
            if(xs[x]-xs[x-1]<.0001f||zs[z]-zs[z-1]<.0001f)continue;
            var mid=new Vector2((xs[x]+xs[x-1])*.5f,(zs[z]+zs[z-1])*.5f);bool covered=false;foreach(var r in rects)if(Contains(r,mid)){covered=true;break;}if(!covered)continue;
            var quad=new[]{new Vector2(xs[x-1],zs[z-1]),new Vector2(xs[x-1],zs[z]),new Vector2(xs[x],zs[z]),new Vector2(xs[x],zs[z-1])};
            foreach(var polygon in NeonExactRoadWorld.ClipLegacyMapFace(quad))
            {
                var p=new List<Vertex>();foreach(var q in polygon)p.Add(new Vertex{P=new Vector3(q.x,NeonOpenWorldRoads.RoadHeight,q.y),U=q/3});
                for(int k=1;k+1<p.Count;k++)result.SupportedRoads.Add(new[]{p[0].P,p[k].P,p[k+1].P});result.Legacy.Polygon(Clip(p,tile.Outside));
            }
        }
        result.Index();return tile.Geometry=result;
    }
    static List<Vertex> Clip(List<Vertex> p,Rect bounds)
    {
        List<Vertex> Half(List<Vertex> input,Func<Vertex,float> distance)
        {
            var output=new List<Vertex>();if(input.Count==0)return output;Vertex a=input[input.Count-1];float da=distance(a);
            foreach(var b in input){float db=distance(b);if((da>=0)!=(db>=0)){float t=da/(da-db);output.Add(new Vertex{P=Vector3.LerpUnclamped(a.P,b.P,t),U=Vector2.LerpUnclamped(a.U,b.U,t)});}if(db>=0)output.Add(b);a=b;da=db;}return output;
        }
        p=Half(p,v=>v.P.x-bounds.xMin);p=Half(p,v=>bounds.xMax-v.P.x);p=Half(p,v=>v.P.z-bounds.yMin);return Half(p,v=>bounds.yMax-v.P.z);
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Subscribe(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void First()=>Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!=ScenePath||!NeonExactRoadWorld.Enabled)return;Plan();
        foreach(var root in scene.GetRootGameObjects())if(root.name==RootName){installedRoot=root.transform;return;}
        var owner=new GameObject(RootName);SceneManager.MoveGameObjectToScene(owner,scene);installedRoot=owner.transform;owner.AddComponent<NeonExactWorldFringeRunner>();
    }
    public static void EnsurePhysicalAt(Vector3 point)
    {
        if(!Application.isPlaying||!NeonExactRoadWorld.Enabled||!Near(new Vector2(point.x,point.z)))return;
        if(installedRoot==null)Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);if(installedRoot==null)return;
        Plan();bool changed=false;foreach(var tile in tiles)if(!tile.AlreadyStreamed&&!tile.Empty&&tile.Instance==null&&DistanceSquared(tile.Outside,new Vector2(point.x,point.z))<=3600){BuildTile(installedRoot,tile);changed|=tile.Instance!=null;}
        if(changed)Physics.SyncTransforms();
    }
    public static IEnumerator BuildIncremental(Transform owner,Vector3 focus)
    {
        Plan();var order=new List<Tile>(tiles);order.Sort((a,b)=>DistanceSquared(a.Outside,new Vector2(focus.x,focus.z)).CompareTo(DistanceSquared(b.Outside,new Vector2(focus.x,focus.z))));
        foreach(var tile in order){if(!tile.AlreadyStreamed)BuildTile(owner,tile);yield return null;}
    }
    public static void BuildAllForAudit(Transform owner)
    {Plan();foreach(var tile in tiles)if(!tile.AlreadyStreamed)BuildTile(owner,tile);Physics.SyncTransforms();}
    static void BuildTile(Transform owner,Tile tile)
    {
        if(tile.Instance!=null||tile.AlreadyStreamed||tile.Empty)return;var data=Geometry(tile);
        if(data.Asphalt.Triangles.Count==0&&data.Legacy.Triangles.Count==0&&data.Sidewalks.Triangles.Count==0){tile.Empty=true;return;}
        var root=new GameObject("Road boundary fringe "+tile.Id);root.transform.SetParent(owner,false);tile.Instance=root;
        Add(root.transform,data.Asphalt,NeonExactRoadWorld.AsphaltName,NeonRoadSurface.Shared,true,true);
        Add(root.transform,data.Legacy,"Exact boundary legacy asphalt",NeonRoadSurface.Shared,true,true);
        Add(root.transform,data.Sidewalks,NeonExactRoadWorld.PavementName,NeonLandscapeSurface.Paving,true,false);
        Add(root.transform,data.Markings,NeonExactRoadWorld.MarkingsName,NeonRoadSurface.WhitePaint,false,false);
        Add(root.transform,data.Islands,NeonExactRoadWorld.IslandsName,NeonLandscapeSurface.Paving,true,false);
        var foundation=new Buffer();
        void Support(Buffer source)
        {
            for(int i=0;i+2<source.Triangles.Count;i+=3)
            {
                var top=new Vector3[3];var bottom=new Vector3[3];for(int k=0;k<3;k++){top[k]=source.Vertices[source.Triangles[i+k]]-Vector3.up*.025f;bottom[k]=top[k];bottom[k].y=Mathf.Min(top[k].y-.35f,NeonExactRoadWorld.Height(new Vector2(top[k].x,top[k].z))-NeonExactRoadWorld.GroundLift-.02f);}
                foundation.Triangle(top[0],top[1],top[2]);foundation.Triangle(bottom[2],bottom[1],bottom[0]);for(int k=0;k<3;k++){int n=(k+1)%3;foundation.Triangle(top[k],bottom[k],bottom[n]);foundation.Triangle(top[k],bottom[n],top[n]);}
            }
        }
        Support(data.Asphalt);Support(data.Legacy);Support(data.Sidewalks);Add(root.transform,foundation,"Road boundary foundation",NeonLandscapeSurface.Gravel,true,false);
        var ground=new Buffer();const float step=4;
        float GroundY(float x,float z)
        {
            float y=NeonExactRoadWorld.Height(new Vector2(x,z))-NeonExactRoadWorld.GroundLift;
            foreach(var f in data.Candidates(new Vector2(x,z)))if(InTriangle(new Vector2(x,z),f))
            {
                Vector3 n=Vector3.Cross(f[1]-f[0],f[2]-f[0]);if(Mathf.Abs(n.y)>.000001f)y=Mathf.Min(y,f[0].y-(n.x*(x-f[0].x)+n.z*(z-f[0].z))/n.y-.30f);
            }
            return y;
        }
        for(float x=tile.Outside.xMin;x<tile.Outside.xMax-.001f;x+=step)for(float z=tile.Outside.yMin;z<tile.Outside.yMax-.001f;z+=step)
        {
            float xx=Mathf.Min(x+step,tile.Outside.xMax),zz=Mathf.Min(z+step,tile.Outside.yMax);
            var a=new Vector3(x,GroundY(x,z),z);var b=new Vector3(xx,GroundY(xx,z),z);var c=new Vector3(xx,GroundY(xx,zz),zz);var d=new Vector3(x,GroundY(x,zz),zz);ground.Triangle(a,c,b);ground.Triangle(a,d,c);
        }
        Add(root.transform,ground,"Road boundary ground support",NeonLandscapeSurface.Ground,true,false);
    }
    static void Add(Transform root,Buffer buffer,string name,Material material,bool solid,bool road)
    {
        if(buffer.Triangles.Count==0)return;var mesh=new Mesh{name=name,indexFormat=buffer.Vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
        mesh.SetVertices(buffer.Vertices);mesh.SetUVs(0,buffer.UV);mesh.SetTriangles(buffer.Triangles,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        var go=new GameObject(name);go.transform.SetParent(root,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;
        if(solid)go.AddComponent<MeshCollider>().sharedMesh=mesh;if(road)go.AddComponent<NeonExpansionSurface>().PublicRoad=true;go.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;
    }
}

[DefaultExecutionOrder(-11000)]
public sealed class NeonExactWorldFringeRunner : MonoBehaviour
{
    PrototypeCarController car;
    IEnumerator Start(){car=FindFirstObjectByType<PrototypeCarController>();yield return NeonExactWorldFringe.BuildIncremental(transform,car!=null?car.transform.position:Vector3.zero);}
    void FixedUpdate(){if(car==null)car=FindFirstObjectByType<PrototypeCarController>();if(car!=null)NeonExactWorldFringe.EnsurePhysicalAt(car.transform.position);}
}
