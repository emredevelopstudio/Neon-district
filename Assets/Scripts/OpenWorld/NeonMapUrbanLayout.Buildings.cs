using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

public sealed partial class NeonMapUrbanLayout
{
    public static int MaximumBuildingsPerMapRect=>NeonReferenceWorldRevision.Enabled?6:2;
    public const float ExternalBuildingMargin=1f;
    public sealed class Building
    {
        public string Id,ParcelId,SourceAssetId,UnplacedReason,DistrictProfile;
        public Vector2 Center,Size,Front;
        public float Yaw,Height,UniformScale=1,FootprintMargin=ExternalBuildingMargin;
        public int ChunkX,ChunkZ,PaletteSeed;
        public bool Placed,ExternalModel;
        public NeonCityBuildings.BuildingSite SourceStyle;
    }
    sealed class Template
    {public string Id;public Vector3 Size;public float Margin;public NeonCityBuildings.BuildingSite Style;public int Seed;public bool External;public string[] Profiles;public int Maximum;public float Spacing;}
    readonly Dictionary<string,List<Vector2>> modernModelPositions=new Dictionary<string,List<Vector2>>(StringComparer.Ordinal);
    readonly List<Building> buildings=new List<Building>();
    readonly Dictionary<Vector2Int,List<Building>> buildingsByCell=new Dictionary<Vector2Int,List<Building>>();
    readonly Dictionary<Vector2Int,List<Building>> buildingBins=new Dictionary<Vector2Int,List<Building>>();
    readonly Dictionary<string,NeonMapExternalBuildingBank.Entry> externalEntries=new Dictionary<string,NeonMapExternalBuildingBank.Entry>(StringComparer.Ordinal);
    ReadOnlyCollection<Building> buildingView;
    public IReadOnlyList<Building> Buildings=>buildingView??(buildingView=buildings.AsReadOnly());
    public string BuildingSha256 {get;private set;}
    public string ExternalBankSha256 {get;private set;}
    public string ExternalSourceManifestHash {get;private set;}
    public int PaletteSize {get;private set;}
    public static bool Ready=>shared!=null;
    public static void Prepare(){var prepared=Shared;}
    public static bool HasSites(int x,int z)=>Shared.buildingsByCell.TryGetValue(new Vector2Int(x,z),out var sites)&&sites.Count>0;
    public static IReadOnlyList<NeonExactBuildingLayout.PlotAccessMouth> ValidAccessMouths=>Array.Empty<NeonExactBuildingLayout.PlotAccessMouth>();
    public static int AccessMouthRevision=>0;
    public static bool VegetationOccupied(Vector2 point,float margin)
    {
        var layout=shared;if(layout==null||NeonExactBuildingLayout.IsReadingOriginalStock)return false;margin=Mathf.Max(0,margin);
        for(int z=Mathf.FloorToInt((point.y-margin)/100);z<=Mathf.FloorToInt((point.y+margin)/100);z++)for(int x=Mathf.FloorToInt((point.x-margin)/100);x<=Mathf.FloorToInt((point.x+margin)/100);x++)
            if(layout.buildingBins.TryGetValue(new Vector2Int(x,z),out var list))foreach(var b in list)
            {if(NeonMapBuildingPhysicalEnvelope.For(b).Contains(point,b.FootprintMargin+margin))return true;}
        return false;
    }
    void PrepareSites()
    {
        var bank=NeonMapExternalBuildingBank.Load();
        if(bank==null)throw new InvalidOperationException("Real licensed building palette missing at "+NeonMapExternalBuildingBank.ResourcePath+". Run the offline external-model baker before native urban preparation.");
        ExternalBankSha256=bank.BakeHash;ExternalSourceManifestHash=bank.SourceManifestHash;bool modern=NeonReferenceWorldRevision.Enabled;
        var photos=new List<Template>();foreach(var entry in bank.Entries){externalEntries.Add(entry.Id,entry);photos.Add(new Template{Id=entry.Id,Size=modern?new Vector3(entry.Size.x+2*Mathf.Abs(entry.BoundsCenter.x),entry.Size.y,entry.Size.z+2*Mathf.Abs(entry.BoundsCenter.z)):entry.Size,Margin=ExternalBuildingMargin,External=true,Profiles=entry.Profiles,Maximum=entry.MaxInstances,Spacing=entry.MinimumSameTypeDistance});}
        var originals=new List<Template>();if(!modern)ReadOriginalPalette(originals);PaletteSize=photos.Count+originals.Count;
        if(modern)foreach(var t in photos)modernModelPositions.Add(t.Id,new List<Vector2>());
        var halls=originals.FindAll(t=>t.Style.kind==NeonCityBuildings.BuildingKind.Workshop||t.Style.kind==NeonCityBuildings.BuildingKind.Warehouse);
        var towers=originals.FindAll(t=>t.Style.kind==NeonCityBuildings.BuildingKind.Tower||t.Style.kind==NeonCityBuildings.BuildingKind.Office);
        var homes=originals.FindAll(t=>t.Style.kind==NeonCityBuildings.BuildingKind.Apartments&&t.Size.y<=20);
        var urban=originals.FindAll(t=>t.Style.kind==NeonCityBuildings.BuildingKind.Apartments||t.Style.kind==NeonCityBuildings.BuildingKind.Commercial||t.Style.kind==NeonCityBuildings.BuildingKind.Shop);
        if(modern)PrepareReferenceSites(photos);
        else foreach(var parcel in parcels)
        {
            var free=new List<List<P>>();foreach(var polygon in parcel.BuildableParts)free.Add(Polygon(polygon));
            int placed=0;
            if(parcel.Playable&&parcel.StreamsChunk)
            {
                for(int slot=0;slot<MaximumBuildingsPerMapRect&&free.Count>0;slot++)
                {
                    string area=parcel.AreaName;bool industry=area.Contains("Industrie")||area.Contains("Logistik")||area.Contains("Hafen")||area.Contains("Gewerbe");bool core=area=="Innenstadt";
                    bool photo=!industry&&(StableId(parcel.Id)+(uint)(slot*37))%100<35;
                    string profile=industry?"industry-hall":core&&slot==0?"downtown-tower":area=="Westend"||area=="Sonnenhöhe"||area.Contains("Neon-West")||area.Contains("Neon-Ost")?"residential":"urban-mixed";
                    var preferred=modern?photos.FindAll(t=>t.Profiles!=null&&Array.IndexOf(t.Profiles,profile)>=0):photo?photos:industry?halls:core&&slot==0?towers:profile=="residential"?homes:urban;
                    if(!TryFitExternal(parcel,free,preferred,slot,out var entry,out var center,out var size,out var front,out float scale))
                    {
                        // Keep district character while trying smaller existing
                        // formats; do not fill industrial yards with NYC homes.
                        if(modern)profile=industry?"industry-hall":profile=="residential"?"residential":"urban-mixed";
                        var alternate=modern?photos.FindAll(t=>t.Profiles!=null&&Array.IndexOf(t.Profiles,profile)>=0):industry?halls:profile=="residential"?homes:urban;
                        if(!TryFitExternal(parcel,free,alternate,slot,out entry,out center,out size,out front,out scale))break;
                    }
                    var building=new Building{Id=parcel.Id+(slot==0?"/building":"/building/"+slot),ParcelId=parcel.Id,SourceAssetId=entry.Id,ExternalModel=entry.External,SourceStyle=entry.Style,DistrictProfile=modern?profile:entry.External?"licensed-residential-infill":profile,FootprintMargin=entry.Margin,Placed=true,Center=center,Size=size,Front=front,Yaw=Mathf.Atan2(front.x,front.y)*Mathf.Rad2Deg,Height=entry.Size.y*scale,UniformScale=scale,ChunkX=parcel.ChunkX,ChunkZ=parcel.ChunkZ,PaletteSeed=entry.Seed};
                    buildings.Add(building);IndexBuilding(building);placed++;if(modern)modernModelPositions[entry.Id].Add(center);
                    free=Difference(free,BuildingPolygon(building.Center,building.Size,building.Yaw,building.FootprintMargin));MergeConvex(free);
                }
            }
            if(placed==0)
                buildings.Add(new Building{Id=parcel.Id+"/building",ParcelId=parcel.Id,ChunkX=parcel.ChunkX,ChunkZ=parcel.ChunkZ,UnplacedReason=!parcel.Playable||!parcel.StreamsChunk?"outside streamed playable land":free.Count==0?"map building rectangle completely covered by authoritative masks":"safety/water/road-cut remainder has no complete real-model footprint; retained as open land, never force a house onto a street"});
        }
        var digest=new StringBuilder(GeometrySha256).Append('|').Append(PolicyVersion).Append('|').Append(ExternalBankSha256).Append('|').Append(ExternalSourceManifestHash).Append('|').Append(MaximumBuildingsPerMapRect);
        void Bits(float value)=>digest.Append('|').Append(NeonExactRoadLayout.Bits(value));
        foreach(var entry in bank.Entries)
        {
            digest.Append('|').Append(entry.Id).Append('|').Append(entry.SourceSha256).Append('|').Append(entry.GeometrySha256).Append('|').Append(entry.License);
            Bits(entry.Size.x);Bits(entry.Size.y);Bits(entry.Size.z);Bits(entry.BoundsCenter.x);Bits(entry.BoundsCenter.y);Bits(entry.BoundsCenter.z);Bits(entry.Front.x);Bits(entry.Front.y);Bits(entry.Front.z);
            foreach(string hash in entry.LodMeshHashes)digest.Append('|').Append(hash);
            foreach(int triangles in entry.LodTriangles)digest.Append('|').Append(triangles);
        }
        foreach(var template in originals){digest.Append('|').Append(template.Id).Append('|').Append(template.Style.kind).Append('|').Append(template.Seed);Bits(template.Size.x);Bits(template.Size.y);Bits(template.Size.z);Bits(template.Style.styleCenter.x);Bits(template.Style.styleCenter.y);}
        foreach(var b in buildings){digest.Append('|').Append(b.Id).Append('|').Append(b.ParcelId).Append('|').Append(b.SourceAssetId).Append('|').Append(b.ExternalModel?'E':'P').Append('|').Append(b.DistrictProfile).Append('|').Append(b.Placed?'1':'0');Bits(b.Center.x);Bits(b.Center.y);Bits(b.Size.x);Bits(b.Size.y);Bits(b.Front.x);Bits(b.Front.y);Bits(b.Yaw);Bits(b.Height);Bits(b.UniformScale);Bits(b.FootprintMargin);}
        using(var sha=SHA256.Create())BuildingSha256=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(digest.ToString()))).Replace("-","").ToLowerInvariant();
