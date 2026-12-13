using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Full-size Suzuka centerline with a separate, drivable upper crossover.</summary>
public sealed class NeonSuzukaCircuit : MonoBehaviour
{
    public const float RoadWidth = 14f, PitStart = -200f, PitEnd = 450f, AccessJoinStation = 3800f;
    public const string ServiceApronName = "Suzuka garage service apron";
    public const float ServiceApronStart = -50f, ServiceApronEnd = 342f;
    public static readonly Vector3 Origin = new Vector3(6500f, 0f, -1600f);
    const int Count = 3872;
    const float Step = 5807f / Count;
    static Vector3[] line, access, pit;
    static float bridge, underpass;
    static readonly Dictionary<Vector2Int, List<int>> cells = new Dictionary<Vector2Int, List<int>>();
    readonly List<Mesh> meshes = new List<Mesh>();
    readonly List<Material> ownedMaterials = new List<Material>();
    public static float Length => 5807f;
    public static float BridgeStation { get { Survey(); return bridge; } }
    public static float UnderpassStation { get { Survey(); return underpass; } }
    public static IReadOnlyList<Vector3> Centerline { get { Survey(); return line; } }
    public static IReadOnlyList<Vector3> AccessLine { get { Survey(); return access; } }
    public static IReadOnlyList<Vector3> PitLine { get { Survey(); return pit; } }
    public static Vector3 Entrance => new Vector3(4900f, .025f, -2000f);
    public const float StartGridStation = -NeonRaceStart.GridDistance;
    public const float StartGridLateral = -3.5f;
    public static Vector3 StartGridPosition => Surface(StartGridStation, StartGridLateral) + Vector3.up * .8f;
    public static Quaternion StartGridRotation => Quaternion.LookRotation(Forward(StartGridStation), Vector3.up);
    public static Vector3 PitSpawn => PitPoint(80f) + Vector3.up * .8f;
    public static Quaternion PitSpawnRotation => Quaternion.LookRotation(Forward(80f), Vector3.up);
    public static IReadOnlyList<float> CornerDistances { get; } = new float[] {
        500, 620, 950, 1100, 1250, 1370, 1780, 2060, 2220, 2690, 3100, 3560, 3770, 4580, 4880, 5170, 5240, 5400 };
    public bool Built { get; private set; }

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * t * (t * (t * 6 - 15) + 10); }
    // Chord-length tangents preserve the source's very uneven geographic sampling.
    static Vector2 Interpolate(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
    {
        float ab = Mathf.Max(.001f, Vector2.Distance(a,b)), bc = Mathf.Max(.001f, Vector2.Distance(b,c)), cd = Mathf.Max(.001f, Vector2.Distance(c,d));
        Vector2 m0 = ((b-a)/ab - (c-a)/(ab+bc) + (c-b)/bc) * bc;
        Vector2 m1 = ((c-b)/bc - (d-b)/(bc+cd) + (d-c)/cd) * bc;
        float t2=t*t,t3=t2*t;
        return (2*t3-3*t2+1)*b+(t3-2*t2+t)*m0+(-2*t3+3*t2)*c+(t3-t2)*m1;
    }
    static void Survey()
    {
        if (line != null) return;
        Vector2[] source = NeonSuzukaData.CreateCenterline();
        var dense = new List<Vector2>();
        for (int i=0;i<source.Length;i++)
        {
            int n=Mathf.Max(8,Mathf.CeilToInt(Vector2.Distance(source[i],source[(i+1)%source.Length])/.75f));
            for(int j=0;j<n;j++)dense.Add(Interpolate(source[(i+source.Length-1)%source.Length],source[i],source[(i+1)%source.Length],source[(i+2)%source.Length],j/(float)n));
        }
        dense.Add(dense[0]);var cumulative=new float[dense.Count];
        for(int i=1;i<dense.Count;i++)cumulative[i]=cumulative[i-1]+Vector2.Distance(dense[i-1],dense[i]);
        float scale=Length/cumulative[cumulative.Length-1];int cursor=0;
        line=new Vector3[Count+1];
        for(int i=0;i<Count;i++)
        {
            float s=i*Step/scale;
            while(cursor+1<cumulative.Length-1&&cumulative[cursor+1]<s)cursor++;
            Vector2 p=Vector2.Lerp(dense[cursor],dense[cursor+1],Mathf.InverseLerp(cumulative[cursor],cumulative[cursor+1],s))*scale;
            line[i]=Origin+new Vector3(p.x,0,p.y);
        }
        line[Count]=line[0];
        // Locate the actual spline intersection instead of depending on the sparse source indices.
        underpass=NeonSuzukaData.LowerCrossingDistance;bridge=NeonSuzukaData.UpperCrossingDistance;
        bool found=false;
        for(int i=Mathf.FloorToInt(2200/Step);i<Mathf.CeilToInt(2430/Step)&&!found;i++)
        for(int j=Mathf.FloorToInt(4560/Step);j<Mathf.CeilToInt(4820/Step);j++)
        {
            Vector2 a=XZ(line[i]),u=XZ(line[i+1])-a,b=XZ(line[j]),v=XZ(line[j+1])-b;
            float cross=u.x*v.y-u.y*v.x;if(Mathf.Abs(cross)<.00001f)continue;
            Vector2 q=b-a;float t=(q.x*v.y-q.y*v.x)/cross,r=(q.x*u.y-q.y*u.x)/cross;
            if(t>=0&&t<=1&&r>=0&&r<=1){underpass=(i+t)*Step;bridge=(j+r)*Step;found=true;break;}
        }
        for(int i=0;i<Count;i++)
        {
            float s=i*Step;
            float baseHeight=BaseElevation(s);
            float rise=BaseElevation(underpass)+9f-BaseElevation(bridge);
            float bump=1-Smooth(Mathf.Abs(s-bridge)/280f);
            line[i].y=baseHeight+rise*bump;
            Vector2Int key=Cell(line[i].x,line[i].z);
            if(!cells.TryGetValue(key,out var list)){list=new List<int>();cells.Add(key,list);}list.Add(i);
        }
        line[Count]=line[0];
        pit=new Vector3[327];for(int i=0;i<pit.Length;i++)pit[i]=PitPoint(PitStart+(PitEnd-PitStart)*i/(pit.Length-1));
        Vector3 end=Point(AccessJoinStation),f=Forward(AccessJoinStation);
        Vector3 a0=Entrance,a1=a0+Vector3.right*170,a2=new Vector3(5180,0,-2000),a3=new Vector3(5220,0,-1320),a4=end-Side(AccessJoinStation)*85;
        access=new Vector3[321];
        for(int i=0;i<access.Length;i++)
        {
            float t=i/(float)(access.Length-1),u=1-t;
            Vector3 p=a0*(u*u*u*u*u)+a1*(5*u*u*u*u*t)+a2*(10*u*u*u*t*t)+a3*(10*u*u*t*t*t)+a4*(5*u*t*t*t*t)+end*(t*t*t*t*t);
            // The first 100 m share the old public road. Begin the climb east
            // of the map edge so both colliders meet at the road's own level.
            float outside=Smooth((p.x-5000f)/100f);
            p.y=Mathf.Lerp(a0.y,end.y,Smooth(t)*outside);access[i]=p;
        }
        access[access.Length-1]=end;
    }
    // Approximate elevations read from Suzuka's published course guide. Horizontal
    // geometry comes from MIT data; this visual height profile is not a survey.
    static readonly float[] HeightStations={0,450,850,1000,1250,1375,1650,2000,2150,2322,2600,2800,3000,3150,3400,3600,3740,3950,4050,4250,4650,4900,5100,5300,5400,5807};
    static readonly float[] Heights={30,18,24,31,40,38,52,48,44,44,56,58,57,52,57,58,58,44,45,50,50,53,55,49,43,30};
    static float BaseElevation(float s)
    {
        s=Mathf.Repeat(s,Length);int i=0;while(i<HeightStations.Length-2&&HeightStations[i+1]<s)i++;
        return .15f+Mathf.Lerp(Heights[i],Heights[i+1],Mathf.SmoothStep(0,1,Mathf.InverseLerp(HeightStations[i],HeightStations[i+1],s)))-18f;
    }
    static Vector2 XZ(Vector3 p)=>new Vector2(p.x,p.z);
    static Vector2Int Cell(float x,float z)=>new Vector2Int(Mathf.FloorToInt(x/40f),Mathf.FloorToInt(z/40f));
    public static Vector3 Point(float s)
    {
        Survey();float u=Mathf.Repeat(s,Length)/Step;int i=Mathf.Min(Count-1,Mathf.FloorToInt(u));return Vector3.Lerp(line[i],line[i+1],u-i);
    }
    public static Vector3 Forward(float s)=>(Point(s+1.5f)-Point(s-1.5f)).normalized;
    public static Vector3 Side(float s){Vector3 f=Forward(s);return new Vector3(-f.z,0,f.x).normalized;}
    public static Vector3 Surface(float s,float lateral)
    {
        Vector3 p=Point(s)+Side(s)*lateral;
        float a=Mathf.Abs(lateral);
        if(a>7f&&a<8.1f)p.y+=.025f*Mathf.Sin((a-7f)/1.1f*Mathf.PI);
        return p;
    }
    public static float PitOffset(float s)
    {
        s=Mathf.Repeat(s-PitStart,Length)+PitStart;
        return s<=PitEnd?-25f*Smooth((s-PitStart)/100f)*Smooth((PitEnd-s)/120f):0f;
    }
    public static Vector3 PitPoint(float s)=>Surface(s,PitOffset(s));
    public static float PitRowStation(int row)=>PitStart+(PitEnd-PitStart)*row/(PitLine.Count-1);
    public static Vector3 PitEdge(int row,float lateral)
    {
        var path=PitLine;row=Mathf.Clamp(row,0,path.Count-1);
        Vector3 f=path[Mathf.Min(row+1,path.Count-1)]-path[Mathf.Max(row-1,0)];
        return path[row]+new Vector3(-f.z,0,f.x).normalized*lateral+Vector3.up*.003f;
    }
    public static Vector3 ServiceApronPoint(int row,float across)
    {
        float station=PitRowStation(row);
        Vector3 inner=PitEdge(row,-4.5f),outer=Surface(station,-37.02f);
        // Closed garage floors are level within each bay. A short transition
        // between doors joins their different levels without a raised threshold.
        float bay=(station+25f)/18f;int index=Mathf.Clamp(Mathf.FloorToInt(bay),0,19);
        float along=station-(-25f+index*18f);
        float blend=Smooth((along-7.55f)/2.9f);
        outer.y=Mathf.Lerp(Point(-25f+index*18f).y,Point(-25f+Mathf.Min(index+1,19)*18f).y,blend)+.025f;
        float width=Smooth((station-ServiceApronStart)/16f)*Smooth((ServiceApronEnd-station)/16f);
        outer=Vector3.Lerp(inner,outer,width);
        return Vector3.Lerp(inner,outer,Mathf.Clamp01(across));
    }
    public static Vector3 AccessSurface(int row,float lateral)
    {
        Survey();row=Mathf.Clamp(row,0,access.Length-1);
        Vector3 f=(access[Mathf.Min(row+1,access.Length-1)]-access[Mathf.Max(0,row-1)]).normalized;
        Vector3 p=access[row]+new Vector3(-f.z,0,f.x).normalized*lateral;
        if(row>access.Length-45)
        {
            Nearest(p,out float station,out _);Vector3 road=Point(station);
            float distance=Vector2.Distance(XZ(p),XZ(road));
            // The transverse public junction follows the slope along Spoon.
            // Both edges meet the actual track plane, rather than a flat lip.
            if(Mathf.Abs(station-AccessJoinStation)<100f)
                p.y=Mathf.Lerp(p.y,road.y,1-Smooth((distance-10f)/15f));
        }
        return p;
    }
    public static void Nearest(Vector3 p,out float station,out float lateral)
    {
        Survey();station=0;float best=float.PositiveInfinity;
        // Include height: the upper back straight must not snap to the lower Degner exit.
        for(int i=0;i<Count;i++)
        {
            Vector3 d=line[i+1]-line[i];float t=Mathf.Clamp01(Vector3.Dot(p-line[i],d)/d.sqrMagnitude);
            float sq=(p-Vector3.Lerp(line[i],line[i+1],t)).sqrMagnitude;
            if(sq<best){best=sq;station=(i+t)*Step;}
        }
        lateral=Vector3.Dot(p-Point(station),Side(station));
    }
    public static float GroundHeight(float x,float z)
    {
        Survey();Vector2Int key=Cell(x,z);float best=110f*110f,height=-.18f,cap=float.PositiveInfinity;
        for(int dz=-3;dz<=3;dz++)for(int dx=-3;dx<=3;dx++)
        if(cells.TryGetValue(key+new Vector2Int(dx,dz),out var list))foreach(int i in list)
        {
            float s=i*Step;if(Mathf.Abs(s-bridge)<45)continue;
            Vector3 p=line[i];float d=(p.x-x)*(p.x-x)+(p.z-z)*(p.z-z);
            if(d<35f*35f)cap=Mathf.Min(cap,p.y-.55f+Mathf.Max(0,Mathf.Sqrt(d)-13f)*.25f);
            if(d<best){best=d;height=p.y-.18f;}
        }
        if(access!=null)for(int i=0;i<access.Length;i+=2)
        {
            Vector3 p=access[i];float d=(p.x-x)*(p.x-x)+(p.z-z)*(p.z-z);
            if(d<28f*28f)cap=Mathf.Min(cap,p.y-.55f+Mathf.Max(0,Mathf.Sqrt(d)-8f)*.25f);
            if(d<best){best=d;height=p.y-.18f;}
        }
        // No elevated ground across the underpass. A real deck carries the upper road.
        float roadBlend=1-Smooth((Mathf.Sqrt(best)-28f)/70f);
        return Mathf.Min(Mathf.Lerp(-.18f,height,roadBlend),cap);
    }
    public void Build()
    {
        if(Built)return;Survey();Built=true;
        Material asphalt=NeonCircuitSurface.Asphalt,white=NeonCircuitSurface.White,red=NeonCircuitSurface.Red;
        var all=new List<Vector3>();var physical=new List<int>();
        // Include each kerb crest: sampling only its two zero-height edges
        // flattened the intended profile in both rendering and tyre collision.
        float[] lateral={-11,-8.1f,-7.55f,-7,7,7.55f,8.1f,11};int columns=lateral.Length;
        for(int i=0;i<=Count;i++)foreach(float l in lateral)all.Add(Surface(i*Step,l));
        for(int i=0;i<Count;i++)for(int c=0;c<columns-1;c++)Quad(physical,i*columns+c,i*columns+c+1,(i+1)*columns+c,(i+1)*columns+c+1);
        Mesh collision=MakeMesh("Suzuka continuous road collision",all,new[]{physical});
        var collider=new GameObject("Suzuka continuous road collider");collider.transform.SetParent(transform,false);collider.AddComponent<MeshCollider>().sharedMesh=collision;
        Vector3[] normals=collision.normals;
        for(int start=0;start<Count;start+=128)
        {
            int rows=Mathf.Min(128,Count-start);var v=new List<Vector3>();var uv=new List<Vector2>();var n=new List<Vector3>();
            var t=new[]{new List<int>(),new List<int>(),new List<int>()};
            for(int r=0;r<=rows;r++)for(int c=0;c<columns;c++)
            {int index=(start+r)*columns+c;v.Add(all[index]);uv.Add(new Vector2(lateral[c]/2,(start+r)*Step/2));n.Add(normals[index]);}
            for(int r=0;r<rows;r++)for(int c=0;c<columns-1;c++)
            {int material=(c==1||c==2||c==4||c==5)?1+Mathf.FloorToInt((start+r)*Step/4)%2:0;Quad(t[material],r*columns+c,r*columns+c+1,(r+1)*columns+c,(r+1)*columns+c+1);}
            MakeObject("Suzuka racing surface "+start,MakeMesh("Suzuka surface",v,t,uv,n),new[]{asphalt,white,red},false);
        }
        BuildRibbon("Suzuka pit lane",pit,4.5f,asphalt,true);
        BuildServiceApron(asphalt);
        BuildRibbon("Suzuka access road",access,6f,asphalt,true);
        BuildMarkings(white);
        if(!NeonMapRebuildMode.Enabled)BuildGround();
        gameObject.AddComponent<NeonSuzukaEarthworks>().Build(this);
    }
    void BuildMarkings(Material white)
    {
        var v=new List<Vector3>();var t=new List<int>();
        for(int side=-1;side<=1;side+=2)for(int i=0;i<Count;i++)
        {
            // Open the public merge and both pit junctions instead of painting over them.
            float s=i*Step;if(side<0&&(s<80||s>Length-130||Mathf.Abs(s-AccessJoinStation)<20))continue;
            int n=v.Count;v.Add(Surface(s,side*6.65f)+Vector3.up*.009f);v.Add(Surface(s,side*6.8f)+Vector3.up*.009f);
            v.Add(Surface(s+Step,side*6.65f)+Vector3.up*.009f);v.Add(Surface(s+Step,side*6.8f)+Vector3.up*.009f);
            if(side>0)Quad(t,n,n+1,n+2,n+3);else Quad(t,n+1,n,n+3,n+2);
        }
        for(int row=0;row<2;row++)for(int col=0;col<18;col++)if((row+col)%2==0)
        {int n=v.Count;float l=-7+col*14f/18,s=row*.8f;v.Add(Surface(s,l)+Vector3.up*.012f);v.Add(Surface(s,l+14f/18)+Vector3.up*.012f);v.Add(Surface(s+.8f,l)+Vector3.up*.012f);v.Add(Surface(s+.8f,l+14f/18)+Vector3.up*.012f);Quad(t,n,n+1,n+2,n+3);}
        for(int i=0;i<20;i++)
        {float s=StartGridStation-i*8,l=(i%2==0?1:-1)*StartGridLateral;int n=v.Count;v.Add(Surface(s,l-1.15f)+Vector3.up*.012f);v.Add(Surface(s,l+1.15f)+Vector3.up*.012f);v.Add(Surface(s+.15f,l-1.15f)+Vector3.up*.012f);v.Add(Surface(s+.15f,l+1.15f)+Vector3.up*.012f);Quad(t,n,n+1,n+2,n+3);}
        MakeObject("Suzuka edge paint and start grid",MakeMesh("Suzuka paint",v,new[]{t}),new[]{white},false);
    }
    void BuildRibbon(string name,IReadOnlyList<Vector3> path,float half,Material material,bool collidable)
    {
        var v=new List<Vector3>();var t=new List<int>();var uv=new List<Vector2>();float distance=0;
        bool approach=name=="Suzuka access road";int columns=approach?9:2;
        for(int i=0;i<path.Count;i++)
        {
            Vector3 f=(path[Mathf.Min(i+1,path.Count-1)]-path[Mathf.Max(0,i-1)]).normalized,side=new Vector3(-f.z,0,f.x).normalized;
            if(i>0)distance+=Vector3.Distance(path[i-1],path[i]);
            for(int c=0;c<columns;c++)
            {
                float lateral=Mathf.Lerp(-half,half,c/(float)(columns-1));
                v.Add((approach?AccessSurface(i,lateral):path[i]+side*lateral)+Vector3.up*.003f);
                uv.Add(new Vector2((lateral+half)/2,distance/2));
                if(i<path.Count-1&&c<columns-1)
                    Quad(t,i*columns+c,i*columns+c+1,(i+1)*columns+c,(i+1)*columns+c+1);
            }
        }
        MakeObject(name,MakeMesh(name,v,new[]{t},uv),new[]{material},collidable);
    }
    void BuildServiceApron(Material asphalt)
    {
        var v=new List<Vector3>();var uv=new List<Vector2>();var t=new List<int>();
        // Reuse the exact pit ribbon rows and boundary vertices, so its seam
        // remains welded as the straight falls towards the first corner.
        const int columns=9;int previous=-1;
        for(int row=0;row<pit.Length;row++)
        {
            float station=PitRowStation(row);
            if(station<ServiceApronStart-2f||station>ServiceApronEnd+2f)continue;
            int start=v.Count;
            for(int c=0;c<columns;c++)
            {
                Vector3 p=ServiceApronPoint(row,c/(float)(columns-1));
                v.Add(p);uv.Add(new Vector2(p.x/NeonRoadSurface.MetresPerTile,p.z/NeonRoadSurface.MetresPerTile));
            }
            if(previous>=0)for(int c=0;c<columns-1;c++)
            {
                int a=previous+c+1,b=previous+c,d=start+c,e=start+c+1;
                // At a zero-width taper tip, only the positive-area half of
                // each quad exists. Emit a fan rather than collapsed faces.
                if(Vector3.Cross(v[b]-v[a],v[e]-v[a]).sqrMagnitude>=1e-12f){t.Add(a);t.Add(b);t.Add(e);}
                if(Vector3.Cross(v[d]-v[b],v[e]-v[b]).sqrMagnitude>=1e-12f){t.Add(b);t.Add(d);t.Add(e);}
            }
            previous=start;
        }
        MakeObject(ServiceApronName,MakeMesh(ServiceApronName,v,new[]{t},uv),new[]{asphalt},true);
    }
    void BuildGround()
    {
        Rect b=NeonSuzukaSite.Bounds;
        // New land begins exactly on the existing eastern edge. No existing district is replaced.
        for(float x=5000;x<b.xMax;x+=400)for(float z=b.yMin;z<b.yMax;z+=400)
        {
            float width=Mathf.Min(400,b.xMax-x),depth=Mathf.Min(400,b.yMax-z);
            int nx=Mathf.CeilToInt(width/8),nz=Mathf.CeilToInt(depth/8);var v=new List<Vector3>();var t=new List<int>();var uv=new List<Vector2>();
            for(int iz=0;iz<=nz;iz++)for(int ix=0;ix<=nx;ix++)
            {float wx=x+width*ix/nx,wz=z+depth*iz/nz;v.Add(new Vector3(wx,GroundHeight(wx,wz),wz));uv.Add(new Vector2(wx/1.4f,wz/1.4f));}
            for(int iz=0;iz<nz;iz++)for(int ix=0;ix<nx;ix++){int a=iz*(nx+1)+ix;Quad(t,a,a+nx+1,a+1,a+nx+2);}
            MakeObject("Suzuka grass terrain",MakeMesh("Suzuka meadow",v,new[]{t},uv),new[]{NeonLandscapeSurface.Ground},true);
        }
    }
    Mesh MakeMesh(string name,List<Vector3> v,List<int>[] triangles,List<Vector2> uv=null,List<Vector3> normals=null)
    {
        var mesh=new Mesh{name=name,indexFormat=v.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};meshes.Add(mesh);mesh.SetVertices(v);
        if(uv!=null)mesh.SetUVs(0,uv);else{var coords=new List<Vector2>();foreach(Vector3 p in v)coords.Add(new Vector2(p.x,p.z));mesh.SetUVs(0,coords);}
        mesh.subMeshCount=triangles.Length;for(int i=0;i<triangles.Length;i++)mesh.SetTriangles(triangles[i],i);
        if(normals!=null)mesh.SetNormals(normals);else mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();return mesh;
    }
    GameObject MakeObject(string name,Mesh mesh,Material[] materials,bool collidable)
    {
        var go=new GameObject(name);go.transform.SetParent(transform,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterials=materials;
        if(collidable)go.AddComponent<MeshCollider>().sharedMesh=mesh;return go;
    }
    static void Quad(List<int> t,int a,int b,int c,int d){t.Add(a);t.Add(b);t.Add(c);t.Add(b);t.Add(d);t.Add(c);}
    void OnDestroy(){foreach(var mesh in meshes)Release(mesh);foreach(var m in ownedMaterials)Release(m);}
    static void Release(UnityEngine.Object o){if(o==null)return;if(Application.isPlaying)Destroy(o);else DestroyImmediate(o);}
}
