using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Continuous road beds and grass banks, welded to the actual asphalt and terrain meshes.</summary>
public sealed class NeonSuzukaEarthworks : MonoBehaviour
{
    public const float BridgeHalfSpan = 60f;
    public const string BankName = "Suzuka grounded embankment";
    readonly List<Mesh> meshes = new List<Mesh>();
    readonly Dictionary<Vector2Int, TerrainTile> terrain = new Dictionary<Vector2Int, TerrainTile>();
    RoadIndex roads;
    RoadIndex apron;
    static readonly float[] Offsets = MakeOffsets();

    public void Build(NeonSuzukaCircuit circuit)
    {
        if (meshes.Count != 0) return;
        roads = new RoadIndex();
        apron = new RoadIndex();
        foreach (var collider in circuit.GetComponentsInChildren<MeshCollider>())
        {
            if (collider.name == "Suzuka grass terrain")
            {
                var tile = new TerrainTile(collider.sharedMesh);
                terrain[new Vector2Int(Mathf.RoundToInt((tile.minX-5000f)/400f),
                    Mathf.RoundToInt((tile.minZ-NeonSuzukaSite.Bounds.yMin)/400f))] = tile;
            }
            else if (NeonRoadFastTravel.IsRoadSurface(collider))
            {
                roads.Add(collider.sharedMesh);
                if(collider.name==NeonSuzukaCircuit.ServiceApronName)apron.Add(collider.sharedMesh);
            }
        }
        BuildCourse();
        BuildRibbon(NeonSuzukaCircuit.PitLine, 4.5f, false);
        BuildRibbon(NeonSuzukaCircuit.AccessLine, 6f, true);
        BuildServiceApronBed();
        // These numerical construction indices are not needed by streaming or grass.
        roads = null; apron = null; terrain.Clear();
    }

    static float[] MakeOffsets()
    {
        var result = new List<float>();
        for (float x=-40;x<=40;x+=x>=-12&&x<12?1f:2f) result.Add(x);
        result.Add(-19f);result.Add(19f);result.Sort();
        return result.ToArray();
    }
    void BuildCourse()
    {
        var line = NeonSuzukaCircuit.Centerline; int count=line.Count-1;
        float step=NeonSuzukaCircuit.Length/count;
        for(int first=0;first<count;first+=128)
        {
            int rows=Mathf.Min(128,count-first);
            var v=new List<Vector3>();var uv=new List<Vector2>();var t=new List<int>();
            var skin=new List<Vector3>();var skinUv=new List<Vector2>();var skinT=new List<int>();
            var deck=new List<Vector3>();var deckUv=new List<Vector2>();var deckT=new List<int>();
            for(int r=0;r<=rows;r++)
            {
                float s=(first+r)*step;Vector3 center=NeonSuzukaCircuit.Point(s),side=NeonSuzukaCircuit.Side(s);
                foreach(float lateral in Offsets)
                {
                    Vector3 p=center+side*lateral;
                    if(OnBridge(s)&&Mathf.Abs(lateral)<=19f)p.y-=.025f;
                    else p=Bank(p,Mathf.Abs(lateral),11f);
                    v.Add(p);uv.Add(new Vector2(p.x/1.4f,p.z/1.4f));
                }
                float depth=OnBridge(s,3f) ? .36f : .22f;
                AddSkinRow(skin,skinUv,NeonSuzukaCircuit.Surface(s,-11f),NeonSuzukaCircuit.Surface(s,11f),depth,s);
                AddSkinRow(deck,deckUv,NeonSuzukaCircuit.Surface(s,-19f)-Vector3.up*.025f,NeonSuzukaCircuit.Surface(s,19f)-Vector3.up*.025f,.35f,s);
                if(r==rows)continue;
                float mid=s+step*.5f;
                for(int c=0;c<Offsets.Length-1;c++)
                    if(!OnBridge(mid)||(Offsets[c]>=-19f&&Offsets[c+1]<=19f))
                        Quad(t,r*Offsets.Length+c,r*Offsets.Length+c+1,(r+1)*Offsets.Length+c,(r+1)*Offsets.Length+c+1);
                if(OnBridge(mid))SkinQuads(deckT,r);
                SkinQuads(skinT,r);
            }
            Emit(BankName,v,uv,t,NeonLandscapeSurface.Ground,true);
            Emit("Suzuka solid asphalt road bed",skin,skinUv,skinT,NeonRoadSurface.Shared,false);
            Emit("Suzuka bridge verge closed edges",deck,deckUv,deckT,NeonLandscapeSurface.Ground,false);
        }
    }
    public static bool OnBridge(float station,float padding=0f)=>
        Mathf.Abs(Mathf.Repeat(station,NeonSuzukaCircuit.Length)-NeonSuzukaCircuit.BridgeStation)<BridgeHalfSpan+padding;