#if UNITY_EDITOR
        if(modern)SaveReferencePlacementDiagnostics(bank);
        PreservePreparedEditorInput();
#endif
    }
    sealed class ReferenceParcelState
    {
        public Parcel Parcel;public List<List<P>> Free;public int Placed;public bool Stopped;public string EmptyReason;
    }
    sealed class ReferenceFitStats
    {
        public readonly HashSet<string> Compatible=new HashSet<string>(StringComparer.Ordinal),Available=new HashSet<string>(StringComparer.Ordinal),Exhausted=new HashSet<string>(StringComparer.Ordinal);
        public int CandidatePoses,GeometricFits,SpacingRejectedFits;public bool BelowMinimumArea;
    }
    [Serializable] sealed class ReferencePlacementAttempt
    {
        public string parcelId,area,requestedProfile,profile,result;public int slot,candidatePoses,geometricFits,spacingRejectedFits;public bool belowMinimumArea,denseGeometryProbed,denseGeometryFits;
        public string[] compatibleModels,availableModels,budgetExhaustedModels;
    }
    readonly List<ReferencePlacementAttempt> referencePlacementAttempts=new List<ReferencePlacementAttempt>();
    static string[] SortedIds(HashSet<string> values){var list=new List<string>(values);list.Sort(StringComparer.Ordinal);return list.ToArray();}
    static string ReferenceFailure(ReferenceFitStats stats)
    {
        if(stats.Compatible.Count==0)return "source-profile unavailable: no approved modern family supports this district profile";
        if(stats.Available.Count==0)return "source budget exhausted: every approved compatible family reached its finite global cap";
        if(stats.SpacingRejectedFits>0&&stats.GeometricFits==stats.SpacingRejectedFits)return "source spacing policy: complete footprints fit but all are too close to an existing instance of the same family";
        if(stats.Exhausted.Count>0)return "no feasible placement among remaining-budget families; additional compatible families are budget-exhausted (not a claim that their geometry cannot fit)";
        return stats.BelowMinimumArea?"footprint failure: remaining clipped land is below the compatible source footprint area bound":"footprint/road-facing search failure: no complete compatible full-scale source fits the current clipped parcel";
    }
    static string ReferenceRequestedProfile(string area,int slot)
    {
        if(area.Contains("Industrie")||area.Contains("Logistik")||area.Contains("Hafen")||area.Contains("Gewerbe"))return "industry-hall";
        if(area=="Innenstadt")return slot==0?"downtown-tower":"downtown-block";
        if(area.Contains("Neon-West")||area.Contains("Neon-Ost"))return "urban-neighborhood";
        return area=="Westend"||area=="Sonnenhöhe"?"residential":"urban-mixed";
    }
    static IEnumerable<ReferenceParcelState> ReferenceDistrictOrder(List<ReferenceParcelState> states,int slot)
    {
        var groups=new SortedDictionary<string,List<ReferenceParcelState>>(StringComparer.Ordinal);foreach(var state in states)
        {string area=state.Parcel.AreaName;if(!groups.TryGetValue(area,out var group))groups.Add(area,group=new List<ReferenceParcelState>());group.Add(state);}
        var names=new List<string>(groups.Keys);int rounds=0;foreach(var group in groups.Values)rounds=Math.Max(rounds,group.Count);
        // One parcel from each district per round. The district start and each
        // district's stable parcel start rotate per infill pass, so a southern
        // or alphabetical district cannot consume all shared models first.
        for(int round=0;round<rounds;round++)for(int offset=0;offset<names.Count;offset++)
        {
            string name=names[(offset+slot)%names.Count];var group=groups[name];if(round>=group.Count)continue;
            int start=(int)((StableId(name)+(uint)(slot*17))%(uint)group.Count);yield return group[(round+start)%group.Count];
        }
    }
    bool ReferenceDenseGeometryFits(Parcel parcel,List<List<P>> free,List<Template> palette,int slot)
    {
        // Read-only geometric probe: the returned pose is discarded. This
        // cannot add a building or consume/waive a placement budget/spacing.
        // Its sole purpose is to forbid suburban fallback when dense sources
        // physically fit but are unavailable through budget/spacing policy.
        return TryFitExternal(parcel,free,palette,slot,out _,out _,out _,out _,out _,new ReferenceFitStats(),true);
    }
    void PrepareReferenceSites(List<Template> photos)
    {
        var states=new List<ReferenceParcelState>();foreach(var parcel in parcels)
        {
            var state=new ReferenceParcelState{Parcel=parcel,Free=new List<List<P>>()};foreach(var polygon in parcel.BuildableParts)state.Free.Add(Polygon(polygon));
            if(!parcel.Playable||!parcel.StreamsChunk){state.Stopped=true;state.EmptyReason="outside streamed playable land";}
            else if(state.Free.Count==0){state.Stopped=true;state.EmptyReason="map building rectangle completely covered by authoritative masks";}
            states.Add(state);
        }
        for(int slot=0;slot<MaximumBuildingsPerMapRect;slot++)
        {
            int added=0;foreach(var state in ReferenceDistrictOrder(states,slot))
            {
                if(state.Stopped||state.Placed!=slot)continue;var parcel=state.Parcel;string area=parcel.AreaName;
                string requested=ReferenceRequestedProfile(area,slot),profile=requested;bool probed=false,denseFits=false;
                var stats=new ReferenceFitStats();var preferred=photos.FindAll(t=>t.Profiles!=null&&Array.IndexOf(t.Profiles,profile)>=0);
                bool fit=TryFitExternal(parcel,state.Free,preferred,slot,out var entry,out var center,out var size,out var front,out float scale,stats);
                if(!fit&&requested=="downtown-tower")
                {
                    profile="downtown-block";var alternate=photos.FindAll(t=>t.Profiles!=null&&Array.IndexOf(t.Profiles,profile)>=0);
                    fit=TryFitExternal(parcel,state.Free,alternate,slot,out entry,out center,out size,out front,out scale,stats);
                }
                else if(!fit&&requested=="urban-neighborhood"&&preferred.Count>0)
                {
                    probed=true;denseFits=ReferenceDenseGeometryFits(parcel,state.Free,preferred,slot);
                    if(!denseFits)
                    {
                        // A house is permitted only after actual full-scale
                        // dense-source geometry cannot fit this clipped lot.
                        // Exhausted or closely repeated dense models do not
                        // turn a city block into a suburban fallback silently.
                        profile="residential";var homes=photos.FindAll(t=>t.Profiles!=null&&Array.IndexOf(t.Profiles,profile)>=0&&(t.Id=="compact_modern_villa"||t.Id=="modern_house"||t.Id=="small_modern_house"));
                        fit=TryFitExternal(parcel,state.Free,homes,slot,out entry,out center,out size,out front,out scale,stats);
                    }
                }
                string result=fit?"placed":ReferenceFailure(stats);if(!fit&&probed&&denseFits)result+="; urban-neighborhood dense geometry fits, so suburban fallback is prohibited";
                referencePlacementAttempts.Add(new ReferencePlacementAttempt{parcelId=parcel.Id,area=area,requestedProfile=requested,profile=profile,slot=slot,result=result,denseGeometryProbed=probed,denseGeometryFits=denseFits,candidatePoses=stats.CandidatePoses,geometricFits=stats.GeometricFits,spacingRejectedFits=stats.SpacingRejectedFits,belowMinimumArea=stats.BelowMinimumArea,compatibleModels=SortedIds(stats.Compatible),availableModels=SortedIds(stats.Available),budgetExhaustedModels=SortedIds(stats.Exhausted)});
                if(!fit){state.Stopped=true;state.EmptyReason=result;continue;}
                if(scale!=1)throw new InvalidOperationException("Reference zoning cannot shrink a source to fit: "+parcel.Id);
                if(area=="Innenstadt"&&(entry.Id=="compact_modern_villa"||entry.Id=="small_modern_house"||entry.Id=="modern_house"||entry.Id=="small_warehouse_office"))throw new InvalidOperationException("Suburban/industrial model cannot be placed in downtown zoning");
                var building=new Building{Id=parcel.Id+(slot==0?"/building":"/building/"+slot),ParcelId=parcel.Id,SourceAssetId=entry.Id,ExternalModel=true,SourceStyle=entry.Style,DistrictProfile=profile,FootprintMargin=entry.Margin,Placed=true,Center=center,Size=size,Front=front,Yaw=Mathf.Atan2(front.x,front.y)*Mathf.Rad2Deg,Height=entry.Size.y,UniformScale=1,ChunkX=parcel.ChunkX,ChunkZ=parcel.ChunkZ,PaletteSeed=entry.Seed};
                buildings.Add(building);IndexBuilding(building);modernModelPositions[entry.Id].Add(center);state.Placed++;added++;
                state.Free=Difference(state.Free,BuildingPolygon(building.Center,building.Size,building.Yaw,building.FootprintMargin));MergeConvex(state.Free);if(state.Free.Count==0)state.Stopped=true;
            }
            Debug.Log("REFERENCE CITY FAIR PASS slot="+slot+" newlyPlaced="+added);
        }
        foreach(var state in states)if(state.Placed==0)
        {
            var p=state.Parcel;buildings.Add(new Building{Id=p.Id+"/building",ParcelId=p.Id,ChunkX=p.ChunkX,ChunkZ=p.ChunkZ,UnplacedReason=state.EmptyReason??"no feasible modern source placement; explicit attempt diagnostics retained"});
        }
    }
