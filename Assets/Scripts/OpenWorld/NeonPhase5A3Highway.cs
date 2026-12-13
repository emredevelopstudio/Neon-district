using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Streamed Autobahn 1.0. Its two carriageways are independent road
/// surfaces with a physical median. At both existing kilometre axes ramps end
/// against the legacy road edge; the main carriageways pass above those axes.
/// Local road intersections at the ramp ends are not certified AI manoeuvres.
/// </summary>
public static class NeonPhase5A3Highway
{
    public const float StartX=-3993f, EndX=3993f, Height=6f, Edge=11.75f;
    public const float LaneDashLength=6f, LaneDashPeriod=18f;
    public const int ChunkZ=7;
    public static readonly float[] Junctions={-2000f,1000f};
    private static readonly float[] bridgeAxes={-3000f,-2000f,-1000f,0f,1000f,2000f,3000f};
    private const float RoadY=NeonOpenWorldRoads.RoadHeight;
    public static float CenterZ(float x) => 2500f+60f*Mathf.Sin((x+3000f)*Mathf.PI/3000f);
    private static float Smooth(float t) { t=Mathf.Clamp01(t); return t*t*(3f-2f*t); }
    /// <summary>Continuous 6 m deck; terminal approaches descend over 320 m.</summary>
    public static float Lift(float x)
    {
        // A continuous deck avoids repeated 160 m crests at motorway speed.
        // Only the terminal connections descend, with zero slope at both ends.
        float endDistance=Mathf.Min(x-StartX,EndX-x);
        return Height*Smooth(endDistance/320f);
    }
    public static float HighwayY(float x)=>RoadY+Lift(x);
    /// <summary>World-space directed lane sample. side -1 travels east, +1 west; lane zero is inner.</summary>
    public static Vector3 LanePoint(float x,int side,int lane)
    {
        if((side!=-1&&side!=1)||lane<0||lane>1)throw new ArgumentOutOfRangeException();
        return new Vector3(x,HighwayY(x),CenterZ(x)+side*(3.625f+3.75f*lane));
    }
    /// <summary>Conservative signed corridor distance to highway and access ramps.</summary>
    public static float Clearance(float x,float z)
    {
        if(x<StartX-160f || x>EndX+160f || z<2150f || z>2850f) return float.PositiveInfinity;
        float cx=Mathf.Clamp(x,StartX,EndX), dz=Mathf.Abs(z-CenterZ(cx))-Edge-3f;
        float dx=Mathf.Abs(x-cx);
        float best=dx>0f?Mathf.Sqrt(dx*dx+Mathf.Max(0f,dz)*Mathf.Max(0f,dz)):dz;
        // Exclude props from the complete purpose-shaped tunnel hills.
        foreach(var tunnel in NeonAutobahnScenery.Tunnels)
        {
            float ex=Mathf.Max(tunnel.Start-15f-x,x-tunnel.End-15f);
            float ez=Mathf.Abs(z-CenterZ(cx))-160f;
            best=Mathf.Min(best,Mathf.Max(ex,ez));
        }
        best=Mathf.Min(best,NeonAutobahnConnections.Clearance(x,z));
        return best;
    }
    public static float GroundBlend(float x,float z) => Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(32f,90f,Clearance(x,z)));

    public static bool LegacyPaintAtRamp(float axis,float start,float end,bool vertical)
    {
        if(!vertical) return false;
        foreach(float j in Junctions)
        {
            if(Mathf.Abs(axis-j)>.01f) continue;
            foreach(int side in new[]{-1,1})
            {
                float z=CenterZ(j)+side*(NeonAutobahnConnections.PortOffset);
                if(start<z+20f&&end>z-20f) return true;
            }
        }
        return false;
    }

    private sealed class Builder
    {
        private readonly Vector3 origin;
        private readonly List<Vector3> v=new List<Vector3>();
        private readonly List<int> tri=new List<int>();
        private readonly List<Vector2> uv=new List<Vector2>();
        public Builder(Vector3 o){origin=o;}
        private void Add(Vector3 p){v.Add(p-origin);uv.Add(new Vector2(p.x/3f,p.z/3f));}
        public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            int i=v.Count; Add(a);Add(b);Add(c);Add(d);
            tri.Add(i);tri.Add(i+2);tri.Add(i+1);tri.Add(i+1);tri.Add(i+2);tri.Add(i+3);
        }
        public void QuadDown(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            int i=v.Count; Add(a);Add(b);Add(c);Add(d);
            tri.Add(i);tri.Add(i+1);tri.Add(i+2);tri.Add(i+1);tri.Add(i+3);tri.Add(i+2);
        }
        // Visual side only: own UVs preserve vertical texture variation.
        public void TerrainFace(Vector3 topA,Vector3 topB,Vector3 bottomA,Vector3 bottomB,int side)
        {
            int i=v.Count;
            if(side>0){EdgeVertex(topA);EdgeVertex(topB);EdgeVertex(bottomA);EdgeVertex(bottomB);}
            else{EdgeVertex(topB);EdgeVertex(topA);EdgeVertex(bottomB);EdgeVertex(bottomA);}
            tri.Add(i);tri.Add(i+2);tri.Add(i+1);tri.Add(i+1);tri.Add(i+2);tri.Add(i+3);
        }
        private void EdgeVertex(Vector3 p){v.Add(p-origin);uv.Add(new Vector2(p.x/3f,p.y/3f));}
        // Closed box, including underside, used for barriers and bridge piers.
        public void Box(Vector3 center,Vector3 size)
        {
            Vector3 h=size*.5f; float x=center.x,y=center.y,z=center.z;
            Vector3 p0=new Vector3(x-h.x,y-h.y,z-h.z),p1=new Vector3(x+h.x,y-h.y,z-h.z),p2=new Vector3(x-h.x,y-h.y,z+h.z),p3=new Vector3(x+h.x,y-h.y,z+h.z);
            Vector3 p4=new Vector3(x-h.x,y+h.y,z-h.z),p5=new Vector3(x+h.x,y+h.y,z-h.z),p6=new Vector3(x-h.x,y+h.y,z+h.z),p7=new Vector3(x+h.x,y+h.y,z+h.z);
            Quad(p4,p5,p6,p7);Quad(p2,p3,p0,p1);Quad(p0,p1,p4,p5);Quad(p3,p2,p7,p6);Quad(p2,p0,p6,p4);Quad(p1,p3,p5,p7);
        }
        // Closed barrier segment with matching end sections on the road profile.
        public void RoadAlignedBox(float x0,float x1,float z0,float z1,float y0,float y1,float width,float height)
        {
            float half=width*.5f;
            Vector3 p0=new Vector3(x0,y0,z0-half),p1=new Vector3(x1,y1,z1-half),p2=new Vector3(x0,y0,z0+half),p3=new Vector3(x1,y1,z1+half);
            Vector3 p4=new Vector3(x0,y0+height,z0-half),p5=new Vector3(x1,y1+height,z1-half),p6=new Vector3(x0,y0+height,z0+half),p7=new Vector3(x1,y1+height,z1+half);
            Quad(p4,p5,p6,p7);Quad(p2,p3,p0,p1);Quad(p0,p1,p4,p5);Quad(p3,p2,p7,p6);Quad(p2,p0,p6,p4);Quad(p1,p3,p5,p7);
        }
        public Mesh Mesh(string name)
        {
            var m=new Mesh{name=name,indexFormat=v.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            m.SetVertices(v);m.SetUVs(0,uv);m.SetTriangles(tri,0);m.RecalculateNormals();m.RecalculateTangents();m.RecalculateBounds(); return m;
        }
    }
    private static Vector3 P(float x,float z,float y) => new Vector3(x,y,z);
    private static void Strip(Builder b,float a,float c,float z0a,float z0b,float z1a,float z1b,float ya,float yb)
    { b.Quad(P(a,z0a,ya),P(c,z0b,yb),P(a,z1a,ya),P(c,z1b,yb)); }
    // Keep the external barrier open only while an on/off lane actually
    // touches the highway. Reinstate it once the ramp has a 1 m gore gap.
    internal static bool HasOuterRail(float x) =>
        !NeonAutobahnConnections.Opening(x) &&
        !NeonAutobahnScenery.TryTunnel(new Vector3(x, HighwayY(x) + 1f, CenterZ(x) + 6f), out _);
    private static bool FarFromLegacyAxis(float x)
    {
        foreach(float axis in bridgeAxes) if(Mathf.Abs(x-axis)<=25f) return false;
        return true;
    }
    private static bool ParallelRamp(float x)
    {
        return NeonAutobahnConnections.Parallel(x);
    }
    private static void DashedLine(Builder paint,float a,float b,float za,float zb,float ya,float yb,float lateral,float width)
    {
        // Clip paint inside the original road triangles. Dash boundaries must
        // not change the five-metre road/collision tessellation or chunk phase.
        float first=StartX+Mathf.Floor((a-StartX)/LaneDashPeriod)*LaneDashPeriod;
        for(float station=first;station<b;station+=LaneDashPeriod)
        {
            float from=Mathf.Max(a,station),to=Mathf.Min(b,station+LaneDashLength);
            if(to-from<.0001f)continue;
            float t0=(from-a)/(b-a),t1=(to-a)/(b-a);
            float z0=Mathf.Lerp(za,zb,t0)+lateral,z1=Mathf.Lerp(za,zb,t1)+lateral;
            Strip(paint,from,to,z0-width*.5f,z1-width*.5f,z0+width*.5f,z1+width*.5f,
                Mathf.Lerp(ya,yb,t0)+.003f,Mathf.Lerp(ya,yb,t1)+.003f);
        }
    }
    private static void MainRoad(Builder road,Builder markings,Builder barrier,Builder outerRail,Builder supports,Builder groundEdge,float x0,float x1)
    {
        var cuts=new List<float>(8);var heights=new Dictionary<Vector2,float>();
        for(float x=x0;x<x1-.001f;)
        {
            float next=Mathf.Min((Mathf.Floor(x/5f)+1f)*5f,x1),z=CenterZ(x),zn=CenterZ(next),y=HighwayY(x),yn=HighwayY(next);
            Strip(road,x,next,z-Edge,zn-Edge,z-1f,zn-1f,y,yn);
            Strip(road,x,next,z+1f,zn+1f,z+Edge,zn+Edge,y,yn);
            Strip(road,x,next,z-1f,zn-1f,z+1f,zn+1f,y,yn);
            if(FreeGroundSegment(x,next,y,yn))
            {
                BuildGroundEdge(groundEdge,new Vector3(x,y,z-Edge),new Vector3(next,yn,zn-Edge),-1,cuts,heights);
                BuildGroundEdge(groundEdge,new Vector3(x,y,z+Edge),new Vector3(next,yn,zn+Edge),1,cuts,heights);
            }
            // Lane-divider dashes and continuous road-edge lines; dash phase is world stable.
            foreach(float s in new[]{-1f,1f})
            {
                Strip(markings,x,next,z+s*1.75f-.075f,zn+s*1.75f-.075f,z+s*1.75f+.075f,zn+s*1.75f+.075f,y+.003f,yn+.003f);
                DashedLine(markings,x,next,z,zn,y,yn,s*5.5f,.16f);
                // The shoulder line becomes dashed alongside a merge/diverge lane.
                if(!ParallelRamp((x+next)*.5f))
                    Strip(markings,x,next,z+s*9.25f-.07f,zn+s*9.25f-.07f,z+s*9.25f+.07f,zn+s*9.25f+.07f,y+.003f,yn+.003f);
                else DashedLine(markings,x,next,z,zn,y,yn,s*9.25f,.14f);
            }
            // Median is a physical barrier. Outer rail openings permit on/off ramps.
            float mid=(x+next)*.5f, mz=CenterZ(mid),my=HighwayY(mid);
            if(mid>StartX+45f&&mid<EndX-45f)barrier.RoadAlignedBox(x,next,z,zn,y,yn,1f,.8f);
            if(HasOuterRail(mid)) foreach(float side in new[]{-1f,1f})
            {
                outerRail.RoadAlignedBox(x,next,z+side*(Edge+.25f),zn+side*(Edge+.25f),y+.35f,yn+.35f,.16f,.4f);
                if(Mathf.FloorToInt(x/5f)%4==0)outerRail.Box(new Vector3(x,y+.4f,z+side*(Edge+.25f)),new Vector3(.14f,.8f,.14f));
            }
            // The underside has downward-facing collision and clears old roads.
            if(Lift(mid)>.5f)
            {
                foreach(int side in new[]{-1,1})
                    supports.TerrainFace(P(x,z+side*Edge,y),P(next,zn+side*Edge,yn),P(x,z+side*Edge,y-.35f),P(next,zn+side*Edge,yn-.35f),side);
                supports.QuadDown(P(x,z-Edge,y-.35f),P(next,zn-Edge,yn-.35f),P(x,z+Edge,y-.35f),P(next,zn+Edge,yn-.35f));
            }
            // Piers remain in the median and never block the older axes below.
            if(Lift(mid)>1f && Mathf.FloorToInt(mid/5f)%16==0 && FarFromLegacyAxis(mid))
                supports.Box(new Vector3(mid,(my-.3f-.2f)*.5f,mz),new Vector3(1.2f,Mathf.Max(.1f,my-.3f+.2f),1.2f));
            x=next;
        }
    }
    // Test complete source intervals, including their endpoints. No segment
    // touches an old kilometre axis, bridge or ramp protection interval.
    private static bool FreeGroundSegment(float a,float b,float ya,float yb)
    {
        if(ya!=RoadY||yb!=RoadY||HighwayY((a+b)*.5f)!=RoadY)return false;
        for(int axis=-4000;axis<=4000;axis+=1000)
            if(a<=axis+200f&&b>=axis-200f)return false;
        foreach(float axis in Junctions)
            if(a<=axis+420f&&b>=axis-420f)return false;
        return true;
    }
    private static void GroundGridCuts(List<float> cuts,float a,float b)
    {
        if(Mathf.Abs(b-a)<.00001f)return;
        float lo=Mathf.Min(a,b),hi=Mathf.Max(a,b);
        for(int k=Mathf.FloorToInt(lo/20f)+1;k*20f<hi;k++)
        {
            float t=(k*20f-a)/(b-a);if(t>.000001f&&t<.999999f)cuts.Add(t);
        }
    }
    private static float GroundAt(Vector3 p,Dictionary<Vector2,float> cache)
    {
        var key=new Vector2(p.x,p.z);
        if(!cache.TryGetValue(key,out float h)){h=OpenWorldLandscape.GroundSurfaceHeight(p.x,p.z);cache.Add(key,h);}
        return h;
    }
    // The road edge is a straight segment between the actual 10 m source
    // vertices; the ground is piecewise planar on the 20 m terrain mesh.
    private static void BuildGroundEdge(Builder builder,Vector3 a,Vector3 b,int side,
        List<float> cuts,Dictionary<Vector2,float> heights)
    {
        cuts.Clear();cuts.Add(0f);cuts.Add(1f);
        GroundGridCuts(cuts,a.x,b.x);GroundGridCuts(cuts,a.z,b.z);GroundGridCuts(cuts,a.x+a.z,b.x+b.z);cuts.Sort();
        float previous=cuts[0];
        for(int i=1;i<cuts.Count;i++)
        {
            float next=cuts[i];if(next-previous<.000001f)continue;
            Vector3 ta=Vector3.Lerp(a,b,previous),tb=Vector3.Lerp(a,b,next);
            float ga=GroundAt(ta,heights),gb=GroundAt(tb,heights);
            // Never generate an inverted or non-finite face through terrain.
            if(!float.IsNaN(ga)&&!float.IsInfinity(ga)&&!float.IsNaN(gb)&&!float.IsInfinity(gb)&&
               ga<ta.y-.001f&&gb<tb.y-.001f&&new Vector2(tb.x-ta.x,tb.z-ta.z).sqrMagnitude>.00000001f)
                builder.TerrainFace(ta,tb,new Vector3(ta.x,ga-.02f,ta.z),new Vector3(tb.x,gb-.02f,tb.z),side);
            previous=next;
        }
    }
    private static void AddChild(Transform parent,string name,Mesh mesh,Material mat,bool collision,NeonPhase5A3HighwayOwner owner)
    {
        owner.Own(mesh); var go=new GameObject(name);go.transform.SetParent(parent,false);
        go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=mat;
        if(collision&&mesh.vertexCount>0)go.AddComponent<MeshCollider>().sharedMesh=mesh;
    }
    public static void BuildChunk(Transform parent,int x,int z,Material asphalt,Material marking,Material barrierMaterial)
    {
        IEnumerator work=BuildChunkIncremental(parent,x,z,asphalt,marking,barrierMaterial);
        try{while(work.MoveNext()){}}
        finally{(work as IDisposable)?.Dispose();}
    }
    // The synchronous authoring path consumes this exact iterator. Yield only
    // between completed numerical/mesh steps; geometry and station order agree.
    public static IEnumerator BuildChunkIncremental(Transform parent,int x,int z,Material asphalt,Material marking,Material barrierMaterial)
    {
        if(z!=ChunkZ||x<1||x>8)yield break;
        if(parent.Find("Phase 5A3 motorway "+x+","+z)!=null)yield break;
        float chunkX=NeonOpenWorldRoads.WorldMin+x*1000f,chunkZ=NeonOpenWorldRoads.WorldMin+z*1000f;
        float start=Mathf.Max(StartX,chunkX),end=Mathf.Min(EndX,chunkX+1000f);if(end<=start)yield break;
        var root=new GameObject("Phase 5A3 motorway "+x+","+z);root.transform.SetParent(parent,false);
        var owner=root.AddComponent<NeonPhase5A3HighwayOwner>();
        var origin=new Vector3(chunkX,0f,chunkZ);
        asphalt=NeonRoadSurface.Shared;
        var concrete=new Material(Resources.Load<Material>("NeonAutobahn20/Concrete")){name="A7 median concrete",color=new Color(.48f,.5f,.51f)};
        concrete.SetTexture("_BaseMap",null);concrete.SetTexture("_BumpMap",null);concrete.DisableKeyword("_NORMALMAP");concrete.DisableKeyword("_EMISSION");concrete.SetColor("_EmissionColor",Color.black);owner.Own(concrete);
        var steel=new Material(concrete){name="A7 guardrail steel",color=new Color(.55f,.60f,.62f)};steel.SetFloat("_Metallic",.7f);steel.SetFloat("_Smoothness",.48f);owner.Own(steel);
        yield return "Motorway materials";
        // Short render/collision sections permit frustum culling inside the
        // existing kilometre chunk. Source stations are globally aligned.
        for(float a=start;a<end;)
        {
            float b=Mathf.Min((Mathf.Floor(a/125f)+1f)*125f,end);
            var road=new Builder(origin);var paint=new Builder(origin);var rail=new Builder(origin);
            var outerRail=new Builder(origin);var support=new Builder(origin);var groundEdge=new Builder(origin);
            MainRoad(road,paint,rail,outerRail,support,groundEdge,a,b);
            yield return "Motorway section geometry";
            AddChild(root.transform,"Motorway carriageways and ramps",road.Mesh("A7 deck "+a),asphalt,true,owner);
            yield return "Motorway section deck";
            if(marking!=null){AddChild(root.transform,"Motorway markings",paint.Mesh("A7 markings "+a),marking,false,owner);yield return "Motorway section paint";}
            AddChild(root.transform,"Motorway barriers",rail.Mesh("A7 barriers "+a),concrete,true,owner);
            yield return "Motorway section median";
            var safetyMesh=outerRail.Mesh("A7 steel guardrails "+a);
            AddChild(root.transform,"Motorway barriers",safetyMesh,steel,true,owner);
            // The existing simple collision envelope remains; the imported W-profile supplies the visible steel.
            if(Resources.Load<Mesh>("NeonAutobahn20/WBeam")!=null)root.transform.GetChild(root.transform.childCount-1).GetComponent<MeshRenderer>().enabled=false;
            yield return "Motorway section guardrails";
            AddChild(root.transform,"Motorway supports",support.Mesh("A7 supports "+a),concrete,true,owner);
            yield return "Motorway section supports";
            a=b;
        }
        IEnumerator connections=NeonAutobahnConnections.BuildIncremental(root.transform,origin,start,end,asphalt,marking,steel,concrete,owner);
        try{while(connections.MoveNext())yield return connections.Current;}
        finally{(connections as IDisposable)?.Dispose();}
        IEnumerator scenery=NeonAutobahnScenery.BuildIncremental(root.transform,origin,start,end,asphalt,marking,owner);
        try{while(scenery.MoveNext())yield return scenery.Current;}
        finally{(scenery as IDisposable)?.Dispose();}
        IEnumerator furniture=NeonAutobahn20Furniture.BuildIncremental(root.transform,origin,start,end,owner);
        try{while(furniture.MoveNext())yield return furniture.Current;}
        finally{(furniture as IDisposable)?.Dispose();}
    }
}
[ExecuteAlways]
public sealed class NeonPhase5A3HighwayOwner:MonoBehaviour
{
    private readonly List<Mesh> meshes=new List<Mesh>();
    private readonly List<Material> materials=new List<Material>();
    public void Own(Mesh m){meshes.Add(m);}
    public void Own(Material m){materials.Add(m);}
    private void OnDestroy()
    {
        foreach(Mesh m in meshes)if(m!=null){if(Application.isPlaying)Destroy(m);else DestroyImmediate(m);}
        foreach(Material m in materials)if(m!=null){if(Application.isPlaying)Destroy(m);else DestroyImmediate(m);}
        meshes.Clear();materials.Clear();
    }
}
