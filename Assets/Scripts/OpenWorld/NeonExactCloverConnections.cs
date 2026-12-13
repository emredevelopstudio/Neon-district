using System;
using System.Collections.Generic;
using UnityEngine;

// Measured stations on original native components only. No added road or snap.
public static class NeonExactCloverConnections
{
    public sealed class Definition
    {public string Id,LoopId;public int LoopSegment,A7Segment;public float LoopT,A7T;public bool HeadingMergeOnly=true;}
    public const string A7Id="map:road:da56bbda60f3/line";
    static readonly IReadOnlyList<Definition> Legacy=Array.AsReadOnly(new[]{
        new Definition{Id="0",LoopId="map:clover:5b7284aca78f/loop/-1/-1",LoopSegment=5,LoopT=1f,A7Segment=9,A7T=0.637499989f},
        new Definition{Id="1",LoopId="map:clover:5b7284aca78f/loop/-1/1",LoopSegment=17,LoopT=0.57693222f,A7Segment=9,A7T=0.597396567f},
        new Definition{Id="2",LoopId="map:clover:5b7284aca78f/loop/-1/1",LoopSegment=18,LoopT=0.171971217f,A7Segment=9,A7T=0.650871367f},
        new Definition{Id="3",LoopId="map:clover:5b7284aca78f/loop/1/-1",LoopSegment=5,LoopT=0.104730299f,A7Segment=10,A7T=0.397225114f},
        new Definition{Id="4",LoopId="map:clover:5b7284aca78f/loop/1/-1",LoopSegment=6,LoopT=0.316930415f,A7Segment=10,A7T=0.299991473f},
        new Definition{Id="5",LoopId="map:clover:5b7284aca78f/loop/1/1",LoopSegment=17,LoopT=1f,A7Segment=10,A7T=0.32316501f},
        new Definition{Id="6",LoopId="map:clover:de2eec27cc44/loop/-1/-1",LoopSegment=4,LoopT=0.580821236f,A7Segment=29,A7T=0.434357089f},
        new Definition{Id="7",LoopId="map:clover:de2eec27cc44/loop/-1/-1",LoopSegment=9,LoopT=0.0149040665f,A7Segment=28,A7T=0.110754363f},
        new Definition{Id="8",LoopId="map:clover:de2eec27cc44/loop/-1/1",LoopSegment=18,LoopT=1f,A7Segment=29,A7T=0.384568197f},
        new Definition{Id="9",LoopId="map:clover:de2eec27cc44/loop/1/-1",LoopSegment=6,LoopT=1f,A7Segment=30,A7T=0.39362425f},
        new Definition{Id="10",LoopId="map:clover:de2eec27cc44/loop/1/1",LoopSegment=16,LoopT=0.541280626f,A7Segment=30,A7T=0.358182837f},
        new Definition{Id="11",LoopId="map:clover:de2eec27cc44/loop/1/1",LoopSegment=20,LoopT=0.937150524f,A7Segment=30,A7T=0.917943104f},
        new Definition{Id="12",LoopId="map:clover:8dd1f5d82fe7/loop/-1/-1",LoopSegment=5,LoopT=1f,A7Segment=39,A7T=0.626101951f},
        new Definition{Id="13",LoopId="map:clover:8dd1f5d82fe7/loop/-1/1",LoopSegment=17,LoopT=1f,A7Segment=39,A7T=0.624838241f},
        // Original B427 service endpoint already overlaps the A7 band.
        // Its original northern approach supports only right-hand-side
        // movements; curves still need actual collider/radius certification.
        new Definition{Id="service-b427-end",LoopId="map:road:b4277736e51f/line",LoopSegment=9,LoopT=1f,A7Segment=36,A7T=.8696702682862324f,HeadingMergeOnly=false},
    });
    static IReadOnlyList<Definition> current;
    public static IReadOnlyList<Definition> All=>NeonReferenceWorldRevision.Enabled?(current??(current=BuildCurrent())):Legacy;
    sealed class Candidate {public int LoopSegment,A7Segment;public float LoopT,A7T;public double Distance2;public Vector2 LoopPoint,A7Point;}
    static double Cross(Vector2 a,Vector2 b,Vector2 c)=>((double)b.x-a.x)*(c.y-a.y)-((double)b.y-a.y)*(c.x-a.x);
    static Candidate Closest(NeonExactRoadLayout.Line loop,int li,NeonExactRoadLayout.Line a7,int ai)
    {
        Vector2 a=loop.PointsXZ[li],b=loop.PointsXZ[li+1],c=a7.PointsXZ[ai],d=a7.PointsXZ[ai+1];
        var best=new Candidate{LoopSegment=li,A7Segment=ai,Distance2=double.PositiveInfinity};
        void Keep(double t,double u)
        {
            t=Math.Max(0,Math.Min(1,t));u=Math.Max(0,Math.Min(1,u));
            // These are stations on the actual retained native segments. No
            // geometry or source point is moved to create this candidate.
            var p=Vector2.LerpUnclamped(a,b,(float)t);var q=Vector2.LerpUnclamped(c,d,(float)u);
            double dx=(double)p.x-q.x,dz=(double)p.y-q.y,dist=dx*dx+dz*dz;
            if(dist<best.Distance2){best.Distance2=dist;best.LoopT=(float)t;best.A7T=(float)u;best.LoopPoint=p;best.A7Point=q;}
        }
        double ax=(double)b.x-a.x,az=(double)b.y-a.y,bx=(double)d.x-c.x,bz=(double)d.y-c.y,dx=(double)c.x-a.x,dz=(double)c.y-a.y;
        double den=ax*bz-az*bx;
        if(den!=0){double t=(dx*bz-dz*bx)/den,u=(dx*az-dz*ax)/den;if(t>=0&&t<=1&&u>=0&&u<=1)Keep(t,u);}
        double aa=ax*ax+az*az,bb=bx*bx+bz*bz;
        Keep(0,bb>0?(((double)a.x-c.x)*bx+((double)a.y-c.y)*bz)/bb:0);
        Keep(1,bb>0?(((double)b.x-c.x)*bx+((double)b.y-c.y)*bz)/bb:0);
        Keep(aa>0?(((double)c.x-a.x)*ax+((double)c.y-a.y)*az)/aa:0,0);
        Keep(aa>0?(((double)d.x-a.x)*ax+((double)d.y-a.y)*az)/aa:0,1);return best;
    }
    static Vector2[] Quad(NeonExactRoadLayout.Line l,int i)
    {float h=l.Width*.5f;return new[]{l.PointsXZ[i]-l.NormalsXZ[i]*h,l.PointsXZ[i+1]-l.NormalsXZ[i+1]*h,l.PointsXZ[i+1]+l.NormalsXZ[i+1]*h,l.PointsXZ[i]+l.NormalsXZ[i]*h};}
    static bool BandOverlap(Vector2[] a,Vector2[] b)
    {
        foreach(var p in new[]{a,b})for(int i=0;i<p.Length;i++)
        {
            Vector2 edge=p[(i+1)%p.Length]-p[i];double nx=-edge.y,nz=edge.x;if(nx==0&&nz==0)continue;
            double amin=double.PositiveInfinity,amax=double.NegativeInfinity,bmin=double.PositiveInfinity,bmax=double.NegativeInfinity;
            foreach(var q in a){double v=q.x*nx+q.y*nz;amin=Math.Min(amin,v);amax=Math.Max(amax,v);}foreach(var q in b){double v=q.x*nx+q.y*nz;bmin=Math.Min(bmin,v);bmax=Math.Max(bmax,v);}
            if(amax<bmin||bmax<amin)return false;
        }return true;
    }
    static bool LevelAndBand(NeonExactRoadLayout.Line loop,NeonExactRoadLayout.Line a7,Candidate c)
    {return BandOverlap(Quad(loop,c.LoopSegment),Quad(a7,c.A7Segment))&&Mathf.Abs(NeonExactRoadWorld.Height(c.LoopPoint)-NeonExactRoadWorld.Height(c.A7Point))<=.03f;}
    static IReadOnlyList<Definition> BuildCurrent()
    {
        var result=new List<Definition>();var a7=Line(A7Id);
        var loops=new List<NeonExactRoadLayout.Line>();foreach(var l in NeonExactRoadLayout.Shared.Lines)if(l.SourceKind=="clover")loops.Add(l);loops.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id,b.Id));
        foreach(var loop in loops)
        {
            int n=loop.PointCount-1;var minima=new Candidate[n];
            for(int li=0;li<n;li++)for(int ai=0;ai<a7.PointCount-1;ai++)
            {var c=Closest(loop,li,a7,ai);if(minima[li]==null||c.Distance2<minima[li].Distance2)minima[li]=c;}
            for(int li=0;li<n;li++)
            {
                var c=minima[li];if(c==null||minima[(li+n-1)%n].Distance2<c.Distance2||minima[(li+1)%n].Distance2<c.Distance2||!LevelAndBand(loop,a7,c))continue;
                bool duplicate=false;foreach(var old in result)if(old.LoopId==loop.Id)
                {var p=LoopPoint(old);var q=A7Point(old);if(Vector2.Distance(c.LoopPoint,new Vector2(p.x,p.z))<=.03f&&Vector2.Distance(c.A7Point,new Vector2(q.x,q.z))<=.03f){duplicate=true;break;}}
                if(!duplicate)result.Add(new Definition{Id="reference/"+loop.Id+"/"+li+"/"+c.A7Segment,LoopId=loop.Id,LoopSegment=li,LoopT=c.LoopT,A7Segment=c.A7Segment,A7T=c.A7T,HeadingMergeOnly=true});
            }
        }
        // Only the explicitly preserved authored service endpoint is eligible.
        // Its old segment36/.869 station is invalid after the new5.0,6.62 end.
        var service=Line("map:road:b4277736e51f/line");int last=service.PointCount-2;Candidate endpoint=null;
        for(int ai=0;ai<a7.PointCount-1;ai++)
        {
            Vector2 p=service.PointsXZ[last+1],a=a7.PointsXZ[ai],d=a7.PointsXZ[ai+1]-a;float t=d.sqrMagnitude>0?Mathf.Clamp01(Vector2.Dot(p-a,d)/d.sqrMagnitude):0;var q=Vector2.LerpUnclamped(a,a7.PointsXZ[ai+1],t);double dx=(double)p.x-q.x,dz=(double)p.y-q.y;
            var c=new Candidate{LoopSegment=last,LoopT=1,A7Segment=ai,A7T=t,LoopPoint=p,A7Point=q,Distance2=dx*dx+dz*dz};if(endpoint==null||c.Distance2<endpoint.Distance2)endpoint=c;
        }
        if(endpoint==null||!LevelAndBand(service,a7,endpoint))throw new InvalidOperationException("New authored service endpoint has no actual A7 band/common-level port");
        result.Add(new Definition{Id="reference/service-b427-end",LoopId=service.Id,LoopSegment=last,LoopT=1,A7Segment=endpoint.A7Segment,A7T=endpoint.A7T,HeadingMergeOnly=false});
        return result.AsReadOnly();
    }
    public static NeonExactRoadLayout.Line Line(string id)
    {foreach(var line in NeonExactRoadLayout.Shared.Lines)if(line.Id==id)return line;throw new InvalidOperationException("Original port source missing: "+id);}
    public static Vector3 LoopPoint(Definition d)
    {var l=Line(d.LoopId);return NeonExactRoadWorld.Point(Vector2.LerpUnclamped(l.PointsXZ[d.LoopSegment],l.PointsXZ[d.LoopSegment+1],d.LoopT));}
    public static Vector3 A7Point(Definition d)
    {var l=Line(A7Id);return NeonExactRoadWorld.Point(Vector2.LerpUnclamped(l.PointsXZ[d.A7Segment],l.PointsXZ[d.A7Segment+1],d.A7T));}
    public static bool ForwardSide(Definition d)
    {
        var loop=Line(d.LoopId);var center=Vector2.zero;for(int i=0;i<loop.PointCount-1;i++)center+=loop.PointsXZ[i]/(loop.PointCount-1);
        var a=Line(A7Id);var tangent=(a.PointsXZ[d.A7Segment+1]-a.PointsXZ[d.A7Segment]).normalized;var right=new Vector2(tangent.y,-tangent.x);var p=A7Point(d);
        return Vector2.Dot(center-new Vector2(p.x,p.z),right)>0;
    }
    public static bool CorrectSide(Definition d,Vector3 p)
    {
        var a=Line(A7Id);float gap=float.PositiveInfinity,side=0;
        for(int i=1;i<a.PointCount;i++)
        {
            var v=a.PointsXZ[i-1];var e=a.PointsXZ[i]-v;float t=Mathf.Clamp01(Vector2.Dot(new Vector2(p.x,p.z)-v,e)/e.sqrMagnitude);var q=v+e*t;
            float distance=(new Vector2(p.x,p.z)-q).sqrMagnitude;
            if(distance<gap){gap=distance;var dir=e.normalized;side=Vector2.Dot(new Vector2(p.x,p.z)-q,new Vector2(dir.y,-dir.x));}
        }
        return ForwardSide(d)?side>=-.001f:side<=.001f;
    }
}
