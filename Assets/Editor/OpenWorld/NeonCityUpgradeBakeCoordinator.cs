#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

// Root-owned orchestration only. It calls the existing strict review/publisher
// APIs and never alters a loader, source guard, original pose or acceptance flag.
public static class NeonCityUpgradeBakeCoordinator
{
    public const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau/Stadtverbesserung20261112";
    const string MapPath="Assets/Resources/NeonMap/MasterPlan.txt";
    const string UrbanPath="Assets/Resources/NeonMap/UrbanLayout.json";
    const string ExpectedMap="455cb842a2a954a7600d7ef5950b521056b06c5254a70cb82ffc9cc80624278e";
    const string ExpectedBank="71e37783187d246da118da951b13d5d337c68e612f7ade25b5154397262c8664";
    const string ExpectedBuilding="915fac611a4f0e683acbe6525b99434e6f95f907b488ce80573b532013885b5e";
    const string ExpectedPayload="b6fa653eaddb2623738d75965e287ef4d14ab4c082d4b0015fcbff39d394385d";
    const string ExpectedParcel="e5dfdd72ad2d570073b395fc507bc6ad0395037ecb70685e6b4469bc244a0adc";
    const int ExpectedPlaced=2595,ExpectedNative=275;
    [Serializable] public sealed class Pin{public string path,sha256;}
    [Serializable] public sealed class State
    {
        public string mapSha256,externalBankSha256,buildingSha256,parcelSha256,payloadSha256,producerPinsSha256,sourceInputsSha256,profileHash,placedPoseAndStyleBitsSha256;
        public string facadePolicyHash,frontagePlanSha256,frontageGeometrySha256;
        public int nativeLines,placedBuildings,buildingRecords,parcels;
    }
    [Serializable] public sealed class Stage
    {
        public string id,startedUtc,finishedUtc,error;
        public double milliseconds;
        public bool completed,passed;
        public State current;
    }
    [Serializable] public sealed class Report
    {
        public string utc,finishedUtc,project,unityVersion,error,frontagePlanPath;
        public bool completed,passed,productionApproval=false,windowsVisualAccepted=false,FPSMeasured=false;
        public bool originalPosesAndStylesBitIdentical,protectedInputsUnchanged;
        public State before,after;
        public List<Pin> protectedFiles=new List<Pin>();
        public List<Stage> stages=new List<Stage>();
        public List<string> failures=new List<string>();
        public string scope="Pinned existing map/bank/complete urban payload and all2595 placed pose/style bits. Existing strict urban parcel and actual mesh/collider review then source-bound publication under a scoped facade bypass; native shared facade bake; independently reviewed parcel frontage bake and actual native-face proof then geometry-only publication. Every existing source guard remains enabled. No vehicle, screenshot or FPS acceptance is inferred.";
    }
    static Report report;
    static NeonMapUrbanLayout.BakePayload baseline;
    static string baselinePoseHash;
    public static void Run()
    {
        var result=Export();
        if(Application.isBatchMode)EditorApplication.Exit(result.passed?0:1);
        else if(!result.passed)throw new InvalidOperationException(result.error??"City upgrade coordinator failed; see stage report");
    }
    public static Report Export()
    {
        bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce,bypass=NeonMapFacadeTreatment.AuditBypass;
        report=new Report{utc=DateTime.UtcNow.ToString("o"),project=Path.GetFullPath("."),unityVersion=Application.unityVersion,frontagePlanPath=Argument("-neon-parcel-decor-plan")??NeonMapParcelFrontageBuilder.DefaultPlan};
        baseline=null;baselinePoseHash=null;Directory.CreateDirectory(Folder);Save();
        try
        {
            if(Application.isPlaying)throw new InvalidOperationException("Offline city-upgrade coordination requires EditMode");
            if(NeonMapUrbanLayout.ForceFreshOfflinePreparation)throw new InvalidOperationException("Fresh legacy/parcel planning is forbidden for this pinned pose-preserving pass");
            NeonExactRoadWorld.AuditForce=true;NeonExactPoiLayout.AuditForce=true;
            // The new Urban.BuildChunk hook exists before the first facade bank
            // does. Only original urban geometry review bypasses its visual
            // material hook. All spatial/source/mesh guards remain unchanged.
            try
            {
                NeonMapFacadeTreatment.AuditBypass=true;
                Execute("01-pinned-original-inputs",()=>
                {
                    NeonExactRoadProfiles.PrepareAcceptedBake();var doc=ReadPinnedDocument();baseline=JsonUtility.FromJson<NeonMapUrbanLayout.BakePayload>(doc.payloadJson);RequirePayload(baseline);
                    baselinePoseHash=PoseAndStyleBitsHash(baseline);report.before=ReadState();
                    Protect(MapPath);Protect("Assets/Resources/NeonMap/ExactRoadBindings.json");Protect("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
                    var bank=NeonMapExternalBuildingBank.Load();Require(bank!=null&&bank.BakeHash==ExpectedBank,"Pinned original external bank differs");Protect(AssetDatabase.GetAssetPath(bank));
                    Require(File.Exists(report.frontagePlanPath),"Explicit frontage plan file missing: "+report.frontagePlanPath);
                });
                Execute("02-original-bank-real-mesh-validation",()=>NeonMapExternalAssetBuilder.ValidateBank());
                Execute("03-prepare-pinned-urban",()=>{NeonMapUrbanLayout.Prepare();RequireLivePlacement();});
                Execute("04-native-parcel-review",()=>
                {
                    var r=NeonMapUrbanLayoutValidation.Export();Require(r.sourceAndParcelPass&&r.failures.Count==0&&r.plannedBuildings==ExpectedPlaced&&r.nativeLines==ExpectedNative,"Actual source/parcel review failed or inventory changed");RequireLivePlacement();
                });
                Execute("05-original-urban-actual-mesh-collider-review",()=>
                {
                    var r=NeonMapUrbanGeometryValidation.Export();Require(r.actualMeshColliderPass&&r.failures.Count==0&&r.unsupportedColliders==0&&r.obstructionPairs==0&&r.bodyColliders==ExpectedPlaced&&r.plannedBuildings==ExpectedPlaced,"Actual native urban mesh/collider review failed or incomplete");RequireLivePlacement();
                });
                Execute("06-publish-current-source-bound-urban",()=>
                {
                    NeonMapUrbanBakeBuilder.PublishFromCurrentReview();NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();ReadPinnedDocument();RequireLivePlacement();
                });
            }
            finally{NeonMapFacadeTreatment.AuditBypass=bypass;}

            Execute("07-native-shared-facade-bake",()=>
            {
                var r=NeonMapFacadeBake.Bake();
                Require(r.reviewedForGeometryBinding&&r.failures.Count==0&&r.sourceAssetsUnchanged&&r.geometryAndLodsUnchanged&&r.materialPropertyCopiesPass&&r.shaderImportPass,"Native facade material/mesh/shader source review failed");
                Require(r.mapSha256==ExpectedMap&&r.buildingSha256==ExpectedBuilding&&r.sourceBankSha256==ExpectedBank,"Facade bake changed pinned input identity");RequireLivePlacement();
            });
            Execute("08-parcel-frontage-prepare",()=>
            {
                var r=NeonMapParcelFrontageBuilder.PrepareCandidate();Require(r.acceptedFeatures>0&&r.decoratedParcels>0&&r.plants>0&&r.newColliders==0&&r.newLights==0,"Empty or unexpectedly physical frontage candidate");RequireLivePlacement();
            });
            Execute("09-parcel-frontage-actual-native-face-review",()=>
            {
                var r=NeonMapParcelFrontageValidation.Export();Require(r.actualGeometryPass&&r.sourceInputsUnchanged&&r.failures.Count==0&&r.intersections==0&&r.nonvacuousControlOverlaps>=3&&r.surfaceFaces>0&&r.plants>0,"Actual native-face/plant-crown frontage review failed or vacuous");RequireLivePlacement();
            });
            Execute("10-publish-geometry-reviewed-frontage",()=>
            {
                NeonMapParcelFrontageBuilder.PublishGeometryReviewedBank();
                var published=AssetDatabase.LoadAssetAtPath<NeonMapParcelFrontageBank>("Assets/Resources/"+NeonMapParcelFrontageBank.ResourcePath+".asset");
                Require(published!=null&&published.approvedForRuntime&&published.featureCount>0&&published.plantCount>0,"Geometry-reviewed frontage publication missing");
                Require(published.mapSha256==ExpectedMap&&published.buildingSha256==ExpectedBuilding&&published.externalBankSha256==ExpectedBank&&published.parcelGeometrySha256==ExpectedParcel,"Published frontage inputs differ");
                Require(published.geometrySha256==NeonMapParcelFrontageBuilder.GeometryHash(published),"Published frontage geometry/dependency digest differs");RequireLivePlacement();
            });
            Execute("11-final-original-input-and-pose-invariants",()=>
            {
                ReadPinnedDocument();NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();RequireLivePlacement();VerifyProtected();
                report.originalPosesAndStylesBitIdentical=true;report.protectedInputsUnchanged=true;report.after=ReadState();
            });
            report.completed=true;report.passed=true;
        }
        catch(Exception e)
        {
            report.error=e.ToString();report.failures.Add(e.GetType().Name+": "+e.Message);report.passed=false;UnityEngine.Debug.LogException(e);
        }
        finally
        {
            NeonMapFacadeTreatment.AuditBypass=bypass;NeonExactPoiLayout.AuditForce=poi;NeonExactRoadWorld.AuditForce=road;
            report.finishedUtc=DateTime.UtcNow.ToString("o");
            // Best-effort forensic state never turns a partial/exception run
            // into a PASS. Report/Exit reflect every completed stage explicitly.
            try{report.after=ReadState();}catch(Exception e){report.failures.Add("Final state unavailable: "+e.Message);report.passed=false;}
            try{VerifyProtected();report.protectedInputsUnchanged=true;}catch(Exception e){report.failures.Add(e.Message);report.protectedInputsUnchanged=false;report.passed=false;}
            Save();
        }
        UnityEngine.Debug.Log("CITY UPGRADE COORDINATOR "+(report.passed?"PASS":"FAIL")+" stages="+report.stages.Count+" pinned2595poses="+report.originalPosesAndStylesBitIdentical+"; Windows visual/FPS still pending");return report;
    }
    static void Execute(string id,Action action)
    {
        var stage=new Stage{id=id,startedUtc=DateTime.UtcNow.ToString("o")};report.stages.Add(stage);Save();var clock=Stopwatch.StartNew();
        try{action();stage.current=ReadState();stage.completed=true;stage.passed=true;}
        catch(Exception e){stage.error=e.ToString();throw;}
        finally{clock.Stop();stage.milliseconds=clock.Elapsed.TotalMilliseconds;stage.finishedUtc=DateTime.UtcNow.ToString("o");Save();}
    }
    static NeonMapUrbanLayout.BakeDocument ReadPinnedDocument()
    {
        Require(FileHash(MapPath)==ExpectedMap,"Original map bytes differ from455cb…");
        // This is the original strict API, including current spatial source
        // inputs and complete static geometry review metadata. No guard bypass.
        var doc=NeonMapUrbanLayout.ValidateReviewedBakeDocument(File.ReadAllText(UrbanPath));
        Require(doc.payloadSha256==ExpectedPayload&&NeonMapUrbanLayout.BakeSha256(doc.payloadJson)==ExpectedPayload,"Complete original urban payload differs fromb6fa…");
        var payload=JsonUtility.FromJson<NeonMapUrbanLayout.BakePayload>(doc.payloadJson);RequirePayload(payload);return doc;
    }
    static void RequirePayload(NeonMapUrbanLayout.BakePayload data)
    {
        Require(data!=null&&data.mapSha256==ExpectedMap&&data.geometrySha256==ExpectedParcel&&data.buildingSha256==ExpectedBuilding&&data.externalBankSha256==ExpectedBank,"Pinned map/parcel/building/bank identity differs");
        int placed=0;foreach(var b in data.buildings)if(b.placed)placed++;
        Require(placed==ExpectedPlaced&&data.nativeLines==ExpectedNative,"Original2595 placed bodies or275 native road count changed");
    }
    static void RequireLivePlacement()
    {
        Require(baseline!=null,"Pinned complete baseline must be established before geometry review");var layout=NeonMapUrbanLayout.Shared;var current=layout.CaptureCompletePlacementData();RequirePayload(current);
        var differences=NeonMapUrbanLayout.CompareCompletePlacementData(baseline,current);
        Require(differences.Count==0,"Complete pose/style/parcel fields changed: "+(differences.Count>0?differences[0]:""));
        Require(PoseAndStyleBitsHash(current)==baselinePoseHash,"Placed original pose/style bits changed");
        Require(NeonMapUrbanLayout.BakeSha256(JsonUtility.ToJson(current,false))==ExpectedPayload,"Captured complete original payload changed");VerifyProtected();
    }
    static string PoseAndStyleBitsHash(NeonMapUrbanLayout.BakePayload data)
    {
        var placed=new List<NeonMapUrbanLayout.BakeBuilding>();foreach(var b in data.buildings)if(b.placed)placed.Add(b);placed.Sort((a,b)=>StringComparer.Ordinal.Compare(a.id,b.id));
        using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream,Encoding.UTF8))
        {
            writer.Write("CityUpgradePlacedOriginalPoseStyleBits-v1");writer.Write(placed.Count);
            foreach(var b in placed)
            {
                writer.Write(b.id??"");writer.Write(b.parcelId??"");writer.Write(b.sourceAssetId??"");writer.Write(b.sourceStyleId??"");writer.Write(b.districtProfile??"");
                writer.Write(b.chunkX);writer.Write(b.chunkZ);writer.Write(b.paletteSeed);writer.Write(b.externalModel);
                Require(b.exactFloatBits!=null&&b.exactFloatBits.Length==23,"Complete exact placed pose/style float bits missing: "+b.id);
                foreach(int bits in b.exactFloatBits)writer.Write(bits);
            }
            writer.Flush();return Hash(stream.ToArray());
        }
    }
    static State ReadState()
    {
        var doc=JsonUtility.FromJson<NeonMapUrbanLayout.BakeDocument>(File.ReadAllText(UrbanPath));var data=JsonUtility.FromJson<NeonMapUrbanLayout.BakePayload>(doc.payloadJson);int placed=0;foreach(var b in data.buildings)if(b.placed)placed++;
        var result=new State{mapSha256=FileHash(MapPath),externalBankSha256=NeonMapExternalBuildingBank.Load()?.BakeHash,buildingSha256=data.buildingSha256,parcelSha256=data.geometrySha256,payloadSha256=doc.payloadSha256,producerPinsSha256=doc.producerPinsSha256,sourceInputsSha256=doc.sourceInputsSha256,profileHash=NeonExactRoadProfiles.CurrentProfileHash,placedPoseAndStyleBitsSha256=PoseAndStyleBitsHash(data),placedBuildings=placed,buildingRecords=data.buildings.Count,parcels=data.parcels.Count,nativeLines=data.nativeLines};
        var facade=Resources.Load<NeonMapFacadeBank>(NeonMapFacadeBank.ResourcePath);if(facade!=null)result.facadePolicyHash=facade.policyHash;
        var frontage=AssetDatabase.LoadAssetAtPath<NeonMapParcelFrontageBank>("Assets/Resources/"+NeonMapParcelFrontageBank.ResourcePath+".asset");if(frontage!=null){result.frontagePlanSha256=frontage.planSha256;result.frontageGeometrySha256=frontage.geometrySha256;}return result;
    }
    static void Protect(string path){Require(!string.IsNullOrEmpty(path)&&File.Exists(path),"Protected original missing: "+path);report.protectedFiles.Add(new Pin{path=path,sha256=FileHash(path)});}
    static void VerifyProtected(){foreach(var pin in report.protectedFiles)Require(File.Exists(pin.path)&&FileHash(pin.path)==pin.sha256,"Protected original changed: "+pin.path);}
    static void Save(){File.WriteAllText(Folder+"/Stadtverbesserung-Quellen-und-Banken.json",JsonUtility.ToJson(report,true),new UTF8Encoding(false));}
    static void Require(bool value,string reason){if(!value)throw new InvalidOperationException(reason);}
    static string Argument(string key){var args=Environment.GetCommandLineArgs();for(int i=0;i+1<args.Length;i++)if(args[i]==key)return args[i+1];return null;}
    static string FileHash(string path)=>Hash(File.ReadAllBytes(path));
    static string Hash(byte[] data){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
}
#endif