    void BuildServiceApronBed()
    {
        var v=new List<Vector3>();var uv=new List<Vector2>();var t=new List<int>();int count=0;
        for(int row=0;row<NeonSuzukaCircuit.PitLine.Count;row++)
        {
            float station=NeonSuzukaCircuit.PitRowStation(row);
            if(station<NeonSuzukaCircuit.ServiceApronStart-2f||station>NeonSuzukaCircuit.ServiceApronEnd+2f)continue;
            AddSkinRow(v,uv,NeonSuzukaCircuit.ServiceApronPoint(row,1f),NeonSuzukaCircuit.ServiceApronPoint(row,0f),.22f,station);
            if(count>0)SkinQuads(t,count-1);count++;
        }
        Emit("Suzuka garage apron closed asphalt bed",v,uv,t,NeonRoadSurface.Shared,false);
    }

    void BuildRibbon(IReadOnlyList<Vector3> line,float halfWidth,bool access)
    {
        for(int first=0;first<line.Count-1;first+=128)
        {
            int rows=Mathf.Min(128,line.Count-1-first);
            var v=new List<Vector3>();var uv=new List<Vector2>();var t=new List<int>();
            var skin=new List<Vector3>();var skinUv=new List<Vector2>();var skinT=new List<int>();
            for(int r=0;r<=rows;r++)
            {
                int i=first+r;Vector3 f=(line[Mathf.Min(i+1,line.Count-1)]-line[Mathf.Max(0,i-1)]).normalized;
                Vector3 side=new Vector3(-f.z,0,f.x).normalized;
                foreach(float lateral in Offsets)
                {
                    Vector3 p=access?NeonSuzukaCircuit.AccessSurface(i,lateral):line[i]+side*lateral;
                    v.Add(Bank(p,Mathf.Abs(lateral),halfWidth));uv.Add(new Vector2(p.x/1.4f,p.z/1.4f));
                }
                Vector3 a=access?NeonSuzukaCircuit.AccessSurface(i,-halfWidth):line[i]-side*halfWidth;
                Vector3 b=access?NeonSuzukaCircuit.AccessSurface(i,halfWidth):line[i]+side*halfWidth;
                AddSkinRow(skin,skinUv,a+Vector3.up*.003f,b+Vector3.up*.003f,.22f,i);
                if(r==rows)continue;
                for(int c=0;c<Offsets.Length-1;c++)
                {
                    // The original map owns the terrain to the west of its existing edge.
                    int n=r*Offsets.Length+c;
                    if(access&&(v[n].x<5000||v[n+1].x<5000||line[i+1].x<5000))continue;
                    Quad(t,n,n+1,n+Offsets.Length,n+Offsets.Length+1);
                }
                SkinQuads(skinT,r);
            }
            Emit(BankName,v,uv,t,NeonLandscapeSurface.Ground,true);
            Emit(access?"Suzuka access asphalt road bed":"Suzuka pit asphalt road bed",skin,skinUv,skinT,NeonRoadSurface.Shared,false);
        }
    }
    Vector3 Bank(Vector3 p,float lateral,float halfWidth)
    {
        float baseHeight=TerrainHeight(p.x,p.z);
        float t=Mathf.Clamp01((lateral-halfWidth-3f)/(40f-halfWidth-3f));t=t*t*(3f-2f*t);
        p.y=Mathf.Lerp(p.y-.025f,baseHeight-.015f,t);
        // The new service apron follows each existing level garage threshold.
        // Carry its actual triangle surface into the earthworks, including
        // portions raised slightly above the continuously sloping pit lane.
        // Existing bank grids cross the level-bay transitions obliquely. Their
        // triangle interiors need the same padded footprint as the road index;
        // an 8cm recess stays safely within the 22cm closed asphalt bed.
        if(apron.Height(p.x,p.z,1.15f,out float apronHeight))p.y=apronHeight-.08f;
        // A nearby lower piece of asphalt always wins, especially at the pit and
        // public junction. The margin also protects triangle interiors between samples.
        if(roads.Height(p.x,p.z,1.15f,out float roadHeight))p.y=Mathf.Min(p.y,roadHeight-.025f);
        return p;
    }
    float TerrainHeight(float x,float z)
    {
        int cx=Mathf.Clamp(Mathf.FloorToInt((x-5000f)/400f),0,6);
        int cz=Mathf.Clamp(Mathf.FloorToInt((z-NeonSuzukaSite.Bounds.yMin)/400f),0,4);
        return terrain.TryGetValue(new Vector2Int(cx,cz),out var tile)?tile.Height(x,z):NeonSuzukaCircuit.GroundHeight(x,z);
    }
    static void AddSkinRow(List<Vector3> v,List<Vector2> uv,Vector3 a,Vector3 b,float depth,float station)
    {
        // Left and right sides plus the underside form a closed, tangible road bed.
        v.Add(a);v.Add(a-Vector3.up*depth);v.Add(b-Vector3.up*depth);v.Add(b);
        uv.Add(new Vector2(0,station/2));uv.Add(new Vector2(depth,station/2));uv.Add(new Vector2(Vector3.Distance(a,b)/2,station/2));uv.Add(new Vector2(0,station/2));
    }
    static void SkinQuads(List<int> t,int r)
    {
        int a=r*4,b=(r+1)*4;
        Quad(t,a+1,a,b+1,b);Quad(t,a+2,a+1,b+2,b+1);Quad(t,a+3,a+2,b+3,b+2);
    }
    void Emit(string name,List<Vector3> v,List<Vector2> uv,List<int> t,Material material,bool collision)
    {
        // Closed beds taper to a line at apron tips. The remaining triangles
        // form their fan; coincident corners must not become collider faces.
        for(int i=t.Count-3;i>=0;i-=3)
            if(Vector3.Cross(v[t[i+1]]-v[t[i]],v[t[i+2]]-v[t[i]]).sqrMagnitude<1e-12f)t.RemoveRange(i,3);
        if(t.Count==0)return;
        var mesh=new Mesh{name=name,indexFormat=v.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};meshes.Add(mesh);
        mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        var go=new GameObject(name);go.transform.SetParent(transform,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial=material;if(collision)go.AddComponent<MeshCollider>().sharedMesh=mesh;
    }
    static void Quad(List<int> t,int a,int b,int c,int d){t.Add(a);t.Add(b);t.Add(c);t.Add(b);t.Add(d);t.Add(c);}
    void OnDestroy(){foreach(var mesh in meshes)if(mesh!=null){if(Application.isPlaying)Destroy(mesh);else DestroyImmediate(mesh);}}

    sealed class TerrainTile
    {
        public readonly float minX,minZ;
        readonly Vector3[] v;readonly int nx,nz;readonly float width,depth;
        public TerrainTile(Mesh mesh)
        {
            v=mesh.vertices;minX=v[0].x;minZ=v[0].z;
            int row=1;while(row<v.Length&&Mathf.Abs(v[row].z-minZ)<.001f)row++;
            nx=row-1;nz=v.Length/row-1;width=v[nx].x-minX;depth=v[v.Length-1].z-minZ;
        }
        public float Height(float x,float z)
        {
            float fx=Mathf.Clamp((x-minX)/width*nx,0,nx),fz=Mathf.Clamp((z-minZ)/depth*nz,0,nz);
            int ix=Mathf.Min(nx-1,Mathf.FloorToInt(fx)),iz=Mathf.Min(nz-1,Mathf.FloorToInt(fz));float u=fx-ix,w=fz-iz;
            int a=iz*(nx+1)+ix;float h00=v[a].y,h10=v[a+1].y,h01=v[a+nx+1].y,h11=v[a+nx+2].y;
            return u+w<=1?h00*(1-u-w)+h10*u+h01*w:h11*(u+w-1)+h10*(1-w)+h01*(1-u);
        }
    }
    sealed class RoadIndex
    {
        struct Face{public Vector3 a,b,c;}
        readonly List<Face> faces=new List<Face>();readonly Dictionary<Vector2Int,List<int>> cells=new Dictionary<Vector2Int,List<int>>();
        static Vector2Int Cell(float x,float z)=>new Vector2Int(Mathf.FloorToInt(x/16),Mathf.FloorToInt(z/16));
        public void Add(Mesh mesh)
        {
            var v=mesh.vertices;var t=mesh.triangles;
            for(int i=0;i<t.Length;i+=3)
            {
                Vector3 a=v[t[i]],b=v[t[i+1]],c=v[t[i+2]];int id=faces.Count;faces.Add(new Face{a=a,b=b,c=c});
                var lo=Cell(Mathf.Min(a.x,b.x,c.x)-1.2f,Mathf.Min(a.z,b.z,c.z)-1.2f);
                var hi=Cell(Mathf.Max(a.x,b.x,c.x)+1.2f,Mathf.Max(a.z,b.z,c.z)+1.2f);
                for(int z=lo.y;z<=hi.y;z++)for(int x=lo.x;x<=hi.x;x++)
                {var key=new Vector2Int(x,z);if(!cells.TryGetValue(key,out var list)){list=new List<int>();cells.Add(key,list);}list.Add(id);}
            }
        }
        public bool Height(float x,float z,float margin,out float height)
        {
            height=float.PositiveInfinity;float padded=float.PositiveInfinity;
            if(!cells.TryGetValue(Cell(x,z),out var list))return false;Vector2 p=new Vector2(x,z);
            foreach(int id in list)
            {
                Face f=faces[id];Vector2 a=XZ(f.a),b=XZ(f.b),c=XZ(f.c),ab=b-a,ac=c-a,q=p-a;
                float det=ab.x*ac.y-ab.y*ac.x;if(Mathf.Abs(det)<.000001f)continue;
                float u=(q.x*ac.y-q.y*ac.x)/det,v=(ab.x*q.y-ab.y*q.x)/det;
                if(u>=-.0001f&&v>=-.0001f&&u+v<=1.0001f)height=Mathf.Min(height,f.a.y+(f.b.y-f.a.y)*u+(f.c.y-f.a.y)*v);
                else
                {
                    Edge(f.a,f.b,p,margin,ref padded);Edge(f.b,f.c,p,margin,ref padded);Edge(f.c,f.a,p,margin,ref padded);
                }
            }
            if(float.IsPositiveInfinity(height))height=padded;
            return !float.IsPositiveInfinity(height);
        }
        static Vector2 XZ(Vector3 p)=>new Vector2(p.x,p.z);
        static void Edge(Vector3 a,Vector3 b,Vector2 p,float margin,ref float h)
        {
            Vector2 q=XZ(a),d=XZ(b)-q;float t=Mathf.Clamp01(Vector2.Dot(p-q,d)/Mathf.Max(.000001f,d.sqrMagnitude));
            if((q+d*t-p).sqrMagnitude<=margin*margin)h=Mathf.Min(h,Mathf.Lerp(a.y,b.y,t));
        }
    }
}
