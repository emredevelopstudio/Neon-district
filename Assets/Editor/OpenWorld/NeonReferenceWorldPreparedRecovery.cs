#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

// Fresh native evidence for preserved coordinates. Does not use the deleted
// world reports, the old metadata bridge or any fresh placement planner.
public static class NeonReferenceWorldPreparedRecovery
{
    const string Self="Assets/Editor/OpenWorld/NeonReferenceWorldPreparedRecovery.cs";
    const string Urban="Assets/Resources/NeonMap/UrbanLayout.json";
    const string Map="Assets/Resources/NeonMap/MasterPlan.txt";
    const string Palette="Assets/Resources/NeonReferenceWorld/ModernBuildings.asset";
    const string PaletteReport="Projektmaterial/WorldReference20261115/ModernSourcePalette.json";
    // Current1324 + these two standalone files + the separately reviewed native performance control.
    const int ExpectedCSharpCount=1327;
    static string[] preparedTransferFiles=Array.Empty<string>();
    const string ExpectedMap="238e15204eba332fd8b7ee3737a124333a7457823ac073864460959762ebb34c";
    const string DefaultOutput="WorldRecovery20261115/NativeProofs/FarPreparedUrban01/Actual-Recovery.json";
    [Serializable] sealed class PreparedInputHeader {public int format;public string payloadJson,payloadSha256;public bool geometryReviewed,productionApproval;}
    [Serializable] public sealed class Pin{public string path,sha256;}
    [Serializable] sealed class ApprovalHeader{public string reviewEvidencePath;}
    [Serializable] public sealed class RoleContext
    {
        public string utc,label,sha256,validationError,snapshotDirectory;
        public bool currentRootApprovalPassed;
        public List<Pin> pins=new List<Pin>(),rawSnapshots=new List<Pin>();
    }
    sealed class CapturedRoleContext
    {public RoleContext context;public SortedDictionary<string,byte[]> bytes=new SortedDictionary<string,byte[]>(StringComparer.Ordinal);}
    [Serializable] public sealed class Stage{public string name,error;public bool passed;public double seconds;}
    [Serializable] public sealed class Proof
    {
        public string utc,finishedUtc,error,producerSha256,inputUrbanSha256,outputUrbanSha256,payloadSha256,mapSha256,paletteSha256;
        public string inputTransferEvidencePath,inputTransferEvidenceSha256,inputEditorSnapshotPath,inputEditorSnapshotSha256,originalPayloadSha256,originalResourceArchivePath,originalResourceArchiveSha256;
        public bool originalPoseStyleBitsPreserved,onlyThreePaletteMetadataFieldsChanged,unreviewedPreparedInputUsed;
        public bool completed,passed,retainedCoordinateInputRestored,exactCoordinatePayloadPreserved,sourceInputsUnchanged,roleContextChanged,roleSourcesChanged;
        public bool sourcePlannerExecuted=false,historicalWorldPassInherited=false,wholeWorldAccepted=false,vehicleDrivePassed=false,fpsMeasured=false;
        public int placedBuildings,buildingRecords,parcels,nativeLines;public long actualRenderedTriangles;
        public string scope="New complete eight-stage native geometry/physical measurements and normal publication from explicit pinned UNREVIEWED exact-pose FAR palette transfer. Only externalBankSha256/externalSourceManifestHash/buildingSha256 differ from the separately archived original complete payload; every other serialized payload field, authoritative pose/style float bit and parcel stays exact. Original historical geometry/placement approval is not inherited by the new payload. No planner, vehicle, rendered-world or FPS approval. Exact-five current manual Root role policy unchanged.";
        public string sourceInputsScope="All exact1327 Assets C# including these new route files, the native performance control and the exact five currently Root-approved roles; plus current map/definition/bindings/palette/palette report and explicit transfer inputs/archives/binding. Every C# byte and inventory must stay unchanged throughout this fresh run. Exact-five publisher policy/current manual role approval unchanged. FMOD and lighting partials remain included.";
        public double roleApprovalWaitSeconds;
        public RoleContext roleContextBefore,roleContextBeforePublish,roleContextAfter;
        public List<RoleContext> roleContextsWhileWaiting=new List<RoleContext>();
        public List<Stage> stages=new List<Stage>();public List<Pin> sourcePinsBefore=new List<Pin>(),sourcePinsAfter=new List<Pin>();
    }
    static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static string HashBytes(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    static string Output()
    {var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-neon-world-recovery-proof-output");return i>=0&&i+1<args.Length?args[i+1]:DefaultOutput;}
    static List<Pin> CurrentInputs()
    {
        // This fresh run freezes every C# byte, including all five roles;
        // the normal publisher policy and current role approval remain unchanged.
        var paths=new SortedSet<string>(Directory.GetFiles("Assets","*.cs",SearchOption.AllDirectories).Select(p=>p.Replace('\\','/')),StringComparer.Ordinal);
        Need(paths.Count==ExpectedCSharpCount,"Fresh prepared Urban requires the exact reviewed "+ExpectedCSharpCount+"-file C# inventory");
        foreach(string p in preparedTransferFiles)paths.Add(p.Replace('\\','/'));
        foreach(string p in new[]{Map,"Assets/Resources/NeonReferenceWorld/Definition.json","Assets/Resources/NeonMap/ExactRoadBindings.json",Palette,PaletteReport})paths.Add(p);
        return paths.Select(p=>new Pin{path=p,sha256=Hash(p)}).ToList();
    }
    static string[] RolePaths()=>new[]{NeonStaticWorldProducerScope.AmgPresentation,NeonStaticWorldProducerScope.AmgWindowsDiagnostic,NeonStaticWorldProducerScope.AmgExhaust,NeonStaticWorldProducerScope.AmgEngineAudio,NeonStaticWorldProducerScope.VehicleLighting};
    static bool RolePath(string path)=>path==NeonStaticWorldProducerScope.AmgPresentation||path==NeonStaticWorldProducerScope.AmgWindowsDiagnostic||path==NeonStaticWorldProducerScope.AmgExhaust||path==NeonStaticWorldProducerScope.AmgEngineAudio||path==NeonStaticWorldProducerScope.VehicleLighting;
    static CapturedRoleContext CaptureRoleContext()
    {
        var captured=new CapturedRoleContext{context=new RoleContext{utc=DateTime.UtcNow.ToString("o")}};
        foreach(string path in RolePaths())captured.bytes.Add(path,File.ReadAllBytes(path));
        string approvalPath=NeonStaticWorldProducerScope.ApprovalPath;
        captured.bytes.Add(approvalPath,File.ReadAllBytes(approvalPath));
        var approval=JsonUtility.FromJson<ApprovalHeader>(Encoding.UTF8.GetString(captured.bytes[approvalPath]).TrimStart('\ufeff'));
        Need(approval!=null&&!string.IsNullOrEmpty(approval.reviewEvidencePath),"Current role-context evidence path missing");
        string evidence=approval.reviewEvidencePath.Replace('\\','/');
        string allowed=Path.GetFullPath("Tools/WorldReference20261115")+Path.DirectorySeparatorChar;
        Need(evidence.StartsWith("Tools/WorldReference20261115/",StringComparison.Ordinal)&&Path.GetFullPath(evidence).StartsWith(allowed,StringComparison.OrdinalIgnoreCase),"Role-context evidence must remain in the policy-owned Tools directory");
        captured.bytes.Add(evidence,File.ReadAllBytes(evidence));
        foreach(var pair in captured.bytes)captured.context.pins.Add(new Pin{path=pair.Key,sha256=HashBytes(pair.Value)});
        captured.context.sha256=HashBytes(Encoding.UTF8.GetBytes(string.Join("\n",captured.context.pins.Select(p=>p.path+"|"+p.sha256))));
        try{NeonStaticWorldProducerScope.RequireCurrentRoles();captured.context.currentRootApprovalPassed=true;}
        catch(Exception error){captured.context.validationError=error.ToString();}
        RequireRoleContextCurrent(captured.context);
        return captured;
    }
    static void RequireRoleContextCurrent(RoleContext context)
    {foreach(var pin in context.pins)Need(Hash(pin.path)==pin.sha256,"Role context changed while being captured or before publication: "+pin.path);}
    static RoleContext SaveRoleContext(CapturedRoleContext captured,string output,string label)
    {
        var context=captured.context;context.label=label;context.snapshotDirectory=Path.GetFullPath(output)+".role-contexts/"+label;
        Need(!Directory.Exists(context.snapshotDirectory),"Use a fresh immutable role-context snapshot directory: "+context.snapshotDirectory);Directory.CreateDirectory(context.snapshotDirectory);
        int i=0;foreach(var pair in captured.bytes)
        {
            string snapshot=Path.Combine(context.snapshotDirectory,(i++).ToString("D2")+"-"+Path.GetFileName(pair.Key));File.WriteAllBytes(snapshot,pair.Value);
            Need(Hash(snapshot)==HashBytes(pair.Value),"Raw role-context snapshot differs: "+pair.Key);context.rawSnapshots.Add(new Pin{path=snapshot,sha256=HashBytes(pair.Value)});
        }
        RequireRoleContextCurrent(context);return context;
    }
    static RoleContext RequireAndSaveRoleContext(string output,string label)
    {
        NeonStaticWorldProducerScope.RequireCurrentRoles();var captured=CaptureRoleContext();
        Need(captured.context.currentRootApprovalPassed,"Fresh current manual Root approval required: "+captured.context.validationError);
        var context=SaveRoleContext(captured,output,label);NeonStaticWorldProducerScope.RequireCurrentRoles();RequireRoleContextCurrent(context);return context;
    }
    static void AwaitCurrentRootRoles(Proof report,string output,Action verifyMeasurementClosure)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();string observed=null;string lastError=null;int observation=0;bool announced=false;
        while(true)
        {
            // A real world/source change fails immediately, including during a
            // wait. Elapsed time can never supply approval or waive a validator.
            verifyMeasurementClosure();CapturedRoleContext captured=null;
            try{captured=CaptureRoleContext();lastError=captured.context.validationError;}
            catch(Exception error){lastError=error.ToString();}
            if(captured!=null&&captured.context.currentRootApprovalPassed)
            {
                report.roleContextBeforePublish=SaveRoleContext(captured,output,"BeforePublish");
                verifyMeasurementClosure();NeonStaticWorldProducerScope.RequireCurrentRoles();RequireRoleContextCurrent(report.roleContextBeforePublish);
                Need(clock.Elapsed.TotalSeconds<600,"Manual Root approval arrived after the 600-second deadline; no publication");
                report.roleApprovalWaitSeconds=clock.Elapsed.TotalSeconds;return;
            }
            if(captured!=null&&captured.context.sha256!=observed)
            {observed=captured.context.sha256;report.roleContextsWhileWaiting.Add(SaveRoleContext(captured,output,"Waiting-"+(observation++).ToString("D3")));}
            if(!announced){announced=true;Debug.Log("WORLD RECOVERY WAITING: fresh independent current-role review and manual Root approval required; at most 600 seconds, no automatic approval or publication. Included world/source closure remains checked throughout.");}
            report.roleApprovalWaitSeconds=clock.Elapsed.TotalSeconds;
            Need(clock.Elapsed.TotalSeconds<600,"Timed out waiting for fresh current independent review and manual Root role approval; no publication: "+lastError);
            System.Threading.Thread.Sleep(2000);
        }
    }
    static void SameInputs(List<Pin> before,List<Pin> after)
    {Need(before.Count==after.Count,"Native recovery source inventory changed");for(int i=0;i<before.Count;i++)Need(before[i].path==after[i].path&&before[i].sha256==after[i].sha256,"Source changed during fresh native world measurements: "+before[i].path);}
    static void Step(Proof report,string name,Action action)
    {
        var stage=new Stage{name=name};report.stages.Add(stage);var clock=System.Diagnostics.Stopwatch.StartNew();
        try{action();stage.passed=true;}catch(Exception error){stage.error=error.ToString();throw;}finally{stage.seconds=clock.Elapsed.TotalSeconds;}
    }
    public static void RunUrbanPrepared()
    {
        var report=new Proof{utc=DateTime.UtcNow.ToString("o")};string output=Output();int exit=1;bool freshOutput=!File.Exists(output);
        bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce,fresh=NeonMapUrbanLayout.ForceFreshOfflinePreparation;
        bool compilationOrReload=false;Action<object> compilationStarted=_=>compilationOrReload=true;AssemblyReloadEvents.AssemblyReloadCallback beforeReload=()=>compilationOrReload=true;
        UnityEditor.Compilation.CompilationPipeline.compilationStarted+=compilationStarted;AssemblyReloadEvents.beforeAssemblyReload+=beforeReload;
        try
        {
            NeonMapEditorProjectGuard.Require();Need(!Application.isPlaying&&NeonReferenceWorldRevision.Enabled,"Offline current-reference Main project required");
            Need(freshOutput,"Use a fresh recovery report output; prior measurements remain immutable");report.producerSha256=Hash(Self);
            Need(!Directory.Exists(Path.GetFullPath(output)+".role-contexts"),"Use a fresh role-context evidence output");
            NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;NeonMapUrbanLayout.ForceFreshOfflinePreparation=false;
            string inputPath=RequiredArgument("-neon-world-prepared-input"),inputSha=RequiredArgument("-neon-world-prepared-input-sha"),payloadSha=RequiredArgument("-neon-world-prepared-payload-sha"),evidencePath=RequiredArgument("-neon-world-prepared-transfer-evidence"),evidenceSha=RequiredArgument("-neon-world-prepared-transfer-evidence-sha");
            Need(Path.IsPathRooted(inputPath)&&Path.IsPathRooted(evidencePath),"Explicit absolute pinned prepared input/evidence paths required");
            var transfer=NeonMapUrbanLayout.ValidateFarPalettePoseTransferInput(evidencePath,evidenceSha,inputPath,inputSha,payloadSha);
            Need(Hash(Urban)==transfer.originalUrbanSha256&&Hash(Map)==ExpectedMap,"Captured original resource/map differs; never invoke a fallback planner");
            preparedTransferFiles=new[]{inputPath,evidencePath,transfer.ticketPath,transfer.originalUrbanArchivePath,transfer.originalPaletteArchivePath,transfer.originalPaletteReportArchivePath,transfer.farAdoptionBindingPath};
            report.inputTransferEvidencePath=evidencePath;report.inputTransferEvidenceSha256=evidenceSha;report.inputEditorSnapshotPath=inputPath;report.inputEditorSnapshotSha256=inputSha;report.originalPayloadSha256=transfer.originalPayloadSha256;report.originalResourceArchivePath=transfer.originalUrbanArchivePath;report.originalResourceArchiveSha256=transfer.originalUrbanSha256;report.originalPoseStyleBitsPreserved=transfer.originalPoseStyleBitsPreserved;report.onlyThreePaletteMetadataFieldsChanged=transfer.onlyThreeMetadataFieldsChanged;report.unreviewedPreparedInputUsed=true;
            report.inputUrbanSha256=Hash(Urban);report.mapSha256=Hash(Map);report.paletteSha256=Hash(Palette);report.sourcePinsBefore=CurrentInputs();
            Step(report,"CurrentNativeSourcePaletteAndFreshRoles",()=>{NeonStaticWorldProducerScope.RequireCurrentRoles();NeonReferenceModernPaletteBake.ValidateForBuild();});
            report.roleContextBefore=RequireAndSaveRoleContext(output,"Before");
            PreparedInputHeader input=null;NeonMapUrbanLayout layout=null;
            Step(report,"RestorePreservedCoordinateInputWithoutPlanner",()=>
            {
                NeonExactRoadProfiles.PrepareAcceptedBake();NeonExactRoadLayoutValidation.Validate();
                input=JsonUtility.FromJson<PreparedInputHeader>(File.ReadAllText(inputPath));Need(input!=null&&input.format==NeonMapUrbanLayout.ReviewedBakeFormat&&!input.geometryReviewed&&!input.productionApproval&&input.payloadSha256==payloadSha,"Explicit UNREVIEWED transferred input required");
                NeonMapUrbanLayout.ResetForImportedBank();
                // Explicit import sets Shared without allowing a planner or stale Resources restore.
                NeonMapUrbanLayout.ImportPinnedEditorPlacementSnapshot(inputPath,inputSha,payloadSha,3085);layout=NeonMapUrbanLayout.Shared;
                Need(!layout.RestoredFromReviewedBake&&layout.RestoredFromUnreviewedEditorSnapshot,"Only pinned UNREVIEWED exact-coordinate input is allowed before fresh audits");
                var data=layout.CaptureCompletePlacementData();Need(JsonUtility.ToJson(data,false)==input.payloadJson,"Complete transferred coordinate/source/float-bit roundtrip differs");
                report.parcels=data.parcels.Count;report.buildingRecords=data.buildings.Count;report.placedBuildings=data.buildings.Count(b=>b.placed);report.nativeLines=layout.NativeLines;report.payloadSha256=input.payloadSha256;
                Need(report.placedBuildings==3085&&report.buildingRecords==3133&&report.parcels==1450&&report.nativeLines==309,"Retained complete world input inventory differs");report.retainedCoordinateInputRestored=true;
            });
            Step(report,"FreshActualParcelGeometry",()=>{var r=NeonMapUrbanLayoutValidation.Export();Need(r.sourceAndParcelPass&&r.failures.Count==0&&r.plannedBuildings==3085,"Fresh actual parcel review failed");});
            Step(report,"FreshNativeFacadeBank",()=>{var r=NeonMapFacadeBake.Bake();Need(r.reviewedForGeometryBinding&&r.sourceAssetsUnchanged&&r.geometryAndLodsUnchanged&&r.materialPropertyCopiesPass&&r.shaderImportPass&&r.failures.Count==0,"Fresh current-layout facade source/geometry review failed");});
            Step(report,"FreshCompleteActualSourceMeshesColliders",()=>
            {
                var r=NeonMapUrbanGeometryValidation.Export();Need(r.actualMeshColliderPass&&r.failures.Count==0&&r.unsupportedColliders==0&&r.obstructionPairs==0&&r.bodyColliders==3085&&r.plannedBuildings==3085&&r.actualRenderedTriangles>0,"Fresh full actual source mesh/collider review failed");report.actualRenderedTriangles=r.actualRenderedTriangles;
            });
            Step(report,"FreshAllBodiesTerrainProtectedPoi",()=>{var r=NeonReferenceUrbanPhysicalValidation.Export();Need(r.completed&&r.passed&&r.failures.Count==0&&r.sourceInputsUnchanged&&r.bodies==3085&&r.colliders==3085,"Fresh complete native body/terrain/POI review failed");});
            Step(report,"CheckFreshCoordinateAndSourceClosureBeforePublish",()=>
            {
                void VerifyClosure()
                {
                    Need(!compilationOrReload&&!EditorApplication.isCompiling,"Compilation/domain reload during native measurement requires a fresh run");
                    Need(Hash(Urban)==report.inputUrbanSha256&&Hash(inputPath)==inputSha&&Hash(evidencePath)==evidenceSha&&JsonUtility.ToJson(layout.CaptureCompletePlacementData(),false)==input.payloadJson,"Pinned transfer evidence/input or complete coordinates changed during fresh native audits");SameInputs(report.sourcePinsBefore,CurrentInputs());
                }
                VerifyClosure();AwaitCurrentRootRoles(report,output,VerifyClosure);VerifyClosure();NeonReferenceModernPaletteBake.ValidateForBuild();
            });
            Step(report,"NormalPublishFromNewActualNativeReviews",()=>
            {
                NeonStaticWorldProducerScope.RequireCurrentRoles();RequireRoleContextCurrent(report.roleContextBeforePublish);
                NeonMapUrbanBakeBuilder.PublishFromCurrentReview();NeonMapUrbanBakeBuilder.ValidateCurrentResourceForBuild();NeonReferenceUrbanPhysicalValidation.ValidateForBuild();
                var saved=NeonMapUrbanLayout.ValidateReviewedBakeDocument(File.ReadAllText(Urban));Need(saved.payloadJson==input.payloadJson&&saved.payloadSha256==payloadSha,"Normal fresh publisher changed complete transferred coordinates or new palette metadata");report.outputUrbanSha256=Hash(Urban);report.exactCoordinatePayloadPreserved=true;
            });
            report.sourcePinsAfter=CurrentInputs();SameInputs(report.sourcePinsBefore,report.sourcePinsAfter);
            Need(!compilationOrReload&&!EditorApplication.isCompiling,"Compilation/domain reload during native measurement requires a fresh run");
            report.roleContextAfter=RequireAndSaveRoleContext(output,"After");SameInputs(report.sourcePinsBefore,CurrentInputs());
            report.roleContextChanged=report.roleContextBefore.sha256!=report.roleContextAfter.sha256;
            report.roleSourcesChanged=report.roleContextBefore.pins.Where(p=>RolePath(p.path)).Any(p=>report.roleContextAfter.pins.Single(a=>a.path==p.path).sha256!=p.sha256);
            report.sourceInputsUnchanged=true;report.passed=true;exit=0;
        }
        catch(Exception error){report.error=error.ToString();report.passed=false;Debug.LogException(error);}
        finally
        {
            UnityEditor.Compilation.CompilationPipeline.compilationStarted-=compilationStarted;AssemblyReloadEvents.beforeAssemblyReload-=beforeReload;
            NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;NeonMapUrbanLayout.ForceFreshOfflinePreparation=fresh;
            report.completed=true;report.finishedUtc=DateTime.UtcNow.ToString("o");if(freshOutput){Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));File.WriteAllText(output,JsonUtility.ToJson(report,true),new UTF8Encoding(false));}
            if(Application.isBatchMode)EditorApplication.Exit(exit);
        }
    }
    static string RequiredArgument(string key)
    {var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,key);Need(i>=0&&i+1<args.Length&&!string.IsNullOrEmpty(args[i+1]),"Explicit argument required: "+key);return args[i+1];}
    public static void RunCaptureFarPoseTicket()
    {
        int exit=1;bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;try{NeonMapEditorProjectGuard.Require();NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;NeonMapUrbanLayout.CaptureFarPalettePoseTicket(RequiredArgument("-neon-far-pose-ticket"),RequiredArgument("-neon-far-pose-old-urban-sha"),RequiredArgument("-neon-far-pose-old-palette-sha"));exit=0;}catch(Exception error){Debug.LogException(error);}finally{NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;if(Application.isBatchMode)EditorApplication.Exit(exit);}
    }
    public static void RunCompleteFarPoseTransfer()
    {
        int exit=1;bool road=NeonExactRoadWorld.AuditForce,poi=NeonExactPoiLayout.AuditForce;try{NeonMapEditorProjectGuard.Require();NeonExactRoadWorld.AuditForce=NeonExactPoiLayout.AuditForce=true;NeonMapExternalBuildingBank.ResetCached();NeonMapUrbanLayout.ResetForImportedBank();NeonMapUrbanLayout.CompleteFarPalettePoseTransfer(RequiredArgument("-neon-far-pose-ticket"),RequiredArgument("-neon-far-pose-ticket-sha"),RequiredArgument("-neon-far-pose-new-palette-sha"),RequiredArgument("-neon-far-pose-binding"),RequiredArgument("-neon-far-pose-binding-sha"),RequiredArgument("-neon-far-pose-prepared-output"),RequiredArgument("-neon-far-pose-evidence-output"));exit=0;}catch(Exception error){Debug.LogException(error);}finally{NeonExactRoadWorld.AuditForce=road;NeonExactPoiLayout.AuditForce=poi;if(Application.isBatchMode)EditorApplication.Exit(exit);}
    }

}
#endif
