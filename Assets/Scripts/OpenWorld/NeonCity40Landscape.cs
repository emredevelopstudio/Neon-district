using System;
using System.Collections.Generic;
using UnityEngine;

// A bounded, reusable pocket garden for the crossing. Geometry is visual only:
// no collider, shared-material mutation, terrain replacement, or global RNG use.
// All vertices are world-space; NeonPilotBatch converts them to its owner.
public static class NeonCity40Landscape
{
    private const string RootName = "City40 pocket gardens";
    private struct Crown
    {
        public Vector3 center, stem;
        public float radius;
        public Crown(Vector3 center,Vector3 stem,float radius) { this.center=center;this.stem=stem;this.radius=radius; }
    }

    public static void Build(Transform parent)
    {
        if(parent==null || parent.Find(RootName)!=null) return;
        if(NeonCity40.Material("Leaf")==null || NeonCity40.Material("Paving")==null)
        { Debug.LogError("CITY40 LANDSCAPE: material palette missing; garden omitted."); return; }
        var root=new GameObject(RootName);
        root.transform.SetParent(parent,false);
        var paving=Batch(root.transform,"City40 garden walking paths","Paving");
        var stone=Batch(root.transform,"City40 garden edging and planters","Granite");
        var soil=Batch(root.transform,"City40 bounded planting soil","Soil");
        var wood=Batch(root.transform,"City40 timber benches","Wood");
        var metal=Batch(root.transform,"City40 seating frames and waste bins","MetalDark");
        var dark=Batch(root.transform,"City40 waste bin insets","Rubber");

        // Existing forecourt ends at x30; these paths occupy only the grass
        // east of it. Main path meets the existing south crossing sidewalk.
        Path(paving,32f,88.5f,88f,91f);
        Path(paving,45f,73f,49f,88.5f);
        Path(paving,73f,73f,77f,88.5f);
        foreach(Vector2 segment in new[] {new Vector2(32f,45f),new Vector2(49f,73f),new Vector2(77f,88f)})
            Edge(stone,new Vector2(segment.x,88.44f),new Vector2(segment.y,88.44f));
        foreach(float x in new[] {44.94f,49.06f,72.94f,77.06f})
            Edge(stone,new Vector2(x,73f),new Vector2(x,88.44f));

        // A direct, narrow approach links the north crossing sidewalk to the
        // corner-house door at z122.5; planting stays outside that corridor.
        paving.UpQuad(new Vector3(16f,.091f,109f),new Vector3(16f,.078f,110f),
            new Vector3(18.5f,.078f,110f),new Vector3(18.5f,.091f,109f));
        paving.Horizontal(16f,110f,18.5f,122.4f,.078f);
        EntranceEdge(stone,15.94f);
        EntranceEdge(stone,18.56f);
        foreach(float x in new[] {13.6f,21f})
        {
            float g=Ground(x,116f);
            GroundPatch(soil,x-1.4f,114.1f,x+1.4f,118.1f,.014f);
            stone.Box(new Vector3(x,g+.04f,114.12f),new Vector3(2.88f,.08f,.10f));
            stone.Box(new Vector3(x,g+.04f,118.08f),new Vector3(2.88f,.08f,.10f));
            stone.Box(new Vector3(x-1.39f,g+.04f,116.1f),new Vector3(.10f,.08f,3.86f));
            stone.Box(new Vector3(x+1.39f,g+.04f,116.1f),new Vector3(.10f,.08f,3.86f));
            Shrub(root.transform,new Vector3(x,g+.015f,116f),.62f,Mathf.RoundToInt(x*517f));
        }
        Vector3[] mainTrees={new Vector3(34f,0f,84f),new Vector3(58f,0f,81f),new Vector3(82f,0f,82.5f),new Vector3(36.2f,0f,72.8f),new Vector3(65f,0f,76f),new Vector3(86f,0f,74.5f)};
        float[] heights={8.0f,7.4f,8.6f,6.8f,7.6f,6.5f};
        for(int i=0;i<(NeonCityGreenPlan.Enabled?mainTrees.Length:3);i++)
        {
            Vector3 p=mainTrees[i];p.y=Ground(p.x,p.z)+.012f;
            soil.Disc(p,1.75f,32);
            stone.Ring(p+Vector3.up*.018f,1.74f,1.83f,32);
            float treeHeight=NeonCityGreenPlan.Enabled?heights[i]:i==0?7.4f:i==1?6.8f:7.8f;
            Tree(root.transform,p,treeHeight,18341+i*177,false);
        }

        // These exact 6x6m holes are authored by NeonPhase43CityBlock. No soil
        // or grass is laid across its surrounding collidable paved court.
        foreach(float x in new[] {38f,53f})
        {
            float g=Ground(x,139f);
            GroundPatch(soil,x-2.97f,136.03f,x+2.97f,141.97f,.013f);
            stone.Box(new Vector3(x,.075f,136.06f),new Vector3(6.02f,.12f,.12f));
            stone.Box(new Vector3(x,.075f,141.94f),new Vector3(6.02f,.12f,.12f));
            stone.Box(new Vector3(x-2.94f,.075f,139f),new Vector3(.12f,.12f,5.76f));
            stone.Box(new Vector3(x+2.94f,.075f,139f),new Vector3(.12f,.12f,5.76f));
            Tree(root.transform,new Vector3(x,g+.012f,139f),x<40f?4.7f:4.25f,x<40f?73011:73013,true);
        }

        Bench(wood,metal,new Vector3(41f,Ground(41f,87.15f),87.15f),0f);
        Bench(wood,metal,new Vector3(67.5f,Ground(67.5f,87.15f),87.15f),0f);
        Bench(wood,metal,new Vector3(50.4f,Ground(50.4f,77.3f),77.3f),90f);
        Bench(wood,metal,new Vector3(43.5f,.028f,139f),90f);
        Bench(wood,metal,new Vector3(58.8f,.028f,139f),270f);
        Bin(metal,dark,new Vector3(43f,Ground(43f,87f),87f));
        Bin(metal,dark,new Vector3(69.5f,Ground(69.5f,87f),87f));
        Bin(metal,dark,new Vector3(44f,.028f,141.1f));

        Vector3[] shrubs={new Vector3(39.7f,0f,85.5f),new Vector3(64f,0f,85.8f),new Vector3(85.3f,0f,86f)};
        for(int i=0;i<shrubs.Length;i++)
        {
            Vector3 p=shrubs[i];p.y=Ground(p.x,p.z)+.013f;
            soil.Disc(p,1.12f,24);
            Shrub(root.transform,p,1f+i*.06f,4701+i*91);
        }
        foreach(float x in new[] {51.2f,70.6f})
        {
            Vector3 p=new Vector3(x,Ground(x,86.8f),86.8f);
            Planter(stone,soil,p);
            Shrub(root.transform,p+Vector3.up*.40f,.72f,Mathf.RoundToInt(x*93f));
        }
        if (NeonCity50.Enabled) NeonCity50UrbanLots.Build(root.transform);
        if (NeonCity50.Enabled) NeonCityVegetation.BuildLawns(root.transform);
        paving.Finish(false);stone.Finish();soil.Finish(false);wood.Finish();metal.Finish();dark.Finish(false);
        int triangles=0,renderers=0;
        foreach(var f in root.GetComponentsInChildren<MeshFilter>())
            if(f.sharedMesh!=null) {triangles+=f.sharedMesh.triangles.Length/3;renderers++;}
        if (NeonCity50.Enabled) Debug.Log($"CITY50 LANDSCAPE: pocket park, existing-plot plazas and connected paths; {triangles} furnishing triangles, {renderers} furnishing material batches; city canopy/turf/trunk instances owned by the downtown vegetation bank.");
        else Debug.Log($"CITY40 LANDSCAPE: 5 trees, 7 shrubs, 5 benches, 3 bins, 2 planters; {triangles} total triangles including both foliage LODs, {renderers} material batches; zero new colliders. Thin leaf LODs are culled at distance; branch/trunk meshes remain.");
        if(triangles>200000) Debug.LogError("CITY40 LANDSCAPE: foliage geometry exceeded the 200k triangle acceptance budget.");
    }