#if UNITY_EDITOR
    [Serializable] sealed class ReferenceUsage{public string id;public int used,maximum;public float minimumSameFamilyDistance;}
    [Serializable] sealed class ReferencePlacementLedger
    {
        public string utc,mapSha256,buildingSha256,sourceBankSha256;public bool roundRobinAllParcelsBeforeInfill=true,districtInterleaving=true,strictDowntownBlocks=true,geometryReviewed=false,vehicleOrFpsApproval=false;
        public int maximumPerParcel,parcels,placedBodies,openParcels;public List<ReferenceUsage> modelUse=new List<ReferenceUsage>();public List<ReferencePlacementAttempt> attempts;
    }
    void SaveReferencePlacementDiagnostics(NeonMapExternalBuildingBank bank)
    {
        var ledger=new ReferencePlacementLedger{utc=DateTime.UtcNow.ToString("o"),mapSha256=MapSha256,buildingSha256=BuildingSha256,sourceBankSha256=ExternalBankSha256,maximumPerParcel=MaximumBuildingsPerMapRect,parcels=parcels.Count,attempts=referencePlacementAttempts};
        foreach(var b in buildings)if(b.Placed)ledger.placedBodies++;else ledger.openParcels++;
        foreach(var e in bank.Entries)ledger.modelUse.Add(new ReferenceUsage{id=e.Id,used=modernModelPositions[e.Id].Count,maximum=e.MaxInstances,minimumSameFamilyDistance=e.MinimumSameTypeDistance});
        const string path="Projektmaterial/WorldReference20261115/CityPlacement/Reference-Placement-Diagnostics.UNREVIEWED.json";System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));System.IO.File.WriteAllText(path,JsonUtility.ToJson(ledger,true),new UTF8Encoding(false));
    }
