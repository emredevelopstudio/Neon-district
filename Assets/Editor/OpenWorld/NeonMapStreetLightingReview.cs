#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class NeonMapStreetLightingReview
{
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Strassenbeleuchtung";
    [Serializable] public sealed class Pose
    {public string id,lineId;public double sourceStation;public int side,chunkX,chunkZ;public Vector3 foot,roadPoint;public float scale,yaw;}
    [Serializable] public sealed class Rejection
    {public string id,lineId,reason;public double sourceStation;public Vector2 foot;}
    [Serializable] public sealed class Source
    {public string lineId,@class;public int candidates,accepted,rejected;}
    [Serializable] public sealed class Model
    {public string sourceName;public long nearTriangles,middleTriangles,farTriangles;public int subMeshes;}
    [Serializable] public sealed class Report
    {
        public string utc,mapSha256,parserSha256,profileHash,urbanSha256,placementSha256,sourceResource,sourceGltfSha256,sourceBinSha256,sourceManifestSha256;
        public bool placementAndAssetGeometryPass,performanceMeasured=false,performancePass=false,nightVisualReviewPassed=false;
        public string scope="Original native band stations only; actual PBR model vertex containment plus conservative complete model footprint outside native asphalt/sidewalks. Original ground/POI/destination mouths, visible circuit surfaces, urban buildings and native intersections are masked. GPU/CPU/frame pacing, HDR night appearance and real light overlap require a subsequent PlayMode/Windows measurement. Lamps create no per-fixture collider or hierarchy.";
        public int policy,nativeLines,nativeSegments,sourceCandidates,accepted,rejected,intersectionContacts,maximumVisibleInstances,maximumRealLights,shadowCastingRealLights=0,perFixtureGameObjects=0;
        public int actualSourceVerticesChecked,modelParts,placementFailures;
        public List<Pose> fixtures=new List<Pose>();public List<Rejection> rejections=new List<Rejection>();public List<Source> sources=new List<Source>();public List<Model> models=new List<Model>();public List<string> failures=new List<string>();
    }
    public static Report Export()
    {
        bool force=NeonExactRoadWorld.AuditForce;var report=new Report{utc=DateTime.UtcNow.ToString("o"),policy=NeonMapStreetFurniturePlan.PolicyVersion,sourceResource=NeonMapStreetLampBank.SourceResource,maximumVisibleInstances=NeonMapStreetLighting.MaximumVisibleInstances,maximumRealLights=NeonMapStreetLighting.MaximumRealLights};Directory.CreateDirectory(Folder);
        try
        {
            NeonExactRoadWorld.AuditForce=true;var source=NeonMapStreetFurniturePlan.Prepare();var bank=AssetDatabase.LoadAssetAtPath<NeonMapStreetLampBank>(NeonMapStreetLampBank.CandidatePath)??Resources.Load<NeonMapStreetLampBank>(NeonMapStreetLampBank.ResourcePath);
            report.mapSha256=source.MapSha256;report.parserSha256=source.ParserSha256;report.profileHash=source.ProfileHash;report.urbanSha256=source.UrbanSha256;report.placementSha256=source.PlacementSha256;report.nativeLines=source.NativeLines;report.nativeSegments=source.NativeSegments;report.sourceCandidates=source.Candidates;report.accepted=source.Accepted;report.rejected=source.Rejected;report.intersectionContacts=source.Junctions.Count;
            if(bank==null)report.failures.Add("Actual imported-model/LOD candidate bank not baked");
            else
            {
                report.sourceGltfSha256=bank.sourceGltfSha256;report.sourceBinSha256=bank.sourceBinSha256;report.sourceManifestSha256=bank.sourceManifestSha256;report.modelParts=bank.parts.Length;
                foreach(var part in bank.parts)
                {
                    report.models.Add(new Model{sourceName=part.sourceName,nearTriangles=part.nearTriangles,middleTriangles=part.middleTriangles,farTriangles=part.farTriangles,subMeshes=part.near.subMeshCount});
                    if(part.middleTriangles>part.nearTriangles||part.farTriangles>part.middleTriangles)report.failures.Add(part.sourceName+": native LOD counts increase");
                    if(part.day.Length!=part.near.subMeshCount||part.night.Length!=part.near.subMeshCount)report.failures.Add(part.sourceName+": material/submesh binding mismatch");
                    NeonExactPoiPlayModeAudit.ReadWorldMesh(part.near,nullTransform,out var vertices,out _);
                    foreach(var vertex in vertices)
                    {
                        Vector3 actual=part.rootFromMesh.MultiplyPoint3x4(vertex);report.actualSourceVerticesChecked++;
                        if(new Vector2(actual.x,actual.z).magnitude>NeonMapStreetFurniturePlan.MaximumSourceModelRadius+.00001f)report.failures.Add(part.sourceName+": original actual vertex exceeds policy radius");
                    }
                }
            }
            var roads=NeonExactRoadLayout.Shared;var seen=new HashSet<string>();
            foreach(var fixture in source.Fixtures)
            {
                report.fixtures.Add(new Pose{id=fixture.Id,lineId=fixture.LineId,sourceStation=fixture.Station,side=fixture.Side,foot=fixture.Foot,roadPoint=fixture.RoadPoint,scale=fixture.Scale,yaw=fixture.Yaw,chunkX=fixture.ChunkX,chunkZ=fixture.ChunkZ});
                if(!seen.Add(fixture.Id)){report.placementFailures++;report.failures.Add("Duplicate fixture ID: "+fixture.Id);}
                float radius=NeonMapStreetFurniturePlan.MaximumSourceModelRadius*fixture.Scale;
                if(!roads.CorridorClear(new Vector2(fixture.Foot.x,fixture.Foot.z),Vector2.one*(2*radius),0,.599f,out _,true)){report.placementFailures++;report.failures.Add(fixture.Id+": complete model footprint enters native public corridor");}
            }
            foreach(var attempt in source.Attempts)if(attempt.Rejection!=null)report.rejections.Add(new Rejection{id=attempt.Id,lineId=attempt.LineId,sourceStation=attempt.Station,foot=attempt.Foot,reason=attempt.Rejection});
            foreach(var line in source.Lines)report.sources.Add(new Source{lineId=line.LineId,@class=line.Class,candidates=line.Candidates,accepted=line.Accepted,rejected=line.Rejected});
            if(source.Lines.Count!=source.NativeLines)report.failures.Add("Source coverage ledger omitted a native road");
        }
        finally
        {
            if(identity!=null){UnityEngine.Object.DestroyImmediate(identity);identity=null;}
            NeonExactRoadWorld.AuditForce=force;report.placementAndAssetGeometryPass=report.failures.Count==0&&report.placementFailures==0;
            File.WriteAllText(Path.Combine(Folder,"Native-Lampen-Platzierungspruefung.json"),JsonUtility.ToJson(report,true));
            File.WriteAllText(Path.Combine(Folder,"Native-Lampen-Platzierungspruefung.txt"),"Native road sources="+report.nativeLines+"; station/side candidates="+report.sourceCandidates+"; accepted="+report.accepted+"; rejected="+report.rejected+"; actual native intersection contacts="+report.intersectionContacts+"; actual imported model vertices checked="+report.actualSourceVerticesChecked+"; geometry placement PASS="+report.placementAndAssetGeometryPass+"\nLimits: max96 visible instanced fixtures, max4 real spotlights globally, zero street-light shadows, zero per-fixture hierarchies/colliders. Instancing/material/LOD draw counters are runtime telemetry, not FPS evidence. Night visual review, gameplay drive and FPS measurements remain outstanding.\n");
        }
        return report;
    }
    static GameObject identity;
    static Transform nullTransform{get{if(identity==null)identity=new GameObject("TEMP street lamp model identity");return identity.transform;}}
    public static void BakeAndReview(){if(AssetDatabase.LoadAssetAtPath<NeonMapStreetLampBank>(NeonMapStreetLampBank.CandidatePath)==null)NeonMapStreetLampBankBake.BakeCandidate();var result=Export();Debug.Log("NATIVE STREET LAMPS geometry="+result.placementAndAssetGeometryPass+"; no FPS/night visual pass");}
    // Explicit coordinated publication after the review. This copies only the
    // newly created candidate bank/subassets, never the original glTF/materials.
    public static void PublishGeometryReviewedBank()
    {
        BakeAndReview();var result=Export();if(!result.placementAndAssetGeometryPass)throw new InvalidOperationException("Native lamp placement/model geometry has unresolved issues");
        const string target="Assets/Resources/NeonMap/StreetLampBank.asset";
        if(AssetDatabase.LoadMainAssetAtPath(target)!=null)throw new InvalidOperationException("Existing runtime lamp bank retained; explicit revision required");
        if(!AssetDatabase.CopyAsset(NeonMapStreetLampBank.CandidatePath,target))throw new InvalidOperationException("Could not copy own reviewed lamp bank");
        var bank=AssetDatabase.LoadAssetAtPath<NeonMapStreetLampBank>(target);bank.approvedForRuntime=true;EditorUtility.SetDirty(bank);AssetDatabase.SaveAssets();
        Debug.Log("Native lamp geometry-reviewed bank published for runtime integration; performanceMeasured=false and night visual review still required");
    }
}
#endif
