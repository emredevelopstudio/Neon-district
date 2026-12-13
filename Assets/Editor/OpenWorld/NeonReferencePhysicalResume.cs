#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

// Explicit continuation of the completed Final02 mesh/parcel/facade epoch.
// It never marks the failed Final02 physical report passed, and cannot inherit
// physical clearance: the complete current native physical guard runs anew.
public static class NeonReferencePhysicalResume
{
    const string Self="Assets/Editor/OpenWorld/NeonReferencePhysicalResume.cs";
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau";
    const string Snapshot=Folder+"/Urban-Offline-Input.UNREVIEWED.json";
    const string Parcel=Folder+"/Karten-Neubau-Bauflaechen-Pruefung.json";
    const string Mesh=Folder+"/Karten-Neubau-Ist-Mesh-Pruefung.json";
    const string Facade=Folder+"/Fassaden-Nacht/Fassadenbank-Pruefung.json";
    [Serializable] public sealed class Pin{public string path,sha256;}
    [Serializable] public sealed class Input
    {
        public int format;public string status,mapSha256,definitionSha256,buildingSha256,parcelSha256,sourceInputsSha256,payloadSha256;
        public string priorNativeProof,priorNativeProofSha256,priorPhysicalFailure,priorPhysicalFailureSha256;
        public int nativeLines,parcels,buildingRecords,placedBuildings,unplacedBuildings;
        public long actualRenderedTriangles;
        public List<Pin> pins=new List<Pin>();
    }
    [Serializable] sealed class Stage{public string name,error;public bool passed;}
    [Serializable] sealed class Prior
    {
        public bool completed,passed,candidateExported,freshUrbanPlanner;public string mapSha256,referenceDefinitionSha256;
        public int nativeLines,parcels,buildingRecords,placedBuildings,unplacedBuildings;public List<Stage> stages;
    }
    [Serializable] sealed class CompiledClosure
    {
        public bool completed,passed,pePdbIdentityVerified,compiledBeforeNative,allRequiredSourcesCovered;
        public string priorNativeProofSha256;
        public List<Pin> sourcePins=new List<Pin>();
    }
    [Serializable] public sealed class Delta
    {public string path,oldSha256,currentSha256,kind;}
    [Serializable] public sealed class Transition
    {
        public int format;public string status,reviewedBy,approvalKind,historicalClosureSha256,priorNativeProofSha256;
        public bool rootApproved;public string vehicleReviewPath,vehicleReviewSha256,policyManifestPath,policyManifestSha256,rolePolicyManifestPath,rolePolicyManifestSha256,roleApprovalPath,roleApprovalSha256;
        public Pin addedVehicleSource;public List<Delta> deltas=new List<Delta>();public List<Pin> currentStaticProducerPins=new List<Pin>();
    }
    [Serializable] sealed class PolicyFile{public string path,beforeSha256,afterSha256;}
    [Serializable] sealed class PolicyManifest{public string policy;public List<PolicyFile> files;}
    [Serializable] sealed class ReviewedVehicle{public string path,compiledFinal02Sha256,reviewedCurrentSha256,snapshot,snapshotSha256;public bool reviewedCompleteFile,reviewedSnapshotStillCurrent;}
    [Serializable] sealed class VehicleReview{public string status;public int reviewedVehicleDeltaCount;public List<ReviewedVehicle> deltas,addedFiles;}
    [Serializable] sealed class Prepared
    {
        public int format;public string sourceInputsSha256,payloadSha256,payloadJson,preparationPinsSha256;
        public bool geometryReviewed,productionApproval;public List<NeonMapUrbanLayout.BakeSourcePin> preparationPins;
    }
    [Serializable] sealed class Report
    {
        public string utc,finishedUtc,error,inputPath,inputSha256,compiledClosurePath,compiledClosureSha256,selfSha256,physicalProofSha256;
        public string scope="Resume exact current Final02 placement after independently source-pinned completed native parcel, facade and actual mesh/collider proof. Physical acceptance requires a complete fresh current proof, measured here or explicitly pinned from a separate current native run; all current build guards must pass. Historical594 equality is never claimed after the named source transition. No vehicle, Windows, visual-quality or FPS approval.";
        public bool completed,passed,sourceClosureVerified,priorEvidenceVerified,exactUnreviewedSnapshotRestored,freshPhysicalPassed,currentCachePublished,inputsUnchanged;
        public string transitionPath,transitionSha256,standalonePhysicalProofSha256;
        public bool historicalClosurePreserved,currentStaticProducerScopeVerified,historicalFull594Unchanged=false,physicalProofReused;
        public int historicalSources=594,historicalUnchangedSources,explicitVehicleDeltas,explicitMetadataDeltas,currentStaticProducerCount,explicitNewVehicleSources;
        public bool wholeWorldAccepted=false,vehicleDrivePassed=false,fpsMeasured=false;
        public int placedBuildings;public long inheritedActualRenderedTriangles;
    }
    static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static string Hash(string path){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static string Arg(string key){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,key);Require(i>=0&&i+1<a.Length,"Required argument: "+key);return a[i+1];}
    static string ReadPin(string path,string expected){Require(File.Exists(path)&&Hash(path)==expected,"Required immutable input changed: "+path);return File.ReadAllText(path);}
    static T Read<T>(string path)=>JsonUtility.FromJson<T>(File.ReadAllText(path));
    static void VerifyPins(List<Pin> pins)
    {
        Require(pins!=null&&pins.Count>0,"Explicit source/evidence pins missing");var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var p in pins){Require(p!=null&&seen.Add(p.path),"Duplicate source/evidence pin");ReadPin(p.path,p.sha256);}
    }
    static void VerifyCompiledClosure(CompiledClosure closure,Transition transition,Report report)
    {
        Require(closure!=null&&closure.completed&&closure.passed&&closure.pePdbIdentityVerified&&closure.compiledBeforeNative&&closure.allRequiredSourcesCovered,"Historical actual Final02 PE/PDB/source closure must independently pass");
        Require(transition!=null&&transition.format==1&&transition.status=="ROOT_REVIEWED_OFFLINE_SCOPE_TRANSITION"&&transition.rootApproved&&transition.reviewedBy=="root"&&transition.approvalKind=="EXACT_FINAL02_GEOMETRY_REUSE_WITH_NAMED_OFFLINE_ROLE_AND_CATALOG_DELTAS","Explicit reviewed transition required; historical equality is not assumed");
        Require(transition.historicalClosureSha256==report.compiledClosureSha256&&transition.priorNativeProofSha256==closure.priorNativeProofSha256,"Transition belongs to a different historical closure/epoch");
        const string policyPath="Tools/WorldReference20261115/StaticWorldProducerScope01/Manifest.UNAPPROVED.json";
        const string policyHash="5b0a6a02ad72c9d0e395c90f3b78f6544f501e731f9c99ed817e1d46283d1cac";
        Require(transition.policyManifestPath==policyPath&&transition.policyManifestSha256==policyHash,"Only the separately reviewed exact catalog policy may be adopted");
        var policy=JsonUtility.FromJson<PolicyManifest>(ReadPin(policyPath,policyHash));Require(policy!=null&&policy.files!=null&&policy.files.Count==5,"Complete exact five-file metadata policy required");
        const string helper="Assets/Scripts/OpenWorld/NeonStaticWorldProducerScope.cs";
        const string originalHelper="6fdeaf367c74c32d9780dd2045c447e13cb664aa1f4b4fc8496ffbb3440309da";
        const string currentHelper="a13ad1e9883fd732516e556c8be86c7a9d35d703b2f3d12420a4302e780eb28f";
        var policies=new Dictionary<string,PolicyFile>(StringComparer.Ordinal);foreach(var f in policy.files)
        {
            Require(f!=null&&!policies.ContainsKey(f.path),"Duplicate policy source");policies.Add(f.path,f);
            if(f.path==helper)Require(string.IsNullOrEmpty(f.beforeSha256)&&f.afterSha256==originalHelper,"Historical initial catalog-helper provenance differs");else ReadPin(f.path,f.afterSha256);
        }
        Require(transition.rolePolicyManifestPath=="Tools/WorldReference20261115/StaticWorldProducerScope02/Manifest.UNAPPROVED.json"&&transition.rolePolicyManifestSha256=="57618ae68560a709bbf767be3828db4ee9a9bc83aa919b3ab9f48796f06fb043","Explicit exact prospective V2 role-policy manifest required");
        var rolePolicy=JsonUtility.FromJson<PolicyManifest>(ReadPin(transition.rolePolicyManifestPath,transition.rolePolicyManifestSha256));
        Require(rolePolicy!=null&&rolePolicy.policy=="reference-static-world-exact-five-reviewed-roles-v2"&&rolePolicy.files!=null&&rolePolicy.files.Count==1,"Only the exact reviewed helper-only role-policy transition is supported");
        var roleFile=rolePolicy.files[0];Require(roleFile!=null&&roleFile.path==helper&&roleFile.beforeSha256==originalHelper&&roleFile.afterSha256==currentHelper&&policies.ContainsKey(helper),"Unknown helper/policy source change");ReadPin(helper,currentHelper);
        Require(transition.roleApprovalPath==NeonStaticWorldProducerScope.ApprovalPath,"Production exact-five-role approval path required");ReadPin(transition.roleApprovalPath,transition.roleApprovalSha256);
        string reviewRoot=Path.GetFullPath("Tools/WorldReference20261115").TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
        Require(Path.GetFullPath(transition.vehicleReviewPath).StartsWith(reviewRoot,StringComparison.OrdinalIgnoreCase),"Project-owned actual independent five-vehicle review required");var vehicleReview=JsonUtility.FromJson<VehicleReview>(ReadPin(transition.vehicleReviewPath,transition.vehicleReviewSha256));Require(vehicleReview!=null&&vehicleReview.status=="CURRENT_FIVE_LITERAL_VEHICLE_SOURCE_SCOPE_AND_ONE_ADDED_VEHICLE_REVIEW_NOT_ROOT_APPROVAL"&&vehicleReview.reviewedVehicleDeltaCount==5&&vehicleReview.deltas!=null&&vehicleReview.deltas.Count==5,"Actual complete five-vehicle scope review required");NeonStaticWorldProducerScope.RequireCurrentRoles();
        var vehicle=new HashSet<string>(new[]{"Assets/Scripts/OpenWorld/MercedesAmgGt63Visuals.cs","Assets/Scripts/OpenWorld/NeonAmgGt63WindowsQa.cs","Assets/Scripts/OpenWorld/NeonVehicleLightingSystem.cs","Assets/Scripts/OpenWorld/MercedesAmgGt63Exhaust.cs","Assets/Scripts/OpenWorld/MercedesAmgGt63EngineAudio.cs"},StringComparer.Ordinal);
        var metadata=new HashSet<string>(new[]{"Assets/Editor/OpenWorld/NeonMapUrbanBakeBuilder.cs","Assets/Scripts/OpenWorld/NeonEuropeanRoadNetwork.ExactBake.cs"},StringComparer.Ordinal);
        var deltas=new Dictionary<string,Delta>(StringComparer.Ordinal);Require(transition.deltas!=null&&transition.deltas.Count==7,"Exactly five reviewed vehicle changes and two metadata catalog changes required");
        foreach(var d in transition.deltas)
        {
            Require(d!=null&&!deltas.ContainsKey(d.path)&&d.oldSha256!=d.currentSha256,"Duplicate/no-op transition delta");
            if(vehicle.Contains(d.path))Require(d.kind=="OUTSIDE_THIS_OFFLINE_EDITMODE_GEOMETRY_EXECUTION","Vehicle delta is not a global non-spatial exemption");
            else{Require(metadata.Contains(d.path)&&d.kind=="STATIC_PRODUCER_CATALOG_ONLY"&&policies.TryGetValue(d.path,out var f)&&f.beforeSha256==d.oldSha256&&f.afterSha256==d.currentSha256,"Unreviewed spatial/metadata delta");}
            deltas.Add(d.path,d);ReadPin(d.path,d.currentSha256);
        }
        var reviewedPaths=new HashSet<string>(StringComparer.Ordinal);foreach(var reviewed in vehicleReview.deltas)
        {
            Require(reviewed!=null&&vehicle.Contains(reviewed.path)&&reviewedPaths.Add(reviewed.path)&&reviewed.reviewedCompleteFile&&reviewed.reviewedSnapshotStillCurrent&&deltas.TryGetValue(reviewed.path,out var delta)&&delta.oldSha256==reviewed.compiledFinal02Sha256&&delta.currentSha256==reviewed.reviewedCurrentSha256&&reviewed.snapshotSha256==reviewed.reviewedCurrentSha256,"Vehicle transition differs from actual independently reviewed complete bytes");ReadPin(reviewed.snapshot,reviewed.snapshotSha256);
        }
        var actualAll=new HashSet<string>(StringComparer.Ordinal);foreach(string path in Directory.GetFiles("Assets/Scripts/OpenWorld","*.cs",SearchOption.TopDirectoryOnly))actualAll.Add(path.Replace('\\','/'));
        foreach(string name in new[]{"NeonMapUrbanBakeBuilder","NeonMapUrbanLayoutValidation","NeonMapUrbanGeometryValidation"})actualAll.Add("Assets/Editor/OpenWorld/"+name+".cs");
        const string added="Assets/Scripts/OpenWorld/NeonStaticWorldProducerScope.cs";Require(actualAll.Remove(added)&&policies.ContainsKey(added),"Explicit reviewed catalog helper missing");
        const string addedVehicle="Assets/Scripts/OpenWorld/MercedesAmgGt63FmodEngine.cs";
        Require(transition.addedVehicleSource!=null&&transition.addedVehicleSource.path==addedVehicle&&actualAll.Remove(addedVehicle),"Only the exact separately reviewed new FMOD vehicle source is permitted in addition to the catalog helper");
        Require(vehicleReview.addedFiles!=null&&vehicleReview.addedFiles.Count==1,"Complete independent added-source review required");var addedReview=vehicleReview.addedFiles[0];
        Require(addedReview!=null&&addedReview.path==addedVehicle&&addedReview.reviewedCompleteFile&&addedReview.reviewedSnapshotStillCurrent&&addedReview.reviewedCurrentSha256==transition.addedVehicleSource.sha256&&addedReview.snapshotSha256==addedReview.reviewedCurrentSha256,"New FMOD producer differs from actual complete reviewed source");
        ReadPin(addedVehicle,transition.addedVehicleSource.sha256);ReadPin(addedReview.snapshot,addedReview.snapshotSha256);
        Require(NeonStaticWorldProducerScope.Includes(addedVehicle),"New FMOD source must remain a pinned static producer, never an excluded sixth role");
        Require(closure.sourcePins!=null&&closure.sourcePins.Count==594&&actualAll.Count==594,"Historical producer inventory changed");int unchanged=0,vehicleCount=0,metadataCount=0;
        foreach(var p in closure.sourcePins)
        {
            Require(actualAll.Remove(p.path),"Historical source removed/duplicated: "+p.path);
            if(deltas.TryGetValue(p.path,out var d)){Require(p.sha256==d.oldSha256,"Delta old hash differs from actual compiled Final02 source");if(vehicle.Contains(p.path))vehicleCount++;else metadataCount++;}
            else{ReadPin(p.path,p.sha256);unchanged++;}
        }
        Require(actualAll.Count==0&&unchanged==587&&vehicleCount==5&&metadataCount==2,"Historical transition coverage incomplete");
        var current=new HashSet<string>(StringComparer.Ordinal);foreach(string path in Directory.GetFiles("Assets/Scripts/OpenWorld","*.cs",SearchOption.TopDirectoryOnly))if(NeonStaticWorldProducerScope.Includes(path))current.Add(path.Replace('\\','/'));
        foreach(string name in new[]{"NeonMapUrbanBakeBuilder","NeonMapUrbanLayoutValidation","NeonMapUrbanGeometryValidation"})current.Add("Assets/Editor/OpenWorld/"+name+".cs");
        VerifyPins(transition.currentStaticProducerPins);Require(current.Count==591&&transition.currentStaticProducerPins.Count==591,"Complete current591 static producer set required");foreach(var p in transition.currentStaticProducerPins)Require(current.Remove(p.path),"Current producer set differs");Require(current.Count==0,"Current producer coverage missing");
        report.historicalClosurePreserved=true;report.currentStaticProducerScopeVerified=true;report.historicalUnchangedSources=unchanged;report.explicitVehicleDeltas=vehicleCount;report.explicitMetadataDeltas=metadataCount;report.currentStaticProducerCount=591;report.explicitNewVehicleSources=1;
    }
    static void VerifyPrior(Input input)
    {
        var p=JsonUtility.FromJson<Prior>(ReadPin(input.priorNativeProof,input.priorNativeProofSha256));
        Require(p!=null&&p.completed&&!p.passed&&!p.candidateExported&&p.freshUrbanPlanner,"Prior Final02 must remain the actual completed failed/unpublished native result");
        Require(p.mapSha256==input.mapSha256&&p.referenceDefinitionSha256==input.definitionSha256&&p.nativeLines==input.nativeLines&&p.parcels==input.parcels&&p.buildingRecords==input.buildingRecords&&p.placedBuildings==input.placedBuildings&&p.unplacedBuildings==input.unplacedBuildings,"Final02 placement inventory changed");
        string[] required={"ExactCurrentSourceBindings","FreshCurrentUrbanPlanner","CurrentUrbanParcelGeometry","CurrentFreshLayoutFacadeBank","CurrentActualUrbanMeshesColliders"};
        Require(p.stages!=null&&p.stages.Count==6,"Unexpected Final02 stage inventory");
        for(int i=0;i<required.Length;i++)Require(p.stages[i].name==required[i]&&p.stages[i].passed,"Final02 required native stage did not pass: "+required[i]);
        Require(p.stages[5].name=="CurrentActualBodyPairsTerrainPoi"&&!p.stages[5].passed,"Final02 original physical failure must remain intact");
        var old=JsonUtility.FromJson<NeonReferenceUrbanPhysicalValidation.Report>(ReadPin(input.priorPhysicalFailure,input.priorPhysicalFailureSha256));
        Require(old!=null&&old.completed&&!old.passed&&old.bodies==0&&old.error!=null&&old.error.Contains("Actual production source root pose differs"),"Pinned original first-body pose failure differs");
        var parcel=Read<NeonMapUrbanLayoutValidation.Report>(Parcel);var mesh=Read<NeonMapUrbanGeometryValidation.Report>(Mesh);var facade=Read<NeonMapFacadeBake.Report>(Facade);
        Require(parcel.sourceAndParcelPass&&parcel.failures.Count==0&&parcel.geometrySha256==input.parcelSha256&&parcel.plannedBuildings==input.placedBuildings&&parcel.rawMapBlocks==input.parcels&&parcel.mapShaBefore==input.mapSha256&&parcel.mapShaAfter==input.mapSha256,"Current full native parcel evidence differs");
        Require(mesh.actualMeshColliderPass&&mesh.failures.Count==0&&mesh.bodyColliders==input.placedBuildings&&mesh.plannedBuildings==input.placedBuildings&&mesh.unsupportedColliders==0&&mesh.obstructionPairs==0&&mesh.actualRenderedTriangles==input.actualRenderedTriangles&&mesh.buildingSha256==input.buildingSha256&&mesh.parcelSha256==input.parcelSha256&&mesh.mapShaBefore==input.mapSha256&&mesh.mapShaAfter==input.mapSha256,"Actual completed all-mesh/collider evidence differs");
        Require(facade.reviewedForGeometryBinding&&facade.sourceAssetsUnchanged&&facade.geometryAndLodsUnchanged&&facade.materialPropertyCopiesPass&&facade.shaderImportPass&&facade.failures.Count==0&&facade.mapSha256==input.mapSha256&&facade.buildingSha256==input.buildingSha256&&facade.sourceBankSha256==parcel.externalBankSha256,"Completed native facade evidence differs");
        foreach(var binding in facade.bindings)
        {
            string original=Hash(binding.path)+"|"+AssetDatabase.GetAssetDependencyHash(binding.path).ToString();
            using(var sha=SHA256.Create())Require(BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(original))).Replace("-","").ToLowerInvariant()==binding.sourceSha256,"Native facade original asset/dependency differs: "+binding.path);
        }
    }
    public static void Run()
    {
        string output=Arg("-neon-reference-resume-proof-output");var r=new Report{utc=DateTime.UtcNow.ToString("o"),selfSha256=Hash(Self)};
        bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce,fresh=NeonMapUrbanLayout.ForceFreshOfflinePreparation;
        Input input=null;CompiledClosure closure=null;Transition transition=null;int exit=1;bool writeOutput=false;
        try
        {
            NeonMapEditorProjectGuard.Require();Require(!Application.isPlaying&&NeonReferenceWorldRevision.Enabled,"Current offline main project required");Require(!File.Exists(output),"Fresh unused resume proof output required");writeOutput=true;
            r.inputPath=Arg("-neon-reference-resume-input");r.inputSha256=Arg("-neon-reference-resume-input-sha256");input=JsonUtility.FromJson<Input>(ReadPin(r.inputPath,r.inputSha256));Require(input!=null&&input.format==1&&input.status=="UNAPPROVED_NATIVE_RESUME_INPUT","Explicit unapproved continuation input required");
            VerifyPins(input.pins);Require(Hash("Assets/Resources/NeonMap/MasterPlan.txt")==input.mapSha256&&Hash("Assets/Resources/NeonReferenceWorld/Definition.json")==input.definitionSha256,"Current map/definition differs");
            r.compiledClosurePath=Arg("-neon-reference-compiled-closure");r.compiledClosureSha256=Arg("-neon-reference-compiled-closure-sha256");closure=JsonUtility.FromJson<CompiledClosure>(ReadPin(r.compiledClosurePath,r.compiledClosureSha256));r.transitionPath=Arg("-neon-reference-source-transition");r.transitionSha256=Arg("-neon-reference-source-transition-sha256");transition=JsonUtility.FromJson<Transition>(ReadPin(r.transitionPath,r.transitionSha256));VerifyCompiledClosure(closure,transition,r);Require(closure.priorNativeProofSha256==input.priorNativeProofSha256,"Compiled closure belongs to another native epoch");r.sourceClosureVerified=true;
            VerifyPrior(input);r.priorEvidenceVerified=true;
            NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;NeonMapUrbanLayout.ForceFreshOfflinePreparation=false;
            NeonExactRoadLayoutValidation.Validate();NeonReferenceModernPaletteBake.ValidateForBuild();
            var prepared=Read<Prepared>(Snapshot);Require(prepared!=null&&prepared.format==NeonMapUrbanLayout.ReviewedBakeFormat&&!prepared.geometryReviewed&&!prepared.productionApproval&&prepared.payloadSha256==input.payloadSha256&&NeonMapUrbanLayout.BakeSha256(prepared.payloadJson)==input.payloadSha256&&prepared.sourceInputsSha256==input.sourceInputsSha256&&prepared.sourceInputsSha256==NeonMapUrbanLayout.ReviewedBakeSourceInputsSha256()&&prepared.preparationPinsSha256==NeonMapUrbanLayout.BakeProducerPinsSha256(prepared.preparationPins),"Exact unreviewed native preparation provenance differs");
            foreach(var pin in prepared.preparationPins)ReadPin(pin.path,pin.sha256);
            NeonMapUrbanLayout.ResetForImportedBank();NeonMapUrbanLayout.Prepare();var u=NeonMapUrbanLayout.Shared;
            Require(u.RestoredFromUnreviewedEditorSnapshot&&!u.RestoredFromReviewedBake&&u.MapSha256==input.mapSha256&&u.BuildingSha256==input.buildingSha256&&u.GeometrySha256==input.parcelSha256&&u.NativeLines==input.nativeLines&&u.Parcels.Count==input.parcels&&u.Buildings.Count==input.buildingRecords&&NeonMapUrbanLayout.BakeSha256(JsonUtility.ToJson(u.CaptureCompletePlacementData(),false))==input.payloadSha256,"Actual restored complete native placement differs from Final02");
            int placed=0,unplaced=0;foreach(var b in u.Buildings){if(b.Placed)placed++;else unplaced++;}Require(placed==input.placedBuildings&&unplaced==input.unplacedBuildings,"Incomplete restored body inventory");r.exactUnreviewedSnapshotRestored=true;r.placedBuildings=placed;r.inheritedActualRenderedTriangles=input.actualRenderedTriangles;
            var facade=NeonMapFacadeTreatment.ActiveBank;var facadeProof=Read<NeonMapFacadeBake.Report>(Facade);Require(facade!=null&&facade.reviewed&&facade.policyHash==facadeProof.policyHash,"Production facade bank differs from the completed native binding");
            var args=Environment.GetCommandLineArgs();int physicalOutputIndex=Array.IndexOf(args,"-neon-reference-physical-proof-output");Require(physicalOutputIndex<0||(physicalOutputIndex+1<args.Length&&Path.GetFullPath(args[physicalOutputIndex+1])==Path.GetFullPath(NeonReferenceUrbanPhysicalValidation.DefaultReport)),"Resume must write the current physical default proof; archive prior failures separately");
            NeonReferenceUrbanPhysicalValidation.Report physical;
            if(Array.IndexOf(args,"-neon-reference-reuse-physical-sha256")>=0)
            {
                r.standalonePhysicalProofSha256=Arg("-neon-reference-reuse-physical-sha256");physical=JsonUtility.FromJson<NeonReferenceUrbanPhysicalValidation.Report>(ReadPin(NeonReferenceUrbanPhysicalValidation.DefaultReport,r.standalonePhysicalProofSha256));r.physicalProofReused=true;
            }
            else{physical=NeonReferenceUrbanPhysicalValidation.Export();r.freshPhysicalPassed=physical.passed;}
            Require(physical!=null&&physical.completed&&physical.passed&&physical.sourceInputsUnchanged&&physical.bodies==placed&&physical.nativePoseInstancesChecked==placed&&physical.terrainSupportWitnesses==placed*5,"Complete current native physical/terrain/POI guard failed");NeonReferenceUrbanPhysicalValidation.ValidateForBuild();
            Require(Hash(Self)==r.selfSha256,"Resume source changed during native job");VerifyPins(input.pins);ReadPin(r.transitionPath,r.transitionSha256);VerifyCompiledClosure(closure,transition,r);if(r.physicalProofReused)ReadPin(NeonReferenceUrbanPhysicalValidation.DefaultReport,r.standalonePhysicalProofSha256);ReadPin(r.inputPath,r.inputSha256);ReadPin(r.compiledClosurePath,r.compiledClosureSha256);VerifyPrior(input);r.inputsUnchanged=true;
            NeonMapUrbanBakeBuilder.PublishFromCurrentReview();r.currentCachePublished=true;NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();NeonReferenceUrbanPhysicalValidation.ValidateForBuild();
            r.physicalProofSha256=Hash(NeonReferenceUrbanPhysicalValidation.DefaultReport);r.passed=true;exit=0;
        }
        catch(Exception e){r.error=e.ToString();Debug.LogException(e);}
        finally
        {
            NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;NeonMapUrbanLayout.ForceFreshOfflinePreparation=fresh;r.completed=true;r.finishedUtc=DateTime.UtcNow.ToString("o");
            if(writeOutput){Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));File.WriteAllText(output,JsonUtility.ToJson(r,true),new UTF8Encoding(false));}if(Application.isBatchMode)EditorApplication.Exit(exit);
        }
    }
}
#endif
