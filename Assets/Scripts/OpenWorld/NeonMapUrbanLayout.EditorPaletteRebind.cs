#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

public sealed partial class NeonMapUrbanLayout
{
    [Serializable] public sealed class PaletteRebindContract
    {public string id,sourceSha256,license,originalNearGeometrySha256,originalColliderGeometrySha256,originalEntryGeometrySha256;public int[] spatialFloatBits;}
    [Serializable] public sealed class PaletteRebindResult
    {public string id,sourceSha256,nearBeforeSha256,nearAfterSha256,colliderBeforeSha256,colliderAfterSha256,entryBeforeSha256,entryAfterSha256;public int[] spatialBeforeBits,spatialAfterBits;}
    [Serializable] public sealed class PaletteRebindTicket
    {
        public string utc,payloadJson,payloadSha256,spatialInputsWithoutPaletteSha256,originalBankSha256;
        public bool productionApproval=false,geometryReviewed=false;
        public List<PaletteRebindContract> originalPalette=new List<PaletteRebindContract>();
    }
    [Serializable] sealed class PaletteRebindEvidence
    {
        public string utc,originalPayloadSha256,newPayloadSha256,originalBankSha256,newBankSha256,originalBuildingSha256,newBuildingSha256,parcelSha256,spatialInputsWithoutPaletteSha256,canonicalPoseBeforeSha256,canonicalPoseAfterSha256;
        public int buildingRecords,placedBodies,externalBodies,exactPoseOrStyleDifferences;
        public bool sourceLOD0Unchanged,sourceBoundsAndFrontBitIdentical,productionApproval=false,actualMeshesReviewed=false;
        public List<PaletteRebindResult> assets=new List<PaletteRebindResult>();
    }
    // Call before replacing the bank. The old cache is independently restored
    // while the old palette can still be validated. Persist outside Resources
    // before any asset writes, so an interrupted bake cannot lose the poses.
    public static PaletteRebindTicket BeginExternalPaletteGeometryRebind()
    {
        RequirePaletteRebindContext();var layout=Shared;var bank=NeonMapExternalBuildingBank.Load();
        var ticket=new PaletteRebindTicket{utc=DateTime.UtcNow.ToString("o"),payloadJson=JsonUtility.ToJson(layout.CaptureCompletePlacementData(),false),spatialInputsWithoutPaletteSha256=ReviewedBakeSourceInputsSha256(false),originalBankSha256=bank.BakeHash};
        ticket.payloadSha256=BakeSha256(ticket.payloadJson);
        foreach(var entry in bank.Entries)ticket.originalPalette.Add(new PaletteRebindContract{id=entry.Id,sourceSha256=entry.SourceSha256,license=entry.License,spatialFloatBits=PaletteSpatialBits(entry),originalNearGeometrySha256=PaletteNearGeometrySha256(entry),originalColliderGeometrySha256=PaletteColliderGeometrySha256(entry),originalEntryGeometrySha256=entry.GeometrySha256});
        const string path="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Urban-Palette-Rebind-Original.UNREVIEWED.json";Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,JsonUtility.ToJson(ticket,false),new UTF8Encoding(false));return ticket;
    }
    public static void CompleteExternalPaletteGeometryRebind(PaletteRebindTicket ticket)
    {
        RequirePaletteRebindContext();if(ticket==null||ticket.productionApproval||ticket.geometryReviewed||ticket.payloadSha256!=BakeSha256(ticket.payloadJson)||ticket.spatialInputsWithoutPaletteSha256!=ReviewedBakeSourceInputsSha256(false))throw new InvalidOperationException("Palette rebind original payload/map/road/terrain/profile/POI pins differ");
        var bank=NeonMapExternalBuildingBank.Load();if(bank.Format!=2||bank.BakeHash==ticket.originalBankSha256||bank.Entries.Length!=ticket.originalPalette.Count)throw new InvalidOperationException("A new explicit bank version/hash with the same complete original asset inventory is required");
        var byName=new Dictionary<string,PaletteRebindContract>(StringComparer.Ordinal);foreach(var prior in ticket.originalPalette)byName.Add(prior.id,prior);var assets=new List<PaletteRebindResult>();
        foreach(var entry in bank.Entries)
        {
            string near=PaletteNearGeometrySha256(entry),collider=PaletteColliderGeometrySha256(entry);
            if(!byName.TryGetValue(entry.Id,out var old)||entry.SourceSha256!=old.sourceSha256||entry.License!=old.license||near!=old.originalNearGeometrySha256||collider!=old.originalColliderGeometrySha256)throw new InvalidOperationException("Original near source/UV/index/collider geometry changed during palette-only rebind: "+entry.Id);
            var bits=PaletteSpatialBits(entry);if(bits.Length!=old.spatialFloatBits.Length)throw new InvalidOperationException("Palette spatial field inventory differs");for(int i=0;i<bits.Length;i++)if(bits[i]!=old.spatialFloatBits[i])throw new InvalidOperationException("Palette bounds/pivot/front float bits changed: "+entry.Id+" field "+i);
            assets.Add(new PaletteRebindResult{id=entry.Id,sourceSha256=entry.SourceSha256,nearBeforeSha256=old.originalNearGeometrySha256,nearAfterSha256=near,colliderBeforeSha256=old.originalColliderGeometrySha256,colliderAfterSha256=collider,entryBeforeSha256=old.originalEntryGeometrySha256,entryAfterSha256=entry.GeometrySha256,spatialBeforeBits=old.spatialFloatBits,spatialAfterBits=bits});
        }
        var data=JsonUtility.FromJson<BakePayload>(ticket.payloadJson);if(data.externalBankSha256!=ticket.originalBankSha256||data.externalSourceManifestHash!=bank.SourceManifestHash)throw new InvalidOperationException("Original placement does not describe this unchanged licensed source palette");
        string oldBuilding=data.buildingSha256,poseBefore=PalettePoseSha256(data);int placed=0,external=0;foreach(var b in data.buildings)if(b.placed){placed++;if(b.externalModel)external++;}
        data.externalBankSha256=bank.BakeHash;
        // This digest deliberately records a palette-only transition, rather
        // than pretending to have rerun the old 517-template planning pass.
        // The old complete-data SHA pins every original style/pose; the new
        // bank hash pins all new vertices/indices/material dependencies.
        data.buildingSha256=BakeSha256("urban-exact-pose-palette-rebind-v1|"+oldBuilding+"|"+ticket.payloadSha256+"|"+bank.BakeHash);
        string expectedJson=JsonUtility.ToJson(data,false),expectedSha=BakeSha256(expectedJson);var rebound=new NeonMapUrbanLayout(data,placed,expectedSha,NeonMasterPlan.Load(),false);
        var captured=rebound.CaptureCompletePlacementData();var differences=CompareCompletePlacementData(data,captured);string poseAfter=PalettePoseSha256(captured);if(differences.Count!=0||poseBefore!=poseAfter)throw new InvalidOperationException("Palette rebind changed a complete pose/style field or canonical pose hash");
        shared=rebound;rebound.PreservePreparedEditorInput();
        var evidence=new PaletteRebindEvidence{utc=DateTime.UtcNow.ToString("o"),originalPayloadSha256=ticket.payloadSha256,newPayloadSha256=expectedSha,originalBankSha256=ticket.originalBankSha256,newBankSha256=bank.BakeHash,originalBuildingSha256=oldBuilding,newBuildingSha256=rebound.BuildingSha256,parcelSha256=rebound.GeometrySha256,spatialInputsWithoutPaletteSha256=ticket.spatialInputsWithoutPaletteSha256,buildingRecords=data.buildings.Count,placedBodies=placed,externalBodies=external,exactPoseOrStyleDifferences=differences.Count,sourceLOD0Unchanged=true,sourceBoundsAndFrontBitIdentical=true,canonicalPoseBeforeSha256=poseBefore,canonicalPoseAfterSha256=poseAfter,assets=assets};
        File.WriteAllText("Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Urban-Palette-Rebind.UNREVIEWED.json",JsonUtility.ToJson(evidence,true),new UTF8Encoding(false));
        Debug.Log("URBAN PALETTE-ONLY REBIND: "+placed+" unchanged original poses/styles; new building/bank hashes; actual mesh/collider review and current publisher still required");
    }
    static void RequirePaletteRebindContext()
    {if(Application.isPlaying||!NeonExactRoadWorld.AuditForce)throw new InvalidOperationException("Palette-only placement transfer requires explicit offline AuditForce");}
    static int[] PaletteSpatialBits(NeonMapExternalBuildingBank.Entry e)
    {var values=new[]{e.Size.x,e.Size.y,e.Size.z,e.BoundsCenter.x,e.BoundsCenter.y,e.BoundsCenter.z,e.Front.x,e.Front.y,e.Front.z};var bits=new int[values.Length];for(int i=0;i<bits.Length;i++)bits[i]=NeonExactRoadLayout.Bits(values[i]);return bits;}
    [Serializable] sealed class PoseIdentity
    {public string id,parcelId,sourceAssetId,unplacedReason,districtProfile,sourceStyleId;public int chunkX,chunkZ,paletteSeed,sourceStyleKind;public bool placed,externalModel,sourceStyleDistrictFrontage;public int[] exactFloatBits;}
    [Serializable] sealed class PoseInventory {public string mapSha256,parcelSha256;public List<PoseIdentity> records=new List<PoseIdentity>();}
    static string PalettePoseSha256(BakePayload data)
    {
        var poses=new PoseInventory{mapSha256=data.mapSha256,parcelSha256=data.geometrySha256};foreach(var b in data.buildings)poses.records.Add(new PoseIdentity{id=b.id,parcelId=b.parcelId,sourceAssetId=b.sourceAssetId,unplacedReason=b.unplacedReason??string.Empty,districtProfile=b.districtProfile??string.Empty,sourceStyleId=b.sourceStyleId??string.Empty,chunkX=b.chunkX,chunkZ=b.chunkZ,paletteSeed=b.paletteSeed,sourceStyleKind=(int)b.sourceStyle.kind,placed=b.placed,externalModel=b.externalModel,sourceStyleDistrictFrontage=b.sourceStyle.districtFrontage,exactFloatBits=b.exactFloatBits});return BakeSha256("complete-urban-pose-style-bits-v1|"+JsonUtility.ToJson(poses,false));
    }
    static string PaletteColliderGeometrySha256(NeonMapExternalBuildingBank.Entry entry)
    {
        var colliders=entry.Prefab.GetComponentsInChildren<Collider>(true);if(colliders.Length!=1||!(colliders[0] is BoxCollider box))throw new InvalidOperationException("Exactly one unchanged original box collider required");var text=new StringBuilder("exact-box-collider-v1");void F(float v)=>text.Append('|').Append(NeonExactRoadLayout.Bits(v));text.Append('|').Append(box.enabled).Append('|').Append(box.isTrigger);F(box.center.x);F(box.center.y);F(box.center.z);F(box.size.x);F(box.size.y);F(box.size.z);F(box.contactOffset);var matrix=box.transform.localToWorldMatrix;for(int i=0;i<16;i++)F(matrix[i]);var material=box.sharedMaterial;text.Append('|').Append(material==null?"none":material.name);if(material!=null){F(material.dynamicFriction);F(material.staticFriction);F(material.bounciness);text.Append('|').Append((int)material.frictionCombine).Append('|').Append((int)material.bounceCombine);}return BakeSha256(text.ToString());
    }
    static string PaletteNearGeometrySha256(NeonMapExternalBuildingBank.Entry entry)
    {
        var text=new StringBuilder("raw-near-geometry-v1");void F(float value)=>text.Append('|').Append(NeonExactRoadLayout.Bits(value));
        var group=entry.Prefab.GetComponent<LODGroup>();if(group==null)throw new InvalidOperationException("Original asset LODGroup missing");foreach(var renderer in group.GetLODs()[0].renderers)
        {
            var filter=renderer.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)throw new InvalidOperationException("Original near model mesh missing");var mesh=filter.sharedMesh;
            foreach(var p in mesh.vertices){F(p.x);F(p.y);F(p.z);}foreach(var n in mesh.normals){F(n.x);F(n.y);F(n.z);}foreach(var t in mesh.tangents){F(t.x);F(t.y);F(t.z);F(t.w);}foreach(var uv in mesh.uv){F(uv.x);F(uv.y);}foreach(var c in mesh.colors32)text.Append('|').Append(c.r).Append(',').Append(c.g).Append(',').Append(c.b).Append(',').Append(c.a);
            for(int sub=0;sub<mesh.subMeshCount;sub++){text.Append("|sub:").Append(sub);foreach(int index in mesh.GetIndices(sub))text.Append(',').Append(index);}var b=mesh.bounds;F(b.center.x);F(b.center.y);F(b.center.z);F(b.size.x);F(b.size.y);F(b.size.z);
            var m=renderer.transform.localToWorldMatrix;for(int i=0;i<16;i++)F(m[i]);
        }
        return BakeSha256(text.ToString());
    }
}
#endif
