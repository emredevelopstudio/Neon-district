using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

/// <summary>Owner/station/level-aware civil profiles. A control bake is never
/// activated merely because it exists. Baseline sampling is independent of
/// building generation, adapted terrain and profile evaluation.</summary>
public static class NeonExactRoadProfiles
{
    public const int Format=1,PolicyVersion=1;
    public const string ResourcePath="NeonMap/ExactRoadProfiles";
    public enum TerrainIntent {GroundCut,GroundFill,Tunnel,Deck,UnreviewedDeepCut,UnreviewedHighFill,JunctionIsland}
    [Serializable] public sealed class Policy
    {
        public float stationStep=5f,motorwayGrade=.06f,mainGrade=.08f,minorGrade=.10f,residentialGrade=.10f,serviceGrade=.12f,trackGrade=.10f;
        public float crossfall=.02f,gradeRate=.0025f,crownFadeMetres=20f,flatJunctionMargin=2f,structureReviewDepth=3.5f;
        public int maximumProjectionIterations=1800;
        public float heightResidualTolerance=.001f,gradeResidualTolerance=.00005f,rateResidualTolerance=.00002f;
        public float Grade(NeonMasterPlan.RoadClass kind)
        {
            switch(kind){case NeonMasterPlan.RoadClass.Motorway:return motorwayGrade;case NeonMasterPlan.RoadClass.Main:return mainGrade;case NeonMasterPlan.RoadClass.Minor:return minorGrade;
                case NeonMasterPlan.RoadClass.Residential:return residentialGrade;case NeonMasterPlan.RoadClass.Service:return serviceGrade;case NeonMasterPlan.RoadClass.Track:return trackGrade;default:throw new ArgumentOutOfRangeException(nameof(kind));}
        }
    }
    [Serializable] public sealed class Knot
    {
        public int nativeSegment,node,levelId;
        public double station,t;
        public float x,z,rawCenter,rawLeft,rawRight,height,crownFactor;
        public string junctionId;
        public bool hardAnchor,realized=true;
    }
    [Serializable] public sealed class Line
    {
        public string id,sourceKind,@class;
        public float width,gradeLimit;
        public int levelId;
        public List<Knot> knots=new List<Knot>();
    }
    [Serializable] public sealed class Anchor
    {
        public string id,lineId,source,kind;
        public double station;
        public Vector2 position;
        public float height;
        public int levelId,node;
        public bool hard,confirmed;
    }
    [Serializable] public sealed class Junction
    {
        public string id;
        public Vector2 center;
        public int node,levelId;
        public float height;
        public List<string> lineIds=new List<string>();
    }
    [Serializable] public sealed class LevelCrossing
    {
        public string id,lineA,lineB,decision="unknown",source;
        public double stationAStart,stationAEnd,stationBStart,stationBEnd;
        public Vector2 at;
        public float baselineA,baselineB,controlA,controlB;
        public bool confirmed;
    }
    [Serializable] public sealed class Issue
    {
        public string kind,lineId,detail;
        public double stationStart,stationEnd;
        public Vector2 at;
        public float amount;
    }
    [Serializable] public sealed class Interval
    {
        public string lineId;
        public double start,end;
        public TerrainIntent intent;
        public float maximumCut,maximumFill;
        public bool reviewed;
    }
    [Serializable] public sealed class Bake
    {
        public int format=Format,policyVersion=PolicyVersion;
        public bool accepted=false,isProductionReady=false,geometryChanged=false,constraintsConverged;
        public string mapSha256,parserSha256,additionsSha256,inputFingerprint,profileHash,baselineFingerprint,producerSourceFingerprint,terrainYPolicy,terrainGeometryHash,utc;
        public Policy policy=new Policy();
        public List<Line> lines=new List<Line>();public List<Anchor> anchors=new List<Anchor>();public List<Junction> junctions=new List<Junction>();
        public List<Interval> intervals=new List<Interval>();public List<Issue> issues=new List<Issue>();
        public List<LevelCrossing> levelCrossings=new List<LevelCrossing>();
        public int nodes,edges,rateConstraints,iterations,nativeLines,additionLines;
        public float maximumCut,maximumFill,maximumGradeResidual,maximumRateResidual,maximumAnchorResidual,maximumConeResidual,maximumHeightChange,maximumSolvedGrade,maximumSolvedCrossfall;
    }
    public readonly struct ProfileSample
    {
        public readonly string SourceLineId;
        public readonly double Station,NativeT;
        public readonly int NativeSegment,LevelId;
        public readonly Vector2 PositionXZ,NativeNormal;
        public readonly float Height,Grade,Crossfall;
        public readonly bool Realized;
        internal ProfileSample(string line,double station,int segment,double t,int level,Vector2 position,Vector2 normal,float height,float grade,float crossfall,bool realized)
        {SourceLineId=line;Station=station;NativeSegment=segment;NativeT=t;LevelId=level;PositionXZ=position;NativeNormal=normal;Height=height;Grade=grade;Crossfall=crossfall;Realized=realized;}
    }

