using System.Collections.Generic;
using UnityEngine;

// The former southern tangential merge is closed. The retained road has a
// visible turning head and stays connected to the western public axis.
public static class NeonMotorsportTurningHead
{
    public const string RoadId="p5a2:motorsport";
    public const string TurnId="motorsport:turning-head";
    public const float TieParameter=.29f,CenterParameter=.25f,Radius=16;
    public static readonly bool Enabled=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-neon-turning-head-reference")<0;
    public static NeonPhase5A2RegionalRoads.Road Road=>NeonPhase5A2RegionalRoads.ForChunk(7,1);
    static bool geometryReady;static Vector3 center,tie,forward,right;
    static void PrepareGeometry()
    {
        if(geometryReady)return;var road=Road;center=road.Point(CenterParameter);tie=road.Point(TieParameter);
        forward=center-tie;forward.y=0;forward.Normalize();right=new Vector3(forward.z,0,-forward.x);geometryReady=true;
    }
    public static Vector3 Center{get{PrepareGeometry();return center;}}
    public static Vector3 Tie{get{PrepareGeometry();return tie;}}
    public static Vector3 Forward{get{PrepareGeometry();return forward;}}
    public static Vector3 Right{get{PrepareGeometry();return right;}}
    public static List<Vector3> Outline()
    {
        var road=Road;var result=new List<Vector3>();
        result.Add(road.Point(TieParameter,NeonPhase5A2RegionalRoads.Radius+7));
        // Flare before the circular area. A constant-width stem clips the
        // rear wheel's swept path where the entry curve begins to turn.
        result.Add(Center-Forward*22+Right*8.5f);
        float angle=Mathf.Acos(-Mathf.Sqrt(Radius*Radius-81)/Radius);
        for(int i=0;i<=72;i++)
        {float t=Mathf.Lerp(angle,-angle,i/72f);result.Add(Center+(Forward*Mathf.Cos(t)+Right*Mathf.Sin(t))*Radius);}
        result.Add(Center-Forward*22-Right*8.5f);
        result.Add(road.Point(TieParameter,NeonPhase5A2RegionalRoads.Radius-7));return result;
    }
    public static Vector3[] TurnPath(Vector3 start,Vector3 finish)
    {
        var p=new List<Vector3>();Vector3 f=Forward,r=Right,c=Center;
        Vector3 right=c+r*10,left=c-r*10;
        Bezier(start,start+f*16,right-f*6,right,24);
        for(int i=1;i<=48;i++)
        {float a=i/48f*Mathf.PI;p.Add(c+(r*Mathf.Cos(a)+f*Mathf.Sin(a))*10);}
        Bezier(left,left-f*6,finish+f*16,finish,24);return p.ToArray();
        void Bezier(Vector3 a,Vector3 b,Vector3 d,Vector3 e,int count)
        {
            for(int i=p.Count==0?0:1;i<=count;i++)
            {float t=i/(float)count,u=1-t;p.Add(u*u*u*a+3*u*u*t*b+3*u*t*t*d+t*t*t*e);}
        }
    }
    public static Vector3[] GpsLoop=>TurnPath(Tie,Tie);
    public static bool Contains(float x,float z,float margin=0)
    {
        var c=Center;var p=new Vector2(x-c.x,z-c.z);
        if(p.sqrMagnitude<(Radius+margin)*(Radius+margin))return true;
        Vector3 d=Tie-c;float t=Mathf.Clamp01(((x-c.x)*d.x+(z-c.z)*d.z)/d.sqrMagnitude);
        return new Vector2(x-c.x-d.x*t,z-c.z-d.z*t).sqrMagnitude<(7+margin)*(7+margin);
    }
    public static void AppendMap(List<Vector2> triangles)
    {
        var outline=Outline();var center=new Vector2(Center.x,Center.z);
        for(int i=0;i<outline.Count;i++){triangles.Add(center);triangles.Add(new Vector2(outline[i].x,outline[i].z));var b=outline[(i+1)%outline.Count];triangles.Add(new Vector2(b.x,b.z));}
    }
    public static void Build(Transform parent,NeonPhase5A2RegionalRoads.Road road)
    {
        var root=new GameObject("Motorsport Wendeplatz – keine Durchfahrt zur Suedachse");root.transform.SetParent(parent,false);root.transform.position=Center;
        var outline=Outline();var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
        vertices.Add(Vector3.zero);uv.Add(new Vector2(Center.x/3,Center.z/3));
        foreach(var p in outline){vertices.Add(p-Center);uv.Add(new Vector2(p.x/3,p.z/3));}
        for(int i=0;i<outline.Count;i++)
        {int a=i+1,b=(i+1)%outline.Count+1;if(Vector3.Cross(vertices[a],vertices[b]).y<0){int q=a;a=b;b=q;}triangles.Add(0);triangles.Add(a);triangles.Add(b);}
        var mesh=new Mesh{name="Motorsport turning head surface"};mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        var surface=new GameObject("Motorsport turning asphalt");surface.transform.SetParent(root.transform,false);
        surface.AddComponent<MeshFilter>().sharedMesh=mesh;surface.AddComponent<MeshRenderer>().sharedMaterial=NeonRoadSurface.Shared;
        surface.AddComponent<MeshCollider>().sharedMesh=mesh;surface.AddComponent<OpenWorldGeneratedMesh>().mesh=mesh;surface.AddComponent<NeonExpansionSurface>().PublicRoad=true;
        var rail=new NeonPilotBatch(root.transform,"Turning head guardrail",NeonCity50Materials.Get("MetalDark"));
        var kerbs=new NeonPilotBatch(root.transform,"Turning head stone edging",NeonCity50Materials.Get("Granite"));
        var banks=new NeonPilotBatch(root.transform,"Turning head grounded sides",NeonCity50Materials.Get("StoneWarm"));
        for(int i=0;i<outline.Count-1;i++)
        {
            var a=outline[i];var b=outline[i+1];var lowA=a;var lowB=b;
            lowA.y=OpenWorldLandscape.BaseGroundSurfaceHeight(a.x,a.z)-.08f;lowB.y=OpenWorldLandscape.BaseGroundSurfaceHeight(b.x,b.z)-.08f;
            banks.Quad(a,b,lowB,lowA);
        }
        // Front/sides prevent an accidental cut through the former merge. The
        // long retained approach behind the bulb stays fully open.
        for(int i=0;i<36;i++)
        {
            float a=Mathf.Lerp(-Mathf.PI*.70f,Mathf.PI*.70f,i/36f),b=Mathf.Lerp(-Mathf.PI*.70f,Mathf.PI*.70f,(i+1)/36f);
            Vector3 p=Center+(Forward*Mathf.Cos(a)+Right*Mathf.Sin(a))*16.35f;
            Vector3 q=Center+(Forward*Mathf.Cos(b)+Right*Mathf.Sin(b))*16.35f;
            rail.Cylinder(p+Vector3.up*.70f,q+Vector3.up*.70f,.085f,.085f,6);
            kerbs.Box(p+Vector3.up*.09f,new Vector3(.32f,.18f,.32f));
            if(i%2==0)
            {
                rail.Cylinder(p,p+Vector3.up*.85f,.055f,.055f,6);
                var barrier=new GameObject("Visible turning boundary");barrier.transform.SetParent(root.transform,false);barrier.transform.position=(p+q)*.5f+Vector3.up*.48f;
                barrier.transform.position=(p+q)*.5f+Vector3.up*.40f;
                barrier.transform.rotation=Quaternion.LookRotation(q-p);barrier.AddComponent<BoxCollider>().size=new Vector3(.24f,.78f,Vector3.Distance(p,q)*2);
            }
        }
        rail.Finish();kerbs.Finish();banks.Finish(false);
        var paint=new NeonPilotBatch(root.transform,"Turning head direction arrow",NeonRoadSurface.WhitePaint);
        for(int i=0;i<40;i++)
        {
            float a=Mathf.Lerp(.08f,Mathf.PI-.15f,i/40f),b=Mathf.Lerp(.08f,Mathf.PI-.15f,(i+1)/40f);
            Vector3 A(float angle,float radius)=>Center+(Right*Mathf.Cos(angle)+Forward*Mathf.Sin(angle))*radius+Vector3.up*.006f;
            paint.UpQuad(A(a,9.92f),A(b,9.92f),A(b,10.08f),A(a,10.08f));
        }
        Vector3 tip=Center-Right*10-Forward*.7f+Vector3.up*.007f,basePoint=tip+Forward*2.5f;
        Vector3 leftArrow=basePoint-Right*.85f,rightArrow=basePoint+Right*.85f;
        if(Vector3.Cross(leftArrow-tip,rightArrow-tip).y>0)paint.Triangle(tip,leftArrow,rightArrow);else paint.Triangle(tip,rightArrow,leftArrow);
        paint.Finish(false);
        Vector3 signFoot=Center+Right*18-Forward*3;signFoot.y=OpenWorldLandscape.BaseGroundSurfaceHeight(signFoot.x,signFoot.z);
        var furniture=new NeonPilotBatch(root.transform,"Turning head sign posts",NeonCity50Materials.Get("MetalDark"));
        furniture.Cylinder(signFoot,signFoot+Vector3.up*2.5f,.055f,.055f);furniture.Finish();
        Vector3 panelCenter=signFoot+Vector3.up*2.15f;
        var panel=new NeonPilotBatch(root.transform,"Turning head sign board",NeonRoadSurface.WhitePaint);
        Vector3 Panel(float x,float y,float depth)=>panelCenter+Right*x+Vector3.up*y+Forward*depth;
        panel.Quad(Panel(-1.7f,-.575f,-.06f),Panel(-1.7f,.575f,-.06f),Panel(1.7f,.575f,-.06f),Panel(1.7f,-.575f,-.06f));
        panel.Quad(Panel(1.7f,-.575f,.06f),Panel(1.7f,.575f,.06f),Panel(-1.7f,.575f,.06f),Panel(-1.7f,-.575f,.06f));
        panel.Finish(false);
        var sign=new GameObject("Wendeplatz Schild");sign.transform.SetParent(root.transform,false);sign.transform.position=panelCenter-Forward*.072f;
        sign.transform.rotation=Quaternion.LookRotation(Forward);var text=sign.AddComponent<TextMesh>();text.text="WENDEPLATZ\nKEINE DURCHFAHRT";text.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");text.characterSize=.1f;text.fontSize=64;text.anchor=TextAnchor.MiddleCenter;text.alignment=TextAlignment.Center;text.color=Color.black;
        text.font.RequestCharactersInTexture(text.text,text.fontSize,FontStyle.Normal);
        var textRenderer=sign.GetComponent<MeshRenderer>();textRenderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;textRenderer.receiveShadows=false;
        var lettering=new Material(Resources.Load<Shader>("NeonAutobahnWorldText")){name="Turning head depth-tested lettering",mainTexture=text.font.material.mainTexture};
        textRenderer.sharedMaterial=lettering;sign.AddComponent<NeonEuropeanSignLifetime>().Materials=new[]{lettering};
        Bounds textBounds=textRenderer.localBounds;
        float textScale=Mathf.Min(3.05f/Mathf.Max(.001f,textBounds.size.x),.88f/Mathf.Max(.001f,textBounds.size.y));
        sign.transform.localScale=Vector3.one*textScale;sign.transform.position-=sign.transform.rotation*(textBounds.center*textScale);
    }
}
