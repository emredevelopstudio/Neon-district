#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

public sealed partial class NeonMapUrbanLayout
{
    [Serializable] sealed class ImportedEditorPlacement
    {
        public string utc,sourceAbsolutePath,sourceFileSha256,sourcePayloadSha256,spatialInputsSha256;
        public string foreignPreparationPinsSha256,currentPreparationPinsSha256,geometrySha256,buildingSha256;
        public int parcels,buildingRecords,placedBuildings;
        public bool currentMainProducerReviewed=false,currentMainActualMeshesReviewed=false,productionApproval=false;
    }
    // Explicit transfer of an exact already prepared placement into another
    // source tree. This never trusts its foreign producer pins as current QA.
    // Call AFTER external-bank import/reset and BEFORE any urban preparation.
    public static void ImportPinnedEditorPlacementSnapshot(string absolutePath,string expectedFileSha256,string expectedPayloadSha256,int expectedPlacedBuildings)
    {
        if(Application.isPlaying||!NeonExactRoadWorld.AuditForce)throw new InvalidOperationException("Pinned placement transfer requires explicit non-PlayMode AuditForce");
        if(string.IsNullOrEmpty(absolutePath)||!Path.IsPathRooted(absolutePath)||!File.Exists(absolutePath)||!BakeHashValid(expectedFileSha256)||!BakeHashValid(expectedPayloadSha256)||expectedPlacedBuildings<=0)
            throw new InvalidOperationException("Explicit absolute source path, externally pinned file/payload hashes and measured body count required");
        byte[] bytes=File.ReadAllBytes(absolutePath);string fileHash;
        using(var sha=SHA256.Create())fileHash=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        if(fileHash!=expectedFileSha256)throw new InvalidOperationException("Work placement file changed after its transfer was pinned");
        var input=JsonUtility.FromJson<EditorInputSnapshot>(Encoding.UTF8.GetString(bytes));
        if(input==null||input.format!=ReviewedBakeFormat||input.geometryReviewed||input.productionApproval
            ||input.payloadSha256!=expectedPayloadSha256||BakeSha256(input.payloadJson)!=expectedPayloadSha256
            ||input.preparationPinsSha256!=BakeProducerPinsSha256(input.preparationPins))
            throw new InvalidOperationException("Foreign input snapshot lacks intact complete-data/provenance pins or is not explicitly unreviewed input");
        string actualSpatial=ReviewedBakeSourceInputsSha256();
        if(input.sourceInputsSha256!=actualSpatial)throw new InvalidOperationException("Work/Main map, parser, native ROW, POI/reference boundaries, terrain/profile or real external bank differ; exact placement transfer rejected");
        var data=JsonUtility.FromJson<BakePayload>(input.payloadJson);int placed=0;foreach(var b in data.buildings)if(b.placed)placed++;
        if(placed!=expectedPlacedBuildings)throw new InvalidOperationException("Foreign placement inventory differs from explicitly measured body count: "+placed+" / "+expectedPlacedBuildings);
        var imported=new NeonMapUrbanLayout(data,expectedPlacedBuildings,expectedPayloadSha256,NeonMasterPlan.Load(),false);
        var differences=CompareCompletePlacementData(data,imported.CaptureCompletePlacementData());
        if(differences.Count!=0)throw new InvalidOperationException("Foreign complete placement fields changed during import: "+differences[0]);
        shared=imported;
        // Save a local unreviewed preparation with CURRENT preparation pins,
        // so a later domain reload can still run physical Main audits quickly.
        // This writes outside Resources and cannot activate a Windows player.
        imported.PreservePreparedEditorInput();
        var ledger=new ImportedEditorPlacement{utc=DateTime.UtcNow.ToString("o"),sourceAbsolutePath=Path.GetFullPath(absolutePath),sourceFileSha256=fileHash,
            sourcePayloadSha256=expectedPayloadSha256,spatialInputsSha256=actualSpatial,foreignPreparationPinsSha256=input.preparationPinsSha256,
            currentPreparationPinsSha256=BakeProducerPinsSha256(PreparationSourcePins()),geometrySha256=imported.GeometrySha256,buildingSha256=imported.BuildingSha256,
            parcels=data.parcels.Count,buildingRecords=data.buildings.Count,placedBuildings=placed};
        const string report="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Urban-Work-Import.UNREVIEWED.json";
        Directory.CreateDirectory(Path.GetDirectoryName(report));File.WriteAllText(report,JsonUtility.ToJson(ledger,true),new UTF8Encoding(false));
        Debug.Log("URBAN PINNED EDITOR TRANSFER: "+placed+" complete original poses/styles imported without old ForCell; current target actual-mesh review and source-pinned publication still mandatory");
    }
}
#endif
