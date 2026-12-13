#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using PackageInfo=UnityEditor.PackageManager.PackageInfo;
using UnityEngine;

// One explicit retry of the ordinary publisher after RecoveryUrban05 failed.
// The retained Urban05 complete road/mesh SAT remains an Urban05 measurement.
// A fresh native seven-source/all-body physical audit must reproduce its shape
// and pose signatures before those immutable SAT results may be reused.
public static class NeonReferenceUrbanPublishRecovery
{
    const string Self="Assets/Editor/OpenWorld/NeonReferenceUrbanPublishRecovery.cs";
    const string Root="WorldRecovery20261115/PublishRecovery01";
    const string ManifestPath=Root+"/Input-Manifest.json";
    const string ApprovalPath=Root+"/Root-Approval.json";
    const string Output=Root+"/Native/Actual-Publish-Recovery.json";
    const string FreshPhysical=Root+"/Native/Fresh-Actual-Physical.json";
    const string Urban="Assets/Resources/NeonMap/UrbanLayout.json";
    const string U05="WorldRecovery20261115/NativeProofs/Urban05/Actual-Recovery.json";
    const string Process="WorldRecovery20261115/Native/RecoveryUrban05/Process.json";
    const string Folder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau";
    const string Parcel=Folder+"/Karten-Neubau-Bauflaechen-Pruefung.json";
    const string Mesh=Folder+"/Karten-Neubau-Ist-Mesh-Pruefung.json";
    const string Facade=Folder+"/Fassaden-Nacht/Fassadenbank-Pruefung.json";
    const string Palette="Projektmaterial/WorldReference20261115/ModernSourcePalette.json";
    const string Fmod="Assets/Scripts/OpenWorld/Supra900FmodEngine.cs";
    const string Effects="Assets/Scripts/OpenWorld/Supra900Effects.cs";
    const string Payload="1e060ec16fea32122a048636ecc1f30fc29d16db9c3e835248ad37ee04ab40dd";
    const string InputUrban="e828d819d550153873310d603a98013674e6a5e05d3e3a89bd4437f517509801";
    const string OldFmod="aec45baf22476bb5994f6e3802c29e25bbe80b7dcfe135787d49d4ca1d280f43";
    const string OldEffects="3e38a078415e147eeefe559570e8b16d42f05b6a4147b17fe952fd90b6c925ee";
    [Serializable] public sealed class Pin{public string path,sha256;public long bytes;}
    [Serializable] public sealed class Transition{public string path,beforeSha256,afterSha256;}
    [Serializable] public sealed class Manifest
    {
        public int format;public string helperPath,helperSha256;
        public List<Pin> frozenPins=new List<Pin>();
        public List<Transition> transitions=new List<Transition>();
        public List<string> allCSharpPaths=new List<string>(),resourcePaths=new List<string>();
    }
    [Serializable] sealed class Approval
    {
        public int format;public bool rootApproved,independentReviewAccepted,twoSourcesRemainIncluded,bothOldAndCurrentRawSourcesReviewed;
        public string reviewedBy,approvalKind,manifestSha256,helperSha256,reviewEvidencePath,reviewEvidenceSha256;
        public List<Transition> transitions;
    }
    [Serializable] sealed class ProcessEvidence{public string stage,projectKind;public int exitCode;public bool evidenceReconstructed;}
    [Serializable] sealed class Archive{public string path,archivePath,beforeSha256,afterSha256;}
    [Serializable] sealed class Report
    {
        public string utc,finishedUtc,error,helperSha256,manifestSha256,approvalSha256,reviewEvidencePath,reviewEvidenceSha256;
        public string inputUrbanSha256=InputUrban,outputUrbanSha256,payloadSha256=Payload,retainedUrban05Sha256,retainedMeshSha256,retainedPhysicalSha256,freshPhysicalSha256;
        public bool completed,passed,normalPublisherUsed,normalCurrentBuildGuardPassed,exactPayloadPreserved;
        public bool publisherRollbackPerformed,publisherRollbackSucceeded;
        public bool sourceClosureUnchangedDuringRetry,twoSourcesRemainIncluded,freshNativePhysicalPerformed,sourceMeshAndAllPoseSignaturesIdentical;
        public bool retainedUrban05OverallPassed=false,retainedUrban05MeshSatReused=false,freshCompleteMeshSatPerformed=false;
        public bool sourcePlannerExecuted=false,oldAndCurrentRawSourcesReviewed,wholeWorldAccepted=false,vehicleDrivePassed=false,fpsMeasured=false,windowsAccepted=false;
        public int retainedMeshBodies=3085,freshPhysicalBodies;public long retainedMeshTriangles=738923512;
        public string scope="Ordinary current publisher retry only. RecoveryUrban05 overall failed; its completed actual mesh/parcel/facade/physical substages remain immutable, dated Urban05 evidence. Fresh native seven-source geometry/no-MonoBehaviour and every-body pose/terrain/protected-POI signatures must equal Urban05 before reusing its full road/mesh SAT. Exactly two explicitly reviewed included Supra source transitions, with exact old/current raw bytes independently reviewed and separately Root approved; no exclusion or generic source-change waiver. No planner, new complete mesh SAT, full-world, vehicle, rendered appearance, FPS or Windows acceptance.";
        public List<Archive> writes=new List<Archive>();
    }
    static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static string Resolve(string path)
    {
        if(!path.StartsWith("Packages/",StringComparison.Ordinal)||File.Exists(path))return path;
        var package=PackageInfo.FindForAssetPath(path);Need(package!=null,"Actual package unavailable: "+path);
        return Path.Combine(package.resolvedPath,path.Substring(("Packages/"+package.name+"/").Length));
    }
    static string Hash(string path){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(Resolve(path)))).Replace("-","").ToLowerInvariant();}
    static T Read<T>(string path)=>JsonUtility.FromJson<T>(File.ReadAllText(path).TrimStart('\ufeff'));
    static string Arg(string flag){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,flag);Need(i>=0&&i+1<a.Length,"Explicit pinned argument required: "+flag);return a[i+1];}
    static void PinCheck(Pin p){Need(File.Exists(Resolve(p.path))&&Hash(p.path)==p.sha256&&new FileInfo(Resolve(p.path)).Length==p.bytes,"Frozen source/evidence changed: "+p.path);}
    static string[] CsPaths()=>Directory.GetFiles("Assets","*.cs",SearchOption.AllDirectories).Select(p=>p.Replace('\\','/')).OrderBy(p=>p,StringComparer.Ordinal).ToArray();
    static string[] ResourcePaths()=>new[]{"Assets/Resources/NeonMap","Assets/Resources/NeonReferenceWorld","Assets/Resources/NeonMapFacade"}.SelectMany(p=>Directory.GetFiles(p,"*",p.EndsWith("NeonMapFacade",StringComparison.Ordinal)?SearchOption.AllDirectories:SearchOption.TopDirectoryOnly)).Select(p=>p.Replace('\\','/')).Where(p=>p!=Urban).OrderBy(p=>p,StringComparer.Ordinal).ToArray();
    static void VerifyClosure(Manifest m,string manifestSha,string approvalSha,string helperSha,Approval a,bool reload)
    {
        Need(!reload&&!EditorApplication.isCompiling&&!Application.isPlaying,"Compilation/reload/PlayMode invalidates this retry");
        Need(Hash(Self)==helperSha&&Hash(ManifestPath)==manifestSha&&Hash(ApprovalPath)==approvalSha&&Hash(a.reviewEvidencePath)==a.reviewEvidenceSha256,"Reviewed retry inputs changed");
        Need(CsPaths().SequenceEqual(m.allCSharpPaths.Concat(new[]{Self}).OrderBy(p=>p,StringComparer.Ordinal)),"Exact current C# inventory changed");
        Need(ResourcePaths().SequenceEqual(m.resourcePaths),"Frozen spatial/facade resource inventory changed");
        foreach(var p in m.frozenPins)PinCheck(p);
        NeonStaticWorldProducerScope.RequireCurrentRoles();
        foreach(var t in m.transitions)Need(NeonStaticWorldProducerScope.Includes(t.path)&&Hash(t.path)==t.afterSha256,"Reviewed Supra source must remain current and INCLUDED: "+t.path);
    }
    static void ValidateTransitions(Manifest m,Approval a,NeonReferenceWorldRecovery.Proof old,NeonMapUrbanLayout.BakeDocument doc)
    {
        Need(m.transitions.Count==2&&a.transitions!=null&&a.transitions.Count==2,"Exactly two approved included-source transitions required");
        var required=new Dictionary<string,string>(StringComparer.Ordinal){{Fmod,OldFmod},{Effects,OldEffects}};
        foreach(var t in m.transitions)
        {
            Need(required.TryGetValue(t.path,out string before)&&t.beforeSha256==before&&t.afterSha256==Hash(t.path),"Unexpected transition: "+t.path);required.Remove(t.path);
            var accepted=a.transitions.Single(v=>v.path==t.path);Need(accepted.beforeSha256==t.beforeSha256&&accepted.afterSha256==t.afterSha256,"Root approved a different source transition");
        }
        Need(required.Count==0&&old.sourcePinsBefore.Count==1323,"Exact Urban05 source baseline required");
        int changed=0;foreach(var pin in old.sourcePinsBefore)
        {
            var transition=m.transitions.SingleOrDefault(t=>t.path==pin.path);
            if(transition!=null){Need(pin.sha256==transition.beforeSha256,"Urban05 transition origin differs");changed++;}
            else Need(Hash(pin.path)==pin.sha256,"Unreviewed Urban05 source changed: "+pin.path);
        }
        Need(changed==2&&doc.producerPins.Count==592,"Exact current publisher producer baseline required");
        changed=0;foreach(var pin in doc.producerPins)
        {
            var t=m.transitions.SingleOrDefault(v=>v.path==pin.path);
            if(t!=null){Need(pin.sha256==t.beforeSha256,"Published Urban05 transition origin differs");changed++;}
            else Need(Hash(pin.path)==pin.sha256,"Other included producer changed: "+pin.path);
        }
        Need(changed==2,"Both Supra sources must remain represented in publisher pins");
    }
    static void ValidateRetained(NeonReferenceWorldRecovery.Proof old,ProcessEvidence process)
    {
        Need(process.stage=="RecoveryUrban05"&&process.projectKind=="existing MAIN"&&process.exitCode==1&&!process.evidenceReconstructed,"Actual failed Main process evidence required");
        Need(old.completed&&!old.passed&&!old.sourceInputsUnchanged&&!old.sourcePlannerExecuted&&!old.historicalWorldPassInherited&&old.retainedCoordinateInputRestored&&old.actualRenderedTriangles==738923512&&old.placedBuildings==3085&&old.buildingRecords==3133&&old.parcels==1450,"Urban05 completed substages and overall failure must remain explicit");
        string[] stages={"CurrentNativeSourcePaletteAndFreshRoles","RestorePreservedCoordinateInputWithoutPlanner","FreshActualParcelGeometry","FreshNativeFacadeBank","FreshCompleteActualSourceMeshesColliders","FreshAllBodiesTerrainProtectedPoi","CheckFreshCoordinateAndSourceClosureBeforePublish","NormalPublishFromNewActualNativeReviews"};
        Need(old.stages.Count==8,"Exact Urban05 stage inventory required");for(int i=0;i<8;i++)Need(old.stages[i].name==stages[i]&&old.stages[i].passed==(i<7),"Unexpected retained stage semantics: "+stages[i]);
        Need(old.error.Contains("Urban source differs from reviewed placement cache: "+Fmod)&&old.stages[7].error.Contains("Urban source differs from reviewed placement cache: "+Fmod),"Retry requires the actual specific publication failure");
        var mesh=Read<NeonMapUrbanGeometryValidation.Report>(Mesh);var parcel=Read<NeonMapUrbanLayoutValidation.Report>(Parcel);var facade=Read<NeonMapFacadeBake.Report>(Facade);
        Need(mesh.actualMeshColliderPass&&mesh.failures.Count==0&&mesh.bodyColliders==3085&&mesh.plannedBuildings==3085&&mesh.actualRenderedTriangles==738923512&&mesh.unsupportedColliders==0&&mesh.obstructionPairs==0,"Retained complete actual Urban05 mesh SAT required");
        Need(parcel.sourceAndParcelPass&&parcel.failures.Count==0&&parcel.plannedBuildings==3085&&facade.reviewedForGeometryBinding&&facade.sourceAssetsUnchanged&&facade.geometryAndLodsUnchanged&&facade.materialPropertyCopiesPass&&facade.shaderImportPass&&facade.failures.Count==0,"Actual Urban05 parcel/facade evidence required");
    }
    static void EquivalentPhysical(NeonReferenceUrbanPhysicalValidation.Report old,NeonReferenceUrbanPhysicalValidation.Report fresh)
    {
        Need(old.completed&&old.passed&&fresh.completed&&fresh.passed&&old.failures.Count==0&&fresh.failures.Count==0&&fresh.sourceInputsUnchanged,"Both native physical epochs must pass");
        Need(fresh.allCurrentSourcesMeasured&&fresh.allActualBodyPairsClear&&fresh.allCurrentParcelMasksClear&&fresh.allProtectedPoiReservationsClear&&fresh.allTerrainSupportsMeasured&&fresh.models==7&&fresh.bodies==3085&&fresh.colliders==3085&&fresh.nativePoseControls==6&&fresh.nativePoseInstancesChecked==3085&&fresh.terrainSupportWitnesses==15425&&fresh.renderedTriangles==738923512,"Fresh complete native physical/no-MonoBehaviour corpus required");
        Need(old.placementPoseSha256==fresh.placementPoseSha256&&old.mapSha256==fresh.mapSha256&&old.buildingSha256==fresh.buildingSha256&&old.parcelSha256==fresh.parcelSha256&&old.sourceBankSha256==fresh.sourceBankSha256&&old.sourceManifestHash==fresh.sourceManifestHash&&old.guardSourceSha256==fresh.guardSourceSha256&&old.terrainGeometrySha256==fresh.terrainGeometrySha256&&old.terrainProducerSha256==fresh.terrainProducerSha256&&old.poiProducerSha256==fresh.poiProducerSha256,"Fresh actual shapes/poses/map/terrain/POI signatures differ from Urban05");
        Need(old.sourceModels.Count==7&&fresh.sourceModels.Count==7,"Seven actual native source models required");
        foreach(var p in old.sourceModels){var n=fresh.sourceModels.Single(v=>v.id==p.id);Need(JsonUtility.ToJson(p,false)==JsonUtility.ToJson(n,false),"Actual source mesh/LOD/solid changed: "+p.id);}
        Need(old.rendererParts==fresh.rendererParts&&old.actualColliderPairs==fresh.actualColliderPairs&&old.actualPoiPrismPairs==fresh.actualPoiPrismPairs&&old.protectedReservations==fresh.protectedReservations,"Actual physical inventory changed");
    }
    static Archive SaveBefore(string path)
    {
        Need(File.Exists(path),"Existing publisher output required for exact rollback: "+path);string archive=Root+"/Native/Before/"+path;Need(!File.Exists(archive),"Immutable before-output already exists: "+archive);Directory.CreateDirectory(Path.GetDirectoryName(archive));File.Copy(path,archive);Need(Hash(path)==Hash(archive),"Before-output archive differs");return new Archive{path=path,archivePath=archive,beforeSha256=Hash(path)};
    }
    public static void Run()
    {
        var report=new Report{utc=DateTime.UtcNow.ToString("o")};int exit=1;bool writes=false,reload=false,outputFresh=!File.Exists(Output);
        bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce,freshFlag=NeonMapUrbanLayout.ForceFreshOfflinePreparation;
        Action<object> compiled=_=>reload=true;AssemblyReloadEvents.AssemblyReloadCallback reloaded=()=>reload=true;
        UnityEditor.Compilation.CompilationPipeline.compilationStarted+=compiled;AssemblyReloadEvents.beforeAssemblyReload+=reloaded;
        try
        {
            NeonMapEditorProjectGuard.Require();Need(NeonReferenceWorldRevision.Enabled&&!Application.isPlaying,"Offline current-reference Main project required");
            Need(!File.Exists(Output)&&!File.Exists(FreshPhysical)&&!Directory.Exists(Root+"/Native/Before"),"Use this retry only once; preserve every actual result");
            Need(Path.GetFullPath(Arg("-neon-reference-physical-proof-output"))==Path.GetFullPath(FreshPhysical),"Fresh native physical output must use the new fixed path; never overwrite Urban05 evidence");
            string self=Arg("-neon-publish-recovery-helper-sha256"),manifestSha=Arg("-neon-publish-recovery-manifest-sha256"),approvalSha=Arg("-neon-publish-recovery-approval-sha256");
            Need(Hash(Self)==self&&Hash(ManifestPath)==manifestSha&&Hash(ApprovalPath)==approvalSha,"Explicit reviewed retry hashes differ");
            var m=Read<Manifest>(ManifestPath);var a=Read<Approval>(ApprovalPath);
            Need(m.format==1&&m.helperPath==Self&&m.helperSha256==self&&a.format==1&&a.rootApproved&&a.reviewedBy=="root"&&a.approvalKind=="URBAN05_EXACT_TWO_INCLUDED_SOURCE_PUBLISH_RETRY"&&a.independentReviewAccepted&&a.twoSourcesRemainIncluded&&a.bothOldAndCurrentRawSourcesReviewed&&a.manifestSha256==manifestSha&&a.helperSha256==self,"Separate manual Root approval of this concrete exact retry required");
            Need(a.reviewEvidencePath!=null&&a.reviewEvidencePath.StartsWith("WorldRecovery20261115/SupraSourceTransition01/",StringComparison.Ordinal)&&Path.GetFullPath(a.reviewEvidencePath).StartsWith(Path.GetFullPath("WorldRecovery20261115/SupraSourceTransition01")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"Independent current Supra review must use the exact owned review folder");
            report.helperSha256=self;report.manifestSha256=manifestSha;report.approvalSha256=approvalSha;report.reviewEvidencePath=a.reviewEvidencePath;report.reviewEvidenceSha256=a.reviewEvidenceSha256;
            VerifyClosure(m,manifestSha,approvalSha,self,a,reload);Need(Hash(Urban)==InputUrban,"Actual partially published Urban05 resource differs");
            var old=Read<NeonReferenceWorldRecovery.Proof>(U05);ValidateRetained(old,Read<ProcessEvidence>(Process));
            var input=Read<NeonMapUrbanLayout.BakeDocument>(Urban);ValidateTransitions(m,a,old,input);
            foreach(var t in m.transitions)
            {
                string name=Path.GetFileNameWithoutExtension(t.path);Need(Hash("WorldRecovery20261115/SupraSourceTransition01/"+name+".native05.cs.raw")==t.beforeSha256&&Hash("WorldRecovery20261115/SupraSourceTransition01/"+name+".current.cs.raw")==t.afterSha256,"Exact reviewed old/current raw source bytes required: "+t.path);
            }
            report.oldAndCurrentRawSourcesReviewed=true;
            report.retainedUrban05Sha256=Hash(U05);report.retainedMeshSha256=Hash(Mesh);report.retainedPhysicalSha256=Hash(NeonReferenceUrbanPhysicalValidation.DefaultReport);
            NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;NeonMapUrbanLayout.ForceFreshOfflinePreparation=false;
            NeonReferenceModernPaletteBake.ValidateForBuild();NeonExactRoadProfiles.PrepareAcceptedBake();NeonExactRoadLayoutValidation.Validate();
            var direct=NeonMapUrbanLayout.RestoreReviewedBakeJson(File.ReadAllText(Urban));Need(direct.RestoredFromReviewedBake,"Independent retained input restoration failed");
            NeonMapUrbanLayout.ResetForImportedBank();NeonMapUrbanLayout.Prepare();var layout=NeonMapUrbanLayout.Shared;
            Need(layout.RestoredFromReviewedBake&&!layout.RestoredFromUnreviewedEditorSnapshot&&layout.ReviewedBakePayloadSha256==Payload&&input.payloadSha256==Payload&&JsonUtility.ToJson(layout.CaptureCompletePlacementData(),false)==input.payloadJson&&NeonMapUrbanLayout.CompareCompletePlacementData(layout.CaptureCompletePlacementData(),direct.CaptureCompletePlacementData()).Count==0,"Exact complete retained coordinate/source/float-bit restoration required; no planner fallback");
            var oldPhysical=Read<NeonReferenceUrbanPhysicalValidation.Report>(NeonReferenceUrbanPhysicalValidation.DefaultReport);
            var fresh=NeonReferenceUrbanPhysicalValidation.Export();report.freshNativePhysicalPerformed=true;report.freshPhysicalSha256=Hash(FreshPhysical);EquivalentPhysical(oldPhysical,fresh);report.sourceMeshAndAllPoseSignaturesIdentical=true;report.freshPhysicalBodies=fresh.bodies;
            VerifyClosure(m,manifestSha,approvalSha,self,a,reload);Need(Hash(Urban)==InputUrban,"Coordinate resource changed before publisher retry");
            foreach(string path in new[]{Urban,Urban+".meta",Folder+"/Urban-Offline-Review.UNPUBLISHED.candidate.json",Folder+"/Urban-Offline-Original-Payload.json",Folder+"/Urban-Offline-Restored-Payload.json",Folder+"/Urban-Offline-Roundtrip-Field-Differences.txt",Folder+"/Urban-Offline-Cache-Roundtrip.json"})report.writes.Add(SaveBefore(path));
            writes=true;NeonMapUrbanBakeBuilder.PublishFromCurrentReview();report.normalPublisherUsed=report.retainedUrban05MeshSatReused=true;
            NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();NeonReferenceUrbanPhysicalValidation.ValidateForBuild();report.normalCurrentBuildGuardPassed=true;
            var saved=NeonMapUrbanLayout.ValidateReviewedBakeDocument(File.ReadAllText(Urban));
            Need(saved.payloadJson==input.payloadJson&&saved.payloadSha256==Payload&&saved.sourceInputsSha256==input.sourceInputsSha256&&saved.parcelAuditSha256==input.parcelAuditSha256&&saved.actualMeshAuditSha256==input.actualMeshAuditSha256,"Ordinary publisher changed placement or retained measurement identity");
            Need(saved.producerPins.Count==592&&saved.producerPins.Count(p=>m.transitions.Any(t=>t.path==p.path&&t.afterSha256==p.sha256))==2,"Ordinary publisher must bind both current included Supra sources");
            VerifyClosure(m,manifestSha,approvalSha,self,a,reload);foreach(var p in report.writes)p.afterSha256=Hash(p.path);
            Need(report.writes.Single(p=>p.path==Urban+".meta").beforeSha256==Hash(Urban+".meta"),"Runtime resource GUID changed");
            report.outputUrbanSha256=Hash(Urban);report.exactPayloadPreserved=report.sourceClosureUnchangedDuringRetry=report.twoSourcesRemainIncluded=report.passed=true;exit=0;
        }
        catch(Exception e)
        {
            report.error=e.ToString();Debug.LogException(e);
            if(writes)try{report.publisherRollbackPerformed=true;foreach(var p in report.writes){Need(Hash(p.archivePath)==p.beforeSha256,"Exact publisher rollback archive changed");File.Copy(p.archivePath,p.path,true);Need(Hash(p.path)==p.beforeSha256,"Exact publisher rollback failed");}AssetDatabase.ImportAsset(Urban,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);report.publisherRollbackSucceeded=Hash(Urban)==InputUrban;}catch(Exception rollback){report.error+="\nROLLBACK FAILED: "+rollback;Debug.LogException(rollback);}
        }
        finally
        {
            UnityEditor.Compilation.CompilationPipeline.compilationStarted-=compiled;AssemblyReloadEvents.beforeAssemblyReload-=reloaded;
            NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;NeonMapUrbanLayout.ForceFreshOfflinePreparation=freshFlag;
            report.completed=true;report.finishedUtc=DateTime.UtcNow.ToString("o");
            if(outputFresh){Directory.CreateDirectory(Path.GetDirectoryName(Output));File.WriteAllText(Output,JsonUtility.ToJson(report,true),new UTF8Encoding(false));}
        }
        if(Application.isBatchMode)EditorApplication.Exit(exit);else if(exit!=0)throw new InvalidOperationException(report.error);
    }
}
#endif
