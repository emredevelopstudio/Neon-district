using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Shared metre-space geometry for the eight streamed right-hand motorway ramps.</summary>
public static class NeonAutobahnConnections
{
    public const float Reach=650f, ParallelLength=250f, PortOffset=231.75f, Width=7f;
    const int Samples=180;
    public static bool Entry(int side,bool before)=>side<0?!before:before;
    static float S(float t){t=Mathf.Clamp01(t);return t*t*t*(t*(t*6f-15f)+10f);}
    // u always increases from the motorway towards the old road, regardless of traffic direction.
    public static Vector3 Raw(float axis,int side,bool before,float u)
    {
        u=Mathf.Clamp01(u);float sign=before?-1f:1f,s=u*Reach;
        if(s<=ParallelLength)
        {
            float x=axis+sign*(Reach-s),w=Width*S(s/100f);
            return new Vector3(x,NeonPhase5A3Highway.HighwayY(x),NeonPhase5A3Highway.CenterZ(x)+side*(NeonPhase5A3Highway.Edge+w*.5f));
        }
        float t=(s-ParallelLength)/(Reach-ParallelLength),x0=axis+sign*400f;
        Vector3 a=new Vector3(x0,0,NeonPhase5A3Highway.CenterZ(x0)+side*15.25f);
        float dz=(NeonPhase5A3Highway.CenterZ(x0+.5f)-NeonPhase5A3Highway.CenterZ(x0-.5f));
        Vector3 b=a+new Vector3(-sign*170f,0,-sign*170f*dz);
        Vector3 d=new Vector3(axis+sign*3.5f,0,NeonPhase5A3Highway.CenterZ(axis)+side*PortOffset);
        Vector3 c=d-Vector3.forward*(side*140f);
        float q=1-t;Vector3 p=q*q*q*a+3*q*q*t*b+3*q*t*t*c+t*t*t*d;
        // Finish the descent before entering the unchanged ground-road footprint.
        p.y=Mathf.Lerp(NeonPhase5A3Highway.HighwayY(x0),NeonOpenWorldRoads.RoadHeight,S(t/.82f));return p;
    }
    public static Vector3 Driving(float axis,int side,bool before,float u)
    {
        Vector3 p=Raw(axis,side,before,u);float s=Mathf.Clamp01(u)*Reach;
        if(s<=ParallelLength)p.z=NeonPhase5A3Highway.CenterZ(p.x)+side*Mathf.Lerp(7.375f,15.25f,S(s/ParallelLength));
        return p;
    }
    // Compatibility: the graph's t follows increasing X, not traffic direction.
    public static Vector3 Point(float axis,int side,bool before,float t)=>Driving(axis,side,before,before?t:1-t);
    /// <summary>160 m forward-only lane-change trajectory, shared by GPS and the future traffic inventory.</summary>
    public static Vector3 ChangeLane(float station,int side,int fromLane,float t)
    {
        t=Mathf.Clamp01(t);float x=station+(side<0?1:-1)*Mathf.Lerp(-80,80,t);
        return Vector3.Lerp(NeonPhase5A3Highway.LanePoint(x,side,fromLane),NeonPhase5A3Highway.LanePoint(x,side,1-fromLane),S(t));
    }
    public static Vector3 Port(float axis,int side,bool before)=>Raw(axis,side,before,1f);
    static Vector3 Right(float axis,int side,bool before,float u)
    {
        var d=Raw(axis,side,before,Mathf.Min(1,u+.0005f))-Raw(axis,side,before,Mathf.Max(0,u-.0005f));d.y=0;
        return Vector3.Cross(Vector3.up,d.normalized);
    }
    public static bool Opening(float x)
    {
        foreach(float a in NeonPhase5A3Highway.Junctions)if(Mathf.Abs(x-a)>=365f&&Mathf.Abs(x-a)<=Reach)return true;
        return false;
    }
    public static bool Parallel(float x)
    {
        foreach(float a in NeonPhase5A3Highway.Junctions)if(Mathf.Abs(x-a)>=400f&&Mathf.Abs(x-a)<=Reach)return true;
        return false;
    }
    static readonly List<Vector3[]> corridors=CreateCorridors();
    static List<Vector3[]> CreateCorridors()
    {
        var result=new List<Vector3[]>();foreach(float a in NeonPhase5A3Highway.Junctions)foreach(int side in new[]{-1,1})foreach(bool b in new[]{true,false})
        {var line=new Vector3[65];for(int i=0;i<line.Length;i++)line[i]=Raw(a,side,b,i/64f);result.Add(line);}return result;
    }
    public static float Clearance(float x,float z)
    {
        float best=float.PositiveInfinity;Vector2 p=new Vector2(x,z);
        foreach(var line in corridors)
        {
            if(Mathf.Abs(x-line[0].x)>Reach+30f)continue;
            for(int i=1;i<line.Length;i++)
            {Vector2 a=new Vector2(line[i-1].x,line[i-1].z),d=new Vector2(line[i].x,line[i].z)-a;
             float t=Mathf.Clamp01(Vector2.Dot(p-a,d)/Mathf.Max(.001f,d.sqrMagnitude));best=Mathf.Min(best,Vector2.Distance(p,a+d*t)-8f);}
        }return best;
    }
    sealed class MeshBatch
    {
        readonly List<Vector3> v=new List<Vector3>();readonly List<int> tr=new List<int>();readonly List<Vector2> uv=new List<Vector2>();readonly Vector3 origin;
        public MeshBatch(Vector3 o){origin=o;}
        public void Polygon(List<Vector3> poly)
        {
            if(poly.Count<3)return;int n=v.Count;foreach(var p in poly){v.Add(p-origin);uv.Add(new Vector2(p.x/3,p.z/3));}
            for(int i=1;i<poly.Count-1;i++){tr.Add(n);bool up=Vector3.Cross(poly[i]-poly[0],poly[i+1]-poly[0]).y>=0;tr.Add(n+(up?i:i+1));tr.Add(n+(up?i+1:i));}
        }
        public void Box(Vector3 a,Vector3 b,Vector3 r,float width,float low,float high)
        {
            Vector3[] p={a-r*width/2+Vector3.up*low,b-r*width/2+Vector3.up*low,a+r*width/2+Vector3.up*low,b+r*width/2+Vector3.up*low,
                a-r*width/2+Vector3.up*high,b-r*width/2+Vector3.up*high,a+r*width/2+Vector3.up*high,b+r*width/2+Vector3.up*high};
            Face(p[4],p[5],p[6],p[7]);Face(p[2],p[3],p[0],p[1]);Face(p[0],p[1],p[4],p[5]);Face(p[3],p[2],p[7],p[6]);Face(p[2],p[0],p[6],p[4]);Face(p[1],p[3],p[5],p[7]);
        }
        void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {int n=v.Count;foreach(var p in new[]{a,b,c,d}){v.Add(p-origin);uv.Add(new Vector2(p.x*.2f,(p.y+p.z)*.2f));}tr.AddRange(new[]{n,n+2,n+1,n+1,n+2,n+3});}
        public void Finish(Transform root,string name,Material material,bool collision,NeonPhase5A3HighwayOwner owner)
        {
            if(v.Count==0)return;var m=new Mesh{name=name,indexFormat=v.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};m.SetVertices(v);m.SetUVs(0,uv);m.SetTriangles(tr,0);m.RecalculateNormals();m.RecalculateTangents();m.RecalculateBounds();owner.Own(m);
            var go=new GameObject(name);go.transform.SetParent(root,false);go.AddComponent<MeshFilter>().sharedMesh=m;go.AddComponent<MeshRenderer>().sharedMaterial=material;if(collision)go.AddComponent<MeshCollider>().sharedMesh=m;
        }
    }
    static List<Vector3> Clip(List<Vector3> p,float bound,bool minimum)
    {
        var o=new List<Vector3>();if(p.Count==0)return o;var a=p[p.Count-1];bool ia=minimum?a.x>=bound:a.x<=bound;
        foreach(var b in p){bool ib=minimum?b.x>=bound:b.x<=bound;if(ia!=ib)o.Add(Vector3.Lerp(a,b,(bound-a.x)/(b.x-a.x)));if(ib)o.Add(b);a=b;ia=ib;}return o;
    }
    static List<Vector3> Surface(float axis,int side,bool before,float u,float next,float offset=0,float lineWidth=0)
    {
        Vector3 a=Raw(axis,side,before,u),b=Raw(axis,side,before,next),ra=Right(axis,side,before,u),rb=Right(axis,side,before,next);
        float wa=lineWidth>0?lineWidth:Width*S(u*Reach/100),wb=lineWidth>0?lineWidth:Width*S(next*Reach/100);
        return new List<Vector3>{a+ra*(offset-wa/2),b+rb*(offset-wb/2),b+rb*(offset+wb/2),a+ra*(offset+wa/2)};
    }
    public static void Build(Transform root,Vector3 origin,float start,float end,Material asphalt,Material paint,Material steel,Material concrete,NeonPhase5A3HighwayOwner owner)
    {
        IEnumerator work=BuildIncremental(root,origin,start,end,asphalt,paint,steel,concrete,owner);
        try{while(work.MoveNext()){}}
        finally{(work as IDisposable)?.Dispose();}
    }
    public static IEnumerator BuildIncremental(Transform root,Vector3 origin,float start,float end,Material asphalt,Material paint,Material steel,Material concrete,NeonPhase5A3HighwayOwner owner)
    {
        foreach(float axis in NeonPhase5A3Highway.Junctions)foreach(int side in new[]{-1,1})foreach(bool before in new[]{true,false})
        {
            // Raw ramp X remains between its axis and the 650m tip. Surface,
            // paint and rail widths extend less than 8m beyond that interval.
            // Rejected ramps previously produced no triangles or objects.
            float tip=axis+(before?-Reach:Reach);
            if(Mathf.Max(axis,tip)+8f<start||Mathf.Min(axis,tip)-8f>end)continue;
            var road=new MeshBatch(origin);var lines=new MeshBatch(origin);var rails=new MeshBatch(origin);var baseMesh=new MeshBatch(origin);
            for(int i=0;i<Samples;i++)
            {
                if(i>0&&i%24==0)yield return "Motorway ramp geometry";
                float u=i/(float)Samples,n=(i+1f)/Samples;var a=Raw(axis,side,before,u);var b=Raw(axis,side,before,n);
                var p=Clip(Clip(Surface(axis,side,before,u,n),start,true),end,false);
                // The old 14 m road owns its footprint. No overlapping collision skins.
                p=Clip(p,axis+(before?-7f:7f),!before);road.Polygon(p);
                if(a.x<start||a.x>=end)continue;
                if(u*Reach>115f&&Mathf.Abs(a.x-axis)>12f)
                {
                    foreach(float edge in new[]{-1f,1f})
                    {
                        var line=Surface(axis,side,before,u,n,edge*3.20f,.12f);
                        if(u*Reach>ParallelLength+35f || (i/4)%2==0)
                            NeonRoadPaintProjection.Project(line,p,.003f,lines.Polygon);
                    }
                }
                if(u*Reach>100f&&Mathf.Abs(a.x-axis)>22f&&Mathf.Abs(b.x-axis)>22f)
                {
                    var ra=Right(axis,side,before,u);var rb=Right(axis,side,before,n);
                    foreach(float edge in new[]{-1f,1f})
                    {
                        var qa=a+ra*(edge*3.72f);var qb=b+rb*(edge*3.72f);
                        if(Mathf.Abs(qa.z-NeonPhase5A3Highway.CenterZ(qa.x))<NeonPhase5A3Highway.Edge+1f)continue;
                        rails.Box(qa,qb,ra,.16f,.32f,.78f);
                        baseMesh.Box(qa,qb,ra,.22f,-.3f,0f);
                        if(i%9==0&&a.y>1f)baseMesh.Box(qa,qa+(b-a).normalized*.45f,ra,.45f,-a.y,.0f);
                    }
                }
            }
            string id=axis+" "+side+" "+before;
            road.Finish(root,"Motorway 2.0 connected ramp "+id,asphalt,true,owner);yield return "Motorway ramp deck";
            lines.Finish(root,"A7 ramp edge markings "+id,paint,false,owner);yield return "Motorway ramp paint";
            rails.Finish(root,"A7 ramp safety rails "+id,steel,true,owner);yield return "Motorway ramp rails";
            baseMesh.Finish(root,"A7 ramp edge beams "+id,concrete,true,owner);yield return "Motorway ramp supports";
        }
    }
    public static void AppendMap(List<Vector2> target)
    {
        foreach(float axis in NeonPhase5A3Highway.Junctions)foreach(int side in new[]{-1,1})foreach(bool before in new[]{true,false})for(int i=0;i<Samples;i++)
        {var p=Surface(axis,side,before,i/(float)Samples,(i+1f)/Samples);for(int k=1;k<p.Count-1;k++)foreach(var v in new[]{p[0],p[k],p[k+1]})target.Add(new Vector2(v.x,v.z));}
    }
}
