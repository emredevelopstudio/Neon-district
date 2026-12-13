using UnityEngine;

/// <summary>Local terrain contract. Existing roads and district building foundations retain their original heights.</summary>
public static class NeonRingSite
{
    public static Vector3 FastTravelPosition => NeonMapRebuildMode.Enabled ? NeonMapFastTravelTargets.RingPosition : new Vector3(4000f, .8f, -4680f);
    public static float FastTravelHeading => NeonMapRebuildMode.Enabled ? NeonMapFastTravelTargets.RingHeading : 0f;
    private static Rect Footprint(float x, float z, float width, float depth) => new Rect(x - width * .5f, z - depth * .5f, width, depth);
    // Survey of the unchanged seeded Motorsport generator, cells (9,0)..(9,2).
    // No building is deleted, moved or excluded by the circuit.
    public static readonly Rect[] PreservedBuildings = {
        Footprint(4871.35364463383f, -4760.628322798586f, 23.969407848068236f, 17.058317512766607f),
        Footprint(4571.141307682796f, -4490.26409211348f, 23.611655499605302f, 37.13118945161402f),
        Footprint(4298.5300169994725f, -4212.919569177516f, 32.8913413672202f, 42.594720266105014f),
        Footprint(4655.854229526992f, -4529.0965244565605f, 25.63544025348287f, 33.82962800554448f),
        Footprint(4075.8955351593418f, -4375.468476996975f, 24.321083196588365f, 36.21371046370534f),
        Footprint(4546.624852787529f, -4217.124718954845f, 30.59407822536029f, 43.47853882959045f),
        Footprint(4525.319846561328f, -4252.544356154997f, 34.25304446381193f, 32.681387461107875f),
        Footprint(4218.539038185747f, -4538.392725323044f, 19.471745371572553f, 22.403197237012535f),
        Footprint(4655.772374766308f, -4509.551692541945f, 28.697322775003187f, 20.0224567991786f),
        Footprint(4143.125993720314f, -4517.98608692502f, 14.547226403163386f, 25.49836995243019f),
        Footprint(4415.222750534407f, -4774.218014664584f, 27.91147856503328f, 39.29870545878015f),
        Footprint(4281.73701624234f, -4386.733369772199f, 36.137871035438906f, 20.12209020095043f),
        Footprint(4233.924271398654f, -4151.843796762099f, 37.41640783446674f, 22.402093671915168f),
        Footprint(4087.3104259894744f, -4237.197483043278f, 25.49170920974189f, 36.25539698277386f),
        Footprint(4325.573374233476f, -4075.1701785298856f, 14.520177746433848f, 31.001447338611563f),
        Footprint(4748.179929728238f, -4492.991190775293f, 15.664939791739425f, 25.668659251028977f),
        Footprint(4076.228510090722f, -3254.2598775537963f, 30.5881578077507f, 26.841086793151256f),
        Footprint(4711.20104417028f, -3630.5203666424004f, 27.250153449946154f, 42.371763277040685f),
        Footprint(4233.223517624765f, -3298.6343489231704f, 21.996762813998743f, 37.12249057605979f),
        Footprint(4108.093084694396f, -3289.443059309592f, 20.989445842331946f, 44.700615223823405f),
        Footprint(4169.198692158889f, -3926.8223938959754f, 15.882337017861353f, 15.46588563614799f),
        Footprint(4127.751187217772f, -3287.921553641987f, 18.485034443663913f, 16.989660571790143f),
        Footprint(4262.715171541886f, -3435.993116926864f, 19.500108796870386f, 44.59137180661381f),
        Footprint(4070.383673107896f, -3411.614765607107f, 39.950780396326806f, 28.998359528369438f),
        Footprint(4339.512970407733f, -3814.704647422631f, 31.21663120352506f, 26.001394983381683f),
        Footprint(4681.396324800512f, -3287.6491007873083f, 35.76005979150536f, 30.065361193411686f),
        Footprint(4343.867852477761f, -3351.784848350466f, 29.73022438945725f, 27.562298039236246f),
        Footprint(4332.1979968376445f, -3916.85263491322f, 33.107596776032636f, 16.489578462899466f),
        Footprint(4782.723683555481f, -3205.949017354729f, 14.401785024628875f, 22.141738012499054f),
        Footprint(4338.141685613962f, -3829.1543441797394f, 36.42540987042031f, 37.46282825919931f),
        Footprint(4863.4024274202075f, -3578.3437799771054f, 17.28330242321049f, 28.38399386190995f),
        Footprint(4715.466173156382f, -3595.4099060969475f, 20.723335565404657f, 41.62115142150836f),
        Footprint(4151.103375547614f, -2617.8914323090066f, 37.206907767433165f, 36.62385607353591f),
        Footprint(4851.2607806577635f, -2770.776641171322f, 30.888651400287007f, 16.61233710246735f),
        Footprint(4167.917018250058f, -2384.349128668825f, 37.10218426077728f, 31.65026088601456f),
        Footprint(4430.331939861799f, -2919.789594162623f, 16.343451431181027f, 24.57160244210232f),
        Footprint(4262.501849158435f, -2608.1763107949755f, 33.44359083913434f, 25.718060808590643f),
        Footprint(4578.877521648014f, -2358.718388329129f, 32.37599066196754f, 21.500782313989838f),
        Footprint(4870.110496522444f, -2619.4418776987313f, 30.747173129928846f, 25.501356152119747f),
        Footprint(4792.228308030045f, -2284.836805891169f, 34.42981542108106f, 35.59352181972634f),
        Footprint(4893.253566049158f, -2249.8576023033156f, 33.735939632046936f, 31.980333167584767f),
        Footprint(4349.666655880709f, -2927.312114649598f, 30.972893179847343f, 34.632352434393184f),
        Footprint(4272.512954421115f, -2799.3516820363475f, 31.548970213881216f, 15.825890619692341f),
        Footprint(4382.658977432949f, -2576.971900054241f, 30.077322516626364f, 43.857066724848494f),
        Footprint(4461.523095712309f, -2260.054237947359f, 17.38716221479101f, 21.88138235308294f),
        Footprint(4588.972945238451f, -2551.1112053162005f, 21.359110531098725f, 38.670259535624766f),
        Footprint(4531.231480606939f, -2211.5173814243253f, 20.046427099987135f, 25.766540385208344f),
        Footprint(4682.752416584525f, -2697.828621418601f, 25.78173133906989f, 26.573643591987732f),
    };
    private static Rect bounds;
    private static bool boundsReady;
    public static Rect Bounds
    {
        get
        {
            if (!boundsReady)
            {
                float minX=float.PositiveInfinity,minZ=float.PositiveInfinity,maxX=float.NegativeInfinity,maxZ=float.NegativeInfinity;
                foreach (Vector3 p in NeonRingCircuit.Centerline) { minX=Mathf.Min(minX,p.x); maxX=Mathf.Max(maxX,p.x); minZ=Mathf.Min(minZ,p.z); maxZ=Mathf.Max(maxZ,p.z); }
                foreach (Vector3 p in NeonRingCircuit.AccessLine) { minX=Mathf.Min(minX,p.x); maxX=Mathf.Max(maxX,p.x); minZ=Mathf.Min(minZ,p.z); maxZ=Mathf.Max(maxZ,p.z); }
                bounds=Rect.MinMaxRect(minX-70f,minZ-70f,maxX+70f,maxZ+70f); boundsReady=true;
            }
            return bounds;
        }
    }
    public static bool Contains(Vector3 p, float padding = 0f)
    {
        Rect b=Bounds;
        return p.x>=b.xMin-padding && p.x<=b.xMax+padding && p.z>=b.yMin-padding && p.z<=b.yMax+padding;
    }
    public static float BuildingClearance(Vector3 p)
    {
        float best=float.PositiveInfinity;
        foreach(Rect b in PreservedBuildings)
        {
            float dx=Mathf.Max(Mathf.Max(b.xMin-p.x,0f),p.x-b.xMax), dz=Mathf.Max(Mathf.Max(b.yMin-p.z,0f),p.z-b.yMax);
            best=Mathf.Min(best,dx*dx+dz*dz);
        }
        return Mathf.Sqrt(best);
    }
    public static bool IntersectsPreservedBuilding(Vector3 p, float clearance) => BuildingClearance(p) < clearance;
    public static float GridRoadClearance(Vector3 p)
    {
        float best=float.PositiveInfinity;
        for(int axis=-4000;axis<=4000;axis+=1000) best=Mathf.Min(best,Mathf.Min(Mathf.Abs(p.x-axis),Mathf.Abs(p.z-axis)));
        return best;
    }
    public static float AccessDistance(Vector3 p, out float surfaceHeight)
    {
        surfaceHeight=0f; if(p.x<3920f || p.x>4520f || p.z< -4730f || p.z> -4345f)return float.PositiveInfinity;
        var line=NeonRingCircuit.AccessLine; float best=float.PositiveInfinity;
        for(int i=1;i<line.Count;i++)
        {
            Vector3 a=line[i-1],b=line[i],d=b-a; d.y=0f; Vector3 q=p-a;q.y=0f;
            float t=Mathf.Clamp01(Vector3.Dot(q,d)/Mathf.Max(.001f,d.sqrMagnitude));
            Vector3 nearest=Vector3.Lerp(a,b,t); float dx=p.x-nearest.x,dz=p.z-nearest.z;
            float distance=dx*dx+dz*dz;
            if(distance<best){best=distance;surfaceHeight=nearest.y;}
        }
        return Mathf.Sqrt(best);
    }
    public static void GroundOverride(float x, float z, out float target, out float weight)
    {
        target=0f;weight=0f;
        var p=new Vector3(x,0f,z);
        if(!Contains(p))return;
        // Preserve the complete original ground-road corridor under the bridges.
        if(GridRoadClearance(p)<=25f)return;
        float foundation=BuildingClearance(p);if(foundation<=2f)return;
        NeonRingCircuit.Nearest(p,out float station,out float lateral);
        Vector3 centre=NeonRingCircuit.Point(station);
        float distance=new Vector2(p.x-centre.x,p.z-centre.z).magnitude;
        float edge=lateral>=0f?NeonRingCircuit.OuterWidth(station):NeonRingCircuit.ShoulderWidth;
        // Follow the actual smooth pit merge (0..1000 m), including both tapered mouths.
        // The authored apron extends only beside the pit building.
        if(station>=140f && station<=420f && lateral>=0f)edge=Mathf.Max(edge,43f);
        float clearance=Mathf.Max(0f,distance-edge);
        float height=NeonRingCircuit.Surface(station,lateral).y;
        float access=AccessDistance(p,out float accessHeight);
        float accessClearance=Mathf.Max(0f,access-NeonRingCircuit.AccessWidth*.5f);
        if(accessClearance<clearance || (accessClearance<=.01f && accessHeight<height)){clearance=accessClearance;height=accessHeight;}
        if(clearance>=60f)return;
        // Cover grid vertices surrounding the entire drivable footprint, so interpolation
        // cannot lift a 20 m terrain triangle through the road or the tapered pit lane.
        weight=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(20f,60f,clearance));
        // Keep every old building's full footprint and two-metre foundation margin unchanged.
        weight*=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(2f,12f,foundation));
        target=height-.40f;
    }
    public static float AdaptGround(float x,float z,float original)
    {
        GroundOverride(x,z,out float target,out float weight);
        return weight<=0f?original:Mathf.Lerp(original,target,weight);
    }
    // A cached deterministic 20 m cell mask. Only foundation-transition and access cells near the actual driving
    // footprint subdivide to 2 m; the remaining 10 km world retains its old grid.
    private static readonly byte[] refinedCells = new byte[500*500];
    public static bool RefinesChunk(float x,float z)
    {
        Rect b=Bounds;
        return x+1000f>=b.xMin && x<=b.xMax && z+1000f>=b.yMin && z<=b.yMax;
    }
    public static bool RefinesTerrainCell(float x,float z)
    {
        int ix=Mathf.FloorToInt((x+5000f)/20f),iz=Mathf.FloorToInt((z+5000f)/20f);
        if(ix<0||ix>=500||iz<0||iz>=500)return false;
        int key=iz*500+ix;byte state=refinedCells[key];if(state!=0)return state==2;
        var p=new Vector3(x+10f,0f,z+10f);bool refine=false;
        if(Contains(p,20f))
        {
            NeonRingCircuit.Nearest(p,out float station,out float lateral);
            Vector3 centre=NeonRingCircuit.Point(station);
            float distance=new Vector2(p.x-centre.x,p.z-centre.z).magnitude;
            float edge=lateral>=0f?NeonRingCircuit.OuterWidth(station):NeonRingCircuit.ShoulderWidth;
            if(station>=140f&&station<=420f&&lateral>=0f)edge=Mathf.Max(edge,43f);
            refine=(distance<edge+32f && BuildingClearance(p)<60f) ||
                AccessDistance(p,out _)<NeonRingCircuit.AccessWidth*.5f+32f;
        }
        refinedCells[key]=(byte)(refine?2:1);return refine;
    }
    public static bool InDrivingCorridor(float x,float z,float padding)
    {
        var p=new Vector3(x,0f,z); if(!Contains(p))return false;
        NeonRingCircuit.Nearest(p,out float station,out float lateral);
        Vector3 centre=NeonRingCircuit.Point(station);
        if(new Vector2(p.x-centre.x,p.z-centre.z).magnitude<7f+padding || AccessDistance(p,out _) <6f+padding)return true;
        return station>=40f && station<=910f && lateral>13f-padding && lateral<33f+padding;
    }
}
