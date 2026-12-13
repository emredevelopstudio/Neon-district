#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

// Exercises the production chunk generators, including both owners of x=0/z=0.
// Geometry checks are independent of the material shader and screenshot camera.
public static class NeonReferenceRoadMarkingValidation
{
    public static void Run()
    {
        var owner = new GameObject("Temporary reference road marking validation");
        var yellow = new List<MeshFilter>();
        var white = new List<MeshFilter>();
        int quads = 0;
        try
        {
            for (int z=4;z<=5;z++) for(int x=4;x<=5;x++)
            {
                GameObject chunk=NeonOpenWorldRoads.BuildChunk(owner.transform,x,z,NeonRoadSurface.Shared,NeonRoadSurface.WhitePaint);
                foreach(MeshFilter filter in chunk.GetComponentsInChildren<MeshFilter>())
                {
                    bool isYellow=filter.name=="Central arterial double yellow" || filter.name=="City arterial double yellow";
                    bool isWhite=filter.name=="Lane markings" || filter.name=="City markings and crosswalks" || filter.name=="Workshop crossing lines";
                    if(!isYellow&&!isWhite)continue;
                    Require(filter.GetComponent<Collider>()==null,"Paint unexpectedly collidable: "+filter.name);
                    Require(filter.GetComponent<Renderer>().sharedMaterial==(isYellow?NeonRoadSurface.YellowPaint:NeonRoadSurface.WhitePaint),"Noncanonical paint material: "+filter.name);
                    (isYellow?yellow:white).Add(filter);
                    Vector3[] vertices=filter.sharedMesh.vertices;
                    for(int i=0;i<vertices.Length;i++)
                    {
                        Vector3 p=filter.transform.TransformPoint(vertices[i]);
                        Require(Mathf.Abs(p.y-(NeonOpenWorldRoads.RoadHeight+.003f))<.0001f,"Paint offset differs from 3mm");
                        Require(p.x>=-5000+x*1000-.001f&&p.x<=-4000+x*1000+.001f&&p.z>=-5000+z*1000-.001f&&p.z<=-4000+z*1000+.001f,"Paint escaped chunk ownership");
                    }
                    if(!isYellow)continue;
                    Require(vertices.Length%4==0,"Yellow geometry must remain rectangular strips");
                    for(int i=0;i<vertices.Length;i+=4)
                    {
                        Vector3 lo=vertices[i],hi=vertices[i];
                        for(int j=1;j<4;j++){lo=Vector3.Min(lo,vertices[i+j]);hi=Vector3.Max(hi,vertices[i+j]);}
                        Require(Mathf.Abs(Mathf.Min(hi.x-lo.x,hi.z-lo.z)-.12f)<.001f,"Yellow line width differs from 120mm");quads++;
                    }
                }
            }
            foreach(Vector2 station in new[]{new Vector2(0,130),new Vector2(0,300),new Vector2(0,-150),new Vector2(500,300),new Vector2(-500,300),new Vector2(100,50)})
            {
                Require(At(yellow,station+Vector2.right*.12f)&&At(yellow,station-Vector2.right*.12f),"Missing parallel vertical yellow lines: "+station);
                Require(!At(yellow,station)&&!At(white,station),"Yellow clear gap contains paint: "+station);
            }
            foreach(Vector2 station in new[]{new Vector2(300,0),new Vector2(-300,0),new Vector2(300,500),new Vector2(40,100)})
            {
                Require(At(yellow,station+Vector2.up*.12f)&&At(yellow,station-Vector2.up*.12f),"Missing parallel horizontal yellow lines: "+station);
                Require(!At(yellow,station)&&!At(white,station),"Horizontal yellow gap contains paint: "+station);
            }
            foreach(Vector2 opening in new[]{new Vector2(0,100),new Vector2(0,155),new Vector2(0,250),new Vector2(500,500),new Vector2(375,500),new Vector2(100,100)})
                Require(!At(yellow,opening+new Vector2(.12f,.12f)),"Yellow crosses junction/T opening: "+opening);
            Require(At(white,new Vector2(495,302))&&At(white,new Vector2(505,302)),"White same-direction avenue lane dividers missing");
            GameObject rural=NeonOpenWorldRoads.BuildChunk(owner.transform,2,2,NeonRoadSurface.Shared,NeonRoadSurface.WhitePaint);
            foreach(MeshRenderer renderer in rural.GetComponentsInChildren<MeshRenderer>())
                Require(renderer.sharedMaterial!=NeonRoadSurface.YellowPaint,"Yellow city style leaked into rural road category");
            int connectorSamples=ValidateConnector(owner.transform);
            Require(quads>40,"Incomplete yellow road coverage");
            Debug.Log("REFERENCE ROAD MARKINGS PASS: four city chunks and rural control; yellow quads="+quads+"; 120mm line/gap; 3mm height; clear crossroads/T openings; white same-direction lanes; canonical materials; chunk ownership; curved connector white centre/edges with "+connectorSamples+" actual surface samples.");
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
    }

    static int ValidateConnector(Transform owner)
    {
        GameObject chunk=NeonOpenWorldRoads.BuildChunk(owner,6,6,NeonRoadSurface.Shared,NeonRoadSurface.WhitePaint);
        Transform road=chunk.transform.Find("Roads curved connector");
        Require(road!=null,"Curved connector road missing");
        Transform paint=road.Find("Curved connector markings");
        Require(paint!=null,"Curved connector paint missing");
        Require(paint.GetComponent<Collider>()==null,"Connector paint unexpectedly collidable");
        Require(paint.GetComponent<Renderer>().sharedMaterial==NeonRoadSurface.WhitePaint,"Connector paint is not canonical white");
        MeshFilter filter=paint.GetComponent<MeshFilter>();
        var filters=new List<MeshFilter>{filter};
        foreach(float station in new[]{302f,398f,506f})
        {
            Require(At(filters,ConnectorPoint(station,500f)),"Connector centre dash missing");
            Require(!At(filters,ConnectorPoint(station+6f,500f)),"Connector centre dash gap filled");
            foreach(float radius in new[]{493.35f,506.65f})
                Require(At(filters,ConnectorPoint(station,radius))&&At(filters,ConnectorPoint(station+6f,radius)),"Connector continuous edge missing");
        }
        Physics.SyncTransforms();
        MeshCollider surface=road.GetComponent<MeshCollider>();
        Vector3[] v=filter.sharedMesh.vertices;int[] t=filter.sharedMesh.triangles;int samples=0;
        foreach(Vector3 vertex in v)
        {
            Vector3 p=paint.TransformPoint(vertex);
            Require(p.x>=1007f-.0001f&&p.z>=1007f-.0001f,"Connector paint overlaps neighbouring grid surface");
        }
        foreach(Vector3 weights in new[]{new Vector3(1f/3f,1f/3f,1f/3f),new Vector3(.6f,.2f,.2f),new Vector3(.2f,.6f,.2f),new Vector3(.2f,.2f,.6f)})
            for(int i=0;i<t.Length;i+=3)
            {
                Vector3 p=paint.TransformPoint(v[t[i]]*weights.x+v[t[i+1]]*weights.y+v[t[i+2]]*weights.z);
                Require(surface.Raycast(new Ray(p+Vector3.up,Vector3.down),out RaycastHit hit,2f),"Connector paint escaped actual road surface");
                Require(Mathf.Abs(p.y-hit.point.y-.003f)<.00008f,"Connector paint separation differs from 3mm");
                samples++;
            }
        Require(samples>1000,"Incomplete connector paint coverage");
        return samples;
    }

    static Vector2 ConnectorPoint(float station,float radius)
    {
        float segment=station/(500f*Mathf.PI*.5f/128f);int i=Mathf.FloorToInt(segment);
        float a=-Mathf.PI*.5f-i*Mathf.PI*.5f/128f,b=-Mathf.PI*.5f-(i+1)*Mathf.PI*.5f/128f;
        return new Vector2(1500f,1500f)+Vector2.Lerp(new Vector2(Mathf.Cos(a),Mathf.Sin(a)),new Vector2(Mathf.Cos(b),Mathf.Sin(b)),segment-i)*radius;
    }

    static bool At(List<MeshFilter> filters,Vector2 point)
    {
        foreach(MeshFilter filter in filters)
        {
            Mesh mesh=filter.sharedMesh;Vector3[] v=mesh.vertices;int[] t=mesh.triangles;
            for(int i=0;i<t.Length;i+=3)
            {
                Vector3 av=filter.transform.TransformPoint(v[t[i]]),bv=filter.transform.TransformPoint(v[t[i+1]]),cv=filter.transform.TransformPoint(v[t[i+2]]);
                Vector2 a=new Vector2(av.x,av.z),b=new Vector2(bv.x,bv.z),c=new Vector2(cv.x,cv.z);
                float x=Cross(b-a,point-a),y=Cross(c-b,point-b),z=Cross(a-c,point-c);
                if((x>=-.00001f&&y>=-.00001f&&z>=-.00001f)||(x<=.00001f&&y<=.00001f&&z<=.00001f))return true;
            }
        }
        return false;
    }
    static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
    static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
}
#endif
