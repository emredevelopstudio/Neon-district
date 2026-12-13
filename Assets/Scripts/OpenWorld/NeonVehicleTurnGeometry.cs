using System;
using System.Collections.Generic;
using UnityEngine;

// Derived driving guidance inside actual existing surfaces. Creates no road,
// moves no source point and never turns a missing physical turn into an edge.
public static class NeonVehicleTurnGeometry
{
    public const float MinimumRadius=4.967f,WheelHalfTrack=.9f;
    public sealed class Result
    {public Vector3[] Points;public float MinimumRadius;public string Method;public bool LaneCentreApproach;}
    static float Cross(Vector3 a,Vector3 b)=>a.x*b.z-a.z*b.x;
    static Vector3 Left(Vector3 a)=>new Vector3(-a.z,0,a.x);
    static Vector3 Flat(Vector3 a){a.y=0;return a;}
    static float Smooth(float t)=>t*t*t*(10+t*(-15+6*t));
    public static bool TryCreate(IReadOnlyList<Vector3> from,IReadOnlyList<Vector3> to,float fromWidth,float toWidth,
        Func<Vector3,bool> supported,Func<Vector2,float> height,out Result result)
    {
        result=null;if(from==null||to==null||from.Count<2||to.Count<2||supported==null)return false;
        Vector3 origin=from[from.Count-1],end=to[0],a=Vector3.zero,b=Flat(end-origin);
        Vector3 ta=Flat(origin-from[from.Count-2]).normalized,tb=Flat(to[1]-end).normalized;
        if(ta.sqrMagnitude<.99f||tb.sqrMagnitude<.99f)return false;
        float angle=Mathf.Atan2(Cross(ta,tb),Vector3.Dot(ta,tb));if(Mathf.Abs(angle)>150*Mathf.Deg2Rad)return false;
        bool right=angle<0;float preferred=Mathf.Min(fromWidth,toWidth)>=10?6f:5f;
        foreach(bool narrowShift in new[]{false,true})
        {
            float shiftA=narrowShift&&right&&Mathf.Abs(fromWidth-7f)<.01f?.65f:0;
            float shiftB=narrowShift&&right&&Mathf.Abs(toWidth-7f)<.01f?.65f:0;
            if(narrowShift&&shiftA==0&&shiftB==0)continue;
            Vector3 aa=a+Left(ta)*shiftA,bb=b+Left(tb)*shiftB;
            float den=Cross(ta,tb);
            if(Mathf.Abs(den)>.0001f)
            {
                Vector3 d=bb-aa;float incoming=Cross(d,tb)/den,outgoing=Cross(ta,d)/den;
                if(incoming>0&&outgoing>0)
                {
                    var joint=aa+ta*incoming;float tangent=Mathf.Tan(Mathf.Abs(angle)*.5f);
                    float fitRadius=Mathf.Min(incoming,outgoing)/Mathf.Max(.00001f,tangent);
                    foreach(float radius in new[]{preferred,5f,5.1f,5.2f,5.3f,5.5f,6f,7f,8.5f,10f,12f,15f,20f,30f,40f,45f,47.75f,50f,52.25f,55f,57.75f,60f,62.25f,70f,80f,100f,fitRadius,fitRadius*.98f,fitRadius*.95f})
                    {
                        if(radius<MinimumRadius)continue;float run=radius*tangent;
                        if(run>incoming+.0001f||run>outgoing+.0001f)continue;
                        var start=joint-ta*run;var finish=joint+tb*run;
                        var points=new List<Vector3>{a};Approach(points,a,start,ta);
                        var center=start+Left(ta)*(Mathf.Sign(angle)*radius);Vector3 initial=start-center;
                        int steps=Mathf.Max(2,Mathf.CeilToInt(Mathf.Abs(angle)*radius/.3f));
                        for(int i=1;i<=steps;i++)
                        {float theta=angle*i/steps,c=Mathf.Cos(theta),s=Mathf.Sin(theta);Add(points,i==steps?finish:center+new Vector3(initial.x*c-initial.z*s,0,initial.x*s+initial.z*c));}
                        Approach(points,finish,b,tb);
                        if(Finish(points,origin,end,supported,height,"straight / constant-radius arc / straight",narrowShift,out result))return true;
                    }
                }
            }
        }
        // A measured shallow merge can need a lateral S transition. This is
        // accepted only after actual surface support and radius checks below.
        if(Mathf.Abs(angle)<.35f)
        {
            float length=b.magnitude;
            foreach(float scale in new[]{1f,.8f,1.2f,1.5f})
            {
                var points=new List<Vector3>{a};int steps=Mathf.Max(4,Mathf.CeilToInt(length/.3f));
                for(int i=1;i<=steps;i++)
                {
                    float t=i/(float)steps,t2=t*t,t3=t2*t,t4=t3*t,t5=t4*t;
                    var p=b*(10*t3-15*t4+6*t5)+ta*(length*scale)*(t-6*t3+8*t4-3*t5)+tb*(length*scale)*(-4*t3+7*t4-3*t5);
                    Add(points,i==steps?b:p);
                }
                if(Finish(points,origin,end,supported,height,"curvature-checked quintic shallow merge",false,out result))return true;
            }
        }
        return false;
    }
    static void Approach(List<Vector3> points,Vector3 start,Vector3 end,Vector3 direction)
    {
        Vector3 d=end-start;float along=Vector3.Dot(d,direction);if(along<-.001f)return;
        var lateral=d-direction*along;int count=Mathf.Max(1,Mathf.CeilToInt(d.magnitude/.3f));
        for(int i=1;i<=count;i++){float t=i/(float)count;Add(points,i==count?end:start+direction*(along*t)+lateral*Smooth(t));}
    }
    static void Add(List<Vector3> points,Vector3 p){if((p-points[points.Count-1]).sqrMagnitude>.00000001f)points.Add(p);}
    static bool Finish(List<Vector3> local,Vector3 origin,Vector3 exactEnd,Func<Vector3,bool> supported,Func<Vector2,float> height,string method,bool shift,out Result result)
    {
        result=null;if(local.Count<2)return false;
        float radius=Radius(local);if(radius<MinimumRadius-.001f)return false;
        var points=new Vector3[local.Count];for(int i=0;i<points.Length;i++)
        {
            points[i]=local[i]+origin;
            if(height!=null)points[i].y=height(new Vector2(points[i].x,points[i].z));
        }
        points[0]=origin;points[points.Length-1]=exactEnd;
        // World-coordinate float quantization can reduce a locally valid
        // radius after serialization. Reject this candidate here so the solver
        // can try its remaining larger radii, rather than returning a shape
        // that a final lane-context check must subsequently discard.
        float worldRadius=Radius(points);if(worldRadius<MinimumRadius)return false;
        if(!Supported(points,supported))return false;
        result=new Result{Points=points,MinimumRadius=worldRadius,Method=method,LaneCentreApproach=shift};return true;
    }
    public static bool Supported(IReadOnlyList<Vector3> points,Func<Vector3,bool> support)
    {
        for(int i=1;i<points.Count;i++)
        {
            Vector3 a=points[i-1],b=points[i],d=Flat(b-a);float length=d.magnitude;if(length<.0001f)continue;
            Vector3 right=new Vector3(d.z,0,-d.x)/length;int steps=Mathf.Max(1,Mathf.CeilToInt(length/.5f));
            for(int k=0;k<=steps;k++)foreach(float side in new[]{-WheelHalfTrack,0,WheelHalfTrack})
                if(!support(Vector3.Lerp(a,b,k/(float)steps)+right*side))return false;
        }
        return true;
    }
    public static float Radius(IReadOnlyList<Vector3> points)
    {
        float minimum=float.PositiveInfinity;
        for(int i=1;i+1<points.Count;i++)
        {
            var a=Flat(points[i]-points[i-1]);var b=Flat(points[i+1]-points[i]);float aa=a.magnitude,bb=b.magnitude;
            if(aa<.0001f||bb<.0001f)continue;
            float angle=Mathf.Abs(Mathf.Atan2(Cross(a,b),Vector3.Dot(a,b)));
            if(angle<.001f)continue;
            float area2=Mathf.Abs(Cross(a,b));if(area2>.0000001f)minimum=Mathf.Min(minimum,aa*bb*(a+b).magnitude/(2*area2));
        }
        return minimum;
    }
}
