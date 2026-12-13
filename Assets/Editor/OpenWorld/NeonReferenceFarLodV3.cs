#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Explicit candidate producer. Never writes a Resources asset or an original
// source prefab/material/mesh. Candidate publication and pixel review are separate.
public static class NeonReferenceFarLodV3
{
    const string Source="Assets/Art/NeonMapBuildingVariants/RealisticFormat2/Generations/f5b888f62aeacb1cd5fb/Generated/Candidate.asset";
    const string SourceSha="f2b84fbdd025c5937acb77737396594d3c3f4d910ebdfa893efb14bf2867cbdb";
    const string ParentBank="Assets/Resources/NeonReferenceWorld/ModernBuildings.asset";
    const string Allowed="Assets/Art/NeonReferenceWorld/FarLodV3/Candidates/";
    public const string CurrentEquivalencePolicy="reference-far-current-source-equivalence-v1";
    public const string CurrentFarDistancePolicy="root-far-distance-size6-clamp150-250-transition025-08-v1";
    const string LegacyFarDistancePolicy="source-size12-clamp300-450-transition025-08-v3";
    static readonly string[] Families={"compact_modern_villa","mini_office_glass","modern_apartment_realproject","modern_house","residential_highrise_17floor","small_modern_house","small_warehouse_office"};
    [Serializable] public sealed class Pin {public string path,sha256;}
    [Serializable] public sealed class Proof
    {
        public string currentSourceEquivalenceEvidencePath,currentSourceEquivalenceEvidenceSha256;
        public string farDistancePolicy;public float refFarDistanceMetres;
        public string id,sourcePrefab,candidatePrefab,sourceGeometrySha256,candidateGeometrySha256,error;public string representationMode="derived-source-envelope",silhouetteBaseline="actual original source LOD0",failedProxyReportPath,failedProxyReportSha256;public bool exactSourceLod2RendererEquivalence,failedProxyRemainsFailed;
        public int[] originalTriangles,resultTriangles;public string[] originalLodHashes,resultLodHashes;
        public float[] silhouetteIoU;public NeonReferenceFacadeEnvelopeV3.Review envelope;public PerformanceBudget performanceBudget;
        public Vector3 physicalSize,physicalCenter;public float groupSize,farTransition,referenceFov=60,desiredFarStartMetresAtReference,farStartMetresAtLodBias1,observedQualityLodBias,farStartMetresAtObservedLodBiasReferenceFov;
        public bool completed,geometryPassed,originalThreeLodsSameReferencesAndStates,originalColliderPreserved;
        public bool originalLodGroupSettingsBeforeSave,originalLodGroupSettingsAfterSave;public float savedGroupSize;
        public bool actualPixelAppearanceReviewed=false,worldPhysicalApproval=false,fpsMeasured=false;
        public string approximation="Fourth LOD only: six512px orthographic source-material views, GPU-decoded source maps capped1024px; source basecolor/metal/roughness/occlusion and alpha compositing. Fine normal detail/view-dependent glass are approximate. Original three LOD meshes/PBR stay exact. Needs actual rendered views and driving/FPS review.";
    }
    [Serializable] public sealed class Report
    {
        public string farDistancePolicy;public float refFarDistanceSizeMultiplier,refFarDistanceMinimumMetres,refFarDistanceMaximumMetres;
        public int format=3;public string provenancePolicy;public string utc,sourceSha256,parentBankSha256,candidatePath,candidateBankSha256,error;
        public bool completed,nativeGeometryPassed,sourceDependenciesUnchanged,resourcePublished=false,pixelsReviewed=false,worldPhysicalApproval=false,fpsMeasured=false;
        public List<Proof> models=new List<Proof>();public List<Pin> sourcePins=new List<Pin>();
    }
    // New Root-authorized optimization candidate policy, not a geometry,
    // physics, appearance or measured-FPS approval. Native04 remains FAILED.
    [Serializable] public sealed class PerformanceBudget
    {
        public string policy="root-far-performance-20261115-v1",baselineReportSha256="8110c2444684ea43e5be9cbdbd85e389279c8a994ce17eadb509c8364b382318",family;
        public int referenceOriginalLod2,actualOriginalLod2,actualFarTriangles,absoluteFarCeiling,effectiveFarCeiling;
        public double maximumFarFraction,minimumReductionFraction,actualFarFraction,actualReductionFraction;
        public bool baselineMatches,passed,geometryOrPhysicsApproval=false,appearanceApproval=false,fpsMeasured=false;
    }
    public static PerformanceBudget EvaluatePerformanceBudget(string id,int originalLod2,int far)
    {
        int baseline,ceiling,numerator;
        switch(id)
        {
            case "compact_modern_villa":baseline=7000;ceiling=5600;numerator=8;break;
            case "mini_office_glass":baseline=54289;ceiling=2048;numerator=2;break;
            case "modern_apartment_realproject":baseline=104091;ceiling=8500;numerator=2;break;
            case "modern_house":baseline=29257;ceiling=3000;numerator=2;break;
            case "residential_highrise_17floor":baseline=29738;ceiling=4500;numerator=2;break;
            case "small_modern_house":baseline=24767;ceiling=1024;numerator=2;break;
            case "small_warehouse_office":baseline=23012;ceiling=2400;numerator=2;break;
            default:throw new InvalidOperationException("Explicit source-family performance policy missing: "+id);
        }
        var p=new PerformanceBudget{family=id,referenceOriginalLod2=baseline,actualOriginalLod2=originalLod2,actualFarTriangles=far,absoluteFarCeiling=ceiling,maximumFarFraction=numerator/10.0,minimumReductionFraction=1-numerator/10.0,baselineMatches=originalLod2==baseline};
        p.effectiveFarCeiling=Math.Min(ceiling,originalLod2>0?(int)((long)originalLod2*numerator/10):0);p.actualFarFraction=originalLod2>0?far/(double)originalLod2:double.NaN;p.actualReductionFraction=1-p.actualFarFraction;p.passed=p.baselineMatches&&far>0&&far<=p.effectiveFarCeiling;return p;
    }
    public sealed class Result {public GameObject Prefab;public int[] Triangles;public string[] MeshHashes;public string GeometrySha256;public Proof Review;}
    public static void Run(){try{BakeCandidates();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void RunCurrent(){try{BakeCurrentCandidates();if(Application.isBatchMode)EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}}
    public static void BakeCandidates()=>BakeCandidatesCore(false);
    public static void BakeCurrentCandidates()=>BakeCandidatesCore(true);
    static void BakeCandidatesCore(bool currentEpoch)
    {
        if(Application.isPlaying||!NeonReferenceWorldRevision.Enabled||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)throw new InvalidOperationException("Explicit graphics-enabled reference-world EditMode candidate bake required");
        if(Hash(Source)!=SourceSha)throw new InvalidOperationException("Frozen source candidate differs");
        string output=Argument("-neon-reference-far-candidate");RequireNewOutput(output);
        string reportPath=Argument("-neon-reference-far-report");if(string.IsNullOrEmpty(reportPath)||!Path.GetFullPath(reportPath).StartsWith(Path.GetFullPath("Projektmaterial/WorldReference20261115").TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||File.Exists(reportPath))throw new InvalidOperationException("Fresh WorldReference20261115 report required");
        var source=AssetDatabase.LoadAssetAtPath<NeonMapBuildingVariantsBank>(Source);var parent=AssetDatabase.LoadAssetAtPath<NeonMapExternalBuildingBank>(ParentBank);
        if(source==null||source.Templates==null||parent==null||parent.Format!=3||parent.Entries.Length!=7)throw new InvalidOperationException("Native original source templates and seven-family direct palette required");
        if(currentEpoch&&(!string.IsNullOrEmpty(Argument("-neon-reference-failed-proxy-report"))||!string.IsNullOrEmpty(Argument("-neon-reference-failed-proxy-report-sha"))))throw new InvalidOperationException("Current-source epoch never consumes or claims a historical failed-proxy report");
        var report=new Report{farDistancePolicy=currentEpoch?CurrentFarDistancePolicy:LegacyFarDistancePolicy,refFarDistanceSizeMultiplier=currentEpoch?6f:12f,refFarDistanceMinimumMetres=currentEpoch?150f:300f,refFarDistanceMaximumMetres=currentEpoch?250f:450f,format=currentEpoch?4:3,provenancePolicy=currentEpoch?CurrentEquivalencePolicy:null,utc=DateTime.UtcNow.ToString("o"),sourceSha256=SourceSha,parentBankSha256=Hash(ParentBank),candidatePath=output};var pins=new SortedDictionary<string,string>(StringComparer.Ordinal);
        void Pin(string path){path=path.Replace('\\','/');if(!File.Exists(path))throw new FileNotFoundException("Actual source dependency missing",path);pins[path]=Hash(path);if(File.Exists(path+".meta"))pins[path+".meta"]=Hash(path+".meta");}
        Pin(Source);Pin(ParentBank);if(!currentEpoch){string failedProxy=Argument("-neon-reference-failed-proxy-report");NeonReferenceFarGallery.RequireHash(failedProxy,Argument("-neon-reference-failed-proxy-report-sha"));Pin(failedProxy);}foreach(string path in new[]{"Assets/Editor/OpenWorld/NeonReferenceFarLodV3.cs","Assets/Editor/OpenWorld/NeonReferenceFacadeEnvelopeV3.cs","Assets/Editor/OpenWorld/NeonMapExternalLodCandidateReview.cs","Assets/Editor/OpenWorld/NeonMapExternalPlanarLod.cs"})Pin(path);
        Pin("Assets/Editor/OpenWorld/NeonMapBuildingVariantsBake.cs");
        foreach(string id in Families){var t=Array.Find(source.Templates,q=>q.Id==id);if(t==null||t.Prefab==null)throw new InvalidOperationException("Native source missing: "+id);if(Hash(AssetDatabase.GetAssetPath(t.Prefab))!=t.PrefabContentSha256||Hash(source.GenerationPath+"/Models/"+id+".glb")!=t.SourceSha256)throw new InvalidOperationException("Original native prefab/GLB source pin changed: "+id);foreach(string dep in AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(t.Prefab),true))if(File.Exists(dep))Pin(dep);}
        foreach(var pair in pins)report.sourcePins.Add(new Pin{path=pair.Key,sha256=pair.Value});
        Directory.CreateDirectory(output);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);Directory.CreateDirectory(Path.GetDirectoryName(reportPath));var entries=new List<NeonMapExternalBuildingBank.Entry>();bool all=true;
        try
        {
            foreach(string id in Families)
            {
                var t=Array.Find(source.Templates,q=>q.Id==id);Proof row=null;
                try
                {
                    var result=BuildCore(t,output+"/"+id,currentEpoch);row=result.Review;
                    var old=Array.Find(parent.Entries,q=>q.Id==id);if(old==null||old.SourceSha256!=t.SourceSha256||old.OriginalSha256!=t.OriginalSha256)throw new InvalidOperationException("Direct palette original identity differs");
                    entries.Add(new NeonMapExternalBuildingBank.Entry{Id=id,Prefab=result.Prefab,Size=t.Size,BoundsCenter=t.BoundsCenter,Front=t.Front,SourceSha256=t.SourceSha256,OriginalSha256=t.OriginalSha256,GeometrySha256=result.GeometrySha256,License=old.License,LicenseURL=old.LicenseURL,SourceUrl=old.SourceUrl,Profiles=(string[])old.Profiles.Clone(),MaxInstances=old.MaxInstances,MinimumSameTypeDistance=old.MinimumSameTypeDistance,LodTriangles=result.Triangles,LodMeshHashes=result.MeshHashes,MaterialCount=old.MaterialCount+((result.Review.representationMode=="exact-source-lod2"||result.Review.representationMode=="exact-source-lod2-current-epoch")?0:1)});
                }
                catch(Exception e){all=false;string failure=output+"/"+id+"/Candidate-Proof.FAILED.json";if(row==null)row=File.Exists(failure)?JsonUtility.FromJson<Proof>(File.ReadAllText(failure)):new Proof{id=id};row.error=e.ToString();Debug.LogException(e);}
                report.models.Add(row);File.WriteAllText(reportPath,JsonUtility.ToJson(report,true),new UTF8Encoding(false));
            }
            foreach(var p in report.sourcePins)if(Hash(p.path)!=p.sha256)throw new InvalidOperationException("Immutable source changed: "+p.path);report.sourceDependenciesUnchanged=true;report.completed=true;report.nativeGeometryPassed=all&&entries.Count==7;
            if(!report.nativeGeometryPassed)throw new InvalidOperationException("One or more actual far-envelope candidate controls failed; preserve report, do not publish a palette");
            ValidateReportPolicy(report);
            var bank=ScriptableObject.CreateInstance<NeonMapExternalBuildingBank>();bank.Format=3;bank.Entries=entries.ToArray();var digest=new StringBuilder(currentEpoch?"reference-far-current-source-equivalence-candidate-v1":"reference-far-lod-v3-candidate");foreach(var p in report.sourcePins)digest.Append('|').Append(p.path).Append('|').Append(p.sha256);foreach(var e in entries)digest.Append('|').Append(e.Id).Append('|').Append(e.GeometrySha256);bank.SourceManifestHash=Digest(digest.ToString());bank.BakeHash=Digest("four-lod-source-candidate|"+bank.SourceManifestHash);AssetDatabase.CreateAsset(bank,output+"/Candidate.asset");AssetDatabase.SaveAssets();report.candidateBankSha256=Hash(output+"/Candidate.asset");
        }
        catch(Exception e){report.error=e.ToString();throw;}
        finally
        {
            bool unchanged=true;foreach(var pin in report.sourcePins)if(!File.Exists(pin.path)||Hash(pin.path)!=pin.sha256)unchanged=false;report.sourceDependenciesUnchanged=unchanged;
            if(!unchanged){report.nativeGeometryPassed=false;report.error=(report.error??"")+"\nImmutable source dependency changed during candidate bake";}
            File.WriteAllText(reportPath,JsonUtility.ToJson(report,true),new UTF8Encoding(false));if(!unchanged)throw new InvalidOperationException("Far candidate source protection failed; report retained");
        }
    }
    public static Result Build(NeonMapBuildingVariantsBank.Template source,string output)=>BuildCore(source,output,false);
    static Result BuildCore(NeonMapBuildingVariantsBank.Template source,string output,bool currentEpoch)
    {
        if(source==null||source.Prefab==null||source.LodTriangles.Length!=3||source.LodMeshHashes.Length!=3)throw new InvalidOperationException("Exactly three original native LODs required");
        RequireNewOutput(output);var original=source.Prefab.GetComponent<LODGroup>();if(original==null||original.GetLODs().Length!=3)throw new InvalidOperationException("Native three-LOD source required");
        var originalLods=original.GetLODs();var row=new Proof{farDistancePolicy=currentEpoch?CurrentFarDistancePolicy:LegacyFarDistancePolicy,id=source.Id,sourcePrefab=AssetDatabase.GetAssetPath(source.Prefab),sourceGeometrySha256=source.GeometrySha256,originalTriangles=(int[])source.LodTriangles.Clone(),originalLodHashes=(string[])source.LodMeshHashes.Clone(),physicalSize=source.Size,physicalCenter=source.BoundsCenter,groupSize=original.size};
        // Reuse the original immutable source's complete canonical streams/PBR
        // hash as a read-only identity check, never its placement/world approval.
        var canonical=typeof(NeonMapBuildingVariantsBake).GetMethod("LodHash",BindingFlags.Static|BindingFlags.NonPublic);if(canonical==null)throw new InvalidOperationException("Original canonical source LOD reader missing");
        for(int i=0;i<3;i++){string actual=(string)canonical.Invoke(null,new object[]{source.Prefab.transform,originalLods[i].renderers});if(actual!=source.LodMeshHashes[i])throw new InvalidOperationException("Actual full original mesh/PBR source LOD differs: "+source.Id+"/"+i);}
        if(source.Id=="modern_house")return BuildExactModernHouse(source,output,row,canonical,currentEpoch);
        Mesh flattened=null;NeonReferenceFacadeEnvelopeV3.Result envelope=null;GameObject root=null;
        try
        {
            flattened=Flatten(source.Prefab.transform,originalLods[0].renderers,out Material[] materials);envelope=NeonReferenceFacadeEnvelopeV3.Build(flattened,materials);row.envelope=envelope.Evidence;
            row.performanceBudget=EvaluatePerformanceBudget(source.Id,source.LodTriangles[2],row.envelope.resultTriangles);if(!row.envelope.closed||!row.performanceBudget.passed)throw new InvalidOperationException("Far candidate closed/per-family optimization policy failed: "+JsonUtility.ToJson(row.performanceBudget)+" "+JsonUtility.ToJson(row.envelope));
            row.silhouetteIoU=NeonMapExternalLodCandidateReview.CompareSilhouette(flattened,envelope.Mesh);foreach(float value in row.silhouetteIoU)if(!float.IsFinite(value)||value<.97f)throw new InvalidOperationException("Actual source silhouette difference exceeds candidate policy: "+value);
            var physical=new Bounds(source.BoundsCenter,source.Size);foreach(var p in envelope.Mesh.vertices)if(Vector3.Distance(p,physical.ClosestPoint(p))>.0001f)throw new InvalidOperationException("Far geometry escapes original complete physical source envelope");
            Directory.CreateDirectory(output);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var far=envelope.Mesh;AssetDatabase.CreateAsset(far,output+"/FarEnvelope.asset");envelope.Mesh=null;var material=StoreMaterial(output,envelope);
            root=(GameObject)PrefabUtility.InstantiatePrefab(source.Prefab);if(PrefabUtility.IsPartOfPrefabInstance(root))PrefabUtility.UnpackPrefabInstance(root,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
            root.name=source.Id+" source3plusFacadeFarV3";var group=root.GetComponent<LODGroup>();var lods=group.GetLODs();
            row.desiredFarStartMetresAtReference=Mathf.Clamp(Mathf.Max(source.Size.x,Mathf.Max(source.Size.y,source.Size.z))*(currentEpoch?6f:12f),currentEpoch?150f:300f,currentEpoch?250f:450f);row.refFarDistanceMetres=row.desiredFarStartMetresAtReference;row.farTransition=Mathf.Clamp(group.size/(2*Mathf.Tan(30*Mathf.Deg2Rad)*row.desiredFarStartMetresAtReference),.025f,.08f);
            row.farStartMetresAtLodBias1=group.size/(2*Mathf.Tan(30*Mathf.Deg2Rad)*row.farTransition);row.observedQualityLodBias=QualitySettings.lodBias;row.farStartMetresAtObservedLodBiasReferenceFov=row.farStartMetresAtLodBias1*row.observedQualityLodBias;
            var child=new GameObject("Source facade envelope LOD3");child.transform.SetParent(root.transform,false);child.AddComponent<MeshFilter>().sharedMesh=far;var renderer=child.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.On;renderer.receiveShadows=true;
            var four=new[]{lods[0],lods[1],new LOD(row.farTransition,lods[2].renderers),new LOD(lods[2].screenRelativeTransitionHeight,new Renderer[]{renderer})};group.SetLODs(four);RestoreOriginalGroupSettings(original,group);AssertOriginalGroupAndSchedule(original,group,four,"before derived prefab save");row.originalLodGroupSettingsBeforeSave=true;
            // Original localReferencePoint/size/fade state and root collider stay exact.
            for(int i=0;i<3;i++)AssertSame(source.Prefab.transform,originalLods[i].renderers,root.transform,four[i].renderers);row.originalThreeLodsSameReferencesAndStates=true;
            var before=source.Prefab.GetComponentsInChildren<Collider>(true);var after=root.GetComponentsInChildren<Collider>(true);if(before.Length!=1||after.Length!=1||!(before[0]is BoxCollider a)||!(after[0]is BoxCollider b)||a.center!=b.center||a.size!=b.size||a.enabled!=b.enabled||a.isTrigger!=b.isTrigger)throw new InvalidOperationException("Original solid collision changed");row.originalColliderPreserved=true;
            var prefab=PrefabUtility.SaveAsPrefabAsset(root,output+"/Building.prefab");var savedGroup=prefab.GetComponent<LODGroup>();AssertOriginalGroupAndSchedule(original,savedGroup,four,"after derived prefab save");var saved=savedGroup.GetLODs();if(saved.Length!=4)throw new InvalidOperationException("Four actual serialized LODs missing");for(int i=0;i<3;i++)AssertSame(source.Prefab.transform,originalLods[i].renderers,prefab.transform,saved[i].renderers);
            row.resultTriangles=new[]{source.LodTriangles[0],source.LodTriangles[1],source.LodTriangles[2],row.envelope.resultTriangles};var hashes=new[]{source.LodMeshHashes[0],source.LodMeshHashes[1],source.LodMeshHashes[2],MeshHash(far)};row.resultLodHashes=hashes;row.candidatePrefab=AssetDatabase.GetAssetPath(prefab);AssetDatabase.SaveAssets();AssetDatabase.ImportAsset(row.candidatePrefab,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);prefab=AssetDatabase.LoadAssetAtPath<GameObject>(row.candidatePrefab);var persistedGroup=prefab.GetComponent<LODGroup>();AssertOriginalGroupAndSchedule(original,persistedGroup,four,"after final serialized derived prefab import");row.originalLodGroupSettingsAfterSave=true;row.savedGroupSize=persistedGroup.size;row.candidateGeometrySha256=Digest(source.GeometrySha256+"|"+string.Join("|",hashes)+"|"+Hash(row.candidatePrefab)+"|"+Hash(output+"/FacadeAlbedo.png")+"|"+Hash(output+"/FacadeMask.png"));row.completed=row.geometryPassed=true;
            File.WriteAllText(output+"/Candidate-Proof.json",JsonUtility.ToJson(row,true),new UTF8Encoding(false));return new Result{Prefab=prefab,Triangles=row.resultTriangles,MeshHashes=hashes,GeometrySha256=row.candidateGeometrySha256,Review=row};
        }
        catch(Exception e){row.error=e.ToString();Directory.CreateDirectory(output);File.WriteAllText(output+"/Candidate-Proof.FAILED.json",JsonUtility.ToJson(row,true),new UTF8Encoding(false));throw;}
        finally{if(flattened!=null)UnityEngine.Object.DestroyImmediate(flattened);if(envelope?.Mesh!=null)UnityEngine.Object.DestroyImmediate(envelope.Mesh);if(root!=null)UnityEngine.Object.DestroyImmediate(root);}
    }
    static Result BuildExactModernHouse(NeonMapBuildingVariantsBank.Template source,string output,Proof row,MethodInfo canonical,bool currentEpoch)
    {
        if(source.Id!="modern_house"||source.LodTriangles[2]!=29257)throw new InvalidOperationException("Exact fourth source fallback is authorized only for actual modern_house LOD2/29257");
        string failed=null,failedSha=null;
        if(!currentEpoch)
        {
            failed=Argument("-neon-reference-failed-proxy-report");failedSha=Argument("-neon-reference-failed-proxy-report-sha");NeonReferenceFarGallery.RequireHash(failed,failedSha);var attempt=JsonUtility.FromJson<Report>(File.ReadAllText(failed));var rejected=attempt?.models?.Find(p=>p.id==source.Id);
            if(attempt==null||!attempt.completed||!attempt.sourceDependenciesUnchanged||rejected==null||rejected.geometryPassed||rejected.completed||rejected.silhouetteIoU==null||rejected.silhouetteIoU.Length!=12||string.IsNullOrEmpty(rejected.error)||!rejected.error.Contains("silhouette"))throw new InvalidOperationException("Actual completed failed modern_house proxy silhouette attempt required");bool realFail=false;foreach(float value in rejected.silhouetteIoU)if(value<.97f)realFail=true;if(!realFail)throw new InvalidOperationException("Failed proxy source silhouette evidence is vacuous");
        }
        row.representationMode=currentEpoch?"exact-source-lod2-current-epoch":"exact-source-lod2";row.silhouetteBaseline="actual original source LOD2";row.failedProxyReportPath=failed;row.failedProxyReportSha256=failedSha;row.failedProxyRemainsFailed=!currentEpoch;GameObject root=null;Mesh before=null,after=null;
        try
        {
            root=(GameObject)PrefabUtility.InstantiatePrefab(source.Prefab);if(PrefabUtility.IsPartOfPrefabInstance(root))PrefabUtility.UnpackPrefabInstance(root,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);root.name=source.Id+" original3plusExactSourceLod2Far";var group=root.GetComponent<LODGroup>();var three=group.GetLODs();var originals=three[2].renderers;
            var selected=new HashSet<Renderer>(originals);var copyRoots=new List<Transform>();
            foreach(var r in originals)
            {
                var at=r.transform;while(at.parent!=null&&at.parent!=root.transform)
                {
                    var parent=at.parent;if(parent.GetComponentsInChildren<Collider>(true).Length!=0||parent.GetComponentsInChildren<LODGroup>(true).Length!=0)break;bool onlySelected=true;foreach(var rr in parent.GetComponentsInChildren<Renderer>(true))if(!selected.Contains(rr))onlySelected=false;if(!onlySelected)break;at=parent;
                }
                bool covered=false;foreach(var prior in copyRoots)if(at==prior||at.IsChildOf(prior))covered=true;if(!covered){copyRoots.RemoveAll(prior=>prior.IsChildOf(at));copyRoots.Add(at);}
            }
            var wrapper=new GameObject("Exact original LOD2 fourth representation");wrapper.transform.SetParent(root.transform,false);var ancestors=new Dictionary<Transform,Transform>{{root.transform,wrapper.transform}};var mapped=new Dictionary<Renderer,Renderer>();
            Transform ParentCopy(Transform original)
            {
                if(ancestors.TryGetValue(original,out var existing))return existing;var parent=ParentCopy(original.parent);var copy=new GameObject(original.name);copy.transform.SetParent(parent,false);copy.transform.localPosition=original.localPosition;copy.transform.localRotation=original.localRotation;copy.transform.localScale=original.localScale;copy.layer=original.gameObject.layer;copy.SetActive(original.gameObject.activeSelf);ancestors.Add(original,copy.transform);return copy.transform;
            }
            foreach(var sourceRoot in copyRoots)
            {
                if(sourceRoot.GetComponentsInChildren<Collider>(true).Length!=0||sourceRoot.GetComponentsInChildren<LODGroup>(true).Length!=0)throw new InvalidOperationException("Fallback may copy only source renderer hierarchy, never collision/LOD groups");var clone=UnityEngine.Object.Instantiate(sourceRoot.gameObject,ParentCopy(sourceRoot.parent),false);var a=sourceRoot.GetComponentsInChildren<Renderer>(true);var b=clone.GetComponentsInChildren<Renderer>(true);if(a.Length!=b.Length)throw new InvalidOperationException("Exact fallback copied renderer cardinality differs");for(int i=0;i<a.Length;i++){if(!selected.Contains(a[i])||!(a[i]is MeshRenderer)||!(b[i]is MeshRenderer)||!mapped.TryAdd(a[i],b[i]))throw new InvalidOperationException("Unselected/duplicate renderer in exact fallback");}
            }
            var copies=new Renderer[originals.Length];for(int i=0;i<copies.Length;i++)if(!mapped.TryGetValue(originals[i],out copies[i]))throw new InvalidOperationException("Original LOD2 renderer omitted");AssertSame(root.transform,originals,root.transform,copies);row.exactSourceLod2RendererEquivalence=true;
            before=Flatten(root.transform,originals,out _);after=Flatten(root.transform,copies,out _);row.silhouetteIoU=NeonMapExternalLodCandidateReview.CompareSilhouette(before,after);foreach(float value in row.silhouetteIoU)if(value!=1f)throw new InvalidOperationException("Actual exact sourceLOD2/fallback silhouette comparison must equal1");
            row.desiredFarStartMetresAtReference=Mathf.Clamp(Mathf.Max(source.Size.x,Mathf.Max(source.Size.y,source.Size.z))*(currentEpoch?6f:12f),currentEpoch?150f:300f,currentEpoch?250f:450f);row.refFarDistanceMetres=row.desiredFarStartMetresAtReference;row.farTransition=Mathf.Clamp(group.size/(2*Mathf.Tan(30*Mathf.Deg2Rad)*row.desiredFarStartMetresAtReference),.025f,.08f);row.farStartMetresAtLodBias1=group.size/(2*Mathf.Tan(30*Mathf.Deg2Rad)*row.farTransition);row.observedQualityLodBias=QualitySettings.lodBias;row.farStartMetresAtObservedLodBiasReferenceFov=row.farStartMetresAtLodBias1*row.observedQualityLodBias;
            var four=new[]{three[0],three[1],new LOD(row.farTransition,originals),new LOD(three[2].screenRelativeTransitionHeight,copies)};group.SetLODs(four);var sourceGroup=source.Prefab.GetComponent<LODGroup>();RestoreOriginalGroupSettings(sourceGroup,group);AssertOriginalGroupAndSchedule(sourceGroup,group,four,"before exact prefab save");row.originalLodGroupSettingsBeforeSave=true;var sourceThree=sourceGroup.GetLODs();for(int i=0;i<3;i++)AssertSame(source.Prefab.transform,sourceThree[i].renderers,root.transform,four[i].renderers);row.originalThreeLodsSameReferencesAndStates=true;var colliders=root.GetComponentsInChildren<Collider>(true);if(colliders.Length!=1||!(colliders[0]is BoxCollider box)||box.center!=source.BoundsCenter||box.size!=source.Size||box.isTrigger||!box.enabled)throw new InvalidOperationException("Exact fallback changed original root collider");row.originalColliderPreserved=true;
            Directory.CreateDirectory(output);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);var prefab=PrefabUtility.SaveAsPrefabAsset(root,output+"/Building.prefab");var savedGroup=prefab.GetComponent<LODGroup>();AssertOriginalGroupAndSchedule(sourceGroup,savedGroup,four,"after exact prefab save");var lods=savedGroup.GetLODs();AssertSame(prefab.transform,lods[2].renderers,prefab.transform,lods[3].renderers);for(int i=0;i<3;i++)AssertSame(source.Prefab.transform,sourceThree[i].renderers,prefab.transform,lods[i].renderers);
            var hashes=new[]{source.LodMeshHashes[0],source.LodMeshHashes[1],source.LodMeshHashes[2],(string)canonical.Invoke(null,new object[]{prefab.transform,lods[3].renderers})};var counts=new[]{source.LodTriangles[0],source.LodTriangles[1],source.LodTriangles[2],source.LodTriangles[2]};row.resultLodHashes=hashes;row.resultTriangles=counts;row.performanceBudget=EvaluatePerformanceBudget(source.Id,counts[2],counts[3]);if(row.performanceBudget.actualReductionFraction!=0||row.performanceBudget.passed)throw new InvalidOperationException("Exact source fallback must declare zero reduction and no optimization-budget pass");row.candidatePrefab=AssetDatabase.GetAssetPath(prefab);AssetDatabase.SaveAssets();AssetDatabase.ImportAsset(row.candidatePrefab,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);prefab=AssetDatabase.LoadAssetAtPath<GameObject>(row.candidatePrefab);var persistedGroup=prefab.GetComponent<LODGroup>();AssertOriginalGroupAndSchedule(sourceGroup,persistedGroup,four,"after final serialized exact prefab import");row.originalLodGroupSettingsAfterSave=true;row.savedGroupSize=persistedGroup.size;row.candidateGeometrySha256=currentEpoch?Digest("current-source-equivalent-modern-house-fourth-v1|"+SourceSha+"|"+Hash(row.sourcePrefab)+"|"+source.GeometrySha256+"|"+hashes[3]+"|"+Hash(row.candidatePrefab)):Digest("exact-modern-house-lod2-fourth-v1|"+source.GeometrySha256+"|"+hashes[3]+"|"+Hash(row.candidatePrefab)+"|"+failedSha);row.approximation=currentEpoch?"Fresh native exact original LOD2 renderer/mesh/material/matrix/state equivalence and silhouette1.0. Zero triangle reduction; no derived-proxy/closedness or historical failed-attempt claim.":"Exact copies of original LOD2 renderer hierarchy/mesh/material/matrix/states; no new facade atlas, no reduction or derived-proxy/closedness claim. Actual sourceLOD2-to-fallback silhouette1.0; failed proxy stays failed.";row.completed=row.geometryPassed=true;
            if(currentEpoch)WriteCurrentEquivalence(source,output,row);
            File.WriteAllText(output+"/Candidate-Proof.json",JsonUtility.ToJson(row,true),new UTF8Encoding(false));return new Result{Prefab=prefab,Triangles=counts,MeshHashes=hashes,GeometrySha256=row.candidateGeometrySha256,Review=row};
        }
        catch(Exception e){row.error=e.ToString();Directory.CreateDirectory(output);File.WriteAllText(output+"/Candidate-Proof.FAILED.json",JsonUtility.ToJson(row,true),new UTF8Encoding(false));throw;}
        finally{if(root!=null)UnityEngine.Object.DestroyImmediate(root);if(before!=null)UnityEngine.Object.DestroyImmediate(before);if(after!=null)UnityEngine.Object.DestroyImmediate(after);}
    }
    [Serializable] public sealed class CurrentEquivalenceEvidence
    {
        public int format=1;public string utc,policy,sourceId,sourceCandidatePath,sourceCandidateSha256,parentBankSha256,sourcePrefabPath,sourcePrefabSha256,candidatePrefabPath,candidatePrefabSha256,sourceGeometrySha256,candidateGeometrySha256;
        public string[] originalLodHashes,resultLodHashes;public int originalLod2Triangles,fourthTriangles;public float[] silhouetteIoU;
        public bool freshNativeSourceEquivalenceMeasured,originalThreeMeshMaterialUvStatePreserved,originalColliderPreserved,exactSourceLod2RendererEquivalence,historicalFailedProxyEvidenceUsed=false,optimizationBudgetPassed=false;
        public double actualReductionFraction;
        public string scope="Current exact original LOD2 fourth representation only. Native mesh/material/matrix/renderer-state equality and12silhouette comparisons are measured in this new epoch. Zero triangle reduction. No old failed-proxy report, derived proxy, world, pixel, Windows or FPS approval.";
    }
    static void WriteCurrentEquivalence(NeonMapBuildingVariantsBank.Template source,string output,Proof row)
    {
        NeonReferenceFarGallery.RequireHash(Source,SourceSha);
        if(Hash(row.sourcePrefab)!=source.PrefabContentSha256)throw new InvalidOperationException("Actual immutable source prefab differs before current-equivalence evidence");
        string evidencePath=output+"/Current-Source-LOD2-Equivalence.json";if(File.Exists(evidencePath))throw new InvalidOperationException("Fresh current-equivalence evidence required");
        var evidence=new CurrentEquivalenceEvidence{utc=DateTime.UtcNow.ToString("o"),policy=CurrentEquivalencePolicy,sourceId=source.Id,sourceCandidatePath=Source,sourceCandidateSha256=SourceSha,parentBankSha256=Hash(ParentBank),sourcePrefabPath=row.sourcePrefab,sourcePrefabSha256=Hash(row.sourcePrefab),candidatePrefabPath=row.candidatePrefab,candidatePrefabSha256=Hash(row.candidatePrefab),sourceGeometrySha256=source.GeometrySha256,candidateGeometrySha256=row.candidateGeometrySha256,originalLodHashes=(string[])row.originalLodHashes.Clone(),resultLodHashes=(string[])row.resultLodHashes.Clone(),originalLod2Triangles=source.LodTriangles[2],fourthTriangles=row.resultTriangles[3],silhouetteIoU=(float[])row.silhouetteIoU.Clone(),freshNativeSourceEquivalenceMeasured=true,originalThreeMeshMaterialUvStatePreserved=row.originalThreeLodsSameReferencesAndStates,originalColliderPreserved=row.originalColliderPreserved,exactSourceLod2RendererEquivalence=row.exactSourceLod2RendererEquivalence,actualReductionFraction=row.performanceBudget.actualReductionFraction,optimizationBudgetPassed=row.performanceBudget.passed};
        File.WriteAllText(evidencePath,JsonUtility.ToJson(evidence,true),new UTF8Encoding(false));row.currentSourceEquivalenceEvidencePath=evidencePath;row.currentSourceEquivalenceEvidenceSha256=Hash(evidencePath);ValidateCurrentEquivalenceProof(row);
    }
    public static void ValidateReportPolicy(Report report)
    {
        if(report==null)throw new InvalidOperationException("Actual far candidate report required");
        if(report.format==3)
        {
            if(!string.IsNullOrEmpty(report.provenancePolicy))throw new InvalidOperationException("Legacy format3 cannot claim a current-source provenance policy");
            foreach(var row in report.models)if(row.representationMode=="exact-source-lod2-current-epoch"||!string.IsNullOrEmpty(row.currentSourceEquivalenceEvidencePath)||!string.IsNullOrEmpty(row.currentSourceEquivalenceEvidenceSha256))throw new InvalidOperationException("Current-source proof cannot masquerade as legacy format3");
            return;
        }
        if(report.format!=4||report.provenancePolicy!=CurrentEquivalencePolicy||report.farDistancePolicy!=CurrentFarDistancePolicy||report.refFarDistanceSizeMultiplier!=6f||report.refFarDistanceMinimumMetres!=150f||report.refFarDistanceMaximumMetres!=250f||report.sourceSha256!=SourceSha||report.models==null||report.models.Count!=7)throw new InvalidOperationException("Explicit current-source far format4/policy/source required");
        var ids=new HashSet<string>(Families,StringComparer.Ordinal);
        foreach(var row in report.models)
        {
            if(row==null||!ids.Remove(row.id))throw new InvalidOperationException("Current-source epoch has unexpected/repeated family");
            if(row.completed&&row.geometryPassed){float reference=Mathf.Clamp(Mathf.Max(row.physicalSize.x,Mathf.Max(row.physicalSize.y,row.physicalSize.z))*6f,150f,250f),transition=Mathf.Clamp(row.groupSize/(2*Mathf.Tan(30*Mathf.Deg2Rad)*reference),.025f,.08f);if(row.farDistancePolicy!=CurrentFarDistancePolicy||NeonExactRoadLayout.Bits(row.refFarDistanceMetres)!=NeonExactRoadLayout.Bits(reference)||NeonExactRoadLayout.Bits(row.desiredFarStartMetresAtReference)!=NeonExactRoadLayout.Bits(reference)||NeonExactRoadLayout.Bits(row.farTransition)!=NeonExactRoadLayout.Bits(transition)||!row.originalLodGroupSettingsBeforeSave||!row.originalLodGroupSettingsAfterSave||NeonExactRoadLayout.Bits(row.savedGroupSize)!=NeonExactRoadLayout.Bits(row.groupSize))throw new InvalidOperationException("Current candidate native group/reference-distance policy differs: "+row.id);}
            if(row.id=="modern_house")
            {if(row.representationMode!="exact-source-lod2-current-epoch")throw new InvalidOperationException("Current-source house must declare exact original LOD2 with zero reduction");if(row.completed&&row.geometryPassed){ValidateCurrentEquivalenceProof(row);var evidence=JsonUtility.FromJson<CurrentEquivalenceEvidence>(File.ReadAllText(row.currentSourceEquivalenceEvidencePath));if(evidence.parentBankSha256!=report.parentBankSha256)throw new InvalidOperationException("Current source-equivalence parent epoch differs from candidate report");}}
            else if(row.representationMode!="derived-source-envelope"||!string.IsNullOrEmpty(row.currentSourceEquivalenceEvidencePath)||!string.IsNullOrEmpty(row.currentSourceEquivalenceEvidenceSha256))throw new InvalidOperationException("Six other families retain the derived-envelope native policy");
        }
        if(ids.Count!=0)throw new InvalidOperationException("Current-source epoch omits a family");
    }
    public static void ValidateCurrentEquivalenceProof(Proof row)
    {
        if(row==null||row.id!="modern_house"||row.representationMode!="exact-source-lod2-current-epoch"||!row.completed||!row.geometryPassed||!row.exactSourceLod2RendererEquivalence||!row.originalThreeLodsSameReferencesAndStates||!row.originalColliderPreserved||row.failedProxyRemainsFailed||!string.IsNullOrEmpty(row.failedProxyReportPath)||!string.IsNullOrEmpty(row.failedProxyReportSha256)||row.silhouetteBaseline!="actual original source LOD2")throw new InvalidOperationException("Current exact source equivalence cannot claim historical failure provenance");
        if(row.originalTriangles==null||row.originalTriangles.Length!=3||row.resultTriangles==null||row.resultTriangles.Length!=4||row.originalLodHashes==null||row.originalLodHashes.Length!=3||row.resultLodHashes==null||row.resultLodHashes.Length!=4||row.originalTriangles[2]!=29257||row.resultTriangles[2]!=29257||row.resultTriangles[3]!=29257||row.performanceBudget==null||row.performanceBudget.passed||row.performanceBudget.actualReductionFraction!=0)throw new InvalidOperationException("Current exact LOD2 must preserve29257triangles and explicit zero optimization reduction");
        for(int i=0;i<3;i++)if(row.resultTriangles[i]!=row.originalTriangles[i]||row.resultLodHashes[i]!=row.originalLodHashes[i])throw new InvalidOperationException("Original three LOD metadata changed in current exact proof");
        if(row.silhouetteIoU==null||row.silhouetteIoU.Length!=12)throw new InvalidOperationException("Twelve native exact-equivalence silhouettes required");foreach(float value in row.silhouetteIoU)if(value!=1f)throw new InvalidOperationException("Current exact source-equivalence silhouette must equal1");
        string evidencePath=row.currentSourceEquivalenceEvidencePath;if(string.IsNullOrEmpty(evidencePath)||!Path.GetFullPath(evidencePath).StartsWith(Path.GetFullPath(Allowed),StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Current-equivalence evidence must be a candidate-owned actual file");
        NeonReferenceFarGallery.RequireHash(evidencePath,row.currentSourceEquivalenceEvidenceSha256);var evidence=JsonUtility.FromJson<CurrentEquivalenceEvidence>(File.ReadAllText(evidencePath));
        if(evidence==null||evidence.format!=1||evidence.policy!=CurrentEquivalencePolicy||evidence.sourceId!=row.id||evidence.sourceCandidatePath!=Source||evidence.sourceCandidateSha256!=SourceSha||evidence.sourcePrefabPath!=row.sourcePrefab||evidence.candidatePrefabPath!=row.candidatePrefab||evidence.sourceGeometrySha256!=row.sourceGeometrySha256||evidence.candidateGeometrySha256!=row.candidateGeometrySha256||!evidence.freshNativeSourceEquivalenceMeasured||!evidence.originalThreeMeshMaterialUvStatePreserved||!evidence.originalColliderPreserved||!evidence.exactSourceLod2RendererEquivalence||evidence.historicalFailedProxyEvidenceUsed||evidence.optimizationBudgetPassed||evidence.actualReductionFraction!=0||evidence.originalLod2Triangles!=29257||evidence.fourthTriangles!=29257)throw new InvalidOperationException("Actual current native equivalence evidence differs");
        if(evidence.originalLodHashes==null||evidence.resultLodHashes==null||string.Join("|",evidence.originalLodHashes)!=string.Join("|",row.originalLodHashes)||string.Join("|",evidence.resultLodHashes)!=string.Join("|",row.resultLodHashes)||evidence.silhouetteIoU==null||evidence.silhouetteIoU.Length!=12)throw new InvalidOperationException("Current equivalence canonical streams/silhouette inventory differs");foreach(float value in evidence.silhouetteIoU)if(value!=1f)throw new InvalidOperationException("Current native equivalence silhouette differs");
        NeonReferenceFarGallery.RequireHash(Source,SourceSha);NeonReferenceFarGallery.RequireHash(evidence.sourcePrefabPath,evidence.sourcePrefabSha256);NeonReferenceFarGallery.RequireHash(evidence.candidatePrefabPath,evidence.candidatePrefabSha256);
    }

    static void RestoreOriginalGroupSettings(LODGroup source,LODGroup target)
    {
        // SetLODs can recalculate group bounds. Restore the original authored
        // group contract after changing the LOD array, before any prefab save.
        target.enabled=source.enabled;target.fadeMode=source.fadeMode;target.animateCrossFading=source.animateCrossFading;target.localReferencePoint=source.localReferencePoint;target.size=source.size;
    }
    static void AssertOriginalGroupAndSchedule(LODGroup source,LODGroup actual,LOD[] expected,string phase)
    {
        if(source==null||actual==null||expected==null||expected.Length!=4||NeonExactRoadLayout.Bits(actual.size)!=NeonExactRoadLayout.Bits(source.size)||NeonExactRoadLayout.Bits(actual.localReferencePoint.x)!=NeonExactRoadLayout.Bits(source.localReferencePoint.x)||NeonExactRoadLayout.Bits(actual.localReferencePoint.y)!=NeonExactRoadLayout.Bits(source.localReferencePoint.y)||NeonExactRoadLayout.Bits(actual.localReferencePoint.z)!=NeonExactRoadLayout.Bits(source.localReferencePoint.z)||actual.fadeMode!=source.fadeMode||actual.animateCrossFading!=source.animateCrossFading||actual.enabled!=source.enabled)throw new InvalidOperationException("Original exact LODGroup size/reference-point/fade contract differs "+phase);
        var native=actual.GetLODs();if(native.Length!=4)throw new InvalidOperationException("Exactly four native LOD schedules required "+phase);for(int i=0;i<4;i++)if(NeonExactRoadLayout.Bits(native[i].screenRelativeTransitionHeight)!=NeonExactRoadLayout.Bits(expected[i].screenRelativeTransitionHeight)||NeonExactRoadLayout.Bits(native[i].fadeTransitionWidth)!=NeonExactRoadLayout.Bits(expected[i].fadeTransitionWidth))throw new InvalidOperationException("Exact fourLOD transition/fade schedule differs "+phase+"/"+i);
    }
    public static void ValidateExactFallbackRendererState(Transform root,Renderer[] source,Renderer[] copy)=>AssertSame(root,source,root,copy);

    static Mesh Flatten(Transform root,Renderer[] renderers,out Material[] materials)
    {
        var combine=new List<CombineInstance>();var mats=new List<Material>();foreach(var renderer in renderers){var filter=renderer.GetComponent<MeshFilter>();var mesh=filter!=null?filter.sharedMesh:null;if(mesh==null||!mesh.isReadable||mesh.uv.Length!=mesh.vertexCount||mesh.subMeshCount!=renderer.sharedMaterials.Length)throw new InvalidOperationException("Actual readable static source mesh/UV0/materials required");for(int sub=0;sub<mesh.subMeshCount;sub++){if(mesh.GetTopology(sub)!=MeshTopology.Triangles)throw new InvalidOperationException("Triangle source required");combine.Add(new CombineInstance{mesh=mesh,subMeshIndex=sub,transform=root.worldToLocalMatrix*filter.transform.localToWorldMatrix});mats.Add(renderer.sharedMaterials[sub]);}}
        var result=new Mesh{name="Actual original LOD0 flattened only for facade capture",indexFormat=IndexFormat.UInt32};result.CombineMeshes(combine.ToArray(),false,true,false);result.RecalculateBounds();materials=mats.ToArray();return result;
    }
    static void AssertSame(Transform sourceRoot,Renderer[] source,Transform resultRoot,Renderer[] result)
    {
        if(source.Length!=result.Length)throw new InvalidOperationException("Source renderer cardinality changed");for(int i=0;i<source.Length;i++){var a=source[i];var b=result[i];if(a.GetComponent<MeshFilter>().sharedMesh!=b.GetComponent<MeshFilter>().sharedMesh||a.enabled!=b.enabled||a.shadowCastingMode!=b.shadowCastingMode||a.receiveShadows!=b.receiveShadows||a.lightProbeUsage!=b.lightProbeUsage||a.reflectionProbeUsage!=b.reflectionProbeUsage||a.motionVectorGenerationMode!=b.motionVectorGenerationMode||a.renderingLayerMask!=b.renderingLayerMask||a.allowOcclusionWhenDynamic!=b.allowOcclusionWhenDynamic||a.sharedMaterials.Length!=b.sharedMaterials.Length||a.gameObject.activeSelf!=b.gameObject.activeSelf)throw new InvalidOperationException("Original source renderer state/geometry changed");for(int k=0;k<a.sharedMaterials.Length;k++)if(a.sharedMaterials[k]!=b.sharedMaterials[k])throw new InvalidOperationException("Original source PBR reference changed");var x=sourceRoot.worldToLocalMatrix*a.transform.localToWorldMatrix;var y=resultRoot.worldToLocalMatrix*b.transform.localToWorldMatrix;for(int k=0;k<16;k++)if(NeonExactRoadLayout.Bits(x[k])!=NeonExactRoadLayout.Bits(y[k]))throw new InvalidOperationException("Original source transform bits changed");}
    }
    static Material StoreMaterial(string output,NeonReferenceFacadeEnvelopeV3.Result envelope)
    {
        string color=output+"/FacadeAlbedo.png",mask=output+"/FacadeMask.png";File.WriteAllBytes(color,envelope.AlbedoPng);File.WriteAllBytes(mask,envelope.MaskPng);
        foreach(string path in new[]{color,mask}){AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.textureType=TextureImporterType.Default;importer.sRGBTexture=path==color;importer.mipmapEnabled=true;importer.maxTextureSize=2048;importer.anisoLevel=4;importer.wrapMode=TextureWrapMode.Clamp;importer.filterMode=FilterMode.Trilinear;importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.SaveAndReimport();}
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name="Source-captured facade PBR farV3",enableInstancing=true};m.SetColor("_BaseColor",Color.white);m.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(color));var packed=AssetDatabase.LoadAssetAtPath<Texture2D>(mask);m.SetTexture("_MetallicGlossMap",packed);m.SetTexture("_OcclusionMap",packed);m.SetFloat("_Metallic",1);m.SetFloat("_Smoothness",1);m.SetFloat("_OcclusionStrength",1);m.SetFloat("_Cull",2);m.EnableKeyword("_METALLICSPECGLOSSMAP");m.EnableKeyword("_OCCLUSIONMAP");AssetDatabase.CreateAsset(m,output+"/FacadePbr.mat");return m;
    }
    static string MeshHash(Mesh m){using(var bytes=new MemoryStream())using(var w=new BinaryWriter(bytes)){foreach(var p in m.vertices){w.Write(p.x);w.Write(p.y);w.Write(p.z);}foreach(var n in m.normals){w.Write(n.x);w.Write(n.y);w.Write(n.z);}foreach(var t in m.tangents){w.Write(t.x);w.Write(t.y);w.Write(t.z);w.Write(t.w);}foreach(var uv in m.uv){w.Write(uv.x);w.Write(uv.y);}for(int s=0;s<m.subMeshCount;s++)foreach(int i in m.GetIndices(s))w.Write(i);w.Flush();using(var h=SHA256.Create())return Hex(h.ComputeHash(bytes.ToArray()));}}
    static void RequireNewOutput(string path){if(string.IsNullOrEmpty(path)||!Path.GetFullPath(path).StartsWith(Path.GetFullPath(Allowed),StringComparison.OrdinalIgnoreCase)||Directory.Exists(path)||File.Exists(path))throw new InvalidOperationException("Fresh candidate-owned far output required under "+Allowed);}
    static string Argument(string key){var a=Environment.GetCommandLineArgs();for(int i=0;i+1<a.Length;i++)if(a[i]==key)return a[i+1];return null;}
    static string Hash(string path){using(var h=SHA256.Create())return Hex(h.ComputeHash(File.ReadAllBytes(path)));}
    static string Digest(string text){using(var h=SHA256.Create())return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(text)));}
    static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
}
#endif
