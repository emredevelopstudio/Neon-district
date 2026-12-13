using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Shared materials and one-time, chunk-owned civil surface finishing.</summary>
public static class NeonLandscapeSurface
{
    public const string ResourceRoot="NeonLandscape/";
    static Material ground,paving,gravel;
    public static Material Ground => ground!=null?ground:ground=Resources.Load<Material>(ResourceRoot+"Meadow");
    public static Material Paving => paving!=null?paving:paving=Resources.Load<Material>(ResourceRoot+"Paving");
    public static Material Gravel => gravel!=null?gravel:gravel=Resources.Load<Material>(ResourceRoot+"Verge");
    public static bool IsPavement(string name)=>name=="City sidewalks and curbs" || name=="Northern row paved frontage and rear court" ||
        name=="Phase 5A sidewalks" || name=="Showcase curb and pavement" || name=="Workshop crossing sidewalks" ||
        name=="Workshop block pavement" || name=="Phase 4 north frontage" || name=="Showcase courtyards" || name==NeonExactRoadWorld.PavementName;
    public static bool IsRoad(string name)=>NeonRoadGrounding.IsGroundRoad(name)||name=="Motorway carriageways and ramps"||name.StartsWith("Motorway 2.0 connected ramp ")||name==NeonExactRoadWorld.AsphaltName;

    public static void Build(Transform root,int cx,int cz)
    {
        if(Ground==null || root.GetComponent<NeonLandscapeTerrain>()!=null)return;
        if(Application.isPlaying)
        {
            var cached=NeonLandscapeTile.Load(cx,cz);
            if(cached!=null&&cached.roadSignature==NeonLandscapeTile.Signature(root))
            {
                foreach(var f in root.GetComponentsInChildren<MeshFilter>())
                {
                    if(IsPavement(f.name))f.GetComponent<Renderer>().sharedMaterial=Paving;
                    if(f.name=="Ground"&&cached.terrain!=null)
                    {
                        if (NeonDestinations.HasGrading(cx, cz))
                        {
                            NeonDestinations.GradeCachedTerrain(f.sharedMesh, cx, cz);
                            var collider = f.GetComponent<MeshCollider>();
                            if (collider != null)
                            {
                                collider.sharedMesh = null;
                                collider.sharedMesh = f.sharedMesh;
                            }
                        }
                        root.gameObject.AddComponent<NeonLandscapeTerrain>().Load(cached);
                        f.GetComponent<Renderer>().sharedMaterial=Ground;
                    }
                }
                cached.Bind(root);return;
            }
        }
        var index=new SurfaceIndex();var sources=new List<MeshFilter>();
        foreach(var f in root.GetComponentsInChildren<MeshFilter>())
        {
            if(f.sharedMesh==null || (!IsRoad(f.name)&&!IsPavement(f.name)))continue;
            bool pavement=IsPavement(f.name);index.Add(f,pavement);sources.Add(f);
            if(pavement&&Paving!=null)f.GetComponent<Renderer>().sharedMaterial=Paving;
        }
        float x0=-5000+cx*1000,z0=-5000+cz*1000;
        var terrain=root.GetComponentInChildren<NeonLandscapeTerrain>();
        // Detailed circuit survey/cache owns its geometry; never replace it.
        if(!NeonRingSite.RefinesChunk(x0,z0))
        {
            MeshFilter groundFilter=null;
            foreach(var f in root.GetComponentsInChildren<MeshFilter>())if(f.name=="Ground"){groundFilter=f;break;}
            if(groundFilter!=null)
            {
                terrain=root.gameObject.AddComponent<NeonLandscapeTerrain>();
                terrain.Build(groundFilter,index,cx,cz);
            }
        }
        foreach(var f in sources) BuildEdge(f,index,cx,cz);
    }

