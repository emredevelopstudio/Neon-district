#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using System.Security.Cryptography;
using UnityEngine;
using Profiles=NeonExactRoadProfiles;

/// <summary>Deterministic editor/control solver. It never edits native XZ,
/// publishes an active height field, or invokes the live navigation builder.</summary>
public static class NeonExactRoadProfileBuilder
{
    sealed class WorkLine
    {
        public NeonExactRoadLayout.Line Native;public Profiles.Line Output;
        public readonly SortedSet<double> Stations=new SortedSet<double>();
        public readonly List<Flat> Flats=new List<Flat>();public readonly List<Profiles.Knot> Knots=new List<Profiles.Knot>();
        public readonly List<GroundRange> Ground=new List<GroundRange>();
    }
    sealed class GroundRange {public double A,B;public LegacyFace Face;}
    sealed class Flat {public double A,B;public int Junction;public bool Fuse=true;}
    sealed class Contact {public WorkLine A,B;public double A0,A1,B0,B1;public Vector2 Center;public string Id;}
    sealed class Span {public WorkLine Line;public int Segment,Index;public double Start,Length;public Vector2 A,B,NA,NB;public Vector2[] Quad;public Rect Bounds;}
    public sealed class LegacyFace
    {
        public string Id;public Vector3 A,B,C;public bool Deck;
        public Rect Bounds;
        public float Height(Vector2 p)
        {
            double det=((double)B.x-A.x)*((double)C.z-A.z)-((double)B.z-A.z)*((double)C.x-A.x);
            if(det==0)return A.y;
            double u=(((double)p.x-A.x)*((double)C.z-A.z)-((double)p.y-A.z)*((double)C.x-A.x))/det;
            double v=(((double)B.x-A.x)*((double)p.y-A.z)-((double)B.z-A.z)*((double)p.x-A.x))/det;
            return(float)(A.y+u*(B.y-A.y)+v*(C.y-A.y));
        }
        public bool Contains(Vector2 p)=>ContainsTriangle(new Vector2(A.x,A.z),new Vector2(B.x,B.z),new Vector2(C.x,C.z),p);
    }
    sealed class Constraint
    {
        public int A,B=-1,C=-1;public double X=1,Y,Z,Lower,Upper,Correction,Scale=1;public bool Rate,Cone;
        public double Value(double[] h)=>X*h[A]+(B>=0?Y*h[B]:0)+(C>=0?Z*h[C]:0);
        public double Residual(double[] h){double v=Value(h);return Math.Max(0,Math.Max(Lower-v,v-Upper))/Scale;}
        public double Project(double[] h,double[] inverseWeight)
        {
            double norm=X*X*inverseWeight[A]+(B>=0?Y*Y*inverseWeight[B]:0)+(C>=0?Z*Z*inverseWeight[C]:0);
            if(norm==0)return 0;
            double old=Correction,v=Value(h)+old*norm;
            double delta=(Math.Max(Lower,Math.Min(Upper,v))-v)/norm,step=old+delta;
            h[A]+=step*X*inverseWeight[A];if(B>=0)h[B]+=step*Y*inverseWeight[B];if(C>=0)h[C]+=step*Z*inverseWeight[C];Correction=-delta;
            return Math.Abs(step)*Math.Max(Math.Abs(X*inverseWeight[A]),Math.Max(B>=0?Math.Abs(Y*inverseWeight[B]):0,C>=0?Math.Abs(Z*inverseWeight[C]):0));
        }
    }
    sealed class Union
    {
        readonly List<int> parent=new List<int>();public int Add(){int at=parent.Count;parent.Add(at);return at;}
        public int Find(int at){int p=at;while(parent[p]!=p)p=parent[p];while(parent[at]!=at){int next=parent[at];parent[at]=p;at=next;}return p;}
        public void Join(int a,int b){a=Find(a);b=Find(b);if(a==b)return;if(a<b)parent[b]=a;else parent[a]=b;}
    }
    readonly struct Link {public readonly int To;public readonly double Cost;public Link(int to,double cost){To=to;Cost=cost;}}
    sealed class Heap
    {
        readonly List<KeyValuePair<int,double>> data=new List<KeyValuePair<int,double>>();public int Count=>data.Count;
        public void Push(int node,double value)
        {var v=new KeyValuePair<int,double>(node,value);int i=data.Count;data.Add(v);while(i>0){int p=(i-1)/2;if(data[p].Value<value||data[p].Value==value&&data[p].Key<=node)break;data[i]=data[p];i=p;}data[i]=v;}
        public KeyValuePair<int,double> Pop()
        {var result=data[0];var last=data[data.Count-1];data.RemoveAt(data.Count-1);if(data.Count==0)return result;int i=0;while(true){int left=i*2+1;if(left>=data.Count)break;int right=left+1,child=right<data.Count&&(data[right].Value<data[left].Value||data[right].Value==data[left].Value&&data[right].Key<data[left].Key)?right:left;if(last.Value<data[child].Value||last.Value==data[child].Value&&last.Key<=data[child].Key)break;data[i]=data[child];i=child;}data[i]=last;return result;}
    }
    public static Profiles.Bake BuildControl(IReadOnlyList<LegacyFace> legacy,Profiles.Policy policy=null)
    {
        policy=policy??new Profiles.Policy();var layout=NeonExactRoadLayout.Shared;var baseline=new Profiles.BaselineSampler();
        var bake=new Profiles.Bake{policy=policy,mapSha256=layout.SourceMapSha256,parserSha256=layout.SourceParserSha256,additionsSha256=Profiles.AdditionsHash(),inputFingerprint=Profiles.InputFingerprint(layout),utc=DateTime.UtcNow.ToString("o")};
        bake.terrainYPolicy=NeonMapRebuildMode.Enabled?NeonExactMapTerrain.PolicyId:"original-terrain-v1";bake.terrainGeometryHash=NeonMapRebuildMode.Enabled?NeonExactMapTerrain.SourceGeometryHash:"original-terrain-source-pins";
        var lines=new List<WorkLine>();var byId=new Dictionary<string,WorkLine>(StringComparer.Ordinal);var spans=new List<Span>();
        foreach(var native in layout.Lines)
        {
            var line=new WorkLine{Native=native,Output=new Profiles.Line{id=native.Id,sourceKind=native.SourceKind,@class=native.Class.ToString(),width=native.Width,gradeLimit=policy.Grade(native.Class),levelId=Level(native)}};
            lines.Add(line);byId.Add(native.Id,line);bake.lines.Add(line.Output);if(native.SourcePlanIndex>=0)bake.nativeLines++;else bake.additionLines++;
            if(native.SourceKind=="clover")bake.issues.Add(new Profiles.Issue{kind="UnresolvedOriginalCloverPorts",lineId=native.Id,stationStart=0,stationEnd=native.LengthMetres,at=native.PointsXZ[0],detail="Retain the exact original native circle and its physical ribbon. No newly invented ramp curve, connection, vertical level or validated interchange is implied."});
            for(int i=0;i+1<native.PointCount;i++)
            {
                double start=native.StationAtPoint(i),length=native.StationAtPoint(i+1)-start;if(length<=0)continue;
                int steps=Math.Max(1,(int)Math.Ceiling(length/policy.stationStep));for(int k=0;k<=steps;k++)line.Stations.Add(k==0?start:k==steps?native.StationAtPoint(i+1):start+length*k/steps);
                Vector2 a=native.PointsXZ[i],b=native.PointsXZ[i+1],na=native.NormalsXZ[i],nb=native.NormalsXZ[i+1];float half=native.Width*.5f;
                var span=new Span{Line=line,Segment=i,Index=spans.Count,Start=start,Length=length,A=a,B=b,NA=na,NB=nb,Quad=new[]{a+na*half,b+nb*half,b-nb*half,a-na*half}};
                span.Bounds=Bounds(span.Quad);spans.Add(span);
            }
        }
        var contacts=Contacts(spans);int junctionCount=0;
        foreach(var c in contacts)
        {
            if(!ReferenceEquals(c.A,c.B)&&(Protected(c.A.Native)||Protected(c.B.Native)))
            {
                var crossing=new Profiles.LevelCrossing{id="native-crossing:"+c.Id,lineA=c.A.Native.Id,lineB=c.B.Native.Id,stationAStart=c.A0,stationAEnd=c.A1,stationBStart=c.B0,stationBEnd=c.B1,at=c.Center,source="Positive-area native ribbon intersection; no grade/port decision exists.",baselineA=baseline.Height(c.Center),baselineB=baseline.Height(c.Center)};
                bake.levelCrossings.Add(crossing);bake.issues.Add(new Profiles.Issue{kind="UnresolvedCrossingLevel",lineId=c.A.Native.Id,detail=c.B.Native.Id,stationStart=c.A0,stationEnd=c.A1,at=c.Center});continue;
            }
            int id=junctionCount++;AddFlat(c.A,c.A0-policy.flatJunctionMargin,c.A1+policy.flatJunctionMargin,id,policy);AddFlat(c.B,c.B0-policy.flatJunctionMargin,c.B1+policy.flatJunctionMargin,id,policy);
        }
        var core=new[]{new Vector2(-1000,-1000),new Vector2(1000,-1000),new Vector2(1000,1000),new Vector2(-1000,1000)};
        foreach(var span in spans)if(LinePolygonInterval(span.A,span.B,core,out double coreA,out double coreB))AddFlat(span.Line,span.Start+coreA*span.Length,span.Start+coreB*span.Length,junctionCount++,policy);
        // Native bit-identical ORIGINAL controls prove a shared endpoint. No
        // near-point welding is used for derived or nearby source coordinates.
        var controls=new Dictionary<string,List<Tuple<WorkLine,double>>>();
        foreach(var line in lines)for(int i=0;i<line.Native.PointCount;i++)
        {
            var p=line.Native.PointsXZ[i];string key=NeonExactRoadLayout.Bits(p.x)+":"+NeonExactRoadLayout.Bits(p.y);
            if(!controls.TryGetValue(key,out var list))controls.Add(key,list=new List<Tuple<WorkLine,double>>());list.Add(Tuple.Create(line,line.Native.StationAtPoint(i)));
        }
        foreach(var group in controls.Values)
        {
            var distinct=new HashSet<WorkLine>();float radius=0;foreach(var item in group){distinct.Add(item.Item1);radius=Mathf.Max(radius,item.Item1.Native.Width*.5f+policy.flatJunctionMargin);}
            if(distinct.Count<2)continue;
            bool special=false;foreach(var line in distinct)special|=Protected(line.Native);if(special)continue;
            int id=junctionCount++;foreach(var item in group)AddFlat(item.Item1,item.Item2-radius,item.Item2+radius,id,policy);
        }
        foreach(var line in lines)if(line.Native.SourceKind=="round")
        {
            int id=junctionCount++;AddFlat(line,0,line.Native.LengthMetres,id,policy);
            foreach(var other in lines)
            {
                if(ReferenceEquals(other,line)||Protected(other.Native))continue;
                foreach(var round in NeonExactRoundabouts.Definitions)if(round.Line.Id==line.Native.Id)
                    foreach(var span in spans)if(ReferenceEquals(span.Line,other))
                    {
                        // Line/polygon interval: retain the original segment,
                        // adding stations only at its exact boundary crossings.
                        if(LinePolygonInterval(span.A,span.B,round.CenterPolygon,out double t0,out double t1))AddFlat(other,span.Start+t0*span.Length,span.Start+t1*span.Length,id,policy);
                    }
            }
        }
        var legacyIndex=IndexLegacy(legacy);
        foreach(var span in spans)foreach(var face in NearbyLegacy(legacyIndex,span.Bounds))
        {
            var polygon=ClipPolygon(new List<Vector2>(span.Quad),new[]{new Vector2(face.A.x,face.A.z),new Vector2(face.B.x,face.B.z),new Vector2(face.C.x,face.C.z)});
            if(Math.Abs(Area(polygon))<.000001)continue;Range(span,polygon,out double from,out double to);
            if(face.Deck||Protected(span.Line.Native))
            {
                // A measured native track port is the only track/axis hard
                // junction here. It is added explicitly below. Neither nearby
                // clover glyphs nor planar overlap prove a motorway ramp.
                if(span.Line.Native.Class==NeonMasterPlan.RoadClass.Track&&!face.Deck&&face.Id.StartsWith("legacy:ground-rect",StringComparison.Ordinal)&&span.Bounds.Contains(new Vector2(3000,636.2637f))&&face.Bounds.Contains(new Vector2(3000,636.2637f)))continue;
                var at=Profiles.Point(span.Line.Native,span.Segment,((from+to)*.5-span.Start)/span.Length);
                bake.levelCrossings.Add(new Profiles.LevelCrossing{id="legacy-crossing:"+span.Line.Native.Id+"/"+span.Segment+"|"+face.Id,lineA=span.Line.Native.Id,lineB=face.Id,stationAStart=from,stationAEnd=to,at=at,baselineA=baseline.Height(at),baselineB=face.Height(at),source=face.Deck?"Existing deck; preserve its authored level. Native road crossing level is unconfirmed.":"Native controlled-access or track crossing of a legacy ground face; no ramp/port is proven."});
                bake.issues.Add(new Profiles.Issue{kind="UnresolvedCrossingLevel",lineId=span.Line.Native.Id,detail=face.Id,stationStart=from,stationEnd=to,at=at});continue;
            }
            span.Line.Stations.Add(from);span.Line.Stations.Add(to);span.Line.Stations.Add(Math.Max(0,from-policy.flatJunctionMargin));span.Line.Stations.Add(Math.Min(span.Line.Native.LengthMetres,to+policy.flatJunctionMargin));
            var flat=new Flat{A=Math.Max(0,from-policy.flatJunctionMargin),B=Math.Min(span.Line.Native.LengthMetres,to+policy.flatJunctionMargin),Junction=junctionCount++,Fuse=Mathf.Max(face.A.y,Mathf.Max(face.B.y,face.C.y))-Mathf.Min(face.A.y,Mathf.Min(face.B.y,face.C.y))<.00001f};
            span.Line.Flats.Add(flat);span.Line.Stations.Add(Math.Max(0,flat.A-policy.crownFadeMetres));span.Line.Stations.Add(Math.Min(span.Line.Native.LengthMetres,flat.B+policy.crownFadeMetres));
            span.Line.Ground.Add(new GroundRange{A=flat.A,B=flat.B,Face=face});
        }
        // Explicitly measured native-track / legacy-axis port, recomputed on
        // the native segment instead of substituting its rounded report value.
        double trackPortStation=double.NaN;
        if(byId.TryGetValue("map:track:af788974d310/track",out var track)&&!NeonMapRebuildMode.Enabled)
            foreach(var span in spans)if(ReferenceEquals(span.Line,track)&&span.A.x!=span.B.x)
            {
                double t=(3000.0-span.A.x)/((double)span.B.x-span.A.x);if(t<0||t>1)continue;double z=span.A.y+((double)span.B.y-span.A.y)*t;
                if(Math.Abs(z-636.2637)>.05)continue;double station=span.Start+t*span.Length;track.Stations.Add(station);
                trackPortStation=station;AddFlat(track,station-9,station+9,junctionCount++,policy);
            }
        var union=new Union();var raw=new List<double>();var weights=new List<double>();var allKnots=new List<Profiles.Knot>();var baselineText=new StringBuilder();
        foreach(var line in lines)
        {
            foreach(double station in line.Stations)
            {
                int segment=Profiles.SegmentAt(line.Native,station);double length=line.Native.StationAtPoint(segment+1)-line.Native.StationAtPoint(segment),t=length>0?(station-line.Native.StationAtPoint(segment))/length:0;
                var p=Profiles.Point(line.Native,segment,t);var normal=Vector2.LerpUnclamped(line.Native.NormalsXZ[segment],line.Native.NormalsXZ[segment+1],(float)t);float half=line.Native.Width*.5f;
                float distance=float.PositiveInfinity;string jid=null;
                foreach(var f in line.Flats){double d=station<f.A?f.A-station:station>f.B?station-f.B:0;if(d<distance){distance=(float)d;if(d==0)jid="junction:"+f.Junction;}}
                float fade=Mathf.Clamp01(distance/policy.crownFadeMetres);fade=fade*fade*(3f-2f*fade);
                var knot=new Profiles.Knot{nativeSegment=segment,t=t,station=station,x=p.x,z=p.y,rawCenter=baseline.Height(p),rawLeft=baseline.Height(p+normal*half),rawRight=baseline.Height(p-normal*half),height=0,crownFactor=fade,junctionId=jid,node=union.Add(),levelId=line.Output.levelId};
                if(!Protected(line.Native))foreach(var round in NeonExactRoundabouts.Definitions)if(NeonExactRoundabouts.Contains(round.InnerPolygon,p)){knot.realized=false;break;}
                line.Knots.Add(knot);line.Output.knots.Add(knot);allKnots.Add(knot);raw.Add(knot.rawCenter);weights.Add(1);
                baselineText.Append(line.Native.Id).Append('|').Append(station.ToString("R",System.Globalization.CultureInfo.InvariantCulture)).Append('|').Append(NeonExactRoadLayout.Bits(knot.rawCenter)).Append('|').Append(NeonExactRoadLayout.Bits(knot.rawLeft)).Append('|').Append(NeonExactRoadLayout.Bits(knot.rawRight)).Append(';');
            }
            for(int i=0;i<line.Knots.Count;i++)weights[line.Knots[i].node]=Math.Max(.1,((i>0?line.Knots[i].station-line.Knots[i-1].station:0)+(i+1<line.Knots.Count?line.Knots[i+1].station-line.Knots[i].station:0))*.5);
        }
        var shared=new Dictionary<int,int>();
        foreach(var line in lines)foreach(var flat in line.Flats)if(flat.Fuse)foreach(var knot in line.Knots)if(knot.station>=flat.A&&knot.station<=flat.B)
        {if(shared.TryGetValue(flat.Junction,out int first))union.Join(first,knot.node);else shared.Add(flat.Junction,knot.node);}
        foreach(var line in lines)if(line.Native.IsClosed&&line.Knots.Count>1)union.Join(line.Knots[0].node,line.Knots[line.Knots.Count-1].node);
        var rootMap=new Dictionary<int,int>();foreach(var knot in allKnots){int root=union.Find(knot.node);if(!rootMap.ContainsKey(root))rootMap.Add(root,rootMap.Count);}
        int count=rootMap.Count;var target=new double[count];var weight=new double[count];var heights=new double[count];var inverseWeight=new double[count];var hard=new bool[count];var hardY=new double[count];
        foreach(var knot in allKnots){int old=knot.node,node=rootMap[union.Find(old)];target[node]+=raw[old]*weights[old];weight[node]+=weights[old];knot.node=node;}
        for(int i=0;i<count;i++){target[i]/=weight[i];heights[i]=target[i];inverseWeight[i]=1/weight[i];}
        void Pin(Profiles.Knot knot,float height,string id,string kind)
        {
            int node=knot.node;
            if(hard[node])
            {if(Math.Abs(hardY[node]-height)>.0001)bake.issues.Add(new Profiles.Issue{kind="ConflictingHardAnchors",lineId=id,at=new Vector2(knot.x,knot.z),stationStart=knot.station,stationEnd=knot.station,amount=(float)Math.Abs(hardY[node]-height),detail=kind});knot.hardAnchor=true;}
            else {hard[node]=true;hardY[node]=height;heights[node]=height;inverseWeight[node]=0;knot.hardAnchor=true;}
        }
        foreach(var line in lines)foreach(var knot in line.Knots)
        {
            var p=new Vector2(knot.x,knot.z);
            if(Mathf.Abs(p.x)<=1000&&Mathf.Abs(p.y)<=1000)
            {
                Pin(knot,.025f,line.Native.Id,"CityCore");
                bake.anchors.Add(new Profiles.Anchor{id="city-core:"+line.Native.Id+"@"+knot.station.ToString("R",System.Globalization.CultureInfo.InvariantCulture),lineId=line.Native.Id,station=knot.station,position=p,height=.025f,node=knot.node,levelId=knot.levelId,hard=true,confirmed=true,kind="CityCore",source="Hard authored city [-1000,1000]^2 .025m"});
            }
            foreach(var range in line.Ground)if(knot.station>=range.A&&knot.station<=range.B)
            {
                float y=range.Face.Height(p);Pin(knot,y,range.Face.Id,"KnownLegacyGround");
                bake.anchors.Add(new Profiles.Anchor{id=range.Face.Id+"@"+knot.station.ToString("R",System.Globalization.CultureInfo.InvariantCulture),lineId=line.Native.Id,station=knot.station,position=p,height=y,node=knot.node,levelId=knot.levelId,hard=true,confirmed=true,kind="Ground",source=range.Face.Id});
            }
            if(ReferenceEquals(line,track)&&!double.IsNaN(trackPortStation)&&Math.Abs(knot.station-trackPortStation)<=9)
            {
                Pin(knot,.025f,line.Native.Id,"ConfirmedTrackGroundPort");
                bake.anchors.Add(new Profiles.Anchor{id="trackport:legacy-x3000@"+knot.station.ToString("R",System.Globalization.CultureInfo.InvariantCulture),lineId=line.Native.Id,station=knot.station,position=p,height=.025f,node=knot.node,levelId=knot.levelId,hard=true,confirmed=true,kind="TrackGroundPort",source="Measured native/legacy p5a2:axis:v:3000:500.000031:1000 at z636.2637, angle84.66deg"});
            }
        }
        var constraints=new List<Constraint>();var links=new List<Link>[count];var reverse=new List<Link>[count];for(int i=0;i<count;i++){links[i]=new List<Link>();reverse[i]=new List<Link>();}
        foreach(var line in lines)
        {
            for(int i=1;i<line.Knots.Count;i++)
            {
                var a=line.Knots[i-1];var b=line.Knots[i];if(a.node==b.node)continue;
                double length=b.station-a.station,lower=-line.Output.gradeLimit*length,upper=-lower;
                Vector2 pa=new Vector2(a.x,a.z),pb=new Vector2(b.x,b.z),na=Normal(line,a),nb=Normal(line,b);float half=line.Native.Width*.5f;
                double offsetA=-policy.crossfall*half*na.magnitude*a.crownFactor,offsetB=-policy.crossfall*half*nb.magnitude*b.crownFactor;
                double edgeLength=Math.Min(Vector2.Distance(pa+na*half,pb+nb*half),Vector2.Distance(pa-na*half,pb-nb*half));
                lower=Math.Max(lower,-line.Output.gradeLimit*edgeLength-(offsetB-offsetA));upper=Math.Min(upper,line.Output.gradeLimit*edgeLength-(offsetB-offsetA));
                if(lower>upper)bake.issues.Add(new Profiles.Issue{kind="IncompatibleNativeRibbonGrade",lineId=line.Native.Id,stationStart=a.station,stationEnd=b.station,at=pa,amount=(float)(lower-upper),detail="Original miter-edge longitudinal/crown constraints have no common height interval."});
                var edge=new Constraint{A=a.node,B=b.node,X=-1,Y=1,Lower=lower,Upper=upper,Scale=Math.Max(.000001,Math.Min(length,edgeLength))};constraints.Add(edge);
                links[a.node].Add(new Link(b.node,upper));links[b.node].Add(new Link(a.node,-lower));
                reverse[b.node].Add(new Link(a.node,upper));reverse[a.node].Add(new Link(b.node,-lower));
            }
            for(int i=1;i+1<line.Knots.Count;i++)
            {
                var a=line.Knots[i-1];var b=line.Knots[i];var c=line.Knots[i+1];double l=b.station-a.station,r=c.station-b.station;if(l<=0||r<=0)continue;
                var coefficients=new Dictionary<int,double>();void Add(int n,double value){if(!coefficients.ContainsKey(n))coefficients[n]=0;coefficients[n]+=value;}
                Add(a.node,1/l);Add(b.node,-1/l-1/r);Add(c.node,1/r);
                var entries=new List<KeyValuePair<int,double>>();foreach(var p in coefficients)if(p.Value!=0)entries.Add(p);if(entries.Count==0)continue;
                double bound=policy.gradeRate*(l+r)*.5;var rate=new Constraint{A=entries[0].Key,X=entries[0].Value,Lower=-bound,Upper=bound,Rate=true};
                if(entries.Count>1){rate.B=entries[1].Key;rate.Y=entries[1].Value;}if(entries.Count>2){rate.C=entries[2].Key;rate.Z=entries[2].Value;}constraints.Add(rate);bake.rateConstraints++;
            }
        }
        var upperCone=Cones(links,hard,hardY,false);var negativeLower=Cones(reverse,hard,hardY,true);
        for(int i=0;i<count;i++)
        {
            double lower=-negativeLower[i];
            if(lower>upperCone[i]+.0001)bake.issues.Add(new Profiles.Issue{kind="AnchorConeConflict",amount=(float)(lower-upperCone[i]),detail="node="+i});
            if(!hard[i]&&(!double.IsInfinity(lower)||!double.IsInfinity(upperCone[i])))
            {var cone=new Constraint{A=i,X=1,Lower=lower,Upper=upperCone[i],Cone=true};constraints.Add(cone);cone.Project(heights,inverseWeight);}
        }
        for(int iteration=0;iteration<policy.maximumProjectionIterations;iteration++)
        {
            double delta=0;foreach(var constraint in constraints)delta=Math.Max(delta,constraint.Project(heights,inverseWeight));
            bake.iterations=iteration+1;
            if(iteration%20==0||iteration+1==policy.maximumProjectionIterations)
            {
                double edge=0,rate=0,cone=0;foreach(var constraint in constraints){double r=constraint.Residual(heights);if(constraint.Rate)rate=Math.Max(rate,r);else if(constraint.Cone)cone=Math.Max(cone,r);else edge=Math.Max(edge,r);}
                bake.maximumGradeResidual=(float)edge;bake.maximumRateResidual=(float)rate;bake.maximumConeResidual=(float)cone;
                if(edge<=policy.gradeResidualTolerance&&rate<=policy.rateResidualTolerance&&cone<=policy.heightResidualTolerance&&delta<=policy.heightResidualTolerance){bake.constraintsConverged=true;break;}
            }
        }
        foreach(var line in lines)foreach(var knot in line.Knots)
        {
            knot.height=(float)heights[knot.node];Extrema(line,knot,policy,out float cut,out float fill);bake.maximumCut=Mathf.Max(bake.maximumCut,cut);bake.maximumFill=Mathf.Max(bake.maximumFill,fill);bake.maximumHeightChange=Mathf.Max(bake.maximumHeightChange,Mathf.Abs(knot.rawCenter-knot.height));
            if(knot.hardAnchor)bake.maximumAnchorResidual=Mathf.Max(bake.maximumAnchorResidual,Mathf.Abs(knot.height-(float)hardY[knot.node]));
        }
        var junctions=new Dictionary<int,Profiles.Junction>();
        foreach(var line in lines)foreach(var knot in line.Knots)if(knot.junctionId!=null)
        {
            if(!junctions.TryGetValue(knot.node,out var junction))junctions.Add(knot.node,junction=new Profiles.Junction{id="junction-node:"+knot.node,node=knot.node,center=new Vector2(knot.x,knot.z),height=knot.height,levelId=knot.levelId});
            if(!junction.lineIds.Contains(line.Native.Id))junction.lineIds.Add(line.Native.Id);
        }
        foreach(var junction in junctions.Values){junction.lineIds.Sort(StringComparer.Ordinal);bake.junctions.Add(junction);}
        foreach(var crossing in bake.levelCrossings)
        {
            if(byId.TryGetValue(crossing.lineA,out var a))crossing.controlA=At(a,(crossing.stationAStart+crossing.stationAEnd)*.5);
            crossing.controlB=byId.TryGetValue(crossing.lineB,out var b)?At(b,(crossing.stationBStart+crossing.stationBEnd)*.5):crossing.baselineB;
        }
        foreach(var line in lines)for(int i=1;i<line.Knots.Count;i++)
        {
            var a=line.Knots[i-1];var b=line.Knots[i];double ds=b.station-a.station;if(ds<=0)continue;
            bake.maximumSolvedGrade=Mathf.Max(bake.maximumSolvedGrade,(float)(Math.Abs(b.height-a.height)/ds));bake.maximumSolvedCrossfall=Mathf.Max(bake.maximumSolvedCrossfall,policy.crossfall*Mathf.Max(a.crownFactor,b.crownFactor));
        }
        foreach(var line in lines)Intervals(line,bake);
        if(!bake.constraintsConverged)bake.issues.Add(new Profiles.Issue{kind="ProjectionNotConverged",detail="No profile activation. Iterations="+bake.iterations,amount=Mathf.Max(bake.maximumGradeResidual,bake.maximumRateResidual)});
        bake.nodes=count;bake.edges=constraints.Count-bake.rateConstraints;
        using(var hash=SHA256.Create())bake.baselineFingerprint=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(baselineText.ToString()))).Replace("-","").ToLowerInvariant();
        bake.profileHash=Profiles.ProfileFingerprint(bake);return bake;
    }
    static double[] Cones(List<Link>[] edges,bool[] hard,double[] values,bool negate)
    {
        var d=new double[edges.Length];for(int i=0;i<d.Length;i++)d[i]=double.PositiveInfinity;var heap=new Heap();
        for(int i=0;i<hard.Length;i++)if(hard[i]){d[i]=negate?-values[i]:values[i];heap.Push(i,d[i]);}
        while(heap.Count>0){var at=heap.Pop();if(at.Value!=d[at.Key])continue;foreach(var edge in edges[at.Key]){double v=at.Value+edge.Cost;if(v>=d[edge.To])continue;d[edge.To]=v;heap.Push(edge.To,v);}}
        return d;
    }
    static void Intervals(WorkLine line,Profiles.Bake bake)
    {
        Profiles.Interval current=null;
        for(int i=1;i<line.Knots.Count;i++)
        {
            var a=line.Knots[i-1];var b=line.Knots[i];Extrema(line,a,bake.policy,out float cutA,out float fillA);Extrema(line,b,bake.policy,out float cutB,out float fillB);float cut=Mathf.Max(cutA,cutB),fill=Mathf.Max(fillA,fillB);
            var intent=!a.realized&&!b.realized?Profiles.TerrainIntent.JunctionIsland:cut>bake.policy.structureReviewDepth?Profiles.TerrainIntent.UnreviewedDeepCut:fill>bake.policy.structureReviewDepth?Profiles.TerrainIntent.UnreviewedHighFill:cut>=fill?Profiles.TerrainIntent.GroundCut:Profiles.TerrainIntent.GroundFill;
            if(current==null||current.intent!=intent){current=new Profiles.Interval{lineId=line.Native.Id,start=a.station,end=b.station,intent=intent,reviewed=false};bake.intervals.Add(current);}
            current.end=b.station;current.maximumCut=Mathf.Max(current.maximumCut,cut);current.maximumFill=Mathf.Max(current.maximumFill,fill);
        }
        foreach(var interval in bake.intervals)if(interval.lineId==line.Native.Id&&(interval.intent==Profiles.TerrainIntent.UnreviewedDeepCut||interval.intent==Profiles.TerrainIntent.UnreviewedHighFill))
            bake.issues.Add(new Profiles.Issue{kind=interval.intent.ToString(),lineId=line.Native.Id,stationStart=interval.start,stationEnd=interval.end,amount=Mathf.Max(interval.maximumCut,interval.maximumFill),detail="Explicit retaining-wall / portal / deck decision required; no automatic terrain flattening."});
    }
    static bool Protected(NeonExactRoadLayout.Line line)=>line.Class==NeonMasterPlan.RoadClass.Motorway||line.Class==NeonMasterPlan.RoadClass.Track||line.SourceKind=="clover";
    // IDs identify separate unresolved topology domains, not a claim about
    // which road is physically above another road at a candidate crossing.
    static int Level(NeonExactRoadLayout.Line line)=>line.Class==NeonMasterPlan.RoadClass.Motorway?1:line.Class==NeonMasterPlan.RoadClass.Track?2:line.SourceKind=="clover"?3+line.SourcePlanIndex:0;
    static Vector2 Normal(WorkLine line,Profiles.Knot knot)=>Vector2.LerpUnclamped(line.Native.NormalsXZ[knot.nativeSegment],line.Native.NormalsXZ[knot.nativeSegment+1],(float)knot.t);
    static void Extrema(WorkLine line,Profiles.Knot knot,Profiles.Policy policy,out float cut,out float fill)
    {
        float edge=knot.height-policy.crossfall*line.Native.Width*.5f*Normal(line,knot).magnitude*knot.crownFactor;
        cut=Mathf.Max(0,Mathf.Max(knot.rawCenter-knot.height,Mathf.Max(knot.rawLeft-edge,knot.rawRight-edge)));
        fill=Mathf.Max(0,Mathf.Max(knot.height-knot.rawCenter,Mathf.Max(edge-knot.rawLeft,edge-knot.rawRight)));
    }
    static float At(WorkLine line,double station)
    {
        int lo=0,hi=line.Knots.Count-1;while(lo+1<hi){int mid=(lo+hi)/2;if(line.Knots[mid].station<=station)lo=mid;else hi=mid;}var a=line.Knots[lo];var b=line.Knots[hi];double t=b.station>a.station?(station-a.station)/(b.station-a.station):0;return(float)(a.height+(b.height-a.height)*t);
    }
    static void AddFlat(WorkLine line,double a,double b,int junction,Profiles.Policy policy)
    {
        a=Math.Max(0,a);b=Math.Min(line.Native.LengthMetres,b);if(b<a)return;
        line.Flats.Add(new Flat{A=a,B=b,Junction=junction});line.Stations.Add(a);line.Stations.Add(b);line.Stations.Add(Math.Max(0,a-policy.crownFadeMetres));line.Stations.Add(Math.Min(line.Native.LengthMetres,b+policy.crownFadeMetres));
    }
    static List<Contact> Contacts(List<Span> spans)
    {
        var bins=new Dictionary<Vector2Int,List<Span>>();foreach(var span in spans)for(int z=Cell(span.Bounds.yMin);z<=Cell(span.Bounds.yMax);z++)for(int x=Cell(span.Bounds.xMin);x<=Cell(span.Bounds.xMax);x++)
        {var key=new Vector2Int(x,z);if(!bins.TryGetValue(key,out var list))bins.Add(key,list=new List<Span>());list.Add(span);}
        var seen=new HashSet<long>();var result=new List<Contact>();
        foreach(var list in bins.Values)for(int i=0;i<list.Count;i++)for(int j=i+1;j<list.Count;j++)
        {
            var a=list[i];var b=list[j];if(a.Index>b.Index){var temp=a;a=b;b=temp;}long pair=((long)a.Index<<32)|(uint)b.Index;if(!seen.Add(pair))continue;
            if(ReferenceEquals(a.Line,b.Line)&&(Math.Abs(a.Segment-b.Segment)<=1||a.Line.Native.IsClosed&&Math.Abs(a.Segment-b.Segment)==a.Line.Native.PointCount-2))continue;
            if(!a.Bounds.Overlaps(b.Bounds))continue;var p=ClipPolygon(new List<Vector2>(a.Quad),b.Quad);if(Math.Abs(Area(p))<.000001)continue;
            Range(a,p,out double a0,out double a1);Range(b,p,out double b0,out double b1);var center=Vector2.zero;foreach(var q in p)center+=q/p.Count;
            result.Add(new Contact{A=a.Line,B=b.Line,A0=a0,A1=a1,B0=b0,B1=b1,Center=center,Id=a.Line.Native.Id+"/"+a.Segment+"|"+b.Line.Native.Id+"/"+b.Segment});
        }
        result.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id,b.Id));return result;
    }
    static void Range(Span span,List<Vector2> p,out double from,out double to)
    {
        double dx=(double)span.B.x-span.A.x,dz=(double)span.B.y-span.A.y,den=dx*dx+dz*dz;double lo=1,hi=0;
        foreach(var q in p){double t=Math.Max(0,Math.Min(1,((q.x-span.A.x)*dx+(q.y-span.A.y)*dz)/den));lo=Math.Min(lo,t);hi=Math.Max(hi,t);}from=span.Start+span.Length*lo;to=span.Start+span.Length*hi;
    }
    static Dictionary<Vector2Int,List<LegacyFace>> IndexLegacy(IReadOnlyList<LegacyFace> faces)
    {
        var result=new Dictionary<Vector2Int,List<LegacyFace>>();foreach(var face in faces)for(int z=Cell(face.Bounds.yMin);z<=Cell(face.Bounds.yMax);z++)for(int x=Cell(face.Bounds.xMin);x<=Cell(face.Bounds.xMax);x++)
        {var key=new Vector2Int(x,z);if(!result.TryGetValue(key,out var list))result.Add(key,list=new List<LegacyFace>());list.Add(face);}return result;
    }
    static List<LegacyFace> NearbyLegacy(Dictionary<Vector2Int,List<LegacyFace>> index,Rect bounds)
    {
        var result=new List<LegacyFace>();var seen=new HashSet<LegacyFace>();for(int z=Cell(bounds.yMin);z<=Cell(bounds.yMax);z++)for(int x=Cell(bounds.xMin);x<=Cell(bounds.xMax);x++)
            if(index.TryGetValue(new Vector2Int(x,z),out var list))foreach(var face in list)if(seen.Add(face)&&face.Bounds.Overlaps(bounds))result.Add(face);return result;
    }
    static int Cell(float value)=>Mathf.FloorToInt(value/128);
    static Rect Bounds(IReadOnlyList<Vector2> p)
    {if(p.Count==0)return default;var lo=p[0];var hi=lo;foreach(var q in p){lo=Vector2.Min(lo,q);hi=Vector2.Max(hi,q);}return Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);}
    static double Cross(Vector2 a,Vector2 b,Vector2 p)=>((double)b.x-a.x)*((double)p.y-a.y)-((double)b.y-a.y)*((double)p.x-a.x);
    static double Area(IReadOnlyList<Vector2> p){double a=0;for(int i=1;i+1<p.Count;i++)a+=Cross(p[0],p[i],p[i+1]);return a*.5;}
    static bool ContainsTriangle(Vector2 a,Vector2 b,Vector2 c,Vector2 p)
    {double x=Cross(a,b,p),y=Cross(b,c,p),z=Cross(c,a,p);return(x>=0&&y>=0&&z>=0)||(x<=0&&y<=0&&z<=0);}
    static List<Vector2> ClipPolygon(List<Vector2> source,IReadOnlyList<Vector2> cutter)
    {
        double sign=Area(cutter)>=0?1:-1;var input=source;
        for(int edge=0;edge<cutter.Count&&input.Count>0;edge++)
        {
            var a=cutter[edge];var b=cutter[(edge+1)%cutter.Count];var output=new List<Vector2>();var previous=input[input.Count-1];double pd=sign*Cross(a,b,previous);
            foreach(var current in input)
            {double cd=sign*Cross(a,b,current);if((pd>=0)!=(cd>=0)){double t=pd/(pd-cd);output.Add(new Vector2((float)(previous.x+((double)current.x-previous.x)*t),(float)(previous.y+((double)current.y-previous.y)*t)));}if(cd>=0)output.Add(current);previous=current;pd=cd;}input=output;
        }
        return input;
    }
    static bool LinePolygonInterval(Vector2 a,Vector2 b,IReadOnlyList<Vector2> polygon,out double from,out double to)
    {
        from=0;to=1;double sign=Area(polygon)>=0?1:-1;
        for(int i=0;i<polygon.Count;i++)
        {
            var p=polygon[i];var q=polygon[(i+1)%polygon.Count];double d0=sign*Cross(p,q,a),d1=sign*Cross(p,q,b);
            if(d0<0&&d1<0)return false;if(d0>=0&&d1>=0)continue;double t=d0/(d0-d1);if(d0<0)from=Math.Max(from,t);else to=Math.Min(to,t);if(from>to)return false;
        }
        return true;
    }
    public static List<LegacyFace> CollectLegacyFaces()
    {
        var result=new List<LegacyFace>();int index=0;
        void Triangle(string id,Vector3 a,Vector3 b,Vector3 c,bool deck=false)
        {var poly=new[]{new Vector2(a.x,a.z),new Vector2(b.x,b.z),new Vector2(c.x,c.z)};if(Area(poly)==0)return;result.Add(new LegacyFace{Id=id+":"+(index++),A=a,B=b,C=c,Deck=deck,Bounds=Bounds(poly)});}
        void RectFace(string id,Rect r,float y)
        {var a=new Vector3(r.xMin,y,r.yMin);var b=new Vector3(r.xMax,y,r.yMin);var c=new Vector3(r.xMax,y,r.yMax);var d=new Vector3(r.xMin,y,r.yMax);Triangle(id,a,b,c);Triangle(id,a,c,d);}
        void Road(string id,IReadOnlyList<Vector3> points,float width,bool deck=false)
        {
            for(int i=1;i<points.Count;i++)
            {
                var a=points[i-1];var b=points[i];var ra=NeonEuropeanRoadNetwork.Right(points[i]-points[Math.Max(0,i-2)])*width*.5f;var rb=NeonEuropeanRoadNetwork.Right(points[Math.Min(points.Count-1,i+1)]-points[i-1])*width*.5f;
                Triangle(id,a-ra,b-rb,b+rb,deck);Triangle(id,a-ra,b+rb,a+ra,deck);
            }
        }
        if(NeonMapRebuildMode.Enabled)
        {
            var types=new Dictionary<string,NeonMapRoadReferences.ReferenceKind>(StringComparer.Ordinal);foreach(var reference in NeonMapRoadReferences.Visible)types.Add(reference.Id,reference.Kind);
            foreach(var corridor in NeonMapRoadReferences.VisibleCorridors)
            {var p=corridor.WorldCorners;bool deck=types[corridor.ReferenceId]==NeonMapRoadReferences.ReferenceKind.Circuit;Triangle(corridor.Id,p[0],p[1],p[2],deck);Triangle(corridor.Id,p[0],p[2],p[3],deck);}
            return result;
        }
        foreach(var rect in NeonOpenWorldRoads.GetMapRoadSurfaces())RectFace("legacy:ground-rect",rect,NeonOpenWorldRoads.RoadHeight);
        var graph=NeonPhase5A3RoadGraph.Build();foreach(var road in graph.Legacy.Roads)if(road.Origin!=NeonPhase5A2WorldRoadGraph.Source.LegacyAxis)Road(road.Id,road.Centerline,road.Width);
        foreach(var road in graph.Roads)Road(road.Id,road.Centerline,road.Width,road.Layer==NeonPhase5A3RoadGraph.Layer.Motorway||road.Layer==NeonPhase5A3RoadGraph.Layer.Bridge);
        foreach(var road in NeonWorldExpansionPlan.Roads)if(!road.masterPlan)Road(road.id,road.points,road.width);
        foreach(var site in NeonDestinations.All)Road(site.RoadId,new[]{site.RoadStart,site.RoadEnd},site.EntryHalfWidth*2);
        RectFace("destination:Driftkai continuous asphalt",Rect.MinMaxRect(NeonDestinations.Drift.Origin.x-111,NeonDestinations.Drift.Origin.z+18,NeonDestinations.Drift.Origin.x+128,NeonDestinations.Drift.Origin.z+324),NeonDestinations.RoadY);
        return result;
    }
}
#endif
