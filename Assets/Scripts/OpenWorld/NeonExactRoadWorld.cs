using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Common source-preserving polygon union for physical roads and map.
/// Native XZ samples remain unchanged; derived cuts and shared terrain planes
/// realize intersections without stacked asphalt, pavement or junction warps.</summary>
public static partial class NeonExactRoadWorld
{
#if UNITY_EDITOR
    public static bool AuditForce;
#endif
    public static bool Enabled
    {
        get
        {
#if UNITY_EDITOR
            if (AuditForce) return true;
#endif
            return NeonExactRoadActivation.Enabled;
        }
    }
    public const string AsphaltName="Exact map asphalt", PavementName="Exact map sidewalks", MarkingsName="Exact map markings", IslandsName="Exact roundabout islands";
    public const float GroundLift=.225f;
    public static float Height(Vector2 xz)=>NeonExactRoadProfiles.SampleBaseline(xz);
    public static Vector3 Point(Vector2 xz,float lift=0f)=>new Vector3(xz.x,Height(xz)+lift,xz.y);

    public sealed class Piece
    {
        public string Id;
        public NeonMasterPlan.RoadClass Class;
        public Vector2[] Points,Normals;
        public float Width,Sidewalk;
        public float[] SegmentSidewalks;
    }
    static IReadOnlyList<Piece> cachedPieces;
    static Source cachedSource;
    public static IReadOnlyList<Piece> Pieces()
    {
        if(cachedPieces!=null)return cachedPieces;
        var result=new List<Piece>();var layout=NeonExactRoadLayout.Shared;
        var walks=new Dictionary<NeonExactRoadLayout.Line,float[]>();
        foreach(var line in layout.Lines)walks.Add(line,new float[line.PointCount-1]);
        foreach(var s in layout.Segments)walks[s.Line][s.SourceSegmentIndex]=s.SidewalkWidth;
        foreach(var line in layout.Lines)
        {
            var p=new Vector2[line.PointCount];var n=new Vector2[line.PointCount];
            for(int i=0;i<p.Length;i++){p[i]=line.PointsXZ[i];n[i]=line.NormalsXZ[i];}
            result.Add(new Piece{Id=line.Id,Class=line.Class,Points=p,Normals=n,Width=line.Width,SegmentSidewalks=walks[line]});
        }
        return cachedPieces=result.AsReadOnly();
    }
    public static void ResetCache(){cachedPieces=null;cachedSource=null;}
    /// <summary>Refresh certified plot mouth cuts after access repair/rebind.
    /// Does not ensure buildings or alter the native public-road source.</summary>
    public static void RefreshAccessCuts(){if(cachedSource!=null)cachedSource.RefreshAccessCuts();}
    static Source Canonical=>cachedSource??(cachedSource=new Source(Pieces(),true));

