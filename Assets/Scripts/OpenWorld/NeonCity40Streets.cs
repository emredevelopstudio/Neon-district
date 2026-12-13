using System;
using System.Collections.Generic;
using UnityEngine;

// Source-accurate street surfacing for the bounded City 4.0 pilot. The caller
// owns this root with chunk (5,5); original geometry/colliders stay authoritative.
public static class NeonCity40Streets
{
    private static readonly Rect Area = Rect.MinMaxRect(-75f,60f,245f,240f);
    private const string RootName = "City 4.0 streets";
    private const float CurbFaceSeparation = .001f;

    public static void Build(Transform parent)
    {
        if (parent == null || parent.Find(RootName) != null) return;
        foreach (string key in new[] { "Asphalt", "AsphaltPatch", "Paving", "Grass", "Granite", "StoneCool", "RoadPaint", "Rubber", "Grate", "MetalDark", "Bronze" })
            if (NeonCity40.Material(key) == null) throw new InvalidOperationException("City40 street material missing: " + key);
        var root = new GameObject(RootName); root.transform.SetParent(parent,false);
        var lifetime = root.AddComponent<NeonCity40StreetLifetime>();
        var asphalt = Batch(root.transform,"Asphalt wearing course","Asphalt");
        var paving = Batch(root.transform,"Metric jointed sidewalks","Paving");
        var paint = Batch(root.transform,"Original markings with worn paint finish","RoadPaint");
        var grass = Batch(root.transform,"Natural existing grass ground","Grass");
        int copied = 0;
        // Exact source identities are deliberate: new facade, park and grass
        // geometry must never be recaptured as paving on a streamed rebuild.
        var sourceFilters = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None);
        // Entity allocation changes after a chunk reload. Sort only City50 by
        // stable hierarchy identity so equal source geometry yields equal meshes.
        if (NeonCity50.Enabled)
            Array.Sort(sourceFilters, (a,b) => string.CompareOrdinal(SourcePath(a.transform),SourcePath(b.transform)));
        foreach (var filter in sourceFilters)
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || !renderer.enabled || filter.transform.IsChildOf(root.transform) ||
                filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
            Bounds bounds = renderer.bounds;
            if (bounds.max.x < Area.xMin || bounds.min.x > Area.xMax || bounds.max.z < Area.yMin || bounds.min.z > Area.yMax || bounds.min.y > .3f) continue;
            int surface = SourceKind(filter.name);
            // All original roads already use the common world-projected surface.
            // Asphalt and paint now use their shared world-projected materials
            // on the original meshes. Do not duplicate them a few millimetres
            // above the source: that causes depth overlap and overrides yellow.
            if (surface == 0 || surface == 1 || surface == 3) continue;
            CopySurface(filter,surface == 1 ? asphalt : surface == 2 ? paving : surface == 3 ? paint : grass,
                1f,surface == 4 ? .001f : surface == 3 ? .0017f : .003f);
            copied++;
        }
        asphalt.Finish(false); paving.Finish(false); paint.Finish(false); grass.Finish(false);
        SurfaceWear(root.transform);
        CurbAndDrainage(root.transform);
        Signals(root.transform,lifetime);
        int triangles = 0;
        foreach (var f in root.GetComponentsInChildren<MeshFilter>()) triangles += f.sharedMesh.triangles.Length/3;
        if (root.GetComponentsInChildren<Collider>(true).Length != 0) throw new InvalidOperationException("City40 street visual root contains a collider");
        Debug.Log($"CITY40 STREETS: sources={copied}; triangles={triangles}; zero colliders; original road, pavement and marking mesh coordinates preserved");
    }

    private static string SourcePath(Transform source)
    {
        string path = source.name;
        for (var parent = source.parent; parent != null; parent = parent.parent)
            path = parent.name + "/" + path;
        return path;
    }

    private static NeonPilotBatch Batch(Transform parent,string label,string material) =>
        new NeonPilotBatch(parent,"City40 " + label,NeonCity40.Material(material));

    private static int SourceKind(string name)
    {
        switch (name)
        {
            case "Road": case "Original workshop road": case "Roads 4,5": case "Roads 5,5":
            case "Roads workshop rounded corners": case "Workshop block parking surface": return 1;
            case "Workshop crossing sidewalks": case "Workshop block pavement":
            case "Northern row paved frontage and rear court": case "Right sidewalk":
            case "Left sidewalk": case "Left sidewalk south": case "Left sidewalk north":
            case "City sidewalks and curbs": case "Phase 4 north frontage":
            case "Showcase courtyards": case "Showcase curb and pavement": return 2;
            case "Workshop crossing lines": case "Lane markings": case "Workshop block parking markings":
            case "City markings and crosswalks": case "Center line": return 3;
            case "Ground": return 4;
            default: return 0;
        }
    }

    private static void CopySurface(MeshFilter source,NeonPilotBatch batch,float scale,float elevation)
    {
        Mesh mesh = source.sharedMesh;
        Vector3[] vertices = mesh.vertices; int[] indices = mesh.triangles;
        for (int t=0;t<indices.Length;t+=3)
        {
            Vector3 a=source.transform.TransformPoint(vertices[indices[t]]),
                b=source.transform.TransformPoint(vertices[indices[t+1]]),
                c=source.transform.TransformPoint(vertices[indices[t+2]]);
            if (Vector3.Cross(b-a,c-a).y <= .000001f || Mathf.Min(a.y,b.y,c.y) > .3f) continue;
            if (Mathf.Max(a.x,b.x,c.x)<Area.xMin || Mathf.Min(a.x,b.x,c.x)>Area.xMax ||
                Mathf.Max(a.z,b.z,c.z)<Area.yMin || Mathf.Min(a.z,b.z,c.z)>Area.yMax) continue;
            var polygon = new List<Vector3> { a,b,c };
            polygon=Clip(polygon,0,Area.xMin,true); polygon=Clip(polygon,0,Area.xMax,false);
            polygon=Clip(polygon,2,Area.yMin,true); polygon=Clip(polygon,2,Area.yMax,false);
            for (int k=1;k+1<polygon.Count;k++)
                batch.Triangle(polygon[0]+Vector3.up*elevation,polygon[k]+Vector3.up*elevation,polygon[k+1]+Vector3.up*elevation,scale);
        }
    }

    private static List<Vector3> Clip(List<Vector3> input,int axis,float edge,bool keepGreater)
    {
        var result=new List<Vector3>(); if(input.Count==0)return result;
        Vector3 a=input[input.Count-1]; bool insideA=keepGreater?a[axis]>=edge:a[axis]<=edge;
        foreach(Vector3 b in input)
        {
            bool insideB=keepGreater?b[axis]>=edge:b[axis]<=edge;
            if(insideA!=insideB)result.Add(Vector3.LerpUnclamped(a,b,(edge-a[axis])/(b[axis]-a[axis])));
            if(insideB)result.Add(b);a=b;insideA=insideB;
        }
        return result;
    }

    private static void SurfaceWear(Transform root)
    {
        var patches=Batch(root,"Small irregular resurfacing","AsphaltPatch");
        var seams=Batch(root,"Fine sealed asphalt seams","Rubber");
        // A few longitudinal maintenance strips, well outside the paint. They
        // follow metre-scale irregular boundaries instead of rectangular decals.
        Repair(patches,seams,new Vector2(-5.25f,65f),new Vector2(-5.1f,81f),.47f,41);
        Repair(patches,seams,new Vector2(5.25f,118f),new Vector2(5.02f,140f),.39f,29);
        Repair(patches,seams,new Vector2(23f,105.6f),new Vector2(43f,105.45f),.52f,31);
        Repair(patches,seams,new Vector2(-53f,94.7f),new Vector2(-39f,94.9f),.40f,63);
        Repair(patches,seams,new Vector2(97.2f,119f),new Vector2(97.4f,139f),.36f,17);
        // Hairline repairs with an interrupted, non-repeating route.
        var crack=new[] { new Vector2(-4.5f,121),new Vector2(-3.8f,122.1f),new Vector2(-3.65f,123.4f),new Vector2(-2.9f,124.0f),new Vector2(-2.55f,125.4f) };
        for(int i=1;i<crack.Length;i++) Strip(seams,crack[i-1],crack[i],.008f,.0292f);
        // Uniform base asphalt needs no second asphalt mesh over the road.
        // Local tar seams remain a separate, subtle maintenance detail.
        seams.Finish(false);
    }

    private static void Repair(NeonPilotBatch patch,NeonPilotBatch seam,Vector2 start,Vector2 end,float width,int seed)
    {
        Vector2 direction=(end-start).normalized, normal=new Vector2(-direction.y,direction.x);
        float length=Vector2.Distance(start,end); int segments=Mathf.CeilToInt(length/1.7f);
        var random=new System.Random(seed);
        Vector2 left=start-normal*width*.35f,right=start+normal*width*.35f;
        for(int i=1;i<=segments;i++)
        {
            Vector2 middle=Vector2.Lerp(start,end,(float)i/segments);
            float taper=i==segments?.35f:.76f+(float)random.NextDouble()*.25f;
            Vector2 nextLeft=middle-normal*width*taper,nextRight=middle+normal*width*(taper*.65f);
            patch.UpQuad(P(left,.029f),P(nextLeft,.029f),P(nextRight,.029f),P(right,.029f),1f);
            if(i%3!=0)Strip(seam,left,nextLeft,.006f,.0295f);
            left=nextLeft;right=nextRight;
        }
    }

    private static Vector3 P(Vector2 p,float y)=>new Vector3(p.x,y,p.y);
    private static void Strip(NeonPilotBatch batch,Vector2 a,Vector2 b,float width,float y)
    {
        Vector2 n=new Vector2(-(b-a).y,(b-a).x).normalized*width*.5f;
        batch.UpQuad(P(a-n,y),P(b-n,y),P(b+n,y),P(a+n,y));
    }

    private static void CurbAndDrainage(Transform root)
    {
        var granite=Batch(root,"Segmented granite curb stones","Granite");
        var gutter=Batch(root,"Separate granite drainage channels","StoneCool");
        var grate=Batch(root,"Cast iron drain bars and manholes","Grate");
        var dark=Batch(root,"Drain apertures and fine joints","MetalDark");
        foreach(int sx in new[]{-1,1})
        {
            if (NeonCity50.Enabled)
            {
                // Authored road is 16m wide until z70, streamed road 14m after.
                // The deliberate z70..75 opening is the existing parking access.
                CurbRun(granite,gutter,new Vector2(sx*8f,60f),new Vector2(sx*8f,70f),new Vector2(sx,0));
                CurbRun(granite,gutter,new Vector2(sx*7f,75f),new Vector2(sx*7f,87f),new Vector2(sx,0));
            }
            else CurbRun(granite,gutter,new Vector2(sx*7f,60f),new Vector2(sx*7f,87f),new Vector2(sx,0));
            if(sx>0)
            {
                CurbRun(granite,gutter,new Vector2(7,113),new Vector2(7,151),Vector2.right);
                CurbRun(granite,gutter,new Vector2(7,159),new Vector2(7,175),Vector2.right);
            }
            else CurbRun(granite,gutter,new Vector2(-7,113),new Vector2(-7,175),Vector2.left);
            foreach(int sz in new[]{-1,1})
            {
                CurbRun(granite,gutter,new Vector2(sx*13,100+sz*7),new Vector2(sx*75,100+sz*7),new Vector2(0,sz));
                Vector2 center=new Vector2(sx*13,100+sz*13);
                // Keep the sixteen-section boundary, with the visual front
                // 1 mm roadward of the original wall to avoid depth fighting.
                for(int i=0;i<16;i++)
                {
                    float a=i*Mathf.PI/32f,b=(i+1)*Mathf.PI/32f;
                    Vector2 da=new Vector2(-sx*Mathf.Cos(a),-sz*Mathf.Sin(a));
                    Vector2 db=new Vector2(-sx*Mathf.Cos(b),-sz*Mathf.Sin(b));
                    Vector2 outerA=center+da*(6f+CurbFaceSeparation),outerB=center+db*(6f+CurbFaceSeparation),innerA=center+da*5.76f,innerB=center+db*5.76f;
                    granite.UpQuad(P(outerA,.095f),P(outerB,.095f),P(innerB,.095f),P(innerA,.095f));
                    granite.Quad(P(outerA,.025f),P(outerA,.095f),P(outerB,.095f),P(outerB,.025f));
                    granite.Quad(P(outerB,.025f),P(outerB,.095f),P(outerA,.095f),P(outerA,.025f));
                    // A 4 mm cut across the top separates individual granite units.
                    Strip(dark,outerA,innerA,.004f,.0956f);
                }
            }
            foreach(float z in new[]{80f,127f,144f,168f}) Drain(grate,dark,new Vector3(sx*6.83f,.031f,z),false);
        }
        CurbRun(granite,gutter,new Vector2(13,151),new Vector2(93,151),Vector2.down);
        CurbRun(granite,gutter,new Vector2(13,159),new Vector2(107,159),Vector2.up);
        CurbRun(granite,gutter,new Vector2(93,113),new Vector2(93,149),Vector2.left);
        CurbRun(granite,gutter,new Vector2(107,113),new Vector2(107,159),Vector2.right);
        foreach(float x in new[]{-54f,-28f,29f,53f})
            foreach(int sz in new[]{-1,1})Drain(grate,dark,new Vector3(x,.031f,100+sz*6.83f),true);
        foreach(Vector3 position in new[]{new Vector3(-2.9f,.031f,82f),new Vector3(23,.031f,103.7f),new Vector3(4.2f,.031f,137f),new Vector3(100,.031f,131f)})
            Manhole(grate,dark,position);
        granite.Finish();gutter.Finish(false);grate.Finish(false);dark.Finish(false);
    }

    private static void CurbRun(NeonPilotBatch curb,NeonPilotBatch gutter,Vector2 start,Vector2 end,Vector2 sidewalk)
    {
        float length=Vector2.Distance(start,end);Vector2 along=(end-start).normalized;
        for(float t=0;t<length-.001f;t+=1f)
        {
            float part=Mathf.Min(.994f,length-t-.006f);if(part<=0)continue;
            // Original walls remain behind the 6 mm joints and retain their
            // colliders. Only the non-collidable granite finish moves roadward.
            Vector2 center=start+along*(t+part*.5f)+sidewalk*(.12f-CurbFaceSeparation);
            curb.Box(P(center,.061f),Mathf.Abs(along.x)>.5f?new Vector3(part,.068f,.24f):new Vector3(.24f,.068f,part));
            // Each gutter unit has the same expansion joint as the curb above it.
            Vector2 a=start+along*(t+.008f)-sidewalk*.012f,b=start+along*(t+part)-sidewalk*.012f;
            gutter.UpQuad(P(a,.0293f),P(b,.0293f),P(b-sidewalk*.27f,.0293f),P(a-sidewalk*.27f,.0293f));
        }
    }

    private static void Drain(NeonPilotBatch metal,NeonPilotBatch recess,Vector3 center,bool rotate)
    {
        // Separate narrow openings, rather than a large black rectangle, leave
        // the underlying road surface visible between the cast iron crossbars.
        for(int i=0;i<9;i++)
        {
            Vector3 p=center+(rotate?Vector3.right:Vector3.forward)*(-.28f+i*.07f);
            metal.Box(p,rotate?new Vector3(.025f,.008f,.26f):new Vector3(.26f,.008f,.025f));
            if(i<8)recess.Box(p+(rotate?Vector3.right:Vector3.forward)*.034f-Vector3.up*.003f,
                rotate?new Vector3(.035f,.002f,.19f):new Vector3(.19f,.002f,.035f));
        }
        foreach(float side in new[]{-.135f,.135f})
            metal.Box(center+(rotate?Vector3.forward:Vector3.right)*side,
                rotate?new Vector3(.60f,.009f,.022f):new Vector3(.022f,.009f,.60f));
    }

    private static void Manhole(NeonPilotBatch iron,NeonPilotBatch dark,Vector3 center)
    {
        iron.Ring(center,.425f,.465f,32); dark.Ring(center+Vector3.up*.0003f,.410f,.425f,32);
        iron.Disc(center-Vector3.up*.0005f,.410f,32);
        // Raised cross hatch belongs to the circular cast lid, clipped by each
        // chord length; no square stamp extends beyond its rim.
        for(int axis=0;axis<2;axis++)for(int i=-4;i<=4;i++)
        {
            float coordinate=i*.075f, half=Mathf.Sqrt(.365f*.365f-coordinate*coordinate);
            Vector2 a=axis==0?new Vector2(center.x-half,center.z+coordinate):new Vector2(center.x+coordinate,center.z-half);
            Vector2 b=axis==0?new Vector2(center.x+half,center.z+coordinate):new Vector2(center.x+coordinate,center.z+half);
            Strip(dark,a,b,.007f,center.y+.001f);
        }
        foreach(float side in new[]{-.26f,.26f})dark.Ring(center+new Vector3(side,.0015f,0),.018f,.034f,10);
    }

    private static void Signals(Transform parent,NeonCity40StreetLifetime lifetime)
    {
        var original=new List<MeshRenderer>(); Material red=null,amber=null,green=null;
        foreach(var renderer in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if(!renderer.enabled||renderer.transform.IsChildOf(parent))continue;
            string n=renderer.name;
            if(n!="Workshop crossing signals"&&n!="Workshop signal red"&&n!="Workshop signal amber"&&n!="Workshop signal green")continue;
            Bounds b=renderer.bounds;
            if(b.min.x<Area.xMin||b.max.x>Area.xMax||b.min.z<Area.yMin||b.max.z>Area.yMax)continue;
            original.Add(renderer);
            if(n=="Workshop signal red")red=renderer.sharedMaterial;
            if(n=="Workshop signal amber")amber=renderer.sharedMaterial;
            if(n=="Workshop signal green")green=renderer.sharedMaterial;
        }
        // An unexpected/missing source leaves its original fixture untouched.
        if(original.Count==0||red==null||amber==null||green==null)return;
        var root=new GameObject("City40 crossing signal furniture LOD");root.transform.SetParent(parent,false);
        var shell=Batch(root.transform,"Rounded signal housings and posts","MetalDark");
        var trim=Batch(root.transform,"Signal mounting hardware","Grate");
        var redBatch=new NeonPilotBatch(root.transform,"City40 round red lenses",red);
        var amberBatch=new NeonPilotBatch(root.transform,"City40 round amber lenses",amber);
        var greenBatch=new NeonPilotBatch(root.transform,"City40 round green lenses",green);
        foreach(int sx in new[]{-1,1})foreach(int sz in new[]{-1,1})
        {
            Vector3 post=new Vector3(sx*10,.09f,100+sz*10);
            shell.Cylinder(post,post+Vector3.up*4.22f,.074f,.066f,10);
            trim.Cylinder(post,post+Vector3.up*.14f,.115f,.105f,10);
            shell.Disc(post+Vector3.up*4.22f,.066f,10);
            foreach(Vector3 normal in new[]{new Vector3(0,0,-sz),new Vector3(-sx,0,0)})
            {
                Vector3 center=new Vector3(post.x,3.75f,post.z)+normal*.24f;
                RoundedHousing(shell,center,normal,.45f,1.15f,.24f,.085f);
                foreach(float y in new[]{-.35f,0,.35f})
                {
                    Vector3 lens=center+Vector3.up*y+normal*.129f;
                    FaceRing(trim,lens,normal,.102f,.121f,16);
                    FaceDisc(y>.1f?redBatch:y<-.1f?greenBatch:amberBatch,lens+normal*.003f,normal,.099f,18);
                    Visor(shell,lens,normal);
                }
                foreach(float y in new[]{-.40f,.40f})
                    shell.Cylinder(new Vector3(post.x,3.75f+y,post.z),center+Vector3.up*y-normal*.13f,.034f,.034f,8);
            }
        }
        var renderers=new List<Renderer>();
        foreach(var batch in new[]{shell,trim,redBatch,amberBatch,greenBatch})
        { var r=batch.Finish();if(r!=null)renderers.Add(r); }
        if(renderers.Count!=5){UnityEngine.Object.Destroy(root);return;}
        var lod=root.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.045f,renderers.ToArray())});lod.RecalculateBounds();
        foreach(var renderer in original)lifetime.Hide(renderer);
    }

    private static void RoundedHousing(NeonPilotBatch batch,Vector3 center,Vector3 normal,float width,float height,float depth,float radius)
    {
        Vector3 right=Vector3.Cross(Vector3.up,normal).normalized;
        var points=new List<Vector2>();
        // Counterclockwise contour as seen from its forward face.
        for(int corner=0;corner<4;corner++)
        {
            float angle=corner*Mathf.PI*.5f;
            float sx=corner==0||corner==3?1:-1,sy=corner<2?1:-1;
            Vector2 c=new Vector2(sx*(width*.5f-radius),sy*(height*.5f-radius));
            for(int i=0;i<=3;i++){float a=angle+i*Mathf.PI/6f;points.Add(c+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*radius);}
        }
        for(int i=0;i<points.Count;i++)
        {
            Vector2 a=points[i],b=points[(i+1)%points.Count];
            Vector3 pa=center+right*a.x+Vector3.up*a.y,pb=center+right*b.x+Vector3.up*b.y;
            Vector3 front=center+normal*depth*.5f,back=center-normal*depth*.5f;
            batch.Quad(front,pa+normal*depth*.5f,pb+normal*depth*.5f,front);
            batch.Quad(back,pb-normal*depth*.5f,pa-normal*depth*.5f,back);
            batch.Quad(pa-normal*depth*.5f,pb-normal*depth*.5f,pb+normal*depth*.5f,pa+normal*depth*.5f);
        }
    }

    private static void FaceDisc(NeonPilotBatch batch,Vector3 center,Vector3 normal,float radius,int segments)
    {
        Vector3 right=Vector3.Cross(Vector3.up,normal).normalized;
        for(int i=0;i<segments;i++)
        {
            float a=i*Mathf.PI*2/segments,b=(i+1)*Mathf.PI*2/segments;
            Vector3 p=center+(right*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a))*radius;
            Vector3 q=center+(right*Mathf.Cos(b)+Vector3.up*Mathf.Sin(b))*radius;
            batch.Quad(center,p,q,center);
        }
    }
    private static void FaceRing(NeonPilotBatch batch,Vector3 center,Vector3 normal,float inner,float outer,int segments)
    {
        Vector3 right=Vector3.Cross(Vector3.up,normal).normalized;
        for(int i=0;i<segments;i++)
        {
            float a=i*Mathf.PI*2/segments,b=(i+1)*Mathf.PI*2/segments;
            Vector3 p=right*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a),q=right*Mathf.Cos(b)+Vector3.up*Mathf.Sin(b);
            batch.Quad(center+p*inner,center+p*outer,center+q*outer,center+q*inner);
        }
    }
    private static void Visor(NeonPilotBatch batch,Vector3 center,Vector3 normal)
    {
        Vector3 right=Vector3.Cross(Vector3.up,normal).normalized;
        for(int i=0;i<8;i++)
        {
            float a=i*Mathf.PI/8,b=(i+1)*Mathf.PI/8;
            Vector3 p=center+(right*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a))*.125f;
            Vector3 q=center+(right*Mathf.Cos(b)+Vector3.up*Mathf.Sin(b))*.125f;
            batch.Quad(p,q,q+normal*.18f,p+normal*.18f);
            batch.Quad(p+normal*.18f,q+normal*.18f,q,p);
        }
    }
}

// Only renderer state is temporarily changed. Chunk unloading restores a source
// still alive on a neighbouring chunk; neither its object nor collider is touched.
public sealed class NeonCity40StreetLifetime : MonoBehaviour
{
    private readonly List<Renderer> hidden=new List<Renderer>();
    public void Hide(Renderer renderer)
    { if(renderer!=null&&renderer.enabled){hidden.Add(renderer);renderer.enabled=false;} }
    private void OnDestroy(){foreach(var renderer in hidden)if(renderer!=null)renderer.enabled=true;hidden.Clear();}
}


