using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>White directional arrows derived from permitted lane movements.
/// Chunk-owned visual paint only; existing road surfaces/colliders are retained.</summary>
public static class NeonEuropeanRoadMarkings
{
    public static void BuildChunk(Transform parent,int x,int z,Material paint)
    {
        var mesh=new Paint(x,z);var network=NeonEuropeanRoadNetwork.Shared;
        var exits=new Dictionary<string,List<NeonEuropeanRoadNetwork.Movement>>();
        foreach(var m in network.Movements)
        {
            if(!exits.TryGetValue(m.From.Id,out var list))exits.Add(m.From.Id,list=new List<NeonEuropeanRoadNetwork.Movement>());
            list.Add(m);
        }
        foreach(var lane in network.Lanes)
        {
            float length=NeonEuropeanRoadNetwork.Length(lane.Points);if(length<12f)continue;
            var road=lane.Road;
            if(road.SourceId==NeonMotorsportTurningHead.TurnId)continue;
            if(road.Kind==NeonEuropeanRoadNetwork.RoadKind.Circuit||road.Kind==NeonEuropeanRoadNetwork.RoadKind.Pit)continue;
            if(road.Kind==NeonEuropeanRoadNetwork.RoadKind.Motorway||road.Kind==NeonEuropeanRoadNetwork.RoadKind.Ramp||road.Kind==NeonEuropeanRoadNetwork.RoadKind.Roundabout)
            {
                float step=road.Kind==NeonEuropeanRoadNetwork.RoadKind.Motorway?400f:100f;
                for(float d=Mathf.Min(length*.5f,40f);d<length-5f;d+=step)mesh.Arrow(lane.Points,d,NeonEuropeanRoadNetwork.Turn.Straight);
                if(road.Kind==NeonEuropeanRoadNetwork.RoadKind.Ramp&&road.SourceId.EndsWith(":exit",System.StringComparison.Ordinal))mesh.Yield(lane.Points,length-7f);
            }
            else if(exits.TryGetValue(lane.Id,out var moves))
            {
                var turns=new HashSet<NeonEuropeanRoadNetwork.Turn>();
                bool yield=false;
                foreach(var move in moves)
                {
                    if(move.To.Road.SourceId==NeonMotorsportTurningHead.TurnId)continue;
                    if(move.Direction==NeonEuropeanRoadNetwork.Turn.LaneChange)continue;
                    if(turns.Add(move.Direction))mesh.Arrow(lane.Points,length-6f,move.Direction);
                    if(move.Rule==NeonEuropeanRoadNetwork.Priority.YieldToCirculating||move.Rule==NeonEuropeanRoadNetwork.Priority.PublicRoad)
                        yield=true;
                }
                if(yield)mesh.Yield(lane.Points,length-1f);
            }
        }
        var signedLanes=new HashSet<string>();
        foreach(var m in network.Movements)
        {
            if(m.From.Road.SourceId==NeonMotorsportTurningHead.TurnId||m.To.Road.SourceId==NeonMotorsportTurningHead.TurnId)continue;
            if(m.Rule==NeonEuropeanRoadNetwork.Priority.YieldToCirculating)
                RoundaboutSign(parent,x,z,m.From);
            else if(m.Rule==NeonEuropeanRoadNetwork.Priority.PublicRoad&&signedLanes.Add(m.From.Id))
                RoundaboutSign(parent,x,z,m.From,false);
        }
        Mesh result=mesh.Build();if(result.vertexCount==0){Object.DestroyImmediate(result);return;}
        var go=new GameObject("European traffic direction arrows");go.transform.SetParent(parent,false);
        go.AddComponent<MeshFilter>().sharedMesh=result;var renderer=go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=paint;renderer.shadowCastingMode=ShadowCastingMode.Off;
        go.AddComponent<NeonRoadMeshLifetime>().paint=result;
    }
    private static void RoundaboutSign(Transform parent,int chunkX,int chunkZ,NeonEuropeanRoadNetwork.Lane lane,bool circle=true)
    {
        var p=lane.Points;Vector3 forward=NeonEuropeanRoadNetwork.Tangent(p,true);
        Vector3 position=p[p.Count-1]+NeonEuropeanRoadNetwork.Right(forward)*(lane.Road.Width*.5f-.7f);
        if(lane.Road.Kind==NeonEuropeanRoadNetwork.RoadKind.Ramp)position-=forward*8f;
        if(Mathf.FloorToInt((position.x+5000f)/1000f)!=chunkX||Mathf.FloorToInt((position.z+5000f)/1000f)!=chunkZ)return;
        var sign=new GameObject((circle?"Roundabout 205 above 215 ":"Give way 205 ")+lane.Id);sign.transform.SetParent(parent,false);
        sign.transform.position=position;sign.transform.rotation=Quaternion.LookRotation(-forward,Vector3.up);
        var owner=sign.AddComponent<NeonEuropeanSignLifetime>();
        var vertices=new List<Vector3>();var indices=new List<int>[] {new List<int>(),new List<int>(),new List<int>(),new List<int>()};
        void Tri(Vector3 a,Vector3 b,Vector3 c,int material)
        {
            if(Vector3.Cross(b-a,c-a).z<0f){Vector3 swap=b;b=c;c=swap;}
            int i=vertices.Count;vertices.Add(a);vertices.Add(b);vertices.Add(c);indices[material].AddRange(new[]{i,i+1,i+2});
        }
        void Rear(Vector3 a,Vector3 b,Vector3 c)
        {
            if(Vector3.Cross(b-a,c-a).z>0f){Vector3 swap=b;b=c;c=swap;}
            int i=vertices.Count;vertices.Add(a);vertices.Add(b);vertices.Add(c);indices[3].AddRange(new[]{i,i+1,i+2});
        }
        Vector3 P(float a,float b,float depth=0f)=>new Vector3(a,b,depth);
        Tri(P(-.045f,0,-.03f),P(.045f,0,-.03f),P(.045f,3.75f,-.03f),3);Tri(P(-.045f,0,-.03f),P(.045f,3.75f,-.03f),P(-.045f,3.75f,-.03f),3);
        Tri(P(-.6f,3.75f),P(.6f,3.75f),P(0,2.7f),0);
        Rear(P(-.6f,3.75f,-.02f),P(.6f,3.75f,-.02f),P(0,2.7f,-.02f));
        Tri(P(-.46f,3.66f,.005f),P(.46f,3.66f,.005f),P(0,2.86f,.005f),1);
        for(int i=0;circle&&i<48;i++)
        {
            float a=i*Mathf.PI/24f,b=(i+1)*Mathf.PI/24f;
            Tri(P(0,2.12f),P(Mathf.Cos(a)*.49f,2.12f+Mathf.Sin(a)*.49f),P(Mathf.Cos(b)*.49f,2.12f+Mathf.Sin(b)*.49f),2);
            Rear(P(0,2.12f,-.02f),P(Mathf.Cos(a)*.49f,2.12f+Mathf.Sin(a)*.49f,-.02f),P(Mathf.Cos(b)*.49f,2.12f+Mathf.Sin(b)*.49f,-.02f));
        }
        // Viewed from the approaching driver (+local Z), local X appears
        // mirrored. Decreasing local angles produce counter-clockwise arrows.
        for(int arrow=0;circle&&arrow<3;arrow++)
        {
            float start=-arrow*Mathf.PI*2f/3f;
            for(int i=0;i<10;i++)
            {
                float a=start-i*.105f,b=a-.105f;
                Vector3 A=P(Mathf.Cos(a)*.30f,2.12f+Mathf.Sin(a)*.30f,.01f),B=P(Mathf.Cos(b)*.30f,2.12f+Mathf.Sin(b)*.30f,.01f);
                Vector3 C=P(Mathf.Cos(a)*.36f,2.12f+Mathf.Sin(a)*.36f,.01f),D=P(Mathf.Cos(b)*.36f,2.12f+Mathf.Sin(b)*.36f,.01f);
                Tri(A,B,D,1);Tri(A,D,C,1);
            }
            float t=start-1.05f;Vector3 q=P(Mathf.Cos(t)*.33f,2.12f+Mathf.Sin(t)*.33f,.015f);
            Vector3 f=new Vector3(Mathf.Sin(t),-Mathf.Cos(t),0),r=new Vector3(Mathf.Cos(t),Mathf.Sin(t),0);
            Tri(q+f*.16f,q-f*.02f+r*.12f,q-f*.02f-r*.12f,1);
        }
        var mesh=new Mesh{name="German roundabout signs 205 and 215",subMeshCount=4};mesh.SetVertices(vertices);
        for(int i=0;i<4;i++)mesh.SetTriangles(indices[i],i);mesh.RecalculateNormals();mesh.RecalculateBounds();owner.Mesh=mesh;
        sign.AddComponent<MeshFilter>().sharedMesh=mesh;
        Shader shader=Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard");
        owner.Materials=new Material[4];Color[] colors={new Color(.75f,.015f,.015f),Color.white,new Color(.015f,.12f,.55f),new Color(.25f,.27f,.29f)};
        for(int i=0;i<4;i++)
        {
            owner.Materials[i]=new Material(shader){color=colors[i],name="European sign "+i};
            if(owner.Materials[i].HasProperty("_Cull"))owner.Materials[i].SetFloat("_Cull",2f);
        }
        sign.AddComponent<MeshRenderer>().sharedMaterials=owner.Materials;
    }
    private sealed class Paint
    {
        private readonly Vector3 origin;private readonly float minX,minZ,maxX,maxZ;
        private readonly List<Vector3> vertices=new List<Vector3>();private readonly List<int> triangles=new List<int>();
        public Paint(int x,int z){minX=-5000+x*1000;minZ=-5000+z*1000;maxX=minX+1000;maxZ=minZ+1000;origin=new Vector3(minX,0,minZ);}
        private Vector3 Point(IReadOnlyList<Vector3> p,float d)=>NeonEuropeanRoadNetwork.Sample(p,d)+Vector3.up*.003f;
        public void Arrow(IReadOnlyList<Vector3> path,float distance,NeonEuropeanRoadNetwork.Turn turn)
        {
            Vector3 p=Point(path,distance),f=(Point(path,distance+.3f)-Point(path,distance-.3f)).normalized,r=NeonEuropeanRoadNetwork.Right(f);
            if(p.x<minX-5||p.x>maxX+5||p.z<minZ-5||p.z>maxZ+5)return;
            Vector3 bend=turn==NeonEuropeanRoadNetwork.Turn.Left?-r:turn==NeonEuropeanRoadNetwork.Turn.Right?r:f;
            Quad(p-f*2f-r*.10f,p-f*2f+r*.10f,p+f*.4f+r*.10f,p+f*.4f-r*.10f);
            Vector3 head=p+f*.4f+bend*.9f;Vector3 cross=NeonEuropeanRoadNetwork.Right(bend);
            if(bend!=f)Quad(p+f*.3f,p+f*.5f,p+f*.5f+bend*.9f,p+f*.3f+bend*.9f);
            Triangle(head+bend*.9f,head-bend*.25f+cross*.45f,head-bend*.25f-cross*.45f);
        }
        public void Yield(IReadOnlyList<Vector3> path,float distance)
        {
            Vector3 p=Point(path,distance),f=(Point(path,distance)-Point(path,distance-.3f)).normalized,r=NeonEuropeanRoadNetwork.Right(f);
            // A hollow yield triangle, its point facing approaching traffic.
            Vector3 a=p-f*1.5f,b=p+r*.85f,c=p-r*.85f;
            Line(a,b,.12f);Line(b,c,.12f);Line(c,a,.12f);
        }
        private void Line(Vector3 a,Vector3 b,float width){Vector3 r=NeonEuropeanRoadNetwork.Right(b-a)*width*.5f;Quad(a-r,a+r,b+r,b-r);}
        private void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d){Triangle(a,b,c);Triangle(a,c,d);}
        private void Triangle(Vector3 a,Vector3 b,Vector3 c)
        {
            var p=new List<Vector3>{a,b,c};p=Clip(p,true,minX,true);p=Clip(p,true,maxX,false);p=Clip(p,false,minZ,true);p=Clip(p,false,maxZ,false);
            for(int k=1;k+1<p.Count;k++)
            {
                Vector3 v=p[k],w=p[k+1];if(Vector3.Cross(v-p[0],w-p[0]).y<0f){Vector3 swap=v;v=w;w=swap;}
                int n=vertices.Count;vertices.Add(p[0]-origin);vertices.Add(v-origin);vertices.Add(w-origin);triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);
            }
        }
        private static List<Vector3> Clip(List<Vector3> p,bool x,float edge,bool greater)
        {
            var r=new List<Vector3>();if(p.Count==0)return r;Vector3 a=p[p.Count-1];
            foreach(var b in p)
            {
                float aa=x?a.x:a.z,bb=x?b.x:b.z;bool ia=greater?aa>=edge:aa<=edge,ib=greater?bb>=edge:bb<=edge;
                if(ia!=ib)r.Add(Vector3.Lerp(a,b,(edge-aa)/(bb-aa)));if(ib)r.Add(b);a=b;
            }
            return r;
        }
        public Mesh Build(){var m=new Mesh{name="European white lane arrows",indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};m.SetVertices(vertices);m.SetTriangles(triangles,0);m.RecalculateNormals();m.RecalculateBounds();return m;}
    }
}

public sealed class NeonEuropeanSignLifetime : MonoBehaviour
{
    public Mesh Mesh;public Material[] Materials;
    private void OnDestroy()
    {
        if(Mesh!=null){if(Application.isPlaying)Destroy(Mesh);else DestroyImmediate(Mesh);}
        if(Materials!=null)foreach(var m in Materials)if(m!=null){if(Application.isPlaying)Destroy(m);else DestroyImmediate(m);}
    }
}