    private static NeonPilotBatch Batch(Transform p,string name,string key) => new NeonPilotBatch(p,name,NeonCity40.Material(key));
    private static float Ground(float x,float z)
    {
        float terrain=OpenWorldLandscape.GroundSurfaceHeight(x,z);
        // Only the original 200x200m authored ground box raises the visible
        // ground to -.07m. Rear courtyard holes lie outside it and follow
        // the actual streamed terrain, so their soil and roots cannot float.
        return Mathf.Abs(x)<=100f && Mathf.Abs(z)<=100f ? Mathf.Max(-.07f,terrain) : terrain;
    }
    private static float PathHeight(float x,float z)
    {
        float low=Ground(x,z)+.018f;
        return Mathf.Lerp(low,Mathf.Max(low,.085f),Mathf.InverseLerp(88.5f,91f,z));
    }
    private static void EntranceEdge(NeonPilotBatch stone,float x)
    {
        // The north lot is .20m below the sidewalk. Only narrow retaining
        // stones close the entry path's sides, rather than a floating sheet
        // or a large new concrete fill across the surrounding planting area.
        for(float z=109f;z<122.4f;z+=1f)
        {
            float length=Mathf.Min(1f,122.4f-z),centerZ=z+length*.5f;
            float bottom=Ground(x,centerZ)-.005f;
            float top=Mathf.Lerp(.091f,.078f,Mathf.Clamp01(centerZ-109f))+.012f;
            stone.Box(new Vector3(x,(bottom+top)*.5f,centerZ),new Vector3(.12f,top-bottom,length-.012f));
        }
    }
    private static void Path(NeonPilotBatch batch,float x0,float z0,float x1,float z1)
    {
        for(float z=z0;z<z1;z+=2f) for(float x=x0;x<x1;x+=2f)
        {
            float xx=Mathf.Min(x+2f,x1),zz=Mathf.Min(z+2f,z1);
            batch.UpQuad(new Vector3(x,PathHeight(x,z),z),new Vector3(x,PathHeight(x,zz),zz),
                new Vector3(xx,PathHeight(xx,zz),zz),new Vector3(xx,PathHeight(xx,z),z));
        }
    }
    private static void Edge(NeonPilotBatch batch,Vector2 a,Vector2 b)
    {
        float length=Vector2.Distance(a,b);int count=Mathf.CeilToInt(length);
        Vector2 axis=(b-a).normalized;
        for(int i=0;i<count;i++)
        {
            float lengthHere=Mathf.Min(1f,length-i);
            Vector2 p=a+axis*(i+lengthHere*.5f);
            batch.Box(new Vector3(p.x,PathHeight(p.x,p.y)+.016f,p.y),
                Mathf.Abs(axis.x)>.5f?new Vector3(lengthHere-.012f,.034f,.11f):new Vector3(.11f,.034f,lengthHere-.012f));
        }
    }
    private static void GroundPatch(NeonPilotBatch batch,float x0,float z0,float x1,float z1,float offset)
    {
        for(float z=z0;z<z1;z+=2f) for(float x=x0;x<x1;x+=2f)
        {
            float xx=Mathf.Min(x+2f,x1),zz=Mathf.Min(z+2f,z1);
            batch.UpQuad(new Vector3(x,Ground(x,z)+offset,z),new Vector3(x,Ground(x,zz)+offset,zz),
                new Vector3(xx,Ground(xx,zz)+offset,zz),new Vector3(xx,Ground(xx,z)+offset,z));
        }
    }

