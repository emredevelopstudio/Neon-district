using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// Complete geometry-reviewed placement cache. A player restores data; it
// never reads the old ExpansionPlan or performs a new parcel/template search.
// This cache proves the recorded static geometry only, not vehicle or FPS QA.
public sealed partial class NeonMapUrbanLayout
{
    public const int ReviewedBakeFormat=2;
    public const string ReviewedBakeResource="NeonMap/UrbanLayout";
    public const string ReviewedBakeAsset="Assets/Resources/NeonMap/UrbanLayout.json";
#if UNITY_EDITOR
    public static bool ForceFreshOfflinePreparation;
#endif
    public bool RestoredFromReviewedBake {get;private set;}
    public bool RestoredFromUnreviewedEditorSnapshot {get;private set;}
    public double RestoreMilliseconds {get;private set;}
    public string ReviewedBakePayloadSha256 {get;private set;}
    [Serializable] public sealed class BakeSourcePin
    {public string path,sha256;}
    [Serializable] public sealed class BakePolygon
    {public Vector2[] points;public int[] exactFloatBits;}
    [Serializable] public sealed class BakeParcel
    {
        public string id;public int mapCell,sourceIndex;public Rect originalMapRect;
        public double urbanArea;public string exactUrbanAreaBits;
        public List<BakePolygon> parts=new List<BakePolygon>();
        public List<string> exclusions=new List<string>();
    }
    [Serializable] public sealed class BakeBuilding
    {
        public string id,parcelId,sourceAssetId,unplacedReason,districtProfile;
        public Vector2 center,size,front;
        public float yaw,height,uniformScale,footprintMargin;
        public int chunkX,chunkZ,paletteSeed;
        public bool placed,externalModel;
        public NeonCityBuildings.BuildingSite sourceStyle;
        // BuildingSite keeps its original identity fields NonSerialized in the
        // legacy API. Preserve them explicitly in this complete cache.
        public string sourceStyleId;
        public Vector2 sourceStyleCenter,sourceStyleFront,sourceStyleSize;
        public int[] exactFloatBits;
    }
    [Serializable] public sealed class BakePayload
    {
        public string mapSha256,geometrySha256,buildingSha256,externalBankSha256,externalSourceManifestHash;
        public int nativeLines,urbanFills,rawBlockCount,usableParcels,excludedParcels,fragmentCount,paletteSize;
        public double rawBlockArea,urbanClippedArea,buildableArea;
        public string[] exactDoubleBits;
        public List<BakeParcel> parcels=new List<BakeParcel>();
        public List<BakeBuilding> buildings=new List<BakeBuilding>();
    }
    [Serializable] public sealed class BakeDocument
    {
        public int format=ReviewedBakeFormat,policyVersion=PolicyVersion;
        public string utc,sourceInputsSha256,payloadSha256,payloadJson,producerPinsSha256;
        public string parcelAuditSha256,actualMeshAuditSha256;
        public bool sourceAndParcelReviewed,actualMeshColliderReviewed;
        public bool vehicleDrivePassed=false,fpsMeasured=false,productionApproval=false;
        public int reviewedBodyColliders,reviewedUnsupportedColliders;
        public long reviewedObstructionPairs;
        public List<BakeSourcePin> producerPins=new List<BakeSourcePin>();
    }
    public BakePayload CaptureCompletePlacementData()
    {
        var data=new BakePayload{mapSha256=MapSha256,geometrySha256=GeometrySha256,buildingSha256=BuildingSha256,
            externalBankSha256=ExternalBankSha256,externalSourceManifestHash=ExternalSourceManifestHash,
            nativeLines=NativeLines,urbanFills=UrbanFills,rawBlockCount=RawBlockCount,usableParcels=UsableParcels,
            excludedParcels=ExcludedParcels,fragmentCount=FragmentCount,paletteSize=PaletteSize,
            rawBlockArea=RawBlockArea,urbanClippedArea=UrbanClippedArea,buildableArea=BuildableArea,exactDoubleBits=new[]{DoubleBits(RawBlockArea),DoubleBits(UrbanClippedArea),DoubleBits(BuildableArea)}};
        foreach(var p in parcels)
        {
            var saved=new BakeParcel{id=p.Id,mapCell=p.MapCell,sourceIndex=p.SourceIndex,originalMapRect=p.OriginalMapRect,urbanArea=p.UrbanArea,exactUrbanAreaBits=DoubleBits(p.UrbanArea)};
            foreach(var part in p.BuildableParts)saved.parts.Add(new BakePolygon{points=(Vector2[])part.Clone(),exactFloatBits=PolygonFloatBits(part)});
            foreach(string name in p.ExclusionSources)saved.exclusions.Add(name);data.parcels.Add(saved);
        }
        foreach(var b in buildings)data.buildings.Add(new BakeBuilding{id=b.Id,parcelId=b.ParcelId,sourceAssetId=b.SourceAssetId,
            unplacedReason=b.UnplacedReason,districtProfile=b.DistrictProfile,center=b.Center,size=b.Size,front=b.Front,
            yaw=b.Yaw,height=b.Height,uniformScale=b.UniformScale,footprintMargin=b.FootprintMargin,
            chunkX=b.ChunkX,chunkZ=b.ChunkZ,paletteSeed=b.PaletteSeed,placed=b.Placed,externalModel=b.ExternalModel,
            sourceStyle=b.SourceStyle,sourceStyleId=b.SourceStyle.sourceId,sourceStyleCenter=b.SourceStyle.styleCenter,
            sourceStyleFront=b.SourceStyle.styleFront,sourceStyleSize=b.SourceStyle.styleSize,exactFloatBits=BuildingFloatBits(b)});
        return data;
    }
    // Only exact source data and actual palette/terrain/profile headers are
    // read here. No old ForCell, GetSites, building planning or mesh generation.
    public static string ReviewedBakeSourceInputsSha256(bool includeExternalPalette=true)
    {
        NeonExactRoadProfiles.PrepareAcceptedBake();var native=NeonExactRoadLayout.Shared;
        var text=new StringBuilder("urban-reviewed-bake|").Append(ReviewedBakeFormat).Append('|').Append(PolicyVersion)
            .Append('|').Append(MaximumBuildingsPerMapRect).Append('|').Append(native.SourceMapSha256)
            .Append('|').Append(native.SourceParserSha256).Append('|').Append(NeonExactRoadProfiles.CurrentProfileHash)
            .Append('|').Append(NeonExactMapTerrain.SourceGeometryHash).Append('|').Append(NeonExactPoiLayout.Revision);
        if(NeonReferenceWorldRevision.Enabled){var definition=Resources.Load<TextAsset>("NeonReferenceWorld/Definition");if(definition==null)throw new InvalidOperationException("Reference definition missing");text.Append("|reference-definition|").Append(BakeSha256(definition.text));}
        void F(float value)=>text.Append('|').Append(NeonExactRoadLayout.Bits(value));
        foreach(var s in native.Segments)
        {
            text.Append('|').Append(s.Line.Id).Append('|').Append(s.SourceSegmentIndex);
            F(s.A.x);F(s.A.y);F(s.B.x);F(s.B.y);F(s.Width);F(s.SidewalkWidth);
            F(s.NativeNormalA.x);F(s.NativeNormalA.y);F(s.NativeNormalB.x);F(s.NativeNormalB.y);
        }
        foreach(var rect in NeonExactPoiLayout.ProposedReservations){F(rect.x);F(rect.y);F(rect.width);F(rect.height);}
        if(NeonReferenceWorldRevision.Enabled)foreach(var reservation in NeonReferenceWorldReservations.Additional){text.Append('|').Append(reservation.Id);var rect=reservation.Bounds;F(rect.x);F(rect.y);F(rect.width);F(rect.height);}
        foreach(var corridor in NeonMapRoadReferences.VisibleCorridors)
        {text.Append('|').Append(corridor.Id);foreach(var p in corridor.PolygonXZ){F(p.x);F(p.y);}F(corridor.MinY);F(corridor.MaxY);}
        if(!includeExternalPalette)return BakeSha256(text.ToString());
        var bank=NeonMapExternalBuildingBank.Load();if(bank==null)throw new InvalidOperationException("Real external building bank required before urban cache validation");
        text.Append('|').Append(bank.BakeHash).Append('|').Append(bank.SourceManifestHash);
        foreach(var entry in bank.Entries)
        {
            text.Append('|').Append(entry.Id).Append('|').Append(entry.SourceSha256).Append('|').Append(entry.GeometrySha256).Append('|').Append(entry.License);
            F(entry.Size.x);F(entry.Size.y);F(entry.Size.z);F(entry.BoundsCenter.x);F(entry.BoundsCenter.y);F(entry.BoundsCenter.z);F(entry.Front.x);F(entry.Front.y);F(entry.Front.z);
            foreach(string hash in entry.LodMeshHashes)text.Append('|').Append(hash);foreach(int count in entry.LodTriangles)text.Append('|').Append(count);
        }
        return BakeSha256(text.ToString());
    }
    public static string BakeSha256(string text)
    {using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text??string.Empty))).Replace("-","").ToLowerInvariant();}
    public static string BakeProducerPinsSha256(IReadOnlyList<BakeSourcePin> pins)
    {
        var text=new StringBuilder();string prior=null;
        if(pins==null||pins.Count==0)throw new InvalidOperationException("Urban producer source pins are missing");
        foreach(var pin in pins)
        {
            if(pin==null||string.IsNullOrEmpty(pin.path)||!BakeHashValid(pin.sha256)||(prior!=null&&StringComparer.Ordinal.Compare(prior,pin.path)>=0))
                throw new InvalidOperationException("Urban producer pins must be complete and ordinally sorted without duplicates");
            prior=pin.path;text.Append(pin.path).Append('|').Append(pin.sha256).Append('\n');
        }
        return BakeSha256(text.ToString());
    }
    public static BakeDocument ValidateReviewedBakeDocument(string json)
    {
        var doc=JsonUtility.FromJson<BakeDocument>(json);
        if(doc==null||doc.format!=ReviewedBakeFormat||doc.policyVersion!=PolicyVersion||!doc.sourceAndParcelReviewed||!doc.actualMeshColliderReviewed
            ||doc.reviewedUnsupportedColliders!=0||doc.reviewedObstructionPairs!=0||doc.reviewedBodyColliders<=0
            ||!BakeHashValid(doc.parcelAuditSha256)||!BakeHashValid(doc.actualMeshAuditSha256))
            throw new InvalidOperationException("Urban placement cache has no complete matching static mesh/collider review");
        if(doc.payloadSha256!=BakeSha256(doc.payloadJson))throw new InvalidOperationException("Urban placement payload checksum differs");
        if(doc.producerPinsSha256!=BakeProducerPinsSha256(doc.producerPins))throw new InvalidOperationException("Urban producer-pin checksum differs");
        if(doc.sourceInputsSha256!=ReviewedBakeSourceInputsSha256())throw new InvalidOperationException("Urban placement cache is stale for the actual map, native ROW, references, POIs, profile, terrain or external palette");
        return doc;
    }
    static bool BakeHashValid(string value)
    {if(value==null||value.Length!=64)return false;foreach(char c in value)if(!((c>='0'&&c<='9')||(c>='a'&&c<='f')))return false;return true;}
    static bool TryRestoreReviewedBake(out NeonMapUrbanLayout restored,out string reason)
    {
        restored=null;reason=null;
#if UNITY_EDITOR
        if(ForceFreshOfflinePreparation){reason="explicit fresh offline preparation requested";return false;}
#endif
        var asset=Resources.Load<TextAsset>(ReviewedBakeResource);
        if(asset==null){reason="No geometry-reviewed urban placement cache at "+ReviewedBakeResource;return false;}
        try{restored=RestoreReviewedBakeJson(asset.text);return true;}
        catch(Exception error){reason=error.Message;return false;}
    }
    public static NeonMapUrbanLayout RestoreReviewedBakeJson(string json)
    {
        var watch=System.Diagnostics.Stopwatch.StartNew();var doc=ValidateReviewedBakeDocument(json);
        var data=JsonUtility.FromJson<BakePayload>(doc.payloadJson);
        var result=new NeonMapUrbanLayout(data,doc.reviewedBodyColliders,doc.payloadSha256,NeonMasterPlan.Load(),true);result.RestoreMilliseconds=watch.Elapsed.TotalMilliseconds;return result;
    }
    NeonMapUrbanLayout(BakePayload data,int expectedBodyColliders,string payloadHash,NeonMasterPlan plan,bool reviewed)
    {
        if(data==null||data.parcels==null||data.buildings==null||!BakeHashValid(data.geometrySha256)||!BakeHashValid(data.buildingSha256)
            ||data.mapSha256!=NeonExactRoadLayout.Shared.SourceMapSha256||data.nativeLines!=NeonExactRoadLayout.Shared.Lines.Count)
            throw new InvalidOperationException("Urban cached source/counts are invalid");
        MapSha256=data.mapSha256;NativeLines=data.nativeLines;UrbanFills=data.urbanFills;RawBlockCount=data.rawBlockCount;
        UsableParcels=data.usableParcels;ExcludedParcels=data.excludedParcels;FragmentCount=data.fragmentCount;
        if(data.exactDoubleBits==null||data.exactDoubleBits.Length!=3)throw new InvalidOperationException("Exact urban double payload bits missing");
        RawBlockArea=FromDoubleBits(data.exactDoubleBits[0]);UrbanClippedArea=FromDoubleBits(data.exactDoubleBits[1]);BuildableArea=FromDoubleBits(data.exactDoubleBits[2]);
        PaletteSize=data.paletteSize;BuildingSha256=data.buildingSha256;ExternalBankSha256=data.externalBankSha256;ExternalSourceManifestHash=data.externalSourceManifestHash;
        var bank=NeonMapExternalBuildingBank.Load();
        if(bank==null||bank.BakeHash!=ExternalBankSha256||bank.SourceManifestHash!=ExternalSourceManifestHash)throw new InvalidOperationException("Urban cached real asset bank differs");
        foreach(var entry in bank.Entries)externalEntries.Add(entry.Id,entry);
        int sourceCount=0;foreach(var row in plan.Blocks)sourceCount+=row.Count;
        if(sourceCount!=RawBlockCount||data.parcels.Count!=RawBlockCount)throw new InvalidOperationException("Urban cache must record every source map block, including excluded/open land");
        var result=new List<Parcel>();int fragments=0,usable=0;
        foreach(var saved in data.parcels)
        {
            if(saved.mapCell<0||saved.mapCell>=plan.Blocks.Length||saved.sourceIndex<0||saved.sourceIndex>=plan.Blocks[saved.mapCell].Count||saved.parts==null||saved.exclusions==null)
                throw new InvalidOperationException("Urban cached parcel source is invalid: "+saved.id);
            var raw=new Raw(saved.mapCell,saved.sourceIndex,plan.Blocks[saved.mapCell][saved.sourceIndex]);
            if(raw.Id!=saved.id||raw.Block.rect!=saved.originalMapRect)throw new InvalidOperationException("Urban cached map rectangle differs: "+saved.id);
            var parts=new List<List<P>>();foreach(var part in saved.parts)
            {
                if(part?.points==null||part.points.Length<3)throw new InvalidOperationException("Urban cached fragment is incomplete");
                // Keep float vertex order exactly. Re-cleaning/simplifying a
                // stored polygon could alter its reviewed coordinate digest.
                if(part.exactFloatBits==null||part.exactFloatBits.Length!=part.points.Length*2)throw new InvalidOperationException("Exact urban polygon bits missing");
                var points=new List<P>();for(int i=0;i<part.points.Length;i++){float x=FromFloatBits(part.exactFloatBits[i*2]),y=FromFloatBits(part.exactFloatBits[i*2+1]);if(!Finite(x)||!Finite(y))throw new InvalidOperationException("Non-finite urban cache coordinate");points.Add(new P(x,y));}parts.Add(points);
            }
            var parcel=new Parcel(raw,parts,FromDoubleBits(saved.exactUrbanAreaBits),new HashSet<string>(saved.exclusions,StringComparer.Ordinal),plan);
            result.Add(parcel);byId.Add(parcel.Id,parcel);fragments+=parts.Count;if(parts.Count>0)usable++;
            var key=new Vector2Int(parcel.ChunkX,parcel.ChunkZ);if(!byCell.TryGetValue(key,out var list))byCell.Add(key,list=new List<Parcel>());list.Add(parcel);
        }
        result.Sort((a,b)=>a.MapCell!=b.MapCell?a.MapCell.CompareTo(b.MapCell):a.SourceIndex.CompareTo(b.SourceIndex));foreach(var list in byCell.Values)list.Sort((a,b)=>string.CompareOrdinal(a.Id,b.Id));parcels=result.AsReadOnly();
        GeometrySha256=GeometryHash(result);
        if(GeometrySha256!=data.geometrySha256||fragments!=FragmentCount||usable!=UsableParcels||RawBlockCount-usable!=ExcludedParcels)
            throw new InvalidOperationException("Restored urban parcel geometry/counts differ from reviewed data");
        int placed=0;var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var saved in data.buildings)
        {
            if(saved==null||!ids.Add(saved.id)||!byId.TryGetValue(saved.parcelId,out var parcel)||saved.chunkX!=parcel.ChunkX||saved.chunkZ!=parcel.ChunkZ)
                throw new InvalidOperationException("Urban cached building identity/parcel is invalid");
            RestoreBuildingFloatBits(saved);
            var style=saved.sourceStyle;style.sourceId=saved.sourceStyleId;style.styleCenter=saved.sourceStyleCenter;style.styleFront=saved.sourceStyleFront;style.styleSize=saved.sourceStyleSize;
            var b=new Building{Id=saved.id,ParcelId=saved.parcelId,SourceAssetId=saved.sourceAssetId,UnplacedReason=saved.unplacedReason,DistrictProfile=saved.districtProfile,
                Center=saved.center,Size=saved.size,Front=saved.front,Yaw=saved.yaw,Height=saved.height,UniformScale=saved.uniformScale,FootprintMargin=saved.footprintMargin,
                ChunkX=saved.chunkX,ChunkZ=saved.chunkZ,PaletteSeed=saved.paletteSeed,Placed=saved.placed,ExternalModel=saved.externalModel,SourceStyle=style};
            if(b.Placed)
            {
                if(!Finite(b.Center.x)||!Finite(b.Center.y)||!Finite(b.Yaw)||!Finite(b.Size.x)||!Finite(b.Size.y)||!Finite(b.Height)||b.Size.x<=0||b.Size.y<=0||b.Height<=0||b.UniformScale<.899f||b.UniformScale>1.001f||b.FootprintMargin<0
                    ||(b.ExternalModel&&!externalEntries.ContainsKey(b.SourceAssetId))||(!b.ExternalModel&&string.IsNullOrEmpty(style.sourceId)))
                    throw new InvalidOperationException("Urban cached building pose or source style is invalid: "+b.Id);
                if(!parcel.Playable||!parcel.StreamsChunk)throw new InvalidOperationException("Cached urban building is outside playable streamed land: "+b.Id);
                IndexBuilding(b);placed++;
            }
            buildings.Add(b);
        }
        if(placed!=expectedBodyColliders)throw new InvalidOperationException("Restored urban building count differs from actual reviewed colliders");
        RestoredFromReviewedBake=reviewed;RestoredFromUnreviewedEditorSnapshot=!reviewed;ReviewedBakePayloadSha256=reviewed?payloadHash:null;
    }
    static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
    static string DoubleBits(double value)=>BitConverter.ToInt64(BitConverter.GetBytes(value),0).ToString("x16",System.Globalization.CultureInfo.InvariantCulture);
    static double FromDoubleBits(string value)=>BitConverter.ToDouble(BitConverter.GetBytes(unchecked((long)ulong.Parse(value,System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture))),0);
    static float FromFloatBits(int bits)=>BitConverter.ToSingle(BitConverter.GetBytes(bits),0);
    static int[] PolygonFloatBits(Vector2[] points)
    {var bits=new int[points.Length*2];for(int i=0;i<points.Length;i++){bits[i*2]=NeonExactRoadLayout.Bits(points[i].x);bits[i*2+1]=NeonExactRoadLayout.Bits(points[i].y);}return bits;}
    static int[] BuildingFloatBits(Building b)
    {
        var s=b.SourceStyle;var values=new[]{b.Center.x,b.Center.y,b.Size.x,b.Size.y,b.Front.x,b.Front.y,b.Yaw,b.Height,b.UniformScale,b.FootprintMargin,
            s.center.x,s.center.y,s.width,s.depth,s.height,s.front.x,s.front.y,s.styleCenter.x,s.styleCenter.y,s.styleFront.x,s.styleFront.y,s.styleSize.x,s.styleSize.y};
        var bits=new int[values.Length];for(int i=0;i<bits.Length;i++)bits[i]=NeonExactRoadLayout.Bits(values[i]);return bits;
    }
    static void RestoreBuildingFloatBits(BakeBuilding b)
    {
        var bits=b.exactFloatBits;if(bits==null||bits.Length!=23)throw new InvalidOperationException("Exact urban building/style float bits missing");
        float F(int i)=>FromFloatBits(bits[i]);b.center=new Vector2(F(0),F(1));b.size=new Vector2(F(2),F(3));b.front=new Vector2(F(4),F(5));b.yaw=F(6);b.height=F(7);b.uniformScale=F(8);b.footprintMargin=F(9);
        var s=b.sourceStyle;s.center=new Vector2(F(10),F(11));s.width=F(12);s.depth=F(13);s.height=F(14);s.front=new Vector2(F(15),F(16));b.sourceStyle=s;
        b.sourceStyleCenter=new Vector2(F(17),F(18));b.sourceStyleFront=new Vector2(F(19),F(20));b.sourceStyleSize=new Vector2(F(21),F(22));
    }
    // Compare every field, not JSON whitespace or null-string formatting.
    // Floats/doubles use authoritative exact bit arrays, without tolerances.
    public static List<string> CompareCompletePlacementData(BakePayload a,BakePayload b)
    {
        var differences=new List<string>();
        void S(string path,string x,string y){if(!string.Equals(x??string.Empty,y??string.Empty,StringComparison.Ordinal))differences.Add(path+": '"+x+"' != '"+y+"'");}
        void I(string path,long x,long y){if(x!=y)differences.Add(path+": "+x+" != "+y);}
        void F(string path,float x,float y)=>I(path+" FloatBits",NeonExactRoadLayout.Bits(x),NeonExactRoadLayout.Bits(y));
        void V(string path,Vector2 x,Vector2 y){F(path+".x",x.x,y.x);F(path+".y",x.y,y.y);}
        void Bits(string path,int[] x,int[] y)
        {I(path+".Length",x?.Length??-1,y?.Length??-1);if(x!=null&&y!=null)for(int i=0;i<Math.Min(x.Length,y.Length);i++)I(path+"["+i+"]",x[i],y[i]);}
        S("mapSha256",a.mapSha256,b.mapSha256);S("geometrySha256",a.geometrySha256,b.geometrySha256);S("buildingSha256",a.buildingSha256,b.buildingSha256);S("externalBankSha256",a.externalBankSha256,b.externalBankSha256);S("externalSourceManifestHash",a.externalSourceManifestHash,b.externalSourceManifestHash);
        I("nativeLines",a.nativeLines,b.nativeLines);I("urbanFills",a.urbanFills,b.urbanFills);I("rawBlockCount",a.rawBlockCount,b.rawBlockCount);I("usableParcels",a.usableParcels,b.usableParcels);I("excludedParcels",a.excludedParcels,b.excludedParcels);I("fragmentCount",a.fragmentCount,b.fragmentCount);I("paletteSize",a.paletteSize,b.paletteSize);
        for(int i=0;i<3;i++)S("exactDoubleBits["+i+"]",a.exactDoubleBits[i],b.exactDoubleBits[i]);
        I("parcels.Count",a.parcels.Count,b.parcels.Count);
        for(int i=0;i<Math.Min(a.parcels.Count,b.parcels.Count);i++)
        {
            var x=a.parcels[i];var y=b.parcels[i];string path="parcel["+x.id+"]";S(path+".id",x.id,y.id);I(path+".mapCell",x.mapCell,y.mapCell);I(path+".sourceIndex",x.sourceIndex,y.sourceIndex);
            F(path+".rect.x",x.originalMapRect.x,y.originalMapRect.x);F(path+".rect.y",x.originalMapRect.y,y.originalMapRect.y);F(path+".rect.width",x.originalMapRect.width,y.originalMapRect.width);F(path+".rect.height",x.originalMapRect.height,y.originalMapRect.height);S(path+".urbanAreaBits",x.exactUrbanAreaBits,y.exactUrbanAreaBits);
            I(path+".parts.Count",x.parts.Count,y.parts.Count);for(int p=0;p<Math.Min(x.parts.Count,y.parts.Count);p++)Bits(path+".part["+p+"]",x.parts[p].exactFloatBits,y.parts[p].exactFloatBits);
            I(path+".exclusions.Count",x.exclusions.Count,y.exclusions.Count);for(int p=0;p<Math.Min(x.exclusions.Count,y.exclusions.Count);p++)S(path+".exclusions["+p+"]",x.exclusions[p],y.exclusions[p]);
        }
        I("buildings.Count",a.buildings.Count,b.buildings.Count);
        for(int i=0;i<Math.Min(a.buildings.Count,b.buildings.Count);i++)
        {
            var x=a.buildings[i];var y=b.buildings[i];string path="building["+x.id+"]";S(path+".id",x.id,y.id);S(path+".parcelId",x.parcelId,y.parcelId);S(path+".sourceAssetId",x.sourceAssetId,y.sourceAssetId);S(path+".unplacedReason",x.unplacedReason,y.unplacedReason);S(path+".districtProfile",x.districtProfile,y.districtProfile);
            I(path+".chunkX",x.chunkX,y.chunkX);I(path+".chunkZ",x.chunkZ,y.chunkZ);I(path+".paletteSeed",x.paletteSeed,y.paletteSeed);I(path+".placed",x.placed?1:0,y.placed?1:0);I(path+".externalModel",x.externalModel?1:0,y.externalModel?1:0);
            Bits(path+".floatBits",x.exactFloatBits,y.exactFloatBits);I(path+".sourceStyle.kind",(int)x.sourceStyle.kind,(int)y.sourceStyle.kind);I(path+".sourceStyle.districtFrontage",x.sourceStyle.districtFrontage?1:0,y.sourceStyle.districtFrontage?1:0);S(path+".sourceStyleId",x.sourceStyleId,y.sourceStyleId);
        }
        return differences;
    }
