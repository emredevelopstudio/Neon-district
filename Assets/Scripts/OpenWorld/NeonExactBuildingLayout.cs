using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// Building-only, deterministic reconciliation. Map coordinates are read-only.
// The legacy generators replay their accepted records first, including every
// random draw. This registry then changes only a building's geometry/location.
public static class NeonExactBuildingLayout
{
    [Serializable] public sealed class Record
    {
        public string id, category, action, reason, roadId;
        public int cellX, cellZ;
        public int originalSiteIndex=-1;
        public int buildingCount=1;
        public Vector2 originalCenter, center, originalSize, size, front;
        public float yaw, originalYaw, height, ground;
        public bool resolved, accessChecked;
        public bool quarterTurn;
        public Vector3 entry;
        public Vector3 originalEntry;
        public bool accessSuppressed;
        public bool accessRebound,accessMeshCertified,accessReoriented;
        public Vector3 accessSurfaceGradient;
        [NonSerialized] internal NeonCityBuildings.BuildingSite city;
        [NonSerialized] internal NeonWorldExpansionPlan.Plot plot;
        [NonSerialized] internal Vector2 envelopeCenter, envelopeSize;
        [NonSerialized] internal Rect envelopeBounds;
        [NonSerialized] internal Vector2 envelopeRight,envelopeForward,driveStartXZ,driveDeltaXZ;
        [NonSerialized] internal float driveInvLengthSquared;
    }
    public const float RoadSetback = 2f, BuildingSeparation = 4f;
    public const int PlacementPolicyVersion = 1;
    [Serializable] public sealed class Bake
    {
        public int format=1,policyVersion=PlacementPolicyVersion;
        public string mapSha256,originalStockHash,roadGeometryHash;
        public bool acceptedGeometryAudit;
        public List<Record> buildings=new List<Record>();
    }
    static int legacyDepth;
    static bool preparing, ready;
    static string preparedProfileHash;
    static readonly List<Record> records = new List<Record>();
    static readonly Dictionary<string,Record> byId = new Dictionary<string,Record>(StringComparer.Ordinal);
    static readonly Dictionary<Vector2Int,List<NeonCityBuildings.BuildingSite>> citySites = new Dictionary<Vector2Int,List<NeonCityBuildings.BuildingSite>>();
    static readonly Dictionary<Vector2Int,List<Record>> occupied = new Dictionary<Vector2Int,List<Record>>();
    static readonly Dictionary<Vector2Int,List<Record>> vegetationDriveways=new Dictionary<Vector2Int,List<Record>>();
    public sealed class PlotAccessMouth
    {
        public string PlotId,SourceId;
        public Vector3 Entry,Forward,Right;
        public Vector2[] PolygonXZ;
    }
    static readonly List<PlotAccessMouth> validPlotMouths=new List<PlotAccessMouth>();
    static readonly System.Collections.ObjectModel.ReadOnlyCollection<PlotAccessMouth> validPlotMouthView=validPlotMouths.AsReadOnly();
    public static IReadOnlyList<PlotAccessMouth> ValidPlotAccessMouths=>ready&&Enabled?validPlotMouthView:Array.Empty<PlotAccessMouth>();
    public static int PlotAccessMouthRevision {get;private set;}
    static readonly Dictionary<Vector2Int,List<Sample>> samples = new Dictionary<Vector2Int,List<Sample>>();
    static readonly List<Rect> legacyRoads = new List<Rect>();
    static readonly List<NeonWorldExpansionPlan.Road> retainedRoads = new List<NeonWorldExpansionPlan.Road>();
    static readonly HashSet<Transform> shiftedSceneParts=new HashSet<Transform>();
    public sealed class ProtectedSurface
    {
        public string Id; public Vector2[] Polygon; public Rect Bounds;
    }
    static readonly List<ProtectedSurface> circuitSurfaces=new List<ProtectedSurface>();
    static readonly Dictionary<Vector2Int,List<ProtectedSurface>> circuitBuckets=new Dictionary<Vector2Int,List<ProtectedSurface>>();
    public static IReadOnlyList<ProtectedSurface> ProtectedCircuitSurfaces {get{PrepareCircuitSurfaces();return circuitSurfaces;}}
    static NeonExactRoadLayout network;
    // Draft layouts are evaluated explicitly; the current playable world is
    // changed only together with the validated physical exact-road bake.
    public static bool AuditForce { get; set; }
    public static bool Enabled => (AuditForce || NeonExactRoadWorld.Enabled) && !IsReadingOriginalStock && !NeonMapRebuildMode.Enabled;
    struct Sample { public Vector2 point, tangent; public float half; public string id; }
    struct Candidate { public Vector2 center,front,size; public float yaw,score; public string road; public int order; public bool quarterTurn; }
    public static bool IsLegacyReplay => legacyDepth > 0 || preparing || !Enabled;
    public static bool IsReplayingOriginalBuildings => legacyDepth > 0 || preparing;
    public static bool IsReadingOriginalStock => legacyDepth > 0;
    public static bool Ready => ready;
    public static int PrivateDetailTrims {get;private set;}
    public static int PrivateDetailRoadOmissions {get;private set;}
    public static IReadOnlyList<Record> Records { get { NeonWorldExpansionPlan.PrepareExactBuildings(); return records; } }
    public static void BeginLegacyReplay() { legacyDepth++; }
    public static void EndLegacyReplay() { legacyDepth=Math.Max(0,legacyDepth-1); }

    public static List<NeonCityBuildings.BuildingSite> CitySites(int x,int z,List<NeonCityBuildings.BuildingSite> original)
    {
        if(IsLegacyReplay)return original;
        NeonWorldExpansionPlan.PrepareExactBuildings();
        return citySites.TryGetValue(new Vector2Int(x,z),out var result)?new List<NeonCityBuildings.BuildingSite>(result):original;
    }