    // Existing tree generator reused by the two explicitly positioned plaza trees.
    public static void AddUrbanTree(Transform parent,Vector3 foot,float height,int seed)
    { if (NeonCity50.Enabled) Tree(parent,foot,height,seed,true); }
    public static float UrbanGroundHeight(float x,float z) => Ground(x,z);
    internal static void AddUrbanBin(NeonPilotBatch metal, NeonPilotBatch dark, Vector3 foot) => Bin(metal, dark, foot);
    internal static void AddUrbanPlanter(NeonPilotBatch stone, NeonPilotBatch soil, Vector3 foot) => Planter(stone, soil, foot);
    public static void AddUrbanBench(NeonPilotBatch wood,NeonPilotBatch metal,Vector3 foot,float yaw)
    { if (NeonCity50.Enabled) Bench(wood,metal,foot,yaw); }

    private static void Tree(Transform parent,Vector3 foot,float height,int seed,bool small)
    {
        if(NeonCity50.Enabled&&NeonCityVegetation.TryTree(parent,foot,height,seed,small&&(seed&1)==0))return;
        bool realism = NeonCity50.Enabled;
        bool upright = realism && (seed & 1) == 0;
        var obj=new GameObject(realism ? (upright ? "City50 upright hornbeam " : "City50 spreading lime ")+seed : "City40 branching tree "+seed);
        obj.transform.SetParent(parent,false);obj.transform.position=foot;
        var bark=Batch(obj.transform,"Tree trunk and connected twigs","Bark");
        var fine=Batch(obj.transform,"Tree foliage LOD0","Leaf");
        var fineTips=Batch(obj.transform,"Tree sunward foliage LOD0","LeafLight");
        var coarse=Batch(obj.transform,"Tree compact foliage LOD1","Leaf");
        var coarseTips=Batch(obj.transform,"Tree sunward compact foliage LOD1","LeafLight");
        var random=new System.Random(seed);
        float scale=height/7.4f;
        float crownScale = realism ? (upright ? .72f : 1.09f) : 1f;
        Vector3[] trunk={foot,foot+new Vector3(.035f,height*.22f,-.025f),foot+new Vector3(-.06f,height*.48f,.11f),
            foot+new Vector3(.18f,height*.70f,.01f),foot+new Vector3(.12f,height*.89f,.16f)};
        float[] radii={.235f,.165f,.105f,.057f,.013f};
        for(int i=0;i<4;i++) bark.Cylinder(trunk[i],trunk[i+1],radii[i]*scale,radii[i+1]*scale,12);
        // Low tapering buttress roots ground the silhouette. They stay inside
        // the planting circle, clear of every footpath and road carriageway.
        for(int i=0;i<7;i++)
        {
            float angle=i*.8976f+Unit(random)*.18f;
            Vector3 root=foot+new Vector3(Mathf.Cos(angle)*.38f*scale,.008f,Mathf.Sin(angle)*.38f*scale);
            bark.Cylinder(root,foot+Vector3.up*.14f*scale,.025f*scale,.16f*scale,8);
        }
        var crowns=new List<Crown>(22);
        float phase=Unit(random)*Mathf.PI*2f;
        for(int limb=0;limb<4;limb++)
        {
            float angle=phase+limb*2.28f+Signed(random)*.24f;
            Vector3 direction=new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
            Vector3 start=Vector3.Lerp(trunk[1],trunk[3],(limb+.35f)/4.2f);
            float reach=(1.02f+Unit(random)*.42f)*scale*(realism ? (upright ? .67f : 1.25f) : 1f);
            float layer = realism ? (upright ? .43f+limb*.125f : .49f+limb*.075f) : .54f+limb*.075f;
            Vector3 end=foot+direction*reach+Vector3.up*(height*layer+Signed(random)*.13f*scale);
            Vector3 elbow=Vector3.Lerp(start,end,.48f)+new Vector3(Signed(random)*.15f,.22f,Signed(random)*.15f)*scale;
            bark.Cylinder(start,elbow,.092f*scale,.061f*scale,8);
            bark.Cylinder(elbow,end,.061f*scale,.029f*scale,7);
            // Interior foliage overlaps the end clusters and encloses the
            // framework. A tree crown is a connected volume, not four bouquets
            // isolated at the tips of long bare limbs.
            crowns.Add(new Crown(Vector3.Lerp(start,end,.60f)+Vector3.up*.32f*scale,
                Vector3.Lerp(start,elbow,.68f),1.00f*scale*crownScale));
            crowns.Add(new Crown(Vector3.Lerp(elbow,end,.77f)+new Vector3(-direction.z*.16f,.36f,direction.x*.16f)*scale,
                elbow,.97f*scale*crownScale));
            for(int fork=0;fork<3;fork++)
            {
                float forkAngle=angle+(fork-1)*.62f+Signed(random)*.18f;
                Vector3 outward=new Vector3(Mathf.Cos(forkAngle),0f,Mathf.Sin(forkAngle));
                Vector3 tip=end+outward*(.36f+Unit(random)*.28f)*scale*(upright ? .65f : 1f)+Vector3.up*(.24f+Unit(random)*.45f)*scale;
                Vector3 join=Vector3.Lerp(elbow,end,.62f+fork*.11f);
                Vector3 bend=Vector3.Lerp(join,tip,.50f)+Vector3.up*.14f*scale;
                bark.Cylinder(join,bend,.029f*scale,.017f*scale,6);
                bark.Cylinder(bend,tip,.017f*scale,.005f*scale,5);
                crowns.Add(new Crown(tip,bend,(.88f+Unit(random)*.14f)*scale*crownScale));
            }
        }
        crowns.Add(new Crown(trunk[4]+new Vector3(.28f,-.05f,.16f)*scale,trunk[3],.98f*scale*crownScale));
        crowns.Add(new Crown(trunk[4]+new Vector3(-.36f,-.26f,-.28f)*scale,trunk[3],.95f*scale*crownScale));
        foreach(Crown crown in crowns)
        {
            TwigCanopy(bark,fine,fineTips,crown,random,realism ? (small?4:8) : (small?5:11),scale);
            // Fewer, broader real leaf silhouettes retain the broken crown
            // outline at distance; no billboard spheres or transparent cards.
            for(int i=0;i<(realism?12:18);i++)
            {
                Vector3 q=Ellipsoid(random,crown.radius*.85f,.60f);
                Vector3 normal=new Vector3(Signed(random),.35f+Unit(random),Signed(random));
                (i%4==0?coarseTips:coarse).Leaf(crown.center+q,normal,(.29f+Unit(random)*.12f)*Mathf.Lerp(.8f,1f,scale)*(realism?1.18f:1f));
            }
        }
        bark.Finish();
        MeshRenderer f0=fine.Finish(),f1=fineTips.Finish();
        MeshRenderer c0=coarse.Finish(false),c1=coarseTips.Finish(false);
        FoliageLod(obj,new[] {f0,f1},new[] {c0,c1},.12f,.028f);
    }