#endif
    static void ReadOriginalPalette(List<Template> target)
    {
        void Add(NeonCityBuildings.BuildingSite site)
        {
            if(site.kind==NeonCityBuildings.BuildingKind.FuelStation)return;Vector2 origin=NeonCityBuildings.StyleCenter(site);
            target.Add(new Template{Id=site.sourceId,Size=new Vector3(site.width,site.height,site.depth),Margin=2,Style=site,Seed=Mathf.RoundToInt(origin.x)*17+Mathf.RoundToInt(origin.y)*31});
        }
        NeonExactBuildingLayout.BeginLegacyReplay();
        try
        {
            for(int z=4;z<=5;z++)for(int x=4;x<=5;x++)foreach(var site in NeonCityBuildings.GetOriginalSites(x,z))Add(site);
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)foreach(var p in NeonWorldExpansionPlan.ForCell(x,z).plots)
            {
                var origin=new Vector2(p.center.x,p.center.z);bool industry=p.character==NeonWorldExpansionPlan.Character.Industrial;
                Add(new NeonCityBuildings.BuildingSite{sourceId=p.id,center=origin,styleCenter=origin,front=Vector2.up,styleFront=Vector2.up,styleSize=new Vector2(p.width,p.depth),width=p.width,depth=p.depth,height=p.height,kind=industry?(p.style%2==0?NeonCityBuildings.BuildingKind.Warehouse:NeonCityBuildings.BuildingKind.Workshop):NeonCityBuildings.BuildingKind.Apartments});
            }
        }
        finally{NeonExactBuildingLayout.EndLegacyReplay();}
    }
    void IndexBuilding(Building b)
    {
        var cell=new Vector2Int(b.ChunkX,b.ChunkZ);if(!buildingsByCell.TryGetValue(cell,out var sites))buildingsByCell.Add(cell,sites=new List<Building>());sites.Add(b);
        var shape=NeonMapBuildingPhysicalEnvelope.For(b);float radius=Mathf.Sqrt(shape.Size.sqrMagnitude)*.5f+b.FootprintMargin;
        for(int z=Mathf.FloorToInt((shape.Center.y-radius)/100);z<=Mathf.FloorToInt((shape.Center.y+radius)/100);z++)for(int x=Mathf.FloorToInt((shape.Center.x-radius)/100);x<=Mathf.FloorToInt((shape.Center.x+radius)/100);x++)
        {var key=new Vector2Int(x,z);if(!buildingBins.TryGetValue(key,out var list))buildingBins.Add(key,list=new List<Building>());list.Add(b);}
    }
    public void RebuildPhysicalBuildingIndex()
    {
        buildingBins.Clear();foreach(var b in buildings)if(b.Placed)
        {
            var shape=NeonMapBuildingPhysicalEnvelope.For(b);var points=shape.Corners(b.FootprintMargin);float x0=float.PositiveInfinity,z0=x0,x1=float.NegativeInfinity,z1=x1;
            foreach(var p in points){x0=Mathf.Min(x0,p.x);x1=Mathf.Max(x1,p.x);z0=Mathf.Min(z0,p.y);z1=Mathf.Max(z1,p.y);}
            for(int z=Mathf.FloorToInt(z0/100);z<=Mathf.FloorToInt(z1/100);z++)for(int x=Mathf.FloorToInt(x0/100);x<=Mathf.FloorToInt(x1/100);x++)
            {var key=new Vector2Int(x,z);if(!buildingBins.TryGetValue(key,out var list))buildingBins.Add(key,list=new List<Building>());list.Add(b);}
        }
    }
    bool TryFitExternal(Parcel parcel,List<List<P>> free,List<Template> palette,int slot,out Template entry,out Vector2 center,out Vector2 size,out Vector2 front,out float scale,ReferenceFitStats stats=null,bool geometryOnly=false)
    {
        entry=null;center=size=front=default;scale=1;
        if(stats!=null)foreach(var model in palette){stats.Compatible.Add(model.Id);if(modernModelPositions[model.Id].Count>=model.Maximum)stats.Exhausted.Add(model.Id);else stats.Available.Add(model.Id);}
        if(stats!=null&&!geometryOnly&&stats.Available.Count==0)return false;
        double minimumArea=double.PositiveInfinity;foreach(var model in palette)minimumArea=Math.Min(minimumArea,(model.Size.x*.9+2*model.Margin)*(model.Size.z*.9+2*model.Margin));
        if(TotalArea(free)<minimumArea){if(stats!=null)stats.BelowMinimumArea=true;return false;}
        var candidates=new List<Vector2>{parcel.OriginalMapRect.center};
        var pieces=new List<List<P>>(free);pieces.Sort((a,b)=>Math.Abs(SignedArea(b)).CompareTo(Math.Abs(SignedArea(a))));
        foreach(var polygon in pieces)
        {
            Vector2 centroid=Vector2.zero;foreach(var p in polygon)centroid+=p.Vector;centroid/=polygon.Count;candidates.Add(centroid);
            foreach(var p in polygon)candidates.Add(Vector2.LerpUnclamped(centroid,p.Vector,.35f));
        }
        uint selector=StableId(parcel.Id)+(uint)(slot*17);
        // Try real unchanged assets before a <=10% UNIFORM scale adjustment.
        // Dense two-metre search is only a bounded final parcel-local fallback.
        for(int search=0;search<2;search++)
        {
            if(search==1)
            {
                candidates.Clear();foreach(var polygon in pieces)
                {
                    var bounds=BoundsOf(polygon);
                    for(float z=bounds.yMin+1;z<bounds.yMax;z+=2)for(float x=bounds.xMin+1;x<bounds.xMax;x+=2)candidates.Add(new Vector2(x,z));
                }
            }
            var roadPoses=new List<(Vector2 Center,float Yaw)>();foreach(var candidate in candidates)
            {
                if(!PointInsideFree(new P(candidate.x,candidate.y),free)||!NeonExactRoadLayout.Shared.TryNearest(candidate,out var nearest))continue;
                Vector2 toward=(nearest.PositionXZ-candidate).normalized;if(toward.sqrMagnitude<.9f)toward=new Vector2(-nearest.TangentXZ.y,nearest.TangentXZ.x);roadPoses.Add((candidate,Mathf.Atan2(toward.x,toward.y)*Mathf.Rad2Deg));
            }
            if(stats!=null)stats.CandidatePoses+=roadPoses.Count;
            for(int reduction=0;reduction<(NeonReferenceWorldRevision.Enabled?1:3);reduction++)for(int model=0;model<Mathf.Min(palette.Count,64);model++)
            {
                float factor=1f-reduction*.05f;var template=palette[(int)((selector+(uint)(model*97))%(uint)palette.Count)];Vector2 footprint=new Vector2(template.Size.x,template.Size.z)*factor;
                if(NeonReferenceWorldRevision.Enabled&&!geometryOnly&&modernModelPositions[template.Id].Count>=template.Maximum)continue;
                foreach(var pose in roadPoses)
                {
                    var candidate=pose.Center;float wanted=pose.Yaw;
                    bool tooClose=false;if(NeonReferenceWorldRevision.Enabled&&!geometryOnly){foreach(var previous in modernModelPositions[template.Id])if((previous-candidate).sqrMagnitude<template.Spacing*template.Spacing){tooClose=true;break;}if(tooClose&&stats==null)continue;}
                    foreach(float yaw in new[]{wanted,Mathf.Round(wanted/90)*90,wanted-15,wanted+15,wanted-30,wanted+30})
                    {
                        if(Mathf.Abs(Mathf.DeltaAngle(wanted,yaw))>45.001f)continue;
                        var shape=BuildingPolygon(candidate,footprint,yaw,template.Margin);bool corners=true;foreach(var point in shape)if(!PointInsideFree(point,free)){corners=false;break;}if(!corners||!WithinFree(shape,free))continue;
                        if(stats!=null){stats.GeometricFits++;if(tooClose){stats.SpacingRejectedFits++;continue;}}
                        entry=template;center=candidate;size=footprint;front=new Vector2(Mathf.Sin(yaw*Mathf.Deg2Rad),Mathf.Cos(yaw*Mathf.Deg2Rad));scale=factor;return true;
                    }
                }
            }
        }
        return false;
    }
    static List<P> BuildingPolygon(Vector2 center,Vector2 size,float yaw,float margin)
    {
        double angle=yaw*Math.PI/180,c=Math.Cos(angle),s=Math.Sin(angle),x=size.x*.5+margin,z=size.y*.5+margin;
        P Point(double a,double b)=>new P(center.x+c*a+s*b,center.y-s*a+c*b);
        return new List<P>{Point(-x,-z),Point(x,-z),Point(x,z),Point(-x,z)};
    }
    static bool WithinFree(List<P> shape,List<List<P>> free)
    {
        Rect bounds=BoundsOf(shape);var rest=new List<List<P>>{shape};foreach(var polygon in free)
        {if(!Overlaps(bounds,BoundsOf(polygon)))continue;rest=Difference(rest,polygon);if(rest.Count==0)return true;}return TotalArea(rest)<.0001;
    }
    static bool PointInsideFree(P point,List<List<P>> free)
    {
        foreach(var polygon in free)
        {bool inside=true;for(int i=0;i<polygon.Count;i++)if(Cross(polygon[i],polygon[(i+1)%polygon.Count],point)<-1e-7){inside=false;break;}if(inside)return true;}return false;
    }
    static uint StableId(string id){unchecked{uint h=2166136261;foreach(char c in id){h^=c;h*=16777619;}return h;}}
    public static IEnumerator BuildChunk(Transform parent,int x,int z)
    {
        if(parent==null)throw new ArgumentNullException(nameof(parent));if(!NeonMapRebuildMode.Enabled)yield break;var layout=Shared;
        NeonMapBuildingVariants.Prepare();
        if(!layout.buildingsByCell.TryGetValue(new Vector2Int(x,z),out var sites))yield break;var root=new GameObject("Map-native mixed district architecture "+x+","+z);root.transform.SetParent(parent,false);
        NeonWorldStreamer.RegisterPendingUrbanRoot(root.transform);
        NeonMapUrbanGeometryBank cached=null;
        if(Application.isPlaying&&!NeonMapUrbanGeometryCache.DiagnosticLiveGeometry)
        {
            var load=NeonMapUrbanGeometryCache.LoadBank(NeonMapUrbanGeometryBank.Resource(x,z),value=>cached=value);
            try
            {
                while(true)
                {
                    if(root==null)yield break;
                    if(!load.MoveNext())break;
                    yield return load.Current;
                }
            }
            finally{(load as IDisposable)?.Dispose();}
            if(root==null)yield break;
            // Before the explicit first bake, editor Play Mode can still use
            // its unchanged source operation. Every test-build preflight
            // requires the complete current-source cache; a stale existing
            // bank is always rejected here.
            if(cached!=null)NeonMapUrbanGeometryCache.RequireCurrent(cached,x,z,layout,sites);
        }
        foreach(var b in sites)
        {
            if(root==null)yield break;
            Transform facadeRoot;
            if(Application.isPlaying&&NeonReferenceWorldRevision.Enabled&&b.ExternalModel)
            {
                facadeRoot=null;var entry=layout.externalEntries[b.SourceAssetId];
                float ground=NeonMapBuildingPhysicalEnvelope.Ground(b,out _);
                var instantiate=NeonMapUrbanGeometryCache.InstantiateSourceIncremental(entry.Prefab,b.Id+" / "+entry.Id,b.Id,root.transform,
                    new Vector3(b.Center.x,ground,b.Center.y),Quaternion.Euler(0,b.Yaw,0),b.UniformScale,value=>facadeRoot=value);
                try
                {
                    while(true)
                    {
                        if(root==null)yield break;
                        if(!instantiate.MoveNext())break;
                        yield return instantiate.Current;
                    }
                }
                finally{(instantiate as IDisposable)?.Dispose();}
                if(root==null)yield break;
                if(facadeRoot==null)throw new InvalidOperationException("Current modern source was not published: "+b.Id);
            }
            else if(cached!=null&&!b.ExternalModel)
            {
                facadeRoot=null;
                var instantiate=NeonMapUrbanGeometryCache.InstantiateIncremental(cached,b,root.transform,value=>facadeRoot=value);
                try
                {
                    while(true)
                    {
                        if(root==null)yield break;
                        if(!instantiate.MoveNext())break;
                        yield return instantiate.Current;
                    }
                }
                finally{(instantiate as IDisposable)?.Dispose();}
                if(root==null)yield break;
                if(facadeRoot==null)throw new InvalidOperationException("Existing urban prefab was not published: "+b.Id);
            }
            else facadeRoot=BuildSourceBuilding(root.transform,b);
            // Published reference prefabs retain their reviewed PBR materials across all four LODs.
            if(!NeonReferenceWorldRevision.Enabled||!b.ExternalModel)NeonMapFacadeTreatment.Apply(facadeRoot);
            NeonWorldStreamer.RegisterPendingUrbanContent(facadeRoot);
            // One complete building is published per scheduling step. Baked
            // meshes keep their exact LODs and physical envelope without live
            // facade tessellation or native buffer uploads during driving.
            yield return "Map-native mixed-profile building "+b.Id;
        }
        if(NeonUrbanSpatialStaticBatching.Enabled)
        {
            var batch=NeonUrbanSpatialStaticBatching.Build(root.transform);
            try{while(batch.MoveNext())yield return batch.Current;}
            finally{(batch as IDisposable)?.Dispose();}
        }
    }
    // The offline bank and the source-equivalence review use this same original
    // operation. No placement search or new architecture is introduced here.
    public static Transform BuildSourceBuilding(Transform parent,Building b)
    {
        NeonMapBuildingVariants.TryGet(b,out var template,out var assignment);
        return BuildPhysicalSource(parent,b,template,assignment,NeonMapBuildingPhysicalEnvelope.For(b));
    }
