using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Fresh terrain from the actual native map fills. No old kilometre
/// grid, off-map road corridors, noise mountains or procedural road generation.
/// The map supplies XZ; the explicit policy below supplies its missing heights.</summary>
public static class NeonExactMapTerrain
{
    public const int PolicyVersion=1;
    public const float LandY=-.2f,HillMaximum=60f,HillRun=1200f,WaterLevel=-.35f,WaterDepth=3f;
    public const string TerrainName="Map rebuilt terrain",WaterName="Map rebuilt water";
    // Retain the actual small native wet-domain facets. Welding across an
    // independently clipped shoreline must not move/collapse their vertices.
    public const MeshColliderCookingOptions ColliderCooking=MeshColliderCookingOptions.CookForFasterSimulation|MeshColliderCookingOptions.UseFastMidphase|MeshColliderCookingOptions.EnableMeshCleaning;
    public enum Cover {Land,Park,Hills,Urban,Pier,Water}
    sealed class Fill
    {public int Id;public Cover Kind;public Color Color;public Rect Bounds;public Vector2[] Triangles;public readonly List<Edge> Boundary=new List<Edge>();}
    readonly struct Edge
    {public readonly Vector2 A,B;public Edge(Vector2 a,Vector2 b){A=a;B=b;}}
    readonly struct P
    {public readonly double X,Z;public P(double x,double z){X=x;Z=z;}public P(Vector2 p){X=p.x;Z=p.y;}public Vector2 V=>new Vector2((float)X,(float)Z);}
    sealed class Face {public int Id;public List<P> Polygon;public Rect Bounds;}
    sealed class Index
    {
        readonly Dictionary<Vector2Int,List<Face>> cells=new Dictionary<Vector2Int,List<Face>>();public int Count;
        public void Add(List<P> polygon)
        {
            polygon=Clean(polygon);if(polygon.Count<3)return;if(Area(polygon)<0)polygon.Reverse();var f=new Face{Id=Count++,Polygon=polygon,Bounds=Bounds(polygon)};
            for(int z=Cell(f.Bounds.yMin);z<=Cell(f.Bounds.yMax);z++)for(int x=Cell(f.Bounds.xMin);x<=Cell(f.Bounds.xMax);x++)
            {var key=new Vector2Int(x,z);if(!cells.TryGetValue(key,out var list))cells.Add(key,list=new List<Face>());list.Add(f);}
        }
        public List<Face> Query(Rect bounds)
        {
            var result=new List<Face>();var seen=new HashSet<int>();
            for(int z=Cell(bounds.yMin);z<=Cell(bounds.yMax);z++)for(int x=Cell(bounds.xMin);x<=Cell(bounds.xMax);x++)
                if(cells.TryGetValue(new Vector2Int(x,z),out var list))foreach(var face in list)if(seen.Add(face.Id)&&Overlap(bounds,face.Bounds))result.Add(face);
            result.Sort((a,b)=>a.Id.CompareTo(b.Id));return result;
        }
    }
    sealed class Support {public Vector3 A,B;public float HalfWidth;public Rect Bounds;}
    static NeonMasterPlan plan;
    static readonly List<Fill> fills=new List<Fill>(),waterFills=new List<Fill>(),hillFills=new List<Fill>();
    static readonly Dictionary<Vector2Int,List<Fill>> fillIndex=new Dictionary<Vector2Int,List<Fill>>();
    static readonly Dictionary<Vector2Int,List<Support>> supports=new Dictionary<Vector2Int,List<Support>>();
    static Index water;
    static IReadOnlyList<int> fillPointBits;static string geometryHash;
    static readonly Dictionary<Vector2Int,float> dryVertices=new Dictionary<Vector2Int,float>();
    static readonly Dictionary<Vector2Int,float> landVertices=new Dictionary<Vector2Int,float>(),bedVertices=new Dictionary<Vector2Int,float>();
    static readonly Dictionary<Cover,Material> materials=new Dictionary<Cover,Material>();
    public static bool Ready=>plan!=null;
    public static int FillCount=>fills.Count;
    public static int WaterPolygonCount=>water?.Count??0;
    public static Rect BoundsXZ=>NeonMasterPlan.Frame;
    public static string PolicyId=>"native-map-terrain-v"+PolicyVersion+":land=-.2;hills=60/1200;water=-.35/3;visible-circuit-support-only";
    public static IReadOnlyList<int> SourceFillPointBits{get{Prepare();return fillPointBits;}}
    public static string SourceGeometryHash{get{Prepare();return geometryHash;}}
    public static int SourceOutlineCount{get{Prepare();return plan.Outlines.Count;}}
    public static void Prepare()
    {
        if(plan!=null)return;
        var source=NeonMasterPlan.Load();if(source==null)throw new InvalidOperationException("Native master plan is missing; no generated terrain fallback.");
        void Add(NeonMasterPlan.Fill native,Cover kind)
        {
            var fill=new Fill{Id=fills.Count,Kind=kind,Color=native.color,Bounds=native.bounds,Triangles=(Vector2[])native.triangles.Clone()};ExtractBoundary(fill);fills.Add(fill);
            if(kind==Cover.Hills)hillFills.Add(fill);if(kind==Cover.Water)waterFills.Add(fill);
            for(int z=Cell(fill.Bounds.yMin);z<=Cell(fill.Bounds.yMax);z++)for(int x=Cell(fill.Bounds.xMin);x<=Cell(fill.Bounds.xMax);x++)
            {var key=new Vector2Int(x,z);if(!fillIndex.TryGetValue(key,out var list))fillIndex.Add(key,list=new List<Fill>());list.Add(fill);}
        }
        foreach(var native in source.Ground)Add(native,native.color==NeonMasterPlan.Hills?Cover.Hills:native.color==NeonMasterPlan.Urban?Cover.Urban:native.color==NeonMasterPlan.Park?Cover.Park:Cover.Land);
        foreach(var native in source.Waters)Add(native,native.color==NeonMasterPlan.Pier?Cover.Pier:Cover.Water);
        var raw=new Index();var piers=new Index();
        foreach(var fill in fills)if(fill.Kind==Cover.Water||fill.Kind==Cover.Pier)
            for(int i=0;i+2<fill.Triangles.Length;i+=3)(fill.Kind==Cover.Water?raw:piers).Add(new List<P>{new P(fill.Triangles[i]),new P(fill.Triangles[i+1]),new P(fill.Triangles[i+2])});
        water=new Index();
        foreach(var face in raw.Query(NeonMasterPlan.Frame))
        {
            var parts=new List<List<P>>{face.Polygon};
            foreach(var prior in raw.Query(face.Bounds)){if(prior.Id>=face.Id)break;parts=Difference(parts,prior.Polygon);if(parts.Count==0)break;}
            foreach(var pier in piers.Query(face.Bounds)){parts=Difference(parts,pier.Polygon);if(parts.Count==0)break;}
            foreach(var part in parts)water.Add(part);
        }
        // Only the four actually visible original circuit/access references.
        // The five east-link records are entirely clipped by the original map
        // renderer and must not recreate hidden legacy roads or terrain dams.
        foreach(var reference in NeonMapRoadReferences.Visible)AddSupport(reference);
        var bits=new List<int>();var hashText=new StringBuilder();
        foreach(var fill in fills){hashText.Append('|').Append(fill.Kind);foreach(var p in fill.Triangles){int x=NeonExactRoadLayout.Bits(p.x),z=NeonExactRoadLayout.Bits(p.y);bits.Add(x);bits.Add(z);hashText.Append('|').Append(x).Append('|').Append(z);}}
        foreach(var outline in source.Outlines){hashText.Append('|').Append(outline.dashed);foreach(var p in outline.points)hashText.Append('|').Append(NeonExactRoadLayout.Bits(p.x)).Append('|').Append(NeonExactRoadLayout.Bits(p.y));}
        fillPointBits=bits.AsReadOnly();using(var hash=SHA256.Create())geometryHash=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(hashText.ToString()))).Replace("-","").ToLowerInvariant();
        plan=source;
    }
    static void AddSupport(NeonMapRoadReferences.Reference reference)
    {
        var points=reference.Points;
        for(int i=1;i<points.Count;i++)
        {
            if(!reference.SegmentVisible(i-1))continue;
            // The existing Suzuka generator deliberately leaves its upper
            // crossover as a deck; retain that same 45m exclusion, not a dam
            // across the lower carriageway.
            if(reference.Id=="existing:suzuka:centerline"&&Mathf.Abs((i-.5f)*NeonSuzukaCircuit.Length/(points.Count-1)-NeonSuzukaCircuit.BridgeStation)<45)continue;
            var a=points[i-1];var b=points[i];float halfWidth=reference.RoadWidth*.5f;
            foreach(int at in new[]{i-1,i})foreach(var edge in new[]{reference.PhysicalLeft[at],reference.PhysicalRight[at]})halfWidth=Mathf.Max(halfWidth,new Vector2(edge.x-points[at].x,edge.z-points[at].z).magnitude);
            a.y=Mathf.Min(reference.PhysicalLeft[i-1].y,reference.PhysicalRight[i-1].y)-NeonExactRoadWorld.GroundLift;
            b.y=Mathf.Min(reference.PhysicalLeft[i].y,reference.PhysicalRight[i].y)-NeonExactRoadWorld.GroundLift;
            var s=new Support{A=a,B=b,HalfWidth=halfWidth,Bounds=Rect.MinMaxRect(Mathf.Min(a.x,b.x)-halfWidth-60,Mathf.Min(a.z,b.z)-halfWidth-60,Mathf.Max(a.x,b.x)+halfWidth+60,Mathf.Max(a.z,b.z)+halfWidth+60)};
            for(int z=Cell(s.Bounds.yMin);z<=Cell(s.Bounds.yMax);z++)for(int x=Cell(s.Bounds.xMin);x<=Cell(s.Bounds.xMax);x++)
            {var key=new Vector2Int(x,z);if(!supports.TryGetValue(key,out var list))supports.Add(key,list=new List<Support>());list.Add(s);}
        }
    }
    static Fill TopFill(Vector2 p)
    {
        if(!fillIndex.TryGetValue(new Vector2Int(Cell(p.x),Cell(p.y)),out var list))return null;
        for(int i=list.Count-1;i>=0;i--)if(Contains(list[i],p))return list[i];return null;
    }
    public static bool WaterAt(float x,float z,out float level)
    {Prepare();level=WaterLevel;return TopFill(new Vector2(x,z))?.Kind==Cover.Water;}
    public static Cover CoverAt(float x,float z){Prepare();return TopFill(new Vector2(x,z))?.Kind??Cover.Land;}
    public static Color SurfaceColor(float x,float z){Prepare();return TopFill(new Vector2(x,z))?.Color??NeonMasterPlan.Land;}
    static float HillHeight(Vector2 p)
    {
        float rise=0;foreach(var fill in hillFills)if(Contains(fill,p))
        {float d=BoundaryDistance(fill,p);rise=Mathf.Max(rise,HillMaximum*Mathf.SmoothStep(0,1,Mathf.Clamp01(d/HillRun)));}return rise;
    }
    static float DryHeight(float x,float z)=>LandY+HillHeight(new Vector2(x,z));
    static float SupportedHeight(float x,float z,float terrain)
    {
        if(!supports.TryGetValue(new Vector2Int(Cell(x),Cell(z)),out var list))return terrain;
        float weight=0,target=float.PositiveInfinity;var point=new Vector2(x,z);
        foreach(var s in list)
        {
            Vector2 a=new Vector2(s.A.x,s.A.z),b=new Vector2(s.B.x,s.B.z),d=b-a;float t=d.sqrMagnitude>0?Mathf.Clamp01(Vector2.Dot(point-a,d)/d.sqrMagnitude):0;
            float clearance=Vector2.Distance(point,a+d*t)-s.HalfWidth;if(clearance>=60)continue;
            float w=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(15,60,clearance)),y=Mathf.Lerp(s.A.y,s.B.y,t);
            if(w>weight+.000001f){weight=w;target=y;}else if(Mathf.Abs(w-weight)<.000001f)target=Mathf.Min(target,y);
        }
        return weight>0?Mathf.Lerp(terrain,target,weight):terrain;
    }
    static float BedHeight(float x,float z)
    {
        var p=new Vector2(x,z);float inward=0;foreach(var fill in waterFills)if(Contains(fill,p))inward=Mathf.Max(inward,BoundaryDistance(fill,p));
        return WaterLevel-.1f-WaterDepth*Mathf.SmoothStep(0,1,Mathf.Clamp01(inward/15));
    }
    public static float GroundHeight(float x,float z)
    {Prepare();return WaterAt(x,z,out _)?BedHeight(x,z):SupportedHeight(x,z,DryHeight(x,z));}
    static float Vertex(float x,float z,bool bed)
    {
        var cache=bed?bedVertices:landVertices;var key=new Vector2Int((int)x,(int)z);if(cache.TryGetValue(key,out float value))return value;
        value=bed?BedHeight(x,z):SupportedHeight(x,z,DryHeight(x,z));cache.Add(key,value);return value;
    }
    static float PlaneHeight(float x,float z,bool bed)
    {
        const float origin=-5000,step=20;float x0=Mathf.Floor((x-origin)/step)*step+origin,z0=Mathf.Floor((z-origin)/step)*step+origin,u=(x-x0)/step,v=(z-z0)/step;
        float H(float a,float b)=>Vertex(a,b,bed);float h10=H(x0+step,z0),h01=H(x0,z0+step);
        return u+v<=1?H(x0,z0)*(1-u-v)+h10*u+h01*v:H(x0+step,z0+step)*(u+v-1)+h10*(1-v)+h01*(1-u);
    }
    /// <summary>The actual common 20m plane used by terrain mesh and collider,
    /// including exact native shoreline clips and pier openings.</summary>
    public static float SurfaceHeight(float x,float z){Prepare();return PlaneHeight(x,z,WaterAt(x,z,out _));}
    /// <summary>Dry-land reference for authored roads. Waterbeds are not road
    /// targets; mapped water crossings retain a dry deck at their original XZ.</summary>
    public static float RoadReferenceHeight(float x,float z)
        =>DryReference(x,z,true);
    public static float RoadReferenceHeightUncached(float x,float z)=>DryReference(x,z,false);
    public static int CachedDryVertexCount=>dryVertices.Count;
    static float DryReference(float x,float z,bool cached)
    {
        Prepare();const float origin=-5000,step=20;float x0=Mathf.Floor((x-origin)/step)*step+origin,z0=Mathf.Floor((z-origin)/step)*step+origin,u=(x-x0)/step,v=(z-z0)/step;
        float H(float a,float b){if(!cached)return DryHeight(a,b);var key=new Vector2Int((int)a,(int)b);if(!dryVertices.TryGetValue(key,out float value)){value=DryHeight(a,b);dryVertices.Add(key,value);}return value;}
        float h10=H(x0+step,z0),h01=H(x0,z0+step);
        return(u+v<=1?H(x0,z0)*(1-u-v)+h10*u+h01*v:H(x0+step,z0+step)*(u+v-1)+h10*(1-v)+h01*(1-u))+NeonExactRoadWorld.GroundLift;
    }
    public sealed class MeshData {public Vector3[] Vertices;public Vector2[] UV;public int[][] Triangles;}
    public sealed class ChunkData {public Vector3 Origin;public Rect Bounds;public MeshData Ground,Water;}
    // The exact SAME dry clipping/material/fan predicates feed native mesh emission
    // and the pure numerical vegetation query. No mesh or collider is built here.
    static List<List<P>> DryTriangleParts(List<P> triangle,Rect bounds)
    {
        var p=ClipRect(triangle,bounds);var parts=new List<List<P>>{p};foreach(var face in water.Query(Bounds(p))){parts=Difference(parts,face.Polygon);if(parts.Count==0)break;}
        return parts;
    }
    static int DryPartMaterial(List<P> part)
    {var middle=part[0].V;int material=(int)CoverAt(middle.x,middle.y);return Math.Min(4,material);}
    static bool EmittedDryFanTriangle(P a,P b,P c)
    {
        double sourceArea=Cross(a,b,c);
        double scale=Math.Max(1,Math.Max(Math.Max(Math.Abs(a.X),Math.Abs(a.Z)),Math.Max(Math.Max(Math.Abs(b.X),Math.Abs(b.Z)),Math.Max(Math.Abs(c.X),Math.Abs(c.Z)))));
        double edges=Math.Abs(b.X-a.X)+Math.Abs(b.Z-a.Z)+Math.Abs(c.X-a.X)+Math.Abs(c.Z-a.Z);
        double arithmeticBound=32*2.2204460492503131e-16*scale*edges;
        if(sourceArea>=-arithmeticBound)return false;
        var af=a.V;var bf=b.V;var cf=c.V;return ((double)bf.x-af.x)*(cf.y-af.y)-((double)bf.y-af.y)*(cf.x-af.x)<0;
    }
    readonly struct GroundFacet
    {
        public readonly Vector2 A,B,C;public readonly int Material;
        public GroundFacet(Vector2 a,Vector2 b,Vector2 c,int material){A=a;B=b;C=c;Material=material;}
        public bool Contains(Vector2 p)
        {
            // Closed exact binary32 XZ edges, no snap or blanket epsilon.
            double Cross2(Vector2 a,Vector2 b,Vector2 c)=>((double)b.x-a.x)*((double)c.y-a.y)-((double)b.y-a.y)*((double)c.x-a.x);
            return Cross2(A,B,C)<0&&Cross2(A,B,p)<=0&&Cross2(B,C,p)<=0&&Cross2(C,A,p)<=0;
        }
    }
    sealed class GroundCoverChunk {public readonly Dictionary<Vector2Int,GroundFacet[]> Tiles=new Dictionary<Vector2Int,GroundFacet[]>();}
    static readonly Dictionary<Vector2Int,GroundCoverChunk> groundCoverChunks=new Dictionary<Vector2Int,GroundCoverChunk>();
    static readonly Queue<Vector2Int> groundCoverOrder=new Queue<Vector2Int>();
    static readonly object groundCoverLock=new object();
    const int MaximumGroundCoverChunks=16;
    static int groundCoverTiles;static long groundCoverQueries,groundCoverHits,groundCoverMisses,groundCoverEvictions;static double maximumGroundCoverTileBuildMs;
    public static long GroundCoverQueries=>groundCoverQueries;
    public static long GroundCoverCacheHits=>groundCoverHits;
    public static long GroundCoverCacheMisses=>groundCoverMisses;
    public static long GroundCoverCacheEvictions=>groundCoverEvictions;
    public static int GroundCoverCachedChunks=>groundCoverChunks.Count;
    public static int GroundCoverCachedTiles=>groundCoverTiles;
    public static double MaximumGroundCoverTileBuildMilliseconds=>maximumGroundCoverTileBuildMs;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetGroundCoverCache()
    {lock(groundCoverLock){groundCoverChunks.Clear();groundCoverOrder.Clear();groundCoverTiles=0;groundCoverQueries=groundCoverHits=groundCoverMisses=groundCoverEvictions=0;maximumGroundCoverTileBuildMs=0;}}
    // Existing immutable forest recipe-cache eviction can release this same
    // numerical chunk. Query results never depend on a loaded terrain owner.
    public static void ForgetGroundCoverChunk(int x,int z)
    {lock(groundCoverLock){var key=new Vector2Int(x,z);if(groundCoverChunks.TryGetValue(key,out var chunk)){groundCoverTiles-=chunk.Tiles.Count;groundCoverChunks.Remove(key);groundCoverEvictions++;}if(groundCoverOrder.Contains(key)){int count=groundCoverOrder.Count;for(int i=0;i<count;i++){var item=groundCoverOrder.Dequeue();if(item!=key)groundCoverOrder.Enqueue(item);}}}}
    static GroundFacet[] GroundFacets(int x,int z)
    {
        var chunkKey=new Vector2Int(Mathf.FloorToInt((x*20f+5000)/1000),Mathf.FloorToInt((z*20f+5000)/1000));
        if(!groundCoverChunks.TryGetValue(chunkKey,out var chunk))
        {
            while(groundCoverChunks.Count>=MaximumGroundCoverChunks&&groundCoverOrder.Count>0){var old=groundCoverOrder.Dequeue();if(groundCoverChunks.TryGetValue(old,out var prior)){groundCoverTiles-=prior.Tiles.Count;groundCoverChunks.Remove(old);groundCoverEvictions++;}}
            chunk=new GroundCoverChunk();groundCoverChunks.Add(chunkKey,chunk);groundCoverOrder.Enqueue(chunkKey);
        }
        var tileKey=new Vector2Int(x,z);if(chunk.Tiles.TryGetValue(tileKey,out var cached)){groundCoverHits++;return cached;}
        groundCoverMisses++;long started=System.Diagnostics.Stopwatch.GetTimestamp();var bounds=Intersect(new Rect(-5000+chunkKey.x*1000,-5000+chunkKey.y*1000,1000,1000),BoundsXZ);
        var result=new List<GroundFacet>();
        if(bounds.width>0&&bounds.height>0)
        {
            var a=new P(x*20,z*20);var b=new P((x+1)*20,z*20);var c=new P(x*20,(z+1)*20);var d=new P((x+1)*20,(z+1)*20);
            foreach(var triangle in new[]{new List<P>{a,b,c},new List<P>{b,d,c}})
            foreach(var part in DryTriangleParts(triangle,bounds))
            {
                if(part.Count<3)continue;int material=DryPartMaterial(part);
                Vector2 World(P q){float localX=(float)q.X-bounds.xMin,localZ=(float)q.Z-bounds.yMin;return new Vector2(localX+bounds.xMin,localZ+bounds.yMin);}
                for(int i=1;i+1<part.Count;i++){var pa=part[0];var pb=part[i+1];var pc=part[i];if(EmittedDryFanTriangle(pa,pb,pc))result.Add(new GroundFacet(World(pa),World(pb),World(pc),material));}
            }
        }
        cached=result.ToArray();chunk.Tiles.Add(tileKey,cached);groundCoverTiles++;
        maximumGroundCoverTileBuildMs=Math.Max(maximumGroundCoverTileBuildMs,(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000d/System.Diagnostics.Stopwatch.Frequency);return cached;
    }
    /// <summary>All actual emitted dry-ground material kinds incident at XZ.
    /// Water/pier/urban point fills retain their original exclusions. A missing
    /// dry facet or mixed hardscape seam never defaults to plantable Land.</summary>
    public static int NativeGroundCoverMask(Vector2 p)
    {
        lock(groundCoverLock)
        {
            Prepare();groundCoverQueries++;
            if(!NeonMapGrassSurface.InPhysicalDomain(p))return 0;
            int point=(int)CoverAt(p.x,p.y);if(point==(int)Cover.Water)return 1<<(int)Cover.Water;
            int x=Mathf.FloorToInt(p.x/20),z=Mathf.FloorToInt(p.y/20),mask=0;
            int firstX=p.x==x*20f?x-1:x,firstZ=p.y==z*20f?z-1:z;
            for(int zz=firstZ;zz<=z;zz++)for(int xx=firstX;xx<=x;xx++)foreach(var facet in GroundFacets(xx,zz))if(facet.Contains(p))mask|=1<<facet.Material;
            return mask;
        }
    }
    public static bool NativeGroundIsGreen(Vector2 p,out int mask)
    {mask=NativeGroundCoverMask(p);const int green=(1<<(int)Cover.Land)|(1<<(int)Cover.Park)|(1<<(int)Cover.Hills);return mask!=0&&(mask&~green)==0;}
    sealed class Builder
    {
        readonly Vector3 origin;readonly List<Vector3> vertices=new List<Vector3>();readonly List<Vector2> uv=new List<Vector2>();readonly List<int>[] triangles;
        public Builder(Vector3 origin,int materials){this.origin=origin;triangles=new List<int>[materials];for(int i=0;i<materials;i++)triangles[i]=new List<int>();}
        public void Polygon(List<P> polygon,Func<P,float> height,int material)
        {
            for(int i=1;i+1<polygon.Count;i++)
            {
                P a=polygon[0],b=polygon[i+1],c=polygon[i];
                if(!EmittedDryFanTriangle(a,b,c))continue;int n=vertices.Count;
                foreach(var p in new[]{a,b,c}){vertices.Add(new Vector3((float)p.X-origin.x,height(p),(float)p.Z-origin.z));uv.Add(p.V/8);}
                triangles[material].Add(n);triangles[material].Add(n+1);triangles[material].Add(n+2);
            }
        }
        public void Shore(P a,P b)
        {
            int n=vertices.Count;float at=PlaneHeight((float)a.X,(float)a.Z,false),ab=PlaneHeight((float)a.X,(float)a.Z,true),bt=PlaneHeight((float)b.X,(float)b.Z,false),bb=PlaneHeight((float)b.X,(float)b.Z,true);
            if(Mathf.Max(Mathf.Abs(at-ab),Mathf.Abs(bt-bb))<.000001f)return;
            vertices.Add(new Vector3((float)a.X-origin.x,at,(float)a.Z-origin.z));vertices.Add(new Vector3((float)a.X-origin.x,ab,(float)a.Z-origin.z));
            vertices.Add(new Vector3((float)b.X-origin.x,bb,(float)b.Z-origin.z));vertices.Add(new Vector3((float)b.X-origin.x,bt,(float)b.Z-origin.z));
            uv.Add(a.V/8);uv.Add(a.V/8);uv.Add(b.V/8);uv.Add(b.V/8);triangles[0].AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
        }
        public MeshData Finish(){var t=new int[triangles.Length][];for(int i=0;i<t.Length;i++)t[i]=triangles[i].ToArray();return new MeshData{Vertices=vertices.ToArray(),UV=uv.ToArray(),Triangles=t};}
    }
    public sealed class CollisionPart
    {
        public Vector3 Origin;
        public Rect BoundsXZ;
        public Vector3[] Vertices;
        public int[] Triangles,SourceTriangles;
        public int OriginAxesReset; // bit0 X, bit1 Y, bit2 Z; only proven failed roundtrips
    }
    sealed class CollisionPartBuilder
    {
        public Vector3 Offset;
        public bool ZeroX,ZeroY,ZeroZ;
        // Temporary source-local vertices; converted only after choosing each axis origin.
        public readonly List<Vector3> Vertices=new List<Vector3>();
        public readonly List<int> Triangles=new List<int>(),Sources=new List<int>();
    }
    /// <summary>Partition the same final render triangles into locally centred
    /// 128m collision meshes. PhysX derives its ray-triangle edge enlargement
    /// from local mesh bounds. A kilometre-wide mesh otherwise accepts a land
    /// hit millimetres outside its real triangle beside a small water facet.
    /// No triangle is moved, simplified, split or dropped by this partition.</summary>
    public static IReadOnlyList<CollisionPart> CreateCollisionParts(MeshData data,Vector3 origin)
    {
        IReadOnlyList<CollisionPart> result=null;var work=CreateCollisionPartsSteps(data,origin,value=>result=value);while(work.MoveNext()){}return result;
    }
    /// <summary>Only mapped wet beds/banks create a terrain height-domain
    /// discontinuity. Dry fields are continuous and keep one centred collider.
    /// This reads the final geometry, not a loose source bounding rectangle.</summary>
    public static bool NeedsShoreCollisionPartition(MeshData data)
    {foreach(var vertex in data.Vertices)if(vertex.y<WaterLevel)return true;return false;}
    static IEnumerator CreateCollisionPartsSteps(MeshData data,Vector3 origin,Action<IReadOnlyList<CollisionPart>> complete)
    {
        const float size=128;bool shore=NeedsShoreCollisionPartition(data);
        Vector3 dryOffset=Vector3.zero;
        if(!shore&&data.Vertices.Length>0)
        {
            Vector3 low=data.Vertices[0],high=low;foreach(var p in data.Vertices){low=Vector3.Min(low,p);high=Vector3.Max(high,p);}
            dryOffset=new Vector3((low.x+high.x)*.5f,0,(low.z+high.z)*.5f);
        }
        int workBatch=shore?256:1024;
        var groups=new Dictionary<Vector2Int,CollisionPartBuilder>();int source=0;
        foreach(var indices in data.Triangles)for(int i=0;i+2<indices.Length;i+=3,source++)
        {
            Vector3 a=data.Vertices[indices[i]],b=data.Vertices[indices[i+1]],c=data.Vertices[indices[i+2]],mid=(a+b+c)/3;
            var key=shore?new Vector2Int(Mathf.FloorToInt(mid.x/size),Mathf.FloorToInt(mid.z/size)):Vector2Int.zero;
            if(!groups.TryGetValue(key,out var part))groups.Add(key,part=new CollisionPartBuilder{Offset=shore?new Vector3((key.x+.5f)*size,0,(key.y+.5f)*size):dryOffset});
            for(int corner=0;corner<3;corner++)
            {
                var vertex=corner==0?a:corner==1?b:c;
                var local=vertex-part.Offset;var original=vertex+origin;var restored=local+(origin+part.Offset);
                // An origin shift can lose low bits close to a world axis.
                // Change only that proven failing axis to world origin zero;
                // never round, move or discard the authoritative render vertex.
                part.ZeroX|=NeonExactRoadLayout.Bits(original.x)!=NeonExactRoadLayout.Bits(restored.x);
                part.ZeroY|=NeonExactRoadLayout.Bits(original.y)!=NeonExactRoadLayout.Bits(restored.y);
                part.ZeroZ|=NeonExactRoadLayout.Bits(original.z)!=NeonExactRoadLayout.Bits(restored.z);
                part.Triangles.Add(part.Vertices.Count);part.Vertices.Add(vertex);
            }
            part.Sources.Add(source);
            if((source+1)%workBatch==0)yield return null;
        }
        var keys=new List<Vector2Int>(groups.Keys);keys.Sort((a,b)=>{int z=a.y.CompareTo(b.y);return z!=0?z:a.x.CompareTo(b.x);});
        var result=new List<CollisionPart>();
        foreach(var key in keys)
        {
            var part=groups[key];var position=origin+part.Offset;
            if(part.ZeroX)position.x=0;if(part.ZeroY)position.y=0;if(part.ZeroZ)position.z=0;
            for(int i=0;i<part.Vertices.Count;i++)
            {
                var vertex=part.Vertices[i];var original=vertex+origin;var local=vertex-part.Offset;
                if(part.ZeroX)local.x=original.x;if(part.ZeroY)local.y=original.y;if(part.ZeroZ)local.z=original.z;
                var restored=local+position;
                if(NeonExactRoadLayout.Bits(original.x)!=NeonExactRoadLayout.Bits(restored.x)||NeonExactRoadLayout.Bits(original.y)!=NeonExactRoadLayout.Bits(restored.y)||NeonExactRoadLayout.Bits(original.z)!=NeonExactRoadLayout.Bits(restored.z))
                    throw new InvalidOperationException("Terrain collider partition changed an original world-space binary32 vertex after exact axis-origin selection: "+original.ToString("R")+" vs "+restored.ToString("R"));
                part.Vertices[i]=local;if((i+1)%workBatch==0)yield return null;
            }
            Vector3 low=part.Vertices[0],high=low;foreach(var p in part.Vertices){low=Vector3.Min(low,p);high=Vector3.Max(high,p);}
            result.Add(new CollisionPart{Origin=position,OriginAxesReset=(part.ZeroX?1:0)|(part.ZeroY?2:0)|(part.ZeroZ?4:0),BoundsXZ=Rect.MinMaxRect(low.x+position.x,low.z+position.z,high.x+position.x,high.z+position.z),Vertices=part.Vertices.ToArray(),Triangles=part.Triangles.ToArray(),SourceTriangles=part.Sources.ToArray()});
            if((result.Count&7)==0)yield return null;
        }
        complete(result.AsReadOnly());
    }
    static IEnumerator AddCollisionParts(Transform parent,MeshData data,Vector3 origin)
    {
        IReadOnlyList<CollisionPart> parts=null;var work=CreateCollisionPartsSteps(data,origin,value=>parts=value);while(work.MoveNext())yield return work.Current;
        yield return null;
        int sourceFaceCount=0;foreach(var indices in data.Triangles)sourceFaceCount+=indices.Length/3;
        var sourceCover=new byte[sourceFaceCount];int sourceFace=0;
        for(int kind=0;kind<data.Triangles.Length;kind++)for(int i=0;i<data.Triangles[kind].Length;i+=3)sourceCover[sourceFace++]=(byte)kind;
        int index=0;
        foreach(var part in parts)
        {
            var mesh=new Mesh{name=TerrainName+" collision "+index,indexFormat=part.Vertices.Length>65000?IndexFormat.UInt32:IndexFormat.UInt16};mesh.vertices=part.Vertices;mesh.triangles=part.Triangles;mesh.RecalculateBounds();
            var go=new GameObject(mesh.name);go.transform.SetParent(parent,false);go.transform.position=part.Origin;var collider=go.AddComponent<MeshCollider>();collider.cookingOptions=ColliderCooking;collider.sharedMesh=mesh;go.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;
            var faceKinds=new byte[part.SourceTriangles.Length];for(int face=0;face<faceKinds.Length;face++)faceKinds[face]=sourceCover[part.SourceTriangles[face]];
            go.AddComponent<NeonMapGrassSurface>().Bind(collider,parent,faceKinds);index++;
            // One indivisible mesh-cook per frame, rather than 64 cooks when
            // a chunk streams in during driving. Preparation is also batched.
            yield return null;
        }
    }

    public static ChunkData CreateChunkData(int chunkX,int chunkZ)
    {ChunkData data=null;var run=CreateData(chunkX,chunkZ,value=>data=value);while(run.MoveNext()){}return data;}
    static IEnumerator CreateData(int chunkX,int chunkZ,Action<ChunkData> complete)
    {
        Prepare();var bounds=Intersect(new Rect(-5000+chunkX*1000,-5000+chunkZ*1000,1000,1000),BoundsXZ);var origin=new Vector3(bounds.xMin,0,bounds.yMin);
        var ground=new Builder(origin,5);var surface=new Builder(origin,1);
        if(bounds.width<=0||bounds.height<=0){complete(new ChunkData{Origin=origin,Bounds=bounds,Ground=ground.Finish(),Water=surface.Finish()});yield break;}
        for(int z=Mathf.FloorToInt(bounds.yMin/20);z<Mathf.CeilToInt(bounds.yMax/20);z++)
        {
          for(int x=Mathf.FloorToInt(bounds.xMin/20);x<Mathf.CeilToInt(bounds.xMax/20);x++)
          {
            var a=new P(x*20,z*20);var b=new P((x+1)*20,z*20);var c=new P(x*20,(z+1)*20);var d=new P((x+1)*20,(z+1)*20);
            foreach(var triangle in new[]{new List<P>{a,b,c},new List<P>{b,d,c}})
            {
                var parts=DryTriangleParts(triangle,bounds);
                float ha=Vertex((float)triangle[0].X,(float)triangle[0].Z,false),hb=Vertex((float)triangle[1].X,(float)triangle[1].Z,false),hc=Vertex((float)triangle[2].X,(float)triangle[2].Z,false);
                float Height(P q){double det=Cross(triangle[0],triangle[1],triangle[2]);double u=Cross(triangle[0],q,triangle[2])/det,v=Cross(triangle[0],triangle[1],q)/det;return(float)(ha+(hb-ha)*u+(hc-ha)*v);}
                foreach(var part in parts)ground.Polygon(part,Height,DryPartMaterial(part));
            }
          }
          if((z&3)==0)yield return null;
        }
        int waterWork=0;
        foreach(var face in water.Query(bounds))
        {
            var p=ClipRect(face.Polygon,bounds);if(p.Count<3)continue;surface.Polygon(p,_=>WaterLevel,0);var b=Bounds(p);
            for(int z=Mathf.FloorToInt(b.yMin/20);z<Mathf.CeilToInt(b.yMax/20);z++)for(int x=Mathf.FloorToInt(b.xMin/20);x<Mathf.CeilToInt(b.xMax/20);x++)
            {
                var cell=ClipRect(p,new Rect(x*20,z*20,20,20));if(cell.Count<3)continue;
                foreach(int sign in new[]{-1,1})ground.Polygon(Clip(cell,q=>sign*(q.X+q.Z-(x+z+1)*20)),q=>PlaneHeight((float)q.X,(float)q.Z,true),0);
            }
            // Only true union boundaries receive banks. Internal source
            // triangulation edges and overlaps never become underwater walls.
            for(int i=0;i<face.Polygon.Count;i++)
            {
                var a=face.Polygon[i];var c=face.Polygon[(i+1)%face.Polygon.Count];var d=c.V-a.V;if(d.sqrMagnitude==0)continue;var mid=(a.V+c.V)*.5f;var normal=new Vector2(-d.y,d.x).normalized*.01f;
                if(WaterAt(mid.x+normal.x,mid.y+normal.y,out _)==WaterAt(mid.x-normal.x,mid.y-normal.y,out _))continue;
                EmitShore(ground,a,c,bounds);
            }
            if((++waterWork&63)==0)yield return null;
        }
        complete(new ChunkData{Origin=origin,Bounds=bounds,Ground=ground.Finish(),Water=surface.Finish()});
    }
    static void EmitShore(Builder builder,P a,P b,Rect bounds)
    {
        double lo=0,hi=1,dx=b.X-a.X,dz=b.Z-a.Z;
        if(dx==0&&a.X==bounds.xMax&&bounds.xMax<BoundsXZ.xMax||dz==0&&a.Z==bounds.yMax&&bounds.yMax<BoundsXZ.yMax)return;
        bool Cut(double p,double q){if(p==0)return q>=0;double t=q/p;if(p<0)lo=Math.Max(lo,t);else hi=Math.Min(hi,t);return lo<=hi;}
        if(!Cut(-dx,a.X-bounds.xMin)||!Cut(dx,bounds.xMax-a.X)||!Cut(-dz,a.Z-bounds.yMin)||!Cut(dz,bounds.yMax-a.Z))return;
        var times=new SortedSet<double>{lo,hi};
        void Split(double start,double delta){if(delta==0)return;double min=start+delta*lo,max=start+delta*hi;if(min>max){double swap=min;min=max;max=swap;}for(int grid=(int)Math.Ceiling(min/20);grid<=Math.Floor(max/20);grid++){double t=(grid*20-start)/delta;if(t>lo&&t<hi)times.Add(t);}}
        Split(a.X,dx);Split(a.Z,dz);Split(a.X+a.Z,dx+dz);double previous=double.NaN;
        foreach(double t in times){if(!double.IsNaN(previous))builder.Shore(new P(a.X+dx*previous,a.Z+dz*previous),new P(a.X+dx*t,a.Z+dz*t));previous=t;}
    }
    public static IEnumerator BuildChunk(Transform parent,int chunkX,int chunkZ,bool collision=true)
    {
        ChunkData data=null;var work=CreateData(chunkX,chunkZ,value=>data=value);while(work.MoveNext())yield return work.Current;
        var ground=AddObject(parent,data.Ground,data.Origin,TerrainName,false);yield return null;
        if(collision&&ground!=null){var colliders=AddCollisionParts(ground.transform,data.Ground,data.Origin);while(colliders.MoveNext())yield return colliders.Current;}
        AddObject(parent,data.Water,data.Origin,WaterName,true);
    }
    static Material MaterialFor(Cover kind)
    {
        if(materials.TryGetValue(kind,out var found))return found;
        if(kind==Cover.Water)
        {
            var shader=Resources.Load<Shader>("NeonDestinations/HarborWater");
            if(shader!=null){var waterMaterial=new Material(shader){name="Native mapped water",enableInstancing=true};materials.Add(kind,waterMaterial);return waterMaterial;}
        }
        var baseMaterial=kind==Cover.Pier?NeonLandscapeSurface.Paving:NeonLandscapeSurface.Ground;var material=new Material(baseMaterial){name="Native map "+kind,enableInstancing=true};
        // Cartographic dark greens are UI colours, not physical albedo multipliers.
        // Retain the installed photographed ground PBR instead of darkening it4x.
        Color color=kind==Cover.Water?new Color(.035f,.20f,.24f):kind==Cover.Urban?new Color(.78f,.84f,.72f):kind==Cover.Pier?baseMaterial.color:kind==Cover.Hills?new Color(.72f,.82f,.65f):new Color(.83f,.90f,.77f);
        material.color=color;if(material.HasProperty("_BaseColor"))material.SetColor("_BaseColor",color);materials.Add(kind,material);return material;
    }
    static GameObject AddObject(Transform parent,MeshData data,Vector3 origin,string name,bool isWater)
    {
        if(data.Vertices.Length==0)return null;var mesh=new Mesh{name=name,indexFormat=data.Vertices.Length>65000?IndexFormat.UInt32:IndexFormat.UInt16};mesh.vertices=data.Vertices;mesh.uv=data.UV;mesh.subMeshCount=data.Triangles.Length;
        for(int i=0;i<data.Triangles.Length;i++)mesh.SetTriangles(data.Triangles[i],i);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.position=origin;go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();var mats=new Material[data.Triangles.Length];for(int i=0;i<mats.Length;i++)mats[i]=MaterialFor(isWater?Cover.Water:(Cover)i);renderer.sharedMaterials=mats;
        go.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;return go;
    }
    static void ExtractBoundary(Fill fill)
    {
        var edges=new Dictionary<string,Tuple<int,Edge>>(StringComparer.Ordinal);
        for(int i=0;i+2<fill.Triangles.Length;i+=3)for(int k=0;k<3;k++)
        {
            var a=fill.Triangles[i+k];var b=fill.Triangles[i+(k+1)%3];string ka=Key(a),kb=Key(b),key=StringComparer.Ordinal.Compare(ka,kb)<=0?ka+"|"+kb:kb+"|"+ka;
            if(edges.TryGetValue(key,out var entry))edges[key]=Tuple.Create(entry.Item1+1,entry.Item2);else edges.Add(key,Tuple.Create(1,new Edge(a,b)));
        }
        foreach(var pair in edges)if(pair.Value.Item1==1)fill.Boundary.Add(pair.Value.Item2);else if(pair.Value.Item1!=2)throw new InvalidOperationException("Nonmanifold native fill edge "+fill.Id);
    }
    static string Key(Vector2 p)=>NeonExactRoadLayout.Bits(p.x)+":"+NeonExactRoadLayout.Bits(p.y);
    static float BoundaryDistance(Fill fill,Vector2 p)
    {float best=float.PositiveInfinity;foreach(var edge in fill.Boundary){var d=edge.B-edge.A;float t=d.sqrMagnitude>0?Mathf.Clamp01(Vector2.Dot(p-edge.A,d)/d.sqrMagnitude):0;best=Mathf.Min(best,Vector2.Distance(p,edge.A+d*t));}return best;}
    static bool Contains(Fill fill,Vector2 point)
    {
        if(point.x<fill.Bounds.xMin||point.x>fill.Bounds.xMax||point.y<fill.Bounds.yMin||point.y>fill.Bounds.yMax)return false;var p=new P(point);
        for(int i=0;i+2<fill.Triangles.Length;i+=3){double a=Cross(new P(fill.Triangles[i]),new P(fill.Triangles[i+1]),p),b=Cross(new P(fill.Triangles[i+1]),new P(fill.Triangles[i+2]),p),c=Cross(new P(fill.Triangles[i+2]),new P(fill.Triangles[i]),p);if(a>=0&&b>=0&&c>=0||a<=0&&b<=0&&c<=0)return true;}return false;
    }
    static int Cell(float x)=>Mathf.FloorToInt(x/128);
    static double Cross(P a,P b,P c)=>(b.X-a.X)*(c.Z-a.Z)-(b.Z-a.Z)*(c.X-a.X);
    static double Area(List<P> p){double area=0;for(int i=1;i+1<p.Count;i++)area+=Cross(p[0],p[i],p[i+1]);return area*.5;}
    static List<P> Clean(List<P> p){var r=new List<P>();foreach(var q in p)if(r.Count==0||q.X!=r[r.Count-1].X||q.Z!=r[r.Count-1].Z)r.Add(q);if(r.Count>1&&r[0].X==r[r.Count-1].X&&r[0].Z==r[r.Count-1].Z)r.RemoveAt(r.Count-1);if(r.Count<3||Area(r)==0)r.Clear();return r;}
    static Rect Bounds(List<P> p){if(p.Count==0)return default;double x0=p[0].X,x1=x0,z0=p[0].Z,z1=z0;foreach(var q in p){x0=Math.Min(x0,q.X);x1=Math.Max(x1,q.X);z0=Math.Min(z0,q.Z);z1=Math.Max(z1,q.Z);}return Rect.MinMaxRect((float)x0,(float)z0,(float)x1,(float)z1);}
    static bool Overlap(Rect a,Rect b)=>a.xMin<=b.xMax&&a.xMax>=b.xMin&&a.yMin<=b.yMax&&a.yMax>=b.yMin;
    static Rect Intersect(Rect a,Rect b){float x=Mathf.Max(a.xMin,b.xMin),z=Mathf.Max(a.yMin,b.yMin);return new Rect(x,z,Mathf.Max(0,Mathf.Min(a.xMax,b.xMax)-x),Mathf.Max(0,Mathf.Min(a.yMax,b.yMax)-z));}
    static List<P> Clip(List<P> polygon,Func<P,double> distance)
    {
        var result=new List<P>();if(polygon.Count==0)return result;var previous=polygon[polygon.Count-1];double pd=distance(previous);
        foreach(var current in polygon){double cd=distance(current);if((pd>=0)!=(cd>=0)){double t=pd/(pd-cd);result.Add(new P(previous.X+(current.X-previous.X)*t,previous.Z+(current.Z-previous.Z)*t));}if(cd>=0)result.Add(current);previous=current;pd=cd;}return Clean(result);
    }
    static List<P> ClipRect(List<P> p,Rect b){p=Clip(p,q=>q.X-b.xMin);p=Clip(p,q=>b.xMax-q.X);p=Clip(p,q=>q.Z-b.yMin);return Clip(p,q=>b.yMax-q.Z);}
    static List<List<P>> Difference(List<List<P>> input,List<P> cutter)
    {
        var result=new List<List<P>>();var bounds=Bounds(cutter);foreach(var polygon in input)
        {if(!Overlap(Bounds(polygon),bounds)){result.Add(polygon);continue;}var inside=polygon;for(int i=0;i<cutter.Count&&inside.Count>=3;i++){var a=cutter[i];var b=cutter[(i+1)%cutter.Count];var outside=Clip(inside,p=>-Cross(a,b,p));if(outside.Count>=3)result.Add(outside);inside=Clip(inside,p=>Cross(a,b,p));}}return result;
    }
}