    private static void TwigCanopy(NeonPilotBatch bark,NeonPilotBatch leaves,NeonPilotBatch light,Crown crown,System.Random random,int count,float scale)
    {
        for(int twig=0;twig<(NeonCity50.Enabled?6:8);twig++)
        {
            float angle=Unit(random)*Mathf.PI*2f;
            Vector3 spread=new Vector3(Mathf.Cos(angle)*crown.radius*(.65f+Unit(random)*.45f),
                Signed(random)*crown.radius*.65f,Mathf.Sin(angle)*crown.radius*(.65f+Unit(random)*.45f));
            Vector3 begin=Vector3.Lerp(crown.stem,crown.center,.48f+Unit(random)*.4f);
            Vector3 tip=crown.center+spread;
            Vector3 bend=Vector3.Lerp(begin,tip,.55f)+Vector3.up*.09f*scale;
            bark.Cylinder(begin,bend,.009f*scale,.0045f*scale,5);
            bark.Cylinder(bend,tip,.0045f*scale,.0015f*scale,4);
            Vector3 tangent=(tip-begin).normalized;
            Vector3 side=Vector3.Cross(tangent,Vector3.up).normalized;
            if(side.sqrMagnitude<.1f) side=Vector3.right;
            for(int j=0;j<count;j++)
            {
                float t=.18f+.82f*(j+.4f+Unit(random)*.2f)/count;
                Vector3 center=t<.55f?Vector3.Lerp(begin,bend,t/.55f):Vector3.Lerp(bend,tip,(t-.55f)/.45f);
                float sign=(j&1)==0?1f:-1f;
                center+=side*sign*(.045f+Unit(random)*.07f)+Vector3.up*Signed(random)*.035f;
                Vector3 normal=new Vector3(Signed(random)*.70f,.35f+Unit(random)*.75f,Signed(random)*.70f);
                float size=(.15f+Unit(random)*.04f)*Mathf.Lerp(.88f,1f,scale)*(NeonCity50.Enabled?1.15f:1f);
                (j%5==0?light:leaves).Leaf(center,normal,size);
            }
        }
    }

