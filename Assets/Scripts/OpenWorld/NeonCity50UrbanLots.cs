using System;
using System.Collections.Generic;
using UnityEngine;

// City 5.0 public-realm additions on existing plots only. A graphics-only layer:
// no road/terrain mesh mutation, collider, navigation link or new building site.
// Owned by the streamed Chunk 05-05 through the existing City40 controller.
public static class NeonCity50UrbanLots
{
    private const string RootName="City50 connected existing plots";
    private static readonly Rect WestPlaza=Rect.MinMaxRect(177f,132f,201.95f,190f);
    private static readonly Rect EastPlaza=Rect.MinMaxRect(230.05f,136f,242.98f,184f);

    public static void Build(Transform parent)
    {
        if(!NeonCity50.Enabled||parent==null||parent.Find(RootName)!=null)return;
        var root=new GameObject(RootName);root.transform.SetParent(parent,false);
        var owner=root.AddComponent<NeonCity50UrbanVisualLifetime>();
        var paving=Batch(root.transform,"Plaza paving and access paths","Paving");
        var band=Batch(root.transform,"Limestone border courses","StoneWarm");
        var granite=Batch(root.transform,"Retaining edges and planter bases","Granite");
        var soil=Batch(root.transform,"Mulch within bounded planting beds","Soil");
        var metal=Batch(root.transform,"Cycle stands and plaza rail details","MetalDark");
        var wood=Batch(root.transform,"Office court seating slats","Wood");
        var rules=new GroundRules();

        // Complete the tiny park loop. Its south cross-path meets both existing
        // spurs at z73; the foreground has a purpose instead of more open grass.
        Pave(paving,rules,Rect.MinMaxRect(45f,71f,77f,73f),Ground(60,72)+.018f);
        Border(band,new Vector2(45,71),new Vector2(77,71),Ground(60,72)+.019f,.16f);
        Hedge(root.transform,new Vector2(32.7f,74.5f),new Vector2(32.7f,80.1f),Ground(33,77)+.01f,.53f,501);
        Hedge(root.transform,new Vector2(35f,71.0f),new Vector2(42.7f,71.0f),Ground(39,71)+.01f,.59f,503);
        Hedge(root.transform,new Vector2(79.2f,71.2f),new Vector2(87.6f,71.2f),Ground(83,71)+.01f,.54f,509);
        Hedge(root.transform,new Vector2(88.3f,74.3f),new Vector2(88.3f,85.4f),Ground(88,80)+.01f,.57f,521);
        BikeStands(metal,new Vector3(36f,Ground(36,77)+.018f,77),3,0f);
        // A paved support under the cycle stands, clear of the pedestrian loop.
        Pave(paving,rules,Rect.MinMaxRect(34.7f,75.9f,39.1f,78.1f),Ground(36,77)+.017f);

        // Northern corner-house frontages: preserve the two planted gaps and
        // keep a 2.5m clear central approach to each south-facing entrance.
        CornerForecourt(paving,granite,soil,rules,1);
        CornerForecourt(paving,granite,soil,rules,-1);
        Hedge(root.transform,new Vector2(-21f,114.6f),new Vector2(-21f,117.8f),Ground(-21,116)+.016f,.52f,541);
        Hedge(root.transform,new Vector2(-13.6f,114.6f),new Vector2(-13.6f,117.8f),Ground(-14,116)+.016f,.52f,547);

        // Existing tower footprint is x202..230,z142..178, its street face east.
        // East forecourt connects that entrance to the existing x243 sidewalk.
        // West forecourt is an openly accessible sitting court with a direct
        // link from the existing eastern bypass sidewalk; no new parcel added.
        Pave(paving,rules,WestPlaza,-.172f);
        Pave(paving,rules,EastPlaza,-.172f);
        Border(band,new Vector2(177.15f,132.18f),new Vector2(201.80f,132.18f),-.1705f,.20f);
        Border(band,new Vector2(177.15f,189.80f),new Vector2(201.80f,189.80f),-.1705f,.20f);
        Border(band,new Vector2(177.15f,132.18f),new Vector2(177.15f,189.80f),-.1705f,.20f);
        // The west access is a three metre corridor. A short fall joins the
        // existing raised sidewalk at x109,z158..161 with no gap; most of the
        // path follows original ground.
        WalkRamp(paving,granite,rules,new Vector3(109f,.0935f,159.5f),new Vector3(114f,-.172f,159.5f),3f);
        WalkRamp(paving,granite,rules,new Vector3(114f,-.172f,159.5f),new Vector3(177.0f,-.172f,159.5f),3f);
        WalkRamp(paving,granite,rules,new Vector3(239.2f,-.170f,160f),new Vector3(243.0f,.0935f,160f),3f);
        // Link the south and west tower approaches without crossing its shell.
        Pave(paving,rules,Rect.MinMaxRect(201.95f,136f,230.05f,139.2f),-.172f);
        Border(band,new Vector2(202,136.10f),new Vector2(230,136.10f),-.1705f,.18f);
        foreach(var p in new[]{new Vector3(184f,-.157f,138.2f),new Vector3(184f,-.157f,183.2f)})
        {
            soil.Disc(p-Vector3.up*.006f,1.85f,32);
            granite.Ring(p+Vector3.up*.01f,1.85f,1.98f,32);
        }
        NeonCity40Landscape.AddUrbanTree(root.transform,new Vector3(184,-.157f,138.2f),5.5f,60942);
        NeonCity40Landscape.AddUrbanTree(root.transform,new Vector3(184,-.157f,183.2f),5.2f,60947);
        Hedge(root.transform,new Vector2(179.2f,145f),new Vector2(179.2f,152.8f),-.160f,.54f,557);
        Hedge(root.transform,new Vector2(179.2f,167.2f),new Vector2(179.2f,175f),-.160f,.54f,563);
        Hedge(root.transform,new Vector2(232.5f,140.5f),new Vector2(232.5f,147.5f),-.160f,.50f,569);
        Hedge(root.transform,new Vector2(232.5f,176.5f),new Vector2(232.5f,183.5f),-.160f,.50f,571);
        BikeStands(metal,new Vector3(193.3f,-.170f,136.3f),4,0);
        BikeStands(metal,new Vector3(237.4f,-.170f,173.2f),3,90);
        NeonCity40Landscape.AddUrbanBench(wood,metal,new Vector3(188f,-.172f,144f),0);
        NeonCity40Landscape.AddUrbanBench(wood,metal,new Vector3(188f,-.172f,177f),180);
        // Close the old rear planter skirts down to actual terrain. Existing
        // top rims and all authored court colliders are retained exactly.
        foreach(float x in new[]{38f,53f})
        {
            float bottom=Ground(x,139)-.004f,top=.0145f;
            granite.Box(new Vector3(x,(top+bottom)*.5f,136.06f),new Vector3(6.02f,top-bottom,.12f));
            granite.Box(new Vector3(x,(top+bottom)*.5f,141.94f),new Vector3(6.02f,top-bottom,.12f));
            granite.Box(new Vector3(x-2.94f,(top+bottom)*.5f,139f),new Vector3(.12f,top-bottom,5.76f));
            granite.Box(new Vector3(x+2.94f,(top+bottom)*.5f,139f),new Vector3(.12f,top-bottom,5.76f));
        }
        paving.Finish(false);band.Finish(false);granite.Finish();soil.Finish(false);metal.Finish();wood.Finish();
        ReplaceOnlyObsoletePlazaProps(owner);
        Debug.Log("CITY50 URBAN LOTS: park loop x32..89,z71..91; corner courts x+/-11.22..23.08,z109.03..122.43 at actual ground+18mm, short closed-side 3m ramps; west office court x177..201.95,z132..190; east office court x230.05..242.98,z136..184; 3m clear approaches, 10 cycle stands and 2 office benches, no new plots, zero colliders. All requested paving cells checked against exact road rectangles and existing building footprints.");
    }

