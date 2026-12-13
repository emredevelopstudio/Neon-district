using System.Collections.Generic;
using UnityEngine;

public static partial class OpenWorldLandscape
{
    const float JunctionBlend = 25f;
    const float JunctionClipReach = 45f;
    sealed class JunctionRoadArc
    {
        public float[] station;
        public float total;
    }
    static readonly Dictionary<NeonWorldExpansionPlan.Road,JunctionRoadArc> junctionArcs=new Dictionary<NeonWorldExpansionPlan.Road,JunctionRoadArc>();
    static JunctionRoadArc JunctionArc(NeonWorldExpansionPlan.Road road)
    {
        if(junctionArcs.TryGetValue(road,out var arc))return arc;
        arc=new JunctionRoadArc{station=new float[road.points.Length]};
        for(int i=1;i<road.points.Length;i++)arc.station[i]=arc.station[i-1]+new Vector2(road.points[i].x-road.points[i-1].x,road.points[i].z-road.points[i-1].z).magnitude;
        arc.total=arc.station[arc.station.Length-1];junctionArcs.Add(road,arc);return arc;
    }
    static bool JunctionClipEnd(NeonWorldExpansionPlan.Road road,int index,out bool start)
    {
        start=road.portStart&&index==0;var p=road.clips[index];
        if(p.x*p.x+p.y*p.y<.25f||Mathf.Abs(p.z)>100000f)return false;
        float D(Vector3 q)=>p.x*q.x+p.y*q.z-p.z;
        float a=D(road.points[0]),b=D(road.points[road.points.Length-1]);
        bool contactA=a>=-16f&&a<=1f,contactB=b>=-16f&&b<=1f;
        // ApplyJoins tails carry one END plane in clips[0] while both port
        // flags are true. Accept metadata only at an actual contact endpoint.
        if(start&&!contactA&&contactB)start=false;
        else if(!start&&!contactB&&contactA)start=true;
        return start?contactA:contactB;
    }
    static bool JunctionClipApplies(NeonWorldExpansionPlan.Road road,int index,int segment)
    {
        if(!JunctionClipEnd(road,index,out bool start))return false;
        var arc=JunctionArc(road);segment=Mathf.Clamp(segment,1,road.points.Length-1);
        return start?arc.station[segment-1]<=JunctionClipReach:arc.total-arc.station[segment]<=JunctionClipReach;
    }
    public static List<Vector3> ClipExpansionRoadPolygon(NeonWorldExpansionPlan.Road road,int segment,List<Vector3> polygon)
    {
        if(road.masterPlan&&road.clips!=null)
            for(int k=0;k<road.clips.Length;k++)if(JunctionClipApplies(road,k,segment))polygon=ClipPlan(polygon,road.clips[k]);
        return polygon;
    }
    public static bool IsExpansionRoadPointClipped(NeonWorldExpansionPlan.Road road,int segment,Vector3 point,float inset=0f)
    {
        if(road.masterPlan&&road.clips!=null)
            for(int k=0;k<road.clips.Length;k++)if(JunctionClipApplies(road,k,segment))
            {var p=road.clips[k];if(p.x*point.x+p.y*point.z-p.z<inset)return true;}
        return false;
    }
    static readonly Dictionary<NeonWorldExpansionPlan.Road,ExpansionJunctionWarp> junctionWarps =
        new Dictionary<NeonWorldExpansionPlan.Road,ExpansionJunctionWarp>();

    public static ExpansionJunctionWarp CreateExpansionJunctionWarp(NeonWorldExpansionPlan.Road road)
    {
        if(junctionWarps.TryGetValue(road,out var result))return result;
        result=new ExpansionJunctionWarp(road);junctionWarps.Add(road,result);
        result.Prepare();return result;
    }
    public struct ExpansionJunctionSeam
    {
        public Vector3 Original,Point,Normal;
    }
    sealed class JunctionEdge
    {
        public NeonWorldExpansionPlan.Road road;
        public Vector3 a,b;
        public Vector3[] samples;
        public readonly Dictionary<int,Vector3[]> warped=new Dictionary<int,Vector3[]>();
    }
    sealed class JunctionSite
    {
        public Vector3 normal,endpoint;
        public float offset;
        public bool start;
        public float mouthArc;
        public Vector3 pinOrigin,pinNormal;
        public float pinReach;
        public readonly List<JunctionEdge> edges=new List<JunctionEdge>();
        public readonly List<NeonWorldExpansionPlan.Road> targets=new List<NeonWorldExpansionPlan.Road>();
        public readonly List<Vector3[]> mouth=new List<Vector3[]>();
        public readonly Dictionary<int,List<Vector3>> referenceKnots=new Dictionary<int,List<Vector3>>();
        public float Distance(Vector3 p)=>normal.x*p.x+normal.z*p.z-offset;
    }