    public sealed class SurfaceIndex
    {
        public struct Triangle {public Vector3 a,b,c; public bool pavement;}
        readonly Dictionary<Vector2Int,List<int>> cells=new Dictionary<Vector2Int,List<int>>();
        readonly List<Triangle> faces=new List<Triangle>();
        public int Count=>faces.Count;
        static Vector2Int Cell(float x,float z)=>new Vector2Int(Mathf.FloorToInt(x/20),Mathf.FloorToInt(z/20));
        public void Add(MeshFilter filter,bool pavement)
        {
            var v=filter.sharedMesh.vertices;var t=filter.sharedMesh.triangles;
            for(int i=0;i<v.Length;i++)v[i]=filter.transform.TransformPoint(v[i]);
            for(int i=0;i<t.Length;i+=3)
            {
                var a=v[t[i]];var b=v[t[i+1]];var c=v[t[i+2]];
                if(Mathf.Abs(Vector3.Cross(b-a,c-a).y)<.0001f)continue;
                // Real bridge decks/ramp structures and tunnel roofs stay elevated.
                var mid=(a+b+c)/3;
                if(IsElevated(a)||IsElevated(b)||IsElevated(c)||NeonAutobahnScenery.TryTunnel(mid+Vector3.up,out _))continue;
                int id=faces.Count;faces.Add(new Triangle{a=a,b=b,c=c,pavement=pavement});
                var lo=Cell(Mathf.Min(a.x,b.x,c.x)-10,Mathf.Min(a.z,b.z,c.z)-10);
                var hi=Cell(Mathf.Max(a.x,b.x,c.x)+10,Mathf.Max(a.z,b.z,c.z)+10);
                for(int z=lo.y;z<=hi.y;z++)for(int x=lo.x;x<=hi.x;x++)
                {var key=new Vector2Int(x,z);if(!cells.TryGetValue(key,out var list))cells[key]=list=new List<int>();list.Add(id);}
            }
        }
        static bool IsElevated(Vector3 p)=>p.y-OpenWorldLandscape.BaseGroundSurfaceHeight(p.x,p.z)>1.1f;
        public bool Query(float x,float z,out float distance,out float height,out bool pavement)
        {
            distance=10; height=0;pavement=false;
            if(!cells.TryGetValue(Cell(x,z),out var list))return false;
            bool found=false;
            foreach(int id in list)
            {
                var t=faces[id];Vector3 p=Nearest(t,new Vector2(x,z));
                float d=Vector2.Distance(new Vector2(p.x,p.z),new Vector2(x,z));
                if(d<distance-.0001f || (Mathf.Abs(d-distance)<.0001f&&(!found||p.y<height)))
                {distance=d;height=p.y;pavement=t.pavement;found=true;}
            }
            return found;
        }
        static Vector3 Nearest(Triangle t,Vector2 p)
        {
            Vector2 a=new Vector2(t.a.x,t.a.z),b=new Vector2(t.b.x,t.b.z),c=new Vector2(t.c.x,t.c.z);
            Vector2 ab=b-a,ac=c-a,ap=p-a;
            float det=ab.x*ac.y-ab.y*ac.x;
            float u=(ap.x*ac.y-ap.y*ac.x)/det,v=(ab.x*ap.y-ab.y*ap.x)/det;
            if(u>=0&&v>=0&&u+v<=1)return t.a+(t.b-t.a)*u+(t.c-t.a)*v;
            Vector3 q=Segment(t.a,t.b,p),r=Segment(t.b,t.c,p),s=Segment(t.c,t.a,p);
            float dq=Distance(q,p),dr=Distance(r,p),ds=Distance(s,p);return dq<dr?(dq<ds?q:s):(dr<ds?r:s);
        }
        static float Distance(Vector3 a,Vector2 b)=>(new Vector2(a.x,a.z)-b).sqrMagnitude;
        static Vector3 Segment(Vector3 a,Vector3 b,Vector2 p)
        {var d=new Vector2(b.x-a.x,b.z-a.z);return Vector3.Lerp(a,b,Mathf.Clamp01(Vector2.Dot(p-new Vector2(a.x,a.z),d)/Mathf.Max(d.sqrMagnitude,.00001f)));}
    }