    private static NeonPilotBatch Batch(Transform p,string name,string key)=>new NeonPilotBatch(p,"City50 "+name,NeonCity40.Material(key));
    private static float Ground(float x,float z)=>NeonCity40Landscape.UrbanGroundHeight(x,z);

    private static void CornerForecourt(NeonPilotBatch paving,NeonPilotBatch granite,NeonPilotBatch soil,GroundRules rules,int side)
    {
        float x0=side>0?11.22f:-23.08f,x1=side>0?23.08f:-11.22f;
        var beds=new[]{Rect.MinMaxRect(side>0?12.2f:-15f,114.1f,side>0?15f:-12.2f,118.1f),
            Rect.MinMaxRect(side>0?19.6f:-22.4f,114.1f,side>0?22.4f:-19.6f,118.1f)};
        // The large court follows the actual existing terrain, only 18mm above
        // it. Its planting holes and the old raised entrance strip stay intact.
        var cuts=new List<float>{x0,x1};foreach(var bed in beds){cuts.Add(bed.xMin);cuts.Add(bed.xMax);}cuts.Sort();
        float[] zs={109.03f,114.1f,118.1f,122.43f};
        for(int x=0;x+1<cuts.Count;x++)for(int z=0;z+1<zs.Length;z++)
        {
            var area=Rect.MinMaxRect(cuts[x],zs[z],cuts[x+1],zs[z+1]);
            bool hole=false;foreach(var bed in beds)if(bed.Contains(area.center))hole=true;
            if(!hole)Pave(paving,rules,area,.018f,true);
        }
        // Eastern beds already have their original City40 soil and stone rims.
        // Only the new western planting receives another low perimeter.
        if(side<0)foreach(var bed in beds)
        {
            float baseY=Ground(bed.center.x,bed.center.y),height=.075f;
            soil.Horizontal(bed.xMin,bed.yMin,bed.xMax,bed.yMax,baseY+.016f);
            granite.Box(new Vector3(bed.center.x,baseY+height*.5f,bed.yMin),new Vector3(bed.width+.10f,height,.10f));
            granite.Box(new Vector3(bed.center.x,baseY+height*.5f,bed.yMax),new Vector3(bed.width+.10f,height,.10f));
            granite.Box(new Vector3(bed.xMin,baseY+height*.5f,bed.center.y),new Vector3(.10f,height,bed.height));
            granite.Box(new Vector3(bed.xMax,baseY+height*.5f,bed.center.y),new Vector3(.10f,height,bed.height));
        }
        foreach(float x in new[]{x0,x1})
        {
            float ground=Ground(x,116);
            granite.Box(new Vector3(x,ground+.011f,115.73f),new Vector3(.06f,.030f,13.40f));
        }
        // Short, 3m-long / 3m-clear visual ramps, with closed sloping stone
        // edges. Neither the municipal sidewalk nor the City40 strip is moved.
        float approachX=side>0?13.5f:-17.15f;
        WalkRamp(paving,granite,rules,new Vector3(approachX,.0935f,109f),
            new Vector3(approachX,Ground(approachX,112f)+.019f,112f),3f);
        if(side>0)
        {
            // Lateral join meets the original strip's existing 12mm edge lip.
            WalkRamp(paving,granite,rules,new Vector3(21.62f,Ground(21.62f,120.7f)+.019f,120.7f),
                new Vector3(18.62f,.090f,120.7f),3f);
        }
        else
        {
            WalkRamp(paving,granite,rules,new Vector3(-17.15f,Ground(-17.15f,119.4f)+.019f,119.4f),
                new Vector3(-17.15f,.078f,122.4f),3f);
            float ground=Ground(-17.15f,122.45f)-.004f,height=.078f-ground;
            granite.Box(new Vector3(-17.15f,ground+height*.5f,122.45f),new Vector3(3.14f,height,.10f));
        }
    }