    static string publishedHash="baseline:unprepared";
    static bool prepared;
    static Bake active;
    static readonly Dictionary<string,Line> activeLines=new Dictionary<string,Line>(StringComparer.Ordinal);
    static readonly Dictionary<string,NeonExactRoadLayout.Line> nativeLines=new Dictionary<string,NeonExactRoadLayout.Line>(StringComparer.Ordinal);
    static readonly BaselineSampler baseline=new BaselineSampler();
    /// <summary>Cheap and gate-independent. Producer initialization must run
    /// before placement-bake validation. This getter never ensures anything.</summary>
    public static string CurrentProfileHash=>publishedHash;
    public static bool HasAcceptedBake=>active!=null&&active.accepted;
    public static void PrepareAcceptedBake()
    {
        if(prepared)return;prepared=true;
        var layout=NeonExactRoadLayout.Shared;
        var asset=Resources.Load<TextAsset>(ResourcePath);
        if(asset==null){publishedHash="baseline:"+InputFingerprint(layout);return;}
        var bake=JsonUtility.FromJson<Bake>(asset.text);
        if(bake==null||bake.format!=Format||bake.policyVersion!=PolicyVersion||!bake.accepted||!bake.isProductionReady||!bake.constraintsConverged||bake.issues.Count!=0)
            throw new InvalidOperationException("Civil profile resource has not passed production acceptance.");
        foreach(var crossing in bake.levelCrossings)if(!crossing.confirmed||crossing.decision=="unknown")throw new InvalidOperationException("Civil profile has an unconfirmed crossing level.");
        foreach(var span in bake.intervals)if(span.intent==TerrainIntent.UnreviewedDeepCut||span.intent==TerrainIntent.UnreviewedHighFill)throw new InvalidOperationException("Civil profile has an unreviewed cut/fill structure interval.");
        if(bake.inputFingerprint!=InputFingerprint(layout)||bake.profileHash!=ProfileFingerprint(bake))throw new InvalidOperationException("Civil profile input/data fingerprint differs.");
        Publish(bake);
    }
#if UNITY_EDITOR
    public static void UseControlPreview(Bake bake)
    {
        if(bake==null||!bake.constraintsConverged)throw new InvalidOperationException("Only a converged, explicitly chosen control bake can be previewed.");
        if(bake.inputFingerprint!=InputFingerprint(NeonExactRoadLayout.Shared))throw new InvalidOperationException("Control profile XZ sources changed.");
        Publish(bake);
    }
    public static void ClearControlPreview(){active=null;activeLines.Clear();prepared=false;publishedHash="baseline:unprepared";}
#endif
    static void Publish(Bake bake)
    {
        prepared=true;
        activeLines.Clear();foreach(var line in bake.lines)activeLines.Add(line.id,line);
        active=bake;publishedHash=bake.profileHash;
    }
    public static bool TrySampleOwner(string lineId,double station,float lateralMetres,out ProfileSample sample)
    {
        sample=default;if(active==null||!activeLines.TryGetValue(lineId,out var profile)||profile.knots.Count<2)return false;
        var native=FindNative(lineId);if(native==null)return false;
        station=Math.Max(0,Math.Min(native.LengthMetres,station));
        int low=0,high=profile.knots.Count-1;
        while(low+1<high){int m=(low+high)/2;if(profile.knots[m].station<=station)low=m;else high=m;}
        var a=profile.knots[low];var b=profile.knots[high];double length=b.station-a.station,t=length>0?(station-a.station)/length:0;
        int sourceSegment=SegmentAt(native,station);double nativeLength=native.StationAtPoint(sourceSegment+1)-native.StationAtPoint(sourceSegment);
        double nativeT=nativeLength>0?(station-native.StationAtPoint(sourceSegment))/nativeLength:0;
        Vector2 center=Point(native,sourceSegment,nativeT),normal=Vector2.LerpUnclamped(native.NormalsXZ[sourceSegment],native.NormalsXZ[sourceSegment+1],(float)nativeT);
        float factor=(float)(a.crownFactor+(b.crownFactor-a.crownFactor)*t),height=(float)(a.height+(b.height-a.height)*t)-Mathf.Abs(lateralMetres)*active.policy.crossfall*factor;
        var position=center+normal.normalized*lateralMetres;
        sample=new ProfileSample(lineId,station,sourceSegment,nativeT,profile.levelId,position,normal,height,length>0?(float)((b.height-a.height)/length):0,active.policy.crossfall*factor,a.realized&&b.realized);
        return true;
    }
    // Populated by the final owner-triangle surface index, not by nearest-road
    // guesses. Until surface realization is bound, the old ground wrapper stays
    // on the identical baseline rather than silently projecting a different level.
    public static bool TrySampleGround(Vector2 point,out ProfileSample sample){sample=default;return false;}
    static NeonExactRoadLayout.Line FindNative(string id)
    {if(nativeLines.Count==0)foreach(var line in NeonExactRoadLayout.Shared.Lines)nativeLines.Add(line.Id,line);return nativeLines.TryGetValue(id,out var result)?result:null;}
    public static int SegmentAt(NeonExactRoadLayout.Line line,double station)
    {
        int lo=0,hi=line.PointCount-1;while(lo+1<hi){int mid=(lo+hi)/2;if(line.StationAtPoint(mid)<=station)lo=mid;else hi=mid;}return Math.Min(lo,line.PointCount-2);
    }
    public static Vector2 Point(NeonExactRoadLayout.Line line,int segment,double t)
    {
        var a=line.PointsXZ[segment];var b=line.PointsXZ[segment+1];if(t<=0)return a;if(t>=1)return b;
        return new Vector2((float)(a.x+((double)b.x-a.x)*t),(float)(a.y+((double)b.y-a.y)*t));
    }
    public static string AdditionsHash()
    {var asset=Resources.Load<TextAsset>("NeonMap/ExactStreetAdditions");return asset==null?"none":Hash(asset.bytes);}
    public static string InputFingerprint(NeonExactRoadLayout layout)
    {
        var text=new StringBuilder().Append(layout.SourceMapSha256).Append('|').Append(layout.SourceParserSha256).Append('|').Append(AdditionsHash()).Append('|').Append(NeonMapRebuildMode.Enabled?NeonExactMapTerrain.PolicyId:"original-terrain-v1");
        foreach(var line in layout.Lines)
        {
            text.Append('|').Append(line.Id).Append('|').Append(line.SourceKind).Append('|').Append(line.Class);
            Add(text,line.Width);
            for(int i=0;i<line.PointCount;i++){Add(text,line.PointsXZ[i].x);Add(text,line.PointsXZ[i].y);Add(text,line.NormalsXZ[i].x);Add(text,line.NormalsXZ[i].y);}
        }
        if(NeonMapRebuildMode.Enabled)foreach(var reference in NeonMapRoadReferences.Visible)
        {
            text.Append('|').Append(reference.Id);Add(text,reference.RoadWidth);
            for(int i=0;i<reference.Points.Count;i++)foreach(var p in new[]{reference.Points[i],reference.PhysicalLeft[i],reference.PhysicalRight[i]}){Add(text,p.x);Add(text,p.y);Add(text,p.z);}
        }
        return Hash(Encoding.UTF8.GetBytes(text.ToString()));
    }
    public static string ProfileFingerprint(Bake bake)
    {
        // Excludes timestamp, accepted flag and self-hash; includes every source,
        // policy, anchor and solved knot used by physical/navigation realization.
        var text=new StringBuilder().Append(bake.format).Append('|').Append(bake.policyVersion).Append('|').Append(bake.inputFingerprint).Append('|').Append(bake.baselineFingerprint).Append('|').Append(bake.producerSourceFingerprint).Append('|').Append(bake.terrainYPolicy).Append('|').Append(bake.terrainGeometryHash).Append('|').Append(JsonUtility.ToJson(bake.policy));
        foreach(var line in bake.lines)
        {
            text.Append('|').Append(line.id).Append('|').Append(line.levelId);Add(text,line.width);Add(text,line.gradeLimit);
            foreach(var knot in line.knots){text.Append('|').Append(knot.station.ToString("R",CultureInfo.InvariantCulture)).Append('|').Append(knot.nativeSegment).Append('|').Append(knot.t.ToString("R",CultureInfo.InvariantCulture));Add(text,knot.x);Add(text,knot.z);Add(text,knot.height);Add(text,knot.crownFactor);text.Append('|').Append(knot.levelId).Append('|').Append(knot.realized?'1':'0').Append('|').Append(knot.hardAnchor?'1':'0').Append('|').Append(knot.junctionId);}
        }
        foreach(var anchor in bake.anchors){text.Append('|').Append(anchor.id).Append('|').Append(anchor.lineId).Append('|').Append(anchor.station.ToString("R",CultureInfo.InvariantCulture)).Append('|').Append(anchor.levelId).Append('|').Append(anchor.hard?'1':'0');Add(text,anchor.height);}
        foreach(var interval in bake.intervals)text.Append('|').Append(JsonUtility.ToJson(interval));
        foreach(var crossing in bake.levelCrossings)text.Append('|').Append(JsonUtility.ToJson(crossing));
        return Hash(Encoding.UTF8.GetBytes(text.ToString()));
    }
    static void Add(StringBuilder text,float value)=>text.Append('|').Append(NeonExactRoadLayout.Bits(value));
    static string Hash(byte[] bytes){using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}