    public static void Apply(NeonWorldExpansionPlan.Cell[,] cells)
    {
        if(preparing || IsReadingOriginalStock || !Enabled)return;
        // Publish the explicit road-profile identity before validating any
        // placement/access bake. The hash getter never initializes a world.
        NeonExactRoadProfiles.PrepareAcceptedBake();
        string profileHash=NeonExactRoadProfiles.CurrentProfileHash;
        if(ready)
        {
            if(preparedProfileHash!=profileHash)throw new InvalidOperationException("Road Y profile changed after building/access preparation. Start a fresh coordinated building/access audit; old driveway certificates cannot be relabelled.");
            return;
        }
        preparedProfileHash=profileHash;
        preparing=true;
        try
        {
            network=NeonExactRoadLayout.Shared;
            records.Clear();byId.Clear();citySites.Clear();occupied.Clear();samples.Clear();legacyRoads.Clear();retainedRoads.Clear();
            legacyRoads.AddRange(NeonOpenWorldRoads.GetMapRoadSurfaces());
            PrepareCircuitSurfaces();
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)
            {
                var cell=cells[x,z];
                foreach(var road in cell.roads)if(!road.masterPlan)retainedRoads.Add(road);
                if(NeonCityBuildings.IsCityChunk(x,z))
                {
                    var raw=NeonCityBuildings.GetOriginalSites(x,z);
                    citySites[new Vector2Int(x,z)]=new List<NeonCityBuildings.BuildingSite>(raw);
                    for(int i=0;i<raw.Count;i++)
                    {
                        var s=raw[i];Add(new Record{id="city:"+x+":"+z+":site:"+i,category="city",cellX=x,cellZ=z,originalSiteIndex=i,
                            originalCenter=s.center,center=s.center,originalSize=new Vector2(s.width,s.depth),size=new Vector2(s.width,s.depth),front=s.front,height=s.height,city=s});
                    }
                }
                else
                {
                    foreach(var r in OpenWorldLandscape.ExistingExpansionFootprints(x,z))
                        Add(new Record{id=RegionalId(x,z,r.center),category="regional",cellX=x,cellZ=z,
                            originalCenter=r.center,center=r.center,originalSize=r.size,size=r.size,front=Vector2.up});
                }
                foreach(var p in cell.plots)Add(new Record{id=p.id,category="plot",cellX=x,cellZ=z,
                    originalCenter=new Vector2(p.center.x,p.center.z),center=new Vector2(p.center.x,p.center.z),
                    originalSize=new Vector2(p.width,p.depth),size=new Vector2(p.width,p.depth),height=p.height,
                    yaw=p.yaw,originalYaw=p.yaw,front=Forward(p.yaw),plot=p,entry=p.entry,originalEntry=p.entry,ground=p.center.y,accessSuppressed=p.suppressCarAccess,accessSurfaceGradient=p.roadTangent*p.roadGradient});
            }
            AddSpecialFrontages();
            // Stable IDs and preserved clear lots determine the result, never
            // chunk load order, a global RNG or physics query timing.
            records.Sort((a,b)=> {int c=Priority(a).CompareTo(Priority(b));return c!=0?c:string.CompareOrdinal(a.id,b.id);});
            if(TryLoadPlacementBake())
            {
                foreach(var r in records){UpdateEnvelope(r);Reserve(r);Commit(r);}BuildVegetationAccessIndex();ready=true;
                Debug.Log("EXACT BUILDING LAYOUT: replayed validated placement bake; records="+records.Count+"; live placement search=0");return;
            }
            if(!AuditForce)throw new InvalidOperationException("Exact roads require a matching accepted ExactBuildingLayout bake. Live building search is editor-audit only.");
            var pending=new List<Record>();
            foreach(var r in records)
            {
                UpdateEnvelope(r);
                if(Clear(r,false,out string reason)) {r.action="unchanged";r.resolved=true;Reserve(r);}
                else {r.reason=reason;pending.Add(r);}
            }
            PrepareRoadSamples();
            pending.Sort(PackingOrder);
            foreach(var r in pending)
            {
                // A small footprint trim is preferred to changing a whole lot.
                bool fitted=false;
                for(int step=1;step<=4 && !fitted && r.category!="special";step++)
                {
                    float scale=1f-step*.025f;
                    r.size=r.originalSize*scale;UpdateEnvelope(r);
                    if(Clear(r,false,out _)){r.action="geometry-adjusted";r.resolved=true;fitted=true;}
                }
                if(!fitted)
                {
                    r.size=r.originalSize;
                    foreach(var candidate in Candidates(r))
                    {
                        r.center=candidate.center;r.front=candidate.front;r.yaw=candidate.yaw;r.size=candidate.size;r.quarterTurn=candidate.quarterTurn;UpdateEnvelope(r);
                        if(!Clear(r,true,out _))continue;
                        if(r.plot!=null && !TryPlotEntry(r,out _))continue;
                        r.action="relocated";r.roadId=candidate.road;r.resolved=true;fitted=true;break;
                    }
                }
                if(!fitted)
                {
                    r.center=r.originalCenter;r.size=r.originalSize;r.yaw=r.originalYaw;
                    r.front=r.category=="city"?r.city.front:Forward(r.yaw);UpdateEnvelope(r);
                    r.action="unresolved";r.resolved=false;
                    Debug.LogWarning("EXACT BUILDING first-pass packing deferred: "+r.id+" ("+r.reason+")");
                }
                Reserve(r);
            }
            RepackConflictingCityBlocks();
            // A small, deterministic four-metre parcel raster is the final
            // search for isolated outer-chunk collisions. It never moves roads.
            foreach(var r in records)if(!r.resolved&&r.category=="regional")
            {
                RemoveReservation(r);
                if(FindRasterPlacement(r)){r.action="relocated";r.resolved=true;}
                Reserve(r);
            }
            foreach(var r in records)Commit(r);
            BuildVegetationAccessIndex();
            ready=true;
            int moved=0,trimmed=0,unresolved=0;foreach(var r in records){if(r.action=="relocated")moved++;if(r.action=="geometry-adjusted")trimmed++;if(!r.resolved)unresolved++;}
            foreach(var r in records)if(!r.resolved)Debug.LogError("EXACT BUILDING UNRESOLVED: "+r.id+" ("+r.reason+")");
            Debug.Log("EXACT BUILDING LAYOUT: records="+records.Count+"; moved="+moved+"; adjusted="+trimmed+"; unresolved="+unresolved+"; road coordinates changed=0");
        }
        finally {preparing=false;}
    }
    static int Priority(Record r)=>r.category=="special"?-1:r.category=="city"?0:r.category=="plot"?1:2;
    static int PackingOrder(Record a,Record b)
    {
        int order=Priority(a).CompareTo(Priority(b));if(order!=0)return order;
        order=(b.originalSize.x*b.originalSize.y).CompareTo(a.originalSize.x*a.originalSize.y);
        if(order!=0)return order;return string.CompareOrdinal(a.id,b.id);
    }
    static string StockHash()
    {
        var text=new StringBuilder();foreach(var r in records)text.Append(r.id).Append('|').Append(r.category).Append('|').Append(Bits(r.originalCenter.x)).Append(Bits(r.originalCenter.y)).Append(Bits(r.originalSize.x)).Append(Bits(r.originalSize.y)).Append(Bits(r.originalYaw)).Append(';');return HashText(text.ToString());
    }
    static string RoadHash()
    {
        var text=new StringBuilder();foreach(var s in network.Segments)text.Append(s.Line.Id).Append('|').Append(s.SourceSegmentIndex).Append('|').Append(Bits(s.A.x)).Append(Bits(s.A.y)).Append(Bits(s.B.x)).Append(Bits(s.B.y)).Append(Bits(s.Width)).Append(Bits(s.HalfCorridorWidth)).Append(';');
        foreach(var s in circuitSurfaces){text.Append(s.Id).Append('|');foreach(var p in s.Polygon)text.Append(Bits(p.x)).Append(Bits(p.y));}
        foreach(var island in NeonExactRoundabouts.Definitions)foreach(var p in island.InnerPolygon)text.Append(Bits(p.x)).Append(Bits(p.y));
        text.Append("poi-revision:").Append(NeonExactPoiLayout.Revision);
        foreach(var r in NeonExactPoiLayout.ProposedReservations)text.Append(Bits(r.xMin)).Append(Bits(r.yMin)).Append(Bits(r.xMax)).Append(Bits(r.yMax));
        text.Append("road-profile:").Append(NeonExactRoadProfiles.CurrentProfileHash);
        return HashText(text.ToString());
    }
    static string HashText(string value){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","").ToLowerInvariant();}
    public static string ExportPlacementBake(bool geometryAuditPassed)
    {
        NeonWorldExpansionPlan.PrepareExactBuildings();
        var bake=new Bake{mapSha256=network.SourceMapSha256,originalStockHash=StockHash(),roadGeometryHash=RoadHash(),acceptedGeometryAudit=geometryAuditPassed};
        bake.buildings.AddRange(records);return JsonUtility.ToJson(bake,true);
    }
#if UNITY_EDITOR
    [Serializable] sealed class EditorBuildingPreview
    {
        public int format;
        public bool editorOnly,productionApproved;
        public string utc,sourceCandidatePath,sourceSnapshotSha256;
        public Bake layout;
    }
    public static bool SkipEditorPreviewLoad { get; set; }
#endif
    static bool TryLoadPlacementBake()
    {
        Bake bake=null;bool editorPreview=false;
#if UNITY_EDITOR
        string previewPath=System.IO.Path.Combine(Application.dataPath,"Editor/NeonExactPreview/BuildingLayout.preview.json");
        if(AuditForce&&!SkipEditorPreviewLoad&&System.IO.File.Exists(previewPath))
        {
            var envelope=JsonUtility.FromJson<EditorBuildingPreview>(System.IO.File.ReadAllText(previewPath));
            if(envelope==null||envelope.format!=1||!envelope.editorOnly||envelope.productionApproved||envelope.layout==null||envelope.layout.acceptedGeometryAudit||
                envelope.sourceSnapshotSha256!=HashText(JsonUtility.ToJson(envelope.layout,true)))
                throw new InvalidOperationException("Unaccepted editor building preview envelope is invalid");
            bake=envelope.layout;editorPreview=true;
        }
#endif
        if(bake==null)
        {
            var asset=Resources.Load<TextAsset>("NeonMap/ExactBuildingLayout");if(asset==null)return false;
            bake=JsonUtility.FromJson<Bake>(asset.text);
        }
        if(bake==null||bake.format!=1||bake.policyVersion!=PlacementPolicyVersion||(!editorPreview&&!bake.acceptedGeometryAudit)||bake.mapSha256!=network.SourceMapSha256||bake.originalStockHash!=StockHash()||bake.roadGeometryHash!=RoadHash()||bake.buildings==null||bake.buildings.Count!=records.Count)
            throw new InvalidOperationException("Exact building placement bake provenance/policy is stale or its geometry audit failed");
        var loaded=new Dictionary<string,Record>(StringComparer.Ordinal);
        foreach(var r in bake.buildings)if(r==null||string.IsNullOrEmpty(r.id)||!r.resolved||!loaded.TryAdd(r.id,r))throw new InvalidOperationException("Invalid/duplicate/unresolved baked building record");
        foreach(var r in records)
        {
            if(!loaded.TryGetValue(r.id,out var b)||b.category!=r.category||b.originalCenter!=r.originalCenter||b.originalSize!=r.originalSize||b.originalYaw!=r.originalYaw)
                throw new InvalidOperationException("Baked building stock does not match original "+r.id);
            if(!float.IsFinite(b.center.x)||!float.IsFinite(b.center.y)||!float.IsFinite(b.size.x)||!float.IsFinite(b.size.y)||b.size.x<=0||b.size.y<=0)
                throw new InvalidOperationException("Nonfinite baked building geometry "+r.id);
            r.center=b.center;r.size=b.size;r.front=b.front;r.yaw=b.yaw;r.ground=b.ground;r.entry=b.entry;
            r.action=b.action;r.reason=b.reason;r.roadId=b.roadId;r.accessChecked=b.accessChecked;r.quarterTurn=b.quarterTurn;r.resolved=true;
            r.accessRebound=b.accessRebound;r.accessMeshCertified=b.accessMeshCertified;r.accessReoriented=b.accessReoriented;r.accessSurfaceGradient=b.accessSurfaceGradient;
        }
#if UNITY_EDITOR
        if(editorPreview)Debug.Log("EXACT BUILDING PREVIEW: unaccepted editor-only positions/access replayed; production approval=false");
#endif
        return true;
    }
    static void AddSpecialFrontages()
    {
        void AddSpecial(string id,Vector2 center,Vector2 size,Vector2 front,int count=1)
        {Add(new Record{id=id,category="special",cellX=5,cellZ=5,originalCenter=center,center=center,originalSize=size,size=size,front=front,buildingCount=count});}
        for(int i=0;i<3;i++)AddSpecial("special:workshop-house:"+(i+1),new Vector2(17.1f,21f+i*20f),new Vector2(12f,15f),Vector2.left);
        AddSpecial("special:northern-west",new Vector2(-17.1f,130f),new Vector2(11.8f,15f),Vector2.right);
        AddSpecial("special:northern-east",new Vector2(17.1f,130f),new Vector2(11.8f,15f),Vector2.left);
        AddSpecial("special:northern-row",new Vector2(45.7f,129f),new Vector2(45f,40f),Vector2.down,3);
    }
    static void Add(Record r){if(byId.ContainsKey(r.id))throw new InvalidOperationException("Duplicate building ID "+r.id);records.Add(r);byId.Add(r.id,r);}
    static string Bits(float f)=>BitConverter.SingleToInt32Bits(f).ToString("x8");
    static string RegionalId(int x,int z,Vector2 p)=>"regional:"+x+":"+z+":"+Bits(p.x)+":"+Bits(p.y);
    static Vector2 Forward(float yaw){float angle=yaw*Mathf.Deg2Rad;return new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));}
    static Vector2 Right(float yaw){Vector2 f=Forward(yaw);return new Vector2(f.y,-f.x);}
    public static Vector2[] Footprint(Record r,float margin=0f)
    {
        Vector2 right=Right(r.yaw)*(r.envelopeSize.x*.5f+margin),forward=Forward(r.yaw)*(r.envelopeSize.y*.5f+margin),c=r.envelopeCenter;
        return new[]{c-right-forward,c+right-forward,c+right+forward,c-right+forward};
    }
    static void UpdateEnvelope(Record r)
    {
        // These extents include the actual generated cornices, balconies,
        // pitched eaves, entrance awnings, forecourt and fuel canopy/posts.
        float extra= r.category=="city"||r.category=="special"?3f:r.category=="plot"?1f:.6f;
        r.envelopeCenter=r.center;r.envelopeSize=r.size+Vector2.one*extra*2f;
        if(r.category=="city" && r.city.kind==NeonCityBuildings.BuildingKind.FuelStation)
        {
            bool frontX=Mathf.Abs(r.front.x)>.5f;
            r.envelopeCenter+=r.front*2f;
            r.envelopeSize=frontX?new Vector2(r.size.x+10f,Mathf.Max(r.size.y+6f,24f)):new Vector2(Mathf.Max(r.size.x+6f,24f),r.size.y+10f);
        }
        if(r.category=="plot")
        {
            // The six-metre private apron is part of the lot, not a house
            // body. Keeping it clear also preserves the existing parking bays.
            r.envelopeCenter+=r.front*3f;r.envelopeSize=new Vector2(r.size.x+7f,r.size.y+8f);
        }
        Vector2 right=Right(r.yaw),forward=Forward(r.yaw);
        r.envelopeRight=right;r.envelopeForward=forward;
        Vector2 half=new Vector2(Mathf.Abs(right.x)*r.envelopeSize.x+Mathf.Abs(forward.x)*r.envelopeSize.y,
            Mathf.Abs(right.y)*r.envelopeSize.x+Mathf.Abs(forward.y)*r.envelopeSize.y)*.5f;
        r.envelopeBounds=Rect.MinMaxRect(r.envelopeCenter.x-half.x,r.envelopeCenter.y-half.y,r.envelopeCenter.x+half.x,r.envelopeCenter.y+half.y);
    }
    static bool Clear(Record r,bool candidate,out string reason)
    {
        reason=null;
        float x0=-5000+r.cellX*1000,z0=-5000+r.cellZ*1000;
        if(r.envelopeBounds.xMin<x0+8 || r.envelopeBounds.xMax>x0+992 || r.envelopeBounds.yMin<z0+8 || r.envelopeBounds.yMax>z0+992)
        {reason="chunk boundary setback";return false;}
        if(!network.CorridorClear(r.envelopeCenter,r.envelopeSize,r.yaw,RoadSetback,out _)) {reason="authored asphalt/sidewalk safety corridor";return false;}
        foreach(var round in NeonExactRoundabouts.Definitions)if(round.Reserve.Overlaps(r.envelopeBounds)&&PolygonsOverlap(Footprint(r,RoadSetback),round.InnerPolygon))
        {reason="authored roundabout intersection island";return false;}
        Vector2[] protectedFootprint=null;var visitedCircuit=new HashSet<ProtectedSurface>();
        Rect testBounds=Rect.MinMaxRect(r.envelopeBounds.xMin-RoadSetback,r.envelopeBounds.yMin-RoadSetback,r.envelopeBounds.xMax+RoadSetback,r.envelopeBounds.yMax+RoadSetback);
        for(int z=Mathf.FloorToInt(testBounds.yMin/128f);z<=Mathf.FloorToInt(testBounds.yMax/128f);z++)for(int x=Mathf.FloorToInt(testBounds.xMin/128f);x<=Mathf.FloorToInt(testBounds.xMax/128f);x++)
            if(circuitBuckets.TryGetValue(new Vector2Int(x,z),out var circuits))foreach(var s in circuits)
            {
                if(!visitedCircuit.Add(s)||!s.Bounds.Overlaps(testBounds))continue;
                if(protectedFootprint==null)protectedFootprint=Footprint(r,RoadSetback);
                if(PolygonsOverlap(protectedFootprint,s.Polygon)){reason="existing actual circuit/access/pit surface: "+s.Id;return false;}
            }
        foreach(var poi in NeonExactPoiLayout.ProposedReservations)
            if(OverlapsRect(r,poi,2f)){reason="relocated home/workshop POI reserve";return false;}
        Rect broad=Rect.MinMaxRect(r.envelopeBounds.xMin-RoadSetback,r.envelopeBounds.yMin-RoadSetback,r.envelopeBounds.xMax+RoadSetback,r.envelopeBounds.yMax+RoadSetback);
        foreach(var old in legacyRoads)if(old.Overlaps(broad)&&OverlapsRect(r,old,RoadSetback)){reason="retained road/sidewalk";return false;}
        foreach(var old in retainedRoads)
        {
            if(!old.bounds.Overlaps(r.envelopeBounds))continue;
            for(int i=1;i<old.points.Length;i++)if(SegmentHits(r,new Vector2(old.points[i-1].x,old.points[i-1].z),new Vector2(old.points[i].x,old.points[i].z),old.width*.5f+3.5f))
            {reason="retained infill corridor";return false;}
        }
        foreach(var p in Footprint(r))if(Protected(p,1.5f)){reason="POI/circuit/frontage reserve";return false;}
        if(Protected(r.center,1.5f)){reason="POI/circuit/frontage reserve";return false;}
        foreach(var other in Nearby(r.envelopeBounds,BuildingSeparation))
            if(!ReferenceEquals(r,other)&&PolygonsOverlap(Footprint(r,BuildingSeparation*.5f),Footprint(other,BuildingSeparation*.5f)))
            {reason="building separation: "+other.id;return false;}
        if(candidate)
        {
            float min=float.PositiveInfinity,max=float.NegativeInfinity;
            foreach(var p in Footprint(r)){float h=OpenWorldLandscape.BaseGroundSurfaceHeight(p.x,p.y);min=Mathf.Min(min,h);max=Mathf.Max(max,h);}
            if(max-min>(r.category=="plot"?1.6f:2f)){reason="terrain foundation variation";return false;}
        }
        return true;
    }
    static bool Protected(Vector2 p,float margin)
    {
        if(p.sqrMagnitude<(155f+margin)*(155f+margin))return true;
        if(NeonFontanellesHouse.ReservedPlot.Contains(p))return true;
        return NeonDestinations.Reserves(p.x,p.y,margin)||OpenWorldLandscape.RegionalFrontageOccupies(p.x,p.y,margin)||
            NeonRingSite.InDrivingCorridor(p.x,p.y,margin+3f)||SuzukaDrivingCorridor(p,margin+3f)||
            NeonPhase5A3Highway.Clearance(p.x,p.y)<margin+12||NeonPhase5A3MountainRoad.Distance(p.x,p.y)<margin+12;
    }
    static bool SuzukaDrivingCorridor(Vector2 p,float margin)
    {
        if(!NeonSuzukaSite.Contains(new Vector3(p.x,0,p.y),margin))return false;
        var q=new Vector3(p.x,0,p.y);NeonSuzukaCircuit.Nearest(q,out float station,out _);Vector3 c=NeonSuzukaCircuit.Point(station);
        if(Vector2.Distance(p,new Vector2(c.x,c.z))<6.5f+margin)return true;
        foreach(var line in new[]{NeonSuzukaCircuit.AccessLine,NeonSuzukaCircuit.PitLine})
            for(int i=1;i<line.Count;i++)
            {Vector2 a=new Vector2(line[i-1].x,line[i-1].z),d=new Vector2(line[i].x,line[i].z)-a;float t=Mathf.Clamp01(Vector2.Dot(p-a,d)/Mathf.Max(.0001f,d.sqrMagnitude));if(Vector2.Distance(p,a+d*t)<5f+margin)return true;}
        return false;
    }
    static void PrepareCircuitSurfaces()
    {
        if(circuitSurfaces.Count!=0)return;
        Vector2 XZ(Vector3 p)=>new Vector2(p.x,p.z);
        void Add(string id,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            var p=new[]{XZ(a),XZ(b),XZ(c),XZ(d)};float x0=float.PositiveInfinity,x1=float.NegativeInfinity,z0=float.PositiveInfinity,z1=float.NegativeInfinity;
            foreach(var q in p){x0=Mathf.Min(x0,q.x);x1=Mathf.Max(x1,q.x);z0=Mathf.Min(z0,q.y);z1=Mathf.Max(z1,q.y);}
            var s=new ProtectedSurface{Id=id,Polygon=p,Bounds=Rect.MinMaxRect(x0,z0,x1,z1)};circuitSurfaces.Add(s);
            for(int z=Mathf.FloorToInt(z0/128f);z<=Mathf.FloorToInt(z1/128f);z++)for(int x=Mathf.FloorToInt(x0/128f);x<=Mathf.FloorToInt(x1/128f);x++)
            {var key=new Vector2Int(x,z);if(!circuitBuckets.TryGetValue(key,out var list))circuitBuckets[key]=list=new List<ProtectedSurface>();list.Add(s);}
        }
        int ringCount=NeonRingCircuit.Centerline.Count-1;float ringStep=NeonRingCircuit.Length/ringCount;
        for(int i=0;i<ringCount;i++)
        {
            float a=i*ringStep,b=(i+1)*ringStep;
            Add("legacy:neon-ring:actual-surface",NeonRingCircuit.Surface(a,-14f),NeonRingCircuit.Surface(b,-14f),NeonRingCircuit.Surface(b,NeonRingCircuit.OuterWidth(b)),NeonRingCircuit.Surface(a,NeonRingCircuit.OuterWidth(a)));
        }
        var access=NeonRingCircuit.AccessLine;
        Vector3 RingAccess(int i,int side)
        {
            Vector3 f=(access[Mathf.Min(i+1,access.Count-1)]-access[Mathf.Max(0,i-1)]).normalized,n=new Vector3(-f.z,0,f.x).normalized;
            float t=Mathf.Clamp01((i/(float)(access.Count-1)-.8f)/.2f),half=5f-t*t*(3f-2f*t);return access[i]+n*half*side;
        }
        for(int i=1;i<access.Count;i++)Add("legacy:neon-ring:actual-access",RingAccess(i-1,-1),RingAccess(i,-1),RingAccess(i,1),RingAccess(i-1,1));
        int suzukaCount=NeonSuzukaCircuit.Centerline.Count-1;float suzukaStep=NeonSuzukaCircuit.Length/suzukaCount;
        for(int i=0;i<suzukaCount;i++)
        {float a=i*suzukaStep,b=(i+1)*suzukaStep;Add("legacy:suzuka:actual-surface",NeonSuzukaCircuit.Surface(a,-11f),NeonSuzukaCircuit.Surface(b,-11f),NeonSuzukaCircuit.Surface(b,11f),NeonSuzukaCircuit.Surface(a,11f));}
        var suzukaAccess=NeonSuzukaCircuit.AccessLine;
        for(int i=1;i<suzukaAccess.Count;i++)Add("legacy:suzuka:actual-access",NeonSuzukaCircuit.AccessSurface(i-1,-6f),NeonSuzukaCircuit.AccessSurface(i,-6f),NeonSuzukaCircuit.AccessSurface(i,6f),NeonSuzukaCircuit.AccessSurface(i-1,6f));
        var pit=NeonSuzukaCircuit.PitLine;
        Vector3 PitEdge(int i,int side){Vector3 f=(pit[Mathf.Min(i+1,pit.Count-1)]-pit[Mathf.Max(0,i-1)]).normalized,n=new Vector3(-f.z,0,f.x).normalized;return pit[i]+n*side*4.5f;}
        for(int i=1;i<pit.Count;i++)Add("legacy:suzuka:actual-pit",PitEdge(i-1,-1),PitEdge(i,-1),PitEdge(i,1),PitEdge(i-1,1));
    }
    static void PrepareRoadSamples()
    {
        void AddSamples(Vector2 a,Vector2 b,float half,string id)
        {
            float length=Vector2.Distance(a,b);int count=Mathf.Max(1,Mathf.CeilToInt(length/12f));
            for(int i=0;i<=count;i++)
            {
                Vector2 p=Vector2.Lerp(a,b,i/(float)count);var cell=new Vector2Int(Mathf.FloorToInt((p.x+5000)/1000),Mathf.FloorToInt((p.y+5000)/1000));
                if(!samples.TryGetValue(cell,out var list))samples[cell]=list=new List<Sample>();
                list.Add(new Sample{point=p,tangent=(b-a).normalized,half=half,id=id});
            }
        }
        foreach(var s in network.Segments)
        {
            if(s.Line.Class==NeonMasterPlan.RoadClass.Track || s.Line.Class==NeonMasterPlan.RoadClass.Motorway)continue;
            AddSamples(s.A,s.B,s.HalfCorridorWidth,s.Line.Id);
        }
        // Accepted legacy roads remain usable frontages, including the original
        // outer chunks beyond the authored map frame. No road is generated.
        foreach(var r in legacyRoads)
        {
            bool vertical=r.height>r.width;float half=(vertical?r.width:r.height)*.5f;
            Vector2 a=vertical?new Vector2(r.center.x,r.yMin):new Vector2(r.xMin,r.center.y),b=vertical?new Vector2(r.center.x,r.yMax):new Vector2(r.xMax,r.center.y);
            AddSamples(a,b,half+1.7f,"retained-surface:"+Bits(r.xMin)+":"+Bits(r.yMin)+":"+Bits(r.width)+":"+Bits(r.height));
        }
    }
    static IEnumerable<Candidate> Candidates(Record r)
    {
        var result=new List<Candidate>();
        if(!samples.TryGetValue(new Vector2Int(r.cellX,r.cellZ),out var list))return result;
        int ordinal=0;
        int variants=(r.category=="city"||r.category=="regional")&&Mathf.Abs(r.originalSize.x-r.originalSize.y)>.1f?2:1;
        for(int rotation=0;rotation<variants;rotation++)foreach(var sample in list)for(int side=-1;side<=1;side+=2)
        {
            Vector2 size=rotation==0?r.originalSize:new Vector2(r.originalSize.y,r.originalSize.x);
            Vector2 normal=new Vector2(sample.tangent.y,-sample.tangent.x)*side;
            Vector2 facing=-normal;
            if(r.category!="plot")facing=Mathf.Abs(facing.x)>Mathf.Abs(facing.y)?Vector2.right*Mathf.Sign(facing.x):Vector2.up*Mathf.Sign(facing.y);
            // Baked facade/door assets translate as complete groups. Their
            // original orientation is preserved by choosing a matching side.
            if(r.category=="special" && Vector2.Dot(facing,r.front)<.99f)continue;
            float yaw=r.category=="plot"?Mathf.Atan2(facing.x,facing.y)*Mathf.Rad2Deg:0f;
            float extent=r.category=="plot"?size.y*.5f+10f:Mathf.Abs(normal.x)*(size.x*.5f+4f)+Mathf.Abs(normal.y)*(size.y*.5f+4f);
            if(r.category=="city" && r.city.kind==NeonCityBuildings.BuildingKind.FuelStation)extent+=5f;
            for(int row=0;row<8;row++)
            {
                var c=sample.point+normal*(sample.half+RoadSetback+extent+row*6f);
                result.Add(new Candidate{center=c,front=facing,size=size,yaw=yaw,quarterTurn=rotation!=0,score=(c-r.originalCenter).sqrMagnitude+row*.01f+rotation*.1f,road=sample.id,order=ordinal++});
            }
        }
        result.Sort((a,b)=>{int cmp=a.score.CompareTo(b.score);return cmp!=0?cmp:a.order.CompareTo(b.order);});return result;
    }
    static bool TryPlotEntry(Record r,out string reason)
    {
        reason=null;
        if(!network.TryNearest(r.center,out var foot)){reason="no road";return false;}
        Vector2 roadPoint=foot.PositionXZ,tangent=foot.TangentXZ;float roadWidth=foot.Segment.Width,roadY=NeonExactRoadWorld.Height(foot.PositionXZ),distance=foot.DistanceMetres;string roadId=foot.Line.Id;
        foreach(var old in legacyRoads)
        {
            bool vertical=old.height>old.width;
            Vector2 a=vertical?new Vector2(old.center.x,old.yMin):new Vector2(old.xMin,old.center.y),b=vertical?new Vector2(old.center.x,old.yMax):new Vector2(old.xMax,old.center.y),delta=b-a;
            float t=Mathf.Clamp01(Vector2.Dot(r.center-a,delta)/Mathf.Max(.0001f,delta.sqrMagnitude));Vector2 point=a+delta*t;
            float d=Vector2.Distance(r.center,point);if(d>=distance)continue;
            roadPoint=point;tangent=delta.normalized;roadWidth=vertical?old.width:old.height;roadY=NeonOpenWorldRoads.RoadHeight;distance=d;
            roadId="retained-surface:"+Bits(old.xMin)+":"+Bits(old.yMin)+":"+Bits(old.width)+":"+Bits(old.height);
        }
        Vector2 to=roadPoint-r.center;
        if(Vector2.Dot(to,r.front)<r.size.y*.5f+8f){reason="entry faces away";return false;}
        Vector2 end=r.center+r.front*(r.size.y*.5f+NeonWorldExpansionPlan.ForecourtReach);
        float run=Vector2.Distance(end,roadPoint)-roadWidth*.5f+.5f;
        if(run<3f || run>90f){reason="driveway length";return false;}
        Vector2 entry=roadPoint-r.front*(roadWidth*.5f-.5f);
        float ground=float.NegativeInfinity;
        foreach(var p in Footprint(r))ground=Mathf.Max(ground,OpenWorldLandscape.BaseGroundSurfaceHeight(p.x,p.y)+.04f);
        if(Mathf.Abs(ground+.035f-roadY)/Mathf.Max(3f,run)>.10f){reason="driveway grade";return false;}
        var drive=Rect.MinMaxRect(Mathf.Min(end.x,entry.x)-3,Mathf.Min(end.y,entry.y)-3,Mathf.Max(end.x,entry.x)+3,Mathf.Max(end.y,entry.y)+3);
        foreach(var other in Nearby(drive,1))if(!ReferenceEquals(r,other)&&SegmentHits(other,end,entry,3f)){reason="driveway blocked by "+other.id;return false;}
        r.ground=ground;r.entry=new Vector3(entry.x,roadY,entry.y);r.roadId=roadId;r.accessChecked=true;return true;
    }
    static void RemoveReservation(Record r)
    {
        Rect b=r.envelopeBounds;
        for(int z=Mathf.FloorToInt(b.yMin/100);z<=Mathf.FloorToInt(b.yMax/100);z++)for(int x=Mathf.FloorToInt(b.xMin/100);x<=Mathf.FloorToInt(b.xMax/100);x++)
            if(occupied.TryGetValue(new Vector2Int(x,z),out var list))list.Remove(r);
    }
    static void ResetOriginal(Record r)
    {
        r.center=r.originalCenter;r.size=r.originalSize;r.yaw=r.originalYaw;r.quarterTurn=false;r.accessChecked=false;
        r.front=r.category=="city"?r.city.front:r.category=="plot"?Forward(r.originalYaw):r.front;UpdateEnvelope(r);
    }
    static void RepackConflictingCityBlocks()
    {
        var cells=new HashSet<Vector2Int>();foreach(var r in records)if(!r.resolved&&r.category=="city")cells.Add(new Vector2Int(r.cellX,r.cellZ));
        if(cells.Count==0)return;
        var group=new List<Record>();foreach(var r in records)if((r.category=="city"||r.category=="plot")&&cells.Contains(new Vector2Int(r.cellX,r.cellZ)))group.Add(r);
        foreach(var r in group)RemoveReservation(r);
        group.Sort(PackingOrder);
        foreach(var r in group)
        {
            ResetOriginal(r);r.resolved=false;
            if(Clear(r,false,out _)) {r.action="unchanged";r.resolved=true;Reserve(r);continue;}
            foreach(var candidate in Candidates(r))
            {
                r.center=candidate.center;r.front=candidate.front;r.yaw=candidate.yaw;r.size=candidate.size;r.quarterTurn=candidate.quarterTurn;UpdateEnvelope(r);
                if(!Clear(r,true,out _))continue;
                if(r.plot!=null&&!TryPlotEntry(r,out _))continue;
                r.action="relocated";r.reason="deterministic whole-block packing, original building assets retained";r.roadId=candidate.road;r.resolved=true;break;
            }
            if(!r.resolved&&FindRasterPlacement(r)){r.action="relocated";r.reason="whole-block four-metre parcel packing";r.resolved=true;}
            if(!r.resolved){ResetOriginal(r);r.action="unresolved";}
            Reserve(r);
        }
        Debug.Log("EXACT CITY BLOCK PACKING: cells="+cells.Count+"; preserved original building records="+group.Count);
    }
    static bool FindRasterPlacement(Record r)
    {
        // A finite square spiral on actual world coordinates. Buildings alone
        // are sampled; the road source is never quantized to this raster.
        bool At(int dx,int dz)
        {
            Vector2 center=r.originalCenter+new Vector2(dx*4f,dz*4f);
            float x0=-5000+r.cellX*1000,z0=-5000+r.cellZ*1000;
            if(center.x<x0+12||center.x>x0+988||center.y<z0+12||center.y>z0+988)return false;
            for(int rotation=0;rotation<(r.category=="plot"?1:2);rotation++)
            {
                r.center=center;r.size=rotation==0?r.originalSize:new Vector2(r.originalSize.y,r.originalSize.x);r.quarterTurn=rotation!=0;r.yaw=r.category=="plot"?r.originalYaw:0;
                if(r.category=="plot")r.front=Forward(r.yaw);
                UpdateEnvelope(r);if(!Clear(r,true,out _))continue;
                if(!network.TryNearest(center,out var near))continue;
                Vector2 direction=near.PositionXZ-center;
                if(r.category=="plot") {r.front=direction.normalized;r.yaw=Mathf.Atan2(r.front.x,r.front.y)*Mathf.Rad2Deg;}
                else r.front=Mathf.Abs(direction.x)>Mathf.Abs(direction.y)?Vector2.right*Mathf.Sign(direction.x):Vector2.up*Mathf.Sign(direction.y);
                UpdateEnvelope(r);if(!Clear(r,true,out _))continue;
                if(r.plot!=null&&!TryPlotEntry(r,out _))continue;
                r.roadId=near.Line.Id;return true;
            }
            return false;
        }
        for(int radius=0;radius<=250;radius++)
        {
            if(radius==0){if(At(0,0))return true;continue;}
            for(int x=-radius;x<=radius;x++){if(At(x,-radius))return true;if(At(x,radius))return true;}
            for(int z=-radius+1;z<radius;z++){if(At(-radius,z))return true;if(At(radius,z))return true;}
        }
        ResetOriginal(r);return false;
    }
    static void Commit(Record r)
    {
        if(r.category=="city")
        {
            var s=r.city;s.center=r.center;s.width=r.size.x;s.depth=r.size.y;s.front=r.front;
            citySites[new Vector2Int(r.cellX,r.cellZ)][r.originalSiteIndex]=s;return;
        }
        if(r.plot==null)return;
        var p=r.plot;p.center.x=r.center.x;p.center.z=r.center.y;p.width=r.size.x;p.depth=r.size.y;p.yaw=r.yaw;
        if(r.action!="unchanged"||r.accessRebound)
        {
            if(r.accessChecked||TryPlotEntry(r,out _)){p.center.y=r.ground;p.entry=r.entry;p.roadGradient=r.accessSurfaceGradient.magnitude;p.roadTangent=p.roadGradient>1e-6f?r.accessSurfaceGradient/p.roadGradient:Vector3.zero;p.suppressCarAccess=false;}
            else p.suppressCarAccess=true;
        }
        p.bounds=r.envelopeBounds;
        r.entry=p.entry;r.ground=p.center.y;r.accessSuppressed=p.suppressCarAccess;
    }
    public static void ResolveRegional(int x,int z,ref float wx,ref float wz,ref float width,ref float depth)
    {
        if(IsLegacyReplay)return;NeonWorldExpansionPlan.PrepareExactBuildings();
        if(!byId.TryGetValue(RegionalId(x,z,new Vector2(wx,wz)),out var r))
        {
            // Rect.center may have one rounding ULP compared with wx-width/2
            // followed by +width/2 in the original inventory. Match only that
            // native float reconstruction error, never a placement snap.
            foreach(var candidate in records)
                if(candidate.category=="regional" && candidate.cellX==x && candidate.cellZ==z &&
                    (candidate.originalCenter-new Vector2(wx,wz)).sqrMagnitude<.000004f &&
                    (candidate.originalSize-new Vector2(width,depth)).sqrMagnitude<.000004f)
                {r=candidate;break;}
        }
        if(r==null)throw new InvalidOperationException("Original regional building missing from exact registry: "+RegionalId(x,z,new Vector2(wx,wz)));
        if(r.action=="relocated"){wx=r.center.x;wz=r.center.y;}
        if(r.action=="geometry-adjusted"||r.quarterTurn){width=r.size.x;depth=r.size.y;}
    }
    public static void ResolveRegionalFootprints(int x,int z,List<Rect> footprints)
    {
        if(IsLegacyReplay || !ready)return;
        for(int i=0;i<footprints.Count;i++)if(byId.TryGetValue(RegionalId(x,z,footprints[i].center),out var r))footprints[i]=new Rect(r.center-r.size*.5f,r.size);
    }
    static Vector3 SpecialDelta(string id)
    {
        if(!byId.TryGetValue(id,out var r)||!r.resolved||r.action=="unchanged")return Vector3.zero;
        Vector2 d=r.center-r.originalCenter;
        float y=OpenWorldLandscape.GroundHeight(r.center.x,r.center.y)-OpenWorldLandscape.GroundHeight(r.originalCenter.x,r.originalCenter.y);
        return new Vector3(d.x,y,d.y);
    }
    // Called after the complete original Phase4/43 group has been constructed.
    // Prefab instances, shared materials and collider components are retained.
    public static void ReconcileSpecialFrontages(Transform owner)
    {
        if(!Enabled||owner==null)return;NeonWorldExpansionPlan.PrepareExactBuildings();
        Transform baked=owner.Find("Baked modular buildings");
        for(int i=1;i<=3;i++){Transform house=baked==null?null:baked.Find("Modular house "+i);if(house!=null)house.position+=SpecialDelta("special:workshop-house:"+i);}
        Transform west=owner.Find("Northern west frontage"),east=owner.Find("Northern east frontage");
        if(west!=null)west.position+=SpecialDelta("special:northern-west");if(east!=null)east.position+=SpecialDelta("special:northern-east");
        Transform upgraded=owner.Find("City 4.0 crossing architecture");
        if(upgraded!=null)foreach(Transform facade in upgraded)
        {
            Vector3 p=facade.position;
            string id=Mathf.Abs(p.z-61)<.1f?"special:workshop-house:3":p.x<0?"special:northern-west":"special:northern-east";
            facade.position+=SpecialDelta(id);
        }
        Transform row=owner.Find("Phase 4.3 northern street frontage");if(row!=null)row.position+=SpecialDelta("special:northern-row");
        // The three scene-authored collision hulls accompany their replacement
        // visuals. Restrict movement to the explicit original facade allowlist;
        // roads, POIs, lights and interaction objects are never selected here.
        var sceneRenderers=new List<Renderer>();
        for(int sceneIndex=0;sceneIndex<UnityEngine.SceneManagement.SceneManager.sceneCount;sceneIndex++)
        {
            var scene=UnityEngine.SceneManagement.SceneManager.GetSceneAt(sceneIndex);
            if(scene.path=="Assets/OpenWorld/NeonDistrictOpenWorld.unity")foreach(var sceneRoot in scene.GetRootGameObjects())sceneRenderers.AddRange(sceneRoot.GetComponentsInChildren<Renderer>(true));
        }
        // Preview scenes are intentionally outside SceneManager.sceneCount.
        // An audit's owner is created in that exact preview scene.
        var ownScene=owner.gameObject.scene;
        if(ownScene.IsValid())foreach(var sceneRoot in ownScene.GetRootGameObjects())sceneRenderers.AddRange(sceneRoot.GetComponentsInChildren<Renderer>(true));
        foreach(var renderer in sceneRenderers)
        {
            if(renderer==null||renderer.transform.IsChildOf(owner)||shiftedSceneParts.Contains(renderer.transform))continue;
            if(renderer.gameObject.scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity"&&renderer.gameObject.scene!=ownScene)continue;
            string name=renderer.gameObject.name;
            bool part=name=="Street building"||name=="Building roof"||name=="Building lower facade"||name=="Facade accent"||name=="Facade base"||name=="Facade cornice"||name=="Shop canopy"||name.StartsWith("Storefront ",StringComparison.Ordinal)||name.StartsWith("Upper window",StringComparison.Ordinal);
            if(!part)continue;Vector3 p=renderer.transform.position;
            if(p.x<10||p.x>23.5f)continue;
            int index=Mathf.RoundToInt((p.z-21f)/20f);if(index<0||index>2||Mathf.Abs(p.z-(21f+index*20f))>7.8f)continue;
            renderer.transform.position+=SpecialDelta("special:workshop-house:"+(index+1));shiftedSceneParts.Add(renderer.transform);
        }
    }
    public static bool IsReconciledSceneFrontage(Transform part)=>Enabled&&part!=null&&shiftedSceneParts.Contains(part);
    static void BuildVegetationAccessIndex()
    {
        vegetationDriveways.Clear();validPlotMouths.Clear();
        foreach(var r in records)
        {
            if(r.plot==null||r.plot.suppressCarAccess)continue;
            Vector3 a=r.plot.entry,b=NeonWorldExpansionPlan.DriveEnd(r.plot);
            r.driveStartXZ=new Vector2(a.x,a.z);r.driveDeltaXZ=new Vector2(b.x-a.x,b.z-a.z);r.driveInvLengthSquared=1f/Mathf.Max(.000001f,r.driveDeltaXZ.sqrMagnitude);
            for(int z=Mathf.FloorToInt((Mathf.Min(a.z,b.z)-3)/100);z<=Mathf.FloorToInt((Mathf.Max(a.z,b.z)+3)/100);z++)
            for(int x=Mathf.FloorToInt((Mathf.Min(a.x,b.x)-3)/100);x<=Mathf.FloorToInt((Mathf.Max(a.x,b.x)+3)/100);x++)
            {var key=new Vector2Int(x,z);if(!vegetationDriveways.TryGetValue(key,out var list))vegetationDriveways[key]=list=new List<Record>();list.Add(r);}
            if(r.accessMeshCertified&&NeonWorldBounds.Playable(r.plot.center))
            {
                Vector3 f=Quaternion.Euler(0,r.plot.yaw,0)*Vector3.forward,right=new Vector3(f.z,0,-f.x),start=a-f*6f,end=a+f*3f;
                Vector2 XZ(Vector3 p)=>new Vector2(p.x,p.z);
                validPlotMouths.Add(new PlotAccessMouth{PlotId=r.id,SourceId=r.roadId,Entry=a,Forward=f,Right=right,
                    PolygonXZ=new[]{XZ(start-right*3.1f),XZ(end-right*3.1f),XZ(end+right*3.1f),XZ(start+right*3.1f)}});
            }
        }
        unchecked{PlotAccessMouthRevision++;}
    }
    public sealed class PlotAuditSnapshot
    { public NeonWorldExpansionPlan.Plot Plot;public Record Disposition; }
    public readonly struct PlotPoseOption
    { public readonly Vector2 Center;public readonly float Yaw;public PlotPoseOption(Vector2 center,float yaw){Center=center;Yaw=yaw;} }
    static Record AuditPlot(string id)
    {
        if(!AuditForce||!ready)throw new InvalidOperationException("A prepared explicit building audit is required");
        if(!byId.TryGetValue(id,out var r)||r.plot==null)throw new ArgumentException("Unknown plot "+id);return r;
    }
    public static PlotAuditSnapshot CapturePlotAudit(string id)
    {var r=AuditPlot(id);return new PlotAuditSnapshot{Plot=JsonUtility.FromJson<NeonWorldExpansionPlan.Plot>(JsonUtility.ToJson(r.plot)),Disposition=JsonUtility.FromJson<Record>(JsonUtility.ToJson(r))};}
    public static void RestorePlotAudit(string id,PlotAuditSnapshot snapshot)
    {
        var r=AuditPlot(id);RemoveReservation(r);
        JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(snapshot.Plot),r.plot);
        JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(snapshot.Disposition),r);
        UpdateEnvelope(r);Reserve(r);
    }
    public static IEnumerable<PlotPoseOption> PlotAccessCandidates(string id)
    {var r=AuditPlot(id);foreach(var c in Candidates(r))yield return new PlotPoseOption(c.center,c.yaw);}
    public static bool TryPlotAccessPose(string id,Vector2 center,float yaw,out string reason)
    {
        var r=AuditPlot(id);var saved=CapturePlotAudit(id);RemoveReservation(r);
        r.center=center;r.yaw=yaw;r.front=Forward(yaw);r.accessMeshCertified=false;r.accessChecked=false;UpdateEnvelope(r);
        if(!Clear(r,true,out reason)){RestorePlotAudit(id,saved);return false;}
        float ground=float.NegativeInfinity;foreach(var p in Footprint(r))ground=Mathf.Max(ground,OpenWorldLandscape.BaseGroundSurfaceHeight(p.x,p.y)+.04f);
        r.ground=ground;r.plot.center=new Vector3(center.x,ground,center.y);r.plot.yaw=yaw;r.plot.bounds=r.envelopeBounds;r.plot.suppressCarAccess=true;
        r.accessSuppressed=true;r.accessReoriented=Mathf.Abs(Mathf.DeltaAngle(yaw,r.originalYaw))>.01f;
        r.action=(center-r.originalCenter).sqrMagnitude>.0001f?"relocated":r.accessReoriented?"geometry-adjusted":r.action;
        Reserve(r);return true;
    }
    public static bool TryCommitPlotAccess(string id,Vector3 entry,Vector3 surfaceGradient,string source,out string reason,bool deferBodyColliderCheck=false)
    {
        var r=AuditPlot(id);var p=r.plot;reason=null;Vector3 from=NeonWorldExpansionPlan.DriveEnd(p),delta=entry-from;delta.y=0;
        Vector3 forward=Quaternion.Euler(0,p.yaw,0)*Vector3.forward,right=new Vector3(forward.z,0,-forward.x);float run=delta.magnitude;
        if(!float.IsFinite(entry.y)||!float.IsFinite(surfaceGradient.x)||!float.IsFinite(surfaceGradient.z)||run<3f||run>90f||Vector3.Dot(delta.normalized,forward)<.995f){reason="entry direction/length";return false;}
        float cross=Vector3.Dot(right,surfaceGradient);
        foreach(float side in new[]{-2.5f,0f,2.5f})
        {
            float endY=entry.y+side*cross;if(Mathf.Abs(from.y-endY)/run>.10f){reason="private grade above ten percent";return false;}
            int steps=Mathf.Max(2,Mathf.CeilToInt(run));
            for(int i=1;i<steps;i++)
            {
                float t=i/(float)steps;Vector3 point=Vector3.Lerp(from,entry,t)+right*side;point.y=Mathf.Lerp(from.y,endY,t);
                if(!deferBodyColliderCheck&&AccessCorridorOccupied(id,new Vector2(point.x,point.z),.15f,out string body)){reason="other protected building/parcel: "+body;return false;}
                if((1f-t)*run>2f)foreach(var reservation in NeonExactPoiLayout.ProposedReservations)if(reservation.Contains(new Vector2(point.x,point.z)))
                {reason="protected functional POI parcel";return false;}
                if(OpenWorldLandscape.BaseGroundSurfaceHeight(point.x,point.z)>point.y+.025f){reason="terrain enters private approach";return false;}
            }
        }
        p.entry=entry;p.roadGradient=surfaceGradient.magnitude;p.roadTangent=p.roadGradient>1e-6f?surfaceGradient/p.roadGradient:Vector3.zero;p.suppressCarAccess=false;
        r.entry=entry;r.ground=p.center.y;r.roadId=source;r.accessSurfaceGradient=surfaceGradient;r.accessChecked=true;r.accessRebound=true;r.accessSuppressed=false;r.accessMeshCertified=false;return true;
    }
    public static void CertifyPlotAccess(string id,string source)
    {var r=AuditPlot(id);r.accessMeshCertified=true;r.roadId=source;r.accessChecked=true;}
    public static void InvalidatePlotAccessCertifications()
    {if(!AuditForce||!ready)throw new InvalidOperationException("Prepared audit required");foreach(var r in records)if(r.plot!=null)r.accessMeshCertified=false;validPlotMouths.Clear();unchecked{PlotAccessMouthRevision++;}}
    public static void FinalizeAuditedPlotAccess()
    {if(!AuditForce||!ready)throw new InvalidOperationException("Prepared audit required");BuildVegetationAccessIndex();}
    // High-frequency read-only query. Never calls Ensure, loads resources,
    // replans buildings or allocates an all-record export for a grass point.
    public static bool VegetationOccupied(Vector2 point,float margin)
    {
        if(!ready||!Enabled)return false;margin=Mathf.Max(0,margin);
        int x0=Mathf.FloorToInt((point.x-margin)/100),x1=Mathf.FloorToInt((point.x+margin)/100),z0=Mathf.FloorToInt((point.y-margin)/100),z1=Mathf.FloorToInt((point.y+margin)/100);
        for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
        {
            var key=new Vector2Int(x,z);
            if(occupied.TryGetValue(key,out var bodies))foreach(var r in bodies)if(ContainsEnvelope(r,point,margin))return true;
            if(vegetationDriveways.TryGetValue(key,out var drives))foreach(var r in drives)
            {
                float t=Mathf.Clamp01(Vector2.Dot(point-r.driveStartXZ,r.driveDeltaXZ)*r.driveInvLengthSquared);if((point-r.driveStartXZ-r.driveDeltaXZ*t).sqrMagnitude<(margin+3f)*(margin+3f))return true;
            }
        }
        return false;
    }
    public static bool AccessCorridorOccupied(string ownPlotId,Vector2 point,float margin,out string buildingId)
    {
        buildingId=null;if(!ready)return false;margin=Mathf.Max(0,margin);
        for(int z=Mathf.FloorToInt((point.y-margin)/100);z<=Mathf.FloorToInt((point.y+margin)/100);z++)
        for(int x=Mathf.FloorToInt((point.x-margin)/100);x<=Mathf.FloorToInt((point.x+margin)/100);x++)
            if(occupied.TryGetValue(new Vector2Int(x,z),out var list))foreach(var r in list)
                if(r.id!=ownPlotId&&ContainsEnvelope(r,point,margin)){buildingId=r.id;return true;}
        return false;
    }
    static bool ContainsEnvelope(Record r,Vector2 p,float margin)
    {
        Vector2 d=p-r.envelopeCenter;return Mathf.Abs(Vector2.Dot(d,r.envelopeRight))<=r.envelopeSize.x*.5f+margin&&Mathf.Abs(Vector2.Dot(d,r.envelopeForward))<=r.envelopeSize.y*.5f+margin;
    }
    // First real native corridor in front of a facade. Clip in facade-local
    // coordinates, so an oblique road also limits the complete court width.
    public static bool TryFrontage(Vector2 face,Vector2 front,float halfWidth,float maximum,out float distance,out bool sidewalk)
    {
        distance=maximum;sidewalk=false;bool found=false;Vector2 tangent=new Vector2(-front.y,front.x);
        Vector2 end=face+front*maximum,side=tangent*halfWidth;
        var bounds=Rect.MinMaxRect(Mathf.Min(face.x,end.x)-Mathf.Abs(side.x)-.001f,Mathf.Min(face.y,end.y)-Mathf.Abs(side.y)-.001f,Mathf.Max(face.x,end.x)+Mathf.Abs(side.x)+.001f,Mathf.Max(face.y,end.y)+Mathf.Abs(side.y)+.001f);
        foreach(var s in PrivateSegments(bounds))
        {
            if(!s.Bounds.Overlaps(bounds))continue;
            var n0=s.Line.NormalsXZ[s.SourceSegmentIndex];var n1=s.Line.NormalsXZ[s.SourceSegmentIndex+1];float half=s.Width*.5f+s.SidewalkWidth;
            var quad=new[]{s.A-n0*half,s.B-n1*half,s.B+n1*half,s.A+n0*half};var local=new List<Vector2>();
            foreach(var p in quad)local.Add(new Vector2(Vector2.Dot(p-face,tangent),Vector2.Dot(p-face,front)));
            local=Clip2(local,p=>p.x+halfWidth);local=Clip2(local,p=>halfWidth-p.x);local=Clip2(local,p=>p.y);local=Clip2(local,p=>maximum-p.y);
            if(local.Count<2)continue;float d=float.PositiveInfinity;foreach(var p in local)d=Mathf.Min(d,p.y);
            if(d<.01f||d>=distance)continue;distance=d;sidewalk=s.SidewalkWidth>0;found=true;
        }
        return found;
    }
    static List<Vector2> Clip2(List<Vector2> input,Func<Vector2,float> signed)
    {
        var output=new List<Vector2>();if(input.Count==0)return output;Vector2 a=input[input.Count-1];float da=signed(a);
        foreach(var b in input){float db=signed(b);if((da>=0)!=(db>=0))output.Add(Vector2.LerpUnclamped(a,b,da/(da-db)));if(db>=0)output.Add(b);a=b;da=db;}return output;
    }
    // Preserve a closed axis-aligned decorative box by retaining the largest
    // clear slice within its original footprint. Fully road-occupied tiny
    // ornaments/paint have no legal fragment; omit that geometry explicitly.
    public static bool TrimPrivateDetail(ref Vector3 center,ref Vector3 size)
    {
        if(!Enabled)return true;var layout=NeonExactRoadLayout.Shared;
        bool Clear(Vector3 c,Vector3 s)=>layout.CorridorClear(new Vector2(c.x,c.z),new Vector2(s.x,s.z),0,.01f,out _);
        if(Clear(center,size))return true;
        Vector3 originalCenter=center,originalSize=size,bestCenter=center,bestSize=size;float bestArea=0;
        for(int side=0;side<4;side++)
        {
            void Slice(float keep,out Vector3 c,out Vector3 s)
            {
                c=originalCenter;s=originalSize;bool x=side<2;float span=x?originalSize.x:originalSize.z,shift=(1f-keep)*span*.5f*((side&1)==0?1:-1);
                if(x){s.x=span*keep;c.x+=shift;}else{s.z=span*keep;c.z+=shift;}
            }
            float blocked=1f;
            for(int step=1;step<=64;step++)
            {
                float keep=1f-step/64f;Slice(keep,out var c,out var s);
                if(s.x<.012f||s.z<.012f)break;
                if(!Clear(c,s)){blocked=keep;continue;}
                float clear=keep;
                for(int k=0;k<15;k++){float middle=(clear+blocked)*.5f;Slice(middle,out c,out s);if(Clear(c,s))clear=middle;else blocked=middle;}
                Slice(clear,out c,out s);float area=s.x*s.z;if(area>bestArea){bestArea=area;bestCenter=c;bestSize=s;}break;
            }
        }
        if(bestArea<=.0001f){PrivateDetailRoadOmissions++;return false;}
        center=bestCenter;size=bestSize;PrivateDetailTrims++;return true;
    }
    public static IReadOnlyList<Vector3[]> ClipPrivateGround(IReadOnlyList<Vector3> polygon)
    {
        var parts=new List<List<Vector3>>{new List<Vector3>(polygon)};
        float x0=float.PositiveInfinity,x1=float.NegativeInfinity,z0=float.PositiveInfinity,z1=float.NegativeInfinity;
        foreach(var p in polygon){x0=Mathf.Min(x0,p.x);x1=Mathf.Max(x1,p.x);z0=Mathf.Min(z0,p.z);z1=Mathf.Max(z1,p.z);}Rect bounds=Rect.MinMaxRect(x0-.001f,z0-.001f,x1+.001f,z1+.001f);
        foreach(var segment in PrivateSegments(bounds))
        {
            if(!segment.Bounds.Overlaps(bounds))continue;
            float half=segment.Width*.5f+segment.SidewalkWidth;var n0=segment.Line.NormalsXZ[segment.SourceSegmentIndex];var n1=segment.Line.NormalsXZ[segment.SourceSegmentIndex+1];
            var road=new[]{segment.A-n0*half,segment.B-n1*half,segment.B+n1*half,segment.A+n0*half};
            double area=0;for(int i=0;i<4;i++)area+=(double)road[i].x*road[(i+1)%4].y-(double)road[(i+1)%4].x*road[i].y;
            if(area<0)Array.Reverse(road);
            var outside=new List<List<Vector3>>();
            foreach(var part in parts)
            {
                var remaining=part;
                for(int edge=0;edge<4&&remaining.Count>=3;edge++)
                {
                    Vector2 a=road[edge],b=road[(edge+1)%4];
                    float Signed(Vector3 p)=>(b.x-a.x)*(p.z-a.y)-(b.y-a.y)*(p.x-a.x);
                    var fragment=Clip3(remaining,p=>-Signed(p));if(HasArea(fragment))outside.Add(fragment);
                    remaining=Clip3(remaining,Signed);
                }
            }
            parts=outside;if(parts.Count==0)break;
        }
        var result=new List<Vector3[]>();foreach(var part in parts)if(HasArea(part))result.Add(part.ToArray());return result;
    }
    static readonly Dictionary<Vector2Int,List<NeonExactRoadLayout.Segment>> privateRoadBuckets=new Dictionary<Vector2Int,List<NeonExactRoadLayout.Segment>>();
    static readonly Dictionary<(int,int,int,int),List<NeonExactRoadLayout.Segment>> privateBucketQueries=new Dictionary<(int,int,int,int),List<NeonExactRoadLayout.Segment>>();
    static IReadOnlyList<NeonExactRoadLayout.Segment> PrivateSegments(Rect bounds)
    {
        if(privateRoadBuckets.Count==0)foreach(var s in NeonExactRoadLayout.Shared.Segments)
        {
            var b=s.Bounds;for(int z=Mathf.FloorToInt(b.yMin/128);z<=Mathf.FloorToInt(b.yMax/128);z++)for(int x=Mathf.FloorToInt(b.xMin/128);x<=Mathf.FloorToInt(b.xMax/128);x++)
            {var key=new Vector2Int(x,z);if(!privateRoadBuckets.TryGetValue(key,out var list))privateRoadBuckets[key]=list=new List<NeonExactRoadLayout.Segment>();list.Add(s);}
        }
        int x0=Mathf.FloorToInt(bounds.xMin/128),x1=Mathf.FloorToInt(bounds.xMax/128),z0=Mathf.FloorToInt(bounds.yMin/128),z1=Mathf.FloorToInt(bounds.yMax/128);var tuple=(x0,x1,z0,z1);
        if(privateBucketQueries.TryGetValue(tuple,out var result))return result;
        result=new List<NeonExactRoadLayout.Segment>();var seen=new HashSet<NeonExactRoadLayout.Segment>();
        for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)if(privateRoadBuckets.TryGetValue(new Vector2Int(x,z),out var list))foreach(var s in list)if(seen.Add(s))result.Add(s);
        privateBucketQueries[tuple]=result;return result;
    }
    static bool HasArea(List<Vector3> p)
    {if(p.Count<3)return false;Vector3 area=Vector3.zero;for(int i=1;i+1<p.Count;i++)area+=Vector3.Cross(p[i]-p[0],p[i+1]-p[0]);return area.sqrMagnitude>1e-12f;}
    static List<Vector3> Clip3(List<Vector3> input,Func<Vector3,float> signed)
    {
        var output=new List<Vector3>();if(input.Count==0)return output;Vector3 a=input[input.Count-1];float da=signed(a);
        foreach(var b in input){float db=signed(b);if((da>=0)!=(db>=0))output.Add(Vector3.LerpUnclamped(a,b,da/(da-db)));if(db>=0)output.Add(b);a=b;da=db;}return output;
    }
    static void Reserve(Record r)
    {
        Rect b=r.envelopeBounds;
        for(int z=Mathf.FloorToInt(b.yMin/100);z<=Mathf.FloorToInt(b.yMax/100);z++)for(int x=Mathf.FloorToInt(b.xMin/100);x<=Mathf.FloorToInt(b.xMax/100);x++)
        {var key=new Vector2Int(x,z);if(!occupied.TryGetValue(key,out var list))occupied[key]=list=new List<Record>();list.Add(r);}
    }
    static IEnumerable<Record> Nearby(Rect b,float margin)
    {
        var seen=new HashSet<Record>();
        for(int z=Mathf.FloorToInt((b.yMin-margin)/100);z<=Mathf.FloorToInt((b.yMax+margin)/100);z++)for(int x=Mathf.FloorToInt((b.xMin-margin)/100);x<=Mathf.FloorToInt((b.xMax+margin)/100);x++)
            if(occupied.TryGetValue(new Vector2Int(x,z),out var list))foreach(var r in list)if(seen.Add(r))yield return r;
    }
    static bool OverlapsRect(Record r,Rect rect,float margin)=>PolygonsOverlap(Footprint(r,margin),new[]{new Vector2(rect.xMin,rect.yMin),new Vector2(rect.xMax,rect.yMin),new Vector2(rect.xMax,rect.yMax),new Vector2(rect.xMin,rect.yMax)});
    public static bool PolygonsOverlap(Vector2[] a,Vector2[] b)
    {
        foreach(var polygon in new[]{a,b})for(int i=0;i<polygon.Length;i++)
        {
            var d=polygon[(i+1)%polygon.Length]-polygon[i];if(d.sqrMagnitude<.0000001f)continue;Vector2 axis=new Vector2(-d.y,d.x);
            float amin=float.PositiveInfinity,amax=float.NegativeInfinity,bmin=float.PositiveInfinity,bmax=float.NegativeInfinity;
            foreach(var p in a){float v=Vector2.Dot(p,axis);amin=Mathf.Min(amin,v);amax=Mathf.Max(amax,v);}
            foreach(var p in b){float v=Vector2.Dot(p,axis);bmin=Mathf.Min(bmin,v);bmax=Mathf.Max(bmax,v);}
            if(amax<=bmin+.00001f || bmax<=amin+.00001f)return false;
        }
        return true;
    }
    static bool SegmentHits(Record r,Vector2 a,Vector2 b,float margin)
    {
        Vector2 right=Right(r.yaw),forward=Forward(r.yaw),half=r.envelopeSize*.5f+Vector2.one*margin;
        Vector2 la=new Vector2(Vector2.Dot(a-r.envelopeCenter,right),Vector2.Dot(a-r.envelopeCenter,forward));
        Vector2 lb=new Vector2(Vector2.Dot(b-r.envelopeCenter,right),Vector2.Dot(b-r.envelopeCenter,forward)),d=lb-la;
        float low=0,high=1;
        for(int i=0;i<2;i++)
        {
            float p=i==0?la.x:la.y,delta=i==0?d.x:d.y,h=i==0?half.x:half.y;
            if(Mathf.Abs(delta)<.000001f){if(p<-h||p>h)return false;continue;}
            float from=(-h-p)/delta,to=(h-p)/delta;if(from>to){float swap=from;from=to;to=swap;}low=Mathf.Max(low,from);high=Mathf.Min(high,to);if(low>high)return false;
        }
        return true;
    }
}
