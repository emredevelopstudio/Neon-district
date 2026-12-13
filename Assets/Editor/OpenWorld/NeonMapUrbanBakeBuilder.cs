#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Explicit post-audit publisher. Restoring this data avoids old neighbourhood
// construction and all offline parcel/template search in the Windows player.
public static class NeonMapUrbanBakeBuilder
{
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau";
    const string ParcelProof=Folder+"/Karten-Neubau-Bauflaechen-Pruefung.json";
    const string GeometryProof=Folder+"/Karten-Neubau-Ist-Mesh-Pruefung.json";
    [Serializable] sealed class CacheProof
    {
        public string utc,payloadSha256,parcelSha256,buildingSha256,sourceInputsSha256;
        public bool exactCompletePlacementRoundtrip,rawJsonIdentical,staticGeometryReviewed,vehicleDrivePassed=false,fpsMeasured=false,productionApproval=false;
        public int parcels,buildingRecords,placedBuildings,originalPlannerCallsDuringRestore=0;
        public long jsonBytes;public double restoreMilliseconds;public int fieldDifferences;
    }
    public static void PublishFromCurrentReview()
    {
        if(!NeonMapUrbanLayout.Ready)throw new InvalidOperationException("Prepare and review urban layout explicitly before publishing; the cache writer never starts a legacy planner");
        var layout=NeonMapUrbanLayout.Shared;var parcel=Read<NeonMapUrbanLayoutValidation.Report>(ParcelProof);
        var mesh=Read<NeonMapUrbanGeometryValidation.Report>(GeometryProof);
        RequireCurrentProof(layout,parcel,mesh);
        var data=layout.CaptureCompletePlacementData();var payload=JsonUtility.ToJson(data,false);
        var doc=new NeonMapUrbanLayout.BakeDocument{utc=DateTime.UtcNow.ToString("o"),sourceInputsSha256=NeonMapUrbanLayout.ReviewedBakeSourceInputsSha256(),
            payloadJson=payload,payloadSha256=NeonMapUrbanLayout.BakeSha256(payload),producerPins=ReadProducerPins(),
            parcelAuditSha256=FileHash(ParcelProof),actualMeshAuditSha256=FileHash(GeometryProof),
            sourceAndParcelReviewed=true,actualMeshColliderReviewed=true,reviewedBodyColliders=mesh.bodyColliders,
            reviewedUnsupportedColliders=mesh.unsupportedColliders,reviewedObstructionPairs=mesh.obstructionPairs};
        doc.producerPinsSha256=NeonMapUrbanLayout.BakeProducerPinsSha256(doc.producerPins);
        string json=JsonUtility.ToJson(doc,false);
        Directory.CreateDirectory(Folder);
        // Preserve the complete expensive preparation BEFORE any restoration
        // or validation can fail. These files are never Resources/runtime data.
        File.WriteAllText(Folder+"/Urban-Offline-Review.UNPUBLISHED.candidate.json",json,new UTF8Encoding(false));
        File.WriteAllText(Folder+"/Urban-Offline-Original-Payload.json",payload,new UTF8Encoding(false));
        // Full independent restoration, not just equal counts/centres. This
        // includes every source-style identity/seed, exact vertex, LOD source,
        // open parcel, margin, height and uniform scale used by BuildChunk.
        var restored=NeonMapUrbanLayout.RestoreReviewedBakeJson(json);
        var restoredData=restored.CaptureCompletePlacementData();string roundtrip=JsonUtility.ToJson(restoredData,false);
        File.WriteAllText(Folder+"/Urban-Offline-Restored-Payload.json",roundtrip,new UTF8Encoding(false));
        var differences=NeonMapUrbanLayout.CompareCompletePlacementData(data,restoredData);
        File.WriteAllLines(Folder+"/Urban-Offline-Roundtrip-Field-Differences.txt",differences.Count==0?new[]{"All stored field values equal; float/double arrays exact at bit level. Raw JSON identical: "+(roundtrip==payload)}:differences,new UTF8Encoding(false));
        if(differences.Count!=0)throw new InvalidOperationException("Urban cache complete-data roundtrip differs in "+differences.Count+" fields: "+differences[0]);
        if(restored.GeometrySha256!=layout.GeometrySha256||restored.BuildingSha256!=layout.BuildingSha256)
            throw new InvalidOperationException("Urban restored digests differ from actual reviewed source");
        Directory.CreateDirectory(Path.GetDirectoryName(NeonMapUrbanLayout.ReviewedBakeAsset));
        // Import only after complete serialization/restoration validation.
        File.WriteAllText(NeonMapUrbanLayout.ReviewedBakeAsset,json,new UTF8Encoding(false));
        AssetDatabase.ImportAsset(NeonMapUrbanLayout.ReviewedBakeAsset,ImportAssetOptions.ForceSynchronousImport);
        var proof=new CacheProof{utc=doc.utc,payloadSha256=doc.payloadSha256,parcelSha256=layout.GeometrySha256,buildingSha256=layout.BuildingSha256,
            sourceInputsSha256=doc.sourceInputsSha256,exactCompletePlacementRoundtrip=true,rawJsonIdentical=roundtrip==payload,fieldDifferences=differences.Count,staticGeometryReviewed=true,
            parcels=data.parcels.Count,buildingRecords=data.buildings.Count,placedBuildings=mesh.bodyColliders,
            jsonBytes=new FileInfo(NeonMapUrbanLayout.ReviewedBakeAsset).Length,restoreMilliseconds=restored.RestoreMilliseconds};
        File.WriteAllText(Folder+"/Urban-Offline-Cache-Roundtrip.json",JsonUtility.ToJson(proof,true),new UTF8Encoding(false));
        Debug.Log("URBAN OFFLINE CACHE geometric review + exact complete-data roundtrip PASS: parcels="+proof.parcels+" buildings="+proof.placedBuildings+" restoreMs="+proof.restoreMilliseconds.ToString("F2")+" bytes="+proof.jsonBytes+"; no vehicle/FPS/build approval");
    }
    public static void PrepareReviewAndPublish()
    {
        bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactPoiLayout.AuditForce=true;
            NeonMapUrbanLayout.Prepare();
            var parcel=NeonMapUrbanLayoutValidation.Export();if(!parcel.sourceAndParcelPass)throw new InvalidOperationException("Urban parcel review failed");
            var mesh=NeonMapUrbanGeometryValidation.Export();if(!mesh.actualMeshColliderPass)throw new InvalidOperationException("Urban actual mesh/collider review failed");
            PublishFromCurrentReview();
        }
        finally{NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;}
    }
    static void RequireCurrentProof(NeonMapUrbanLayout layout,NeonMapUrbanLayoutValidation.Report parcel,NeonMapUrbanGeometryValidation.Report mesh)
    {
        if(!parcel.sourceAndParcelPass||!mesh.actualMeshColliderPass||parcel.failures.Count!=0||mesh.failures.Count!=0
            ||mesh.unsupportedColliders!=0||mesh.obstructionPairs!=0||mesh.bodyColliders<=0||mesh.bodyColliders!=mesh.plannedBuildings)
            throw new InvalidOperationException("Urban source and actual mesh/collider proof must both pass without unsupported bodies or obstructions");
        if(parcel.geometrySha256!=layout.GeometrySha256||mesh.parcelSha256!=layout.GeometrySha256||mesh.buildingSha256!=layout.BuildingSha256
            ||parcel.profileHash!=NeonExactRoadProfiles.CurrentProfileHash||mesh.profileHash!=NeonExactRoadProfiles.CurrentProfileHash
            ||parcel.externalBankSha256!=layout.ExternalBankSha256||parcel.externalSourceManifestHash!=layout.ExternalSourceManifestHash
            ||parcel.mapShaBefore!=layout.MapSha256||parcel.mapShaAfter!=layout.MapSha256||mesh.mapShaBefore!=layout.MapSha256||mesh.mapShaAfter!=layout.MapSha256
            ||parcel.nativeLines!=layout.NativeLines||mesh.nativeLines!=layout.NativeLines||parcel.plannedBuildings!=mesh.bodyColliders)
            throw new InvalidOperationException("Urban proof does not describe the exact currently prepared map, mixed palette, profile and physical bodies");
        int placed=0;foreach(var b in layout.Buildings)if(b.Placed)placed++;
        if(placed!=mesh.bodyColliders||layout.Parcels.Count!=parcel.rawMapBlocks)throw new InvalidOperationException("Urban proof has incomplete physical inventory");
    }
    public static void ValidateCurrentResourceForBuild()
    {
        if(!File.Exists(NeonMapUrbanLayout.ReviewedBakeAsset))throw new BuildFailedException("Missing complete geometry-reviewed urban placement cache; run the explicit UrbanBakeBuilder after static mesh audit");
        var doc=NeonMapUrbanLayout.ValidateReviewedBakeDocument(File.ReadAllText(NeonMapUrbanLayout.ReviewedBakeAsset));
        var now=ReadProducerPins();
        if(doc.producerPinsSha256!=NeonMapUrbanLayout.BakeProducerPinsSha256(now))throw new BuildFailedException("Urban cache producer sources changed; rerun current mesh review and cache export");
        foreach(var pin in doc.producerPins)if(!File.Exists(pin.path)||FileHash(pin.path)!=pin.sha256)throw new BuildFailedException("Urban source differs from reviewed placement cache: "+pin.path);
        if(!File.Exists(ParcelProof)||!File.Exists(GeometryProof)||FileHash(ParcelProof)!=doc.parcelAuditSha256||FileHash(GeometryProof)!=doc.actualMeshAuditSha256)
            throw new BuildFailedException("Urban static geometry evidence differs from the exported cache");
        ValidatePublishedPlacement();
    }
    internal static void ValidatePublishedPlacement()
    {
        // Windows reads the reviewed payload and validates the actual current map,
        // road profiles, terrain, POIs and palette independently of editor scripts.
        var restored = NeonMapUrbanLayout.RestoreReviewedBakeJson(File.ReadAllText(NeonMapUrbanLayout.ReviewedBakeAsset));
        if (!restored.RestoredFromReviewedBake)
            throw new BuildFailedException("Urban cache restore did not use the reviewed data path");
    }
    static T Read<T>(string path)
    {if(!File.Exists(path))throw new InvalidOperationException("Required current urban evidence missing: "+path);return JsonUtility.FromJson<T>(File.ReadAllText(path));}
    // Pin all existing runtime producer files in this subsystem, plus the
    // explicit publisher/review files. Addition/removal of a producer is also
    // detected, rather than only changes to an old fixed file list.
    static List<NeonMapUrbanLayout.BakeSourcePin> ReadProducerPins()
    {
        NeonStaticWorldProducerScope.RequireCurrentRoles();
        var paths=new List<string>();
        foreach(string path in Directory.GetFiles("Assets/Scripts/OpenWorld","*.cs",SearchOption.TopDirectoryOnly))if(NeonStaticWorldProducerScope.Includes(path))paths.Add(path.Replace('\\','/'));
        foreach(string name in new[]{"NeonMapUrbanBakeBuilder","NeonMapUrbanLayoutValidation","NeonMapUrbanGeometryValidation"})
        {string path="Assets/Editor/OpenWorld/"+name+".cs";if(!File.Exists(path))throw new InvalidOperationException("Missing explicit urban producer: "+path);paths.Add(path);}
        paths.Sort(StringComparer.Ordinal);var pins=new List<NeonMapUrbanLayout.BakeSourcePin>();foreach(string path in paths)pins.Add(new NeonMapUrbanLayout.BakeSourcePin{path=path,sha256=FileHash(path)});return pins;
    }
    static string FileHash(string path)
    {using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
}
public sealed class NeonMapUrbanBakeBuildGuard:IPreprocessBuildWithReport
{
    public int callbackOrder=>-11000;
    public void OnPreprocessBuild(BuildReport report)
    {if(NeonMapRebuildMode.Enabled)NeonMapUrbanBakeBuilder.ValidatePublishedPlacement();}
}
#endif