    public sealed class SurfaceData {public Vector3[] Vertices;public Vector2[] UV;public int[] Triangles;}
    public sealed class RoadMeshData
    {
        public int ChunkX,ChunkZ,AsphaltPolygonCount,SidewalkPolygonCount,MarkingPolygonCount;
        public Vector3 Origin;
        public SurfaceData Asphalt,Sidewalks,Markings,Islands;
    }
    public static void AppendMapTriangles(List<Vector2> output)
    {
        if(output==null)throw new ArgumentNullException(nameof(output));
        var source=Canonical;
        for(int z=source.MinZ;z<=source.MaxZ;z++)for(int x=source.MinX;x<=source.MaxX;x++)
            foreach(var polygon in source.Chunk(x,z,false).Asphalt)
                for(int i=1;i+1<polygon.Count;i++)
                {
                    var a=polygon[0].Vector;var b=polygon[i].Vector;var c=polygon[i+1].Vector;
                    if(((double)b.x-a.x)*((double)c.y-a.y)-((double)b.y-a.y)*((double)c.x-a.x)==0)continue;
                    output.Add(a);output.Add(b);output.Add(c);
                }
    }
    // A class overlay is a subset of the same final disjoint polygon union.
    // In particular it does not paint over a real roundabout island.
    public static void AppendClassMapTriangles(List<Vector2> output,NeonMasterPlan.RoadClass roadClass)
    {
        if(output==null)throw new ArgumentNullException(nameof(output));
        Canonical.AppendClassMapTriangles(output,roadClass);
    }
    public static RoadMeshData CreateMeshData(int x,int z)=>CreateMeshData(Canonical,x,z);
    /// <summary>Trim a convex private driveway face against the final public
    /// asphalt union, preserving its original XYZ plane by edge interpolation.
    /// Shared access centerline/navigation anchor points are not modified.</summary>
    public static IReadOnlyList<Vector3[]> ClipPrivateAccess(IReadOnlyList<Vector3> polygon)
    {
        if(polygon==null||polygon.Count<3)throw new ArgumentException("A convex private driveway polygon is required.",nameof(polygon));
        var input=new List<V>();foreach(var p in polygon)input.Add(new V{Position=p});
        var parts=new List<List<V>>{input};var bounds=VertexBounds(input);var source=Canonical;
        for(int z=ChunkCoord(bounds.yMin);z<=ChunkCoord(bounds.yMax);z++)for(int x=ChunkCoord(bounds.xMin);x<=ChunkCoord(bounds.xMax);x++)
            foreach(var asphalt in source.Chunk(x,z,false).Asphalt)
            {
                if(!Overlaps(bounds,Bounds(asphalt)))continue;
                parts=DifferenceVertices(parts,asphalt);if(parts.Count==0)break;
            }
        var result=new List<Vector3[]>();
        foreach(var part in parts)
        {
            if(!HasArea3D(part))continue;
            var points=new Vector3[part.Count];for(int i=0;i<points.Length;i++)points[i]=part[i].Position;result.Add(points);
        }
        return result.AsReadOnly();
    }
    /// <summary>Use the same cuts as retained legacy asphalt meshes: exclude
    /// new raw public ribbons and all central islands, retaining the remainder.
    /// This keeps legacy map providers from drawing through a new island.</summary>
    public static IReadOnlyList<Vector2[]> ClipLegacyMapFace(IReadOnlyList<Vector2> polygon)
    {
        if(polygon==null||polygon.Count<3)throw new ArgumentException("A convex legacy map face is required.",nameof(polygon));
        var p=new List<P>();foreach(var point in polygon)p.Add(new P(point));p=Clean(p);
        var parts=new List<List<P>>();if(p.Count>=3)parts.Add(p);
        foreach(var face in Canonical.Asphalt.Query(Bounds(p))){parts=Difference(parts,face.Polygon);if(parts.Count==0)break;}
        foreach(var hole in Canonical.IslandHoles){parts=Difference(parts,hole);if(parts.Count==0)break;}
        var result=new List<Vector2[]>();foreach(var part in parts){var points=new Vector2[part.Count];for(int i=0;i<points.Length;i++)points[i]=part[i].Vector;result.Add(points);}
        return result.AsReadOnly();
    }
    static RoadMeshData CreateMeshData(Source source,int x,int z)
    {
        var g=source.Chunk(x,z,true);var origin=new Vector3(-5000f+x*1000f,0,-5000f+z*1000f);
        return new RoadMeshData{ChunkX=x,ChunkZ=z,Origin=origin,Asphalt=Surface(g.Asphalt,origin,0),
            Sidewalks=Surface(g.Paving,origin,.12f),Markings=Surface(g.Paint,origin,.008f),Islands=Surface(g.Islands,origin,.12f),
            AsphaltPolygonCount=g.Asphalt.Count,SidewalkPolygonCount=g.Paving.Count,MarkingPolygonCount=g.Paint.Count};
    }
    static SurfaceData Surface(List<List<P>> polygons,Vector3 origin,float lift)
    {var batch=new Batch(origin);foreach(var p in polygons)EmitTerrain(batch,p,lift);return batch.Data();}
    public static IEnumerator Build(Transform parent,int x,int z)=>Build(parent,x,z,Pieces());
    public static IEnumerator Build(Transform parent,int x,int z,IReadOnlyList<Piece> pieces)
    {
        if(parent==null)throw new ArgumentNullException(nameof(parent));
        var source=ReferenceEquals(pieces,Pieces())?Canonical:new Source(pieces,false);
        var g=source.Chunk(x,z,true);var origin=new Vector3(-5000f+x*1000f,0,-5000f+z*1000f);
        var root=new GameObject("Exact map roads "+x+","+z);root.transform.SetParent(parent,false);root.transform.position=origin;
        var asphalt=new Batch(origin);var paving=new Batch(origin);var paint=new Batch(origin);var islands=new Batch(origin);int count=0;
        foreach(var p in g.Asphalt){EmitTerrain(asphalt,p,0);if(++count%24==0)yield return "Exact asphalt terrain partitions";}
        foreach(var p in g.Paving){EmitTerrain(paving,p,.12f);if(++count%24==0)yield return "Exact open sidewalk partitions";}
        foreach(var p in g.Paint){EmitTerrain(paint,p,.008f);if(++count%64==0)yield return "Exact junction markings";}
        foreach(var p in g.Islands)EmitTerrain(islands,p,.12f);
        AddObject(root.transform,asphalt.Data(),AsphaltName,NeonRoadSurface.Shared,true);
        AddObject(root.transform,paving.Data(),PavementName,NeonLandscapeSurface.Paving,true);
        AddObject(root.transform,paint.Data(),MarkingsName,NeonRoadSurface.WhitePaint,false);
        AddObject(root.transform,islands.Data(),IslandsName,NeonLandscapeSurface.Paving,true);
        OpenLegacyPavements(parent,source);
        OpenNewPavementsAtLegacyRoads(parent,source);
        if(Application.isPlaying&&NeonMapRebuildMode.Enabled&&ReferenceEquals(pieces,Pieces()))NeonExactRoadEdgeOwner.Register(root.transform,x,z);
    }

