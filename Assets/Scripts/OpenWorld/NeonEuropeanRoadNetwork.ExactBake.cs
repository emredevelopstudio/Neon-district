using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

public static partial class NeonEuropeanRoadNetwork
{
    public const string ExactBakeResource="NeonMap/ExactNavigationBake";
    public const string ExactBakeInputsResource="NeonMap/ExactNavigationInputs";
    public const string ExactPreviewPath="Assets/Editor/NeonExactPreview/ExactNavigationPreview.asset";
    public const string ExactPreviewInputsPath="Assets/Editor/NeonExactPreview/ExactNavigationPreviewInputs.json";
    public const string ExactCandidateEvidenceResource="NeonMap/ExactNavigationCandidateEvidence";
    public static bool NavigationQaPending {get;private set;}
    public static string NavigationValidationLabel {get;private set;}="NOT_LOADED";
    [Serializable] public sealed class ExactInputPin {public string path,resource,sha256;}
    [Serializable] public sealed class ExactInputManifest
    {
        public int format=2,poiLayoutRevision;
    public string worldMode,urbanGeometrySha256,urbanPlacementSha256;
    public int urbanPolicyVersion,urbanParcelCount,urbanBuildingCount,urbanPaletteSize;
        public string sourceRevision,mapSha256,bindingSha256,profileInputsSha256,originalBuildingStockHash;
        public List<ExactInputPin> sourcePins=new List<ExactInputPin>(),runtimePins=new List<ExactInputPin>();
    }
    static bool cachedMode;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSharedOnLoad(){cached=null;cachedMode=false;NavigationQaPending=false;NavigationValidationLabel="NOT_LOADED";}
    public static void ResetExactSharedCache(){cached=null;NavigationQaPending=false;NavigationValidationLabel="NOT_LOADED";}
    static Network SharedForCurrentMode()
    {
        bool mode=NeonExactRoadWorld.Enabled;
        if(cached!=null&&cachedMode==mode)return cached;
        cachedMode=mode;
        return cached=mode?LoadExactShared():Build();
    }
    static Network LoadExactShared()
    {
        var asset=Resources.Load<NeonExactNavigationBake>(ExactBakeResource);
        var inputs=Resources.Load<TextAsset>(ExactBakeInputsResource);
#if UNITY_EDITOR
        // An unaccepted preview is editor-owned, outside Resources, and is
        // available only through an explicit before-Awake audit force.
        if(NeonExactRoadWorld.AuditForce)
        {
            var preview=UnityEditor.AssetDatabase.LoadAssetAtPath<NeonExactNavigationBake>(ExactPreviewPath);
            var previewInputs=UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(ExactPreviewInputsPath);
            if(preview!=null&&previewInputs!=null){ValidateExactBakeInputs(preview,previewInputs.text,true);NavigationQaPending=true;NavigationValidationLabel="UNACCEPTED_EDITOR_PREVIEW";return RestoreExactBake(preview);}
        }
#endif
        if(asset==null||inputs==null)throw new InvalidOperationException("Exact navigation requires a matching accepted or explicitly pinned QA_PENDING candidate bake; live planning is not a runtime fallback");
        ValidateExactBakeInputs(asset,inputs.text,false,asset.candidateTest);
        NavigationQaPending=asset.candidateTest;NavigationValidationLabel=asset.candidateTest?asset.validationLabel:"EDITOR_NAV_ACCEPTED";
        return NeonNavigationPatch.Restore(asset);
    }
    public static void ValidateExactBakeInputs(NeonExactNavigationBake asset,string json,bool preview,bool candidate=false)
    {
        if(asset==null||asset.version!=NeonExactNavigationBake.Format)throw new InvalidOperationException("Exact navigation bake format mismatch");
        var input=JsonUtility.FromJson<ExactInputManifest>(json);
        if(input==null||input.format!=2||string.IsNullOrEmpty(input.sourceRevision)||input.sourceRevision!=asset.sourceRevision||
           input.mapSha256!=asset.mapSha256||input.bindingSha256!=asset.bindingSha256||input.profileInputsSha256!=asset.profileInputsSha256||
           input.poiLayoutRevision!=asset.poiLayoutRevision||input.poiLayoutRevision!=NeonExactPoiLayout.Revision||
           input.originalBuildingStockHash!=asset.originalBuildingStockHash||input.mapSha256!=NeonExactRoadLayout.Shared.SourceMapSha256||
           input.worldMode!=asset.worldMode||input.urbanGeometrySha256!=asset.urbanGeometrySha256||input.urbanPlacementSha256!=asset.urbanPlacementSha256||
           input.urbanPolicyVersion!=asset.urbanPolicyVersion||input.urbanParcelCount!=asset.urbanParcelCount||input.urbanBuildingCount!=asset.urbanBuildingCount||input.urbanPaletteSize!=asset.urbanPaletteSize)
            throw new InvalidOperationException("Exact navigation source/map/profile/POI/building-stock metadata mismatch");
        if(input.sourcePins==null||input.runtimePins==null||ExactInputsDigest(input)!=input.sourceRevision)throw new InvalidOperationException("Exact navigation pin manifest digest mismatch");
        if(preview&&candidate)throw new InvalidOperationException("Editor preview and runtime candidate are distinct cache scopes");
        if(!preview&&!candidate&&!asset.acceptedNavigationAudit)throw new InvalidOperationException("Unaccepted navigation preview cannot be used by the player");
        if(candidate)ValidateCandidateNavigationActivation(asset,json);
#if UNITY_EDITOR
        if(preview&&!NeonExactRoadWorld.AuditForce)throw new InvalidOperationException("Exact navigation preview requires explicit editor audit force");
        ValidateExactNavigationSources(input.sourcePins);
        var resourcePaths=new HashSet<string>(StringComparer.Ordinal);foreach(var pin in input.runtimePins)resourcePaths.Add(pin.path);
        foreach(string path in ExactRuntimeInputFiles())if(!resourcePaths.Contains(path.Replace('\\','/')))
            throw new InvalidOperationException("New resource absent from exact navigation pins: "+path);
#else
        if(preview)throw new InvalidOperationException("Editor navigation previews are not runtime resources");
#endif
        if(input.runtimePins==null||input.runtimePins.Count==0)throw new InvalidOperationException("Exact navigation runtime input pins missing");
        foreach(var pin in input.runtimePins)
        {
            var text=Resources.Load<TextAsset>(pin.resource);
            if(text==null||ExactSha(text.bytes)!=pin.sha256)throw new InvalidOperationException("Stale exact navigation resource: "+pin.resource);
        }
        bool rebuilt=input.worldMode=="native-map-rebuild";
        if(rebuilt!=NeonMapRebuildMode.Enabled)throw new InvalidOperationException("Navigation bake belongs to another world mode");
        if(rebuilt)
        {
#if UNITY_EDITOR
            // The property script supplies the driveway transform among other
            // data. Validate the actual navigation points it contributes.
            ValidateMeditationAccess(asset);
#endif
            if(input.urbanPolicyVersion!=NeonMapUrbanLayout.PolicyVersion||string.IsNullOrEmpty(input.urbanGeometrySha256)||string.IsNullOrEmpty(input.urbanPlacementSha256))
                throw new InvalidOperationException("Fresh map urban geometry/placement provenance missing");
            // Source/resource pins bind the input provider. The explicit
            // editor build preflight recomputes its hashes; loading a cache
            // must not recursively touch Urban.Shared during scene startup.
        }
        else
        {
            var building=Resources.Load<TextAsset>("NeonMap/ExactBuildingLayout");
            if(!preview&&building==null)throw new InvalidOperationException("Legacy exact navigation requires its legacy original-stock metadata");
            if(building!=null)
            {
                var header=JsonUtility.FromJson<ExactBuildingHeader>(building.text);
                if(header==null||header.originalStockHash!=input.originalBuildingStockHash||(!preview&&!header.acceptedGeometryAudit))
                    throw new InvalidOperationException("Legacy navigation original building stock differs");
            }
        }
    }
    [Serializable] sealed class ExactBuildingHeader {public string originalStockHash;public bool acceptedGeometryAudit;}
    [Serializable] sealed class CandidateEvidenceHeader {public bool qaPending;public string sourceRevision,networkGeometrySha256;}
    static void ValidateCandidateNavigationActivation(NeonExactNavigationBake asset,string inputJson)
    {
        if(!asset.candidateTest||!asset.qaPending||asset.acceptedNavigationAudit||asset.buildPurpose!="candidate-test"||string.IsNullOrEmpty(asset.validationLabel))
            throw new InvalidOperationException("Candidate navigation must remain explicitly QA_PENDING and unaccepted");
        var activation=Resources.Load<TextAsset>(NeonExactRoadActivation.Resource);
        var m=activation==null?null:JsonUtility.FromJson<NeonExactRoadActivation.Manifest>(activation.text);
        if(m==null||m.format!=2||m.buildPurpose!="candidate-test"||!m.qaPending||m.sourceRevision!=asset.sourceRevision||
           (NeonReferenceWorldRevision.Enabled?m.nativeLines!=NeonExactRoadLayout.Shared.NativeLineCount:m.nativeLines!=275)||m.additionLines!=0||m.parserSha256!=NeonExactRoadLayout.Shared.SourceParserSha256||
           m.navigationInputsSha256!=ExactSha(Encoding.UTF8.GetBytes(inputJson))||m.mapSha256!=asset.mapSha256||m.bindingSha256!=asset.bindingSha256||
           m.urbanGeometryHash!=asset.urbanGeometrySha256||m.buildingGeometryHash!=asset.urbanPlacementSha256)
            throw new InvalidOperationException("Candidate nav cache requires the matching explicit format2 candidate activation/source/input pins");
        if(asset.candidateEvidenceResource!=ExactCandidateEvidenceResource||string.IsNullOrEmpty(asset.candidateEvidenceSha256))
            throw new InvalidOperationException("Candidate navigation evidence pin missing");
        var evidence=Resources.Load<TextAsset>(asset.candidateEvidenceResource);
        if(evidence==null||ExactSha(evidence.bytes)!=asset.candidateEvidenceSha256)throw new InvalidOperationException("Candidate actual audit evidence missing or changed");
        var header=JsonUtility.FromJson<CandidateEvidenceHeader>(evidence.text);
        if(header==null||!header.qaPending||header.sourceRevision!=asset.sourceRevision||header.networkGeometrySha256!=asset.networkGeometrySha256)
            throw new InvalidOperationException("Candidate evidence belongs to another actual graph/source revision");
    }
    public static Network RestoreExactBake(NeonExactNavigationBake bake)
    {
        if(bake==null||bake.version!=NeonExactNavigationBake.Format||bake.roads==null||bake.lanes==null||bake.movements==null)
            throw new InvalidOperationException("Exact navigation snapshot incomplete");
        var roads=new List<Road>();var lanes=new List<Lane>();var moves=new List<Movement>();var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var source in bake.roads)
        {
            if(source==null||string.IsNullOrEmpty(source.id)||!ids.Add(source.id)||string.IsNullOrEmpty(source.start)||string.IsNullOrEmpty(source.end)||source.laneCount<1||!Finite(source.width)||!Finite(source.laneWidth))
                throw new InvalidOperationException("Invalid exact navigation road identity");
            ValidateExactPoints(source.points);roads.Add(new Road(source));
        }
        ids.Clear();foreach(var source in bake.lanes)
        {
            if(source==null||source.road<0||source.road>=roads.Count||source.index<0||source.index>=roads[source.road].LaneCount)throw new InvalidOperationException("Invalid exact lane road/index");
            ValidateExactPoints(source.points);var lane=new Lane(roads[source.road],source.forward,source.index,(Vector3[])source.points.Clone());
            if(lane.Id!=source.id||lane.Start!=source.start||lane.End!=source.end||!ids.Add(lane.Id))throw new InvalidOperationException("Exact lane ID/node roundtrip mismatch");
            lanes.Add(lane);
        }
        ids.Clear();foreach(var source in bake.movements)
        {
            if(source==null||source.from<0||source.from>=lanes.Count||source.to<0||source.to>=lanes.Count)throw new InvalidOperationException("Invalid exact movement lane references");
            ValidateExactPoints(source.points);var move=new Movement(lanes[source.from],lanes[source.to],source.direction,source.rule,(Vector3[])source.points.Clone());
            if(move.From.End!=move.To.Start||!ids.Add(move.Id))throw new InvalidOperationException("Exact movement topology/identity mismatch");
            moves.Add(move);
        }
        var result=new Network(roads,lanes,moves);
        if(string.IsNullOrEmpty(bake.networkGeometrySha256)||ExactNetworkDigest(result)!=bake.networkGeometrySha256)
            throw new InvalidOperationException("Exact navigation point-bit/edge digest differs from captured network");
        return result;
    }
    static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
    static void ValidateExactPoints(Vector3[] points)
    {
        if(points==null||points.Length<2)throw new InvalidOperationException("Exact navigation path incomplete");
        foreach(var p in points)if(!Finite(p.x)||!Finite(p.y)||!Finite(p.z))throw new InvalidOperationException("Exact navigation non-finite point");
    }
    public static string ExactNetworkDigest(Network network)
    {
        using(var memory=new MemoryStream())using(var writer=new BinaryWriter(memory,Encoding.UTF8,true))
        {
            void Path(IReadOnlyList<Vector3> points){writer.Write(points.Count);foreach(var p in points){writer.Write(p.x);writer.Write(p.y);writer.Write(p.z);}}
            writer.Write(network.Roads.Count);foreach(var r in network.Roads){writer.Write(r.Id);writer.Write(r.SourceId);writer.Write(r.Start);writer.Write(r.End);writer.Write((int)r.Kind);writer.Write(r.Width);writer.Write(r.LaneWidth);writer.Write(r.LaneCount);writer.Write(r.OneWay);Path(r.Points);}
            writer.Write(network.Lanes.Count);foreach(var l in network.Lanes){writer.Write(l.Id);writer.Write(l.Road.Id);writer.Write(l.Start);writer.Write(l.End);writer.Write(l.Forward);writer.Write(l.Index);Path(l.Points);}
            writer.Write(network.Movements.Count);foreach(var m in network.Movements){writer.Write(m.Id);writer.Write(m.From.Id);writer.Write(m.To.Id);writer.Write((int)m.Direction);writer.Write((int)m.Rule);Path(m.Points);}
            writer.Flush();return ExactSha(memory.ToArray());
        }
    }
    public static string ExactSha(byte[] value){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(value)).Replace("-","").ToLowerInvariant();}
    public static string ExactInputsDigest(ExactInputManifest input)
        => ExactInputsDigest(input,input.sourcePins);

    static string ExactInputsDigest(ExactInputManifest input,IEnumerable<ExactInputPin> sourcePins)
    {
        var rows=new List<string>();foreach(var p in sourcePins)rows.Add("source|"+p.path+"|"+p.sha256+"\n");
        foreach(var p in input.runtimePins)rows.Add("runtime|"+p.resource+"|"+p.sha256+"\n");rows.Sort(StringComparer.Ordinal);
        rows.Add("poi|"+input.poiLayoutRevision+"\nstock|"+input.originalBuildingStockHash+"\nmap|"+input.mapSha256+"\nbinding|"+input.bindingSha256+"\nprofile|"+input.profileInputsSha256+"\nmode|"+input.worldMode+"\nurban|"+input.urbanGeometrySha256+"\nplacement|"+input.urbanPlacementSha256+"\npolicy|"+input.urbanPolicyVersion+"\nparcels|"+input.urbanParcelCount+"\nbuildings|"+input.urbanBuildingCount+"\npalette|"+input.urbanPaletteSize+"\n");
        return ExactSha(Encoding.UTF8.GetBytes(string.Concat(rows)));
    }

    public static string CurrentUrbanPlacementDigest()
    {
        return NeonMapUrbanLayout.Shared.BuildingSha256;
    }
