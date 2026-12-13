using System;
using System.Collections.Generic;
using UnityEngine;

// Exactly the nine original large-map reference records. Visibility follows
// PlanEastLine's original segment rule; no Building/Expansion/Ensure dependency.
public static class NeonMapRoadReferences
{
    public enum ReferenceKind { Circuit,Access,Link }
    public sealed class Reference
    {
        public readonly string Id,Source;public readonly ReferenceKind Kind;
        public readonly float RoadWidth,DrawClipMinX;public readonly bool HasDrawClip;
        public readonly IReadOnlyList<Vector3> Points,PhysicalLeft,PhysicalRight;
        public bool SegmentVisible(int i)=>!HasDrawClip||Points[i].x>=DrawClipMinX||Points[i+1].x>=DrawClipMinX;
        public int VisibleSegments{get{int n=0;for(int i=0;i+1<Points.Count;i++)if(SegmentVisible(i))n++;return n;}}
        internal Reference(string id,string source,ReferenceKind kind,float width,IReadOnlyList<Vector3> points,Func<int,Vector3> left,Func<int,Vector3> right,float clip=float.NegativeInfinity)
        {
            Id=id;Source=source;Kind=kind;RoadWidth=width;HasDrawClip=!float.IsNegativeInfinity(clip);DrawClipMinX=HasDrawClip?clip:0;
            var p=new Vector3[points.Count];var l=new Vector3[p.Length];var r=new Vector3[p.Length];
            for(int i=0;i<p.Length;i++){p[i]=points[i];l[i]=left(i);r[i]=right(i);}Points=Array.AsReadOnly(p);PhysicalLeft=Array.AsReadOnly(l);PhysicalRight=Array.AsReadOnly(r);
        }
    }
    public sealed class Corridor
    {
        public string Id,ReferenceId;public Vector2[] PolygonXZ;public Rect BoundsXZ;public float MinY,MaxY;
        public Vector3[] WorldCorners;
    }
    static IReadOnlyList<Reference> all,visible;static IReadOnlyList<Corridor> corridors;
    public static IReadOnlyList<Reference> All{get{EnsureReferences();return all;}}
    public static IReadOnlyList<Reference> Visible{get{EnsureReferences();return visible;}}
    public static IReadOnlyList<Corridor> VisibleCorridors{get{EnsureReferences();return corridors;}}
    public static void ResetCache(){all=null;visible=null;corridors=null;}
    static void EnsureReferences()
    {
        if(all!=null)return;var records=new List<Reference>();
        var ring=NeonRingCircuit.Centerline;float rs=NeonRingCircuit.Length/(ring.Count-1);
        records.Add(new Reference("existing:neon-ring:centerline","NeonRingCircuit.Centerline",ReferenceKind.Circuit,NeonRingCircuit.RoadWidth,ring,
            i=>NeonRingCircuit.Surface(i*rs,NeonRingCircuit.OuterWidth(i*rs)),i=>NeonRingCircuit.Surface(i*rs,-NeonRingCircuit.ShoulderWidth)));
        var ringAccess=NeonRingCircuit.AccessLine;
        float RingHalf(int i){float t=Mathf.Clamp01((i/(float)(ringAccess.Count-1)-.8f)/.2f);return 5f-t*t*t*(t*(t*6f-15f)+10f);}
        Vector3 Side(IReadOnlyList<Vector3> path,int i){var f=(path[Mathf.Min(i+1,path.Count-1)]-path[Mathf.Max(0,i-1)]).normalized;return new Vector3(-f.z,0,f.x).normalized;}
        records.Add(new Reference("existing:neon-ring:access","NeonRingCircuit.AccessLine",ReferenceKind.Access,NeonRingCircuit.AccessWidth,ringAccess,
            i=>ringAccess[i]+Side(ringAccess,i)*RingHalf(i),i=>ringAccess[i]-Side(ringAccess,i)*RingHalf(i)));
        var suzuka=NeonSuzukaCircuit.Centerline;float ss=NeonSuzukaCircuit.Length/(suzuka.Count-1);
        records.Add(new Reference("existing:suzuka:centerline","NeonSuzukaCircuit.Centerline",ReferenceKind.Circuit,NeonSuzukaCircuit.RoadWidth,suzuka,
            i=>NeonSuzukaCircuit.Surface(i*ss,11f),i=>NeonSuzukaCircuit.Surface(i*ss,-11f)));
        var suzukaAccess=NeonSuzukaCircuit.AccessLine;
        records.Add(new Reference("existing:suzuka:access","NeonSuzukaCircuit.AccessLine",ReferenceKind.Access,12f,suzukaAccess,
            i=>NeonSuzukaCircuit.AccessSurface(i,6f)+Vector3.up*.003f,i=>NeonSuzukaCircuit.AccessSurface(i,-6f)+Vector3.up*.003f));
        int index=0;foreach(var straight in NeonEastLink.Straights)
        {
            var points=new[]{straight.Point(straight.Start),straight.Point(straight.End)};
            records.Add(new Reference("existing:east-link:straight:"+(index++),"NeonEastLink.Straights",ReferenceKind.Link,NeonOpenWorldRoads.RoadWidth,points,
                i=>points[i]+Side(points,i)*7f,i=>points[i]-Side(points,i)*7f,5000));
        }
        foreach(var road in NeonPhase5A2RegionalRoads.Roads)if(NeonEastLink.IsConnector(road.Id))
        {
            var points=road.Centerline;
            records.Add(new Reference("existing:east-link:"+road.Id,"NeonPhase5A2RegionalRoads.Roads",ReferenceKind.Link,NeonPhase5A2RegionalRoads.Width,points,
                i=>points[i]+Side(points,i)*7f,i=>points[i]-Side(points,i)*7f,5000));
        }
        if(records.Count!=9)throw new InvalidOperationException("Original large-map reference inventory changed; explicit review required");
        var shown=new List<Reference>();var shapes=new List<Corridor>();
        foreach(var reference in records)
        {
            if(reference.VisibleSegments==0)continue;shown.Add(reference);
            for(int i=0;i+1<reference.Points.Count;i++)if(reference.SegmentVisible(i))
            {
                var world=new[]{reference.PhysicalLeft[i],reference.PhysicalLeft[i+1],reference.PhysicalRight[i+1],reference.PhysicalRight[i]};
                float x0=float.PositiveInfinity,z0=x0,y0=x0,x1=float.NegativeInfinity,z1=x1,y1=x1;var polygon=new Vector2[4];
                for(int k=0;k<4;k++){var p=world[k];polygon[k]=new Vector2(p.x,p.z);x0=Mathf.Min(x0,p.x);z0=Mathf.Min(z0,p.z);y0=Mathf.Min(y0,p.y);x1=Mathf.Max(x1,p.x);z1=Mathf.Max(z1,p.z);y1=Mathf.Max(y1,p.y);}
                double area=0;for(int k=0;k<4;k++){var a=polygon[k];var b=polygon[(k+1)%4];area+=(double)a.x*b.y-(double)a.y*b.x;}if(area<0){Array.Reverse(polygon);Array.Reverse(world);}
                shapes.Add(new Corridor{Id=reference.Id+"/segment/"+i,ReferenceId=reference.Id,PolygonXZ=polygon,BoundsXZ=Rect.MinMaxRect(x0,z0,x1,z1),MinY=y0,MaxY=y1,WorldCorners=world});
            }
        }
        all=records.AsReadOnly();visible=shown.AsReadOnly();corridors=shapes.AsReadOnly();
    }
}