    readonly struct P
    {
        public readonly double X,Z;
        public P(double x,double z){X=x;Z=z;}
        public P(Vector2 p){X=p.x;Z=p.y;}
        public Vector2 Vector=>new Vector2((float)X,(float)Z);
    }
    sealed class Face {public int Index,Owner;public List<P> Polygon;public Rect Bounds;}
    sealed class Run {public int Owner,Segment;public Piece Piece;public double Station,Length;public Rect Bounds;}
    sealed class ChunkPolygons
    {
        public readonly List<List<P>> Asphalt=new List<List<P>>(),Paving=new List<List<P>>(),Paint=new List<List<P>>(),Islands=new List<List<P>>();
        public bool Finished;
    }
    sealed class FaceIndex
    {
        public int Count{get;private set;}
        readonly Dictionary<Vector2Int,List<Face>> cells=new Dictionary<Vector2Int,List<Face>>();
        public void Clear(){cells.Clear();Count=0;}
        static int Cell(float v)=>Mathf.FloorToInt(v/128f);
        public void Add(Face f)
        {
            Count++;
            for(int z=Cell(f.Bounds.yMin);z<=Cell(f.Bounds.yMax);z++)for(int x=Cell(f.Bounds.xMin);x<=Cell(f.Bounds.xMax);x++)
            {var k=new Vector2Int(x,z);if(!cells.TryGetValue(k,out var list))cells.Add(k,list=new List<Face>());list.Add(f);}
        }
        public List<Face> Query(Rect b)
        {
            var result=new List<Face>();var seen=new HashSet<int>();
            for(int z=Cell(b.yMin);z<=Cell(b.yMax);z++)for(int x=Cell(b.xMin);x<=Cell(b.xMax);x++)
                if(cells.TryGetValue(new Vector2Int(x,z),out var list))
                    foreach(var f in list)if(seen.Add(f.Index)&&Overlaps(f.Bounds,b))result.Add(f);
            result.Sort((a,c)=>a.Index.CompareTo(c.Index));return result;
        }
    }
    sealed partial class Source
    {
        public readonly FaceIndex Asphalt=new FaceIndex(),Paving=new FaceIndex();
        readonly List<Run> runs=new List<Run>();
        readonly List<List<P>> holes=new List<List<P>>();
        public IReadOnlyList<List<P>> IslandHoles=>holes;
        public readonly List<List<P>> AccessCuts=new List<List<P>>();
        readonly FaceIndex accessIndex=new FaceIndex();
        readonly bool canonical;
        int mouthRevision=-1;bool mouthEnabled,mouthMode;
        static int CurrentMouthRevision=>NeonMapRebuildMode.Enabled?NeonMapUrbanLayout.AccessMouthRevision:NeonExactBuildingLayout.PlotAccessMouthRevision;
        static bool CurrentMouthEnabled=>NeonMapRebuildMode.Enabled?NeonMapUrbanLayout.Ready:NeonExactBuildingLayout.Ready&&NeonExactBuildingLayout.Enabled;
        readonly Dictionary<Vector2Int,ChunkPolygons> chunks=new Dictionary<Vector2Int,ChunkPolygons>();
        public int MinX,MaxX,MinZ,MaxZ;
        int asphaltCount,pavingCount;
        public Source(IReadOnlyList<Piece> pieces,bool canonical)
        {
            this.canonical=canonical;
            if(pieces==null)throw new ArgumentNullException(nameof(pieces));
            var ordered=new List<Piece>();foreach(var p in pieces)ordered.Add(p);
            ordered.Sort((a,b)=>StringComparer.Ordinal.Compare(a?.Id,b?.Id));
            var ids=new HashSet<string>(StringComparer.Ordinal);Rect extent=default;bool first=true;
            if(canonical)foreach(var round in NeonExactRoundabouts.Definitions)
            {var hole=new List<P>();foreach(var p in round.InnerPolygon)hole.Add(new P(p));hole=Clean(hole);if(Area(hole)<0)hole.Reverse();holes.Add(hole);}
            RefreshAccessCuts();
            foreach(var road in ordered)
            {
                if(road==null||string.IsNullOrEmpty(road.Id)||!ids.Add(road.Id)||road.Points==null||road.Normals==null||road.Points.Length<2||road.Normals.Length!=road.Points.Length||road.Width<=0||
                    (road.SegmentSidewalks!=null&&road.SegmentSidewalks.Length!=road.Points.Length-1))
                    throw new InvalidOperationException("Invalid exact road piece.");
                double station=0;
                for(int i=0;i+1<road.Points.Length;i++)
                {
                    var a=road.Points[i];var b=road.Points[i+1];var na=road.Normals[i];var nb=road.Normals[i+1];
                    double dx=(double)b.x-a.x,dz=(double)b.y-a.y,length=Math.Sqrt(dx*dx+dz*dz);if(length==0)continue;
                    float half=road.Width*.5f,walk=road.SegmentSidewalks!=null?road.SegmentSidewalks[i]:road.Sidewalk;
                    var q=Quad(a+na*half,b+nb*half,b-nb*half,a-na*half);
                    var run=new Run{Owner=runs.Count,Piece=road,Segment=i,Station=station,Length=length,Bounds=Bounds(q)};runs.Add(run);
                    AddQuad(Asphalt,q,run.Owner,ref asphaltCount);
                    if(walk>0)foreach(int side in Signs)AddQuad(Paving,Quad(a+na*(half+walk)*side,b+nb*(half+walk)*side,b+nb*half*side,a+na*half*side),run.Owner,ref pavingCount);
                    if(first){extent=run.Bounds;first=false;}else extent=Rect.MinMaxRect(Mathf.Min(extent.xMin,run.Bounds.xMin),Mathf.Min(extent.yMin,run.Bounds.yMin),Mathf.Max(extent.xMax,run.Bounds.xMax),Mathf.Max(extent.yMax,run.Bounds.yMax));
                    station+=length;
                }
            }
            if(canonical&&NeonReferenceWorldRevision.Enabled)AppendReferenceJunctionFlares(ordered,ref extent,ref first);
            MinX=ChunkCoord(extent.xMin);MaxX=ChunkCoord(extent.xMax);MinZ=ChunkCoord(extent.yMin);MaxZ=ChunkCoord(extent.yMax);
        }
        public void RefreshAccessCuts()
        {
            if(!canonical)return;AccessCuts.Clear();accessIndex.Clear();
            void Add(List<P> polygon)
            {polygon=Clean(polygon);if(polygon.Count<3)return;if(Area(polygon)<0)polygon.Reverse();AccessCuts.Add(polygon);accessIndex.Add(new Face{Index=accessIndex.Count,Polygon=polygon,Bounds=Bounds(polygon)});}
            foreach(var access in new[]{NeonExactPoiLayout.HomeAccessReservation,NeonExactPoiLayout.WorkshopAccessReservation,NeonExactPoiLayout.FontanellesAccessReservation,NeonExactPoiLayout.MeditationAccessReservation})
                Add(Quad(new Vector2(access.xMin,access.yMin),new Vector2(access.xMax,access.yMin),new Vector2(access.xMax,access.yMax),new Vector2(access.xMin,access.yMax)));
            foreach(var mouth in NeonMapRebuildMode.Enabled?NeonMapUrbanLayout.ValidAccessMouths:NeonExactBuildingLayout.ValidPlotAccessMouths)
            {var polygon=new List<P>();foreach(var p in mouth.PolygonXZ)polygon.Add(new P(p));Add(polygon);}
            mouthRevision=CurrentMouthRevision;mouthEnabled=CurrentMouthEnabled;mouthMode=NeonMapRebuildMode.Enabled;
            foreach(var chunk in chunks.Values){chunk.Finished=false;chunk.Paving.Clear();chunk.Paint.Clear();}
        }
        public void AppendClassMapTriangles(List<Vector2> output,NeonMasterPlan.RoadClass roadClass)
        {
            for(int z=MinZ;z<=MaxZ;z++)for(int x=MinX;x<=MaxX;x++)
            {
                var bounds=new Rect(-5000f+x*1000f,-5000f+z*1000f,1000,1000);
                foreach(var face in Asphalt.Query(bounds))
                {
                    if(runs[face.Owner].Piece.Class!=roadClass)continue;
                    var polygon=ClipRect(face.Polygon,bounds);if(polygon.Count<3)continue;
                    var parts=new List<List<P>>{polygon};
                    foreach(var earlier in Asphalt.Query(Bounds(polygon)))
                    {if(earlier.Index>=face.Index)break;parts=Difference(parts,earlier.Polygon);if(parts.Count==0)break;}
                    foreach(var p in RemoveIslands(parts))for(int i=1;i+1<p.Count;i++)
                    {output.Add(p[0].Vector);output.Add(p[i].Vector);output.Add(p[i+1].Vector);}
                }
            }
        }
        void EnsureAccessCuts()
        {if(canonical&&(mouthRevision!=CurrentMouthRevision||mouthEnabled!=CurrentMouthEnabled||mouthMode!=NeonMapRebuildMode.Enabled))RefreshAccessCuts();}
        public List<Face> QueryAccess(Rect bounds){EnsureAccessCuts();return accessIndex.Query(bounds);}
        static void AddQuad(FaceIndex index,List<P> q,int owner,ref int count)
        {
            // The same native offsets form both convex halves. Disjoint
            // priority subtraction computes their union, including vertex joins.
            for(int i=1;i+1<q.Count;i++)
            {
                var t=Clean(new List<P>{q[0],q[i],q[i+1]});if(t.Count<3)continue;if(Area(t)<0)t.Reverse();
                index.Add(new Face{Index=count++,Owner=owner,Polygon=t,Bounds=Bounds(t)});
            }
        }
        List<List<P>> RemoveIslands(List<List<P>> parts)
        {foreach(var h in holes){parts=Difference(parts,h);if(parts.Count==0)break;}return parts;}
        List<List<P>> RemoveAccess(List<List<P>> parts)
        {
            if(parts.Count==0)return parts;Rect bounds=Bounds(parts[0]);
            for(int i=1;i<parts.Count;i++){var b=Bounds(parts[i]);bounds=Rect.MinMaxRect(Mathf.Min(bounds.xMin,b.xMin),Mathf.Min(bounds.yMin,b.yMin),Mathf.Max(bounds.xMax,b.xMax),Mathf.Max(bounds.yMax,b.yMax));}
            foreach(var h in QueryAccess(bounds)){parts=Difference(parts,h.Polygon);if(parts.Count==0)break;}return parts;
        }
        public ChunkPolygons Chunk(int x,int z,bool finishing)
        {
            EnsureAccessCuts();
            var key=new Vector2Int(x,z);var bounds=new Rect(-5000f+x*1000f,-5000f+z*1000f,1000,1000);
            if(!chunks.TryGetValue(key,out var g))
            {
                g=new ChunkPolygons();chunks.Add(key,g);
                foreach(var face in Asphalt.Query(bounds))
                {
                    var p=ClipRect(face.Polygon,bounds);if(p.Count<3)continue;
                    var parts=new List<List<P>>{p};
                    foreach(var other in Asphalt.Query(Bounds(p)))
                    {if(other.Index>=face.Index)break;parts=Difference(parts,other.Polygon);if(parts.Count==0)break;}
                    g.Asphalt.AddRange(RemoveIslands(parts));
                }
                foreach(var h in holes){var p=ClipRect(h,bounds);if(p.Count>=3)g.Islands.Add(p);}
            }
            if(!finishing||g.Finished)return g;
            foreach(var face in Paving.Query(bounds))
            {
                var p=ClipRect(face.Polygon,bounds);if(p.Count<3)continue;var parts=new List<List<P>>{p};
                foreach(var a in Asphalt.Query(Bounds(p))){parts=Difference(parts,a.Polygon);if(parts.Count==0)break;}
                foreach(var previous in Paving.Query(Bounds(p)))
                {if(previous.Index>=face.Index||parts.Count==0)break;parts=Difference(parts,previous.Polygon);}
                g.Paving.AddRange(RemoveAccess(RemoveIslands(parts)));
            }
            foreach(var run in runs)
            {
                if(run.Piece.Width<8||!Overlaps(run.Bounds,bounds))continue;var road=run.Piece;int i=run.Segment;
                for(double dash=Math.Floor(run.Station/8)*8;dash<run.Station+run.Length;dash+=8)
                {
                    double from=Math.Max(run.Station,dash),to=Math.Min(run.Station+run.Length,dash+3);if(to<=from)continue;
                    float t0=(float)((from-run.Station)/run.Length),t1=(float)((to-run.Station)/run.Length);
                    var a=Vector2.LerpUnclamped(road.Points[i],road.Points[i+1],t0);var b=Vector2.LerpUnclamped(road.Points[i],road.Points[i+1],t1);
                    var na=Vector2.LerpUnclamped(road.Normals[i],road.Normals[i+1],t0)*.055f;var nb=Vector2.LerpUnclamped(road.Normals[i],road.Normals[i+1],t1)*.055f;
                    var p=ClipRect(Quad(a+na,b+nb,b-nb,a-na),bounds);if(p.Count<3)continue;var parts=new List<List<P>>{p};
                    foreach(var other in Asphalt.Query(Bounds(p)))
                    {if(other.Owner==run.Owner)continue;parts=Difference(parts,other.Polygon);if(parts.Count==0)break;}
                    g.Paint.AddRange(RemoveAccess(RemoveIslands(parts)));
                }
            }
            g.Finished=true;return g;
        }
    }
    static readonly int[] Signs={-1,1};
    static int ChunkCoord(float v)=>Mathf.FloorToInt((v+5000)/1000);
    static List<P> Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d)
    {var p=Clean(new List<P>{new P(a),new P(b),new P(c),new P(d)});if(Area(p)<0)p.Reverse();return p;}
    static double Cross(P a,P b,P p)=>(b.X-a.X)*(p.Z-a.Z)-(b.Z-a.Z)*(p.X-a.X);
    static double Area(List<P> p){double a=0;for(int i=1;i+1<p.Count;i++)a+=Cross(p[0],p[i],p[i+1]);return a*.5;}
    static List<P> Clean(List<P> p)
    {
        var r=new List<P>();foreach(var q in p)if(r.Count==0||r[r.Count-1].X!=q.X||r[r.Count-1].Z!=q.Z)r.Add(q);
        if(r.Count>1&&r[0].X==r[r.Count-1].X&&r[0].Z==r[r.Count-1].Z)r.RemoveAt(r.Count-1);
        if(r.Count<3||Area(r)==0)r.Clear();return r;
    }
    static Rect Bounds(List<P> p)
    {
        double x0=double.PositiveInfinity,z0=x0,x1=double.NegativeInfinity,z1=x1;
        foreach(var q in p){x0=Math.Min(x0,q.X);z0=Math.Min(z0,q.Z);x1=Math.Max(x1,q.X);z1=Math.Max(z1,q.Z);}
        return p.Count==0?default:Rect.MinMaxRect((float)x0,(float)z0,(float)x1,(float)z1);
    }
    static bool Overlaps(Rect a,Rect b)=>a.xMin<=b.xMax&&a.xMax>=b.xMin&&a.yMin<=b.yMax&&a.yMax>=b.yMin;
    static List<P> Clip(List<P> p,Func<P,double> distance)
    {
        var r=new List<P>();if(p.Count==0)return r;var previous=p[p.Count-1];double pd=distance(previous);
        foreach(var current in p)
        {
            double cd=distance(current);
            if((pd>=0)!=(cd>=0)){double t=pd/(pd-cd);r.Add(new P(previous.X+(current.X-previous.X)*t,previous.Z+(current.Z-previous.Z)*t));}
            if(cd>=0)r.Add(current);previous=current;pd=cd;
        }
        return Clean(r);
    }
    static List<P> ClipRect(List<P> p,Rect b)
    {p=Clip(p,q=>q.X-b.xMin);p=Clip(p,q=>b.xMax-q.X);p=Clip(p,q=>q.Z-b.yMin);return Clip(p,q=>b.yMax-q.Z);}
    static List<List<P>> Difference(List<List<P>> input,List<P> cutter)
    {
        var result=new List<List<P>>();var bounds=Bounds(cutter);
        foreach(var p in input)
        {
            if(!Overlaps(Bounds(p),bounds)){result.Add(p);continue;}var remaining=p;
            for(int i=0;i<cutter.Count&&remaining.Count>=3;i++)
            {
                var a=cutter[i];var b=cutter[(i+1)%cutter.Count];
                var outside=Clip(remaining,q=>-Cross(a,b,q));if(outside.Count>=3)result.Add(outside);
                remaining=Clip(remaining,q=>Cross(a,b,q));
            }
        }
        return result;
    }
    sealed class Batch
    {
        readonly List<Vector3> vertices=new List<Vector3>();readonly List<Vector2> uv=new List<Vector2>();readonly List<int> triangles=new List<int>();readonly Vector3 origin;
        public Batch(Vector3 origin){this.origin=origin;}
        public void Triangle(P pa,P pb,P pc,float lift)
        {
            var a=pa.Vector;var b=pb.Vector;var c=pc.Vector;
            double cross=((double)b.x-a.x)*((double)c.y-a.y)-((double)b.y-a.y)*((double)c.x-a.x);
            if(cross==0)return;if(cross>0){var swap=b;b=c;c=swap;}int start=vertices.Count;
            foreach(var p in new[]{a,b,c}){vertices.Add(Point(p,lift)-origin);uv.Add(p/6);}
            triangles.Add(start);triangles.Add(start+1);triangles.Add(start+2);
        }
        public SurfaceData Data()=>new SurfaceData{Vertices=vertices.ToArray(),UV=uv.ToArray(),Triangles=triangles.ToArray()};
    }
    static void EmitTerrain(Batch b,List<P> polygon,float lift)
    {
        if(polygon.Count<3)return;var bounds=Bounds(polygon);
        for(int z=Mathf.FloorToInt(bounds.yMin/20);z<=Mathf.FloorToInt(bounds.yMax/20);z++)
            for(int x=Mathf.FloorToInt(bounds.xMin/20);x<=Mathf.FloorToInt(bounds.xMax/20);x++)
            {
                var coarse=ClipRect(polygon,new Rect(x*20,z*20,20,20));if(coarse.Count<3)continue;
                if(NeonRingSite.RefinesTerrainCell(x*20,z*20))
                {
                    var fine=Bounds(coarse);
                    for(int fz=Math.Max(z*10,Mathf.FloorToInt(fine.yMin/2));fz<=Math.Min(z*10+9,Mathf.FloorToInt(fine.yMax/2));fz++)
                        for(int fx=Math.Max(x*10,Mathf.FloorToInt(fine.xMin/2));fx<=Math.Min(x*10+9,Mathf.FloorToInt(fine.xMax/2));fx++)
                            EmitCell(b,ClipRect(coarse,new Rect(fx*2,fz*2,2,2)),(fx+fz+1)*2,lift);
                }
                else EmitCell(b,coarse,(x+z+1)*20,lift);
            }
    }
    static void EmitCell(Batch b,List<P> p,double diagonal,float lift)
    {
        foreach(int sign in Signs)
        {var half=Clip(p,q=>sign*(q.X+q.Z-diagonal));for(int i=1;i+1<half.Count;i++)b.Triangle(half[0],half[i],half[i+1],lift);}
    }
    static Mesh Mesh(SurfaceData data,string name)
    {
        var mesh=new Mesh{name=name,indexFormat=data.Vertices.Length>65000?IndexFormat.UInt32:IndexFormat.UInt16};
        mesh.vertices=data.Vertices;mesh.uv=data.UV;mesh.triangles=data.Triangles;mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();return mesh;
    }
    static void AddObject(Transform root,SurfaceData data,string name,Material material,bool collider)
    {
        if(data.Triangles.Length==0)return;var mesh=Mesh(data,name);var go=new GameObject(name);go.transform.SetParent(root,false);
        go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;
        if(collider){go.AddComponent<MeshCollider>().sharedMesh=mesh;go.AddComponent<NeonExpansionSurface>().PublicRoad=name==AsphaltName;}
        go.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;
    }

    /// <summary>Only explicitly named pedestrian and existing ground-road meshes are cut.
    /// This never selects a building by material, bounds or proximity.
    /// Call for late City40 overlays as well as each newly streamed root.</summary>
    public static int OpenLegacyPavements(Transform root)=>OpenLegacyPavements(root,Canonical)+OpenNewPavementsAtLegacyRoads(root,Canonical);
    public static int OpenLegacySurfaces(Transform root)=>OpenLegacyPavements(root);
    static int OpenLegacyPavements(Transform root,Source source)
        =>OpenSurfaces(root,source,null);
    public static int OpenNewPavementsAtLegacyRoads(Transform root)=>OpenNewPavementsAtLegacyRoads(root,Canonical);
    static int OpenNewPavementsAtLegacyRoads(Transform root,Source source)
    {
        if(root==null)return 0;
        var filters=new List<MeshFilter>(root.GetComponentsInChildren<MeshFilter>(true));
        filters.Sort((a,b)=>StringComparer.Ordinal.Compare(HierarchyPath(a.transform),HierarchyPath(b.transform)));
        var index=new FaceIndex();
        foreach(var filter in filters)
        {
            if(!filter.gameObject.activeInHierarchy||!LegacyAsphalt(filter.name)||filter.sharedMesh==null||!filter.sharedMesh.isReadable)continue;
            var renderer=filter.GetComponent<Renderer>();bool present=renderer!=null&&renderer.enabled;
            foreach(var collider in filter.GetComponents<Collider>())if(collider.enabled)present=true;
            if(!present)continue;
            var vertices=filter.sharedMesh.vertices;var triangles=filter.sharedMesh.triangles;
            for(int i=0;i+2<triangles.Length;i+=3)
            {
                Vector3 a=filter.transform.TransformPoint(vertices[triangles[i]]),b=filter.transform.TransformPoint(vertices[triangles[i+1]]),c=filter.transform.TransformPoint(vertices[triangles[i+2]]);
                Vector2 middle=new Vector2((a.x+b.x+c.x)/3f,(a.z+b.z+c.z)/3f);
                if(Mathf.Abs((a.y+b.y+c.y)/3f-Height(middle))>.4f)continue;
                var polygon=Clean(new List<P>{new P(a.x,a.z),new P(b.x,b.z),new P(c.x,c.z)});
                if(polygon.Count<3)continue;if(Area(polygon)<0)polygon.Reverse();
                index.Add(new Face{Index=index.Count,Owner=0,Polygon=polygon,Bounds=Bounds(polygon)});
            }
        }
        return index.Count==0?0:OpenSurfaces(root,source,index);
    }
    static string HierarchyPath(Transform t)
    {string p=t.name;for(var parent=t.parent;parent!=null;parent=parent.parent)p=parent.name+"/"+p;return p;}
    static int OpenSurfaces(Transform root,Source source,FaceIndex legacyAsphalt)
    {
        if(root==null)return 0;int changed=0;
        bool newPaving=legacyAsphalt!=null;
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            bool pavement=LegacyPavement(filter.name);
            if((newPaving?filter.name!=PavementName:(!pavement&&!LegacyAsphalt(filter.name)))||filter.sharedMesh==null||!filter.sharedMesh.isReadable||filter.sharedMesh.name.StartsWith("Exact opened:",StringComparison.Ordinal))continue;
            var mesh=filter.sharedMesh;var vertices=mesh.vertices;var normals=mesh.normals;var uv=mesh.uv;var colors=mesh.colors;var tangents=mesh.tangents;
            var output=new List<V>();var submeshes=new List<int[]>();bool cutAny=false;
            for(int sub=0;sub<mesh.subMeshCount;sub++)
            {
                var indices=mesh.GetTriangles(sub);var triangles=new List<int>();
                for(int i=0;i<indices.Length;i+=3)
                {
                    var polygon=new List<V>();
                    for(int k=0;k<3;k++)
                    {
                        int at=indices[i+k];
                        polygon.Add(new V{Position=filter.transform.TransformPoint(vertices[at]),Normal=normals.Length==vertices.Length?normals[at]:Vector3.up,
                            UV=uv.Length==vertices.Length?uv[at]:Vector2.zero,Color=colors.Length==vertices.Length?colors[at]:Color.white,
                            Tangent=tangents.Length==vertices.Length?tangents[at]:new Vector4(1,0,0,1)});
                    }
                    var bounds=VertexBounds(polygon);var parts=new List<List<V>>{polygon};float h=Height(bounds.center);bool near=false;
                    foreach(var v in polygon)if(v.Position.y>=h-.75f&&v.Position.y<=h+1.5f)near=true;
                    if(near)foreach(var face in (newPaving?legacyAsphalt:source.Asphalt).Query(bounds))
                    {
                        var inside=polygon;
                        for(int e=0;e<face.Polygon.Count;e++)
                        {var a=face.Polygon[e];var b=face.Polygon[(e+1)%face.Polygon.Count];inside=ClipVertices(inside,v=>Cross(a,b,new P(v.Position.x,v.Position.z)));}
                        if(inside.Count>=3)cutAny=true;
                        parts=DifferenceVertices(parts,face.Polygon);if(parts.Count==0)break;
                    }
                    if(near&&!newPaving)foreach(var island in source.IslandHoles)
                    {
                        if(!Overlaps(bounds,Bounds(island)))continue;
                        var inside=polygon;
                        for(int e=0;e<island.Count;e++){var a=island[e];var b=island[(e+1)%island.Count];inside=ClipVertices(inside,v=>Cross(a,b,new P(v.Position.x,v.Position.z)));}
                        if(HasArea3D(inside))cutAny=true;
                        parts=DifferenceVertices(parts,island);if(parts.Count==0)break;
                    }
                    if(near&&pavement&&!newPaving)foreach(var cut in source.QueryAccess(bounds))
                    {
                        var access=cut.Polygon;
                        if(!Overlaps(bounds,Bounds(access)))continue;
                        var inside=polygon;
                        for(int e=0;e<access.Count;e++){var a=access[e];var b=access[(e+1)%access.Count];inside=ClipVertices(inside,v=>Cross(a,b,new P(v.Position.x,v.Position.z)));}
                        if(HasArea3D(inside))cutAny=true;
                        parts=DifferenceVertices(parts,access);if(parts.Count==0)break;
                    }
                    foreach(var p in parts)
                    {int first=output.Count;output.AddRange(p);for(int k=1;k+1<p.Count;k++){if(Vector3.Cross(p[k].Position-p[0].Position,p[k+1].Position-p[0].Position).sqrMagnitude==0)continue;triangles.Add(first);triangles.Add(first+k);triangles.Add(first+k+1);}}
                }
                submeshes.Add(triangles.ToArray());
            }
            if(!cutAny)continue;
            var result=new Mesh{name="Exact opened: "+mesh.name,indexFormat=output.Count>65000?IndexFormat.UInt32:IndexFormat.UInt16};
            var vp=new Vector3[output.Count];var vn=new Vector3[output.Count];var vu=new Vector2[output.Count];var vc=new Color[output.Count];var vt=new Vector4[output.Count];
            for(int i=0;i<output.Count;i++){vp[i]=filter.transform.InverseTransformPoint(output[i].Position);vn[i]=output[i].Normal;vu[i]=output[i].UV;vc[i]=output[i].Color;vt[i]=output[i].Tangent;}
            result.vertices=vp;result.normals=vn;result.uv=vu;result.colors=vc;result.tangents=vt;result.subMeshCount=submeshes.Count;
            for(int i=0;i<submeshes.Count;i++)result.SetTriangles(submeshes[i],i);result.RecalculateBounds();filter.sharedMesh=result;
            var colliders=filter.GetComponents<Collider>();MeshCollider target=null;
            foreach(var collider in colliders){if(collider is MeshCollider mc&&target==null)target=mc;else collider.enabled=false;}
            bool hasTriangles=false;foreach(var sub in submeshes)if(sub.Length>0)hasTriangles=true;
            if(colliders.Length>0)
            {
                if(hasTriangles){if(target==null)target=filter.gameObject.AddComponent<MeshCollider>();target.sharedMesh=null;target.sharedMesh=result;target.enabled=true;}
                else if(target!=null){target.enabled=false;target.sharedMesh=null;}
            }
            filter.gameObject.AddComponent<OpenWorldGeneratedMesh>().mesh=result;changed++;
        }
        return changed;
    }
    static bool LegacyPavement(string n)=>n!=PavementName&&n!=IslandsName&&(NeonLandscapeSurface.IsPavement(n)||n=="Right sidewalk"||n=="Left sidewalk"||n=="Left sidewalk south"||n=="Left sidewalk north"||
        n=="City40 Metric jointed sidewalks"||n=="Phase 5A sidewalks"||n=="Phase 5A3 residential sidewalks"||n=="Central avenue footways"||n=="Central avenue curb stones"||n=="Infill footways"||n=="Infill kerbs");
    static bool LegacyAsphalt(string n)=>n!=AsphaltName&&(NeonRoadGrounding.IsGroundRoad(n)||n=="Road"||n=="Original workshop road"||n=="Roads workshop rounded corners"||n=="Workshop block parking surface"||n=="Driftkai continuous asphalt");
    struct V
    {
        public Vector3 Position,Normal;public Vector2 UV;public Color Color;public Vector4 Tangent;
        public static V Lerp(V a,V b,double value)
        {
            float t=(float)value;
            return new V{Position=Vector3.LerpUnclamped(a.Position,b.Position,t),Normal=Vector3.LerpUnclamped(a.Normal,b.Normal,t).normalized,UV=Vector2.LerpUnclamped(a.UV,b.UV,t),
                Color=UnityEngine.Color.LerpUnclamped(a.Color,b.Color,t),Tangent=Vector4.LerpUnclamped(a.Tangent,b.Tangent,t)};
        }
    }
    static Rect VertexBounds(List<V> p)
    {
        float x0=float.PositiveInfinity,z0=x0,x1=float.NegativeInfinity,z1=x1;
        foreach(var v in p){x0=Mathf.Min(x0,v.Position.x);z0=Mathf.Min(z0,v.Position.z);x1=Mathf.Max(x1,v.Position.x);z1=Mathf.Max(z1,v.Position.z);}
        return Rect.MinMaxRect(x0,z0,x1,z1);
    }
    static List<V> ClipVertices(List<V> p,Func<V,double> distance)
    {
        var r=new List<V>();if(p.Count==0)return r;var previous=p[p.Count-1];double pd=distance(previous);
        foreach(var current in p)
        {double cd=distance(current);if((pd>=0)!=(cd>=0))r.Add(V.Lerp(previous,current,pd/(pd-cd)));if(cd>=0)r.Add(current);previous=current;pd=cd;}
        var clean=new List<V>();
        foreach(var v in r)if(clean.Count==0||!SamePosition(clean[clean.Count-1].Position,v.Position))clean.Add(v);
        if(clean.Count>1&&SamePosition(clean[0].Position,clean[clean.Count-1].Position))clean.RemoveAt(clean.Count-1);
        return clean;
    }
    static bool SamePosition(Vector3 a,Vector3 b)=>a.x==b.x&&a.y==b.y&&a.z==b.z;
    static bool HasArea3D(List<V> p)
    {for(int i=1;i+1<p.Count;i++)if(Vector3.Cross(p[i].Position-p[0].Position,p[i+1].Position-p[0].Position).sqrMagnitude>0)return true;return false;}
    static List<List<V>> DifferenceVertices(List<List<V>> input,List<P> cutter)
    {
        var result=new List<List<V>>();
        foreach(var p in input)
        {
            var remaining=p;
            for(int i=0;i<cutter.Count&&remaining.Count>=3;i++)
            {
                var a=cutter[i];var b=cutter[(i+1)%cutter.Count];
                bool strictlyOutside=false;foreach(var v in remaining)if(Cross(a,b,new P(v.Position.x,v.Position.z))<0)strictlyOutside=true;
                var outside=ClipVertices(remaining,v=>-Cross(a,b,new P(v.Position.x,v.Position.z)));if(strictlyOutside&&HasArea3D(outside))result.Add(outside);
                remaining=ClipVertices(remaining,v=>Cross(a,b,new P(v.Position.x,v.Position.z)));
            }
        }
        return result;
    }
}
