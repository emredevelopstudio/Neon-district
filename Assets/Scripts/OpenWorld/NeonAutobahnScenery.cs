using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Chunk-owned Autobahn 1.0 scenery. Every station uses world coordinates.</summary>
public static class NeonAutobahnScenery
{
    public readonly struct Tunnel
    {
        public readonly string Name; public readonly float Start, End;
        public Tunnel(string name,float a,float b){Name=name;Start=a;End=b;}
        public bool Contains(float x)=>x>=Start&&x<=End;
    }
    public static readonly Tunnel[] Tunnels={new Tunnel("Nordberg",-900f,-100f),new Tunnel("Waldhoehe",2100f,2380f)};
    public static bool TryTunnel(Vector3 p,out Tunnel tunnel)
    {
        foreach(var t in Tunnels)if(t.Contains(p.x)&&Mathf.Abs(p.z-NeonPhase5A3Highway.CenterZ(p.x))<15f&&p.y>2f&&p.y<15f){tunnel=t;return true;}
        tunnel=default;return false;
    }
    public static float Bay(float x,Tunnel t)
    {
        float d=Mathf.Abs(x-(t.Start+t.End)*.5f);
        return 2.1f*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(12f,32f,d)));
    }
    public static float RampHeight(float x,float away)=>Mathf.Lerp(NeonPhase5A3Highway.HighwayY(x),NeonOpenWorldRoads.RoadHeight,away);
    private sealed class Batch
    {
        readonly Vector3 origin; readonly List<Vector3> vertices=new List<Vector3>();
        readonly List<Vector2> uv=new List<Vector2>(); readonly List<int> triangles=new List<int>();
        public Batch(Vector3 o){origin=o;}
        void V(Vector3 p, Vector3 u, Vector3 v)
        {
            vertices.Add(p-origin);
            uv.Add(new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, v)) / 3f);
        }
        public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,bool both=false)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            bool horizontal = Mathf.Abs(normal.y) > .62f;
            Vector3 u = !horizontal && Mathf.Abs(normal.x) > Mathf.Abs(normal.z) ? Vector3.forward : Vector3.right;
            Vector3 v = horizontal ? Vector3.forward : Vector3.up;
            int n=vertices.Count;V(a,u,v);V(b,u,v);V(c,u,v);V(d,u,v);
            triangles.AddRange(new[]{n,n+2,n+1,n+1,n+2,n+3});
            if(both)
            {
                // Separate back-face vertices preserve correct inward/outward
                // normals. Reusing indices would cancel the lighting normals.
                n=vertices.Count;V(a,u,v);V(b,u,v);V(c,u,v);V(d,u,v);
                triangles.AddRange(new[]{n,n+1,n+2,n+1,n+3,n+2});
            }
        }
        public void Box(Vector3 c,Vector3 size)
        {
            Vector3 h=size*.5f;
            Vector3 a=c+new Vector3(-h.x,-h.y,-h.z),b=c+new Vector3(h.x,-h.y,-h.z),d=c+new Vector3(-h.x,-h.y,h.z),e=c+new Vector3(h.x,-h.y,h.z);
            Vector3 f=a+Vector3.up*size.y,g=b+Vector3.up*size.y,j=d+Vector3.up*size.y,k=e+Vector3.up*size.y;
            Quad(f,g,j,k);Quad(d,e,a,b);Quad(a,b,f,g);Quad(e,d,k,j);Quad(d,a,j,f);Quad(b,e,g,k);
        }
        public GameObject Finish(Transform root,string name,Material mat,bool collision,NeonPhase5A3HighwayOwner owner)
        {
            if(vertices.Count==0)return null;
            Mesh m=new Mesh{name=name,indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            m.SetVertices(vertices);m.SetUVs(0,uv);m.SetTriangles(triangles,0);m.RecalculateNormals();m.RecalculateTangents();m.RecalculateBounds();owner.Own(m);
            var go=new GameObject(name);go.transform.SetParent(root,false);
            go.AddComponent<MeshFilter>().sharedMesh=m;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=mat;
            if(collision)go.AddComponent<MeshCollider>().sharedMesh=m;
            return go;
        }
    }
    static Material Material(string name,Color color,NeonPhase5A3HighwayOwner owner,float glow=0f)
    {
        var template=Resources.Load<Material>("NeonPhase2Glow");
        var mat=template!=null?new Material(template):new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.name=name;mat.color=color;mat.enableInstancing=true;
        if(mat.HasProperty("_Smoothness"))mat.SetFloat("_Smoothness",.22f);
        mat.DisableKeyword("_EMISSION");mat.SetColor("_EmissionColor",Color.black);
        if(glow>0f){mat.EnableKeyword("_EMISSION");mat.SetColor("_EmissionColor",color*glow);}
        owner.Own(mat);return mat;
    }
    static Vector3 P(float x,float z,float y)=>new Vector3(x,y,z);
    static float OuterWall(float x,Tunnel t)=>12.15f+Bay(x,t);
    static Vector3 Roof(float x,int side,int k,Tunnel t)
    {
        float inner=.70f,outer=OuterWall(x,t),angle=k*Mathf.PI/12f;
        float c=(inner+outer)*.5f,r=(outer-inner)*.5f;
        return new Vector3(x,NeonPhase5A3Highway.HighwayY(x)+4.4f+2.7f*Mathf.Sin(angle),NeonPhase5A3Highway.CenterZ(x)+side*(c-r*Mathf.Cos(angle)));
    }
    static float HillHeight(float x,float lateral,Tunnel t)
    {
        float ground=OpenWorldLandscape.GroundSurfaceHeight(x,NeonPhase5A3Highway.CenterZ(x)+lateral);
        float profile=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(155f,20f,Mathf.Abs(lateral)));
        float crown=9f+23f*Mathf.Sin((x-t.Start)/(t.End-t.Start)*Mathf.PI);
        return Mathf.Lerp(ground-.04f,Mathf.Max(ground+.5f,NeonPhase5A3Highway.HighwayY(x)+crown),profile);
    }
    static float CachedHillHeight(float x,float lateral,Tunnel t,Dictionary<Vector4,float> samples)
    {
        var key=new Vector4(x,lateral,t.Start,t.End);
        if(!samples.TryGetValue(key,out float height)){height=HillHeight(x,lateral,t);samples.Add(key,height);}
        return height;
    }
    static void Tube(Batch concrete,Batch road,float a,float b,int side,Tunnel t)
    {
        float za=NeonPhase5A3Highway.CenterZ(a),zb=NeonPhase5A3Highway.CenterZ(b),ya=NeonPhase5A3Highway.HighwayY(a),yb=NeonPhase5A3Highway.HighwayY(b);
        for(int k=0;k<12;k++)concrete.Quad(Roof(a,side,k,t),Roof(b,side,k,t),Roof(a,side,k+1,t),Roof(b,side,k+1,t),true);
        foreach(int edge in new[]{0,12})
        {
            var p=Roof(a,side,edge,t);var q=Roof(b,side,edge,t);
            concrete.Quad(P(a,p.z,ya-.1f),P(b,q.z,yb-.1f),p,q,true);
        }
        // Carry the shoulder to the actual tunnel wall at every station. The
        // emergency bay widens the same strip without leaving an open seam.
        float oa=OuterWall(a,t),ob=OuterWall(b,t),deckEdge=NeonPhase5A3Highway.Edge;
        if(side>0)road.Quad(P(a,za+deckEdge,ya),P(b,zb+deckEdge,yb),P(a,za+oa,ya),P(b,zb+ob,yb));
        else road.Quad(P(a,za-oa,ya),P(b,zb-ob,yb),P(a,za-deckEdge,ya),P(b,zb-deckEdge,yb));
    }
    static IEnumerator Portal(Batch concrete,Batch earth,float x,Tunnel t,Dictionary<Vector4,float> samples)
    {
        float z=NeonPhase5A3Highway.CenterZ(x),y=NeonPhase5A3Highway.HighwayY(x);
        // Fill only around the two apertures; the road and both complete bores remain open.
        foreach(int side in new[]{-1,1})for(int k=0;k<12;k++)
        {
            var a=Roof(x,side,k,t);var b=Roof(x,side,k+1,t);
            var oa=a+Vector3.up*1.1f;var ob=b+Vector3.up*1.1f;
            concrete.Quad(a,b,oa,ob,true);
            earth.Quad(oa,ob,P(x,a.z,CachedHillHeight(x,a.z-z,t,samples)),P(x,b.z,CachedHillHeight(x,b.z-z,t,samples)),true);
            // A two-metre deep reinforced portal collar meets the unchanged bore.
            float outX=x+(x==t.Start?-2f:2f);
            concrete.Quad(a,b,new Vector3(outX,a.y,a.z),new Vector3(outX,b.y,b.z),true);
            concrete.Quad(new Vector3(outX,a.y,a.z),new Vector3(outX,b.y,b.z),new Vector3(outX,oa.y,oa.z),new Vector3(outX,ob.y,ob.z),true);
            if((k+1)%4==0)yield return "Tunnel portal roof collar";
        }
        foreach(var range in new[]{new Vector2(-155f,-12.15f),new Vector2(-.70f,.70f),new Vector2(12.15f,155f)})
        {
            int count=Mathf.CeilToInt((range.y-range.x)/4f);
            for(int i=0;i<count;i++)
            {
                float a=Mathf.Lerp(range.x,range.y,i/(float)count),b=Mathf.Lerp(range.x,range.y,(i+1f)/count);
                var face=Mathf.Abs((a+b)*.5f)<15f?concrete:earth;
                Vector3 Foot(float lateral)
                {
                    float spread = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(16.1f, 40f, Mathf.Abs(lateral)));
                    float end = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(116f, 155f, Mathf.Abs(lateral)));
                    float footX = x + (x == t.Start ? -1f : 1f) * 30f * spread * end;
                    return P(footX, z + lateral, Mathf.Min(y - .2f,
                        OpenWorldLandscape.GroundSurfaceHeight(footX, z + lateral) - .06f));
                }
                face.Quad(Foot(a), Foot(b), P(x,z+a,CachedHillHeight(x,a,t,samples)),
                    P(x,z+b,CachedHillHeight(x,b,t,samples)),true);
                if((i+1)%8==0)yield return "Tunnel portal hillside strip";
            }
        }
    }
    static void Label(Transform root,Vector3 origin,Vector3 position,Quaternion rotation,string text,float size,Color color)
    {
        var go=new GameObject("A7 sign "+text.Replace('\n',' '));go.transform.SetParent(root,false);go.transform.localPosition=position-origin;go.transform.localRotation=rotation;
        var label=go.AddComponent<TextMesh>();label.text=text;label.fontSize=64;label.characterSize=size;label.anchor=TextAnchor.MiddleCenter;label.alignment=TextAlignment.Center;label.color=color;go.AddComponent<NeonAutobahnDepthText>().Configure(label,root.GetComponent<NeonPhase5A3HighwayOwner>());
    }
    public static void Build(Transform root,Vector3 origin,float start,float end,Material asphalt,Material marking,NeonPhase5A3HighwayOwner owner)
    {
        IEnumerator work=BuildIncremental(root,origin,start,end,asphalt,marking,owner);
        try{while(work.MoveNext()){}}
        finally{(work as IDisposable)?.Dispose();}
    }
    public static IEnumerator BuildIncremental(Transform root,Vector3 origin,float start,float end,Material asphalt,Material marking,NeonPhase5A3HighwayOwner owner)
    {
        // A fine hill quad asks for four shared corners; its neighbour, the
        // next longitudinal row and the coarse LOD ask for them again. Keep
        // exact sampled values per build rather than repeat terrain queries.
        var hillSamples=new Dictionary<Vector4,float>();
        var concrete=Material("A7 textured concrete",new Color(.38f,.40f,.40f),owner,.035f);
        var world=UnityEngine.Object.FindFirstObjectByType<NeonWorldStreamer>();
        if(world!=null&&world.cityConcreteMaterial!=null)
        {
            concrete.CopyPropertiesFromMaterial(world.cityConcreteMaterial);concrete.color=new Color(.58f,.61f,.60f);
            concrete.EnableKeyword("_EMISSION");concrete.SetColor("_EmissionColor",new Color(.025f,.026f,.025f));
        }
        // The same meadow identity is also the vegetation sampler's surface
        // contract. A private Lit clone left collidable tunnel hills bare and
        // changed the surrounding terrain into a uniform green mountain.
        var grass=NeonLandscapeSurface.Ground;
        if(grass==null)
        {
            grass=Material("A7 embankment",new Color(.22f,.31f,.17f),owner);
            if(world!=null&&world.groundMaterial!=null)grass.CopyPropertiesFromMaterial(world.groundMaterial);
            var importedGrass=Resources.Load<Material>("NeonAutobahn20/Embankment");if(importedGrass!=null)grass.CopyPropertiesFromMaterial(importedGrass);
        }
        var importedConcrete=Resources.Load<Material>("NeonAutobahn20/Concrete");if(importedConcrete!=null)concrete.CopyPropertiesFromMaterial(importedConcrete);
        var lining = new Material(concrete) { name = "A7 concrete tunnel lining" };
        lining.color = new Color(.79f, .80f, .78f);
        lining.EnableKeyword("_EMISSION");
        lining.SetColor("_EmissionColor", new Color(.013f, .014f, .015f));
        owner.Own(lining);
        var metal=Material("A7 galvanized steel",new Color(.43f,.48f,.5f),owner);
        var glow=Material("A7 tunnel luminaires",new Color(.85f,.92f,1f),owner,3f);
        var green=Material("A7 emergency green",new Color(.04f,.65f,.25f),owner,.6f);
        var blue=Material("A7 blue signs",new Color(.025f,.14f,.44f),owner,.18f);
        var black=Material("A7 delineator black",new Color(.025f,.03f,.03f),owner);
        yield return "Motorway scenery materials";
        var earth=new Batch(origin);var rampRails=new Batch(origin);var rampSupports=new Batch(origin);
        var rails=new Batch(origin);var details=new Batch(origin);var markers=new Batch(origin);var boards=new Batch(origin);var lights=new Batch(origin);var exits=new Batch(origin);
        for(float x=Mathf.Ceil(start/50f)*50f;x<end;x+=50f)
        {
            float z=NeonPhase5A3Highway.CenterZ(x),y=NeonPhase5A3Highway.HighwayY(x);
            bool tunnel=TryTunnel(new Vector3(x,y+1,z+6),out _);
            foreach(int side in new[]{-1,1})
            {
                if(NeonPhase5A3Highway.HasOuterRail(x))
                {
                    // Flexible steel outer rails and reflective German delineators.
                    details.Box(new Vector3(x,y+.5f,z+side*12.05f),new Vector3(.15f,1f,.15f));
                    markers.Box(new Vector3(x,y+.6f,z+side*12.05f),new Vector3(.17f,.26f,.18f));
                }
                if(!tunnel&&Mathf.RoundToInt(x)%200==0)
                {
                    rails.Box(new Vector3(x,y+4.5f,z+side*15),new Vector3(.18f,9f,.18f));
                    rails.Box(new Vector3(x,y+9f,z+side*12),new Vector3(.2f,.18f,6f));
                    lights.Box(new Vector3(x,y+8.9f,z+side*9.5f),new Vector3(1.8f,.14f,.6f));
                }
            }
        }
        yield return "Motorway roadside marker geometry";
        // Small fixed reflectors provide nearby passing cues without replacing
        // the 50 m delineators. Reuse the two existing material batches: no
        // per-marker objects, collision, emission or additional light sources.
        for(float x=Mathf.Ceil(start/12.5f)*12.5f;x<end;x+=12.5f)
        {
            float z=NeonPhase5A3Highway.CenterZ(x),y=NeonPhase5A3Highway.HighwayY(x);
            bool inTunnel=TryTunnel(new Vector3(x,y+1f,z+6f),out var reflectorTunnel);
            if(!inTunnel&&(NeonAutobahnConnections.Opening(x)||
                x<NeonPhase5A3Highway.StartX+45f||x>NeonPhase5A3Highway.EndX-45f))continue;
            foreach(int side in new[]{-1,1})
            {
                // Tunnel plates are wall-mounted outside the paved shoulder;
                // open-road plates sit on the existing outer steel guardrail.
                float lateral=inTunnel?12.10f+Bay(x,reflectorTunnel):11.98f;
                var position=new Vector3(x,y+(inTunnel ? .82f : .72f),z+side*lateral);
                markers.Box(position,new Vector3(.035f,.24f,.20f));
                details.Box(position,new Vector3(.05f,.12f,.14f));
            }
        }
        yield return "Motorway reflector geometry";
        // Earth shoulders close the space below the deck, except at actual underpasses and ramp mouths.
        for(float a=start;a<end;)
        {
            float b=Mathf.Min((Mathf.Floor(a/20f)+1f)*20f,end),mid=(a+b)*.5f;
            bool crossing=Mathf.Abs(mid-Mathf.Round(mid/1000f)*1000f)<60f;
            bool ramp=false;foreach(float j in NeonPhase5A3Highway.Junctions)if(Mathf.Abs(mid-j)<680f)ramp=true;
            if(!crossing&&!ramp&&!TryTunnel(new Vector3(mid,7f,NeonPhase5A3Highway.CenterZ(mid)+6),out _))
            {
                foreach(int side in new[]{-1,1})
                {
                    float za=NeonPhase5A3Highway.CenterZ(a),zb=NeonPhase5A3Highway.CenterZ(b);
                    earth.Quad(P(a,za+side*11.7f,NeonPhase5A3Highway.HighwayY(a)-.08f),P(b,zb+side*11.7f,NeonPhase5A3Highway.HighwayY(b)-.08f),P(a,za+side*65f,OpenWorldLandscape.GroundSurfaceHeight(a,za+side*65f)-.08f),P(b,zb+side*65f,OpenWorldLandscape.GroundSurfaceHeight(b,zb+side*65f)-.08f),true);
                }
            }
            a=b;
            yield return "Motorway earth shoulder geometry";
        }
        // Reuse the low-resolution visible embankment for collision and meadow
        // rooting. Underpasses, ramp mouths and tunnels were excluded above;
        // its inner edge stays 8 cm below the unchanged driving surface.
        earth.Finish(root,"A7 earth shoulders",grass,true,owner);
        yield return "Motorway earth shoulder mesh";
        foreach(var t in Tunnels)
        {
            float from=Mathf.Max(start,t.Start),to=Mathf.Min(end,t.End);if(to<=from)continue;
            // 50 m tunnel render sections cull independently while the chunk owns their lifetime.
            for(float a=from;a<to;)
            {
                float stop=Mathf.Min((Mathf.Floor(a/50f)+1)*50f,to);var shell=new Batch(origin);var mountain=new Batch(origin);var bays=new Batch(origin);
                for(float x=a;x<stop;)
                {
                    float n=Mathf.Min(x+5f,stop);foreach(int side in new[]{-1,1})Tube(shell,bays,x,n,side,t);
                    for(int i=0;i<62;i++)
                    {
                        float l=-155f+i*5f,r=l+5f;
                        mountain.Quad(P(x,NeonPhase5A3Highway.CenterZ(x)+l,CachedHillHeight(x,l,t,hillSamples)),P(n,NeonPhase5A3Highway.CenterZ(n)+l,CachedHillHeight(n,l,t,hillSamples)),P(x,NeonPhase5A3Highway.CenterZ(x)+r,CachedHillHeight(x,r,t,hillSamples)),P(n,NeonPhase5A3Highway.CenterZ(n)+r,CachedHillHeight(n,r,t,hillSamples)),true);
                    }
                    x=n;
                    yield return "Tunnel fine hillside row";
                }
                shell.Finish(root,"A7 tunnel concrete "+t.Name,lining,true,owner);
                yield return "Tunnel concrete mesh";
                var near=mountain.Finish(root,"A7 tunnel mountain "+t.Name,grass,true,owner);
                yield return "Tunnel fine hillside mesh";
                var coarse=new Batch(origin);
                for(float x=a;x<stop;)
                {
                    float n=Mathf.Min(x+25f,stop);
                    for(float l=-155f;l<155f;l+=10f)
                    {
                        float r=Mathf.Min(l+10f,155f);
                        coarse.Quad(P(x,NeonPhase5A3Highway.CenterZ(x)+l,CachedHillHeight(x,l,t,hillSamples)),P(n,NeonPhase5A3Highway.CenterZ(n)+l,CachedHillHeight(n,l,t,hillSamples)),P(x,NeonPhase5A3Highway.CenterZ(x)+r,CachedHillHeight(x,r,t,hillSamples)),P(n,NeonPhase5A3Highway.CenterZ(n)+r,CachedHillHeight(n,r,t,hillSamples)),true);
                    }
                    x=n;
                    yield return "Tunnel distant hillside row";
                }
                var far=coarse.Finish(root,"A7 mountain distant LOD",grass,false,owner);
                yield return "Tunnel distant hillside mesh";
                var group=new GameObject("A7 terrain LOD "+a);group.transform.SetParent(root,false);
                near.transform.SetParent(group.transform,false);far.transform.SetParent(group.transform,false);
                var lod=group.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.35f,new[]{near.GetComponent<Renderer>()}),new LOD(.02f,new[]{far.GetComponent<Renderer>()})});lod.RecalculateBounds();
                bays.Finish(root,"Motorway emergency bay",asphalt,true,owner);a=stop;
                yield return "Tunnel section LOD and emergency bay";
            }
            var portals=new Batch(origin);var portalEarth=new Batch(origin);
            foreach(float x in new[]{t.Start,t.End})if(x>=start&&x<end)
            {
                IEnumerator portal=Portal(portals,portalEarth,x,t,hillSamples);
                try{while(portal.MoveNext())yield return portal.Current;}
                finally{(portal as IDisposable)?.Dispose();}
                float y=NeonPhase5A3Highway.HighwayY(x),z=NeonPhase5A3Highway.CenterZ(x);
                foreach(int side in new[]{-1,1})
                {
                    boards.Box(new Vector3(x,y+9f,z+side*6.4f),new Vector3(.18f,1.5f,10f));
                    Label(root,origin,new Vector3(x+(x==t.Start?-.12f:.12f),y+9f,z+side*6.4f),Quaternion.Euler(0,x==t.Start?90f:-90f,0),t.Name+"tunnel  "+(t.End-t.Start)+" m\n80  ·  Licht einschalten",.10f,Color.white);
                }
                yield return "Tunnel portal geometry and signs";
            }
            portals.Finish(root,"A7 tunnel portal apertures",concrete,true,owner);
            yield return "Tunnel portal concrete mesh";
            portalEarth.Finish(root,"A7 portal hillside",grass,true,owner);
            yield return "Tunnel portal hillside mesh";
            int fixtureStations=0;
            for(float x=Mathf.Ceil(from/10f)*10f;x<to;x+=10f)
            {
                float z=NeonPhase5A3Highway.CenterZ(x),y=NeonPhase5A3Highway.HighwayY(x);
                foreach(int side in new[]{-1,1})
                {
                    lights.Box(new Vector3(x,y+6.25f,z+side*3.4f),new Vector3(2.2f,.12f,.2f));
                    lights.Box(new Vector3(x,y+.45f,z+side*(11.97f+Bay(x,t))),new Vector3(.18f,.10f,.06f));
                    // Continuous raised maintenance curb stays beyond the hard shoulder.
                    rails.Box(new Vector3(x,y+.12f,z+side*(12.02f+Bay(x,t))),new Vector3(2f,.24f,.15f));
                }
                if(++fixtureStations%8==0)yield return "Tunnel luminaire and maintenance curb geometry";
            }
            for(float x=Mathf.Ceil((from+1f)/200f)*200f;x<to-20f;x+=200f)
            foreach(int side in new[]{-1,1})
            {
                float z=NeonPhase5A3Highway.CenterZ(x)+side*(12.10f+Bay(x,t)),y=NeonPhase5A3Highway.HighwayY(x);
                exits.Box(new Vector3(x,y+1.15f,z),new Vector3(1.3f,2.3f,.05f));
                Label(root,origin,new Vector3(x,y+2.9f,z-side*.08f),Quaternion.Euler(0,side>0?0:180,0),"NOTAUSGANG\n← 100 m  |  100 m →",.05f,Color.white);
            }
            float bayX=(t.Start+t.End)*.5f;
            if(bayX>=start&&bayX<end)foreach(int side in new[]{-1,1})
                Label(root,origin,new Vector3(bayX,NeonPhase5A3Highway.HighwayY(bayX)+3f,NeonPhase5A3Highway.CenterZ(bayX)+side*14.12f),Quaternion.Euler(0,side>0?0:180,0),"PANNENBUCHT\nSOS 112",.07f,Color.white);
        }
        rails.Finish(root,"A7 steel street furniture",metal,false,owner);
        yield return "Motorway steel furniture mesh";
        details.Finish(root,"A7 delineators",marking!=null?marking:concrete,false,owner);
        yield return "Motorway delineator mesh";
        markers.Finish(root,"A7 delineator black panels",black,false,owner);
        yield return "Motorway reflector panel mesh";
        boards.Finish(root,"A7 tunnel signs",blue,false,owner);
        yield return "Tunnel sign mesh";
        lights.Finish(root,"A7 emissive luminaires",glow,false,owner);
        yield return "Tunnel luminaire mesh";
        exits.Finish(root,"A7 emergency exit elements",green,false,owner);
        yield return "Tunnel emergency exit mesh";
    }
    public static void AppendMapTriangles(List<Vector2> triangles)
    {
        for(float x=NeonPhase5A3Highway.StartX;x<NeonPhase5A3Highway.EndX;)
        {
            float n=Mathf.Min(x+10f,NeonPhase5A3Highway.EndX);
            foreach(int side in new[]{-1,1})AddMapQuad(triangles,new Vector2(x,NeonPhase5A3Highway.CenterZ(x)+side),new Vector2(n,NeonPhase5A3Highway.CenterZ(n)+side),new Vector2(x,NeonPhase5A3Highway.CenterZ(x)+side*11.75f),new Vector2(n,NeonPhase5A3Highway.CenterZ(n)+side*11.75f));
            x=n;
        }
        NeonAutobahnConnections.AppendMap(triangles);
    }
    static void AddMapQuad(List<Vector2> target,Vector2 a,Vector2 b,Vector2 c,Vector2 d){target.AddRange(new[]{a,b,c,b,d,c});}
}
