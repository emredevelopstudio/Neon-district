#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class NeonExactNavigationValidation
{
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Navigation";
    [Serializable] sealed class Failure { public string id,reason;public Vector3 at; }
    [Serializable] sealed class UnsupportedSource
    {public string sourceId;public int laneSamples,movementSamples;public Vector3 firstWitness;}
    [Serializable] sealed class PrivateAccessCheck
    {
        public string destinationId,sourceId;
        public int lanes,movements,asphaltSamples,failedSamples,reachableLanes,returnableLanes;
        public float maximumGrade;
        public bool surfacePassed;
        public Vector3 firstUnsupported;
    }
    [Serializable] sealed class PrivateAccessReport
    {
        public string utc,sourceRevision,networkGeometrySha256;
        public string scope="All five existing destination access sources, including the Driftkai route on original courtyard asphalt. Actual generated MeshCollider centre/wheel-row probes; no added surface and no physical vehicle-drive acceptance. Directed reachability is reported separately from surface support.";
        public bool passed,physicalVehicleDrive=false;
        public List<PrivateAccessCheck> destinations=new List<PrivateAccessCheck>();
    }
    [Serializable] sealed class RoadRecord
    {public string id,sourceId,start,end,kind;public bool oneWay;public float width;public Vector3[] points;}
    [Serializable] sealed class LaneRecord
    {public string id,roadId,start,end;public bool forward;public int index;public Vector3 from,to;}
    [Serializable] sealed class MovementRecord {public string from,to,turn,rule;}
    [Serializable] sealed class GraphRecord
    {public string utc,mapSha256;public List<RoadRecord> roads=new List<RoadRecord>();public List<LaneRecord> lanes=new List<LaneRecord>();public List<MovementRecord> movements=new List<MovementRecord>();}
    [Serializable] sealed class Report
    {
        public bool passed,physicalVehicleDrive=false;
        public string sourceRevision,networkGeometrySha256;
        public string utc,scope="Actual generated road colliders, shared GPS/AI graph, directed reachability and lane/movement surface samples. Separate from a physical vehicle drive, scenery/POI collision audit and FPS.";
        public int roadChunks,roads,lanes,movements,mapLanes,reachableMapLanes,returnableMapLanes,asphaltSamples,failedSamples;
        public float maximumMapLaneGrade;
        public string steepestMapLane;
        public Vector3 steepestMapPosition;
        public List<Failure> failures=new List<Failure>();
        public List<string> unreachableMapLaneIds=new List<string>(),unreturnableMapLaneIds=new List<string>();
        public List<UnsupportedSource> unsupportedSources=new List<UnsupportedSource>();
    }
    static Report report;
    static readonly Dictionary<string,UnsupportedSource> unsupported=new Dictionary<string,UnsupportedSource>();
    static readonly List<Collider> asphalt=new List<Collider>();
    static readonly Dictionary<Vector2Int,List<Collider>> index=new Dictionary<Vector2Int,List<Collider>>();
    static Vector2Int Cell(Vector3 p)=>new Vector2Int(Mathf.FloorToInt(p.x/100f),Mathf.FloorToInt(p.z/100f));
    public static void Run()
    {
        try{Validate();if(Application.isBatchMode)EditorApplication.Exit(report.passed?0:1);}
        catch(Exception error){Debug.LogException(error);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void ExportNetwork()
    {
        Directory.CreateDirectory(Folder);report=new Report{utc=DateTime.UtcNow.ToString("o")};
        bool roadForce=NeonExactRoadWorld.AuditForce,buildingForce=NeonExactBuildingLayout.AuditForce,poiForce=NeonExactPoiLayout.AuditForce;
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactBuildingLayout.AuditForce=true;NeonExactPoiLayout.AuditForce=true;
            NeonWorldExpansionPlan.PrepareExactBuildings();
            var timing=System.Diagnostics.Stopwatch.StartNew();var network=NeonEuropeanRoadNetwork.Build();timing.Stop();NeonExactNavigationStationsAudit.Export();ExportGraph(network);NeonExactTerminalGpsAudit.Export(network);NeonExactNavigationBakeTool.CapturePreviewFromNetwork(network);
            Debug.Log("EXACT GRAPH SNAPSHOT roads="+network.Roads.Count+" lanes="+network.Lanes.Count+" movements="+network.Movements.Count+" buildMilliseconds="+timing.ElapsedMilliseconds+"; no acceptance granted by inventory");
        }
        finally{NeonExactRoadWorld.AuditForce=roadForce;NeonExactBuildingLayout.AuditForce=buildingForce;NeonExactPoiLayout.AuditForce=poiForce;}
    }
    public static void Validate()=>ValidateInternal(null,null);
    public static void ValidateCachedCandidate()=>ValidateCachedCandidateFrom("Assets/Resources/NeonMap/ExactNavigationBake.asset",null);
    public static void ValidateCachedCandidateFrom(string assetPath,string expectedDigest)
    {
        var parent=UnityEditor.AssetDatabase.LoadAssetAtPath<NeonExactNavigationBake>(assetPath);
        if(parent==null)throw new InvalidOperationException("An explicit owned parent candidate snapshot is required: "+assetPath);
        ValidateInternal(parent,expectedDigest??parent.networkGeometrySha256);
    }
    static void ValidateInternal(NeonExactNavigationBake parent,string expectedDigest)
    {
        Directory.CreateDirectory(Folder);report=new Report{utc=DateTime.UtcNow.ToString("o")};
        bool roadForce=NeonExactRoadWorld.AuditForce,buildingForce=NeonExactBuildingLayout.AuditForce,poiForce=NeonExactPoiLayout.AuditForce;
        GameObject root=null;Scene preview=default;asphalt.Clear();index.Clear();unsupported.Clear();
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactBuildingLayout.AuditForce=true;NeonExactPoiLayout.AuditForce=true;
            if(NeonMapRebuildMode.Enabled)NeonMapUrbanLayout.Prepare();else NeonWorldExpansionPlan.PrepareExactBuildings();
            root=new GameObject("TEMP exact navigation real road surfaces");
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)if(NeonWorldBounds.StreamsChunk(x,z))
            {
                var owner=new GameObject("Road audit "+x+","+z);owner.transform.SetParent(root.transform,false);
                NeonOpenWorldRoads.BuildChunk(owner.transform,x,z,NeonRoadSurface.Shared,NeonRoadSurface.WhitePaint);
                if(!NeonMapRebuildMode.Enabled)
                {
                    NeonPhase5A3ResidentialRoads.BuildChunk(owner.transform,x,z,NeonRoadSurface.Shared,NeonLandscapeSurface.Paving,NeonRoadSurface.WhitePaint);
                    if(x==NeonPhase5AIntegration.ChunkX&&z==NeonPhase5AIntegration.ChunkZ)
                        NeonPhase5ARoadMeshes.Build(NeonPhase5AIntegration.PilotNetwork,owner.transform,NeonRoadSurface.Shared,NeonLandscapeSurface.Paving,NeonRoadSurface.WhitePaint,true);
                    var steps=NeonExactRoadWorld.Build(owner.transform,x,z);try{while(steps.MoveNext()){}}finally{(steps as IDisposable)?.Dispose();}
                }
                report.roadChunks++;
                Debug.Log("EXACT NAVIGATION built actual road chunk "+x+","+z+" ("+report.roadChunks+")");
            }
            NeonExactPrivateAccess.Build(root.transform);
            NeonExactWorldFringe.BuildAllForAudit(root.transform);
            if(NeonMapRebuildMode.Enabled)
            {
                var ring=new GameObject("Original Neon Ring audit");ring.transform.SetParent(root.transform,false);
                ring.AddComponent<NeonRingCircuit>().Build(NeonRoadSurface.Shared);
                var suzuka=new GameObject("Original Suzuka audit");suzuka.transform.SetParent(root.transform,false);
                suzuka.AddComponent<NeonSuzukaCircuit>().Build();
                // Existing private destination surfaces, with their original IDs.
                for(int z=0;z<10;z++)for(int x=0;x<10;x++)if(NeonWorldBounds.StreamsChunk(x,z))NeonDestinations.BuildChunk(root.transform,x,z);
                NeonExactRoadWorld.OpenLegacySurfaces(root.transform);
            }
            else
            {
                preview=EditorSceneManager.OpenPreviewScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");bool foundSceneRoad=false;
                foreach(var sceneRoot in preview.GetRootGameObjects())foreach(var collider in sceneRoot.GetComponentsInChildren<Collider>(true))
                    if(collider.name=="Original workshop road"){var copy=UnityEngine.Object.Instantiate(collider.gameObject,root.transform,true);copy.name=collider.name;foundSceneRoad=true;}
                Require(foundSceneRoad,"Actual original public scene road exists");
            }
            Physics.SyncTransforms();
            foreach(var collider in root.GetComponentsInChildren<Collider>())if(NeonRoadFastTravel.IsRoadSurface(collider))
            {
                asphalt.Add(collider);Bounds b=collider.bounds;var lo=Cell(b.min);var hi=Cell(b.max);
                for(int z=lo.y;z<=hi.y;z++)for(int x=lo.x;x<=hi.x;x++)
                {var key=new Vector2Int(x,z);if(!index.TryGetValue(key,out var list))index.Add(key,list=new List<Collider>());list.Add(collider);}
            }
            Physics.SyncTransforms();
            NeonEuropeanRoadNetwork.Network network;
            if(parent==null)
            {
                network=NeonEuropeanRoadNetwork.Build();NeonExactNavigationStationsAudit.Export();
                if(NeonReferenceWorldRevision.Enabled)
                {
                    network=NeonEuropeanRoadNetwork.CertifyFreshReferenceNetworkForAudit(network,NeonExactNavigationBakeTool.SourceRevision(),Supported,out var freshCertification);
                    File.WriteAllText(Path.Combine(Folder,"Current-Reference-Fresh-Network-Certification.json"),JsonUtility.ToJson(freshCertification,true));
                }
            }
            else
            {
                network=NeonEuropeanRoadNetwork.RepairMeasuredCandidateForAudit(parent,expectedDigest,Supported,out var repair);
                File.WriteAllText(Path.Combine(Folder,"Cache-Neupruefung-Bewegungen.json"),JsonUtility.ToJson(repair,true));
                Debug.Log("EXACT CACHED CANDIDATE REPAIR roads="+repair.roadsAfter+" privatePorts="+repair.privatePorts+" arcs="+repair.arcMovements+" laneCentre="+repair.laneCentreMovements+" unresolved="+repair.unresolved.Count+"; fresh collider/GPS checks follow, QA_PENDING");
            }
            report.roads=network.Roads.Count;report.lanes=network.Lanes.Count;report.movements=network.Movements.Count;
            NeonExactFringeValidation.Export(network,root.transform);
            if(NeonMapRebuildMode.Enabled){NeonMapRoadReferenceAudit.Export(network,root.transform);NeonExactCloverValidation.Export(network,root.transform);}
            ExportGraph(network);NeonExactTerminalGpsAudit.Export(network);
            report.sourceRevision=NeonExactNavigationBakeTool.SourceRevision();report.networkGeometrySha256=NeonExactNavigationBakeTool.GeometrySha256(network);
            if(NeonReferenceWorldRevision.Enabled)
            {
                var driftkaiEnvelope=NeonDriftkaiObstacleEnvelopeAudit.Validate(network,asphalt,report.sourceRevision,report.networkGeometrySha256);
                if(!driftkaiEnvelope.passed)Fail("access:destination:driftkai:forecourt-envelope",driftkaiEnvelope.failureReason,driftkaiEnvelope.firstBlockedQueryCentre);
            }
            NeonExactNavigationBakeTool.CapturePreviewFromNetwork(network);
            var outgoing=new Dictionary<NeonEuropeanRoadNetwork.Lane,List<NeonEuropeanRoadNetwork.Lane>>();
            var incoming=new Dictionary<NeonEuropeanRoadNetwork.Lane,List<NeonEuropeanRoadNetwork.Lane>>();
            foreach(var m in network.Movements){Add(outgoing,m.From,m.To);Add(incoming,m.To,m.From);}
            var starts=new List<NeonEuropeanRoadNetwork.Lane>();foreach(var lane in network.Lanes)if(lane.Road.SourceId=="access:home")starts.Add(lane);
            Require(starts.Count>0,"Home private access is registered in the shared network");
            var reachable=Reach(starts,outgoing);var reverse=Reach(starts,incoming);
            foreach(var lane in network.Lanes)if(lane.Road.SourceId.StartsWith("map:",StringComparison.Ordinal))
            {
                report.mapLanes++;if(reachable.Contains(lane))report.reachableMapLanes++;else {report.unreachableMapLaneIds.Add(lane.Id);Fail(lane.Id,"No directed route from home access",lane.Points[0]);}
                if(reverse.Contains(lane))report.returnableMapLanes++;else {report.unreturnableMapLaneIds.Add(lane.Id);Fail(lane.Id,"No directed route back to home access",lane.Points[0]);}
                CheckPath(lane.Id,lane.Points,true);
            }
            foreach(var movement in network.Movements)if(movement.From.Road.SourceId.StartsWith("map:",StringComparison.Ordinal)||movement.To.Road.SourceId.StartsWith("map:",StringComparison.Ordinal))CheckPath(movement.Id,movement.Points,false);
            var privateAccess=new PrivateAccessReport{utc=report.utc,sourceRevision=report.sourceRevision,networkGeometrySha256=report.networkGeometrySha256,passed=true};
            foreach(var site in NeonDestinations.All)
            {
                var check=new PrivateAccessCheck{destinationId=site.Id,sourceId=site.RoadId};privateAccess.destinations.Add(check);
                foreach(var lane in network.Lanes)if(lane.Road.SourceId==site.RoadId)
                {
                    check.lanes++;if(reachable.Contains(lane))check.reachableLanes++;if(reverse.Contains(lane))check.returnableLanes++;
                    CheckPath(lane.Id,lane.Points,true,check);
                }
                foreach(var movement in network.Movements)if(movement.From.Road.SourceId==site.RoadId||movement.To.Road.SourceId==site.RoadId)
                {check.movements++;CheckPath(movement.Id,movement.Points,false,check);}
                check.surfacePassed=check.lanes>0&&check.failedSamples==0;
                if(check.lanes==0)Fail(site.RoadId,"Existing destination access source has no actual navigation lanes",site.RoadStart);
                privateAccess.passed&=check.surfacePassed;
            }
            File.WriteAllText(Path.Combine(Folder,"Tatsaechliche-5-Zielzufahrten.json"),JsonUtility.ToJson(privateAccess,true));
            if(report.maximumMapLaneGrade>.12f)Fail(report.steepestMapLane,"Street grade exceeds 12 percent",report.steepestMapPosition);
            report.unsupportedSources.AddRange(unsupported.Values);report.unsupportedSources.Sort((a,b)=>(b.laneSamples+b.movementSamples).CompareTo(a.laneSamples+a.movementSamples));
            report.passed=report.failures.Count==0;Save();
            if(report.passed)NeonExactNavigationBakeTool.CaptureAcceptedFromNetwork(network,Path.Combine(Folder,"GPS-KI-Echte-Strassen-Pruefung.json"));
            Debug.Log("EXACT NAVIGATION "+(report.passed?"PASS":"FAIL")+" mapLanes="+report.mapLanes+" reachable="+report.reachableMapLanes+" returnable="+report.returnableMapLanes+" samples="+report.asphaltSamples+" failed="+report.failedSamples+" maxGrade="+report.maximumMapLaneGrade);
        }
        finally
        {
            if(root!=null)UnityEngine.Object.DestroyImmediate(root);asphalt.Clear();index.Clear();
            if(preview.IsValid())EditorSceneManager.ClosePreviewScene(preview);
            NeonExactRoadWorld.AuditForce=roadForce;NeonExactBuildingLayout.AuditForce=buildingForce;NeonExactPoiLayout.AuditForce=poiForce;
            Save();
        }
    }
    static void Add(Dictionary<NeonEuropeanRoadNetwork.Lane,List<NeonEuropeanRoadNetwork.Lane>> map,NeonEuropeanRoadNetwork.Lane a,NeonEuropeanRoadNetwork.Lane b)
    {if(!map.TryGetValue(a,out var list))map.Add(a,list=new List<NeonEuropeanRoadNetwork.Lane>());list.Add(b);}
    static void ExportGraph(NeonEuropeanRoadNetwork.Network network)
    {
        var graph=new GraphRecord{utc=report.utc,mapSha256=NeonExactRoadLayout.Shared.SourceMapSha256};
        foreach(var road in network.Roads)
        {
            var points=new Vector3[road.Points.Count];for(int i=0;i<points.Length;i++)points[i]=road.Points[i];
            graph.roads.Add(new RoadRecord{id=road.Id,sourceId=road.SourceId,start=road.Start,end=road.End,kind=road.Kind.ToString(),oneWay=road.OneWay,width=road.Width,points=points});
        }
        foreach(var lane in network.Lanes)graph.lanes.Add(new LaneRecord{id=lane.Id,roadId=lane.Road.Id,start=lane.Start,end=lane.End,forward=lane.Forward,index=lane.Index,from=lane.Points[0],to=lane.Points[lane.Points.Count-1]});
        foreach(var movement in network.Movements)graph.movements.Add(new MovementRecord{from=movement.From.Id,to=movement.To.Id,turn=movement.Direction.ToString(),rule=movement.Rule.ToString()});
        File.WriteAllText(Path.Combine(Folder,"Tatsaechlicher-GPS-KI-Graph.json"),JsonUtility.ToJson(graph,true));
    }
    static HashSet<NeonEuropeanRoadNetwork.Lane> Reach(List<NeonEuropeanRoadNetwork.Lane> starts,Dictionary<NeonEuropeanRoadNetwork.Lane,List<NeonEuropeanRoadNetwork.Lane>> graph)
    {
        var result=new HashSet<NeonEuropeanRoadNetwork.Lane>(starts);var queue=new Queue<NeonEuropeanRoadNetwork.Lane>(starts);
        while(queue.Count>0){var next=queue.Dequeue();if(graph.TryGetValue(next,out var list))foreach(var lane in list)if(result.Add(lane))queue.Enqueue(lane);}return result;
    }
    static void CheckPath(string id,IReadOnlyList<Vector3> path,bool grade,PrivateAccessCheck privateAccess=null)
    {
        for(int i=1;i<path.Count;i++)
        {
            Vector3 a=path[i-1],b=path[i],delta=b-a;float length=new Vector2(delta.x,delta.z).magnitude;
            if(length<.001f)continue;
            if(grade&&privateAccess!=null)privateAccess.maximumGrade=Mathf.Max(privateAccess.maximumGrade,Mathf.Abs(delta.y)/length);
            if(grade&&privateAccess==null&&Mathf.Abs(delta.y)/length>report.maximumMapLaneGrade)
            {report.maximumMapLaneGrade=Mathf.Abs(delta.y)/length;report.steepestMapLane=id;report.steepestMapPosition=(a+b)*.5f;}
            int count=Mathf.Max(1,Mathf.CeilToInt(length/3f));Vector3 right=NeonEuropeanRoadNetwork.Right(delta);
            for(int step=0;step<=count;step++)foreach(float side in new[]{-.9f,0f,.9f})
            {
                Vector3 point=Vector3.Lerp(a,b,step/(float)count)+right*side;
                report.asphaltSamples++;
                if(privateAccess!=null)privateAccess.asphaltSamples++;
                if(!Supported(point))
                {
                    if(privateAccess!=null){if(privateAccess.failedSamples==0)privateAccess.firstUnsupported=point;privateAccess.failedSamples++;}
                    report.failedSamples++;Fail(id,"Real asphalt collider does not support this vehicle-width sample",point);
                    string source=id.Split('>')[0];int part=source.IndexOf(":part:",StringComparison.Ordinal);if(part>=0)source=source.Substring(0,part);
                    if(!unsupported.TryGetValue(source,out var countBySource)){countBySource=new UnsupportedSource{sourceId=source,firstWitness=point};unsupported.Add(source,countBySource);}
                    if(grade)countBySource.laneSamples++;else countBySource.movementSamples++;
                }
            }
        }
    }
    static bool Supported(Vector3 point)
    {
        if(!index.TryGetValue(Cell(point),out var list))return false;
        // The candidate lane already carries its actual surface Y. A surface
        // over 2m above it cannot satisfy the unchanged 40cm support tolerance.
        // Avoid millions of redundant analytic terrain/profile evaluations.
        var ray=new Ray(point+Vector3.up*2,Vector3.down);
        foreach(var c in list)if(c.Raycast(ray,out var hit,5)&&Mathf.Abs(hit.point.y-point.y)<.4f)return true;
        return false;
    }
    static void Fail(string id,string reason,Vector3 p){if(report.failures.Count<2000)report.failures.Add(new Failure{id=id,reason=reason,at=p});}
    static void Require(bool valid,string reason){if(!valid)throw new InvalidOperationException(reason);}
    static void Save(){if(report!=null)File.WriteAllText(Path.Combine(Folder,"GPS-KI-Echte-Strassen-Pruefung.json"),JsonUtility.ToJson(report,true));}
}
#endif