    private static void Pave(NeonPilotBatch batch,GroundRules rules,Rect area,float height,bool groundRelative=false)
    {
        // No rectangle is allowed to obscure any actual driving surface or
        // enter a building volume. The gate also covers old handcrafted houses.
        for(float z=area.yMin;z<area.yMax-.001f;z+=2f)for(float x=area.xMin;x<area.xMax-.001f;x+=2f)
        {
            float xx=Mathf.Min(x+2f,area.xMax),zz=Mathf.Min(z+2f,area.yMax);
            var cell=Rect.MinMaxRect(x,z,xx,zz);if(!rules.Clear(cell))continue;
            if(groundRelative)batch.UpQuad(new Vector3(x,Ground(x,z)+height,z),new Vector3(x,Ground(x,zz)+height,zz),
                new Vector3(xx,Ground(xx,zz)+height,zz),new Vector3(xx,Ground(xx,z)+height,z));
            else batch.Horizontal(x,z,xx,zz,height);
        }
    }
    private static void WalkRamp(NeonPilotBatch paving,NeonPilotBatch edge,GroundRules rules,Vector3 a,Vector3 b,float width)
    {
        Vector3 axis=(b-a);axis.y=0;float length=axis.magnitude;axis.Normalize();
        Vector3 right=Vector3.Cross(Vector3.up,axis)*width*.5f;
        int pieces=Mathf.CeilToInt(length/2f);
        for(int i=0;i<pieces;i++)
        {
            Vector3 start=Vector3.Lerp(a,b,(float)i/pieces),end=Vector3.Lerp(a,b,(float)(i+1)/pieces);
            Vector3 p=start-right,q=end-right,r=end+right,s=start+right;
            var rect=Rect.MinMaxRect(Mathf.Min(p.x,q.x,r.x,s.x),Mathf.Min(p.z,q.z,r.z,s.z),Mathf.Max(p.x,q.x,r.x,s.x),Mathf.Max(p.z,q.z,r.z,s.z));
            if(!rules.Clear(rect))continue;
            paving.UpQuad(p,q,r,s);
            foreach(int sign in new[]{-1,1})
                RampEdge(edge,start+right*sign,end+right*sign,right.normalized*sign);
        }
    }
    private static void RampEdge(NeonPilotBatch edge,Vector3 a,Vector3 b,Vector3 outward)
    {
        Vector3 axis=b-a;axis.y=0;axis.Normalize();
        Vector3 ia=a+Vector3.up*.010f,ib=b+Vector3.up*.010f;
        Vector3 oa=ia+outward*.07f,ob=ib+outward*.07f;
        Vector3 ia0=new Vector3(ia.x,Ground(ia.x,ia.z)-.006f,ia.z),ib0=new Vector3(ib.x,Ground(ib.x,ib.z)-.006f,ib.z);
        Vector3 oa0=new Vector3(oa.x,Ground(oa.x,oa.z)-.006f,oa.z),ob0=new Vector3(ob.x,Ground(ob.x,ob.z)-.006f,ob.z);
        // Exact slope at both ends: no high-end triangular opening underneath.
        edge.UpQuad(ia,ib,ob,oa);
        FacingQuad(edge,ia0,ia,ib,ib0,-outward);
        FacingQuad(edge,oa0,oa,ob,ob0,outward);
        FacingQuad(edge,ia0,oa0,oa,ia,-axis);
        FacingQuad(edge,ib0,ob0,ob,ib,axis);
    }
    private static void FacingQuad(NeonPilotBatch batch,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 normal)
    {
        if(Vector3.Dot(Vector3.Cross(b-a,c-a),normal)<0)batch.Quad(a,d,c,b);
        else batch.Quad(a,b,c,d);
    }
    private static void Border(NeonPilotBatch batch,Vector2 a,Vector2 b,float y,float width)
    {
        Vector2 n=new Vector2(-(b-a).y,(b-a).x).normalized*width*.5f;
        batch.UpQuad(new Vector3(a.x-n.x,y,a.y-n.y),new Vector3(b.x-n.x,y,b.y-n.y),new Vector3(b.x+n.x,y,b.y+n.y),new Vector3(a.x+n.x,y,a.y+n.y));
    }