    // Pure road-data adapter shared by asphalt, paint, physical roadside edges,
    // GPS lanes and editor acceptance. No scene/Physics query occurs here.
    public sealed class ExpansionJunctionWarp
    {
        readonly NeonWorldExpansionPlan.Road road;
        readonly List<JunctionSite> sites=new List<JunctionSite>();
        readonly Dictionary<Vector2,float> sourceStations=new Dictionary<Vector2,float>();
        readonly Dictionary<long,List<Vector3>> surfaceTriangles=new Dictionary<long,List<Vector3>>();
        internal ExpansionJunctionWarp(NeonWorldExpansionPlan.Road value){road=value;}
        public int Count=>sites.Count;
        public int RetainedCount
        {
            get
            {
                int count=0;
                foreach(var site in sites)foreach(var target in site.targets)if(!target.masterPlan){count++;break;}
                return count;
            }
        }
        public bool Affects(Vector3 point)
        {
            if(sites.Count==0)return false;
            float station=SourceStation(point),total=JunctionArc(road).total;
            foreach(var site in sites)if((site.start?station:total-station)<site.mouthArc+JunctionBlend)return true;
            return false;
        }
        internal bool IsFixedBoundary(Vector3 point)
        {
            for(int end=0;end<2;end++)
            {
                int i=end==0?0:road.points.Length-1,j=end==0?1:road.points.Length-2;
                Vector3 tangent=road.points[j]-road.points[i];tangent.y=0f;tangent.Normalize();
                if(new Vector2(point.x-road.points[i].x,point.z-road.points[i].z).magnitude<road.width*2f+5f&&
                    Mathf.Abs(Vector3.Dot(point-road.points[i],tangent))<.003f)return true;
            }
            if(!Affects(point))return false;
            foreach(var site in sites)
                if(NearestEdge(site,point,0,out var edge)&&new Vector2(point.x-edge.x,point.z-edge.z).sqrMagnitude<.000009f)return true;
            return false;
        }
        float SourceStation(Vector3 point)
        {
            var key=new Vector2(point.x,point.z);if(sourceStations.TryGetValue(key,out float result))return result;
            var arc=JunctionArc(road);float best=float.PositiveInfinity;result=0f;
            for(int i=1;i<road.points.Length;i++)
            {
                Vector3 a=road.points[i-1],d=road.points[i]-a;
                float t=Mathf.Clamp01(((point.x-a.x)*d.x+(point.z-a.z)*d.z)/Mathf.Max(.000001f,d.x*d.x+d.z*d.z));
                float x=a.x+d.x*t-point.x,z=a.z+d.z*t-point.z,e=x*x+z*z;
                if(e<best){best=e;result=Mathf.Lerp(arc.station[i-1],arc.station[i],t);}
            }
            sourceStations.Add(key,result);return result;
        }
        internal List<Vector3> Boundary(List<Vector3> polygon,float lift,int depth=0)
        {
            var result=new List<Vector3>();
            for(int i=0;i<polygon.Count;i++)
            {
                Vector3 a=polygon[i],b=polygon[(i+1)%polygon.Count];float spacing=1f;
                JunctionSite clipSite=null;
                foreach(var site in sites)
                    if(Mathf.Abs(site.Distance(a))<.003f&&Mathf.Abs(site.Distance(b))<.003f){spacing=.25f;clipSite=site;break;}
                int count=Mathf.Max(1,Mathf.CeilToInt((Vector3.Distance(a,b)-.001f)/spacing));
                var fractions=new List<float>();for(int k=0;k<count;k++)fractions.Add(k/(float)count);
                if(clipSite!=null)
                {
                    Vector3 d=b-a;float lengthSquared=d.x*d.x+d.z*d.z;
                    foreach(var knot in ReferenceKnots(clipSite,depth))
                    {
                        float t=((knot.x-a.x)*d.x+(knot.z-a.z)*d.z)/Mathf.Max(.000001f,lengthSquared);
                        if(t<=.00001f||t>=.99999f)continue;
                        Vector3 p=Vector3.Lerp(a,b,t);
                        if(new Vector2(p.x-knot.x,p.z-knot.z).sqrMagnitude<.0001f)fractions.Add(t);
                    }
                }
                fractions.Sort();float previous=-1f;
                foreach(float t in fractions)
                    if(t-previous>.00001f){result.Add(WarpDepth(Vector3.Lerp(a,b,t),lift,depth));previous=t;}
            }
            return result;
        }
        public IEnumerable<NeonWorldExpansionPlan.Road> TargetRoads
        {
            get
            {
                var seen=new HashSet<NeonWorldExpansionPlan.Road>();
                foreach(var site in sites)foreach(var target in site.targets)if(seen.Add(target))yield return target;
            }
        }
        internal void Prepare()
        {
            if(!road.masterPlan||road.clips==null||road.points==null||road.points.Length<2)return;
            for(int clipIndex=0;clipIndex<road.clips.Length;clipIndex++)
            {
                var plane=road.clips[clipIndex];
                if(!JunctionClipEnd(road,clipIndex,out bool startEnd))continue;
                Vector3 normal=new Vector3(plane.x,0f,plane.y);float size=normal.magnitude;
                if(size<.5f||Mathf.Abs(plane.z)>100000f)continue;
                normal/=size;
                var site=new JunctionSite{normal=normal,offset=plane.z/size,start=startEnd};
                Vector3 start=road.points[0],end=road.points[road.points.Length-1];
                site.endpoint=startEnd?start:end;
                if(site.Distance(site.endpoint)>1f)continue;
                var candidates=new List<NeonWorldExpansionPlan.Road>();
                int cx=Mathf.Clamp(Mathf.FloorToInt((site.endpoint.x+5000f)/1000f),0,9);
                int cz=Mathf.Clamp(Mathf.FloorToInt((site.endpoint.z+5000f)/1000f),0,9);
                NeonWorldExpansionPlan.Road best=null;float score=float.PositiveInfinity;Vector3 bestTangent=Vector3.zero;
                for(int z=Mathf.Max(0,cz-1);z<=Mathf.Min(9,cz+1);z++)
                    for(int x=Mathf.Max(0,cx-1);x<=Mathf.Min(9,cx+1);x++)
                        foreach(var target in NeonWorldExpansionPlan.ForCell(x,z).roads)
                        {
                            if(ReferenceEquals(target,road)||target.points==null||target.points.Length<2||
                                NeonWorldExpansionPlan.Distance(target.bounds,site.endpoint.x,site.endpoint.z)>.1f)continue;
                            if(!NearestCenter(target,site.endpoint,out var at,out var tangent,out float error)||error>.08f||Mathf.Abs(at.y-site.endpoint.y)>.08f)continue;
                            float alignment=Mathf.Abs(Vector3.Dot(tangent,normal));
                            if(alignment>.40f)continue;
                            float offsetError=Mathf.Abs(site.Distance(at)+target.width*.5f);
                            if(offsetError>.20f)continue;
                            candidates.Add(target);
                            float s=error+Mathf.Abs(at.y-site.endpoint.y)*2f+alignment*.02f+offsetError;
                            if(s<score){score=s;best=target;bestTangent=tangent;}
                        }
                if(best==null)continue; // unchanged straight kilometre axis
                foreach(var target in candidates)
                {
                    NearestCenter(target,site.endpoint,out _,out var tangent,out _);
                    if(Mathf.Abs(target.width-best.width)>.05f||Mathf.Abs(Vector3.Dot(tangent,bestTangent))<.92f)continue;
                    site.targets.Add(target);
                    for(int i=1;i<target.points.Length;i++)
                    {
                        Vector3 a=target.points[i-1],b=target.points[i];
                        if(SegmentDistance(site.endpoint,a,b)>60f)continue;
                        Vector3 ra=ExpansionRight(target.points,i-1),rb=ExpansionRight(target.points,i);
                        float side=Vector3.Dot(ra+rb,normal)>=0f?1f:-1f;
                        Vector3 from=a+ra*(target.width*.5f*side),to=b+rb*(target.width*.5f*side);
                        // The target surface is tessellated BEFORE applying its
                        // nonlinear warp. Match that very same original-grid
                        // boundary, not a chord between just its two old ends.
                        Vector3 otherA=a-ra*(target.width*.5f*side),otherB=b-rb*(target.width*.5f*side);
                        int steps=Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(Vector3.Distance(from,to),Vector3.Distance(otherA,otherB))));
                        var samples=new List<Vector3>();
                        for(int k=0;k<steps;k++)
                        {
                            Vector3 lo=Vector3.Lerp(from,to,k/(float)steps),hi=Vector3.Lerp(from,to,(k+1)/(float)steps);
                            bool keep=true;
                            if(target.masterPlan&&target.clips!=null)for(int clipIndex2=0;clipIndex2<target.clips.Length;clipIndex2++)
                            {
                                if(!JunctionClipApplies(target,clipIndex2,i))continue;var clip=target.clips[clipIndex2];
                                float da=clip.x*lo.x+clip.y*lo.z-clip.z,db=clip.x*hi.x+clip.y*hi.z-clip.z;
                                if(da<0f&&db<0f){keep=false;break;}
                                if((da>=0f)!=(db>=0f))
                                {Vector3 cut=Vector3.Lerp(lo,hi,da/(da-db));if(da<0f)lo=cut;else hi=cut;}
                            }
                            if(!keep)continue;
                            if(samples.Count==0||(samples[samples.Count-1]-lo).sqrMagnitude>.000001f)samples.Add(lo);
                            samples.Add(hi);
                        }
                        if(samples.Count>=2)site.edges.Add(new JunctionEdge{road=target,a=from,b=to,samples=samples.ToArray()});
                    }
                }
                if(site.edges.Count>0)
                {
                    // These are the exact original intersection edges of the
                    // ribbon and clipplane. Their linear Y interpolation is
                    // the barycentric source height on the original mouth.
                    for(int i=1;i<road.points.Length;i++)
                    {
                        if(!JunctionClipApplies(road,clipIndex,i))continue;
                        Vector3 a=road.points[i-1],b=road.points[i],ra=ExpansionRight(road.points,i-1)*road.width*.5f,rb=ExpansionRight(road.points,i)*road.width*.5f;
                        ExpansionJunctionCells(a-ra,b-rb,b+rb,a+ra,road,this,polygon=>
                        {
                            for(int k=0;k<polygon.Count;k++)
                            {
                                Vector3 p=polygon[k],q=polygon[(k+1)%polygon.Count];
                                if(Mathf.Abs(site.Distance(p))<.003f&&Mathf.Abs(site.Distance(q))<.003f&&Vector3.Distance(p,q)>.001f)
                                {
                                    site.mouth.Add(new[]{p,q});
                                    float total=JunctionArc(road).total,sp=SourceStation(p),sq=SourceStation(q);
                                    site.mouthArc=Mathf.Max(site.mouthArc,Mathf.Max(site.start?sp:total-sp,site.start?sq:total-sq));
                                }
                            }
                        },i,true);
                    }
                    if(site.mouth.Count>0)sites.Add(site);
                }
            }
            foreach(var site in sites)
            {
                bool oppositeWarp=false;foreach(var other in sites)if(other.start!=site.start){oppositeWarp=true;break;}
                if(oppositeWarp)continue;
                int endIndex=site.start?road.points.Length-1:0;
                int inwardIndex=site.start?road.points.Length-2:1;
                site.pinOrigin=road.points[endIndex];site.pinNormal=road.points[inwardIndex]-site.pinOrigin;
                site.pinNormal.y=0f;site.pinNormal.Normalize();
                float available=float.PositiveInfinity;
                foreach(var edge in site.mouth)foreach(var point in edge)
                    available=Mathf.Min(available,Vector3.Dot(point-site.pinOrigin,site.pinNormal));
                // An artificial ApplyJoins split shares this unwarped end
                // cross-section with its neighbour. Keep the entire section
                // fixed, even on a very short tail, while reaching full weight
                // BEFORE the real mouth at the other end.
                if(available>.02f)site.pinReach=Mathf.Min(8f,available*.5f);
            }
        }
        public Vector3 Warp(Vector3 worldPoint,float lift)=>WarpDepth(worldPoint,lift,0);
        Vector3 WarpDepth(Vector3 p,float lift,int depth)
        {
            if(sites.Count==0||depth>5)return p;
            Vector3 delta=Vector3.zero;float oddsSum=0f,unaffected=1f;
            float sourceStation=SourceStation(p),totalLength=JunctionArc(road).total;
            foreach(var site in sites)
            {
                float arcDistance=site.start?sourceStation:totalLength-sourceStation;
                float progress=Mathf.Max(0f,arcDistance-site.mouthArc);if(progress>=JunctionBlend)continue;
                if(site.pinReach>0f&&Vector3.Dot(p-site.pinOrigin,site.pinNormal)<=.001f)continue;
                float d=site.Distance(p);
                // GPS stop positions can still be inside the clipped-away
                // overlap. Their height belongs to the original target ribbon.
                if(d<-.001f)
                {
                    if(TargetSurface(site,p,depth,out float surface))return new Vector3(p.x,surface+lift,p.z);
                    continue;
                }
                Vector3 reference=p-site.normal*d;
                if(!NearestEdge(site,reference,depth,out var edge))continue;
                float w=1f-Mathf.SmoothStep(0f,1f,Mathf.Clamp01(progress/JunctionBlend));
                if(site.pinReach>0f)
                    w*=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(Vector3.Dot(p-site.pinOrigin,site.pinNormal)/site.pinReach));
                if(w<=0f)continue;
                float mouthHeight=OriginalMouthHeight(site,reference);
                Vector3 correction=new Vector3(edge.x-reference.x,edge.y-mouthHeight,edge.z-reference.z);
                if(Mathf.Abs(d)<.003f)return new Vector3(p.x+correction.x,edge.y+lift,p.z+correction.z);
                if(w>.999999f)return JunctionGroundFloor(p+correction,lift);
                float odds=w/Mathf.Max(.000001f,1f-w);delta+=correction*odds;oddsSum+=odds;unaffected*=1f-w;
            }
            Vector3 warped=oddsSum>0f?p+delta*((1f-unaffected)/oddsSum):p;
            // Preserve the exact target edge. Away from it, the corrected
            // crossfall must still remain above the unchanged ground surface.
            return oddsSum>0f?JunctionGroundFloor(warped,lift):warped;
        }
        static Vector3 JunctionGroundFloor(Vector3 p,float lift)
        {
            p.y=Mathf.Max(p.y,BaseGroundSurfaceHeight(p.x,p.z)+.04f+lift);return p;
        }
        static float OriginalMouthHeight(JunctionSite site,Vector3 q)
        {
            float error=float.PositiveInfinity,height=site.endpoint.y;
            foreach(var edge in site.mouth)
            {
                Vector3 a=edge[0],d=edge[1]-a;
                float t=((q.x-a.x)*d.x+(q.z-a.z)*d.z)/Mathf.Max(.000001f,d.x*d.x+d.z*d.z);
                Vector3 at=a+d*Mathf.Clamp01(t);float e=(at.x-q.x)*(at.x-q.x)+(at.z-q.z)*(at.z-q.z);
                // Extend the nearest original mouth plane along its tangent;
                // a skew approach's normal projection can fall beyond a corner.
                if(e<error){error=e;height=a.y+d.y*t;}
            }
            return height;
        }
        static bool NearestEdge(JunctionSite site,Vector3 q,int depth,out Vector3 best)
        {
            best=q;float error=float.PositiveInfinity;
            foreach(var edge in site.edges)
            {
                var values=TargetEdgeSamples(edge,depth+1);
                for(int i=1;i<values.Length;i++)
                {
                    Vector3 a=values[i-1],b=values[i],d=b-a;
                    float t=Mathf.Clamp01(((q.x-a.x)*d.x+(q.z-a.z)*d.z)/Mathf.Max(.000001f,d.x*d.x+d.z*d.z));
                    Vector3 p=Vector3.Lerp(a,b,t);float e=(p.x-q.x)*(p.x-q.x)+(p.z-q.z)*(p.z-q.z);
                    if(e<error){error=e;best=p;}
                }
            }
            return error<float.PositiveInfinity;
        }
        static Vector3[] TargetEdgeSamples(JunctionEdge edge,int depth)
        {
            if(edge.warped.TryGetValue(depth,out var values))return values;
            var targetWarp=CreateExpansionJunctionWarp(edge.road);values=new Vector3[edge.samples.Length];
            for(int i=0;i<values.Length;i++)values[i]=targetWarp.WarpDepth(edge.samples[i],0f,depth);
            edge.warped.Add(depth,values);return values;
        }
        static List<Vector3> ReferenceKnots(JunctionSite site,int depth)
        {
            if(site.referenceKnots.TryGetValue(depth,out var result))return result;
            result=new List<Vector3>();
            foreach(var edge in site.edges)
            {
                var values=TargetEdgeSamples(edge,depth+1);
                for(int i=0;i<values.Length;i++)
                {
                    Vector3 vertex=values[i];
                    for(int direction=0;direction<2;direction++)
                    {
                        int j=direction==0?Mathf.Max(0,i-1):Mathf.Min(values.Length-1,i+1);
                        if(j==i)continue;Vector3 tangent=vertex-values[j];
                        Vector3 normal=new Vector3(tangent.z,0f,-tangent.x).normalized;
                        if(Vector3.Dot(normal,site.normal)<0f)normal=-normal;
                        float dot=Vector3.Dot(normal,site.normal);if(dot<.1f)continue;
                        Vector3 reference=vertex-normal*(site.Distance(vertex)/dot);
                        // At a target knot, use a normal in its closest-point
                        // region. Adding this inverse-map parameter makes the
                        // emitted source seam pass through the REAL corner.
                        if(!NearestEdge(site,reference,depth,out var actual)||new Vector2(actual.x-vertex.x,actual.z-vertex.z).sqrMagnitude>.000025f)continue;
                        bool duplicate=false;foreach(var old in result)if(new Vector2(old.x-reference.x,old.z-reference.z).sqrMagnitude<.000001f){duplicate=true;break;}
                        if(!duplicate)result.Add(reference);
                    }
                }
            }
            site.referenceKnots.Add(depth,result);return result;
        }
        static bool TargetSurface(JunctionSite site,Vector3 q,int depth,out float height)
        {
            height=0f;bool found=false;
            foreach(var target in site.targets)
            {
                var warp=CreateExpansionJunctionWarp(target);
                for(int i=1;i<target.points.Length;i++)
                {
                    Vector3 a=target.points[i-1],b=target.points[i];
                    if(SegmentDistance(q,a,b)>target.width)continue;
                    var triangles=warp.SurfaceSegment(i,depth+1);
                    for(int k=0;k+2<triangles.Count;k+=3)
                        if(TriangleHeight(q,triangles[k],triangles[k+1],triangles[k+2],out float h))
                        {if(!found||Mathf.Abs(h-q.y)<Mathf.Abs(height-q.y))height=h;found=true;}
                }
            }
            return found;
        }
        List<Vector3> SurfaceSegment(int segment,int depth)
        {
            long key=((long)depth<<32)|(uint)segment;
            if(surfaceTriangles.TryGetValue(key,out var triangles))return triangles;
            triangles=new List<Vector3>();
            Vector3 a=road.points[segment-1],b=road.points[segment];
            Vector3 ra=ExpansionRight(road.points,segment-1)*road.width*.5f,rb=ExpansionRight(road.points,segment)*road.width*.5f;
            ExpansionJunctionCells(a-ra,b-rb,b+rb,a+ra,road,this,polygon=>
            {
                if(!road.masterPlan&&!road.alley)
                {
                    bool vertical=Mathf.Abs(road.points[0].x-road.points[road.points.Length-1].x)<.01f;
                    float axis=vertical?road.points[0].x:road.points[0].z;
                    Vector3 middle=road.points[road.points.Length/2];float side=Mathf.Sign((vertical?middle.x:middle.z)-axis);
                    polygon=ClipPlan(polygon,new Vector4(vertical?side:0f,vertical?0f:side,axis*side+7f,0f));
                }
                if(polygon.Count<3)return;
                bool active=false;Vector3 centre=Vector3.zero;
                foreach(var p in polygon){active|=Affects(p);centre+=p;}
                if(!active)
                {
                    for(int k=1;k+1<polygon.Count;k++){triangles.Add(polygon[0]);triangles.Add(polygon[k]);triangles.Add(polygon[k+1]);}
                    return;
                }
                centre=WarpDepth(centre/polygon.Count,0f,depth);var boundary=Boundary(polygon,0f,depth);
                for(int k=0;k<boundary.Count;k++){triangles.Add(centre);triangles.Add(boundary[k]);triangles.Add(boundary[(k+1)%boundary.Count]);}
            },segment);
            surfaceTriangles.Add(key,triangles);return triangles;
        }
        public IEnumerable<ExpansionJunctionSeam> Seams(float spacing=.5f)
        {
            if(sites.Count==0)yield break;
            for(int i=1;i<road.points.Length;i++)
            {
                Vector3 a=road.points[i-1],b=road.points[i],ra=ExpansionRight(road.points,i-1)*road.width*.5f,rb=ExpansionRight(road.points,i)*road.width*.5f;
                var poly=new List<Vector3>{a-ra,b-rb,b+rb,a+ra};
                poly=ClipExpansionRoadPolygon(road,i,poly);
                foreach(var site in sites)
                {
                    float station=SourceStation((a+b)*.5f),total=JunctionArc(road).total;
                    if((site.start?station:total-station)>site.mouthArc+JunctionBlend)continue;
                    for(int k=0;k<poly.Count;k++)
                    {
                        Vector3 from=poly[k],to=poly[(k+1)%poly.Count];
                        if(Mathf.Abs(site.Distance(from))>.002f||Mathf.Abs(site.Distance(to))>.002f)continue;
                        float length=Vector3.Distance(from,to);if(length<.01f)continue;
                        int count=Mathf.Max(1,Mathf.CeilToInt(length/spacing));
                        // Avoid the exact outer corner where an infinitesimal
                        // step on either side also leaves the driving ribbon.
                        for(int step=0;step<count;step++)
                        {
                            Vector3 p=Vector3.Lerp(from,to,(step+.5f)/count);
                            yield return new ExpansionJunctionSeam{Original=p,Point=Warp(p,0f),Normal=site.normal};
                        }
                    }
                }
            }
        }
    }
    static void ExpansionJunctionStrip(RegionalBatch batch,Vector3 p,Vector3 q,Vector3 r,Vector3 s,
        NeonWorldExpansionPlan.Road road,ExpansionJunctionWarp warp,Vector3 origin,float lift,int segment)
    {
        ExpansionJunctionCells(p,q,r,s,road,warp,polygon=>ExpansionJunctionPolygon(batch,polygon,warp,origin,lift),segment);
    }
    static void ExpansionJunctionCells(Vector3 p,Vector3 q,Vector3 r,Vector3 s,
        NeonWorldExpansionPlan.Road road,ExpansionJunctionWarp warp,System.Action<List<Vector3>> emit,int segment,bool forceActive=false)
    {
        bool active=forceActive||warp.Affects(p)||warp.Affects(q)||warp.Affects(r)||warp.Affects(s);
        int along=active?Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(Vector3.Distance(p,q),Vector3.Distance(s,r)))):1;
        int across=active?Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(Vector3.Distance(p,s),Vector3.Distance(q,r)))):1;
        // Uniform original-coordinate cells share every internal edge before
        // the nonlinear warp. Only the active 25 m mouth zones are refined.
        for(int u=0;u<along;u++)
        {
            Vector3 a=Vector3.Lerp(p,q,u/(float)along),b=Vector3.Lerp(p,q,(u+1)/(float)along);
            Vector3 d=Vector3.Lerp(s,r,u/(float)along),c=Vector3.Lerp(s,r,(u+1)/(float)along);
            for(int v=0;v<across;v++)
            {
                var polygon=new List<Vector3>
                {
                    Vector3.Lerp(a,d,v/(float)across),Vector3.Lerp(b,c,v/(float)across),
                    Vector3.Lerp(b,c,(v+1)/(float)across),Vector3.Lerp(a,d,(v+1)/(float)across)
                };
                polygon=ClipExpansionRoadPolygon(road,segment,polygon);
                if(polygon.Count>=3)emit(polygon);
            }
        }
    }
    static void ExpansionJunctionPolygon(RegionalBatch batch,List<Vector3> polygon,ExpansionJunctionWarp warp,Vector3 origin,float lift)
    {
        if(polygon.Count<3)return;
        bool affected=false;Vector3 centre=Vector3.zero;
        foreach(var point in polygon){affected|=warp.Affects(point);centre+=point;}
        if(!affected)
        {
            for(int k=1;k+1<polygon.Count;k++)batch.Triangle(polygon[0]-origin,polygon[k]-origin,polygon[k+1]-origin);
            return;
        }
        centre=warp.Warp(centre/polygon.Count,lift);
        var boundary=warp.Boundary(polygon,lift);
        for(int k=0;k<boundary.Count;k++)batch.Triangle(centre-origin,boundary[k]-origin,boundary[(k+1)%boundary.Count]-origin);
    }
    static float SegmentDistance(Vector3 p,Vector3 a,Vector3 b)
    {
        Vector3 d=b-a;float t=Mathf.Clamp01(((p.x-a.x)*d.x+(p.z-a.z)*d.z)/Mathf.Max(.000001f,d.x*d.x+d.z*d.z));
        Vector3 q=Vector3.Lerp(a,b,t);return new Vector2(q.x-p.x,q.z-p.z).magnitude;
    }
    static bool NearestCenter(NeonWorldExpansionPlan.Road road,Vector3 p,out Vector3 at,out Vector3 tangent,out float error)
    {
        at=default;tangent=default;error=float.PositiveInfinity;
        for(int i=1;i<road.points.Length;i++)
        {
            Vector3 a=road.points[i-1],d=road.points[i]-a;
            float t=Mathf.Clamp01(((p.x-a.x)*d.x+(p.z-a.z)*d.z)/Mathf.Max(.000001f,d.x*d.x+d.z*d.z));
            Vector3 q=a+d*t;float e=new Vector2(q.x-p.x,q.z-p.z).magnitude;
            if(e<error){error=e;at=q;d.y=0f;tangent=d.normalized;}
        }
        return error<float.PositiveInfinity;
    }
    static bool TriangleHeight(Vector3 q,Vector3 a,Vector3 b,Vector3 c,out float height)
    {
        height=0f;float den=(b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z);
        if(Mathf.Abs(den)<.000001f)return false;
        float u=((b.z-c.z)*(q.x-c.x)+(c.x-b.x)*(q.z-c.z))/den;
        float v=((c.z-a.z)*(q.x-c.x)+(a.x-c.x)*(q.z-c.z))/den,w=1f-u-v;
        if(Mathf.Min(u,Mathf.Min(v,w))<-.0001f)return false;
        height=u*a.y+v*b.y+w*c.y;return true;
    }
    public static float MaxExpansionCleanupCorrection {get;private set;}
    static void CleanExpansionAsphaltSlivers(Mesh mesh,Vector3 origin,ExpansionJunctionWarp warp)
    {
        var original=mesh.vertices;var vertices=(Vector3[])original.Clone();var indices=mesh.triangles;
        var groups=new Dictionary<Vector3,List<int>>();var groupOf=new List<int>[vertices.Length];
        for(int i=0;i<vertices.Length;i++)
        {
            if(!groups.TryGetValue(vertices[i],out var group))groups.Add(vertices[i],group=new List<int>());
            group.Add(i);groupOf[i]=group;
        }
        bool changed=false;
        const float targetSlopeSquared=1f/(.97f*.97f)-1f;
        // Only centimetre-scale slivers are eligible. X/Z and triangle
        // topology stay fixed; identical duplicated batch vertices move as
        // one vertex, and total vertical movement is capped at two centimetres.
        for(int pass=0;pass<4;pass++)
        {
            bool moved=false;
            for(int k=0;k<indices.Length;k+=3)
            {
                Vector3 p=vertices[indices[k]],q=vertices[indices[k+1]],r=vertices[indices[k+2]];
                Vector3 normal=Vector3.Cross(q-p,r-p);
                if(normal.sqrMagnitude<.0000000001f||normal.normalized.y>=.94f)continue;
                int chosen=-1;float chosenY=0f,score=float.NegativeInfinity;
                for(int corner=0;corner<3;corner++)
                {
                    int index=indices[k+corner];Vector3 c=vertices[index];
                    if(warp.IsFixedBoundary(c+origin))continue;
                    Vector3 a=vertices[indices[k+(corner+1)%3]],b=vertices[indices[k+(corner+2)%3]],d=b-a;
                    float length=new Vector2(d.x,d.z).magnitude;if(length<.001f)continue;
                    float t=((c.x-a.x)*d.x+(c.z-a.z)*d.z)/(length*length);
                    float altitude=Mathf.Abs(d.x*(c.z-a.z)-d.z*(c.x-a.x))/length;
                    if(altitude>.10f||altitude/length>.25f)continue;
                    float along=d.y/length,remaining=targetSlopeSquared-along*along;if(remaining<=0f)continue;
                    float edgeY=a.y+d.y*t,limit=Mathf.Sqrt(remaining)*altitude;
                    float y=edgeY+Mathf.Clamp(c.y-edgeY,-limit,limit),delta=y-c.y;
                    if(Mathf.Abs(delta)<.00001f||Mathf.Abs(delta)>.02f)continue;
                    bool withinCap=true;foreach(int member in groupOf[index])if(Mathf.Abs(y-original[member].y)>.020001f){withinCap=false;break;}
                    if(!withinCap)continue;
                    float ground=BaseGroundSurfaceHeight(c.x+origin.x,c.z+origin.z)-origin.y;
                    if(y<ground+.005f)continue;
                    // Prefer the raised interior/floor point over an exact
                    // target seam vertex whenever both can remove the sliver.
                    float candidate=(c.y-ground)*100f-Mathf.Abs(delta);
                    if(candidate>score){score=candidate;chosen=index;chosenY=y;}
                }
                if(chosen<0)continue;
                foreach(int member in groupOf[chosen])
                {
                    var vertex=vertices[member];vertex.y=chosenY;vertices[member]=vertex;
                    MaxExpansionCleanupCorrection=Mathf.Max(MaxExpansionCleanupCorrection,Mathf.Abs(chosenY-original[member].y));
                }
                moved=true;changed=true;
            }
            if(!moved)break;
        }
        if(!changed)return;
        var clean=new List<int>(indices.Length);
        for(int k=0;k<indices.Length;k+=3)
            if(Vector3.Cross(vertices[indices[k+1]]-vertices[indices[k]],vertices[indices[k+2]]-vertices[indices[k]]).sqrMagnitude>.0000000001f)
            {clean.Add(indices[k]);clean.Add(indices[k+1]);clean.Add(indices[k+2]);}
        mesh.vertices=vertices;mesh.SetTriangles(clean,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
    }
#if UNITY_EDITOR
    public static void BuildExpansionRoadForJunctionValidation(Transform owner,NeonWorldExpansionPlan.Road road)=>ExpansionRoad(owner,road);
#endif
}
