using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

/// <summary>Conservative tile broad phase; detailed road/parcel masks remain authoritative.</summary>
public static class NeonVegetationReservations
{
    const float Tile=16;
    const int MaxTiles=8192;
    static readonly Dictionary<Vector2Int,bool> tiles=new Dictionary<Vector2Int,bool>();
    static readonly Rect[] ExactAccessRectangles={NeonExactPoiLayout.HomeAccessReservation,NeonExactPoiLayout.WorkshopAccessReservation,NeonExactPoiLayout.FontanellesAccessReservation,NeonExactPoiLayout.MeditationAccessReservation};
    static bool? exactMode;
    static bool buildingsReady;
    static string exactSuffix;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset(){tiles.Clear();exactMode=null;buildingsReady=false;exactSuffix=null;}
    static bool ExactMode()
    {
        bool enabled=NeonExactRoadWorld.Enabled,ready=enabled&&NeonExactBuildingLayout.Ready;
        if(exactMode!=enabled||buildingsReady!=ready){tiles.Clear();exactMode=enabled;buildingsReady=ready;exactSuffix=null;}
        return enabled;
    }
    // A separate exact suffix invalidates old prefab/session masks without
    // changing the old reference reservation hash or any placement matrix.
    public static string ExactReservationSuffix
    {
        get
        {
            if(!ExactMode())return string.Empty;if(exactSuffix!=null)return exactSuffix;
            var layout=NeonExactRoadLayout.Shared;
            var text=new StringBuilder("exact-vegetation-v1|").Append(layout.SourceMapSha256).Append('|').Append(layout.SourceParserSha256);
            void Add(float value){text.Append('|').Append(NeonExactRoadLayout.Bits(value));}
            var additions=Resources.Load<TextAsset>("NeonMap/ExactStreetAdditions");
            using(var sourceHash=SHA256.Create())text.Append("|additions:").Append(additions!=null?BitConverter.ToString(sourceHash.ComputeHash(additions.bytes)).Replace("-","").ToLowerInvariant():"none");
            foreach(var line in layout.Lines)
            {
                text.Append('|').Append(line.Id).Append('|').Append(line.SourceKind);
                foreach(var p in line.PointsXZ){Add(p.x);Add(p.y);}
                foreach(var n in line.NormalsXZ){Add(n.x);Add(n.y);}
            }
            foreach(NeonMasterPlan.RoadClass cls in Enum.GetValues(typeof(NeonMasterPlan.RoadClass)))Add(NeonExactRoadLayout.Width(cls));
            foreach(var segment in layout.Segments){Add(segment.SidewalkWidth);Add(segment.HalfCorridorWidth);}
            foreach(var round in NeonExactRoundabouts.Definitions)foreach(var p in round.InnerPolygon){Add(p.x);Add(p.y);}
            text.Append('|').Append(NeonExactPoiLayout.Revision);
            foreach(var r in NeonExactPoiLayout.ProposedReservations)
            {Add(r.xMin);Add(r.yMin);Add(r.xMax);Add(r.yMax);}
            foreach(var r in ExactAccessRectangles)
            {Add(r.xMin);Add(r.yMin);Add(r.xMax);Add(r.yMax);}
            if(buildingsReady)
            {
                var records=new List<NeonExactBuildingLayout.Record>(NeonExactBuildingLayout.Records);
                records.Sort((a,b)=>StringComparer.Ordinal.Compare(a.id,b.id));
                text.Append('|').Append(NeonExactBuildingLayout.PlacementPolicyVersion);
                foreach(var record in records)
                {
                    text.Append('|').Append(record.id);
                    foreach(var p in NeonExactBuildingLayout.Footprint(record)){Add(p.x);Add(p.y);}
                    Add(record.entry.x);Add(record.entry.z);text.Append(record.accessSuppressed?'0':'1');
                }
            }
            else text.Append("|buildings-not-ready");
            using(var sha=SHA256.Create())exactSuffix=":exact:"+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-","").ToLowerInvariant();
            return exactSuffix;
        }
    }
    public static bool ExactRoadOccupied(float x,float z,float margin)
    {
        if(!ExactMode())return false;
        if(!NeonExactRoadLayout.Shared.CorridorClear(new Vector2(x,z),Vector2.zero,0f,Mathf.Max(0f,margin),out _))return true;
        foreach(var round in NeonExactRoundabouts.Definitions)
        {
            var r=round.Reserve;if(x<r.xMin-margin||x>r.xMax+margin||z<r.yMin-margin||z>r.yMax+margin)continue;
            if(PolygonDistance(round.InnerPolygon,new Vector2(x,z))<=margin)return true;
        }
        foreach(var r in ExactAccessRectangles)
            if(RectDistance(r,x,z)<=margin)return true;
        return false;
    }
    public static bool ExactOccupied(float x,float z,float margin)
    {
        if(!ExactMode())return false;
        if(ExactRoadOccupied(x,z,margin))return true;
        foreach(var r in NeonExactPoiLayout.ProposedReservations)if(RectDistance(r,x,z)<=margin)return true;
        return buildingsReady&&NeonExactBuildingLayout.VegetationOccupied(new Vector2(x,z),Mathf.Max(0f,margin));
    }
    // Old query executes first, preserving planner initialization and the
    // original reference result. No new road mask is added to the generator's
    // random draws; accepted matrices are filtered after construction instead.
    public static bool Occupies(float x,float z,float margin)=>NeonMapRebuildMode.Enabled?!NeonMapVegetation.CanPlant(new Vector2(x,z),Mathf.Max(0,margin)):NeonWorldExpansionPlan.Occupies(x,z,margin)||ExactOccupied(x,z,margin);
    static float RectDistance(Rect r,float x,float z)
    {float dx=Mathf.Max(r.xMin-x,Mathf.Max(0,x-r.xMax)),dz=Mathf.Max(r.yMin-z,Mathf.Max(0,z-r.yMax));return Mathf.Sqrt(dx*dx+dz*dz);}
    static float PolygonDistance(Vector2[] polygon,Vector2 point)
    {
        if(NeonExactRoundabouts.Contains(polygon,point))return 0;float best=float.PositiveInfinity;
        for(int i=0;i<polygon.Length;i++)
        {
            Vector2 a=polygon[i],d=polygon[(i+1)%polygon.Length]-a;float t=d.sqrMagnitude==0?0:Mathf.Clamp01(Vector2.Dot(point-a,d)/d.sqrMagnitude);
            best=Mathf.Min(best,(point-a-d*t).magnitude);
        }
        return best;
    }
    public static float TreePadding(Matrix4x4 matrix)
    {float scale=Mathf.Max(((Vector3)matrix.GetColumn(0)).magnitude,((Vector3)matrix.GetColumn(2)).magnitude);return .75f+Mathf.Max(.3f,.3f*scale);}
    public static IReadOnlyList<Matrix4x4> FilterExactInstances(IReadOnlyList<Matrix4x4> source,float margin=-1f)
    {
        if(source==null)throw new ArgumentNullException(nameof(source));if(!ExactMode())return source;
        var result=new List<Matrix4x4>(source.Count);
        foreach(var matrix in source){var p=matrix.GetColumn(3);if(!ExactOccupied(p.x,p.z,margin>=0?margin:TreePadding(matrix)))result.Add(matrix);}
        return result;
    }
    static bool Intersects(Rect area,Rect bounds,float margin)
    {
        margin+=.05f; // Include exact sample/tile edges conservatively.
        return area.xMax>=bounds.xMin-margin&&area.xMin<=bounds.xMax+margin&&
            area.yMax>=bounds.yMin-margin&&area.yMin<=bounds.yMax+margin;
    }
    public static bool MayContain(float x,float z)
    {
        if(NeonMapRebuildMode.Enabled)return true;
        ExactMode();
        var key=new Vector2Int(Mathf.FloorToInt(x/Tile),Mathf.FloorToInt(z/Tile));
        if(tiles.TryGetValue(key,out bool cached))return cached;
        bool occupied=Calculate(key);
        if(tiles.Count>=MaxTiles)tiles.Clear();
        tiles.Add(key,occupied);return occupied;
    }
    static bool Calculate(Vector2Int key)
    {
        var area=new Rect(key.x*Tile,key.y*Tile,Tile,Tile);
        if(ExactMode())
        {
            if(!NeonExactRoadLayout.Shared.CorridorClear(area.center,area.size,0f,1f,out _))return true;
            // Circumscribed tile radius guarantees this point query is a
            // conservative broad phase for all contained exact point masks.
            float radius=Tile*.7071068f+1f;
            if(ExactOccupied(area.center.x,area.center.y,radius))return true;
        }
        if(NeonMotorsportTurningHead.Enabled)
        {
            var p=NeonMotorsportTurningHead.Center;var t=NeonMotorsportTurningHead.Tie;
            var footprint=Rect.MinMaxRect(Mathf.Min(p.x,t.x),Mathf.Min(p.z,t.z),Mathf.Max(p.x,t.x),Mathf.Max(p.z,t.z));
            if(Intersects(area,footprint,NeonMotorsportTurningHead.Radius+4))return true;
        }
        if(!NeonWorldExpansionPlan.Enabled)return false;
        int cx=Mathf.Clamp(Mathf.FloorToInt((area.center.x+5000)/1000),0,9),cz=Mathf.Clamp(Mathf.FloorToInt((area.center.y+5000)/1000),0,9);
        // A tile may straddle a 1-km seam. Include both point owners and
        // each owner's neighbour ring, as the exact Occupies query does.
        for(int zz=Mathf.Max(0,cz-2);zz<=Mathf.Min(9,cz+2);zz++)
        for(int xx=Mathf.Max(0,cx-2);xx<=Mathf.Min(9,cx+2);xx++)
        {
            var cell=NeonWorldExpansionPlan.ForCell(xx,zz);
            foreach(var road in cell.roads)if(Intersects(area,road.bounds,road.width*.5f+3))return true;
            foreach(var plot in cell.plots)
            {
                if(Intersects(area,plot.bounds,1))return true;
                var driveway=Rect.MinMaxRect(Mathf.Min(plot.center.x,plot.entry.x),Mathf.Min(plot.center.z,plot.entry.z),Mathf.Max(plot.center.x,plot.entry.x),Mathf.Max(plot.center.z,plot.entry.z));
                if(Intersects(area,driveway,4))return true;
            }
        }
        return false;
    }
    public static string Validate()
    {
        Reset();int checkedPoints=0,clear=0;
        void Check(float x,float z)
        {
            bool broad=MayContain(x,z),exact=NeonWorldExpansionPlan.Occupies(x,z,1);
            if(exact&&!broad)throw new InvalidOperationException("Grass reservation broad phase missed protected ground: "+new Vector2(x,z));
            checkedPoints++;if(!broad)clear++;
        }
        foreach(var road in NeonWorldExpansionPlan.Roads)foreach(var p in road.points)Check(p.x,p.z);
        if(NeonMotorsportTurningHead.Enabled)
        {var p=NeonMotorsportTurningHead.Center;var t=NeonMotorsportTurningHead.Tie;Check(p.x,p.z);Check(t.x,t.z);Check((p.x+t.x)*.5f,(p.z+t.z)*.5f);}
        for(int z=0;z<10;z++)for(int x=0;x<10;x++)foreach(var p in NeonWorldExpansionPlan.ForCell(x,z).plots)
        {Check(p.center.x,p.center.z);Check(p.entry.x,p.entry.z);Check((p.center.x+p.entry.x)*.5f,(p.center.z+p.entry.z)*.5f);}
        var random=new System.Random(841532);
        for(int i=0;i<12000;i++)Check((float)random.NextDouble()*9990-4995,(float)random.NextDouble()*9990-4995);
        for(int axis=-4000;axis<=4000;axis+=1000)for(int i=0;i<40;i++)
        {float along=-4990+i*249;Check(axis,along);Check(along,axis);}
        if(clear==0)throw new InvalidOperationException("Reservation broad phase rejected every natural tile");
        Reset();return $"Grass reservation broad phase PASS: {checkedPoints} road/parcel/random/seam samples, {clear} clear tiles, zero false negatives.";
    }
}