#if UNITY_EDITOR
    const string PreparedEditorSnapshot="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Urban-Offline-Input.UNREVIEWED.json";
    [Serializable] sealed class EditorInputSnapshot
    {
        public int format=ReviewedBakeFormat;public string utc,sourceInputsSha256,payloadJson,payloadSha256,preparationPinsSha256;
        public bool geometryReviewed=false,productionApproval=false;
        public List<BakeSourcePin> preparationPins=new List<BakeSourcePin>();
    }
    void PreservePreparedEditorInput()
    {
        var payload=JsonUtility.ToJson(CaptureCompletePlacementData(),false);
        var input=new EditorInputSnapshot{utc=DateTime.UtcNow.ToString("o"),sourceInputsSha256=ReviewedBakeSourceInputsSha256(),payloadJson=payload,payloadSha256=BakeSha256(payload),preparationPins=PreparationSourcePins()};
        input.preparationPinsSha256=BakeProducerPinsSha256(input.preparationPins);
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PreparedEditorSnapshot));
        if(System.IO.File.Exists(PreparedEditorSnapshot))
        {
            string backup=PreparedEditorSnapshot+"."+DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff")+".previous";
            System.IO.File.Copy(PreparedEditorSnapshot,backup,false);
        }
        System.IO.File.WriteAllText(PreparedEditorSnapshot,JsonUtility.ToJson(input,false),new UTF8Encoding(false));
        Debug.Log("URBAN COMPLETE INPUT PRESERVED outside Resources: "+PreparedEditorSnapshot+"; UNREVIEWED, no player activation");
    }
    static List<BakeSourcePin> PreparationSourcePins()
    {
        var pins=new List<BakeSourcePin>();string directory=System.IO.Path.Combine(Application.dataPath,"Scripts/OpenWorld");
        foreach(string path in System.IO.Directory.GetFiles(directory,"*.cs",System.IO.SearchOption.TopDirectoryOnly))
        {
            string file=System.IO.Path.GetFileName(path);
            bool relevant=file=="NeonMapUrbanLayout.cs"||file=="NeonMapUrbanLayout.Buildings.cs"||file.StartsWith("NeonCity40Architecture",StringComparison.Ordinal)
                ||file=="NeonCityBuildings.cs"||file.StartsWith("NeonWorldExpansionPlan",StringComparison.Ordinal)||file.StartsWith("OpenWorldLandscape",StringComparison.Ordinal)
                ||file=="NeonMasterPlan.cs"||file=="NeonExactRoadLayout.cs"||file=="NeonMapRoadReferences.cs"||file=="NeonExactPoiLayout.cs"||file=="NeonExactMapTerrain.cs"
                ||file=="NeonMapRebuildMode.cs"||file=="NeonMapExternalBuildingBank.cs"||file=="NeonWorldBounds.cs"||file=="NeonMapBuildingPhysicalEnvelope.cs"
                ||NeonReferenceWorldRevision.Enabled&&(file=="NeonReferenceWorldReservations.cs"||file=="NeonMapDestinationAccess.cs"||file=="NeonDestinations.cs"||file.StartsWith("NeonDestinations.",StringComparison.Ordinal));
            if(!relevant)continue;using(var sha=SHA256.Create())pins.Add(new BakeSourcePin{path="Assets/Scripts/OpenWorld/"+file,sha256=BitConverter.ToString(sha.ComputeHash(System.IO.File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant()});
        }
        pins.Sort((a,b)=>StringComparer.Ordinal.Compare(a.path,b.path));return pins;
    }
    static bool TryRestorePreparedEditorInput(out NeonMapUrbanLayout restored,out string reason)
    {
        restored=null;reason=null;
        if(!NeonExactRoadWorld.AuditForce||ForceFreshOfflinePreparation||!System.IO.File.Exists(PreparedEditorSnapshot))return false;
        try
        {
            var input=JsonUtility.FromJson<EditorInputSnapshot>(System.IO.File.ReadAllText(PreparedEditorSnapshot));
            if(input==null||input.format!=ReviewedBakeFormat||input.geometryReviewed||input.productionApproval||input.payloadSha256!=BakeSha256(input.payloadJson)
                ||input.sourceInputsSha256!=ReviewedBakeSourceInputsSha256()||input.preparationPinsSha256!=BakeProducerPinsSha256(input.preparationPins)||input.preparationPinsSha256!=BakeProducerPinsSha256(PreparationSourcePins()))
                throw new InvalidOperationException("Unreviewed preparation snapshot does not match current exact inputs/producer");
            var payload=JsonUtility.FromJson<BakePayload>(input.payloadJson);int placed=0;foreach(var b in payload.buildings)if(b.placed)placed++;
            restored=new NeonMapUrbanLayout(payload,placed,input.payloadSha256,NeonMasterPlan.Load(),false);
            var differences=CompareCompletePlacementData(payload,restored.CaptureCompletePlacementData());
            if(differences.Count!=0)throw new InvalidOperationException("Unreviewed snapshot exact field restore differs: "+differences[0]);
            Debug.Log("URBAN EDITOR INPUT RESTORED UNREVIEWED: "+placed+" bodies; fresh actual mesh/collider audit still mandatory");return true;
        }
        catch(Exception error){restored=null;reason=error.Message;return false;}
    }
#endif
}