    private static void Shrub(Transform parent,Vector3 foot,float height,int seed)
    {
        var obj=new GameObject("City40 layered shrub "+seed);
        obj.transform.SetParent(parent,false);obj.transform.position=foot;
        var bark=Batch(obj.transform,"Shrub stems","Bark");
        var fine=Batch(obj.transform,"Shrub leaves LOD0","Leaf");
        var tips=Batch(obj.transform,"Shrub tips LOD0","LeafLight");
        var coarse=Batch(obj.transform,"Shrub leaves LOD1","Leaf");
        var random=new System.Random(seed);
        for(int stem=0;stem<5;stem++)
        {
            float a=stem*2.40f+Signed(random)*.25f;
            Vector3 tip=foot+new Vector3(Mathf.Cos(a)*.43f*height,(.55f+Unit(random)*.28f)*height,Mathf.Sin(a)*.43f*height);
            bark.Cylinder(foot+Vector3.up*.015f,tip,.018f,.003f,5);
            for(int j=0;j<36;j++)
            {
                Vector3 p=tip+Ellipsoid(random,.40f*height,.65f);
                Vector3 n=new Vector3(Signed(random),.35f+Unit(random),Signed(random));
                (j%5==0?tips:fine).Leaf(p,n,(.095f+Unit(random)*.055f)*Mathf.Lerp(.85f,1f,height));
            }
        }
        for(int j=0;j<24;j++)
            coarse.Leaf(foot+Vector3.up*(height*.65f)+Ellipsoid(random,height*.60f,.5f),
                new Vector3(Signed(random),.5f+Unit(random),Signed(random)),.22f*height);
        bark.Finish();
        FoliageLod(obj,new[] {fine.Finish(),tips.Finish()},new[] {coarse.Finish(false)},.10f,.025f);
    }
    private static void FoliageLod(GameObject owner,Renderer[] fine,Renderer[] coarse,float near,float far)
    {
        var group=owner.AddComponent<LODGroup>();
        group.fadeMode=LODFadeMode.None;
        group.animateCrossFading=false;
        group.SetLODs(new[] {new LOD(near,fine),new LOD(far,coarse)});
        group.RecalculateBounds();
        // Wood is deliberately absent from these renderer arrays, so it
        // remains visible after very small leaf geometry is culled.
    }
    private static Vector3 Ellipsoid(System.Random random,float radius,float vertical)
    {
        Vector3 q;
        do {q=new Vector3(Signed(random),Signed(random),Signed(random));} while(q.sqrMagnitude>1f);
        q.y*=vertical;return q*radius;
    }

