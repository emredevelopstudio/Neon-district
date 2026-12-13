using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Optional source adapter: old worktrees without Neon Ring remain compilable.
// When installed, its existing access, pit and circuit surveys remain the sole
// geometry source. No raceway mesh, cache, material or driving system is changed.
public static partial class NeonEuropeanRoadNetwork
{
    static partial void AddAdditionalRoads(List<Spec> specs)
    {
        Type ring=Type.GetType("NeonRingCircuit, Assembly-CSharp");if(ring==null)return;
        const BindingFlags flags=BindingFlags.Public|BindingFlags.Static;
        var accessProperty=ring.GetProperty("AccessLine",flags);
        var lengthProperty=ring.GetProperty("Length",flags);
        var pitEndField=ring.GetField("PitEnd",flags);
        var pointMethod=ring.GetMethod("Point",flags,null,new[]{typeof(float)},null);
        var pitMethod=ring.GetMethod("PitPoint",flags,null,new[]{typeof(float)},null);
        var surfaceMethod=ring.GetMethod("Surface",flags,null,new[]{typeof(float),typeof(float)},null);
        if(accessProperty==null||lengthProperty==null||pitEndField==null||pointMethod==null||pitMethod==null||surfaceMethod==null)
            throw new InvalidOperationException("Installed Neon Ring source contract is incomplete");
        var access=(IReadOnlyList<Vector3>)accessProperty.GetValue(null);
        float length=(float)lengthProperty.GetValue(null),pitEnd=(float)pitEndField.GetValue(null);
        var point=(Func<float,Vector3>)Delegate.CreateDelegate(typeof(Func<float,Vector3>),pointMethod);
        var pit=(Func<float,Vector3>)Delegate.CreateDelegate(typeof(Func<float,Vector3>),pitMethod);
        var surface=(Func<float,float,Vector3>)Delegate.CreateDelegate(typeof(Func<float,float,Vector3>),surfaceMethod);
        Vector3[] Section(float a,float b,Func<float,Vector3> sample)
        {
            int count=Mathf.Max(1,Mathf.CeilToInt((b-a)/5f));var p=new Vector3[count+1];
            for(int i=0;i<=count;i++)p[i]=sample(Mathf.Lerp(a,b,i/(float)count));return p;
        }
        // Public access and the existing two-way pit service road stay on
        // right-hand lanes. The closed racing course follows its authored order.
        Add(specs,"neon-ring:access",access,10f,1,false,RoadKind.Access,1.75f);
        Add(specs,"neon-ring:pit:south",Section(0,100,pit),8f,1,false,RoadKind.Pit,1.75f);
        // The access joins the pit in the forward direction. A driver leaving
        // the forward-only circuit must turn around before taking it outward.
        // This explicit one-way loop stays on the wide asphalt before the pit
        // wall starts; it does not permit U-turns elsewhere in the road graph.
        // Its ends coincide with the existing pit/access junction at station 100.
        var exitTurn=new List<Vector3>();
        float Ease(float t)=>t*t*t*(t*(t*6f-15f)+10f);
        const float turnStation=120f, turnRadius=6.1f, inner=12.55f, outer=24.75f;
        for(int i=0;i<=24;i++)
        {
            float t=i/24f;
            exitTurn.Add(surface(Mathf.Lerp(100f,turnStation,t),Mathf.Lerp(23f,inner,Ease(t))));
        }
        for(int i=1;i<=40;i++)
        {
            float angle=Mathf.PI*i/40f;
            exitTurn.Add(surface(turnStation+turnRadius*Mathf.Sin(angle),18.65f-turnRadius*Mathf.Cos(angle)));
        }
        for(int i=1;i<=24;i++)
        {
            float t=i/24f;
            exitTurn.Add(surface(Mathf.Lerp(turnStation,100f,t),Mathf.Lerp(outer,23f,Ease(t))));
        }
        Add(specs,"neon-ring:exit-turn",exitTurn,2.4f,1,true,RoadKind.Pit,0f,2.4f);
        Add(specs,"neon-ring:pit:north",Section(100,pitEnd,pit),8f,1,false,RoadKind.Pit,1.75f);
        Add(specs,"neon-ring:circuit:pit",Section(0,pitEnd,point),13f,1,true,RoadKind.Circuit,0f);
        Add(specs,"neon-ring:circuit:loop",Section(pitEnd,length,point),13f,1,true,RoadKind.Circuit,0f);
    }
}
