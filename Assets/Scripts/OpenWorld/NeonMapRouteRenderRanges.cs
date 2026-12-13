using System;
using System.Collections.Generic;
using UnityEngine;

// Read-side broad phase only. Each block includes its preceding point, so a
// segment crossing the viewport is retained even when both ends are outside.
// Raw float extrema avoid Rect subtraction/addition rounding. Original point,
// stroke, clipping, join and draw order calculations are left to the caller.
public sealed class NeonMapRouteRenderRanges
{
    public const int BlockSize=32;
    readonly List<Vector4> bounds=new List<Vector4>();
    IReadOnlyList<Vector2> source;long revision;
    public int PointCount {get;private set;}
    public int BlockCount=>bounds.Count;
    public void Prepare(IReadOnlyList<Vector2> points,long sourceRevision)
    {
        if(ReferenceEquals(source,points)&&revision==sourceRevision&&PointCount==points.Count)return;
        source=points;revision=sourceRevision;PointCount=points.Count;bounds.Clear();
        for(int first=0;first<points.Count;first+=BlockSize)
        {
            var p=points[Math.Max(0,first-1)];float x0=p.x,z0=p.y,x1=p.x,z1=p.y;bool finite=Finite(p.x)&&Finite(p.y);
            for(int i=first;i<Math.Min(points.Count,first+BlockSize);i++)
            {p=points[i];finite&=Finite(p.x)&&Finite(p.y);x0=Math.Min(x0,p.x);z0=Math.Min(z0,p.y);x1=Math.Max(x1,p.x);z1=Math.Max(z1,p.y);}
            bounds.Add(finite?new Vector4(x0,z0,x1,z1):new Vector4(float.NegativeInfinity,float.NegativeInfinity,float.PositiveInfinity,float.PositiveInfinity));
        }
    }
    static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
    public int First(int block)=>block*BlockSize;
    public int End(int block)=>Math.Min(PointCount,(block+1)*BlockSize);
    public bool Visible(int block,float halfWidth,Rect area)
    {
        var b=bounds[block];return !(b.z+halfWidth<area.xMin||b.x-halfWidth>area.xMax||b.w+halfWidth<area.yMin||b.y-halfWidth>area.yMax);
    }
}