    private static void Bench(NeonPilotBatch wood,NeonPilotBatch metal,Vector3 foot,float yaw)
    {
        Quaternion rotation=Quaternion.Euler(0f,yaw,0f);
        for(int slat=0;slat<6;slat++) FurnishingBox(wood,foot,rotation,new Vector3(0f,.49f,-.24f+slat*.095f),new Vector3(2.3f,.065f,.078f));
        for(int slat=0;slat<3;slat++) FurnishingBox(wood,foot,rotation,new Vector3(0f,.76f+slat*.13f,-.29f),new Vector3(2.3f,.095f,.065f));
        foreach(float side in new[] {-.85f,.85f})
        {
            FurnishingBox(metal,foot,rotation,new Vector3(side,.25f,0f),new Vector3(.085f,.49f,.52f));
            FurnishingBox(metal,foot,rotation,new Vector3(side,.70f,-.29f),new Vector3(.065f,.73f,.065f));
            FurnishingBox(metal,foot,rotation,new Vector3(side,.70f,.03f),new Vector3(.065f,.055f,.47f));
            FurnishingBox(metal,foot,rotation,new Vector3(side,.59f,.23f),new Vector3(.05f,.23f,.05f));
        }
    }
    private static void FurnishingBox(NeonPilotBatch batch,Vector3 foot,Quaternion rotation,Vector3 center,Vector3 size)
    {
        // All prescribed benches face cardinal directions; rotate their
        // dimensions as well as centers while retaining inexpensive boxes.
        Vector3 s=rotation*size;
        batch.Box(foot+rotation*center,new Vector3(Mathf.Abs(s.x),Mathf.Abs(s.y),Mathf.Abs(s.z)));
    }
    private static void Bin(NeonPilotBatch metal,NeonPilotBatch dark,Vector3 foot)
    {
        metal.Cylinder(foot+Vector3.up*.05f,foot+Vector3.up*.83f,.22f,.245f,14);
        metal.Ring(foot+Vector3.up*.84f,.185f,.26f,24);
        dark.Disc(foot+Vector3.up*.76f,.185f,24);
        metal.Cylinder(foot+new Vector3(-.15f,.80f,0f),foot+new Vector3(-.15f,.96f,0f),.025f,.025f,6);
        metal.Cylinder(foot+new Vector3(.15f,.80f,0f),foot+new Vector3(.15f,.96f,0f),.025f,.025f,6);
        metal.Box(foot+new Vector3(0f,.97f,0f),new Vector3(.37f,.045f,.29f));
    }
    private static void Planter(NeonPilotBatch stone,NeonPilotBatch soil,Vector3 foot)
    {
        stone.Box(foot+new Vector3(-.55f,.21f,0f),new Vector3(.12f,.42f,1.22f));
        stone.Box(foot+new Vector3(.55f,.21f,0f),new Vector3(.12f,.42f,1.22f));
        stone.Box(foot+new Vector3(0f,.21f,-.55f),new Vector3(.98f,.42f,.12f));
        stone.Box(foot+new Vector3(0f,.21f,.55f),new Vector3(.98f,.42f,.12f));
        soil.Horizontal(foot.x-.49f,foot.z-.49f,foot.x+.49f,foot.z+.49f,foot.y+.39f);
    }
    private static float Unit(System.Random r)=>(float)r.NextDouble();
    private static float Signed(System.Random r)=>Unit(r)*2f-1f;
}



