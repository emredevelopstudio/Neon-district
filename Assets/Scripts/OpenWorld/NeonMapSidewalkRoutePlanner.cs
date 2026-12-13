using System;
using System.Collections.Generic;
using UnityEngine;

// OFFLINE CANDIDATE ONLY. Routes are derived from the actual final sidewalk
// triangle soup, never from the old pilot or nominal uncut road-side widths.
// A subsequent real MeshCollider/CharacterController audit is still required.
public static class NeonMapSidewalkRoutePlanner
{
    public const int PolicyVersion=1;
    public const float Step=2,FootRadius=.42f,MinimumLength=14,MaximumLength=64;
    [Serializable] public sealed class Route
    {
        public string id,lineId,actualSidewalkSha256;
        public int side,chunkX,chunkZ;
        public double stationStart,stationEnd;
        public Vector3[] points;
        public bool actualMeshColliderAudited=false,crossesAsphalt=false;
    }
    [Serializable] public sealed class Result
    {
        public string mapSha256,parserSha256,profileHash,urbanSha256;
        public int nativeLines,actualSidewalkTriangles,attemptedStations,supportedStations,rejectedStations;
        public bool actualMeshColliderPass=false,actualWalkingPass=false,fpsMeasured=false;
        public List<Route> routes=new List<Route>();
    }
    readonly struct P
    {public readonly double X,Z;public P(double x,double z){X=x;Z=z;}public P(Vector2 p){X=p.x;Z=p.y;}}
    sealed class Face
    {public Vector3 A,B,C;public List<P> Polygon;public Rect Bounds;}
    sealed class Chunk
    {
        public int X,Z;public string Hash;
        public readonly Dictionary<Vector2Int,List<Face>> Faces=new Dictionary<Vector2Int,List<Face>>();
        public void Add(Face f)
        {foreach(var key in Cells(f.Bounds)){if(!Faces.TryGetValue(key,out var list))Faces.Add(key,list=new List<Face>());list.Add(f);}}
        public List<Face> Query(Rect rect)
        {
            var result=new List<Face>();var seen=new HashSet<Face>();
            foreach(var key in Cells(rect))if(Faces.TryGetValue(key,out var list))foreach(var f in list)if(Overlap(rect,f.Bounds)&&seen.Add(f))result.Add(f);return result;
        }
    }
    public static Result Create(NeonExactRoadLayout roads,IReadOnlyList<NeonExactRoadWorld.RoadMeshData> actualChunks)
    {
        if(roads==null||actualChunks==null)throw new ArgumentNullException("Actual native layout and final sidewalk surface chunks required");
        var result=new Result{nativeLines=roads.NativeLineCount,mapSha256=roads.SourceMapSha256,parserSha256=roads.SourceParserSha256,
            profileHash=NeonExactRoadProfiles.CurrentProfileHash,urbanSha256=NeonMapUrbanLayout.Shared.BuildingSha256};
        var chunks=new Dictionary<Vector2Int,Chunk>();
        foreach(var data in actualChunks)
        {
            var chunk=new Chunk{X=data.ChunkX,Z=data.ChunkZ};var mesh=data.Sidewalks;
            if(mesh==null||mesh.Vertices==null||mesh.Triangles==null)throw new InvalidOperationException("Missing final sidewalk data");
            var hash=new System.Text.StringBuilder();
            foreach(var p in mesh.Vertices){hash.Append(NeonExactRoadLayout.Bits(p.x)).Append(',').Append(NeonExactRoadLayout.Bits(p.y)).Append(',').Append(NeonExactRoadLayout.Bits(p.z)).Append(';');}
            foreach(int i in mesh.Triangles)hash.Append(i).Append(',');chunk.Hash=NeonMapUrbanLayout.BakeSha256(hash.ToString());
            for(int i=0;i+2<mesh.Triangles.Length;i+=3)
            {
                var a=mesh.Vertices[mesh.Triangles[i]]+data.Origin;var b=mesh.Vertices[mesh.Triangles[i+1]]+data.Origin;var c=mesh.Vertices[mesh.Triangles[i+2]]+data.Origin;
                var normal=Vector3.Cross(b-a,c-a);if(Mathf.Abs(normal.y)<1e-6f||normal.normalized.y<.93f)continue;
                var polygon=new List<P>{new P(a.x,a.z),new P(b.x,b.z),new P(c.x,c.z)};if(Area(polygon)<0)polygon.Reverse();
                chunk.Add(new Face{A=a,B=b,C=c,Polygon=polygon,Bounds=Bounds(polygon)});result.actualSidewalkTriangles++;
            }
            chunks.Add(new Vector2Int(chunk.X,chunk.Z),chunk);
        }
        var lineSegments=new Dictionary<NeonExactRoadLayout.Line,List<NeonExactRoadLayout.Segment>>();foreach(var line in roads.Lines)lineSegments.Add(line,new List<NeonExactRoadLayout.Segment>());foreach(var s in roads.Segments)lineSegments[s.Line].Add(s);
        foreach(var line in roads.Lines)
        {
            if(line.SourcePlanIndex<0||line.Class==NeonMasterPlan.RoadClass.Motorway||line.Class==NeonMasterPlan.RoadClass.Track)continue;
            foreach(int side in new[]{-1,1})
            {
                var run=new List<Vector3>();Chunk runChunk=null;double start=0,lastStation=0;int part=0,segmentIndex=0;var segments=lineSegments[line];
                void Flush()
                {
                    if(run.Count>=2&&Length(run)>=MinimumLength)
                        result.routes.Add(new Route{id="native-sidewalk:"+line.Id+":"+side+":"+part++,lineId=line.Id,side=side,chunkX=runChunk.X,chunkZ=runChunk.Z,
                            actualSidewalkSha256=runChunk.Hash,stationStart=start,stationEnd=lastStation,points=run.ToArray()});
                    run.Clear();runChunk=null;
                }
                for(double station=2;station<line.LengthMetres-2;station+=Step)
                {
                    result.attemptedStations++;while(segmentIndex+1<segments.Count&&station>segments[segmentIndex].StationEnd)segmentIndex++;
                    var s=segments[segmentIndex];bool valid=s.SidewalkWidth>=FootRadius*2+.25f;
                    float t=(float)((station-s.StationStart)/Math.Max(.000001,s.StationEnd-s.StationStart));
                    Vector2 center=Vector2.LerpUnclamped(s.A,s.B,t),normal=Vector2.LerpUnclamped(s.NativeNormalA,s.NativeNormalB,t);
                    Vector2 foot=center+normal*(side*(s.Width*.5f+s.SidewalkWidth*.5f));var cell=NeonWorldStreamer.Cell(new Vector3(foot.x,0,foot.y));
                    valid&=chunks.TryGetValue(cell,out var chunk);float y=0;
                    if(valid)valid=PublicPedestrianSpace(foot);
                    if(valid)valid=Supported(chunk,Disc(foot),foot,out y);
                    var point=new Vector3(foot.x,y+.015f,foot.y);
                    if(valid&&run.Count>0)
                    {
                        var prior=run[run.Count-1];float length=Vector2.Distance(new Vector2(prior.x,prior.z),foot);
                        if(chunk!=runChunk||length>Step*1.5f||Mathf.Abs(point.y-prior.y)>.12f*length){Flush();}
                        else if(!Supported(chunk,Sweep(new Vector2(prior.x,prior.z),foot),foot,out _))valid=false;
                    }
                    if(valid)
                    {
                        if(run.Count==0){start=station;runChunk=chunk;}run.Add(point);lastStation=station;result.supportedStations++;
                        if(Length(run)>=MaximumLength)Flush();
                    }
                    else{result.rejectedStations++;Flush();}
                }
                Flush();
            }
        }
        return result;
    }
    static bool PublicPedestrianSpace(Vector2 p)
    {
        foreach(var rect in NeonExactPoiLayout.ProposedReservations)
            if(p.x>=rect.xMin-FootRadius&&p.x<=rect.xMax+FootRadius&&p.y>=rect.yMin-FootRadius&&p.y<=rect.yMax+FootRadius)return false;
        // Keep every existing functional destination mouth/private lot free.
        // Route candidates never borrow dealer/garage driveway asphalt.
        if(NeonDestinations.Reserves(p.x,p.y,FootRadius))return false;
        return true;
    }
    static float Length(List<Vector3> points){float length=0;for(int i=1;i<points.Count;i++)length+=Vector3.Distance(points[i-1],points[i]);return length;}
    static bool Supported(Chunk chunk,List<P> shape,Vector2 center,out float y)
    {
        y=0;var parts=new List<List<P>>{shape};var faces=chunk.Query(Bounds(shape));bool sample=false;
        foreach(var face in faces)
        {
            if(!sample&&Inside(new P(center),face.Polygon))
            {
                var normal=Vector3.Cross(face.B-face.A,face.C-face.A);if(Mathf.Abs(normal.y)>1e-6f){y=face.A.y-(normal.x*(center.x-face.A.x)+normal.z*(center.y-face.A.z))/normal.y;sample=true;}
            }
            parts=Subtract(parts,face.Polygon);
        }
        double remaining=0;foreach(var p in parts)remaining+=Math.Abs(Area(p));return sample&&remaining<.000001;
    }
    static List<P> Disc(Vector2 center)
    {
        var shape=new List<P>();double radius=FootRadius/Math.Cos(Math.PI/8);
        for(int i=0;i<8;i++){double a=i*Math.PI/4;shape.Add(new P(center.x+Math.Cos(a)*radius,center.y+Math.Sin(a)*radius));}return shape;
    }
    static List<P> Sweep(Vector2 a,Vector2 b)
    {
        var d=(b-a).normalized;var normal=new Vector2(-d.y,d.x)*FootRadius;
        return new List<P>{new P(a-normal),new P(b-normal),new P(b+normal),new P(a+normal)};
    }
    static bool Inside(P p,List<P> polygon){for(int i=0;i<polygon.Count;i++)if(Cross(polygon[i],polygon[(i+1)%polygon.Count],p)<-1e-8)return false;return true;}
    static List<List<P>> Subtract(List<List<P>> input,List<P> cutter)
    {
        var result=new List<List<P>>();
        foreach(var polygon in input)
        {
            var remainder=polygon;
            for(int i=0;i<cutter.Count&&remainder.Count>=3;i++)
            {
                var a=cutter[i];var b=cutter[(i+1)%cutter.Count];var outside=Clip(remainder,p=>-Cross(a,b,p));
                if(outside.Count>=3&&Math.Abs(Area(outside))>1e-9)result.Add(outside);
                remainder=Clip(remainder,p=>Cross(a,b,p));
            }
        }
        return result;
    }
    static List<P> Clip(List<P> input,Func<P,double> distance)
    {
        var result=new List<P>();if(input.Count==0)return result;var a=input[input.Count-1];double da=distance(a);
        foreach(var b in input)
        {
            double db=distance(b);bool ai=da>=-1e-9,bi=db>=-1e-9;
            if(ai!=bi){double t=da/(da-db);result.Add(new P(a.X+(b.X-a.X)*t,a.Z+(b.Z-a.Z)*t));}if(bi)result.Add(b);a=b;da=db;
        }
        return result;
    }
    static double Cross(P a,P b,P c)=>(b.X-a.X)*(c.Z-a.Z)-(b.Z-a.Z)*(c.X-a.X);
    static double Area(List<P> p){double area=0;for(int i=0;i<p.Count;i++){var a=p[i];var b=p[(i+1)%p.Count];area+=a.X*b.Z-a.Z*b.X;}return area*.5;}
    static Rect Bounds(List<P> p)
    {double x0=double.PositiveInfinity,z0=x0,x1=double.NegativeInfinity,z1=x1;foreach(var a in p){x0=Math.Min(x0,a.X);z0=Math.Min(z0,a.Z);x1=Math.Max(x1,a.X);z1=Math.Max(z1,a.Z);}return Rect.MinMaxRect((float)x0,(float)z0,(float)x1,(float)z1);}
    static bool Overlap(Rect a,Rect b)=>a.xMin<=b.xMax&&a.xMax>=b.xMin&&a.yMin<=b.yMax&&a.yMax>=b.yMin;
    static IEnumerable<Vector2Int> Cells(Rect rect)
    {for(int z=Mathf.FloorToInt(rect.yMin/8);z<=Mathf.FloorToInt(rect.yMax/8);z++)for(int x=Mathf.FloorToInt(rect.xMin/8);x<=Mathf.FloorToInt(rect.xMax/8);x++)yield return new Vector2Int(x,z);}
}