    /// <summary>Exact copy of the current baseline triangulation/operator order
    /// with memoized ORIGINAL terrain vertices; no snapped query coordinates.</summary>
    public sealed class BaselineSampler
    {
        readonly Dictionary<Vector2Int,float> vertices=new Dictionary<Vector2Int,float>();
        bool modeKnown,exactMode;
        public int VertexCount=>vertices.Count;
        public float Height(Vector2 p)=>NeonMapRebuildMode.Enabled?NeonExactMapTerrain.RoadReferenceHeight(p.x,p.y):Surface(p.x,p.y)+NeonExactRoadWorld.GroundLift;
        float Vertex(float x,float z)
        {
            // Only integral 20m/2m grid vertices enter this cache. Arbitrary
            // caller samples retain their original binary32 coordinates.
            var key=new Vector2Int((int)x,(int)z);
            if(vertices.TryGetValue(key,out float value))return value;
            value=OpenWorldLandscape.GroundHeight(x,z);vertices.Add(key,value);return value;
        }
        float CellHeight(float x,float z,float cx,float cz,bool refined)
        {
            if(refined)
            {
                if(Mathf.Abs(x-cx)<.01f&&!NeonRingSite.RefinesTerrainCell(cx-20,cz))return Mathf.Lerp(Vertex(cx,cz),Vertex(cx,cz+20),(z-cz)/20);
                if(Mathf.Abs(x-cx-20)<.01f&&!NeonRingSite.RefinesTerrainCell(cx+20,cz))return Mathf.Lerp(Vertex(cx+20,cz),Vertex(cx+20,cz+20),(z-cz)/20);
                if(Mathf.Abs(z-cz)<.01f&&!NeonRingSite.RefinesTerrainCell(cx,cz-20))return Mathf.Lerp(Vertex(cx,cz),Vertex(cx+20,cz),(x-cx)/20);
                if(Mathf.Abs(z-cz-20)<.01f&&!NeonRingSite.RefinesTerrainCell(cx,cz+20))return Mathf.Lerp(Vertex(cx,cz+20),Vertex(cx+20,cz+20),(x-cx)/20);
            }
            return Vertex(x,z);
        }
        public float Surface(float x,float z)
        {
            // Existing POI terrain grading follows the exact-mode switch. An
            // audit can toggle that switch in one editor process; never reuse
            // original vertex values from the other authored world state.
            bool mode=NeonExactRoadWorld.Enabled;if(!modeKnown||mode!=exactMode){vertices.Clear();exactMode=mode;modeKnown=true;}
            const float origin=-5000f,coarse=20f;
            float cx=Mathf.Floor((x-origin)/coarse)*coarse+origin,cz=Mathf.Floor((z-origin)/coarse)*coarse+origin;
            bool refined=NeonRingSite.RefinesTerrainCell(cx,cz);float step=refined?2f:coarse;
            float x0=Mathf.Floor((x-origin)/step)*step+origin,z0=Mathf.Floor((z-origin)/step)*step+origin,u=(x-x0)/step,v=(z-z0)/step;
            float h10=CellHeight(x0+step,z0,cx,cz,refined),h01=CellHeight(x0,z0+step,cx,cz,refined);
            if(u+v<=1f)return CellHeight(x0,z0,cx,cz,refined)*(1f-u-v)+h10*u+h01*v;
            return CellHeight(x0+step,z0+step,cx,cz,refined)*(u+v-1f)+h10*(1f-v)+h01*(1f-u);
        }
    }
    public static float SampleBaseline(Vector2 point)=>baseline.Height(point);
}
