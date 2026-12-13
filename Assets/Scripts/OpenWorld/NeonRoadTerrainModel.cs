using UnityEngine;

/// <summary>
/// Existing ground-level road corridors, applied to the base landscape height.
/// This preserves the 5A.3 order and profiles. It is a terrain constraint,
/// not a road-surface or traffic query: elevated motorway decks are separate
/// from the ground beneath them and are not used as terrain height targets.
/// </summary>
public static class NeonRoadTerrainModel
{
    private const float GridFlatDistance = 25f;
    private const float GridBlendDistance = 160f;
    private const float CurveFlatDistance = 40f;
    private const float CurveBlendDistance = 160f;
    private const float GroundOffset = .20f;

    /// <param name="feature">Base world-space hills, after the city transition.</param>
    public static float AdaptGround(float x, float z, float feature)
    {
        // The grid, curve and regional bands protect vertices of the 20 m
        // terrain mesh around the roads, including across chunk boundaries.
        float dx = Mathf.Abs(x - Mathf.Round(x / OpenWorldLandscape.ChunkSize) * OpenWorldLandscape.ChunkSize);
        float dz = Mathf.Abs(z - Mathf.Round(z / OpenWorldLandscape.ChunkSize) * OpenWorldLandscape.ChunkSize);
        float corridor = Mathf.Min(dx, dz);
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(GridFlatDistance, GridBlendDistance, corridor));
        float curveBlend = Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(CurveFlatDistance, CurveBlendDistance, NeonOpenWorldRoads.ConnectorDistance(x, z)));
        blend = Mathf.Min(blend, curveBlend);
        blend = Mathf.Min(blend, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CurveFlatDistance, CurveBlendDistance, NeonPhase5A2RegionalRoads.Distance(x, z))));
        blend = Mathf.Min(blend, NeonPhase5AIntegration.GroundBlend(x, z));
        blend = Mathf.Min(blend, NeonPhase5A3Highway.GroundBlend(x, z));
        blend = Mathf.Min(blend, NeonPhase5A3ResidentialRoads.GroundBlend(x, z));
        // Mountain roads use their own height-aware multi-segment transition.
        return NeonPhase5A3MountainRoad.AdaptGround(x, z, feature * blend - GroundOffset);
    }

    /// <summary>Explicit profile layers, not a traffic graph or collider classification.</summary>
    public enum RoadProfileLayer { GroundAxis, Mountain, MotorwayDeck, Pilot, Residential, Regional }

    /// <summary>
    /// Nearest point on one known centerline in XZ. Height is the linearly
    /// sampled centerline profile, not an arbitrary road-surface raycast.
    /// </summary>
    public readonly struct RoadProfile
    {
        public readonly string Id;
        public readonly RoadProfileLayer Layer;
        public readonly Vector3 CenterlinePoint;
        // Width is nominal; mountain turnouts can extend beyond it.
        public readonly float HorizontalDistance, Width;
        // Profile estimate only; actual underside and clearance require collider checks.
        // The layer identifies the motorway; some of it is at ground level.
        public bool IsMotorwayElevated => Layer == RoadProfileLayer.MotorwayDeck && CenterlinePoint.y - NeonOpenWorldRoads.RoadHeight > .5f;
        internal RoadProfile(string id, RoadProfileLayer layer, Vector3 point, float distance, float width)
        { Id=id; Layer=layer; CenterlinePoint=point; HorizontalDistance=distance; Width=width; }
    }

    /// <summary>
    /// Partial, read-only inventory: kilometre axes, clipped mountain, two
    /// motorway centerlines, and the 5A.1 pilot, 5A.3 residential and 5A.2
    /// regional source centerlines. Pilot and regional source centerlines
    /// include shared legacy-road portions at ports. Ramps, city infill and
    /// the original workshop road are not enumerated. Distance is from
    /// centerline, not pavement edge; this is not a collider/traffic query.
    /// No object or terrain is modified. This allocates and scans segments;
    /// do not use it in per-vertex terrain or other high-frequency loops.
    /// </summary>
    public static System.Collections.Generic.IReadOnlyList<RoadProfile> GetRoadProfiles(float x, float z, float maxDistance)
    {
        var result = new System.Collections.Generic.List<RoadProfile>();
        if (!Finite(x) || !Finite(z) || !Finite(maxDistance) || maxDistance < 0f) return result;
        Vector2 p = new Vector2(x,z);
        float limit = maxDistance * maxDistance;
        for (int axis=-4000; axis<=4000; axis+=1000)
        {
            Vector3 best=default; float distance=float.PositiveInfinity;
            if (axis==0)
            {
                Project(p,new Vector3(axis,NeonOpenWorldRoads.RoadHeight,-5000f),new Vector3(axis,NeonOpenWorldRoads.RoadHeight,-60f),ref best,ref distance);
                Project(p,new Vector3(axis,NeonOpenWorldRoads.RoadHeight,70f),new Vector3(axis,NeonOpenWorldRoads.RoadHeight,5000f),ref best,ref distance);
            }
            else Project(p,new Vector3(axis,NeonOpenWorldRoads.RoadHeight,-5000f),new Vector3(axis,NeonOpenWorldRoads.RoadHeight,5000f),ref best,ref distance);
            AddProfile(result,"axis:x:"+axis.ToString(System.Globalization.CultureInfo.InvariantCulture),RoadProfileLayer.GroundAxis,best,distance,limit,NeonOpenWorldRoads.RoadWidth);
            best=default;distance=float.PositiveInfinity;
            if (axis==0)
            {
                Project(p,new Vector3(-5000f,NeonOpenWorldRoads.RoadHeight,axis),new Vector3(-93f,NeonOpenWorldRoads.RoadHeight,axis),ref best,ref distance);
                Project(p,new Vector3(93f,NeonOpenWorldRoads.RoadHeight,axis),new Vector3(5000f,NeonOpenWorldRoads.RoadHeight,axis),ref best,ref distance);
            }
            else Project(p,new Vector3(-5000f,NeonOpenWorldRoads.RoadHeight,axis),new Vector3(5000f,NeonOpenWorldRoads.RoadHeight,axis),ref best,ref distance);
            AddProfile(result,"axis:z:"+axis.ToString(System.Globalization.CultureInfo.InvariantCulture),RoadProfileLayer.GroundAxis,best,distance,limit,NeonOpenWorldRoads.RoadWidth);
        }
        // Network source centerlines deliberately retain their shared port
        // sections; they represent road profiles, not unique surface ownership.
        if (x>=1000f-maxDistance && x<=2000f+maxDistance && z>=-maxDistance && z<=1000f+maxDistance)
            AddNetworkProfiles(result,NeonPhase5AIntegration.PilotNetwork,RoadProfileLayer.Pilot,p,limit);
        if (x>=-2000f-maxDistance && x<=-1000f+maxDistance && z>=1000f-maxDistance && z<=2000f+maxDistance)
            AddNetworkProfiles(result,NeonPhase5A3ResidentialRoads.Network,RoadProfileLayer.Residential,p,limit);
        foreach (var road in NeonPhase5A2RegionalRoads.Roads)
        {
            float minX=NeonOpenWorldRoads.WorldMin+road.ChunkX*NeonOpenWorldRoads.ChunkSize;
            float minZ=NeonOpenWorldRoads.WorldMin+road.ChunkZ*NeonOpenWorldRoads.ChunkSize;
            // The tiny tolerance covers floating-point arc endpoints.
            if (x<minX-maxDistance-.01f || x>minX+1000f+maxDistance+.01f ||
                z<minZ-maxDistance-.01f || z>minZ+1000f+maxDistance+.01f) continue;
            AddLineProfile(result,road.Id,RoadProfileLayer.Regional,road.Centerline,NeonPhase5A2RegionalRoads.Width,p,limit);
        }
        if (x>=3007f-maxDistance && x<=3993f+maxDistance && z>=3000f-maxDistance && z<=4000f+maxDistance)
        {
            Vector3 best=default;float distance=float.PositiveInfinity;
            var line=NeonPhase5A3MountainRoad.Centerline;
            for(int i=1;i<line.Count;i++)
            {
                Vector3 a=line[i-1],b=line[i];
                // Mountain roadway is clipped to the inner edge of legacy axes.
                if (ClipX(ref a,ref b,3007f,3993f)) Project(p,a,b,ref best,ref distance);
            }
            AddProfile(result,NeonPhase5A3MountainRoad.Id,RoadProfileLayer.Mountain,best,distance,limit,NeonPhase5A3MountainRoad.Width);
        }
        if(x>=NeonPhase5A3Highway.StartX-maxDistance && x<=NeonPhase5A3Highway.EndX+maxDistance && z>=2400f-maxDistance && z<=2600f+maxDistance)
        {
            foreach(int side in new[]{-1,1})
            {
                Vector3 best=default;float distance=float.PositiveInfinity;
                // MainRoad uses 10 m segments, world-aligned with every chunk edge.
                float start=NeonPhase5A3Highway.StartX,end=NeonPhase5A3Highway.EndX;
                Vector3 a=MotorwayPoint(start,side);
                for(float s=start;s<end;)
                {
                    float next=Mathf.Min(s+10f,end);Vector3 b=MotorwayPoint(next,side);
                    Project(p,a,b,ref best,ref distance);a=b;s=next;
                }
                AddProfile(result,side<0?"p5a3:motorway:east":"p5a3:motorway:west",RoadProfileLayer.MotorwayDeck,best,distance,limit,10.75f);
            }
        }
        return result;
    }

    /// <summary>
    /// Select a profile only by both explicit layer and exact stable ID. A deck
    /// is never converted into a ground target by this query. False means the
    /// selected known centerline is absent or beyond maxDistance.
    /// </summary>
    public static bool TryGetRoadProfile(float x,float z,float maxDistance,RoadProfileLayer layer,string id,out RoadProfile profile)
    {
        profile=default;
        if(string.IsNullOrEmpty(id))return false;
        foreach(var candidate in GetRoadProfiles(x,z,maxDistance))
            if(candidate.Layer==layer && string.Equals(candidate.Id,id,System.StringComparison.Ordinal))
            {profile=candidate;return true;}
        return false;
    }
    private static void AddNetworkProfiles(System.Collections.Generic.List<RoadProfile> result,
        NeonPhase5ARoadNetwork.Network network,RoadProfileLayer layer,Vector2 point,float limit)
    {
        foreach(var road in network.Roads)
            AddLineProfile(result,road.Id,layer,road.Centerline,road.Width,point,limit);
    }
    private static void AddLineProfile(System.Collections.Generic.List<RoadProfile> result,string id,RoadProfileLayer layer,
        System.Collections.Generic.IReadOnlyList<Vector3> line,float width,Vector2 point,float limit)
    {
        Vector3 best=default;float distance=float.PositiveInfinity;
        for(int i=1;i<line.Count;i++)Project(point,line[i-1],line[i],ref best,ref distance);
        AddProfile(result,id,layer,best,distance,limit,width);
    }
    private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
    private static Vector3 MotorwayPoint(float x,int side) => new Vector3(x,NeonPhase5A3Highway.HighwayY(x),NeonPhase5A3Highway.CenterZ(x)+side*(1f+NeonPhase5A3Highway.Edge)*.5f);
    private static void AddProfile(System.Collections.Generic.List<RoadProfile> list,string id,RoadProfileLayer layer,Vector3 point,float squared,float limit,float width)
    {
        if(!float.IsPositiveInfinity(squared) && squared<=limit)list.Add(new RoadProfile(id,layer,point,Mathf.Sqrt(squared),width));
    }
    private static void Project(Vector2 point,Vector3 a,Vector3 b,ref Vector3 best,ref float distance)
    {
        Vector2 start=new Vector2(a.x,a.z),delta=new Vector2(b.x-a.x,b.z-a.z);
        float length=delta.sqrMagnitude;
        if(length<.00000001f)return;
        float t=Mathf.Clamp01(Vector2.Dot(point-start,delta)/length);
        Vector2 offset=point-(start+delta*t);float squared=offset.sqrMagnitude;
        // Strict comparison retains the first segment on exact ties.
        if(squared<distance){distance=squared;best=Vector3.Lerp(a,b,t);}
    }
    private static bool ClipX(ref Vector3 a,ref Vector3 b,float min,float max)
    {
        float dx=b.x-a.x;
        if(Mathf.Abs(dx)<.000001f)return a.x>=min && a.x<=max;
        float t0=(min-a.x)/dx,t1=(max-a.x)/dx;
        float start=Mathf.Max(0f,Mathf.Min(t0,t1)),end=Mathf.Min(1f,Mathf.Max(t0,t1));
        if(end<=start)return false;
        Vector3 original=a,delta=b-a;a=original+delta*start;b=original+delta*end;return true;
    }
}