#if UNITY_EDITOR
    public static Transform BuildSourceBuildingForPhysicalReview(Transform parent,Building b,NeonMapBuildingVariantsBank.Template template,NeonMapBuildingVariantsBank.Assignment assignment,NeonMapBuildingPhysicalEnvelope.Record record)
    {
        if(Application.isPlaying||(template==null)!=(assignment==null)||(assignment!=null&&!NeonMapBuildingVariants.Matches(assignment,b)))throw new InvalidOperationException("Exact native physical source review only.");
        return BuildPhysicalSource(parent,b,template,assignment,record==null?NeonMapBuildingPhysicalEnvelope.Legacy(b):NeonMapBuildingPhysicalEnvelope.ForRecord(b,record));
    }
#endif
    static Transform BuildPhysicalSource(Transform parent,Building b,NeonMapBuildingVariantsBank.Template template,NeonMapBuildingVariantsBank.Assignment assignment,NeonMapBuildingPhysicalEnvelope.Shape shape)
    {
            var layout=Shared;
            Quaternion rotation=Quaternion.Euler(0,b.Yaw,0);float ground=NeonMapBuildingPhysicalEnvelope.Ground(b,shape,out float foundation);
            if(template!=null)
            {
                var actual=UnityEngine.Object.Instantiate(template.Prefab,new Vector3(b.Center.x,ground,b.Center.y),rotation,parent);
                actual.name=b.Id+" / licensed real model "+template.Id;actual.transform.localScale=Vector3.one*assignment.Scale;return actual.transform;
            }
            Transform facadeRoot;
            if(b.ExternalModel)
            {
                var entry=layout.externalEntries[b.SourceAssetId];var model=UnityEngine.Object.Instantiate(entry.Prefab,new Vector3(b.Center.x,ground,b.Center.y),rotation,parent);model.name=b.Id+" / "+entry.Id;model.transform.localScale=Vector3.one*b.UniformScale;facadeRoot=model.transform;
                // The complete prefab owns its three real LODs and1BoxCollider.
            }
            else
            {
                var holder=new GameObject(b.Id+" / "+b.DistrictProfile);holder.transform.SetParent(parent,false);holder.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                var local=b.SourceStyle;local.center=Vector2.zero;local.width=b.Size.x;local.depth=b.Size.y;local.height=b.Height;local.front=Vector2.up;local.districtFrontage=false;
                NeonCity40Architecture.BuildMapSite(holder.transform,local,0,b.PaletteSeed);
                var collision=new GameObject("Map-native existing district architecture collision");collision.transform.SetParent(holder.transform,false);float below=Mathf.Max(.215f,ground-foundation);var box=collision.AddComponent<BoxCollider>();box.center=new Vector3(0,(b.Height-below)*.5f,0);box.size=new Vector3(b.Size.x,b.Height+below,b.Size.y);
                holder.transform.SetPositionAndRotation(new Vector3(b.Center.x,ground,b.Center.y),rotation);facadeRoot=holder.transform;
            }
            return facadeRoot;
    }
}
