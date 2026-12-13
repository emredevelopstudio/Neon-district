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
using UnityEngine.Rendering;

/// <summary>Explicit real-model import. Source GLB LODs and glTFast URP PBR
/// materials are retained; no procedural facades or replacement LODs are made.</summary>
public static class NeonMapBuildingVariantsBake
{
    const string Art="Assets/Art/NeonMapBuildingVariants/RealisticFormat2";
    const string Resource="Assets/Resources/NeonMapBuildingVariants/Bank.asset";
    const string Reports="Projektmaterial/Strassenausbau/RealistischeGebaeude20261112B";
    const string UrbanResource="Assets/Resources/NeonMap/UrbanLayout.json";
    const string ExpectedMap="455cb842a2a954a7600d7ef5950b521056b06c5254a70cb82ffc9cc80624278e";
    const string ExpectedBuilding="915fac611a4f0e683acbe6525b99434e6f95f907b488ce80573b532013885b5e";
    const string ExpectedPayload="b6fa653eaddb2623738d75965e287ef4d14ab4c082d4b0015fcbff39d394385d";
    const string ExpectedOriginalBank="71e37783187d246da118da951b13d5d337c68e612f7ade25b5154397262c8664";
    const string LicenseURL="https://www.blendkit.com/docs/licenses/";
    static string Generation,Candidate,LibraryDirectory;
    // Geometry-derived quality policy; source bounds remain full and unchanged.
    static float SourceLodThreshold(int i)=>i==0?.30f:i==1?.10f:.004f;
    static float SourceLodSize(Vector3 size,bool physical=false)=>physical?Mathf.Max(size.x,size.y,size.z):Mathf.Clamp(Mathf.Max(size.y,size.x*.65f),12,35);