#if UNITY_EDITOR
    // Explicit producer inventory shared by capture and validation. Gameplay,
    // HUD, camera, economy, saves and Editor test entry points are outside it.
    internal static IReadOnlyList<string> ExactNavigationSourcePaths { get; } = Array.AsReadOnly(new[]
    {
        "Assets/Editor/OpenWorld/NeonExactNavigationValidation.cs", // Captures the collider-certified graph.
        "Assets/Editor/OpenWorld/NeonExactRoadProfileBaker.cs",
        "Assets/Scripts/NeonRidge/NeonRidgeCircuit.cs",
        "Assets/Scripts/NeonRidge/NeonRidgeEntrance.cs",
        "Assets/Scripts/NeonRing/NeonRingCircuit.cs",
        "Assets/Scripts/NeonRing/NeonRingSite.cs",
        "Assets/Scripts/OpenWorld/NeonDestinations.Build.cs",
        "Assets/Scripts/OpenWorld/NeonDestinations.Harbor.cs",
        "Assets/Scripts/OpenWorld/NeonDestinations.cs",
        "Assets/Scripts/OpenWorld/NeonEastLink.cs",
        "Assets/Scripts/OpenWorld/NeonEuropeanRingRoads.cs",
        "Assets/Scripts/OpenWorld/NeonEuropeanRoadNetwork.CachedRepair.cs",
        "Assets/Scripts/OpenWorld/NeonEuropeanRoadNetwork.ClosedSeams.cs",
        "Assets/Scripts/OpenWorld/NeonEuropeanRoadNetwork.DestinationPorts.cs",
        "Assets/Scripts/OpenWorld/NeonEuropeanRoadNetwork.ExactContinuity.cs",
        "Assets/Scripts/OpenWorld/NeonEuropeanRoadNetwork.ExactMap.cs",
        "Assets/Scripts/OpenWorld/NeonEuropeanRoadNetwork.MasterPlanRoundabouts.cs",
        "Assets/Scripts/OpenWorld/NeonEuropeanRoadNetwork.NativeMapOnly.cs",
        "Assets/Scripts/OpenWorld/NeonEuropeanRoadNetwork.Round877.cs",
        "Assets/Scripts/OpenWorld/NeonEuropeanRoadNetwork.RoundaboutJunctions.cs",
        "Assets/Scripts/OpenWorld/NeonEuropeanRoadNetwork.Stations.cs",
        "Assets/Scripts/OpenWorld/NeonEuropeanRoadNetwork.cs",
        "Assets/Scripts/OpenWorld/NeonEuropeanSuzukaRoads.cs",
        "Assets/Scripts/OpenWorld/NeonExactBuildingLayout.cs",
        "Assets/Scripts/OpenWorld/NeonExactCloverConnections.cs",
        "Assets/Scripts/OpenWorld/NeonExactCloverNeighbourPorts.cs",
        "Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs",
        "Assets/Scripts/OpenWorld/NeonExactNativeBandConnections.cs",
        "Assets/Scripts/OpenWorld/NeonExactNavigationBake.cs",
        "Assets/Scripts/OpenWorld/NeonExactPoiLayout.cs",
        "Assets/Scripts/OpenWorld/NeonExactPrivateAccess.cs",
        "Assets/Scripts/OpenWorld/NeonExactRoadEdgeOwner.cs",
        "Assets/Scripts/OpenWorld/NeonExactRoadLayout.cs",
        "Assets/Scripts/OpenWorld/NeonExactRoadProfileBuilder.cs",
        "Assets/Scripts/OpenWorld/NeonExactRoadProfiles.cs",
        "Assets/Scripts/OpenWorld/NeonExactRoadWorld.ChunkPreparation.cs",
        "Assets/Scripts/OpenWorld/NeonExactRoadWorld.Fringe.cs",
        "Assets/Scripts/OpenWorld/NeonExactRoadWorld.IncrementalReconciliation.cs",
        "Assets/Scripts/OpenWorld/NeonExactRoadWorld.ReferenceJunctionFlares.cs",
        "Assets/Scripts/OpenWorld/NeonExactRoadWorld.StreamedBuild.cs",
        "Assets/Scripts/OpenWorld/NeonExactRoadWorld.Support.cs",
        "Assets/Scripts/OpenWorld/NeonExactRoadWorld.cs",
        "Assets/Scripts/OpenWorld/NeonExactRoundabouts.cs",
        "Assets/Scripts/OpenWorld/NeonExactWorldFringe.cs",
        "Assets/Scripts/OpenWorld/NeonFontanellesHouse.cs",
        "Assets/Scripts/OpenWorld/NeonMapDestinationAccess.cs",
        "Assets/Scripts/OpenWorld/NeonMapFastTravelTargets.cs",
        "Assets/Scripts/OpenWorld/NeonMapRebuildMode.cs",
        "Assets/Scripts/OpenWorld/NeonMapRoadReferences.cs",
        "Assets/Scripts/OpenWorld/NeonMasterPlan.cs",
        "Assets/Scripts/OpenWorld/NeonMasterPlanRoundabouts.cs",
        "Assets/Scripts/OpenWorld/NeonMotorsportTurningHead.cs",
        "Assets/Scripts/OpenWorld/NeonOpenWorldRoads.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5A2RegionalRoads.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5A2WorldRoadGraph.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5A3Highway.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5A3MountainRoad.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5A3ResidentialRoads.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5A3RoadGraph.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5AIntegration.cs",
        "Assets/Scripts/OpenWorld/NeonPhase5ARoadNetwork.cs",
        "Assets/Scripts/OpenWorld/NeonReferenceRoadSourceInventory.cs",
        "Assets/Scripts/OpenWorld/NeonReferenceWorldRevision.cs",
        "Assets/Scripts/OpenWorld/NeonRoadGrounding.cs",
        "Assets/Scripts/OpenWorld/NeonTuningWorkshop.cs",
        "Assets/Scripts/OpenWorld/NeonVehicleTurnGeometry.cs",
        "Assets/Scripts/OpenWorld/NeonWorldBounds.cs",
        "Assets/Scripts/OpenWorld/NeonWorldExpansionPlan.MasterPlanRoads.cs",
        "Assets/Scripts/OpenWorld/NeonWorldExpansionPlan.cs",
        "Assets/Scripts/OpenWorld/OpenWorldLandscape.cs",
        "Assets/Scripts/Suzuka/NeonSuzukaCircuit.cs",
        "Assets/Scripts/Suzuka/NeonSuzukaData.cs"
    });

    static readonly HashSet<string> exactNavigationSources = new HashSet<string>(ExactNavigationSourcePaths,StringComparer.Ordinal);

    // Preserve the full saved digest for manifest/activation integrity. Older
    // manifests have surplus pins, so compare only producer pins for freshness.
    internal static string ExactProducerInputsDigest(ExactInputManifest input) =>
        ExactInputsDigest(input,input.sourcePins.FindAll(pin=>exactNavigationSources.Contains(pin.path)));

    static void ValidateExactNavigationSources(List<ExactInputPin> pins)
    {
        var producerPins=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var pin in pins)
            if(exactNavigationSources.Contains(pin.path) && !producerPins.TryAdd(pin.path,pin.sha256))
                throw new InvalidOperationException("Duplicate exact navigation producer pin: "+pin.path);
        foreach(string path in ExactNavigationSourcePaths)
            if(!producerPins.TryGetValue(path,out string hash)||!File.Exists(path)||ExactSha(File.ReadAllBytes(path))!=hash)
                throw new InvalidOperationException("Stale or missing exact navigation producer: "+path);
    }

    static void ValidateMeditationAccess(NeonExactNavigationBake asset)
    {
        var access=Array.FindAll(asset.roads??Array.Empty<NeonExactNavigationBake.RoadData>(),
            road=>road!=null&&road.sourceId=="access:meditation");
        foreach(var anchor in NeonExactPoiLayout.MeditationAccessPoints)
            if(!Array.Exists(access,road=>road.points!=null&&Array.Exists(road.points,point=>(point-anchor).sqrMagnitude<.000001f)))
                throw new InvalidOperationException("Stale exact navigation driveway: access:meditation");
    }

    public static IEnumerable<string> ExactRuntimeInputFiles()
    {
        foreach(string path in Directory.GetFiles("Assets/Resources/NeonMap","*",SearchOption.AllDirectories))
        {
            string extension=Path.GetExtension(path);if(extension!=".txt"&&extension!=".json")continue;
            string file=Path.GetFileName(path);if(file!="ExactRoadAcceptance.json"&&file!="ExactNavigationInputs.json"&&file!="ExactNavigationCandidateEvidence.json")yield return path;
        }
        if(NeonReferenceWorldRevision.Enabled)
        {
            const string definition="Assets/Resources/NeonReferenceWorld/Definition.json";
            if(!File.Exists(definition))throw new InvalidOperationException("Current authored world revision definition missing");
            yield return definition;
        }
    }
#endif
}
