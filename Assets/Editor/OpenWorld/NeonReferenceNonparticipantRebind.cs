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

// Explicit one-epoch metadata bridge. The sixth vehicle source remains pinned.
// No planner, mesh producer, owner-SAT waiver or historical proof rewrite.
public static class NeonReferenceNonparticipantRebind
{
    const string Self="Assets/Editor/OpenWorld/NeonReferenceNonparticipantRebind.cs";
    const string Folder="Tools/WorldReference20261115/NonparticipantRebind02/Native";
    const string RootApproval="Tools/WorldReference20261115/StaticProducerScope07/Root-Approval.json";
    const string RootApprovalSha="ed743d1505cf25b87560832627dbd6c718f92306dea64e0a352027072daf4729";
    const string Review="Tools/WorldReference20261115/VehicleOfflineScope07/ReadOnly-Scope-Review.json";
    const string ReviewSha="ba312cdc16c730698bc052cc98f723616124bec5bf7a4a3b6ca016b3a8f185bc";
    const string RoleApprovalSha="19420fda99080c9e00fbe37443bdd9323c7d6323dacab4d94c607515a91a1f84";
    const string Urban="Assets/Resources/NeonMap/UrbanLayout.json";
    const string OldUrbanSha="805fc9518a45c6ebe2762b3b8882c99bdd0251f72ce074f3463ca190a9e68c28";
    const string PayloadSha="1e060ec16fea32122a048636ecc1f30fc29d16db9c3e835248ad37ee04ab40dd";
    const string SpatialInputSha="8b691578afbc343160a5df3509fa6a267afa69d48fbc039f2f717b26435afbbd";
    const string OldProducerSha="fd044e566098303d267e357ec0c8002fea6dcc7bf932126e83b600b4a4372f65";
    const string Fmod="Assets/Scripts/OpenWorld/MercedesAmgGt63FmodEngine.cs";
    const string OldFmodSha="b576bf07741edb23fee17d2cb5c95b1bf0996a19131a3148855abf49dcde8b0f";
    const string NewFmodSha="e9c2e23d669e815da77cc21242dc7b804478b2e0cb56d4f481334f65287de6d5";
    const string UrbanFolder="Projektmaterial/Strassenausbau/ExakteKarte/Neuaufbau";
    const string Parcel=UrbanFolder+"/Karten-Neubau-Bauflaechen-Pruefung.json";
    const string Mesh=UrbanFolder+"/Karten-Neubau-Ist-Mesh-Pruefung.json";
    const string Physical="Projektmaterial/WorldReference20261115/UrbanPhysical/Actual-Physical.json";
    const string Published06="Projektmaterial/WorldReference20261115/UrbanPublished06/Actual-City.json";
    const string Input201="Tools/WorldReference20261115/PhysicalPoseRoundtrip01/Resume-Input.UNAPPROVED.json";
    const string Palette="Projektmaterial/WorldReference20261115/ModernSourcePalette.json";
    const string CacheProof="Projektmaterial/Strassenausbau/Stadtfortsetzung20261112B/UrbanGeometryCache/Existing-Urban-Geometry-Cache.json";
    const string DetailFolder=UrbanFolder+"/Parzellen-Details";
    const string CandidateProof=DetailFolder+"/Parzellen-Details-Kandidat.json";
    const string SurfaceProof=DetailFolder+"/Parzellen-Details-Ist-Mesh-Pruefung.json";
    const string PublishProof=DetailFolder+"/Parzellen-Details-Publish-Proof.json";
    const string Accepted="Assets/Editor/NeonExactPreview/ParcelFrontage/Accepted.plan.json";
    const string RuntimeBank="Assets/Resources/NeonMap/ParcelFrontageBank.asset";
    const string OwnedRuntime="Assets/Resources/NeonMap/ParcelFrontage/";
    const string OldCandidateGeometry="5d818b4bdd353557bd27040b8aef2f3ed2a7f5cc6fb3d409380172a4a354d58c";
    [Serializable] public sealed class Pin{public string path,sha256;public long bytes;}
    [Serializable] sealed class Inputs{public List<Pin> pins;}
    [Serializable] sealed class Approval{public bool rootApproved,fmodExcluded,nativeGeometryRebound;public string reviewedBy,reviewEvidencePath,reviewEvidenceSha256,roleApprovalPath,roleApprovalSha256,fmodOldSha256,fmodCurrentSha256;}
    [Serializable] sealed class Prior{public bool completed,passed,currentCachePublished,inputsUnchanged;public string physicalProofSha256;public int placedBuildings;}
    [Serializable] public sealed class Change{public string path,beforeSha256,afterSha256,archivePath;public long beforeBytes,afterBytes;}
    [Serializable] public sealed class Bridge
    {
        public string utc,finishedUtc,error,selfSha256,rootApprovalSha256=RootApprovalSha,reviewSha256=ReviewSha;
        public string oldUrbanFileSha256=OldUrbanSha,newUrbanFileSha256,oldProducerPinsSha256=OldProducerSha,newProducerPinsSha256,payloadSha256=PayloadSha;
        public string oldCandidateGeometrySha256=OldCandidateGeometry,newCandidateGeometrySha256;
        public bool completed,passed,exactCompletePlacementUnchanged,allIncludedProducerPathsChecked,allImmutableSourceFilesUnchanged,normalPublisherUsed,normalCurrentBuildGuardPassed;
        public bool fmodStillPinned,ownerSatReused,freshOwnerSatPerformed=false,freshAllBodyTriangleAuditPerformed=false,freshSurfaceValidationPerformed;
        public bool featureMeshMaterialPoseFieldsUnchanged,normalFrontagePublisherUsed;
        public int placedBuildings,currentStaticProducers,unchangedIncludedProducers;public long inheritedOwnerTriangles;
        public bool wholeWorldAccepted=false,vehicleDrivePassed=false,fpsMeasured=false;
        public string scope="One exact Root-reviewed vehicle nonparticipation transition only. Prior native proofs retain their original bytes and dates. Normal current publisher and guards bind current included FMOD bytes; geometry reuse is explicit, not a new triangle/owner-SAT measurement. No driving, rendered appearance or FPS approval.";
        public List<Pin> beforeImmutablePins=new List<Pin>(),afterImmutablePins=new List<Pin>();public List<Change> metadataChanges=new List<Change>(),proofChanges=new List<Change>();
        public List<Pin> beforeRenderPins=new List<Pin>(),afterRenderPins=new List<Pin>(),beforeRuntimeRenderPins=new List<Pin>(),afterRuntimeRenderPins=new List<Pin>();
        public List<Change> ownedRuntimeChanges=new List<Change>();
    }
    static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static string Hash(byte[] bytes){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    static string Resolve(string path)
    {
        if(!path.StartsWith("Packages/",StringComparison.Ordinal)||File.Exists(path))return path;
        var package=PackageInfo.FindForAssetPath(path);Need(package!=null,"Actual package unavailable: "+path);
        return Path.Combine(package.resolvedPath,path.Substring(("Packages/"+package.name+"/").Length));
    }
    static string HashFile(string path)=>Hash(File.ReadAllBytes(Resolve(path)));
    static string ReadPin(string path,string sha){Need(HashFile(path)==sha,"Exact pinned input changed: "+path);return File.ReadAllText(Resolve(path));}
    static T Read<T>(string path)=>JsonUtility.FromJson<T>(File.ReadAllText(path));
    static List<Pin> Capture(IEnumerable<string> paths)=>paths.Distinct(StringComparer.Ordinal).OrderBy(p=>p,StringComparer.Ordinal).Select(p=>new Pin{path=p,sha256=HashFile(p),bytes=new FileInfo(Resolve(p)).Length}).ToList();
    static void Check(IEnumerable<Pin> pins){foreach(var p in pins)Need(HashFile(p.path)==p.sha256&&(p.bytes==0||new FileInfo(Resolve(p.path)).Length==p.bytes),"Source/evidence bytes changed: "+p.path);}
    static void Same(IReadOnlyList<Pin> a,IReadOnlyList<Pin> b){Need(a.Count==b.Count,"Source inventory changed");for(int i=0;i<a.Count;i++)Need(a[i].path==b[i].path&&a[i].sha256==b[i].sha256&&a[i].bytes==b[i].bytes,"Source inventory/content changed: "+a[i].path);}
    static string SelfPin()
    {var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-nonparticipant-helper-sha256");Need(i>=0&&i+1<args.Length,"Explicit reviewed helper SHA argument required");ReadPin(Self,args[i+1]);return args[i+1];}
    static void Context()
    {
        Need(!Application.isPlaying&&NeonReferenceWorldRevision.Enabled,"Offline reference world required");
        var a=JsonUtility.FromJson<Approval>(ReadPin(RootApproval,RootApprovalSha));ReadPin(Review,ReviewSha);ReadPin(NeonStaticWorldProducerScope.ApprovalPath,RoleApprovalSha);
        Need(a!=null&&a.rootApproved&&a.reviewedBy=="root"&&!a.fmodExcluded&&!a.nativeGeometryRebound&&a.reviewEvidencePath==Review&&a.reviewEvidenceSha256==ReviewSha&&a.roleApprovalPath==NeonStaticWorldProducerScope.ApprovalPath&&a.roleApprovalSha256==RoleApprovalSha&&a.fmodOldSha256==OldFmodSha&&a.fmodCurrentSha256==NewFmodSha,"Explicit exact Scope07 Root approval differs");
        NeonStaticWorldProducerScope.RequireCurrentRoles();ReadPin(Fmod,NewFmodSha);Need(NeonStaticWorldProducerScope.Includes(Fmod),"FMOD must remain an included producer");
    }
    static List<NeonMapUrbanLayout.BakeSourcePin> CurrentProducers()
    {
        var paths=Directory.GetFiles("Assets/Scripts/OpenWorld","*.cs",SearchOption.TopDirectoryOnly).Select(p=>p.Replace('\\','/')).Where(NeonStaticWorldProducerScope.Includes).ToList();
        foreach(string n in new[]{"NeonMapUrbanBakeBuilder","NeonMapUrbanLayoutValidation","NeonMapUrbanGeometryValidation"})paths.Add("Assets/Editor/OpenWorld/"+n+".cs");
        paths.Sort(StringComparer.Ordinal);return paths.Select(p=>new NeonMapUrbanLayout.BakeSourcePin{path=p,sha256=HashFile(p)}).ToList();
    }
    static void ExactProducerTransition(NeonMapUrbanLayout.BakeDocument old,Bridge report)
    {
        var now=CurrentProducers();Need(old.producerPinsSha256==OldProducerSha&&old.producerPins.Count==591&&now.Count==591,"Exact old/current591 producer set required");int changed=0;
        for(int i=0;i<now.Count;i++)
        {
            var p=old.producerPins[i];var n=now[i];Need(p.path==n.path,"Included producer added/removed: "+n.path);
            if(p.path==Fmod){Need(p.sha256==OldFmodSha&&n.sha256==NewFmodSha,"Only reviewed pinned FMOD transition allowed");changed++;}
            else Need(p.sha256==n.sha256,"Unreviewed included producer changed: "+p.path);
        }
        Need(changed==1,"Exactly one pinned included-source transition required");report.currentStaticProducers=591;report.unchangedIncludedProducers=590;report.allIncludedProducerPathsChecked=report.fmodStillPinned=true;
    }
    static List<Pin> HistoricalSources()
    {
        var input=JsonUtility.FromJson<Inputs>(ReadPin(Input201,"f7eb8b9905b3c0dcd5331bb30a74d5acaf60fc188af187d63eaef59f918ae854"));Need(input.pins!=null&&input.pins.Count==201,"Original201 spatial/evidence pins required");Check(input.pins);
        var palette=JsonUtility.FromJson<Inputs>(ReadPin(Palette,"e2ef6ec47d54308253c4109460b74891f2f94cfb994106514da40eb6be7d7778"));Need(palette.pins!=null&&palette.pins.Count==1570,"Original measured palette-source closure required");Check(palette.pins);
        ReadPin(Published06,"37505c7eb0a52cd6f783fd27a2818699ee5f6b38b5c766ed48e41948206eef45");ReadPin(Physical,"33f4886dccc47d463e48cdef35d484cae068cf8f3c8e3b17476352a2680f50d5");
        var p=Read<Prior>(Published06);Need(p.completed&&p.passed&&p.currentCachePublished&&p.inputsUnchanged&&p.placedBuildings==3085&&p.physicalProofSha256==HashFile(Physical),"Actual completed Published06 provenance differs");
        return Capture(input.pins.Select(pn=>pn.path).Concat(palette.pins.Select(pn=>pn.path)).Concat(new[]{Input201,Palette,Published06,Physical,RootApproval,Review,NeonStaticWorldProducerScope.ApprovalPath,Self}));
    }
    static Change Archive(string path,string folder)
    {
        var b=File.ReadAllBytes(path);string target=folder+"/Archive/"+path.Replace(':','_');Directory.CreateDirectory(Path.GetDirectoryName(target));
        if(File.Exists(target))Need(Hash(File.ReadAllBytes(target))==Hash(b),"Immutable pre-write archive differs: "+target);else File.WriteAllBytes(target,b);
        Need(HashFile(target)==Hash(b),"Archive verification failed");return new Change{path=path,beforeSha256=Hash(b),beforeBytes=b.LongLength,archivePath=target};
    }
    static void After(Change c){c.afterSha256=HashFile(c.path);c.afterBytes=new FileInfo(c.path).Length;}
    static void SaveReport(Bridge r,string path){r.finishedUtc=DateTime.UtcNow.ToString("o");File.WriteAllText(path,JsonUtility.ToJson(r,true),new UTF8Encoding(false));}
    static NeonMapUrbanLayout ExactRestoredLayout(NeonMapUrbanLayout.BakeDocument expected)
    {
        Need(!NeonMapUrbanLayout.ForceFreshOfflinePreparation,"Fresh planner flag forbidden for metadata bridge");
        // Validate before Shared can use its normal restore-or-plan entry point.
        var direct=NeonMapUrbanLayout.RestoreReviewedBakeJson(File.ReadAllText(Urban));Need(direct.RestoredFromReviewedBake,"Independent direct reviewed-cache restoration failed");
        NeonMapUrbanLayout.ResetForImportedBank();NeonMapUrbanLayout.Prepare();var layout=NeonMapUrbanLayout.Shared;
        Need(layout.RestoredFromReviewedBake&&!layout.RestoredFromUnreviewedEditorSnapshot&&layout.ReviewedBakePayloadSha256==PayloadSha,"Exact reviewed restoration required, never a new planner");
        var data=layout.CaptureCompletePlacementData();Need(JsonUtility.ToJson(data,false)==expected.payloadJson&&NeonMapUrbanLayout.BakeSha256(expected.payloadJson)==PayloadSha&&data.buildings.Count==3133&&data.buildings.Count(b=>b.placed)==3085&&data.parcels.Count==1450,"Complete exact placement/source/float-bit data changed");
        Need(NeonMapUrbanLayout.CompareCompletePlacementData(data,direct.CaptureCompletePlacementData()).Count==0,"Independent current placement restoration differs");return layout;
    }
    public static void RunUrban(){Execute(UrbanBridge);}
    public static void RunFrontageMetadata(){Execute(FrontageBridge);}
    static void Execute(Action action){try{action();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    static void UrbanBridge()
    {
        Context();string self=SelfPin(),outFolder=Folder+"/Urban";Directory.CreateDirectory(outFolder);Need(!File.Exists(outFolder+"/Native-Urban-Bridge.json"),"One-shot bridge report already exists");
        var report=new Bridge{utc=DateTime.UtcNow.ToString("o"),selfSha256=self};bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;
        Change change=null;bool publicationAttempted=false;
        try
        {
            ReadPin(Urban,OldUrbanSha);var old=Read<NeonMapUrbanLayout.BakeDocument>(Urban);Need(old.payloadSha256==PayloadSha&&old.sourceInputsSha256==SpatialInputSha&&old.reviewedBodyColliders==3085&&old.actualMeshAuditSha256=="95b3564a0db0879bf6c19aa6080747c4a280042662911e8d0f800dddcf92d444","Exact published06 urban input required");
            ExactProducerTransition(old,report);report.beforeImmutablePins=HistoricalSources();
            foreach(string p in new[]{Parcel,Mesh,Physical,Published06,Input201,Palette})Archive(p,outFolder);change=Archive(Urban,outFolder);report.metadataChanges.Add(change);report.metadataChanges.Add(Archive(Urban+".meta",outFolder));
            foreach(string name in new[]{"Urban-Offline-Review.UNPUBLISHED.candidate.json","Urban-Offline-Original-Payload.json","Urban-Offline-Restored-Payload.json","Urban-Offline-Roundtrip-Field-Differences.txt","Urban-Offline-Cache-Roundtrip.json"})report.proofChanges.Add(Archive(UrbanFolder+"/"+name,outFolder));
            NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();var layout=ExactRestoredLayout(old);
            Need(NeonMapUrbanLayout.ReviewedBakeSourceInputsSha256()==SpatialInputSha,"Actual spatial/source-bank input changed");NeonReferenceUrbanPhysicalValidation.ValidateForBuild();
            publicationAttempted=true;NeonMapUrbanBakeBuilder.PublishFromCurrentReview();NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();
            var now=Read<NeonMapUrbanLayout.BakeDocument>(Urban);Need(now.payloadJson==old.payloadJson&&now.payloadSha256==PayloadSha&&now.sourceInputsSha256==SpatialInputSha&&now.parcelAuditSha256==old.parcelAuditSha256&&now.actualMeshAuditSha256==old.actualMeshAuditSha256,"Normal publisher changed placement or historical evidence identity");
            Need(now.producerPinsSha256==NeonMapUrbanLayout.BakeProducerPinsSha256(CurrentProducers())&&now.producerPins.Single(p=>p.path==Fmod).sha256==NewFmodSha&&now.producerPinsSha256!=OldProducerSha,"Normal publisher did not pin current FMOD");
            report.afterImmutablePins=Capture(report.beforeImmutablePins.Select(p=>p.path));Same(report.beforeImmutablePins,report.afterImmutablePins);ReadPin(Self,self);ExactProducerTransition(old,report);foreach(var c in report.metadataChanges.Concat(report.proofChanges))After(c);Need(report.metadataChanges[1].beforeSha256==report.metadataChanges[1].afterSha256,"Urban Resource GUID/meta changed");
            report.newUrbanFileSha256=HashFile(Urban);report.newProducerPinsSha256=now.producerPinsSha256;report.placedBuildings=3085;report.exactCompletePlacementUnchanged=report.allImmutableSourceFilesUnchanged=report.normalPublisherUsed=report.normalCurrentBuildGuardPassed=report.completed=report.passed=true;
            SaveReport(report,outFolder+"/Native-Urban-Bridge.json");
        }
        catch(Exception e){report.error=e.ToString();if(publicationAttempted&&change!=null){foreach(var c in report.metadataChanges.Concat(report.proofChanges)){File.Copy(c.archivePath,c.path,true);Need(HashFile(c.path)==c.beforeSha256,"Exact urban metadata/proof rollback failed");}AssetDatabase.ImportAsset(Urban,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);}SaveReport(report,outFolder+"/Native-Urban-Bridge.FAILED.json");throw;}
        finally{NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;}
    }
    static List<Pin> BankDependencies(string path)
    {
        var paths=new SortedSet<string>(StringComparer.Ordinal);foreach(string d in AssetDatabase.GetDependencies(path,true))if(d!=path)
        {Need(File.Exists(Resolve(d)),"Actual bank dependency missing: "+d);paths.Add(d);if(File.Exists(Resolve(d+".meta")))paths.Add(d+".meta");}
        paths.Add(path+".meta");return Capture(paths);
    }
    static string ReplaceOnce(string value,string before,string after)
    {int at=value.IndexOf(before,StringComparison.Ordinal);Need(at>=0&&value.IndexOf(before,at+before.Length,StringComparison.Ordinal)<0,"Only one exact metadata value may change");return value.Substring(0,at)+after+value.Substring(at+before.Length);}
    static void FrontageBridge()
    {
        Context();string self=SelfPin(),outFolder=Folder+"/Frontage";Directory.CreateDirectory(outFolder);Need(!File.Exists(outFolder+"/Native-Frontage-Bridge.json"),"One-shot frontage bridge report already exists");
        var report=new Bridge{utc=DateTime.UtcNow.ToString("o"),selfSha256=self};bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;Change bankChange=null,planChange=null;bool writes=false;
        try
        {
            var urbanBridge=Read<Bridge>(Folder+"/Urban/Native-Urban-Bridge.json");Need(urbanBridge.completed&&urbanBridge.passed&&urbanBridge.selfSha256==self&&urbanBridge.rootApprovalSha256==RootApprovalSha&&urbanBridge.reviewSha256==ReviewSha&&urbanBridge.exactCompletePlacementUnchanged&&urbanBridge.allIncludedProducerPathsChecked&&urbanBridge.allImmutableSourceFilesUnchanged&&urbanBridge.normalCurrentBuildGuardPassed,"Completed current exact urban bridge required");
            ReadPin(Urban,urbanBridge.newUrbanFileSha256);var urban=Read<NeonMapUrbanLayout.BakeDocument>(Urban);Need(urban.payloadSha256==PayloadSha&&urban.sourceInputsSha256==SpatialInputSha&&urban.producerPinsSha256==urbanBridge.newProducerPinsSha256,"Current urban bridge output changed");
            NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();ExactRestoredLayout(urban);NeonReferenceUrbanPhysicalValidation.ValidateForBuild();
            var cache=Read<NeonMapUrbanGeometryCacheBake.Proof>(CacheProof);Need(cache.passed&&cache.publicationCompleted&&cache.allDraftCellsValidated&&cache.sourcePrefabGeometryBitIdentical&&cache.originalPlacementUnchanged&&cache.sourceBuildings==3085&&cache.externalPrefabBuildings==3085&&cache.urbanPayloadSha256==PayloadSha&&cache.producerSha256==urban.producerPinsSha256,"Normal geometry cache must be freshly baked after urban producer publication");
            report.beforeImmutablePins=HistoricalSources();var dependencies=BankDependencies(NeonMapParcelFrontageBank.CandidatePath);var runtimeDependencies=BankDependencies(RuntimeBank);report.beforeRenderPins=dependencies;report.beforeRuntimeRenderPins=runtimeDependencies;
            var owned=runtimeDependencies.Where(p=>p.path.StartsWith(OwnedRuntime,StringComparison.Ordinal)).Select(p=>p.path).ToHashSet(StringComparer.Ordinal);
            foreach(var p in dependencies.Where(p=>p.path.StartsWith("Assets/Editor/NeonExactPreview/ParcelFrontage/",StringComparison.Ordinal)&&p.path!=NeonMapParcelFrontageBank.CandidatePath+".meta"))
                Need(owned.Contains(OwnedRuntime+Path.GetFileName(p.path)),"Normal publication would create an unarchived runtime dependency: "+p.path);
            foreach(string p in owned.OrderBy(p=>p,StringComparer.Ordinal))report.ownedRuntimeChanges.Add(Archive(p,outFolder));
            var bank=AssetDatabase.LoadAssetAtPath<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.CandidatePath);Need(bank!=null&&!bank.approvedForRuntime&&bank.featureCount==4835&&bank.plantCount==1317&&bank.geometrySha256==OldCandidateGeometry&&NeonMapParcelFrontageBuilder.GeometryHash(bank)==OldCandidateGeometry&&bank.urbanProducerPinsSha256==OldProducerSha,"Exact original native candidate geometry/content required");
            ReadPin(Accepted,"28ba46cfd4c237c05fa2414e7fead0fefb09627dd173db74e6f8d86861171d4b");ReadPin(CandidateProof,"8dd266123a73ccbad8ab2ccb03bcb36f1f37d4963d29cb4907f4384dc8fb98ed");ReadPin(SurfaceProof,"37f86e2d9593bbe14bf5cd915e02b750d8199a2a43d50037d84ec1ee04ace806");
            var oldProof=Read<NeonMapParcelFrontageBuilder.Report>(CandidateProof);var oldSurface=Read<NeonMapParcelFrontageValidation.Report>(SurfaceProof);
            Need(oldProof.acceptedFeatures==4835&&oldProof.accessOwnerFeatures==3063&&oldProof.accessOwnerTriangles==733800147&&oldProof.accessOwnerBodyColliders==3063&&oldProof.accessVariantNegativeControls==2&&oldProof.accessOwnerInteriorNegativeControls==1&&oldProof.accessNeighborBandControls==6&&oldProof.geometrySha256==OldCandidateGeometry&&oldSurface.actualGeometryPass&&oldSurface.sourceInputsUnchanged&&oldSurface.intersections==0&&oldSurface.failures.Count==0,"Historical native owner SAT/surface evidence differs");
            foreach(string p in new[]{CandidateProof,CacheProof,Folder+"/Urban/Native-Urban-Bridge.json"})Archive(p,outFolder);
            foreach(string p in new[]{SurfaceProof,PublishProof})report.proofChanges.Add(Archive(p,outFolder));
            bankChange=Archive(NeonMapParcelFrontageBank.CandidatePath,outFolder);planChange=Archive(Accepted,outFolder);report.metadataChanges.Add(bankChange);report.metadataChanges.Add(planChange);report.metadataChanges.Add(Archive(RuntimeBank,outFolder));Archive(RuntimeBank+".meta",outFolder);
            string originalJson=EditorJsonUtility.ToJson(bank),oldManifest=bank.sourceManifestJson;var plan=Read<NeonMapParcelFrontageBank.Plan>(Accepted);Need(plan.features.Length==4835&&plan.pins.urbanFileSha256==OldUrbanSha&&plan.pins.urbanPayloadSha256==PayloadSha,"Exact accepted original features/owner inputs required");
            var source=JsonUtility.FromJson<NeonMapParcelFrontageBank.Pins>(oldManifest);Need(source.urbanFileSha256==OldUrbanSha&&source.urbanPayloadSha256==PayloadSha,"Original candidate owner source differs");
            string oldPlan=File.ReadAllText(Accepted);writes=true;
            bank.sourceManifestJson=ReplaceOnce(oldManifest,OldUrbanSha,urbanBridge.newUrbanFileSha256);bank.urbanProducerPinsSha256=urban.producerPinsSha256;bank.geometrySha256=NeonMapParcelFrontageBuilder.GeometryHash(bank);
            var projection=UnityEngine.Object.Instantiate(bank);
            try{projection.name=bank.name;projection.sourceManifestJson=oldManifest;projection.urbanProducerPinsSha256=OldProducerSha;projection.geometrySha256=OldCandidateGeometry;Need(EditorJsonUtility.ToJson(projection)==originalJson&&NeonMapParcelFrontageBuilder.GeometryHash(projection)==OldCandidateGeometry,"A non-header candidate field changed");}
            finally{UnityEngine.Object.DestroyImmediate(projection);}
            EditorUtility.SetDirty(bank);AssetDatabase.SaveAssetIfDirty(bank);File.WriteAllText(Accepted,ReplaceOnce(oldPlan,OldUrbanSha,urbanBridge.newUrbanFileSha256),new UTF8Encoding(false));
            AssetDatabase.ImportAsset(NeonMapParcelFrontageBank.CandidatePath,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);bank=AssetDatabase.LoadAssetAtPath<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.CandidatePath);
            Need(File.ReadAllText(Accepted)==ReplaceOnce(oldPlan,OldUrbanSha,urbanBridge.newUrbanFileSha256)&&bank.geometrySha256==NeonMapParcelFrontageBuilder.GeometryHash(bank),"Saved metadata-only candidate differs");
            Same(dependencies,BankDependencies(NeonMapParcelFrontageBank.CandidatePath));Check(dependencies);
            var fresh=NeonMapParcelFrontageValidation.Export();Need(fresh.actualGeometryPass&&fresh.sourceInputsUnchanged&&fresh.intersections==0&&fresh.failures.Count==0&&fresh.geometrySha256==bank.geometrySha256,"Fresh actual native road-face review failed");
            NeonMapParcelFrontageBuilder.PublishGeometryReviewedBank();report.afterRenderPins=BankDependencies(NeonMapParcelFrontageBank.CandidatePath);report.afterRuntimeRenderPins=BankDependencies(RuntimeBank);Same(dependencies,report.afterRenderPins);Same(runtimeDependencies,report.afterRuntimeRenderPins);
            report.afterImmutablePins=Capture(report.beforeImmutablePins.Select(p=>p.path));Same(report.beforeImmutablePins,report.afterImmutablePins);ReadPin(Self,self);ReadPin(Urban,urbanBridge.newUrbanFileSha256);NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();foreach(var c in report.metadataChanges.Concat(report.proofChanges))After(c);
            foreach(var c in report.ownedRuntimeChanges){After(c);Need(c.beforeSha256==c.afterSha256&&c.beforeBytes==c.afterBytes,"Normal publication changed an actual owned render-asset file: "+c.path);}
            report.newUrbanFileSha256=HashFile(Urban);report.newProducerPinsSha256=urban.producerPinsSha256;report.newCandidateGeometrySha256=bank.geometrySha256;report.ownerSatReused=true;report.inheritedOwnerTriangles=733800147;report.freshSurfaceValidationPerformed=report.featureMeshMaterialPoseFieldsUnchanged=report.normalFrontagePublisherUsed=report.allImmutableSourceFilesUnchanged=report.exactCompletePlacementUnchanged=report.fmodStillPinned=report.completed=report.passed=true;
            SaveReport(report,outFolder+"/Native-Frontage-Bridge.json");
        }
        catch(Exception e)
        {
            report.error=e.ToString();
            if(writes)
            {
                var restore=report.ownedRuntimeChanges.Concat(report.metadataChanges).Concat(report.proofChanges).ToArray();
                foreach(var c in report.ownedRuntimeChanges)Need(c.path.StartsWith(OwnedRuntime,StringComparison.Ordinal)&&Path.GetFullPath(c.path).StartsWith(Path.GetFullPath(OwnedRuntime).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"Rollback path outside owned generated runtime assets");
                foreach(var c in restore){File.Copy(c.archivePath,c.path,true);Need(HashFile(c.path)==c.beforeSha256,"Exact pre-write rollback failed: "+c.path);}
                foreach(var c in restore)if(c.path.StartsWith("Assets/",StringComparison.Ordinal)&&!c.path.EndsWith(".meta",StringComparison.Ordinal))AssetDatabase.ImportAsset(c.path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            }
            SaveReport(report,outFolder+"/Native-Frontage-Bridge.FAILED.json");throw;
        }
        finally{NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;}
    }
}
#endif