    [Serializable] public sealed class InputFile{public string path,sha256,role;}
    [Serializable] public sealed class Model
    {
        public string id,nameDe,modelPath,modelSha256,originalPath,originalSha256,license,licenseURL,licenseFAQURL,sourceUrl,proofPath,proofSha256,galleryProofPath,galleryProofSha256,gallerySourceId,preparedVisualProofPath,preparedVisualProofSha256;
        public string[] profiles,exactBuildingIds;public Vector3 size,front;public int[] lodTriangles,lodMaterials;
        public int maxInstances;public float minimumSameTypeDistance;public bool physicalLodExtent;public InputFile[] inputFiles;
    }
    [Serializable] public sealed class Library{public int format;public Model[] models;}
    [Serializable] sealed class PreparedProof{public string id,originalSha256,modelSha256;public bool completed;public Vector3 size,front;public int[] lodTriangles,lodMaterials;}
    [Serializable] sealed class PreparedVisualProof
    {
        public string id,originalSha256,modelSha256,sourcePngPath,sourcePngSha256,preparedPngPath,preparedPngSha256;
        public bool completed,pbrVisualPass;
    }
    // A1's final per-model proof: original native gallery is an explicit,
    // separate scope from PreparedProof and the later real Unity mesh audit.
    [Serializable] sealed class Gallery
    {
        public string kind,id,originalSourceSha256,renderedAssetSha256,pngPath,pngSha256,renderReportPath,renderReportSha256,manifestPath,manifestSha256;
        public bool completed,passed,sourceObjectMatricesUnchanged,sourceFileShaMatchedBeforeAndAfter,preparedRenderingValidated,nativeUnityRenderingValidated;
    }
    [Serializable] sealed class GlbUri{public string uri,mimeType;}
    [Serializable] sealed class GlbDocument{public GlbUri[] images,buffers;public string[] extensionsUsed,extensionsRequired;}
    [Serializable] sealed class Header{public string payloadSha256;}
    [Serializable] sealed class BoundReport{public string visualReplacementGeometrySha256;}
    [Serializable] sealed class ModelUse{public string id,reason;public int assignments,maxInstances;public float minimumSameTypeDistance;}
    [Serializable] sealed class BakeReport
    {
        public string utc,status,geometrySha256,librarySha256,galleryProofSha256,producerSha256,actualMeshProofSha256;
        public bool sourceTemplatesReviewed,sourceGeometryAndPbrCloneChecks,preparedPbrVisualPass,exactStoredSlotsPreserved,actualWorldMeshPass,published,nativeUnityRenderingValidated=false;
        public int originalBodies,assignments,retainedOriginalBodies,positiveControls,negativeControls;
        public ModelUse[] models;public NeonMapBuildingVariantsBank.Template[] templates;public NeonMapBuildingVariantsBank.Assignment[] replacements;
        public string heightRule="OriginalHeight remains an exact metadata pin. No source height stretch or old-height cap; true all-LOD/collider/road overhead clearance requires the fresh complete native audit.";
        public string renderSetting="Only owned PBR clones enable GPU instancing after exact source-property cloning was checked. Original imported materials are unchanged; final instancing state is included in each LOD hash.";
    }
    sealed class Envelope{public Vector3 Min,Max;}
    static readonly Dictionary<string,Envelope> envelopes=new Dictionary<string,Envelope>(StringComparer.Ordinal);
    public static void Run(){try{BakeAndAudit();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static NeonMapBuildingVariantsBank BakeAndAudit()
    {
        var bank=BakeCandidate();bool force=NeonExactRoadWorld.AuditForce;
        if(bank.Assignments.Length==0)
        {
            var skipped=ReadReport();skipped.status="SKIPPED_NO_FITTING_ASSIGNMENTS_CANDIDATE_REMAINS_UNPUBLISHED";SaveReport(skipped);
            throw new InvalidOperationException("No real model fits an eligible unchanged slot/budget. Candidate/skips were recorded; no zero-replacement world upgrade is published.");
        }
        RequirePreparedVisualProofs(bank);
        try
        {
            NeonExactRoadWorld.AuditForce=true;
            using(NeonMapBuildingVariants.UseAuditCandidate(bank))
            {
                DateTime started=DateTime.UtcNow;var actual=NeonMapUrbanGeometryValidation.Export();string json=JsonUtility.ToJson(actual,true);var binding=JsonUtility.FromJson<BoundReport>(json);
                if(!actual.actualMeshColliderPass||actual.bodyColliders!=2595||actual.plannedBuildings!=2595||actual.obstructionPairs!=0||actual.unsupportedColliders!=0||actual.failures.Count!=0||actual.mapShaBefore!=ExpectedMap||actual.mapShaAfter!=ExpectedMap||actual.buildingSha256!=ExpectedBuilding||actual.parcelSha256!=bank.ParcelSha256||binding.visualReplacementGeometrySha256!=bank.GeometrySha256||DateTime.Parse(actual.utc,null,System.Globalization.DateTimeStyles.RoundtripKind)<started.AddSeconds(-1))
                    throw new InvalidOperationException("Fresh complete 2595-body rendered-mesh/Collider/native-road review does not bind this exact candidate.");
                if(NeonMapBuildingPhysicalEnvelope.Enabled(bank))
                {
                    var physical=NeonMapBuildingPhysicalEnvelopeBake.ValidateActual(bank);
                    string measuredJson=JsonUtility.ToJson(physical,true),measuredSha=Hash(Encoding.UTF8.GetBytes(measuredJson)),measuredPath=Reports+"/PhysicalReviews/"+measuredSha+".json";Directory.CreateDirectory(Path.GetDirectoryName(measuredPath));
                    if(File.Exists(measuredPath)){if(FileHash(measuredPath)!=measuredSha)throw new IOException("Retained actual physical report bytes changed.");}else File.WriteAllText(measuredPath,measuredJson,new UTF8Encoding(false));
                    if(!physical.passed||!physical.all2595ActualSourcesMeasured||!physical.allActualBodyPairsClear||!physical.allOriginalParcelMasksClear||!physical.allProtectedPoiAndWalkReservationsClear||physical.bodies!=2595||physical.colliders!=2595||physical.terrainSupportWitnesses<10380||physical.controls!=6||physical.bankGeometrySha256!=bank.GeometrySha256)throw new InvalidOperationException("Fresh actual full2595 physical/POI/walk/terrain proof failed: "+physical.error);
                    string physicalJson=JsonUtility.ToJson(physical,true),physicalSha=Hash(Encoding.UTF8.GetBytes(physicalJson)),physicalPath=bank.GenerationPath+"/Reviews/physical-"+physicalSha+".json";Directory.CreateDirectory(Path.GetDirectoryName(physicalPath));
                    if(File.Exists(physicalPath)){if(FileHash(physicalPath)!=physicalSha)throw new IOException("Immutable physical proof differs.");}else File.WriteAllText(physicalPath,physicalJson,new UTF8Encoding(false));
                    bank.PhysicalEnvelopeProofPath=physicalPath;bank.PhysicalEnvelopeProofSha256=physicalSha;bank.PhysicalEnvelopesReviewed=true;
                }
                ValidateContent(bank);RequireOriginalInputs();
                // Review files are immutable and content-addressed too. A later
                // failed header publish cannot stale an older bank's evidence.
                string proofHash=Hash(Encoding.UTF8.GetBytes(json)),proof=bank.GenerationPath+"/Reviews/"+proofHash+".json";Directory.CreateDirectory(Path.GetDirectoryName(proof));
                if(File.Exists(proof)){if(FileHash(proof)!=proofHash)throw new IOException("Immutable review proof changed.");}else File.WriteAllText(proof,json,new UTF8Encoding(false));
                bank.ActualMeshProofPath=proof;bank.ActualMeshProofSha256=FileHash(proof);bank.GeometryReviewed=true;EditorUtility.SetDirty(bank);AssetDatabase.SaveAssets();
                PublishAtomically(bank);
                var report=ReadReport();report.sourceTemplatesReviewed=true;report.preparedPbrVisualPass=true;report.actualWorldMeshPass=true;report.actualMeshProofSha256=bank.ActualMeshProofSha256;report.published=true;report.status="PUBLISHED_REAL_MODELS_PREPARED_STUDIO_PBR_AND_NATIVE_2595_MESH_REVIEWED_NO_UNITY_PIXEL_VEHICLE_OR_FPS_CLAIM";SaveReport(report);
            }
        }
        finally{NeonExactRoadWorld.AuditForce=force;NeonMapBuildingVariants.ResetForPublishedBank();}
        return bank;
    }

    // Explicit one-time recertification of the unchanged immutable 4363 source
    // generation after the independently proven synchronous-IO producer fix.
    // No old approval is reused: a new complete native geometry audit is required.
    [Serializable] sealed class ReauditPin{public string path,sha256;}
    [Serializable] sealed class ReauditInput
    {
        public int format;
        public string previousBankSha256,previousGeometrySha256,previousSourceProducerSha256,previousActualMeshProofSha256,previousActualMeshProofPath,previousGenerationPath,originalBakerPath,originalBakerSha256;
        public ReauditPin[] previousProducerFiles,currentProducerFiles;
    }
    [Serializable] sealed class ReauditReceipt
    {
        public string utc,status,inputSha256,previousBankSha256,previousGeometrySha256,previousProducerSha256,currentProducerSha256,geometrySha256,actualMeshProofSha256,candidatePath;
        public bool passed,immutableInputsUnchanged,originalTemplatesAndAssignmentsUnchanged,full2595ActualMeshAudit,vehicleOrFpsApproval=false;
        public int assignments,templates,positiveControls,negativeControls;
    }
    const string ReauditOldProducer="84a7705998ac894387bee236744600e80c0970444820d32c66ebd978ab9b4624";
    const string ReauditOldGeometry="a2dd0a997288169b90232071140f384661d342b54b6f5b8e23c50e554b572c7f";
    const string ReauditOldBaker="388a0e0f4fc47878ccbda66fbc1cf6ca11b015a3262efc4e995db8e764567166";
    const string ReauditOldBuildings="3ec09e00a0fe65549d16f0eff2f169e282890d91e60c453f9b7e6a30291c757c";
    const string ReauditIoBuildings="5bc93da8917d667a4751d21ed26b5e2fa0734efd5df3e98f1108460efaf99cb2";
    static string[] ReauditProducerPaths()=>new[]{"Assets/Scripts/OpenWorld/NeonMapBuildingVariantsBank.cs","Assets/Scripts/OpenWorld/NeonMapBuildingVariants.cs","Assets/Editor/OpenWorld/NeonMapBuildingVariantsBake.cs","Assets/Scripts/OpenWorld/NeonMapUrbanLayout.cs","Assets/Scripts/OpenWorld/NeonMapUrbanLayout.Buildings.cs","Assets/Scripts/OpenWorld/NeonMapUrbanLayout.Bake.cs","Assets/Editor/OpenWorld/NeonMapUrbanGeometryValidation.cs","Assets/Scripts/OpenWorld/NeonExactRoadLayout.cs","Assets/Scripts/OpenWorld/NeonExactRoadWorld.cs","Assets/Scripts/OpenWorld/NeonExactMapTerrain.cs","Packages/manifest.json","Packages/packages-lock.json","ProjectSettings/GraphicsSettings.asset","ProjectSettings/QualitySettings.asset"};
    static string RequireReauditProducers(ReauditInput input)
    {
        var paths=ReauditProducerPaths();
        if(input.previousProducerFiles==null||input.currentProducerFiles==null||input.previousProducerFiles.Length!=paths.Length||input.currentProducerFiles.Length!=paths.Length)throw new InvalidOperationException("Both complete ordered 14-file producer pins are required.");
        var oldDigest=new StringBuilder();var currentDigest=new StringBuilder();int changed=0;
        for(int i=0;i<paths.Length;i++)
        {
            var old=input.previousProducerFiles[i];var now=input.currentProducerFiles[i];
            if(old==null||now==null||old.path!=paths[i]||now.path!=paths[i]||old.sha256==null||old.sha256.Length!=64||now.sha256==null||now.sha256.Length!=64||FileHash(paths[i])!=now.sha256)throw new InvalidOperationException("Exact current/previous producer pin is missing, misordered or stale: "+paths[i]);
            oldDigest.Append(paths[i]).Append('|').Append(old.sha256).Append('|');currentDigest.Append(paths[i]).Append('|').Append(now.sha256).Append('|');
            if(old.sha256==now.sha256)continue;changed++;
            bool baker=paths[i]=="Assets/Editor/OpenWorld/NeonMapBuildingVariantsBake.cs"&&old.sha256==ReauditOldBaker;
            bool io=paths[i]=="Assets/Scripts/OpenWorld/NeonMapUrbanLayout.Buildings.cs"&&old.sha256==ReauditOldBuildings&&now.sha256==ReauditIoBuildings;
            if(!baker&&!io)throw new InvalidOperationException("Producer change is outside this narrowly reviewed IO/Baker recertification: "+paths[i]);
        }
        string oldHash=Hash(Encoding.UTF8.GetBytes(oldDigest.ToString())),current=Hash(Encoding.UTF8.GetBytes(currentDigest.ToString()));
        if(changed!=2||oldHash!=ReauditOldProducer||oldHash!=input.previousSourceProducerSha256||current!=ProducerHash())throw new InvalidOperationException("Complete producer provenance or the exact two allowed changes differ.");
        if(input.originalBakerSha256!=ReauditOldBaker||string.IsNullOrEmpty(input.originalBakerPath)||FileHash(input.originalBakerPath)!=ReauditOldBaker)throw new InvalidOperationException("Byte-original pre-change Baker is not pinned and available.");
        return current;
    }
    static string ReauditPayloadHash(NeonMapBuildingVariantsBank bank)
    {
        var copy=UnityEngine.Object.Instantiate(bank);
        try{copy.name=bank.name;copy.SourceProducerSha256="";copy.GeometrySha256="";copy.GeometryReviewed=false;copy.ActualMeshProofPath="";copy.ActualMeshProofSha256="";return Hash(Encoding.UTF8.GetBytes(JsonUtility.ToJson(copy)));}
        finally{UnityEngine.Object.DestroyImmediate(copy);}
    }
    static void RequireReauditActual(NeonMapUrbanGeometryValidation.Report actual,NeonMapBuildingVariantsBank bank,DateTime? started)
    {
        if(actual==null||!actual.actualMeshColliderPass||actual.bodyColliders!=2595||actual.plannedBuildings!=2595||actual.obstructionPairs!=0||actual.unsupportedColliders!=0||actual.failures==null||actual.failures.Count!=0||actual.mapShaBefore!=ExpectedMap||actual.mapShaAfter!=ExpectedMap||actual.buildingSha256!=ExpectedBuilding||actual.parcelSha256!=bank.ParcelSha256||actual.profileHash!=bank.ProfileHash||actual.visualReplacementGeometrySha256!=bank.GeometrySha256||(started.HasValue&&DateTime.Parse(actual.utc,null,System.Globalization.DateTimeStyles.RoundtripKind)<started.Value.AddSeconds(-1)))throw new InvalidOperationException("Complete 2595-body rendered-mesh/Collider/native-road proof does not bind the exact recertification candidate.");
    }
    public static void RunReauditPublished(){try{ReauditPublished();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static NeonMapBuildingVariantsBank ReauditPublished()
    {
        if(EditorApplication.isPlaying)throw new InvalidOperationException("Strict published-bank recertification is Edit Mode only.");
        string inputPath=Argument("-neon-building-variants-reaudit-input"),inputSha=Argument("-neon-building-variants-reaudit-input-sha256"),output=Argument("-neon-building-variants-reaudit-output");
        if(string.IsNullOrEmpty(inputPath)||string.IsNullOrEmpty(inputSha)||inputSha.Length!=64||FileHash(inputPath)!=inputSha||string.IsNullOrEmpty(output))throw new InvalidOperationException("Explicit SHA-pinned recertification input and separate receipt path are required.");
        var input=JsonUtility.FromJson<ReauditInput>(File.ReadAllText(inputPath));
        if(input==null||input.format!=1||input.previousGeometrySha256!=ReauditOldGeometry||input.previousSourceProducerSha256!=ReauditOldProducer||input.previousGenerationPath!=Art+"/Generations/4363a8828cb00499592a")throw new InvalidOperationException("This strict recertification only accepts the exact reviewed 4363 generation.");
        string currentProducer=RequireReauditProducers(input);
        if(FileHash(Resource)!=input.previousBankSha256)throw new InvalidOperationException("Published source bank bytes changed before recertification.");
        var old=AssetDatabase.LoadAssetAtPath<NeonMapBuildingVariantsBank>(Resource);
        if(old==null||old.Format!=2||!old.GeometryReviewed||old.GeometrySha256!=input.previousGeometrySha256||old.SourceProducerSha256!=input.previousSourceProducerSha256||old.GenerationPath!=input.previousGenerationPath||old.ActualMeshProofPath!=input.previousActualMeshProofPath||old.ActualMeshProofSha256!=input.previousActualMeshProofSha256||old.GeometrySha256!=BankHash(old)||old.Assignments==null||old.Assignments.Length!=73||old.Templates==null||old.Templates.Length!=2)throw new InvalidOperationException("Previous complete reviewed bank/header content differs.");
        if(string.IsNullOrEmpty(old.ActualMeshProofPath)||!old.ActualMeshProofPath.StartsWith(old.GenerationPath+"/Reviews/",StringComparison.Ordinal)||FileHash(old.ActualMeshProofPath)!=old.ActualMeshProofSha256)throw new InvalidOperationException("Previous immutable actual-mesh proof changed or is missing.");
        RequireReauditActual(JsonUtility.FromJson<NeonMapUrbanGeometryValidation.Report>(File.ReadAllText(old.ActualMeshProofPath)),old,null);
        RequirePreparedVisualProofs(old);NeonExactRoadProfiles.PrepareAcceptedBake();RequireOriginalInputs();
        string payload=ReauditPayloadHash(old),oldProofPath=old.ActualMeshProofPath,oldProofSha=old.ActualMeshProofSha256;
        byte[] originalResource=File.ReadAllBytes(Resource);string reportPath=Reports+"/Real-Models-Candidate.json";byte[] originalReport=File.ReadAllBytes(reportPath);
        var report=ReadReport();if(report.geometrySha256!=old.GeometrySha256||report.assignments!=73||report.templates==null||report.templates.Length!=2||report.replacements==null||report.replacements.Length!=73)throw new InvalidOperationException("Existing published 73-assignment report is not bound to the previous bank.");
        var immutable=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(string path in AssetDatabase.GetDependencies(Resource,true))if(path!=Resource&&path.StartsWith("Assets/",StringComparison.Ordinal)&&File.Exists(path))immutable[path]=FileHash(path);
        foreach(var pin in old.InputProofs){string path=PinnedGenerationPath(old,pin.RelativePath);immutable[path]=FileHash(path);}
        immutable[oldProofPath]=oldProofSha;
        var receipt=new ReauditReceipt{utc=DateTime.UtcNow.ToString("o"),status="UNPUBLISHED_FRESH_NATIVE_REVIEW_REQUIRED",inputSha256=inputSha,previousBankSha256=input.previousBankSha256,previousGeometrySha256=old.GeometrySha256,previousProducerSha256=old.SourceProducerSha256,currentProducerSha256=currentProducer,assignments=73,templates=2};
        NeonMapBuildingVariantsBank candidate=null;bool force=NeonExactRoadWorld.AuditForce;bool published=false;
        try
        {
            string privateRoot="Assets/Art/NeonMapBuildingVariants/Recertifications/"+inputSha.Substring(0,20);receipt.candidatePath=privateRoot+"/Candidate.asset";
            if(Directory.Exists(privateRoot))throw new InvalidOperationException("Private immutable recertification candidate already exists; no overwrite is permitted.");
            Directory.CreateDirectory(privateRoot);candidate=UnityEngine.Object.Instantiate(old);candidate.name=old.name;candidate.GeometryReviewed=false;candidate.ActualMeshProofPath="";candidate.ActualMeshProofSha256="";candidate.SourceProducerSha256=currentProducer;candidate.GeometrySha256=BankHash(candidate);
            AssetDatabase.CreateAsset(candidate,receipt.candidatePath);AssetDatabase.SaveAssets();ValidateContent(candidate);RequirePreparedVisualProofs(candidate);RequireOriginalInputs();
            if(ReauditPayloadHash(candidate)!=payload)throw new InvalidOperationException("Immutable template/source/assignment payload changed before fresh native review.");
            NeonExactRoadWorld.AuditForce=true;
            using(NeonMapBuildingVariants.UseAuditCandidate(candidate))
            {
                var bodies=new Dictionary<string,NeonMapUrbanLayout.Building>(StringComparer.Ordinal);foreach(var b in NeonMapUrbanLayout.Shared.Buildings)if(b.Placed)bodies.Add(b.Id,b);if(bodies.Count!=2595)throw new InvalidOperationException("Original complete building inventory changed.");
                foreach(var a in candidate.Assignments)
                {
                    if(!bodies.TryGetValue(a.BuildingId,out var b)||!NeonMapBuildingVariants.Matches(a,b))throw new InvalidOperationException("Exact retained original-slot control failed.");receipt.positiveControls++;
                    float yaw=a.OriginalYaw;try{a.OriginalYaw=NextUp(yaw);if(NeonMapBuildingVariants.Matches(a,b))throw new InvalidOperationException("One-ULP yaw mutation accepted.");receipt.negativeControls++;}finally{a.OriginalYaw=yaw;}
                    var center=a.OriginalCenter;try{a.OriginalCenter=new Vector2(NextUp(center.x),center.y);if(NeonMapBuildingVariants.Matches(a,b))throw new InvalidOperationException("One-ULP XZ mutation accepted.");receipt.negativeControls++;}finally{a.OriginalCenter=center;}
                    float height=a.OriginalHeight;try{a.OriginalHeight=NextUp(height);if(NeonMapBuildingVariants.Matches(a,b))throw new InvalidOperationException("One-ULP original-height metadata mutation accepted.");receipt.negativeControls++;}finally{a.OriginalHeight=height;}
                }
                DateTime started=DateTime.UtcNow;var actual=NeonMapUrbanGeometryValidation.Export();RequireReauditActual(actual,candidate,started);string json=JsonUtility.ToJson(actual,true);
                ValidateContent(candidate);RequirePreparedVisualProofs(candidate);RequireOriginalInputs();
                if(FileHash(inputPath)!=inputSha||RequireReauditProducers(input)!=currentProducer||ReauditPayloadHash(candidate)!=payload||FileHash(Resource)!=input.previousBankSha256)throw new InvalidOperationException("Pinned producer/input/immutable payload or prior published header changed during audit.");
                foreach(var pin in immutable)if(FileHash(pin.Key)!=pin.Value)throw new InvalidOperationException("Immutable source/proof/dependency changed during recertification: "+pin.Key);
                receipt.immutableInputsUnchanged=true;receipt.originalTemplatesAndAssignmentsUnchanged=true;receipt.full2595ActualMeshAudit=true;
                string proofSha=Hash(Encoding.UTF8.GetBytes(json)),proof=candidate.GenerationPath+"/Reviews/"+proofSha+".json";Directory.CreateDirectory(Path.GetDirectoryName(proof));
                if(File.Exists(proof)){if(FileHash(proof)!=proofSha)throw new IOException("Immutable fresh native review path collision.");}else File.WriteAllText(proof,json,new UTF8Encoding(false));
                candidate.ActualMeshProofPath=proof;candidate.ActualMeshProofSha256=FileHash(proof);candidate.GeometryReviewed=true;EditorUtility.SetDirty(candidate);AssetDatabase.SaveAssets();ValidateContent(candidate);RequirePreparedVisualProofs(candidate);
                if(ReauditPayloadHash(candidate)!=payload||FileHash(oldProofPath)!=oldProofSha)throw new InvalidOperationException("Unchanged source generation or prior native proof changed at persistence.");
                PublishAtomically(candidate);published=true;ValidatePublished();
                foreach(var pin in immutable)if(FileHash(pin.Key)!=pin.Value)throw new InvalidOperationException("Immutable dependency changed at publication: "+pin.Key);
                report.geometrySha256=candidate.GeometrySha256;report.producerSha256=candidate.SourceProducerSha256;report.actualMeshProofSha256=candidate.ActualMeshProofSha256;report.sourceTemplatesReviewed=true;report.sourceGeometryAndPbrCloneChecks=true;report.preparedPbrVisualPass=true;report.exactStoredSlotsPreserved=true;report.actualWorldMeshPass=true;report.published=true;report.positiveControls=receipt.positiveControls;report.negativeControls=receipt.negativeControls;report.templates=candidate.Templates;report.replacements=candidate.Assignments;report.utc=DateTime.UtcNow.ToString("o");report.status="PUBLISHED_UNCHANGED_4363_TEMPLATES_73_ASSIGNMENTS_FRESH_NATIVE_2595_RECERTIFICATION_NO_PIXEL_VEHICLE_OR_FPS_CLAIM";SaveReport(report);
                receipt.geometrySha256=candidate.GeometrySha256;receipt.actualMeshProofSha256=candidate.ActualMeshProofSha256;receipt.status=report.status;receipt.passed=true;Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));File.WriteAllText(output,JsonUtility.ToJson(receipt,true),new UTF8Encoding(false));
            }
            return candidate;
        }
        catch
        {
            // Exact byte rollback also covers any failure after PublishAtomically
            // succeeded, including post-publish integrity/report/receipt checks.
            if(published||FileHash(Resource)!=input.previousBankSha256){File.WriteAllBytes(Resource,originalResource);AssetDatabase.ImportAsset(Resource,ImportAssetOptions.ForceSynchronousImport);}
            File.WriteAllBytes(reportPath,originalReport);
            if(candidate!=null){candidate.GeometryReviewed=false;candidate.ActualMeshProofPath="";candidate.ActualMeshProofSha256="";EditorUtility.SetDirty(candidate);AssetDatabase.SaveAssets();}
            if(FileHash(Resource)!=input.previousBankSha256||FileHash(oldProofPath)!=oldProofSha)throw new InvalidOperationException("Failed recertification could not restore its exact prior resource/proof bytes.");
            throw;
        }
        finally{NeonExactRoadWorld.AuditForce=force;NeonMapBuildingVariants.ResetForPublishedBank();}
    }

    [MenuItem("Neon District/Map Rebuild/Prepare licensed real-model format-2 candidates")]
    public static NeonMapBuildingVariantsBank BakeCandidate()
    {
        if(EditorApplication.isPlaying)throw new InvalidOperationException("Real-building preparation is Edit Mode only.");
        string libraryPath=Path.GetFullPath(Argument("-neon-building-variants-library")??"Tools/MapCityAssets20261112B/Buildings/Realistic-Offers/Prepared/Prepared-Library.json");LibraryDirectory=Path.GetDirectoryName(libraryPath);
        var library=JsonUtility.FromJson<Library>(File.ReadAllText(libraryPath));if(library==null||library.format!=2||library.models==null||library.models.Length==0)throw new InvalidOperationException("Only the new real-model format-2 library is allowed; rejected format-1 assemblies cannot be baked.");
        Array.Sort(library.models,(a,b)=>StringComparer.Ordinal.Compare(a.id,b.id));var ids=new HashSet<string>(StringComparer.Ordinal);var galleryDigest=new StringBuilder();
        foreach(var model in library.models){ValidateModel(model);if(!ids.Add(model.id))throw new InvalidOperationException("Duplicate real-model ID.");galleryDigest.Append(model.id).Append('|').Append(model.galleryProofSha256).Append('|');}
        NeonExactRoadProfiles.PrepareAcceptedBake();RequireOriginalInputs();var layout=NeonMapUrbanLayout.Shared;
        string modernPath=Argument("-neon-modern-migration-plan"),modernSha=Argument("-neon-modern-migration-plan-sha256");
        if(string.IsNullOrEmpty(modernPath)!=string.IsNullOrEmpty(modernSha))throw new InvalidOperationException("Both explicit modern migration arguments are required.");
        var modern=string.IsNullOrEmpty(modernPath)?null:NeonModernArchitectureSelection.Read(modernPath,modernSha);
        foreach(var model in library.models)if(model.physicalLodExtent&&(modern==null||!NeonModernArchitectureSelection.Expanded(modern.Plan)))throw new InvalidOperationException("Actual full-source LOD extent is explicit expanded-schema policy only.");
        var exactClaims=modern==null?ExactLowHouseClaims(library,layout):new Dictionary<string,string>(StringComparer.Ordinal);
        string libraryHash=FileHash(libraryPath),galleryHash=Hash(Encoding.UTF8.GetBytes(galleryDigest.ToString())),producer=ProducerHash();
        string generationHash=Hash(Encoding.UTF8.GetBytes(libraryHash+"|"+producer+"|modern-plan="+(modern==null?"legacy":modern.Sha256)+"|"+NeonExactRoadProfiles.CurrentProfileHash+"|"+Application.unityVersion+"|"+QualitySettings.activeColorSpace));
        // Keep authoring paths within Unity Mono's Windows path limit. Full
        // library/producer/content digests remain bound in the bank; a prefix
        // collision is rejected by the existing immutable-input checks.
        Generation=Art+"/Generations/"+generationHash.Substring(0,20);Candidate=Generation+"/Generated/Candidate.asset";
        if(Directory.Exists(Generation))
        {
            var previous=AssetDatabase.LoadAssetAtPath<NeonMapBuildingVariantsBank>(Candidate);if(previous==null)throw new InvalidOperationException("Incomplete immutable real-model generation; no old asset will be overwritten: "+Generation);
            ValidateContent(previous);using(NeonMapBuildingVariants.UseAuditCandidate(previous)){}
            if(previous.LibrarySha256!=libraryHash||previous.GalleryProofSha256!=galleryHash)throw new InvalidOperationException("Immutable generation inputs differ.");RequireExactClaims(previous.Assignments,exactClaims);
            if(modern!=null)
            {
                var expected=NeonModernArchitectureSelection.Select(modern,previous.Templates);
                if(expected.Length!=previous.Assignments.Length)throw new InvalidOperationException("Cached modern candidate count changed.");
                for(int i=0;i<expected.Length;i++)if(JsonUtility.ToJson(expected[i])!=JsonUtility.ToJson(previous.Assignments[i]))throw new InvalidOperationException("Cached modern target/retained assignment changed.");
            }
            return previous;
        }
        foreach(string d in new[]{Reports,Generation+"/Models",Generation+"/InputProofs",Generation+"/Generated/Materials",Generation+"/Generated/Prefabs"})Directory.CreateDirectory(d);
        var pins=new List<NeonMapBuildingVariantsBank.InputPin>();CopyInput(libraryPath,"InputProofs/Prepared-Library.json",libraryHash,"library",pins);
        if(modern!=null)CopyInput(modern.Path,"InputProofs/Modern-Migration-Plan.json",modern.Sha256,"explicit-same-id-modern-visual-migration",pins);
        NeonMapBuildingPhysicalEnvelopeBake.ReservationInput physicalPlan=null;
        if(modern!=null&&NeonModernArchitectureSelection.Expanded(modern.Plan))
        {
            CopyInput(modern.Plan.physicalReservationPlanPath,"InputProofs/Physical-Reservations.json",modern.Plan.physicalReservationPlanSha256,"complete-physical-walk-reservations",pins);
            physicalPlan=JsonUtility.FromJson<NeonMapBuildingPhysicalEnvelopeBake.ReservationInput>(File.ReadAllText(modern.Plan.physicalReservationPlanPath));
            if(physicalPlan==null||physicalPlan.originalPlanSha256==null||physicalPlan.originalPlanSha256.Length!=64)throw new InvalidOperationException("Complete original/current walk reservation provenance required.");
            CopyInput(physicalPlan.originalPlanPath,"InputProofs/Physical-Original-Access-Plan.json",physicalPlan.originalPlanSha256,"original-walk-feature-identities",pins);
            int door=0;foreach(var anchor in physicalPlan.sourceDoorAnchors??Array.Empty<NeonMapBuildingPhysicalEnvelopeBake.DoorAnchor>())CopyInput(anchor.sourceReviewPath,"InputProofs/Physical-Source-Doors/"+(door++)+".json",anchor.sourceReviewSha256,"actual-source-door-anchor-review",pins);
        }
        foreach(var m in library.models)
        {
            CopyInput(Resolve(m.modelPath),"Models/"+m.id+".glb",m.modelSha256,"prepared-three-LOD-glb",pins);
            // Neutral bytes: a .blend inside Assets would invoke Unity's Blender
            // importer. Original extension remains provenance metadata only.
            CopyInput(Resolve(m.originalPath),"InputProofs/"+m.id+"/Original.sourcebin",m.originalSha256,"original-native-model",pins);
            CopyInput(Resolve(m.proofPath),"InputProofs/"+m.id+"/Prepared-Proof.json",m.proofSha256,"native-preparation-proof",pins);
            CopyInput(Resolve(m.galleryProofPath),"InputProofs/"+m.id+"/Gallery-Proof.json",m.galleryProofSha256,"actual-native-gallery",pins);
            if(!string.IsNullOrEmpty(m.preparedVisualProofPath))CopyInput(Resolve(m.preparedVisualProofPath),"InputProofs/"+m.id+"/Prepared-PBR-Visual-Proof.json",m.preparedVisualProofSha256,"prepared-pbr-visual-proof",pins);
            for(int i=0;i<m.inputFiles.Length;i++){var f=m.inputFiles[i];CopyInput(Resolve(f.path),"InputProofs/"+m.id+"/Files/"+i.ToString("D4")+SafeProofExtension(f.path),f.sha256,f.role,pins);}
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);envelopes.Clear();var templates=new List<NeonMapBuildingVariantsBank.Template>();foreach(var model in library.models)templates.Add(BakeTemplate(model));
        var bank=ScriptableObject.CreateInstance<NeonMapBuildingVariantsBank>();bank.GenerationPath=Generation;bank.LibrarySha256=libraryHash;bank.GalleryProofSha256=galleryHash;bank.MapSha256=layout.MapSha256;bank.ParcelSha256=layout.GeometrySha256;bank.BuildingSha256=layout.BuildingSha256;bank.PayloadSha256=ExpectedPayload;bank.ExternalBankSha256=ExpectedOriginalBank;bank.ProfileHash=NeonExactRoadProfiles.CurrentProfileHash;bank.SourceProducerSha256=producer;bank.Templates=templates.ToArray();bank.InputProofs=pins.ToArray();
        var assignments=new List<NeonMapBuildingVariantsBank.Assignment>();var usage=new Dictionary<string,List<Vector2>>(StringComparer.Ordinal);foreach(var t in templates)usage.Add(t.Id,new List<Vector2>());
        var buildings=new List<NeonMapUrbanLayout.Building>();foreach(var b in layout.Buildings)if(b.Placed)buildings.Add(b);buildings.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id,b.Id));if(buildings.Count!=2595)throw new InvalidOperationException("Original 2595-record inventory changed.");
        if(modern!=null)
        {
            foreach(var a in NeonModernArchitectureSelection.Select(modern,templates)){assignments.Add(a);usage[a.TemplateId].Add(a.OriginalCenter);}
        }
        else foreach(var b in buildings)
        {
            NeonMapBuildingVariantsBank.Template chosen=null;float chosenScale=0;double best=double.PositiveInfinity;
            foreach(var t in templates)
            {
                // Optional authored asset bindings reserve only named existing
                // low-house bodies. All original footprint/profile/spacing and
                // actual mesh/road checks below still apply without exception.
                if(exactClaims.TryGetValue(b.Id,out var exactOwner)&&exactOwner!=t.Id)continue;
                var definition=Array.Find(library.models,m=>m.id==t.Id);
                if(definition.exactBuildingIds!=null&&definition.exactBuildingIds.Length>0&&(!exactClaims.TryGetValue(b.Id,out exactOwner)||exactOwner!=t.Id))continue;
                if(Array.IndexOf(t.Profiles,b.DistrictProfile)<0||usage[t.Id].Count>=t.MaxInstances)continue;bool close=false;foreach(var p in usage[t.Id])if((p-b.Center).sqrMagnitude<t.MinimumSameTypeDistance*t.MinimumSameTypeDistance){close=true;break;}if(close)continue;
                float scale=Mathf.Min(1,b.Size.x/t.Size.x,b.Size.y/t.Size.z);for(int i=0;i<64&&scale>=.95f&&!WithinOriginalXZ(t,scale,b);i++)scale=NextDown(scale);
                if(scale<.95f||!WithinOriginalXZ(t,scale,b)||!layout.ContainsFootprint(b.ParcelId,b.Center,b.Size,b.Yaw)||!NeonExactRoadLayout.Shared.CorridorClear(b.Center,b.Size,b.Yaw,2,out _))continue;
                double score=1-(double)t.Size.x*t.Size.z*scale*scale/((double)b.Size.x*b.Size.y);if(score<best){chosen=t;chosenScale=scale;best=score;}
            }
            if(chosen==null)continue;assignments.Add(new NeonMapBuildingVariantsBank.Assignment{BuildingId=b.Id,ParcelId=b.ParcelId,SourceAssetId=b.SourceAssetId,DistrictProfile=b.DistrictProfile,TemplateId=chosen.Id,OriginalCenter=b.Center,OriginalSize=b.Size,OriginalFront=b.Front,OriginalYaw=b.Yaw,OriginalHeight=b.Height,OriginalUniformScale=b.UniformScale,Scale=chosenScale,ChunkX=b.ChunkX,ChunkZ=b.ChunkZ});usage[chosen.Id].Add(b.Center);
        }
        bank.Assignments=assignments.ToArray();RequireExactClaims(bank.Assignments,exactClaims);
        if(physicalPlan!=null)
        {
            bank.PhysicalReservationPlanRelativePath="InputProofs/Physical-Reservations.json";bank.PhysicalReservationPlanSha256=modern.Plan.physicalReservationPlanSha256;
            bank.PhysicalOriginalAccessPlanRelativePath="InputProofs/Physical-Original-Access-Plan.json";bank.PhysicalOriginalAccessPlanSha256=physicalPlan.originalPlanSha256;
            NeonMapBuildingPhysicalEnvelopeBake.PrepareRecords(bank);
        }
        bank.GeometrySha256=BankHash(bank);AssetDatabase.CreateAsset(bank,Candidate);AssetDatabase.SaveAssets();ValidateContent(bank);
        int positive=0,negative=0;using(NeonMapBuildingVariants.UseAuditCandidate(bank))foreach(var a in bank.Assignments)
        {
            var b=buildings.Find(item=>item.Id==a.BuildingId);if(!NeonMapBuildingVariants.Matches(a,b))throw new InvalidOperationException("Exact original-slot control failed.");positive++;
            float original=a.OriginalYaw;a.OriginalYaw=NextUp(original);if(NeonMapBuildingVariants.Matches(a,b))throw new InvalidOperationException("One-ULP yaw mutation accepted.");a.OriginalYaw=original;negative++;
            var center=a.OriginalCenter;a.OriginalCenter=new Vector2(NextUp(center.x),center.y);if(NeonMapBuildingVariants.Matches(a,b))throw new InvalidOperationException("One-ULP XZ mutation accepted.");a.OriginalCenter=center;negative++;
            original=a.OriginalHeight;a.OriginalHeight=NextUp(original);if(NeonMapBuildingVariants.Matches(a,b))throw new InvalidOperationException("Old-height metadata mutation accepted.");a.OriginalHeight=original;negative++;
        }
        var uses=new List<ModelUse>();foreach(var t in templates)uses.Add(new ModelUse{id=t.Id,assignments=usage[t.Id].Count,maxInstances=t.MaxInstances,minimumSameTypeDistance=t.MinimumSameTypeDistance,reason=usage[t.Id].Count>0?"EXACT_XZ_SLOT_CANDIDATE":t.MaxInstances==0?"DISABLED_BY_EXPLICIT_ZERO_BUDGET":"SKIPPED_NO_ELIGIBLE_UNCHANGED_XZ_FIT_OR_SPACING_BUDGET"});
        SaveReport(new BakeReport{utc=DateTime.UtcNow.ToString("o"),status="UNPUBLISHED_DIAGNOSTIC_CANDIDATE_PREPARED_PBR_AND_NATIVE_ACTUAL_MESH_REVIEW_REQUIRED",geometrySha256=bank.GeometrySha256,librarySha256=bank.LibrarySha256,galleryProofSha256=bank.GalleryProofSha256,producerSha256=bank.SourceProducerSha256,sourceTemplatesReviewed=false,sourceGeometryAndPbrCloneChecks=true,exactStoredSlotsPreserved=true,originalBodies=2595,assignments=assignments.Count,retainedOriginalBodies=2595-assignments.Count,positiveControls=positive,negativeControls=negative,models=uses.ToArray(),templates=bank.Templates,replacements=bank.Assignments});return bank;
    }
    // Explicit asset diversity at original map bodies. This never plans a new
    // building/road or changes an original transform, size, height or identity.
    // The <=12m rule limits authored assignments to existing low-rise bodies.
    // Industry halls can reserve reviewed models across the map's industrial
    // districts through the same exact-slot, spacing and actual-mesh controls.
    static Dictionary<string,string> ExactLowHouseClaims(Library library,NeonMapUrbanLayout layout)
    {
        var sites=new Dictionary<string,NeonMapUrbanLayout.Building>(StringComparer.Ordinal);
        foreach(var b in layout.Buildings)if(b.Placed)sites.Add(b.Id,b);
        var claims=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var model in library.models)
        {
            var named=model.exactBuildingIds;if(named==null||named.Length==0)continue;
            if(named.Length>model.maxInstances)throw new InvalidOperationException("Exact low-house claims exceed the existing model budget.");
            foreach(string id in named)
            {
                if(string.IsNullOrEmpty(id)||!sites.TryGetValue(id,out var b)||!float.IsFinite(b.Height)||b.Height<=0||b.Height>12||
                    (b.DistrictProfile!="residential"&&b.DistrictProfile!="urban-mixed"&&b.DistrictProfile!="industry-hall")||Array.IndexOf(model.profiles,b.DistrictProfile)<0||claims.ContainsKey(id))
                    throw new InvalidOperationException("Exact asset binding must name a unique existing eligible low-rise body: "+id);
                claims.Add(id,model.id);
            }
        }
        return claims;
    }
    static void RequireExactClaims(NeonMapBuildingVariantsBank.Assignment[] assignments,Dictionary<string,string> claims)
    {
        foreach(var claim in claims)
        {
            int count=0;foreach(var assignment in assignments)if(assignment.BuildingId==claim.Key){if(assignment.TemplateId!=claim.Value)throw new InvalidOperationException("Exact asset binding selected a different template: "+claim.Key);count++;}
            if(count!=1)throw new InvalidOperationException("Exact low-house binding failed the unchanged original footprint/road/profile/spacing rules: "+claim.Key);
        }
    }
    static void ValidateModel(Model m)
    {
        if(m==null||!SafeId(m.id)||string.IsNullOrEmpty(m.nameDe)||(m.license!="royalty_free"&&m.license!="cc_zero")||m.licenseURL!=LicenseURL||!Https(m.sourceUrl)||!Https(m.licenseFAQURL)||m.front!=Vector3.forward||!Positive(m.size)||m.profiles==null||m.profiles.Length==0||m.maxInstances<0||!float.IsFinite(m.minimumSameTypeDistance)||m.minimumSameTypeDistance<0||m.lodTriangles==null||m.lodTriangles.Length!=3||m.lodMaterials==null||m.lodMaterials.Length!=3||m.inputFiles==null)
            throw new InvalidOperationException("Incomplete licensed format-2 real-model definition.");
        for(int i=0;i<3;i++)if(m.lodTriangles[i]<=0||m.lodMaterials[i]<=0)throw new InvalidOperationException("Three real source LODs and their genuine material counts required.");
        if(FileHash(Resolve(m.modelPath))!=m.modelSha256||FileHash(Resolve(m.originalPath))!=m.originalSha256||FileHash(Resolve(m.proofPath))!=m.proofSha256||FileHash(Resolve(m.galleryProofPath))!=m.galleryProofSha256)throw new InvalidOperationException("Real-model source/proof SHA differs: "+m.id);
        foreach(var f in m.inputFiles)if(f==null||string.IsNullOrEmpty(f.role)||FileHash(Resolve(f.path))!=f.sha256)throw new InvalidOperationException("Referenced model/gallery input changed: "+m.id);
        if(!string.IsNullOrEmpty(m.preparedVisualProofPath)&&(FileHash(Resolve(m.preparedVisualProofPath))!=m.preparedVisualProofSha256||!Declared(m,Resolve(m.preparedVisualProofPath),m.preparedVisualProofSha256)))throw new InvalidOperationException("Prepared visual comparison proof must itself be an exact declared inputFile.");
        var proof=JsonUtility.FromJson<PreparedProof>(File.ReadAllText(Resolve(m.proofPath)));
        if(proof==null||!proof.completed||proof.id!=m.id||proof.originalSha256!=m.originalSha256||proof.modelSha256!=m.modelSha256||proof.front!=Vector3.forward||Vector3.Distance(proof.size,m.size)>.003f||!Equal(proof.lodTriangles,m.lodTriangles)||!Equal(proof.lodMaterials,m.lodMaterials))throw new InvalidOperationException("Completed genuine three-LOD preparation proof is missing: "+m.id);
        var gallery=JsonUtility.FromJson<Gallery>(File.ReadAllText(Resolve(m.galleryProofPath)));
        if(gallery==null||gallery.kind!="ORIGINAL_SOURCE_STUDIO_GALLERY"||gallery.id!=(string.IsNullOrEmpty(m.gallerySourceId)?m.id:m.gallerySourceId)||!gallery.completed||!gallery.passed||!gallery.sourceObjectMatricesUnchanged||!gallery.sourceFileShaMatchedBeforeAndAfter||gallery.originalSourceSha256!=m.originalSha256||gallery.renderedAssetSha256!=m.originalSha256||gallery.preparedRenderingValidated||gallery.nativeUnityRenderingValidated)
            throw new InvalidOperationException("Completed actual ORIGINAL native-model gallery proof is required; it is not a Unity/prepared-model GPU proof: "+m.id);
        string GalleryPath(string path)=>Path.GetFullPath(Path.IsPathRooted(path)?path:Path.Combine(Path.GetDirectoryName(Resolve(m.galleryProofPath)),path));
        void GalleryInput(string path,string sha){string full=GalleryPath(path);if(FileHash(full)!=sha||!Declared(m,full,sha))throw new InvalidOperationException("Original gallery PNG/report/manifest is not completely pinned in inputFiles: "+m.id);}
        GalleryInput(gallery.pngPath,gallery.pngSha256);GalleryInput(gallery.renderReportPath,gallery.renderReportSha256);GalleryInput(gallery.manifestPath,gallery.manifestSha256);
        byte[] bytes=File.ReadAllBytes(GalleryPath(gallery.pngPath));if(bytes.Length<128||bytes[0]!=137||bytes[1]!=80||bytes[2]!=78||bytes[3]!=71)throw new InvalidOperationException("Actual original source gallery PNG missing/empty.");
        VerifyEmbeddedGlb(Resolve(m.modelPath));
    }
    static void VerifyEmbeddedGlb(string path)
    {
        using(var s=File.OpenRead(path))using(var r=new BinaryReader(s))
        {
            if(r.ReadUInt32()!=0x46546c67||r.ReadUInt32()!=2||r.ReadUInt32()!=s.Length)throw new InvalidOperationException("Only a complete prepared GLB2 is supported.");
            uint length=r.ReadUInt32(),kind=r.ReadUInt32();if(kind!=0x4e4f534a||length>int.MaxValue||s.Position+length>s.Length)throw new InvalidOperationException("Prepared GLB JSON is malformed.");
            var doc=JsonUtility.FromJson<GlbDocument>(Encoding.UTF8.GetString(r.ReadBytes((int)length)));if(doc==null)throw new InvalidOperationException("Prepared GLB metadata missing.");
            if(doc.buffers!=null)foreach(var b in doc.buffers)if(!string.IsNullOrEmpty(b.uri))throw new InvalidOperationException("Prepared GLB buffers must be embedded, never external URI.");
            if(doc.images!=null)foreach(var image in doc.images)if(!string.IsNullOrEmpty(image.uri)||(image.mimeType!="image/png"&&image.mimeType!="image/jpeg"))throw new InvalidOperationException("Prepared PNG/JPEG images must be embedded in the GLB, never an external URI or unsupported WebP/KTX image.");
            foreach(var extensions in new[]{doc.extensionsUsed,doc.extensionsRequired})if(extensions!=null)foreach(string extension in extensions)if(extension=="KHR_draco_mesh_compression"||extension=="EXT_texture_webp"||extension=="KHR_texture_basisu")throw new InvalidOperationException("Prepared source contract forbids compressed geometry/WebP/KTX extension: "+extension);
        }
    }
    static NeonMapBuildingVariantsBank.Template BakeTemplate(Model m)
    {
        string path=Generation+"/Models/"+m.id+".glb";AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(asset==null)throw new InvalidOperationException("Existing glTFast importer did not produce actual model geometry: "+path);
        var root=new GameObject(m.id+" / licensed original real model");
        try
        {
            var source=UnityEngine.Object.Instantiate(asset,root.transform,false);source.name=asset.name;
            // Cameras/Animators/audio can also be imported from a source scene;
            // none may silently join a repeated static world-building prefab.
            foreach(var component in source.GetComponentsInChildren<Component>(true))if(component==null||!(component is Transform||component is MeshFilter||component is MeshRenderer))throw new InvalidOperationException("Prepared real GLB must contain only static MeshFilter/MeshRenderer geometry and transforms, no camera/light/animation/physics/scripts.");
            var levels=new Transform[3];foreach(var child in source.GetComponentsInChildren<Transform>(true))for(int i=0;i<3;i++)if(child.name==m.id+"_LOD"+i){if(levels[i]!=null)throw new InvalidOperationException("Duplicate actual LOD node.");levels[i]=child;}
            for(int i=0;i<3;i++)if(levels[i]==null)throw new InvalidOperationException("Actual prepared GLB node missing: "+m.id+"_LOD"+i);
            for(int i=0;i<3;i++)for(int k=0;k<3;k++)if(i!=k&&levels[i].IsChildOf(levels[k]))throw new InvalidOperationException("Prepared LOD nodes may not be nested.");
            foreach(var renderer in source.GetComponentsInChildren<Renderer>(true)){int owners=0;for(int i=0;i<3;i++)if(renderer.transform.IsChildOf(levels[i]))owners++;if(owners!=1||!(renderer is MeshRenderer))throw new InvalidOperationException("Rendered source object is outside the three real LOD nodes.");}
            var clones=new Dictionary<Material,Material>();var lods=new LOD[3];var hashes=new string[3];var triangles=new int[3];var materialCounts=new int[3];
            for(int i=0;i<3;i++)
            {
                var renderers=levels[i].GetComponentsInChildren<MeshRenderer>(true);if(renderers.Length==0)throw new InvalidOperationException("Empty source LOD.");var used=new HashSet<Material>();
                foreach(var renderer in renderers)
                {
                    var filter=renderer.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null||!filter.sharedMesh.isReadable||!renderer.enabled||!renderer.gameObject.activeSelf)throw new InvalidOperationException("Actual static source LOD mesh is missing/unreadable/disabled.");
                    var mats=renderer.sharedMaterials;if(mats.Length!=filter.sharedMesh.subMeshCount)throw new InvalidOperationException("Source material/submesh cardinality differs.");
                    for(int n=0;n<mats.Length;n++)
                    {
                        // Unity 6 glTFast Shader Graphs expose the supported
                        // UniversalPipeline tag through their fallback chain.
                        var original=mats[n];if(original==null||original.shader==null||!original.shader.isSupported||original.GetTag("RenderPipeline",true,"")!="UniversalPipeline")throw new InvalidOperationException("Supported source glTFast URP PBR material required; no substitute material will be fabricated.");
                        if(!clones.TryGetValue(original,out var copy))
                        {
                            copy=new Material(original){name=original.name};string materialPath=Generation+"/Generated/Materials/"+m.id+"_"+clones.Count.ToString("D4")+".mat";AssetDatabase.CreateAsset(copy,materialPath);
                            // Shader Graph's new-asset validation changes GI and
                            // queue-control defaults. Restore the actual imported
                            // source properties after that callback, then verify.
                            copy.CopyPropertiesFromMaterial(original);copy.globalIlluminationFlags=original.globalIlluminationFlags;copy.doubleSidedGI=original.doubleSidedGI;copy.renderQueue=original.renderQueue;copy.enableInstancing=original.enableInstancing;
                            if(MaterialVisualHash(original)!=MaterialVisualHash(copy))throw new InvalidOperationException("Imported PBR material clone changed source properties.");
                            copy.enableInstancing=true;EditorUtility.SetDirty(copy);clones.Add(original,copy);
                        }
                        mats[n]=copy;used.Add(copy);
                    }
                    renderer.sharedMaterials=mats;triangles[i]+=Triangles(filter.sharedMesh);
                }
                materialCounts[i]=used.Count;if(triangles[i]!=m.lodTriangles[i]||materialCounts[i]!=m.lodMaterials[i])throw new InvalidOperationException("Actual Unity source LOD triangles/materials differ from preparation proof: "+m.id+"/"+i);
                lods[i]=new LOD(SourceLodThreshold(i),renderers);
            }
            AssetDatabase.SaveAssets();
            // Complete Shader Graph's first material import (AssetVersion
            // sidecar and normalized asset name) before pinning file bytes.
            foreach(var material in clones.Values)AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(material),ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            AssetDatabase.SaveAssets();AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            for(int i=0;i<3;i++){hashes[i]=LodHash(root.transform,lods[i].renderers);DumpLod(root.transform,lods[i].renderers,m.id+"_"+i+"_before");}
            var env=Measure(root.transform,lods);Vector3 size=env.Max-env.Min,center=(env.Min+env.Max)*.5f;
            if(Vector3.Distance(size,m.size)>.003f||Mathf.Abs(center.x)>.003f||Mathf.Abs(center.z)>.003f||env.Min.y<0||env.Min.y>.003f)throw new InvalidOperationException("Actual all-LOD geometry is not the verified centered/grounded meter template: "+m.id);
            var group=root.AddComponent<LODGroup>();group.SetLODs(lods);group.RecalculateBounds();group.size=SourceLodSize(size,m.physicalLodExtent);group.localReferencePoint=center;var box=root.AddComponent<BoxCollider>();box.center=center;box.size=size;
            string prefabPath=Generation+"/Generated/Prefabs/"+m.id+".prefab";var prefab=PrefabUtility.SaveAsPrefabAsset(root,prefabPath);
            var savedLods=prefab.GetComponent<LODGroup>().GetLODs();for(int i=0;i<3;i++)DumpLod(prefab.transform,savedLods[i].renderers,m.id+"_"+i+"_after");
            return new NeonMapBuildingVariantsBank.Template{Id=m.id,NameDe=m.nameDe,License=m.license,LicenseURL=m.licenseURL,LicenseFAQURL=m.licenseFAQURL,SourceUrl=m.sourceUrl,SourceSha256=m.modelSha256,OriginalSha256=m.originalSha256,GeometrySha256=Hash(Encoding.UTF8.GetBytes(string.Join("|",hashes))),PrefabContentSha256=FileHash(prefabPath),PreparedVisualProofRelativePath=string.IsNullOrEmpty(m.preparedVisualProofPath)?"":"InputProofs/"+m.id+"/Prepared-PBR-Visual-Proof.json",PreparedVisualProofSha256=m.preparedVisualProofSha256??"",LodMeshHashes=hashes,LodTriangles=triangles,LodMaterials=materialCounts,Profiles=m.profiles,MaxInstances=m.maxInstances,MinimumSameTypeDistance=m.minimumSameTypeDistance,PhysicalLodExtent=m.physicalLodExtent,Prefab=prefab,Size=size,BoundsCenter=center,Front=Vector3.forward};
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
    static Envelope Measure(Transform root,LOD[] lods)
    {
        var e=new Envelope();bool first=true;foreach(var lod in lods)foreach(var renderer in lod.renderers)
        {
            if(renderer==null)throw new InvalidOperationException("Missing real LOD renderer.");var filter=renderer.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)throw new InvalidOperationException("Missing actual LOD mesh.");
            var matrix=root.worldToLocalMatrix*filter.transform.localToWorldMatrix;foreach(var p in filter.sharedMesh.vertices){Vector3 v=matrix.MultiplyPoint3x4(p);if(!Finite(v))throw new InvalidOperationException("Nonfinite actual source vertex.");if(first){e.Min=e.Max=v;first=false;}else{e.Min=Vector3.Min(e.Min,v);e.Max=Vector3.Max(e.Max,v);}}
        }
        if(first)throw new InvalidOperationException("Empty actual source geometry.");return e;
    }
    static bool WithinOriginalXZ(NeonMapBuildingVariantsBank.Template t,float scale,NeonMapUrbanLayout.Building b)
    {
        if(!envelopes.TryGetValue(t.Id,out var e)){e=Measure(t.Prefab.transform,t.Prefab.GetComponent<LODGroup>().GetLODs());envelopes.Add(t.Id,e);}
        return e.Min.y>=0&&Mathf.Max(Mathf.Abs(e.Min.x),Mathf.Abs(e.Max.x),Mathf.Abs(t.BoundsCenter.x-t.Size.x*.5f),Mathf.Abs(t.BoundsCenter.x+t.Size.x*.5f))*scale<=b.Size.x*.5f&&Mathf.Max(Mathf.Abs(e.Min.z),Mathf.Abs(e.Max.z),Mathf.Abs(t.BoundsCenter.z-t.Size.z*.5f),Mathf.Abs(t.BoundsCenter.z+t.Size.z*.5f))*scale<=b.Size.y*.5f;
    }
    static void RequireOriginalInputs()
    {
        var layout=NeonMapUrbanLayout.Shared;var original=NeonMapExternalBuildingBank.Load();if(layout.MapSha256!=ExpectedMap||layout.BuildingSha256!=ExpectedBuilding||original==null||original.BakeHash!=ExpectedOriginalBank||JsonUtility.FromJson<Header>(File.ReadAllText(UrbanResource)).payloadSha256!=ExpectedPayload)throw new InvalidOperationException("Original map, 2595 poses/styles, payload or three-model source bank changed.");
    }
    static string LodHash(Transform root,IReadOnlyList<Renderer> renderers)
    {
        using(var s=new MemoryStream())using(var w=new BinaryWriter(s))
        {
            w.Write(renderers.Count);foreach(var renderer in renderers)
            {
                w.Write(RelativeName(root,renderer.transform));var matrix=root.worldToLocalMatrix*renderer.transform.localToWorldMatrix;for(int i=0;i<16;i++)w.Write(matrix[i]);
                var filter=renderer.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)throw new InvalidOperationException("LOD mesh missing.");w.Write(MeshHash(filter.sharedMesh));
                w.Write(renderer.enabled);w.Write((int)renderer.shadowCastingMode);w.Write(renderer.receiveShadows);w.Write((int)renderer.lightProbeUsage);w.Write((int)renderer.reflectionProbeUsage);
                var mats=renderer.sharedMaterials;w.Write(mats.Length);foreach(var mat in mats){w.Write(MaterialVisualHash(mat));WriteAssetDependencies(w,AssetDatabase.GetAssetPath(mat));}
            }
            w.Flush();return Hash(s.ToArray());
        }
    }
    static void DumpLod(Transform root,IReadOnlyList<Renderer> renderers,string id)
    {
        var lines=new List<string>();lines.Add("LOD="+LodHash(root,renderers));
        foreach(var r in renderers)
        {
            lines.Add("renderer="+RelativeName(root,r.transform));var matrix=root.worldToLocalMatrix*r.transform.localToWorldMatrix;
            for(int i=0;i<16;i++)lines.Add("matrix"+i+"="+BitConverter.SingleToInt32Bits(matrix[i]));
            lines.Add("mesh="+MeshHash(r.GetComponent<MeshFilter>().sharedMesh));lines.Add("flags="+r.enabled+"/"+r.shadowCastingMode+"/"+r.receiveShadows+"/"+r.lightProbeUsage+"/"+r.reflectionProbeUsage);
            foreach(var m in r.sharedMaterials)
            {
                string path=AssetDatabase.GetAssetPath(m);lines.Add("material="+path+"/"+MaterialVisualHash(m));
                var deps=new List<string>(AssetDatabase.GetDependencies(path,true));deps.Sort(StringComparer.Ordinal);
                foreach(var p in deps)if(File.Exists(p))lines.Add("dep="+p+"/"+FileHash(p)+"/"+(File.Exists(p+".meta")?FileHash(p+".meta"):""));
            }
        }
        Directory.CreateDirectory(Reports+"/PersistenceDiagnostics");File.WriteAllLines(Reports+"/PersistenceDiagnostics/"+id+".txt",lines);
    }
    static string MeshHash(Mesh mesh)
    {
        using(var s=new MemoryStream())using(var w=new BinaryWriter(s))
        {
            w.Write(mesh.vertexCount);w.Write((int)mesh.indexFormat);Write(w,mesh.bounds.center);Write(w,mesh.bounds.size);
            var attributes=mesh.GetVertexAttributes();w.Write(attributes.Length);foreach(var a in attributes){w.Write((int)a.attribute);w.Write((int)a.format);w.Write(a.dimension);w.Write(a.stream);}
            foreach(var v in mesh.vertices)Write(w,v);var normals=mesh.normals;w.Write(normals.Length);foreach(var n in normals)Write(w,n);
            var tangents=mesh.tangents;w.Write(tangents.Length);foreach(var t in tangents)Write(w,t);var colors=mesh.colors32;w.Write(colors.Length);foreach(var c in colors){w.Write(c.r);w.Write(c.g);w.Write(c.b);w.Write(c.a);}
            for(int channel=0;channel<8;channel++){var uv=new List<Vector4>();mesh.GetUVs(channel,uv);w.Write(uv.Count);foreach(var v in uv)Write(w,v);}
            w.Write(mesh.subMeshCount);for(int i=0;i<mesh.subMeshCount;i++){if(mesh.GetTopology(i)!=MeshTopology.Triangles)throw new InvalidOperationException("Actual prepared mesh uses nontriangle topology.");var ids=mesh.GetIndices(i);w.Write(ids.Length);foreach(int at in ids)w.Write(at);}
            w.Flush();return Hash(s.ToArray());
        }
    }
    static string MaterialVisualHash(Material material)
    {
        if(material==null||material.shader==null)throw new InvalidOperationException("Actual PBR material/shader missing.");
        using(var s=new MemoryStream())using(var w=new BinaryWriter(s))
        {
            var shader=material.shader;w.Write(shader.name);w.Write(AssetKey(shader));w.Write(material.renderQueue);w.Write(material.enableInstancing);w.Write(material.doubleSidedGI);w.Write((int)material.globalIlluminationFlags);
            foreach(string tag in new[]{"RenderPipeline","RenderType","Queue"})w.Write(material.GetTag(tag,false,""));
            var keywords=material.enabledKeywords;var names=new string[keywords.Length];for(int i=0;i<names.Length;i++)names[i]=keywords[i].name;Array.Sort(names,StringComparer.Ordinal);w.Write(names.Length);foreach(string name in names)w.Write(name);
            w.Write(material.passCount);for(int i=0;i<material.passCount;i++){string name=material.GetPassName(i);w.Write(name);w.Write(material.GetShaderPassEnabled(name));}
            w.Write(shader.GetPropertyCount());for(int i=0;i<shader.GetPropertyCount();i++)
            {
                string name=shader.GetPropertyName(i);var type=shader.GetPropertyType(i);w.Write(name);w.Write((int)type);
                switch(type)
                {
                    case ShaderPropertyType.Color:var c=material.GetColor(name);Write(w,new Vector4(c.r,c.g,c.b,c.a));break;
                    case ShaderPropertyType.Vector:Write(w,material.GetVector(name));break;
                    case ShaderPropertyType.Float:case ShaderPropertyType.Range:w.Write(material.GetFloat(name));break;
                    case ShaderPropertyType.Int:w.Write(material.GetInteger(name));break;
                    case ShaderPropertyType.Texture:w.Write(AssetKey(material.GetTexture(name)));var scale=material.GetTextureScale(name);var offset=material.GetTextureOffset(name);w.Write(scale.x);w.Write(scale.y);w.Write(offset.x);w.Write(offset.y);break;
                    default:throw new InvalidOperationException("Unhandled original PBR property: "+type);
                }
            }
            w.Flush();return Hash(s.ToArray());
        }
    }
    static void WriteAssetDependencies(BinaryWriter w,string asset)
    {
        if(string.IsNullOrEmpty(asset))throw new InvalidOperationException("PBR clone is not persistent.");var deps=new List<string>(AssetDatabase.GetDependencies(asset,true));deps.Sort(StringComparer.Ordinal);
        w.Write(deps.Count);foreach(string p in deps)
        {
            w.Write(p);
            if(File.Exists(p))
            {
                // MaterialVisualHash above pins every shader property, keyword,
                // render state, texture identity and UV transform. The material
                // YAML also receives Editor-only Shader Graph AssetVersion data
                // during SaveAssets; those bytes do not describe rendered PBR.
                // Keep full hashes for its shader/texture/source dependencies.
                w.Write(p==asset?"MATERIAL_PROPERTIES_CANONICALLY_PINNED":FileHash(p));
                w.Write(File.Exists(p+".meta")?FileHash(p+".meta"):"");
            }
            else w.Write("UNITY_BUILTIN_OR_PACKAGE_ASSET");
        }
    }
    static string BankHash(NeonMapBuildingVariantsBank bank)
    {
        using(var s=new MemoryStream())using(var w=new BinaryWriter(s))
        {
            w.Write("real-building-variants-format2");foreach(string value in new[]{bank.GenerationPath,bank.MapSha256,bank.ParcelSha256,bank.BuildingSha256,bank.PayloadSha256,bank.ExternalBankSha256,bank.ProfileHash,bank.LibrarySha256,bank.GalleryProofSha256,bank.SourceProducerSha256})w.Write(value??"");
            w.Write(bank.InputProofs.Length);foreach(var p in bank.InputProofs){w.Write(p.Role);w.Write(p.RelativePath);w.Write(p.Sha256);w.Write(p.OriginalExtension);}
            w.Write(bank.Templates.Length);foreach(var t in bank.Templates)
            {
                foreach(string value in new[]{t.Id,t.NameDe,t.License,t.LicenseURL,t.LicenseFAQURL,t.SourceUrl,t.SourceSha256,t.OriginalSha256,t.GeometrySha256,t.PrefabContentSha256,t.PreparedVisualProofRelativePath,t.PreparedVisualProofSha256,AssetDatabase.GetAssetPath(t.Prefab)})w.Write(value??"");
                if(bank.PhysicalEnvelopeSchema!=0)w.Write(t.PhysicalLodExtent);
                Write(w,t.Size);Write(w,t.BoundsCenter);Write(w,t.Front);w.Write(t.MaxInstances);w.Write(t.MinimumSameTypeDistance);w.Write(t.Profiles.Length);foreach(string p in t.Profiles)w.Write(p);
                for(int i=0;i<3;i++){w.Write(t.LodMeshHashes[i]);w.Write(t.LodTriangles[i]);w.Write(t.LodMaterials[i]);}
            }
            w.Write(bank.Assignments.Length);foreach(var a in bank.Assignments)
            {
                foreach(string value in new[]{a.BuildingId,a.ParcelId,a.SourceAssetId,a.DistrictProfile,a.TemplateId})w.Write(value);
                Write(w,a.OriginalCenter);Write(w,a.OriginalSize);Write(w,a.OriginalFront);w.Write(a.OriginalYaw);w.Write(a.OriginalHeight);w.Write(a.OriginalUniformScale);w.Write(a.Scale);w.Write(a.ChunkX);w.Write(a.ChunkZ);
            }
            if(bank.PhysicalEnvelopeSchema!=0)
            {
            w.Write(bank.PhysicalEnvelopeSchema);w.Write(bank.PhysicalEnvelopePolicy??"");
            foreach(string value in new[]{bank.PhysicalReservationPlanRelativePath,bank.PhysicalReservationPlanSha256,bank.PhysicalOriginalAccessPlanRelativePath,bank.PhysicalOriginalAccessPlanSha256})w.Write(value??"");
            var physical=bank.PhysicalEnvelopes??Array.Empty<NeonMapBuildingPhysicalEnvelope.Record>();w.Write(physical.Length);
            foreach(var p in physical)
            {
                var a=p.Original;foreach(string value in new[]{a.BuildingId,a.ParcelId,a.SourceAssetId,a.DistrictProfile,a.TemplateId,p.SourceKind,p.SelectedTemplateId,p.ActualGeometrySha256})w.Write(value??"");
                Write(w,a.OriginalCenter);Write(w,a.OriginalSize);Write(w,a.OriginalFront);w.Write(a.OriginalYaw);w.Write(a.OriginalHeight);w.Write(a.OriginalUniformScale);w.Write(a.Scale);w.Write(a.ChunkX);w.Write(a.ChunkZ);
                Write(w,p.Min);Write(w,p.Max);w.Write(p.RendererParts);w.Write(p.RenderedTriangles);w.Write(p.SolidColliders);
            }
            }
            w.Flush();return Hash(s.ToArray());
        }
    }
    public static void ValidatePublished()
    {
        // The new reference world has no optional same-ID variant selection.
        // Its direct source palette and complete current urban mesh review have separate guards.
        if(NeonReferenceWorldRevision.Enabled){NeonReferenceModernPaletteBake.ValidateForBuild();NeonMapBuildingVariants.Prepare();return;}
        var bank=AssetDatabase.LoadAssetAtPath<NeonMapBuildingVariantsBank>(Resource);if(bank==null)return;
        if(!bank.GeometryReviewed||string.IsNullOrEmpty(bank.ActualMeshProofSha256))throw new BuildFailedException("Real-building bank has no complete actual-world mesh review.");
        if(string.IsNullOrEmpty(bank.ActualMeshProofPath)||!bank.ActualMeshProofPath.StartsWith(bank.GenerationPath+"/Reviews/",StringComparison.Ordinal)||FileHash(bank.ActualMeshProofPath)!=bank.ActualMeshProofSha256)throw new BuildFailedException("Real-building actual-world proof is stale/missing.");
        if(NeonMapBuildingPhysicalEnvelope.Enabled(bank))
        {
            if(!bank.PhysicalEnvelopesReviewed||string.IsNullOrEmpty(bank.PhysicalEnvelopeProofPath)||!bank.PhysicalEnvelopeProofPath.StartsWith(bank.GenerationPath+"/Reviews/physical-",StringComparison.Ordinal)||FileHash(bank.PhysicalEnvelopeProofPath)!=bank.PhysicalEnvelopeProofSha256)throw new BuildFailedException("Complete current native physical proof missing/stale.");
            var p=JsonUtility.FromJson<NeonMapBuildingPhysicalEnvelopeBake.Report>(File.ReadAllText(bank.PhysicalEnvelopeProofPath));
            if(p==null||!p.passed||!p.all2595ActualSourcesMeasured||!p.allActualBodyPairsClear||!p.allProtectedPoiAndWalkReservationsClear||!p.allOriginalParcelMasksClear||p.bodies!=2595||p.colliders!=2595||p.bankGeometrySha256!=bank.GeometrySha256||p.reservationPlanSha256!=bank.PhysicalReservationPlanSha256||p.terrainSupportWitnesses<10380||p.controls!=6)throw new BuildFailedException("Actual physical/access proof does not bind complete current source geometry.");
        }
        NeonExactRoadProfiles.PrepareAcceptedBake();RequireOriginalInputs();ValidateContent(bank);RequirePreparedVisualProofs(bank);NeonMapBuildingVariants.ResetForPublishedBank();NeonMapBuildingVariants.Prepare();
    }
    public static void ValidatePhysicalMeasurementCandidate(NeonMapBuildingVariantsBank bank)
    {
        if(EditorApplication.isPlaying||!NeonMapBuildingPhysicalEnvelope.Enabled(bank))throw new InvalidOperationException("Only an explicit expanded Edit Mode candidate can be measured.");
        RequireOriginalInputs();ValidateContent(bank);RequirePreparedVisualProofs(bank);
    }
    static void ValidateContent(NeonMapBuildingVariantsBank bank)
    {
        if(bank==null||bank.Format!=2||!bank.GenerationPath.StartsWith(Art+"/Generations/",StringComparison.Ordinal)||bank.SourceProducerSha256!=ProducerHash()||bank.GeometrySha256!=BankHash(bank))throw new InvalidOperationException("Real-model producer/complete-data digest is stale.");
        foreach(var p in bank.InputProofs){string path=Path.GetFullPath(Path.Combine(bank.GenerationPath,p.RelativePath));string root=Path.GetFullPath(bank.GenerationPath)+Path.DirectorySeparatorChar;if(!path.StartsWith(root,StringComparison.OrdinalIgnoreCase)||FileHash(path)!=p.Sha256)throw new InvalidOperationException("Immutable real-model proof/source changed.");}
        foreach(var t in bank.Templates)
        {
            string prefabPath=AssetDatabase.GetAssetPath(t.Prefab);if(FileHash(bank.GenerationPath+"/Models/"+t.Id+".glb")!=t.SourceSha256||!prefabPath.StartsWith(bank.GenerationPath+"/Generated/Prefabs/",StringComparison.Ordinal)||FileHash(prefabPath)!=t.PrefabContentSha256)throw new InvalidOperationException("Immutable real source or complete prefab content changed.");
            var colliders=t.Prefab.GetComponentsInChildren<Collider>(true);if(colliders.Length!=1||!(colliders[0]is BoxCollider box)||!SameBits(box.size,t.Size)||!SameBits(box.center,t.BoundsCenter)||box.transform!=t.Prefab.transform||box.isTrigger||!box.enabled)throw new InvalidOperationException("Actual replacement must own exactly one unchanged measured BoxCollider.");
            var group=t.Prefab.GetComponent<LODGroup>();if(group==null)throw new InvalidOperationException("Genuine LODGroup missing.");if(Mathf.Abs(group.size-SourceLodSize(t.Size,t.PhysicalLodExtent))>.0001f||Vector3.Distance(group.localReferencePoint,t.BoundsCenter)>.0001f)throw new InvalidOperationException("Geometry-derived bounded LOD size/reference policy changed.");var lods=group.GetLODs();if(lods.Length!=3)throw new InvalidOperationException("Exactly three prepared source LODs are required.");
            var hashes=new string[3];var owned=new HashSet<Renderer>();for(int i=0;i<3;i++)
            {
                if(lods[i].renderers==null||lods[i].renderers.Length==0||lods[i].screenRelativeTransitionHeight!=(SourceLodThreshold(i)))throw new InvalidOperationException("Real LOD layout/threshold changed.");
                int tris=0;var mats=new HashSet<Material>();foreach(var renderer in lods[i].renderers){if(renderer==null||!owned.Add(renderer)||!renderer.transform.IsChildOf(t.Prefab.transform))throw new InvalidOperationException("Invalid real LOD renderer ownership.");var f=renderer.GetComponent<MeshFilter>();if(f==null||f.sharedMesh==null)throw new InvalidOperationException("Real LOD mesh missing.");tris+=Triangles(f.sharedMesh);foreach(var material in renderer.sharedMaterials)mats.Add(material);}
                hashes[i]=LodHash(t.Prefab.transform,lods[i].renderers);if(hashes[i]!=t.LodMeshHashes[i]||tris!=t.LodTriangles[i]||mats.Count!=t.LodMaterials[i]){DumpLod(t.Prefab.transform,lods[i].renderers,t.Id+"_"+i+"_final");throw new InvalidOperationException("Actual imported LOD vertices/UV/PBR/transform changed: "+t.Id+"/"+i+" expected="+t.LodTriangles[i]+" actual="+tris+" materials="+mats.Count+" expectedMaterials="+t.LodMaterials[i]);}
            }
            if(owned.Count!=t.Prefab.GetComponentsInChildren<Renderer>(true).Length||Hash(Encoding.UTF8.GetBytes(string.Join("|",hashes)))!=t.GeometrySha256)throw new InvalidOperationException("Untracked real renderer or changed geometry digest.");
            var e=Measure(t.Prefab.transform,lods);if(!SameBits(e.Max-e.Min,t.Size)||!SameBits((e.Min+e.Max)*.5f,t.BoundsCenter)||e.Min.y<0)throw new InvalidOperationException("Actual all-LOD container changed.");
        }
    }
    static void PublishAtomically(NeonMapBuildingVariantsBank candidate)
    {
        if(candidate.Assignments==null||candidate.Assignments.Length==0||!candidate.GeometryReviewed||string.IsNullOrEmpty(candidate.ActualMeshProofSha256))throw new InvalidOperationException("Publishing requires at least one replacement and the completed exact native actual-mesh proof.");
        RequirePreparedVisualProofs(candidate);
        Directory.CreateDirectory(Path.GetDirectoryName(Resource));var old=AssetDatabase.LoadAssetAtPath<NeonMapBuildingVariantsBank>(Resource);var backup=old==null?null:UnityEngine.Object.Instantiate(old);bool created=false;
        try
        {
            if(old==null){old=UnityEngine.Object.Instantiate(candidate);AssetDatabase.CreateAsset(old,Resource);created=true;}else{EditorUtility.CopySerialized(candidate,old);EditorUtility.SetDirty(old);}AssetDatabase.SaveAssets();ValidateContent(old);
            NeonMapBuildingVariants.ResetForPublishedBank();NeonMapBuildingVariants.Prepare();
        }
        catch
        {
            if(created)AssetDatabase.DeleteAsset(Resource);else if(backup!=null&&old!=null){EditorUtility.CopySerialized(backup,old);EditorUtility.SetDirty(old);}AssetDatabase.SaveAssets();throw;
        }
        finally{if(backup!=null)UnityEngine.Object.DestroyImmediate(backup);}
    }
    static void RequirePreparedVisualProofs(NeonMapBuildingVariantsBank bank)
    {
        var used=new HashSet<string>(StringComparer.Ordinal);foreach(var a in bank.Assignments)used.Add(a.TemplateId);
        foreach(var t in bank.Templates)
        {
            // A parked/unfitting template is never forced into the world and
            // needs no false visual approval to remain an unused candidate.
            if(!used.Contains(t.Id))continue;
            if(string.IsNullOrEmpty(t.PreparedVisualProofRelativePath)||string.IsNullOrEmpty(t.PreparedVisualProofSha256))throw new InvalidOperationException("Prepared source-vs-model PBR visual proof is missing; diagnostic candidate remains UNPUBLISHED: "+t.Id);
            string file=PinnedGenerationPath(bank,t.PreparedVisualProofRelativePath);if(FileHash(file)!=t.PreparedVisualProofSha256)throw new InvalidOperationException("Prepared PBR visual proof changed: "+t.Id);
            bool pinned=false;foreach(var p in bank.InputProofs)if(p.RelativePath==t.PreparedVisualProofRelativePath&&p.Sha256==t.PreparedVisualProofSha256)pinned=true;if(!pinned)throw new InvalidOperationException("Prepared PBR proof is not a pinned immutable generation input.");
            var proof=JsonUtility.FromJson<PreparedVisualProof>(File.ReadAllText(file));
            if(proof==null||proof.id!=t.Id||!proof.completed||!proof.pbrVisualPass||proof.originalSha256!=t.OriginalSha256||proof.modelSha256!=t.SourceSha256||string.IsNullOrEmpty(proof.sourcePngPath)||string.IsNullOrEmpty(proof.preparedPngPath))throw new InvalidOperationException("Actual ORIGINAL-vs-PREPARED PBR comparison is missing/failed/stale; no world upgrade may be published: "+t.Id);
            RequirePinnedPng(bank,proof.sourcePngSha256);RequirePinnedPng(bank,proof.preparedPngSha256);
        }
    }
    static void RequirePinnedPng(NeonMapBuildingVariantsBank bank,string expected)
    {
        if(string.IsNullOrEmpty(expected)||expected.Length!=64)throw new InvalidOperationException("Prepared PBR comparison image SHA missing.");
        foreach(var p in bank.InputProofs)if(p.Sha256==expected&&string.Equals(p.OriginalExtension,".png",StringComparison.OrdinalIgnoreCase))
        {
            string file=PinnedGenerationPath(bank,p.RelativePath);if(FileHash(file)!=expected)throw new InvalidOperationException("Prepared PBR comparison image changed.");var bytes=File.ReadAllBytes(file);if(bytes.Length<128||bytes[0]!=137||bytes[1]!=80||bytes[2]!=78||bytes[3]!=71)throw new InvalidOperationException("Actual PBR comparison PNG missing/empty.");return;
        }
        throw new InvalidOperationException("Source/prepared PBR comparison PNG is not an immutable declared inputFile.");
    }
    static string PinnedGenerationPath(NeonMapBuildingVariantsBank bank,string relative)
    {
        string file=Path.GetFullPath(Path.Combine(bank.GenerationPath,relative)),root=Path.GetFullPath(bank.GenerationPath)+Path.DirectorySeparatorChar;if(!file.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Immutable proof path leaves its generation.");return file;
    }
    static string ProducerHash()
    {
        var paths=new SortedSet<string>(StringComparer.Ordinal){"Packages/manifest.json","Packages/packages-lock.json","ProjectSettings/GraphicsSettings.asset","ProjectSettings/QualitySettings.asset"};
        // Full native source closure, including shared envelope consumers and
        // actual SAT/access producers. Never certify against an old14-file hash.
        foreach(string directory in new[]{"Assets/Scripts/OpenWorld","Assets/Editor/OpenWorld"})foreach(string path in Directory.GetFiles(directory,"*.cs",SearchOption.TopDirectoryOnly))paths.Add(path.Replace('\\','/'));
        var s=new StringBuilder();foreach(string p in paths)s.Append(p).Append('|').Append(FileHash(p)).Append('|');return Hash(Encoding.UTF8.GetBytes(s.ToString()));
    }
    static void CopyInput(string source,string relative,string expected,string role,List<NeonMapBuildingVariantsBank.InputPin> pins)
    {
        if(FileHash(source)!=expected)throw new InvalidOperationException("Pinned input changed: "+source);string target=Generation+"/"+relative;Directory.CreateDirectory(Path.GetDirectoryName(target));if(File.Exists(target))throw new InvalidOperationException("Refusing to overwrite immutable input: "+target);File.Copy(source,target);if(FileHash(target)!=expected)throw new IOException("Immutable input copy failed.");pins.Add(new NeonMapBuildingVariantsBank.InputPin{Role=role,RelativePath=relative,Sha256=expected,OriginalExtension=Path.GetExtension(source)});
    }
    static bool Declared(Model m,string file,string sha){foreach(var f in m.inputFiles)if(string.Equals(Resolve(f.path),file,StringComparison.OrdinalIgnoreCase)&&f.sha256==sha)return true;return false;}
    static string Resolve(string path){if(string.IsNullOrEmpty(path))throw new InvalidOperationException("Required source input path is missing.");return Path.GetFullPath(Path.IsPathRooted(path)?path:Path.Combine(LibraryDirectory,path));}
    static string SafeProofExtension(string path){string ext=Path.GetExtension(path).ToLowerInvariant();return ext==".png"||ext==".jpg"||ext==".jpeg"||ext==".json"||ext==".txt"||ext==".md"?ext:".sourcebin";}
    static bool Equal(int[] a,int[] b){if(a==null||b==null||a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
    static bool Positive(Vector3 p)=>Finite(p)&&p.x>0&&p.y>0&&p.z>0;
    static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
    static bool SafeId(string id){if(string.IsNullOrEmpty(id))return false;foreach(char c in id)if(!((c>='a'&&c<='z')||(c>='A'&&c<='Z')||(c>='0'&&c<='9')||c=='_'||c=='-'))return false;return true;}
    static bool Https(string value)=>Uri.TryCreate(value,UriKind.Absolute,out var uri)&&uri.Scheme=="https";
    static string AssetKey(UnityEngine.Object value){if(value==null)return "null";if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)&&!string.IsNullOrEmpty(guid))return guid+":"+id;return "UnityBuiltin:"+value.GetType().FullName+":"+value.name;}
    static string RelativeName(Transform root,Transform child){string name="";for(var p=child;p!=root;p=p.parent){if(p==null)throw new InvalidOperationException("Renderer has no template owner.");name=p.GetSiblingIndex()+":"+p.name+"/"+name;}return name;}
    static int Triangles(Mesh mesh){int n=0;for(int s=0;s<mesh.subMeshCount;s++){if(mesh.GetTopology(s)!=MeshTopology.Triangles||mesh.GetIndexCount(s)%3!=0)throw new InvalidOperationException("Actual source mesh has malformed/nontriangle topology.");n=checked(n+(int)mesh.GetIndexCount(s)/3);}return n;}
    static bool SameBits(Vector3 a,Vector3 b)=>BitConverter.SingleToInt32Bits(a.x)==BitConverter.SingleToInt32Bits(b.x)&&BitConverter.SingleToInt32Bits(a.y)==BitConverter.SingleToInt32Bits(b.y)&&BitConverter.SingleToInt32Bits(a.z)==BitConverter.SingleToInt32Bits(b.z);
    static float NextDown(float v)=>BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(v)-1);
    static float NextUp(float v)=>v==0?float.Epsilon:BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(v)+(v>0?1:-1));
    static string Argument(string key){var args=Environment.GetCommandLineArgs();for(int i=0;i+1<args.Length;i++)if(args[i]==key)return args[i+1];return null;}
    static void Write(BinaryWriter w,Vector2 p){w.Write(p.x);w.Write(p.y);}static void Write(BinaryWriter w,Vector3 p){w.Write(p.x);w.Write(p.y);w.Write(p.z);}static void Write(BinaryWriter w,Vector4 p){w.Write(p.x);w.Write(p.y);w.Write(p.z);w.Write(p.w);}
    static string FileHash(string p){if(!File.Exists(p))throw new FileNotFoundException("Pinned input is missing",p);using(var s=File.OpenRead(p))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();}
    static string Hash(byte[] bytes){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
    static BakeReport ReadReport()=>JsonUtility.FromJson<BakeReport>(File.ReadAllText(Reports+"/Real-Models-Candidate.json"));
    static void SaveReport(BakeReport report)=>File.WriteAllText(Reports+"/Real-Models-Candidate.json",JsonUtility.ToJson(report,true));
}
public sealed class NeonMapBuildingVariantsBuildGuard:IPreprocessBuildWithReport
{
    public int callbackOrder=>-600;
    public void OnPreprocessBuild(BuildReport report)
    {
        if (NeonReferenceWorldRevision.Enabled)
        {
            NeonReferenceModernPaletteBake.ValidatePublishedForBuild();
            NeonMapBuildingVariants.Prepare();
        }
        else
            NeonMapBuildingVariantsBake.ValidatePublished();
    }
}
#endif