    // Reuse the welded source boundary: internal diagonals never receive skirts.
    static void BuildEdge(MeshFilter source,SurfaceIndex index,int cx,int cz)
    {
        bool paving=IsPavement(source.name);
        if(source.transform.Find("Constructed verge")!=null)return;
        Mesh boundary=NeonRoadGrounding.CreateMesh(source);var e=boundary.vertices;
        var v=new List<Vector3>();var uv=new List<Vector2>();var colors=new List<Color>();var tri=new List<int>();
        float x0=-5000+cx*1000,z0=-5000+cz*1000;
        for(int i=0;i<e.Length;i+=4)
        {
            Vector3 a=source.transform.TransformPoint(e[i]),b=source.transform.TransformPoint(e[i+2]);
            if(Vector3.Distance(a,b)<.002f)continue;
            // Neighbour chunks own the other side of an interior streaming cut.
            if((Mathf.Abs(a.x-b.x)<.001f&&(Mathf.Abs(a.x-x0)<.001f||Mathf.Abs(a.x-x0-1000)<.001f))||
                (Mathf.Abs(a.z-b.z)<.001f&&(Mathf.Abs(a.z-z0)<.001f||Mathf.Abs(a.z-z0-1000)<.001f)))continue;
            Vector3 mid=(a+b)*.5f;
            float gap=mid.y-OpenWorldLandscape.BaseGroundSurfaceHeight(mid.x,mid.z);
            if(gap>1.1f||NeonAutobahnScenery.TryTunnel(mid+Vector3.up,out _))continue;
            var outward=Vector3.Cross(b-a,Vector3.up).normalized;
            var outside=mid+outward*.18f;
            if(index.Query(outside.x,outside.z,out float d,out float h,out bool otherPaving)&&d<.05f)continue;
            if(paving)
            {
                Vector3 ba=a,bb=b;ba.y=OpenWorldLandscape.GroundSurfaceHeight(a.x,a.z)-.035f;bb.y=OpenWorldLandscape.GroundSurfaceHeight(b.x,b.z)-.035f;
                Quad(a,ba,b,bb,0,0);
            }
            else
            {
                // Compacted 1.2 m shoulder meets the actual graded triangles.
                float width=1.2f;
                Vector3 oa=a+outward*width,ob=b+outward*width;
                if(oa.x<x0||oa.x>x0+1000||ob.x<x0||ob.x>x0+1000||oa.z<z0||oa.z>z0+1000||ob.z<z0||ob.z>z0+1000)continue;
                if(index.Query(oa.x,oa.z,out d,out h,out otherPaving)&&d<.08f)continue;
                oa.y=OpenWorldLandscape.GroundSurfaceHeight(oa.x,oa.z)+.003f;
                ob.y=OpenWorldLandscape.GroundSurfaceHeight(ob.x,ob.z)+.003f;
                a.y-=.003f;b.y-=.003f;Quad(a,oa,b,ob,0,1);
            }
        }
        if(Application.isPlaying)Object.Destroy(boundary);else Object.DestroyImmediate(boundary);
        if(v.Count==0)return;
        var mesh=new Mesh{name="Closed curb and tapered verge",indexFormat=v.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
        mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetColors(colors);mesh.SetTriangles(tri,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        var go=new GameObject("Constructed verge");go.transform.SetParent(source.transform,false);
        go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=paving?Paving:Gravel;
        go.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;
        void Quad(Vector3 a,Vector3 c,Vector3 b,Vector3 d,float inner,float outer)
        {
            int first=v.Count;
            foreach(var p in new[]{a,c,b,d}){v.Add(source.transform.InverseTransformPoint(p));uv.Add(new Vector2(p.x/2,p.z/2));}
            colors.Add(new Color(inner,0,0,1));colors.Add(new Color(outer,0,0,1));colors.Add(new Color(inner,0,0,1));colors.Add(new Color(outer,0,0,1));
            tri.Add(first);tri.Add(first+1);tri.Add(first+2);tri.Add(first+2);tri.Add(first+1);tri.Add(first+3);
        }
    }
}

/// <summary>4 m road-adjacent cells, original 20 m distant cells. Height lookup is the actual mesh.</summary>
public sealed class NeonLandscapeTerrain : MonoBehaviour
{
    static readonly Dictionary<Vector2Int,NeonLandscapeTerrain> loaded=new Dictionary<Vector2Int,NeonLandscapeTerrain>();
    readonly Dictionary<Vector2Int,float> heights=new Dictionary<Vector2Int,float>();
    readonly HashSet<Vector2Int> refined=new HashSet<Vector2Int>();
    Vector2Int key;float x0,z0;
    public int GradedVertices{get;private set;}
    public void Load(NeonLandscapeTile tile)
    {
        key=new Vector2Int(tile.x,tile.z);x0=-5000+tile.x*1000;z0=-5000+tile.z*1000;
        bool grade = NeonDestinations.HasGrading(tile.x, tile.z);
        for(int i=0;i<tile.heightKeys.Length;i++)
        {
            Vector2Int vertex = tile.heightKeys[i];
            heights[vertex] = grade ? NeonDestinations.Grade(x0 + vertex.x, z0 + vertex.y, tile.heights[i]) : tile.heights[i];
        }
        foreach(var cell in tile.refinedCells)refined.Add(cell);
        loaded[key]=this;
    }
    public void Export(NeonLandscapeTile tile)
    {
        tile.heightKeys=new Vector2Int[heights.Count];tile.heights=new float[heights.Count];int i=0;
        foreach(var pair in heights){tile.heightKeys[i]=pair.Key;tile.heights[i++]=pair.Value;}
        tile.refinedCells=new Vector2Int[refined.Count];refined.CopyTo(tile.refinedCells);
    }
    public static bool TryHeight(float x,float z,out float h)
    {
        var key=new Vector2Int(Mathf.Clamp(Mathf.FloorToInt((x+5000)/1000),0,9),Mathf.Clamp(Mathf.FloorToInt((z+5000)/1000),0,9));
        if(loaded.TryGetValue(key,out var surface)&&surface!=null){h=surface.Sample(x,z);return true;}h=0;return false;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]static void Reset()=>loaded.Clear();
    void OnDestroy(){if(loaded.TryGetValue(key,out var value)&&value==this)loaded.Remove(key);}
    public void Build(MeshFilter filter,NeonLandscapeSurface.SurfaceIndex index,int cx,int cz)
    {
        key=new Vector2Int(cx,cz);x0=-5000+cx*1000;z0=-5000+cz*1000;
        for(int z=-1;z<=50;z++)for(int x=-1;x<=50;x++)
        {
            bool near=false;
            for(int dz=0;dz<=2&&!near;dz++)for(int dx=0;dx<=2&&!near;dx++)
                near=index.Query(x0+x*20+dx*10,z0+z*20+dz*10,out float d,out _,out _)&&d<9.9f;
            if(near)refined.Add(new Vector2Int(x,z));
        }
        var v=new List<Vector3>();var uv=new List<Vector2>();var tri=new List<int>();var weld=new Dictionary<Vector2Int,int>();
        for(int z=0;z<50;z++)for(int x=0;x<50;x++)
        {
            bool fine=refined.Contains(new Vector2Int(x,z));int n=fine?5:1,step=20/n;
            var ids=new int[(n+1)*(n+1)];
            for(int iz=0;iz<=n;iz++)for(int ix=0;ix<=n;ix++)
            {
                int px=x*20+ix*step,pz=z*20+iz*step;var vertexKey=new Vector2Int(px,pz);
                if(!weld.TryGetValue(vertexKey,out int id))
                {
                    float h=Height(px,pz);
                    // All fine/coarse borders use the coarse edge, including unloaded neighbours.
                    if(fine)
                    {
                        if(ix==0&&!refined.Contains(new Vector2Int(x-1,z)))h=Mathf.Lerp(Height(x*20,z*20),Height(x*20,z*20+20),iz/(float)n);
                        if(ix==n&&!refined.Contains(new Vector2Int(x+1,z)))h=Mathf.Lerp(Height(x*20+20,z*20),Height(x*20+20,z*20+20),iz/(float)n);
                        if(iz==0&&!refined.Contains(new Vector2Int(x,z-1)))h=Mathf.Lerp(Height(x*20,z*20),Height(x*20+20,z*20),ix/(float)n);
                        if(iz==n&&!refined.Contains(new Vector2Int(x,z+1)))h=Mathf.Lerp(Height(x*20,z*20+20),Height(x*20+20,z*20+20),ix/(float)n);
                    }
                    heights[vertexKey]=h;id=v.Count;weld[vertexKey]=id;
                    v.Add(new Vector3(px,h,pz));uv.Add(new Vector2((x0+px)/2,(z0+pz)/2));
                }
                ids[iz*(n+1)+ix]=id;
            }
            for(int iz=0;iz<n;iz++)for(int ix=0;ix<n;ix++)
            {int k=iz*(n+1)+ix,a=ids[k],b=ids[k+1],c=ids[k+n+1],d=ids[k+n+2];tri.Add(a);tri.Add(c);tri.Add(b);tri.Add(b);tri.Add(c);tri.Add(d);}
        }
        float Height(int px,int pz)
        {
            var k=new Vector2Int(px,pz);if(heights.TryGetValue(k,out float cached))return cached;
            float wx=x0+px,wz=z0+pz,h=OpenWorldLandscape.BaseGroundSurfaceHeight(wx,wz);
            // The original central ground box is an authored plot and stays below its existing surfaces.
            bool originalPlot=Mathf.Abs(wx)<104&&Mathf.Abs(wz)<104;
            if(!originalPlot&&index.Query(wx,wz,out float distance,out float road,out bool sidewalk))
            {
                // Keep ground below the lowest adjacent driving plane even under a curb.
                float target=sidewalk?Mathf.Min(road-.10f,NeonOpenWorldRoads.RoadHeight-.045f):road-.045f;
                if(Mathf.Abs(target-h)<1.1f)
                {
                    float edgeDistance=Mathf.Min(px,pz,1000-px,1000-pz);
                    // All owners, including the unchanged private circuit survey, meet
                    // the original boundary exactly. The 12 m easing is only 18 cm tall.
                    float seamWeight=Mathf.SmoothStep(0,1,Mathf.Clamp01(edgeDistance/12f));
                    h=Mathf.Lerp(h,target,(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.5f,9.5f,distance)))*seamWeight);GradedVertices++;
                }
            }
            heights[k]=h;return h;
        }
        var mesh=filter.sharedMesh;
        mesh.Clear();mesh.indexFormat=v.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16;
        mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(tri,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        var collider=filter.GetComponent<MeshCollider>();collider.sharedMesh=null;collider.sharedMesh=mesh;
        filter.GetComponent<Renderer>().sharedMaterial=NeonLandscapeSurface.Ground;
        loaded[key]=this;
    }
    float Sample(float x,float z)
    {
        float lx=Mathf.Clamp(x-x0,0,999.999f),lz=Mathf.Clamp(z-z0,0,999.999f);
        int cx=Mathf.FloorToInt(lx/20),cz=Mathf.FloorToInt(lz/20);
        int step=refined.Contains(new Vector2Int(cx,cz))?4:20;
        int a=Mathf.FloorToInt(lx/step)*step,b=Mathf.FloorToInt(lz/step)*step;
        float u=(lx-a)/step,v=(lz-b)/step;
        float H(int px,int pz)=>heights.TryGetValue(new Vector2Int(px,pz),out float h)?h:OpenWorldLandscape.BaseGroundSurfaceHeight(x0+px,z0+pz);
        return u+v<=1?H(a,b)*(1-u-v)+H(a+step,b)*u+H(a,b+step)*v:H(a+step,b+step)*(u+v-1)+H(a,b+step)*(1-u)+H(a+step,b)*(1-v);
    }
}
