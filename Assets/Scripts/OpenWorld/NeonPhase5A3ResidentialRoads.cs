using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Streamed seven-road residential link with a triangular alternative route.
/// Ports end at the inner edge of the existing 14 m roads, not on their centreline.
/// The network provides directed lane candidates, not validated turn rules.</summary>
public static class NeonPhase5A3ResidentialRoads
{
    public const int ChunkX=3,ChunkZ=6;
    public const float Width=9f;
    private const float Y=NeonOpenWorldRoads.RoadHeight;
    private struct Segment { public Vector2 A,B; }
    private static readonly NeonPhase5ARoadNetwork.Network network=MakeNetwork();
    private static readonly List<Segment> segments=MakeSegments();
    private static readonly int[][] buckets=MakeBuckets();
    public static NeonPhase5ARoadNetwork.Network Network=>network;
    private static Vector3 V(float x,float z)=>new Vector3(x,Y,z);
    private static NeonPhase5ARoadNetwork.Network MakeNetwork()
    {
        var b=new NeonPhase5ARoadNetwork.Builder();
        Vector3 w=V(-1993f,1400f),e=V(-1007f,1600f),s=V(-1620f,1007f),n=V(-1380f,1993f);
        Vector3 a=V(-1650f,1430f),c=V(-1560f,1180f),d=V(-1400f,1550f);
        b.AddNode("p5a3:res:w",w,NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort)
         .AddNode("p5a3:res:e",e,NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort)
         .AddNode("p5a3:res:s",s,NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort)
         .AddNode("p5a3:res:n",n,NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort)
         .AddNode("p5a3:res:a",a).AddNode("p5a3:res:b",d).AddNode("p5a3:res:c",c);
        Add(b,"p5a3:res:west","p5a3:res:w","p5a3:res:a",w,a,13f,Vector3.right,Vector3.zero);
        Add(b,"p5a3:res:upper","p5a3:res:a","p5a3:res:b",a,d,-12f,Vector3.zero,Vector3.zero);
        Add(b,"p5a3:res:east","p5a3:res:b","p5a3:res:e",d,e,13f,Vector3.zero,Vector3.right);
        Add(b,"p5a3:res:south","p5a3:res:s","p5a3:res:c",s,c,7f,Vector3.forward,Vector3.zero);
        Add(b,"p5a3:res:left","p5a3:res:c","p5a3:res:a",c,a,-10f,Vector3.zero,Vector3.zero);
        Add(b,"p5a3:res:diagonal","p5a3:res:c","p5a3:res:b",c,d,10f,Vector3.zero,Vector3.zero);
        Add(b,"p5a3:res:north","p5a3:res:b","p5a3:res:n",d,n,12f,Vector3.zero,Vector3.forward);
        return b.Build();
    }
    private static void Add(NeonPhase5ARoadNetwork.Builder b,string id,string start,string end,Vector3 a,Vector3 z,float bend,Vector3 first,Vector3 last)
    {
        Vector3 delta=z-a, normal=new Vector3(-delta.z,0f,delta.x).normalized;
        Vector3 control=(a+z)*.5f+normal*bend;
        var samples=new Vector3[17];
        for(int i=0;i<samples.Length;i++)
        {
            float t=i/16f,u=1f-t;samples[i]=u*u*a+2f*u*t*control+t*t*z;
        }
        samples[0]=a;samples[16]=z;
        // Shared mouth is exactly perpendicular to the legacy road edge.
        if(first!=Vector3.zero)samples[1]=a+first*12f;
        if(last!=Vector3.zero)samples[15]=z-last*12f;
        b.AddRoad(id,start,end,NeonPhase5ARoadNetwork.RoadKind.Local,Width,1,false,samples);
    }
    private static List<Segment> MakeSegments()
    {
        var result=new List<Segment>();foreach(var r in network.Roads)for(int i=1;i<r.Centerline.Count;i++)
            result.Add(new Segment { A=new Vector2(r.Centerline[i-1].x,r.Centerline[i-1].z),B=new Vector2(r.Centerline[i].x,r.Centerline[i].z) });
        return result;
    }
    private static int Coord(float v,float origin)=>Mathf.Clamp(Mathf.FloorToInt((v-origin)/100f),0,9);
    private static int[][] MakeBuckets()
    {
        var bins=new List<int>[100];for(int i=0;i<bins.Length;i++)bins[i]=new List<int>();
        for(int i=0;i<segments.Count;i++)
        {
            var s=segments[i];int x0=Coord(Mathf.Min(s.A.x,s.B.x)-130f,-2000f),x1=Coord(Mathf.Max(s.A.x,s.B.x)+130f,-2000f);
            int z0=Coord(Mathf.Min(s.A.y,s.B.y)-130f,1000f),z1=Coord(Mathf.Max(s.A.y,s.B.y)+130f,1000f);
            for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)bins[z*10+x].Add(i);
        }
        var result=new int[100][];for(int i=0;i<bins.Length;i++)result[i]=bins[i].ToArray();return result;
    }
    /// <summary>Signed conservative world-space road and junction clearance.</summary>
    public static float Clearance(float x,float z)
    {
        if(x< -2000f||x> -1000f||z<1000f||z>2000f||float.IsNaN(x)||float.IsNaN(z))return float.PositiveInfinity;
        Vector2 p=new Vector2(x,z);float best=float.PositiveInfinity;
        int[] bin=buckets[Coord(z,1000f)*10+Coord(x,-2000f)];
        foreach(int i in bin)
        {
            var s=segments[i];Vector2 d=s.B-s.A;float t=Mathf.Clamp01(Vector2.Dot(p-s.A,d)/d.sqrMagnitude);
            best=Mathf.Min(best,(p-(s.A+t*d)).magnitude-Width*.5f);
        }
        foreach(var node in network.Nodes)if(node.Kind!=NeonPhase5ARoadNetwork.NodeKind.ExistingNetworkPort)
            best=Mathf.Min(best,Vector2.Distance(p,new Vector2(node.Position.x,node.Position.z))-30f);
        return best;
    }
    public static float GroundBlend(float x,float z)=>Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(30f,85f,Clearance(x,z)));
    public static bool LegacyPaintAtPort(float axis,float start,float end,bool vertical)
    {
        if(vertical)
            return (Mathf.Abs(axis+2000f)<.01f&&start<1418f&&end>1382f)||(Mathf.Abs(axis+1000f)<.01f&&start<1618f&&end>1582f);
        return (Mathf.Abs(axis-1000f)<.01f&&start< -1602f&&end> -1638f)||(Mathf.Abs(axis-2000f)<.01f&&start< -1362f&&end> -1398f);
    }
    public static GameObject BuildChunk(Transform parent,int x,int z,Material road,Material pavement,Material marking)
    {
        if(x!=ChunkX||z!=ChunkZ)return null;
        var result=NeonPhase5ARoadMeshes.Build(network,parent,road,pavement,marking,false);
        result.name="Phase 5A3 residential roads";return result;
    }
}