    private static void BikeStands(NeonPilotBatch metal,Vector3 start,int count,float yaw)
    {
        Quaternion rotation=Quaternion.Euler(0,yaw,0);
        for(int i=0;i<count;i++)
        {
            Vector3 center=start+rotation*new Vector3(i*.90f,0,0);
            Vector3 previous=center+rotation*new Vector3(-.35f,.03f,0);
            Vector3 next=center+rotation*new Vector3(-.35f,.56f,0);
            metal.Cylinder(previous,next,.025f,.025f,7);previous=next;
            for(int k=1;k<=10;k++)
            {
                float angle=Mathf.PI-k*Mathf.PI/10f;
                next=center+rotation*new Vector3(Mathf.Cos(angle)*.35f,.56f+Mathf.Sin(angle)*.35f,0);
                metal.Cylinder(previous,next,.025f,.025f,7);previous=next;
            }
            next=center+rotation*new Vector3(.35f,.03f,0);metal.Cylinder(previous,next,.025f,.025f,7);
        }
    }

    internal static void Hedge(Transform parent,Vector2 a,Vector2 b,float ground,float height,int seed)
    {
        var go=new GameObject("City50 low mixed hedge "+seed);go.transform.SetParent(parent,false);
        var leaves=Batch(go.transform,"Hedge leaves LOD0","Leaf");var tips=Batch(go.transform,"Hedge tips LOD0","LeafLight");
        var distant=Batch(go.transform,"Hedge coarse leaves LOD1","Leaf");
        // Bounded foliage budget: 12 detailed + 3 coarse leaf polygons per 0.6m.
        var random=new System.Random(seed);float length=Vector2.Distance(a,b);Vector2 axis=(b-a).normalized;
        Vector2 normal=new Vector2(-axis.y,axis.x);int segments=Mathf.CeilToInt(length/.6f);
        for(int segment=0;segment<segments;segment++)
        {
            Vector2 middle=Vector2.Lerp(a,b,(segment+.5f)/segments);
            for(int leaf=0;leaf<12;leaf++)
            {
                float lateral=((float)random.NextDouble()-.5f)*.70f;
                float along=((float)random.NextDouble()-.5f)*.62f;
                Vector2 p=middle+normal*lateral+axis*along;
                float y=ground+.10f+(float)random.NextDouble()*height*.65f;
                Vector3 n=new Vector3((float)random.NextDouble()-.5f,.4f+(float)random.NextDouble(),(float)random.NextDouble()-.5f);
                (leaf%5==0?tips:leaves).Leaf(new Vector3(p.x,y,p.y),n,.17f+(float)random.NextDouble()*.05f);
            }
            for(int leaf=0;leaf<3;leaf++)
            {
                Vector2 p=middle+normal*((float)random.NextDouble()-.5f)*.55f;
                distant.Leaf(new Vector3(p.x,ground+height*.45f,p.y),new Vector3(.3f,1f,.1f),.25f);
            }
        }
        var fine=new List<Renderer>();var r0=leaves.Finish();var r1=tips.Finish();if(r0!=null)fine.Add(r0);if(r1!=null)fine.Add(r1);
        var coarse=distant.Finish(false);if(fine.Count>0&&coarse!=null)
        { var lod=go.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.08f,fine.ToArray()),new LOD(.025f,new Renderer[]{coarse})});lod.RecalculateBounds(); }
    }

    // Existing geometric roads are only read; no navigation inference is used.
    private sealed class GroundRules
    {
        readonly List<Rect> roads=NeonOpenWorldRoads.GetMapRoadSurfaces();
        readonly List<Rect> buildings=new List<Rect>();
        public GroundRules()
        {
            roads.Add(Rect.MinMaxRect(-8,-60,8,70));
            foreach(var site in NeonCityBuildings.GetSites(5,5))
                buildings.Add(Rect.MinMaxRect(site.center.x-site.width*.5f,site.center.y-site.depth*.5f,site.center.x+site.width*.5f,site.center.y+site.depth*.5f));
            buildings.Add(Rect.MinMaxRect(11.2f,53.5f,23f,68.5f));
            buildings.Add(Rect.MinMaxRect(11.2f,122.5f,23f,137.5f));
            buildings.Add(Rect.MinMaxRect(-23f,122.5f,-11.2f,137.5f));
            buildings.Add(Rect.MinMaxRect(23.2f,119.1f,68.2f,130.9f));
        }
        public bool Clear(Rect area)
        {
            foreach(var road in roads)if(area.Overlaps(road))return false;
            foreach(var building in buildings)if(area.Overlaps(building))return false;
            // Rounded corners extend outside the rectilinear union. The only
            // corner-adjacent new paving is safely beyond its radius-6 boundary.
            if(area.xMin<13&&area.xMax>-13&&area.yMin<113&&area.yMax>87)
            {
                foreach(float x in new[]{area.xMin,area.xMax})foreach(float z in new[]{area.yMin,area.yMax})
                {
                    float cx=x<0?-13:13,cz=z<100?87:113;
                    if(Mathf.Abs(x)<13&&Mathf.Abs(z-100)<13&&Vector2.Distance(new Vector2(x,z),new Vector2(cx,cz))>6f)return false;
                }
            }
            return true;
        }
    }

    // Whole authoring volumes of the original props removed by the new plazas.
    private static readonly Bounds[] ObsoletePropVolumes={
            new Bounds(new Vector3(196f,2.3f,148f),new Vector3(9f,5.4f,6f)),
            new Bounds(new Vector3(232.4f,2.3f,144f),new Vector3(2.8f,5.4f,9f)),
            new Bounds(new Vector3(232.4f,2.3f,180f),new Vector3(2.8f,5.4f,9f)) };

    internal static bool ReplacesOldPlant(Vector3 foot)
    {
        foreach (Bounds volume in ObsoletePropVolumes)
            if (volume.Contains(foot + Vector3.up)) return true;
        return false;
    }

    private static void ReplaceOnlyObsoletePlazaProps(NeonCity50UrbanVisualLifetime lifetime)
    {
        foreach(var filter in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
        {
            if(filter.name!="Showcase hedges"&&filter.name!="Showcase facade frames and roof detail")continue;
            if(filter.GetComponent<Collider>()!=null||filter.sharedMesh==null||!filter.sharedMesh.isReadable)continue;
            bool correctChunk=false;for(Transform t=filter.transform;t!=null;t=t.parent)if(t.name=="Chunk 05-05")correctChunk=true;
            if(!correctChunk)continue;
            Mesh original=filter.sharedMesh;Vector3[] vertices=original.vertices;int removed=0;
            var groups=new List<int>[original.subMeshCount];
            for(int sub=0;sub<groups.Length;sub++)
            {
                groups[sub]=new List<int>();int[] indices=original.GetTriangles(sub);
                for(int i=0;i<indices.Length;i+=3)
                {
                    Vector3 a=filter.transform.TransformPoint(vertices[indices[i]]),b=filter.transform.TransformPoint(vertices[indices[i+1]]),c=filter.transform.TransformPoint(vertices[indices[i+2]]);
                    bool omit=false;foreach(Bounds volume in ObsoletePropVolumes)if(volume.Contains(a)&&volume.Contains(b)&&volume.Contains(c)){omit=true;break;}
                    if(omit){removed++;continue;}groups[sub].Add(indices[i]);groups[sub].Add(indices[i+1]);groups[sub].Add(indices[i+2]);
                }
            }
            if(removed==0)continue;
            Mesh visual=UnityEngine.Object.Instantiate(original);visual.name=original.name+" City50 selected complete plaza props omitted";
            for(int sub=0;sub<groups.Length;sub++)visual.SetTriangles(groups[sub],sub);
            visual.RecalculateBounds();lifetime.Replace(filter,original,visual);
            Debug.Log($"CITY50 PLAZA PROP FILTER: {filter.name}; removed={removed} triangles in three complete old prop volumes; source asset and collider untouched");
        }
    }
}

public sealed class NeonCity50UrbanVisualLifetime : MonoBehaviour
{
    private struct Replacement { public MeshFilter filter;public Mesh original,owned; }
    private readonly List<Replacement> replacements=new List<Replacement>();
    public void Replace(MeshFilter filter,Mesh original,Mesh owned)
    { replacements.Add(new Replacement{filter=filter,original=original,owned=owned});filter.sharedMesh=owned; }
    private void OnDestroy()
    {
        foreach(var item in replacements)
        {
            if(item.filter!=null&&item.filter.sharedMesh==item.owned&&item.original!=null)item.filter.sharedMesh=item.original;
            if(item.owned!=null){if(Application.isPlaying)Destroy(item.owned);else DestroyImmediate(item.owned);}
        }
        replacements.Clear();
    }
}
