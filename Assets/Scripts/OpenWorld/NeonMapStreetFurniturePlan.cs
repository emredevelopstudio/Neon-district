using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// Positions derive only from native source-line stations and edge normals.
// This class never adds a road, changes a sample or invents a connection.
public static class NeonMapStreetFurniturePlan
{
    public const int PolicyVersion=1;
    public const float MaximumSourceModelRadius=.45f;
    public sealed class Fixture
    {
        public string Id,LineId;public double Station;
        public int Side,ChunkX,ChunkZ;
        public float Yaw,Scale,Range;
        public Vector3 Foot,RoadPoint;
    }
    public sealed class Attempt
    {public string Id,LineId,Rejection;public double Station;public int Side;public Vector2 Foot;}
    public sealed class Junction
    {public string A,B;public Vector2 Center;public float Radius;}
    public sealed class SourceCount
    {public string LineId,Class;public int Candidates,Accepted,Rejected;}
    public sealed class Snapshot
    {
        public string MapSha256,ParserSha256,ProfileHash,UrbanSha256,PlacementSha256;
        public int NativeLines,NativeSegments,Candidates,Accepted,Rejected;
        public IReadOnlyList<Fixture> Fixtures;public IReadOnlyList<Attempt> Attempts;public IReadOnlyList<Junction> Junctions;public IReadOnlyList<SourceCount> Lines;
    }
    static Snapshot snapshot;
    static readonly Dictionary<Vector2Int,List<Fixture>> fixtureBins=new Dictionary<Vector2Int,List<Fixture>>();
    const float BinSize=128;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){snapshot=null;fixtureBins.Clear();}
    public static bool Ready=>snapshot!=null;
    public static Snapshot Prepared=>snapshot;
    public static Snapshot Prepare()
    {
        NeonExactRoadProfiles.PrepareAcceptedBake();NeonExactMapTerrain.Prepare();NeonMapUrbanLayout.Prepare();
        if(snapshot!=null)
        {
            if(snapshot.ProfileHash!=NeonExactRoadProfiles.CurrentProfileHash||snapshot.UrbanSha256!=NeonMapUrbanLayout.Shared.BuildingSha256)throw new InvalidOperationException("Street furniture input changed; fresh source preparation required");return snapshot;
        }
        var roads=NeonExactRoadLayout.Shared;
        var segments=new Dictionary<Vector2Int,List<NeonExactRoadLayout.Segment>>();
        foreach(var s in roads.Segments)if(s.Line.SourcePlanIndex>=0)foreach(var cell in Cells(s.Bounds))
        {if(!segments.TryGetValue(cell,out var list))segments.Add(cell,list=new List<NeonExactRoadLayout.Segment>());list.Add(s);}
        var junctions=BuildJunctions(roads,segments);var junctionBins=new Dictionary<Vector2Int,List<Junction>>();
        foreach(var j in junctions)foreach(var key in Cells(new Rect(j.Center-Vector2.one*(j.Radius+2),Vector2.one*(2*j.Radius+4))))
        {if(!junctionBins.TryGetValue(key,out var list))junctionBins.Add(key,list=new List<Junction>());list.Add(j);}
        var references=new Dictionary<Vector2Int,List<NeonMapRoadReferences.Corridor>>();
        foreach(var r in NeonMapRoadReferences.VisibleCorridors)foreach(var key in Cells(Rect.MinMaxRect(r.BoundsXZ.xMin-4,r.BoundsXZ.yMin-4,r.BoundsXZ.xMax+4,r.BoundsXZ.yMax+4)))
        {if(!references.TryGetValue(key,out var list))references.Add(key,list=new List<NeonMapRoadReferences.Corridor>());list.Add(r);}
        var accepted=new List<Fixture>();var attempts=new List<Attempt>();var counts=new List<SourceCount>();fixtureBins.Clear();
        foreach(var line in roads.Lines)
        {
            if(line.SourcePlanIndex<0)continue;var count=new SourceCount{LineId=line.Id,Class=line.Class.ToString()};counts.Add(count);
            float spacing=Spacing(line.Class),scale=Scale(line.Class);int number=0;
            for(double station=Math.Max(18,spacing*.5);station<=line.LengthMetres-18;station+=spacing,number++)
            {
                int first=(number&1)==0?-1:1,last=line.Class==NeonMasterPlan.RoadClass.Motorway?1:first;
                if(line.Class==NeonMasterPlan.RoadClass.Motorway)first=-1;
                for(int side=first;side<=last;side+=2)
                {
                    var segment=AtStation(roads,line,station);double length=segment.StationEnd-segment.StationStart;float t=length>0?(float)((station-segment.StationStart)/length):0;
                    Vector2 center=Vector2.LerpUnclamped(segment.A,segment.B,t),normal=Vector2.LerpUnclamped(segment.NativeNormalA,segment.NativeNormalB,t),outward=normal.normalized*side;
                    float radius=MaximumSourceModelRadius*scale;
                    Vector2 foot=center+normal*(side*(segment.Width*.5f+segment.SidewalkWidth))+outward*(radius*1.414214f+.85f);
                    var attempt=new Attempt{Id="native-lamp:"+line.Id+":"+number+":"+side,LineId=line.Id,Station=station,Side=side,Foot=foot};attempts.Add(attempt);count.Candidates++;
                    string reason=Reject(roads,foot,center,radius,junctionBins,references);
                    float y=0,roadY=0;
                    if(reason==null)
                    {
                        y=NeonExactMapTerrain.SurfaceHeight(foot.x,foot.y)+.015f;roadY=NeonExactRoadWorld.Height(center);
                        if(Mathf.Abs(y-roadY)>1.2f)reason="ground/deck height needs a separately designed support";
                        float lo=float.PositiveInfinity,hi=float.NegativeInfinity;
                        foreach(var delta in new[]{Vector2.right,Vector2.left,Vector2.up,Vector2.down}){var p=foot+delta*(.15f*scale);float h=NeonExactMapTerrain.SurfaceHeight(p.x,p.y);lo=Mathf.Min(lo,h);hi=Mathf.Max(hi,h);}
                        if(hi-lo>.08f)reason="pole-foot terrain variation";
                    }
                    if(reason!=null){attempt.Rejection=reason;count.Rejected++;continue;}
                    var cell=NeonWorldStreamer.Cell(new Vector3(foot.x,0,foot.y));var fixture=new Fixture{Id=attempt.Id,LineId=line.Id,Station=station,Side=side,Foot=new Vector3(foot.x,y,foot.y),RoadPoint=new Vector3(center.x,roadY,center.y),Scale=scale,Yaw=Mathf.Atan2(-outward.x,-outward.y)*Mathf.Rad2Deg,Range=line.Class==NeonMasterPlan.RoadClass.Motorway?32:25,ChunkX=cell.x,ChunkZ=cell.y};
                    accepted.Add(fixture);var bin=Key(foot);if(!fixtureBins.TryGetValue(bin,out var fixtures))fixtureBins.Add(bin,fixtures=new List<Fixture>());fixtures.Add(fixture);count.Accepted++;
                }
            }
        }
        var digest=new StringBuilder(roads.SourceMapSha256).Append('|').Append(roads.SourceParserSha256).Append('|').Append(PolicyVersion).Append('|').Append(NeonExactRoadProfiles.CurrentProfileHash).Append('|').Append(NeonMapUrbanLayout.Shared.BuildingSha256);
        void Bits(float f)=>digest.Append('|').Append(NeonExactRoadLayout.Bits(f));
        foreach(var f in accepted){digest.Append('|').Append(f.Id);Bits(f.Foot.x);Bits(f.Foot.y);Bits(f.Foot.z);Bits(f.Scale);Bits(f.Yaw);}
        string hash;using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(digest.ToString()))).Replace("-","").ToLowerInvariant();
        return snapshot=new Snapshot{MapSha256=roads.SourceMapSha256,ParserSha256=roads.SourceParserSha256,ProfileHash=NeonExactRoadProfiles.CurrentProfileHash,UrbanSha256=NeonMapUrbanLayout.Shared.BuildingSha256,PlacementSha256=hash,NativeLines=roads.NativeLineCount,NativeSegments=roads.Segments.Count,Candidates=attempts.Count,Accepted=accepted.Count,Rejected=attempts.Count-accepted.Count,Fixtures=accepted.AsReadOnly(),Attempts=attempts.AsReadOnly(),Junctions=junctions.AsReadOnly(),Lines=counts.AsReadOnly()};
    }
    static string Reject(NeonExactRoadLayout roads,Vector2 foot,Vector2 roadCenter,float radius,Dictionary<Vector2Int,List<Junction>> junctions,Dictionary<Vector2Int,List<NeonMapRoadReferences.Corridor>> references)
    {
        var cell=NeonWorldStreamer.Cell(new Vector3(foot.x,0,foot.y));if(!NeonWorldBounds.Playable(foot)||!NeonWorldBounds.StreamsChunk(cell.x,cell.y))return "outside streamed playable land";
        if(!roads.CorridorClear(foot,Vector2.one*(radius*2),0,.6f,out _,true))return "native asphalt/sidewalk clearance";
        if(junctions.TryGetValue(Key(foot),out var nodes))foreach(var node in nodes)if((foot-node.Center).sqrMagnitude<(node.Radius+radius)*(node.Radius+radius))return "actual native ribbon intersection";
        foreach(var island in NeonExactRoundabouts.Definitions)if(PolygonDistance(island.InnerPolygon,foot)<radius+.8f)return "roundabout island";
        foreach(var property in NeonExactPoiLayout.ProposedReservations)if(RectDistance(property,foot)<radius+2)return "functional POI property";
        foreach(var access in new[]{NeonExactPoiLayout.HomeAccessReservation,NeonExactPoiLayout.WorkshopAccessReservation,NeonExactPoiLayout.FontanellesAccessReservation,NeonExactPoiLayout.MeditationAccessReservation})if(RectDistance(access,foot)<radius+2)return "functional POI private mouth";
        if(NeonDestinations.Reserves(foot.x,foot.y,radius+2))return "destination property/private mouth";
        if(NeonMapUrbanLayout.VegetationOccupied(foot,radius+.6f))return "actual native urban building envelope";
        foreach(var mouth in NeonMapUrbanLayout.ValidAccessMouths)if(PolygonDistance(mouth.PolygonXZ,foot)<radius+2)return "certified native parcel vehicle mouth";
        if(references.TryGetValue(Key(foot),out var strips))foreach(var strip in strips)if(PolygonDistance(strip.PolygonXZ,foot)<radius+2)return "visible original circuit/access corridor";
        for(int i=0;i<8;i++){float angle=i*Mathf.PI*.25f;var p=foot+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(radius+.4f);if(NeonExactMapTerrain.CoverAt(p.x,p.y)==NeonExactMapTerrain.Cover.Water)return "mapped water footprint";}
        if(NeonExactMapTerrain.CoverAt(foot.x,foot.y)==NeonExactMapTerrain.Cover.Water)return "mapped water";
        var nearby=new List<Fixture>();Query(foot,22,nearby);foreach(var previous in nearby)if(new Vector2(previous.Foot.x-foot.x,previous.Foot.z-foot.y).sqrMagnitude<22*22)return "duplicate/nearby source fixture";
        return null;
    }
    static List<Junction> BuildJunctions(NeonExactRoadLayout roads,Dictionary<Vector2Int,List<NeonExactRoadLayout.Segment>> index)
    {
        var result=new List<Junction>();var seen=new HashSet<long>();var centers=new HashSet<Vector2Int>();
        foreach(var a in roads.Segments)
        {
            if(a.Line.SourcePlanIndex<0)continue;
            foreach(var key in Cells(a.Bounds))if(index.TryGetValue(key,out var list))foreach(var b in list)
            {
                if(b.Index<=a.Index)continue;long pair=((long)a.Index<<32)|(uint)b.Index;if(!seen.Add(pair))continue;
                if(ReferenceEquals(a.Line,b.Line)){int gap=Mathf.Abs(a.SourceSegmentIndex-b.SourceSegmentIndex);if(gap<=1||a.Line.IsClosed&&gap>=a.Line.PointCount-3)continue;}
                var da=(a.B-a.A).normalized;var db=(b.B-b.A).normalized;if(Mathf.Abs(Vector2.Dot(da,db))>.98f)continue;
                if(!NeonExactBuildingLayout.PolygonsOverlap(Quad(a),Quad(b)))continue;
                Closest(a.A,a.B,b.A,b.B,out var pa,out var pb);Vector2 center=(pa+pb)*.5f;
                var quantized=new Vector2Int(Mathf.RoundToInt(center.x/3),Mathf.RoundToInt(center.y/3));if(!centers.Add(quantized))continue;
                result.Add(new Junction{A=a.Line.Id,B=b.Line.Id,Center=center,Radius=Mathf.Max(14,Mathf.Max(a.Width,b.Width)*.5f+8)});
            }
        }
        return result;
    }
    static Vector2[] Quad(NeonExactRoadLayout.Segment s){float h=s.Width*.5f+s.SidewalkWidth;return new[]{s.A-s.NativeNormalA*h,s.B-s.NativeNormalB*h,s.B+s.NativeNormalB*h,s.A+s.NativeNormalA*h};}
    static void Closest(Vector2 p1,Vector2 q1,Vector2 p2,Vector2 q2,out Vector2 a,out Vector2 b)
    {
        var d1=q1-p1;var d2=q2-p2;var r=p1-p2;float aa=Vector2.Dot(d1,d1),e=Vector2.Dot(d2,d2),f=Vector2.Dot(d2,r),s,t;
        if(aa<=1e-8f){s=0;t=e<=1e-8f?0:Mathf.Clamp01(f/e);}else{float c=Vector2.Dot(d1,r);if(e<=1e-8f){t=0;s=Mathf.Clamp01(-c/aa);}else{float bb=Vector2.Dot(d1,d2),den=aa*e-bb*bb;s=den!=0?Mathf.Clamp01((bb*f-c*e)/den):0;t=(bb*s+f)/e;if(t<0){t=0;s=Mathf.Clamp01(-c/aa);}else if(t>1){t=1;s=Mathf.Clamp01((bb-c)/aa);}}}a=p1+d1*s;b=p2+d2*t;
    }
    static NeonExactRoadLayout.Segment AtStation(NeonExactRoadLayout layout,NeonExactRoadLayout.Line line,double station)
    {foreach(var s in layout.Segments)if(ReferenceEquals(s.Line,line)&&station>=s.StationStart&&station<=s.StationEnd)return s;throw new InvalidOperationException("Native fixture station has no owner segment");}
    static float Spacing(NeonMasterPlan.RoadClass c)=>c==NeonMasterPlan.RoadClass.Motorway?90:c==NeonMasterPlan.RoadClass.Main?60:c==NeonMasterPlan.RoadClass.Minor?65:c==NeonMasterPlan.RoadClass.Track?85:c==NeonMasterPlan.RoadClass.Service?50:45;
    static float Scale(NeonMasterPlan.RoadClass c)=>c==NeonMasterPlan.RoadClass.Motorway?1.8f:c==NeonMasterPlan.RoadClass.Main?1.45f:c==NeonMasterPlan.RoadClass.Track?1.6f:c==NeonMasterPlan.RoadClass.Minor?1.3f:1.2f;
    static Vector2Int Key(Vector2 p)=>new Vector2Int(Mathf.FloorToInt(p.x/BinSize),Mathf.FloorToInt(p.y/BinSize));
    static IEnumerable<Vector2Int> Cells(Rect r){for(int z=Mathf.FloorToInt(r.yMin/BinSize);z<=Mathf.FloorToInt(r.yMax/BinSize);z++)for(int x=Mathf.FloorToInt(r.xMin/BinSize);x<=Mathf.FloorToInt(r.xMax/BinSize);x++)yield return new Vector2Int(x,z);}
    public static void Query(Vector2 center,float radius,List<Fixture> target)
    {foreach(var cell in Cells(new Rect(center-Vector2.one*radius,Vector2.one*(radius*2))))if(fixtureBins.TryGetValue(cell,out var list))foreach(var fixture in list)target.Add(fixture);}
    static float RectDistance(Rect r,Vector2 p){float x=Mathf.Max(r.xMin-p.x,0,p.x-r.xMax),z=Mathf.Max(r.yMin-p.y,0,p.y-r.yMax);return Mathf.Sqrt(x*x+z*z);}
    static float PolygonDistance(Vector2[] polygon,Vector2 p)
    {if(NeonExactRoundabouts.Contains(polygon,p))return 0;float best=float.PositiveInfinity;for(int i=0;i<polygon.Length;i++){var a=polygon[i];var d=polygon[(i+1)%polygon.Length]-a;float t=Mathf.Clamp01(Vector2.Dot(p-a,d)/Mathf.Max(1e-9f,d.sqrMagnitude));best=Mathf.Min(best,(p-a-d*t).magnitude);}return best;}
}
