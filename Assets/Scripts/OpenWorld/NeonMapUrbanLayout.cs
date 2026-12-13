using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

/// <summary>Buildable pieces of the exact existing map block rectangles.
/// No old road raster, placement RNG, expansion planner, terrain or mesh builder
/// is consulted. This is a parcel source, not an approved building bake.</summary>
public sealed partial class NeonMapUrbanLayout
{
    public static int PolicyVersion=>NeonReferenceWorldRevision.Enabled?3:2;
    public const float RoadAndPropertySetback=2f;
    const float IndexCell=128f;
    const double AreaEpsilon=.00001;
    public sealed class Parcel
    {
        public readonly string Id,AreaName;
        public readonly int MapCell,SourceIndex,ChunkX,ChunkZ;
        public readonly Rect OriginalMapRect;
        public readonly float MapShade;
        public readonly double OriginalArea,UrbanArea,BuildableArea;
        public readonly IReadOnlyList<Vector2[]> BuildableParts;
        public readonly IReadOnlyList<string> ExclusionSources;
        public readonly bool Playable,StreamsChunk;
        internal Parcel(Raw raw,List<List<P>> parts,double urbanArea,HashSet<string> exclusions,NeonMasterPlan plan)
        {
            Id=raw.Id;MapCell=raw.Cell;SourceIndex=raw.Index;OriginalMapRect=raw.Block.rect;MapShade=raw.Block.shade;
            AreaName=plan.AreaName(OriginalMapRect.center);var cell=NeonWorldStreamer.Cell(new Vector3(OriginalMapRect.center.x,0,OriginalMapRect.center.y));ChunkX=cell.x;ChunkZ=cell.y;
            Playable=NeonWorldBounds.Playable(OriginalMapRect.center);StreamsChunk=NeonWorldBounds.StreamsChunk(ChunkX,ChunkZ);
            OriginalArea=(double)OriginalMapRect.width*OriginalMapRect.height;UrbanArea=urbanArea;
            double area=0;var polygons=new List<Vector2[]>();foreach(var part in parts){area+=Math.Abs(SignedArea(part));var p=new Vector2[part.Count];for(int i=0;i<p.Length;i++)p[i]=part[i].Vector;polygons.Add(p);}
            BuildableArea=area;BuildableParts=polygons.AsReadOnly();var names=new List<string>(exclusions);names.Sort(StringComparer.Ordinal);ExclusionSources=names.AsReadOnly();
        }
    }
    public sealed class Reservation
    {
        public readonly string Id;
        public readonly Vector2[] PolygonXZ;
        public Reservation(string id,Vector2[] polygon){Id=id;PolygonXZ=polygon;}
    }
    public readonly string MapSha256,GeometrySha256;
    public readonly int NativeLines,UrbanFills,RawBlockCount,UsableParcels,ExcludedParcels,FragmentCount;
    public readonly double RawBlockArea,UrbanClippedArea,BuildableArea;
    public IReadOnlyList<Parcel> Parcels=>parcels;
    readonly ReadOnlyCollection<Parcel> parcels;
    readonly Dictionary<string,Parcel> byId=new Dictionary<string,Parcel>(StringComparer.Ordinal);
    readonly Dictionary<Vector2Int,List<Parcel>> byCell=new Dictionary<Vector2Int,List<Parcel>>();
    static NeonMapUrbanLayout shared;
    public static void ResetForImportedBank()
    {
        if(Application.isPlaying)throw new InvalidOperationException("Imported building banks must be prepared before PlayMode");
        shared=null;
    }
    /// <summary>Explicitly prepares a map parcel registry. Does not prepare
    /// buildings or profiles and never instantiates geometry.</summary>
    public static NeonMapUrbanLayout Shared
    {
        get
        {
            if(shared!=null)return shared;
            if(TryRestoreReviewedBake(out var restored,out string cacheReason))return shared=restored;
#if !UNITY_EDITOR
            throw new InvalidOperationException("Geometry-reviewed urban placement cache required before entering the map world: "+cacheReason);
#else
            if(TryRestorePreparedEditorInput(out restored,out string snapshotReason))return shared=restored;
            Debug.Log("URBAN OFFLINE PREPARATION: "+cacheReason+"; "+snapshotReason+"; explicit Editor source preparation, never a player fallback");
#endif
            var references=new List<Reservation>();foreach(var corridor in NeonMapRoadReferences.VisibleCorridors)references.Add(new Reservation(corridor.Id,corridor.PolygonXZ));
            return shared=Create(NeonMasterPlan.Load(),NeonExactRoadLayout.Shared,references);
        }
    }
    public static NeonMapUrbanLayout Create(NeonMasterPlan plan,NeonExactRoadLayout roads,IReadOnlyList<Reservation> visibleReferenceCorridors)
    {
        if(plan==null||roads==null||visibleReferenceCorridors==null)throw new ArgumentNullException("Map, native roads and explicitly clipped visible references are required");
        return new NeonMapUrbanLayout(plan,roads,visibleReferenceCorridors);
    }
    public IReadOnlyList<Parcel> ForCell(int x,int z)=>byCell.TryGetValue(new Vector2Int(x,z),out var list)?list.AsReadOnly():Array.Empty<Parcel>();
    public bool TryGet(string id,out Parcel parcel)=>byId.TryGetValue(id,out parcel);
    /// <summary>Checks the complete oriented footprint against the union of
    /// this parcel's real cut pieces. Triangulation seams are not empty land.</summary>
    public bool ContainsFootprint(string parcelId,Vector2 center,Vector2 size,float yawDegrees,float margin=0)
    {
        if(!byId.TryGetValue(parcelId,out var parcel)||parcel.BuildableParts.Count==0||size.x<=0||size.y<=0)return false;
        double a=yawDegrees*Math.PI/180,c=Math.Cos(a),s=Math.Sin(a),w=size.x*.5+margin,d=size.y*.5+margin;
        P World(double x,double z)=>new P(center.x+c*x+s*z,center.y-s*x+c*z);
        var remainder=new List<List<P>>{Clean(new List<P>{World(-w,-d),World(w,-d),World(w,d),World(-w,d)})};
        foreach(var polygon in parcel.BuildableParts){remainder=Difference(remainder,Polygon(polygon));if(remainder.Count==0)return true;}
        return TotalArea(remainder)<.0001;
    }
    internal readonly struct Raw
    {
        public readonly string Id;public readonly int Cell,Index;public readonly NeonMasterPlan.Block Block;
        public Raw(int cell,int index,NeonMasterPlan.Block block){Id="map:block:"+cell+":"+index;Cell=cell;Index=index;Block=block;}
    }
    internal readonly struct P
    {
        public readonly double X,Z;
        public P(double x,double z){X=x;Z=z;}
        public Vector2 Vector=>new Vector2((float)X,(float)Z);
    }
    sealed class Cut
    {
        public readonly int Index;public readonly string Id;public readonly List<P> Polygon;public readonly Rect Bounds;
        public Cut(int index,string id,List<P> polygon){Index=index;Id=id;Polygon=polygon;Bounds=BoundsOf(polygon);}
    }
    sealed class Spatial
    {
        readonly Dictionary<Vector2Int,List<Cut>> bins=new Dictionary<Vector2Int,List<Cut>>();int count;
        public void Add(string id,List<P> polygon)
        {
            polygon=Clean(polygon);if(polygon.Count<3||Math.Abs(SignedArea(polygon))<AreaEpsilon)return;
            if(SignedArea(polygon)<0)polygon.Reverse();var cut=new Cut(count++,id,polygon);
            foreach(var key in Cells(cut.Bounds)){if(!bins.TryGetValue(key,out var list))bins.Add(key,list=new List<Cut>());list.Add(cut);}
        }
        public List<Cut> Query(Rect bounds)
        {
            var result=new List<Cut>();var seen=new HashSet<Cut>();foreach(var key in Cells(bounds))if(bins.TryGetValue(key,out var list))foreach(var cut in list)if(Overlaps(bounds,cut.Bounds)&&seen.Add(cut))result.Add(cut);
            result.Sort((a,b)=>a.Index.CompareTo(b.Index));return result;
        }
    }
    NeonMapUrbanLayout(NeonMasterPlan plan,NeonExactRoadLayout roads,IReadOnlyList<Reservation> references)
    {
        MapSha256=roads.SourceMapSha256;NativeLines=roads.Lines.Count;
        var urban=new Spatial();int fillIndex=0;
        foreach(var fill in plan.Ground)if(fill.color==NeonMasterPlan.Urban)
        {AddTriangles(urban,"urban:"+fillIndex,fill.triangles);fillIndex++;}UrbanFills=fillIndex;
        var cutters=new Spatial();
        foreach(var segment in roads.Segments)
        {
            float half=segment.Width*.5f+segment.SidewalkWidth;
            var polygon=new[]{segment.A-segment.NativeNormalA*half,segment.B-segment.NativeNormalB*half,segment.B+segment.NativeNormalB*half,segment.A+segment.NativeNormalA*half};
            cutters.Add("native:"+segment.Line.Id,BufferedHull(Polygon(polygon),RoadAndPropertySetback));
        }
        foreach(var island in NeonExactRoundabouts.Definitions)cutters.Add("roundabout-island:"+island.Line.Id,BufferedHull(Polygon(island.InnerPolygon),RoadAndPropertySetback));
        // Waters, rivers and pier fills are drawn after Blocks in the existing
        // map renderer. They all mask a decorative block; none becomes a house.
        for(int i=0;i<plan.Waters.Count;i++)AddTriangles(cutters,"map-water-overlay:"+i,plan.Waters[i].triangles);
        int property=0;foreach(var rect in NeonExactPoiLayout.ProposedReservations)cutters.Add("functional-property:"+property++,BufferedHull(Rectangle(rect),RoadAndPropertySetback));
        // New map revisions may change public streets, never fill the existing
        // gameplay yards and private entrances with fresh city architecture.
        if(NeonReferenceWorldRevision.Enabled)foreach(var reservation in NeonReferenceWorldReservations.Additional)cutters.Add(reservation.Id,BufferedHull(Rectangle(reservation.Bounds),RoadAndPropertySetback));
        foreach(var reference in references)cutters.Add("drawn-reference:"+reference.Id,BufferedHull(Polygon(reference.PolygonXZ),RoadAndPropertySetback));
        var raw=new List<Raw>();for(int cell=0;cell<plan.Blocks.Length;cell++)for(int i=0;i<plan.Blocks[cell].Count;i++)raw.Add(new Raw(cell,i,plan.Blocks[cell][i]));RawBlockCount=raw.Count;
        var assigned=new Spatial();var result=new List<Parcel>();int usable=0,excluded=0,fragments=0;double rawArea=0,urbanArea=0,buildableArea=0;
        // Existing map painter order wins where two decorative rectangles
        // overlap. This removes duplicate land ownership without moving a point.
        for(int ri=raw.Count-1;ri>=0;ri--)
        {
            var source=raw[ri];var rect=Rectangle(source.Block.rect);var parts=new List<List<P>>();var exclusions=new HashSet<string>(StringComparer.Ordinal);
            foreach(var triangle in urban.Query(source.Block.rect))
            {
                var clipped=Intersection(rect,triangle.Polygon);if(clipped.Count<3||Math.Abs(SignedArea(clipped))<AreaEpsilon)continue;
                var unique=new List<List<P>>{clipped};foreach(var prior in parts){unique=Difference(unique,prior);if(unique.Count==0)break;}parts.AddRange(unique);
            }
            MergeConvex(parts);double before=TotalArea(parts);if(before+AreaEpsilon<(double)source.Block.rect.width*source.Block.rect.height)exclusions.Add("outside-map-urban");
            foreach(var cut in cutters.Query(source.Block.rect))
            {double previous=TotalArea(parts);parts=Difference(parts,cut.Polygon);if(previous-TotalArea(parts)>AreaEpsilon)exclusions.Add(cut.Id);if(parts.Count==0)break;}
            foreach(var previous in assigned.Query(source.Block.rect))
            {double beforePrior=TotalArea(parts);parts=Difference(parts,previous.Polygon);if(beforePrior-TotalArea(parts)>AreaEpsilon)exclusions.Add(previous.Id);if(parts.Count==0)break;}
            MergeConvex(parts);
            var parcel=new Parcel(source,parts,before,exclusions,plan);result.Add(parcel);byId.Add(parcel.Id,parcel);
            var key=new Vector2Int(parcel.ChunkX,parcel.ChunkZ);if(!byCell.TryGetValue(key,out var cellList))byCell.Add(key,cellList=new List<Parcel>());cellList.Add(parcel);
            foreach(var part in parts)assigned.Add("map-painter-priority:"+source.Id,part);
            if(parts.Count>0)usable++;else excluded++;fragments+=parts.Count;rawArea+=parcel.OriginalArea;urbanArea+=before;buildableArea+=parcel.BuildableArea;
        }
        result.Sort((a,b)=>a.MapCell!=b.MapCell?a.MapCell.CompareTo(b.MapCell):a.SourceIndex.CompareTo(b.SourceIndex));foreach(var list in byCell.Values)list.Sort((a,b)=>string.CompareOrdinal(a.Id,b.Id));
        parcels=result.AsReadOnly();UsableParcels=usable;ExcludedParcels=excluded;FragmentCount=fragments;RawBlockArea=rawArea;UrbanClippedArea=urbanArea;BuildableArea=buildableArea;GeometrySha256=GeometryHash(result);
        PrepareSites();
    }
    static void AddTriangles(Spatial index,string id,Vector2[] source)
    {for(int i=0;i+2<source.Length;i+=3)index.Add(id,Polygon(new[]{source[i],source[i+1],source[i+2]}));}
    static List<P> Rectangle(Rect rect)=>new List<P>{new P(rect.xMin,rect.yMin),new P(rect.xMax,rect.yMin),new P(rect.xMax,rect.yMax),new P(rect.xMin,rect.yMax)};
    static List<P> Polygon(IReadOnlyList<Vector2> points){var p=new List<P>();foreach(var q in points)p.Add(new P(q.x,q.y));p=Clean(p);if(SignedArea(p)<0)p.Reverse();return p;}
    static List<P> BufferedHull(List<P> points,float margin)
    {
        var vertices=new List<P>();foreach(var p in points)foreach(int x in new[]{-1,1})foreach(int z in new[]{-1,1})vertices.Add(new P(p.X+x*margin,p.Z+z*margin));return Hull(vertices);
    }
    static List<P> Intersection(List<P> source,List<P> cutter)
    {var p=source;for(int i=0;i<cutter.Count&&p.Count>=3;i++){var a=cutter[i];var b=cutter[(i+1)%cutter.Count];p=Clip(p,q=>Cross(a,b,q));}return Clean(p);}
    static List<List<P>> Difference(List<List<P>> source,List<P> cutter)
    {
        if(cutter.Count<3)return source;var result=new List<List<P>>();Rect cb=BoundsOf(cutter);
        foreach(var polygon in source)
        {
            if(!Overlaps(BoundsOf(polygon),cb)){result.Add(polygon);continue;}var remaining=polygon;
            for(int i=0;i<cutter.Count&&remaining.Count>=3;i++)
            {
                var a=cutter[i];var b=cutter[(i+1)%cutter.Count];var outside=Clip(remaining,q=>-Cross(a,b,q));if(outside.Count>=3&&Math.Abs(SignedArea(outside))>AreaEpsilon)result.Add(outside);
                remaining=Clip(remaining,q=>Cross(a,b,q));
            }
        }
        return result;
    }
    static List<P> Clip(List<P> source,Func<P,double> distance)
    {
        var result=new List<P>();if(source.Count==0)return result;var a=source[source.Count-1];double da=distance(a);
        foreach(var b in source)
        {
            double db=distance(b);bool ia=da>=0,ib=db>=0;if(ia!=ib){double t=da/(da-db);result.Add(new P(a.X+(b.X-a.X)*t,a.Z+(b.Z-a.Z)*t));}if(ib)result.Add(b);a=b;da=db;
        }
        return Clean(result);
    }
    static List<P> Clean(List<P> source)
    {
        var result=new List<P>();foreach(var p in source)if(result.Count==0||DistanceSquared(p,result[result.Count-1])>1e-14)result.Add(p);
        if(result.Count>1&&DistanceSquared(result[0],result[result.Count-1])<1e-14)result.RemoveAt(result.Count-1);
        bool changed=true;while(changed&&result.Count>=3){changed=false;for(int i=0;i<result.Count;i++)if(Math.Abs(Cross(result[(i+result.Count-1)%result.Count],result[i],result[(i+1)%result.Count]))<1e-9){result.RemoveAt(i);changed=true;break;}}
        return result;
    }
    static List<P> Hull(List<P> source)
    {
        source.Sort((a,b)=>a.X!=b.X?a.X.CompareTo(b.X):a.Z.CompareTo(b.Z));var points=new List<P>();foreach(var p in source)if(points.Count==0||DistanceSquared(points[points.Count-1],p)>1e-14)points.Add(p);if(points.Count<=2)return points;
        var hull=new List<P>();foreach(var p in points){while(hull.Count>=2&&Cross(hull[hull.Count-2],hull[hull.Count-1],p)<=1e-10)hull.RemoveAt(hull.Count-1);hull.Add(p);}int lower=hull.Count;
        for(int i=points.Count-2;i>=0;i--){var p=points[i];while(hull.Count>lower&&Cross(hull[hull.Count-2],hull[hull.Count-1],p)<=1e-10)hull.RemoveAt(hull.Count-1);hull.Add(p);}hull.RemoveAt(hull.Count-1);return hull;
    }
    static void MergeConvex(List<List<P>> parts)
    {
        bool merged=true;while(merged){merged=false;for(int i=0;i<parts.Count&&!merged;i++)for(int j=i+1;j<parts.Count;j++)
        {
            if(!Overlaps(BoundsOf(parts[i]),BoundsOf(parts[j])))continue;var points=new List<P>(parts[i]);points.AddRange(parts[j]);var hull=Hull(points);
            double sum=Math.Abs(SignedArea(parts[i]))+Math.Abs(SignedArea(parts[j]));if(Math.Abs(Math.Abs(SignedArea(hull))-sum)>Math.Max(.00001,sum*1e-10))continue;
            parts[i]=hull;parts.RemoveAt(j);merged=true;break;
        }}
    }
    static double TotalArea(List<List<P>> polygons){double total=0;foreach(var p in polygons)total+=Math.Abs(SignedArea(p));return total;}
    static double SignedArea(List<P> p){if(p.Count<3)return 0;double area=0;P origin=p[0];for(int i=1;i+1<p.Count;i++)area+=Cross(origin,p[i],p[i+1]);return area*.5;}
    static double Cross(P a,P b,P p)=>(b.X-a.X)*(p.Z-a.Z)-(b.Z-a.Z)*(p.X-a.X);
    static double DistanceSquared(P a,P b){double x=a.X-b.X,z=a.Z-b.Z;return x*x+z*z;}
    static bool Overlaps(Rect a,Rect b)=>a.xMin<=b.xMax&&a.xMax>=b.xMin&&a.yMin<=b.yMax&&a.yMax>=b.yMin;
    static Rect BoundsOf(List<P> p){double x0=double.PositiveInfinity,z0=x0,x1=double.NegativeInfinity,z1=x1;foreach(var q in p){x0=Math.Min(x0,q.X);z0=Math.Min(z0,q.Z);x1=Math.Max(x1,q.X);z1=Math.Max(z1,q.Z);}return Rect.MinMaxRect((float)x0,(float)z0,(float)x1,(float)z1);}
    static IEnumerable<Vector2Int> Cells(Rect r){for(int z=Mathf.FloorToInt(r.yMin/IndexCell);z<=Mathf.FloorToInt(r.yMax/IndexCell);z++)for(int x=Mathf.FloorToInt(r.xMin/IndexCell);x<=Mathf.FloorToInt(r.xMax/IndexCell);x++)yield return new Vector2Int(x,z);}
    string GeometryHash(List<Parcel> source)
    {
        var text=new StringBuilder(MapSha256).Append('|').Append(PolicyVersion).Append('|').Append(NativeLines);
        void Float(float f)=>text.Append(BitConverter.ToInt32(BitConverter.GetBytes(f),0)).Append(',');
        foreach(var p in source){text.Append(p.Id).Append('|');Float(p.OriginalMapRect.x);Float(p.OriginalMapRect.y);Float(p.OriginalMapRect.width);Float(p.OriginalMapRect.height);foreach(var polygon in p.BuildableParts){text.Append('[');foreach(var point in polygon){Float(point.x);Float(point.y);}text.Append(']');}}
        using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-","").ToLowerInvariant();
    }
}
