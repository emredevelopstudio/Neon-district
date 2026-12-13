#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

// Read-only measurement of an explicitly OLD, UNAPPROVED geometry container.
// This is never a current-producer recertification or a publication shortcut.
// The final new generation still needs every ordinary/physical native guard.
public static class NeonC2AccessDesignSearch
{
    const string Candidate="Assets/Art/NeonMapBuildingVariants/RealisticFormat2/Generations/f5b888f62aeacb1cd5fb/Generated/Candidate.asset";
    const string ExpectedGeometry="1da3ddb409c91e8478d6d33bed065d0b7cdb8a8406395438663f292e6974a560";
    const string Plan="Tools/CityCompletion20261114/NextUpgrade/ModernArchitecture/ExpandedPhysical/C2AuthoredPavingProposal01/Physical-Reservations-Authored.UNAPPROVED.json";
    const string ExpectedPlan="f3e8e31f115bfb9a4f71308f3f0e2bfe09db346b822bb4e436bfd690653077ca";
    const string NativeRoot="Tools/CityCompletion20261115/AccessDesignSearch02/NativeAttempt01";
    const string Output=NativeRoot+"/Actual-Design-Search.json";
    const string Prior="Projektmaterial/Strassenausbau/CityCompletion20261115/AccessAuthoredPreflight01/Actual-Access.json";
    const string ExpectedPrior="8b0febd2303540d50b24613d4bfe5a6aa42c8fdd717ab1aab569ee1459fb4a43";
    [Serializable] sealed class Pin {public string path,before,after;}
    [Serializable] sealed class Row {public string id,error;public bool passed;public NeonMapParcelFrontageBuilder.AccessProof proof;}
    [Serializable] sealed class Report
    {
        public string utc,finishedUtc,error,oldCandidateGeometry,oldCandidateProducer,currentProducer,planSha256;
        public string scope="Actual current native owner/neighbor pedestrian-band mesh/collider SAT against an explicitly old unpublished immutable geometry container. Building geometry/access producers are unchanged, proven against both original and real prior-failed epochs. The sole explicit runtime delta is the separately SHA-bound one-line vegetation physical-domain guard. No current bank, terrain-support, road-network, Windows, door/interior or publication acceptance.";
        public bool completed,allTestedAccessFeaturesClear,protectedInputsUnchanged,originalProducerReconstructed;
        public bool candidateCurrentProducerAccepted=false,bankWrites=false,pavingPublished=false,WindowsPassed=false,FPSMeasured=false,ordinaryInteriorsProven=false;
        public int tested,failed,solved,changedFeatureCount;public List<SearchRow> rows=new List<SearchRow>();public List<Pin> pins=new List<Pin>();
        public string priorReportSha256,newPlanPath,newPlanSha256,oldVegetationSha256,newVegetationSha256;
        public bool buildingAccessProducerEpochMatched,UNAPPROVED=true,doorOrStreetConnectivityProven=false,terrainSupportApproved=false;
        public string deterministicDesignPolicy="All28actual failed IDs only. Lateral0,+/-.25m steps through actual full native source-front width, with ALL actual candidate rectangle corners REQUIRED inside the owner local source-X interval including asymmetric bounds-center offset; depth original then-.05m to.35m; widths original,1.8,1.5m. Inner edge stays fixed under shortening; yaw/owner/body/roads/IDs unchanged. Global grid ordered by lateral^2+1.25depthLoss^2+widthLoss^2; first actual native pass is minimal on this declared finite grid. All previous2614 clear feature geometries unchanged.";
    }
    static string Hash(string p){using(var s=SHA256.Create())using(var f=File.OpenRead(p))return BitConverter.ToString(s.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
    static string TextHash(string v){using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(Encoding.UTF8.GetBytes(v))).Replace("-","").ToLowerInvariant();}
    static void Need(bool v,string m){if(!v)throw new InvalidOperationException(m);}
    static Dictionary<string,string> AllowedBefore()
    {
        const string staged="Tools/CityCompletion20261115/AccessPedestrianBand01/Staged/";
        return new Dictionary<string,string>(StringComparer.Ordinal){
            {"Assets/Scripts/OpenWorld/NeonMapVegetation.cs","Tools/CityCompletion20261115/Performance/MapCellSlices01/NeonMapVegetation.proposed.cs.txt"},
            {"Assets/Editor/OpenWorld/NeonMapParcelAccessGeometry.cs",staged+"NeonMapParcelAccessGeometry.cs.before.txt"},
            {"Assets/Editor/OpenWorld/NeonMapParcelFrontageBuilder.cs",staged+"NeonMapParcelFrontageBuilder.cs.before.txt"},
            {"Assets/Editor/OpenWorld/NeonMapPhysicalAccessRebind.cs",staged+"NeonMapPhysicalAccessRebind.cs.before.txt"},
            {"Assets/Editor/OpenWorld/NeonNativeLawnFarFadeValidation.cs","Tools/CityCompletion20261114/NextUpgrade/Root/BackupC1BeforeModernC2/Files/Assets/Editor/OpenWorld/NeonNativeLawnFarFadeValidation.cs"}};
    }
    static string Producer(Report r,bool reconstruct)
    {
        var paths=new SortedSet<string>(StringComparer.Ordinal){"Packages/manifest.json","Packages/packages-lock.json","ProjectSettings/GraphicsSettings.asset","ProjectSettings/QualitySettings.asset"};
        foreach(string d in new[]{"Assets/Scripts/OpenWorld","Assets/Editor/OpenWorld"})foreach(string p in Directory.GetFiles(d,"*.cs",SearchOption.TopDirectoryOnly))paths.Add(p.Replace('\\','/'));
        var allowed=AllowedBefore();var text=new StringBuilder();foreach(string p in paths){string read=reconstruct&&allowed.TryGetValue(p,out var old)?old:p;Need(File.Exists(read),"Missing explicit source closure: "+read);text.Append(p).Append('|').Append(Hash(read)).Append('|');if(!reconstruct)r.pins.Add(new Pin{path=p,before=Hash(p)});}return TextHash(text.ToString());
    }
    static void PinFile(Report r,string path){if(r.pins.Exists(v=>v.path==path))return;r.pins.Add(new Pin{path=path,before=Hash(path)});}
    static bool Same(Vector3 a,Vector3 b)=>BitConverter.SingleToInt32Bits(a.x)==BitConverter.SingleToInt32Bits(b.x)&&BitConverter.SingleToInt32Bits(a.y)==BitConverter.SingleToInt32Bits(b.y)&&BitConverter.SingleToInt32Bits(a.z)==BitConverter.SingleToInt32Bits(b.z);
    static void PinDependencies(Report r,string path){foreach(string p in AssetDatabase.GetDependencies(path,true)){if(File.Exists(p))PinFile(r,p);if(File.Exists(p+".meta"))PinFile(r,p+".meta");}if(File.Exists(path+".meta"))PinFile(r,path+".meta");}
    [Serializable] sealed class PriorRow{public string id,error;public bool passed;public NeonMapParcelFrontageBuilder.AccessProof proof;}
    [Serializable] sealed class PriorReport{public bool completed,protectedInputsUnchanged,originalProducerReconstructed,allTestedAccessFeaturesClear;public int tested,failed;public string oldCandidateGeometry,currentProducer,planSha256;public List<PriorRow> rows;}
    [Serializable] sealed class Attempt{public int rank;public float lateral,depth,width;public double score;public Vector2 center;public string reason;public bool nativeCalled,passed;}
    [Serializable] sealed class SearchRow
    {
        public string id,buildingId,priorError,error;public bool solved;public int generated,prescreenRejected,nativeAttempts;
        public float sourceFrontWidth,sourceLocalMinX,sourceLocalMaxX,selectedLateralMinX,selectedLateralMaxX,lateral,depthLoss,widthLoss;public double selectedScore;
        public NeonMapParcelFrontageBank.Feature original,proposed;public NeonMapParcelFrontageBuilder.AccessProof actualProof;
        public List<Attempt> attempts=new List<Attempt>();
    }
    [Serializable] sealed class ChangedFeatures{public string inputPlanSha256,priorFailedNativeReportSha256;public bool UNAPPROVED=true,streetOrDoorConnectivityProven=false;public List<NeonMapParcelFrontageBank.Feature> features=new List<NeonMapParcelFrontageBank.Feature>();}
    sealed class Choice{public float lateral,depth,width;public double score;}
    [Serializable] sealed class ProvenancePin{public string path,sha256;public bool originalReviewPassed;}
    [Serializable] sealed class InputMetadata
    {
        public string status,measurementCandidateGeometrySha256;public bool pavingGeometryApproved,sourceDoorsOrInteriorsProven,bodyRoadPoiPositionsChanged;
        public int originalOuterJunctionsChanged;public ProvenancePin sourceMeasurement;
    }
    [Serializable] sealed class DesignEpoch
    {
        public string parentAuthoredPlanPath,parentAuthoredPlanSha256,parentStatus,priorFailedNativeReportPath,priorFailedNativeReportSha256,searchSourcePath,searchSourceSha256;
        public string measurementContainerGeometrySha256,oldContainerProducerSha256,currentProducerSha256,oldVegetationSha256,newVegetationSha256,policy;
        public bool buildingAccessProducerEpochMatched,UNAPPROVED=true,actualPavingApproved=false,doorOrStreetConnectivityProven=false,terrainSupportApproved=false;
        public int searchedFailedIds,solved,unavailable,newSearchOuterJunctionChanges;
    }
    [Serializable] sealed class SearchPlan
    {
        public int format;public string policy,originalPlanPath,originalPlanSha256,mapSha256,buildingSha256;
        public bool requireSourceDoorAnchorsForExpandedTargets;public NeonMapParcelFrontageBank.Feature[] features;public NeonMapBuildingPhysicalEnvelopeBake.DoorAnchor[] sourceDoorAnchors;
        public string status="EXPLICIT_UNAPPROVED_NATIVE_ACCESS_DESIGN_SEARCH_REQUIRES_FRESH_FULL_BAKE_AND_AUDIT";
        public bool UNAPPROVED=true,pavingGeometryApproved=false,sourceDoorsOrInteriorsProven=false,bodyRoadPoiPositionsChanged=false;
        public ProvenancePin sourceMeasurement;public string measurementCandidateGeometrySha256;public int originalOuterJunctionsChanged;
        public string inheritedMetadataScope="sourceMeasurement and originalOuterJunctionsChanged retain the parent-authored epoch; sourceDesignEpoch records this separately derived native-search epoch and its additional junction changes.";
        public DesignEpoch sourceDesignEpoch;
    }
    static bool SourceLateralClear(NeonMapUrbanLayout.Building owner,NeonMapBuildingPhysicalEnvelope.Shape shape,NeonMapParcelFrontageBank.Feature feature,out float min,out float max)
    {
        // The actual local interval is NOT assumed centered at0. Its offset
        // incorporates the native all-LOD/collider shape's BoundsCenter.x.
        var right=Quaternion.Euler(0,owner.Yaw,0)*Vector3.right;double low=double.PositiveInfinity,high=double.NegativeInfinity;
        foreach(var p in NeonMapParcelFrontageBuilder.Rectangle(feature.center,feature.size,feature.yaw,0))
        {
            double x=((double)p.x-owner.Center.x)*right.x+((double)p.y-owner.Center.y)*right.z;low=Math.Min(low,x);high=Math.Max(high,x);
        }
        min=(float)low;max=(float)high;
        return double.IsFinite(low)&&double.IsFinite(high)&&low>=shape.Min.x-.00001&&high<=shape.Max.x+.00001;
    }
    static SearchPlan DerivedPlan(NeonMapBuildingPhysicalEnvelopeBake.ReservationInput input,Report report)
    {
        var inherited=JsonUtility.FromJson<InputMetadata>(File.ReadAllText(Plan));Need(inherited!=null&&inherited.sourceMeasurement!=null&&!inherited.pavingGeometryApproved&&!inherited.sourceDoorsOrInteriorsProven&&!inherited.bodyRoadPoiPositionsChanged,"Parent authored metadata must remain explicitly unapproved");
        int junctions=0;foreach(var row in report.rows)if(row.solved&&(row.lateral!=0||row.depthLoss!=0))junctions++;
        return new SearchPlan{format=input.format,policy=input.policy,originalPlanPath=input.originalPlanPath,originalPlanSha256=input.originalPlanSha256,mapSha256=input.mapSha256,buildingSha256=input.buildingSha256,requireSourceDoorAnchorsForExpandedTargets=input.requireSourceDoorAnchorsForExpandedTargets,features=input.features,sourceDoorAnchors=input.sourceDoorAnchors,sourceMeasurement=inherited.sourceMeasurement,measurementCandidateGeometrySha256=inherited.measurementCandidateGeometrySha256,originalOuterJunctionsChanged=inherited.originalOuterJunctionsChanged,
            sourceDesignEpoch=new DesignEpoch{parentAuthoredPlanPath=Plan,parentAuthoredPlanSha256=ExpectedPlan,parentStatus=inherited.status,priorFailedNativeReportPath=Prior,priorFailedNativeReportSha256=ExpectedPrior,searchSourcePath="Assets/Editor/CityCompletion20261115/NeonC2AccessDesignSearch.cs",searchSourceSha256=Hash("Assets/Editor/CityCompletion20261115/NeonC2AccessDesignSearch.cs"),measurementContainerGeometrySha256=report.oldCandidateGeometry,oldContainerProducerSha256=report.oldCandidateProducer,currentProducerSha256=report.currentProducer,oldVegetationSha256=report.oldVegetationSha256,newVegetationSha256=report.newVegetationSha256,buildingAccessProducerEpochMatched=report.buildingAccessProducerEpochMatched,policy=report.deterministicDesignPolicy,searchedFailedIds=report.tested,solved=report.solved,unavailable=report.failed,newSearchOuterJunctionChanges=junctions}};
    }
    static string Argument(string key){var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,key);return i>=0&&i+1<args.Length?args[i+1]:null;}
    static void VerifyVegetationOnlyDelta(Report r,string priorProducer)
    {
        const string path="Assets/Scripts/OpenWorld/NeonMapVegetation.cs",before="Tools/CityCompletion20261115/Performance/MapCellSlices01/NeonMapVegetation.proposed.cs.txt",oldSha="9f0e4b5e2707430eaf1737bb722f1ac780889f27a4aaa822c994dabdad9b5432";
        const string requested="6e75f09cfcca8837b0f5efba5542f1beed6a3b24b667dc005147b5634248086b";
        Need(Hash(before)==oldSha&&Hash(path)==requested,"Exact reviewed NEW vegetation-domain source SHA required");
        string old=File.ReadAllText(before).Replace("\r\n","\n"),now=File.ReadAllText(path).Replace("\r\n","\n");
        const string signature="    public static bool CanPlant(Vector2 p,float margin)\n    {";
        Need(old.IndexOf(signature,StringComparison.Ordinal)>=0,"Exact previous CanPlant signature missing");
        // Fail closed on EVERY change except this single real domain rejection.
        // Formatting of the inserted line alone may contain spaces/comments;
        // parent supplies the exact final newSHA and corresponding diff.
        string inserted="\n        if(!NeonMapGrassSurface.InPhysicalDomain(p))return false;";
        Need(now==old.Replace(signature,signature+inserted),"Vegetation delta is not EXACTLY the reviewed CanPlant physical-domain early guard");
        r.oldVegetationSha256=oldSha;r.newVegetationSha256=requested;PinFile(r,before);PinFile(r,path);
        // The actual failed2642-run had the new access producer already. Replace
        // ONLY vegetation here: every building/access/native primitive producer
        // must still be identical to the actual prior measurement epoch.
        var paths=new SortedSet<string>(StringComparer.Ordinal){"Packages/manifest.json","Packages/packages-lock.json","ProjectSettings/GraphicsSettings.asset","ProjectSettings/QualitySettings.asset"};
        foreach(string d in new[]{"Assets/Scripts/OpenWorld","Assets/Editor/OpenWorld"})foreach(string p in Directory.GetFiles(d,"*.cs",SearchOption.TopDirectoryOnly))paths.Add(p.Replace('\\','/'));
        var text=new StringBuilder();foreach(string p in paths)text.Append(p).Append('|').Append(Hash(p==path?before:p)).Append('|');Need(TextHash(text.ToString())==priorProducer,"Building/access source changed since genuine failed preflight");r.buildingAccessProducerEpochMatched=true;
    }
    static List<Choice> Choices(NeonMapParcelFrontageBank.Feature original,float sourceWidth)
    {
        Need(float.IsFinite(sourceWidth)&&sourceWidth>0&&sourceWidth<=256&&original.size.y>=.35f&&original.size.x>=1.5f,"Unsupported actual source frontage/feature dimensions");
        var widths=new List<float>{original.size.x};foreach(float value in new[]{1.8f,1.5f})if(value<original.size.x&&!widths.Contains(value))widths.Add(value);
        var depths=new List<float>{original.size.y};for(int step=1;original.size.y-step*.05f>.35f;step++)depths.Add(original.size.y-step*.05f);if(!depths.Contains(.35f))depths.Add(.35f);
        var offsets=new List<float>{0};for(int step=1;step*.25f<sourceWidth;step++){offsets.Add(step*.25f);offsets.Add(-step*.25f);}offsets.Add(sourceWidth);offsets.Add(-sourceWidth);
        var result=new List<Choice>();foreach(float x in offsets)foreach(float d in depths)foreach(float w in widths)
        {
            if(x==0&&BitConverter.SingleToInt32Bits(d)==BitConverter.SingleToInt32Bits(original.size.y)&&BitConverter.SingleToInt32Bits(w)==BitConverter.SingleToInt32Bits(original.size.x))continue; // the exact pinned genuine failure
            double dl=(double)original.size.y-d,wl=(double)original.size.x-w;
            result.Add(new Choice{lateral=x,depth=d,width=w,score=(double)x*x+1.25*dl*dl+wl*wl});
        }
        result.Sort((a,b)=>{int n=a.score.CompareTo(b.score);if(n!=0)return n;n=Math.Abs(a.lateral).CompareTo(Math.Abs(b.lateral));if(n!=0)return n;n=b.width.CompareTo(a.width);if(n!=0)return n;n=b.depth.CompareTo(a.depth);return n!=0?n:a.lateral.CompareTo(b.lateral);});return result;
    }
    static string Prescreen(NeonMapUrbanLayout layout,NeonMapParcelFrontageBank.Feature f)
    {
        // Exact existing public guard queries, solely a fail-early optimization.
        // No prescreen can grant acceptance; every selected result MUST execute
        // real AccessFootprintClear and owner/neighbor all-LOD/collider SAT.
        if(!layout.ContainsFootprint(f.parcelId,f.center,f.size,f.yaw,.18f))return "complete footprint outside saved map-parcel fragments";
        if(!NeonExactRoadLayout.Shared.CorridorClear(f.center,f.size,f.yaw,.18f,out _))return "actual native ROW including sidewalk clearance";
        foreach(var p in NeonMapParcelFrontageBuilder.Rectangle(f.center,f.size,f.yaw,.18f))if(NeonDestinations.Reserves(p.x,p.y,.4f))return "actual destination yard/mouth reservation";
        if(NeonDestinations.Reserves(f.center.x,f.center.y,Mathf.Max(f.size.x,f.size.y)*.5f+.4f))return "conservative destination approach reservation";return null;
    }
    static SearchRow Search(NeonMapUrbanLayout layout,NeonMapParcelFrontageBank.Feature original,PriorRow prior)
    {
        var row=new SearchRow{id=original.id,buildingId=original.buildingId,original=original,priorError=prior.error};NeonMapUrbanLayout.Building owner=null;foreach(var b in layout.Buildings)if(b.Id==original.buildingId){owner=b;break;}
        Need(owner!=null&&owner.Placed&&owner.ParcelId==original.parcelId&&NeonMapParcelAccessGeometry.MatchesFeatureProof(owner,original,prior.proof?.owner),"Exact original source/feature/prior native proof identity differs");
        var sourceShape=NeonMapBuildingPhysicalEnvelope.For(owner);row.sourceFrontWidth=sourceShape.Size.x;row.sourceLocalMinX=sourceShape.Min.x;row.sourceLocalMaxX=sourceShape.Max.x;var choices=Choices(original,row.sourceFrontWidth);row.generated=choices.Count;
        var rotation=Quaternion.Euler(0,original.yaw,0);var right=rotation*Vector3.right;var front=rotation*Vector3.forward;int rank=0;
        foreach(var choice in choices)
        {
            rank++;var f=JsonUtility.FromJson<NeonMapParcelFrontageBank.Feature>(JsonUtility.ToJson(original));float loss=original.size.y-choice.depth;
            // Preserve exact original feature yaw/IDs and the inner edge; only
            // the exterior band is moved laterally or shortened, with explicit
            // width redesign. Never a building/road/door locator transform.
            f.center=original.center+new Vector2(right.x,right.z)*choice.lateral-new Vector2(front.x,front.z)*(loss*.5f);f.size=new Vector2(choice.width,choice.depth);
            var attempt=new Attempt{rank=rank,lateral=choice.lateral,depth=choice.depth,width=choice.width,score=choice.score,center=f.center};
            bool lateralClear=SourceLateralClear(owner,sourceShape,f,out float lateralMin,out float lateralMax);
            string reason=lateralClear?Prescreen(layout,f):"complete apron width lies outside actual unchanged owner local source-front X interval";
            if(reason!=null){row.prescreenRejected++;attempt.reason=reason;row.attempts.Add(attempt);continue;}
            row.nativeAttempts++;attempt.nativeCalled=true;reason=NeonMapParcelFrontageBuilder.AccessFootprintClear(layout,f,.18f,out var proof);attempt.reason=reason;attempt.passed=reason==null;row.attempts.Add(attempt);
            if(reason!=null)continue;
            Need(proof?.owner!=null&&proof.owner.actualSatPassed&&NeonMapParcelAccessGeometry.MatchesFeatureProof(owner,f,proof.owner)&&proof.neighbors.TrueForAll(v=>v.actualSatPassed),"Selected candidate lacks actual exact native source/neighbor SAT proof");
            row.solved=true;row.proposed=f;row.actualProof=proof;row.selectedLateralMinX=lateralMin;row.selectedLateralMaxX=lateralMax;row.lateral=choice.lateral;row.depthLoss=loss;row.widthLoss=original.size.x-choice.width;row.selectedScore=choice.score;return row;
        }
        row.error="No candidate in complete declared deterministic grid passed actual native access guards; original failed feature retained";return row;
    }

    public static void Run()
    {
        Need(Application.isBatchMode&&!Application.isPlaying,"Owned non-PlayMode native batch only");NeonMapEditorProjectGuard.Require();Need(!Directory.Exists(NativeRoot),"Fresh complete design output directory required");
        var r=new Report{utc=DateTime.UtcNow.ToString("o")};bool force=NeonExactRoadWorld.AuditForce;
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();
            Need(Hash(Prior)==ExpectedPrior,"Exact genuine failed28/2642native preflight required");var prior=JsonUtility.FromJson<PriorReport>(File.ReadAllText(Prior));
            Need(prior!=null&&prior.completed&&prior.protectedInputsUnchanged&&prior.originalProducerReconstructed&&!prior.allTestedAccessFeaturesClear&&prior.tested==2642&&prior.failed==28&&prior.oldCandidateGeometry==ExpectedGeometry&&prior.planSha256==ExpectedPlan,"Prior genuine native measurement epoch differs");r.priorReportSha256=ExpectedPrior;PinFile(r,Prior);VerifyVegetationOnlyDelta(r,prior.currentProducer);
            PinFile(r,"Assets/Editor/CityCompletion20261115/NeonC2AccessDesignSearch.cs");
            NeonMapExternalAssetBuilder.ValidateBank();var external=NeonMapExternalBuildingBank.Load();Need(external!=null,"Original external palette missing");foreach(var e in external.Entries){var colliders=e.Prefab.GetComponentsInChildren<Collider>(true);Need(colliders.Length==1&&colliders[0] is BoxCollider,"Actual original source solid kind/count changed");var box=(BoxCollider)colliders[0];Need(box.enabled&&!box.isTrigger&&box.transform==e.Prefab.transform&&Same(box.size,e.Size)&&Same(box.center,e.BoundsCenter),"Actual original source solid differs from original physical data");foreach(var renderer in e.Prefab.GetComponentsInChildren<Renderer>(true)){var tr=renderer.transform;var q=tr.localRotation;Need(tr.parent==e.Prefab.transform&&Same(tr.localPosition,Vector3.zero)&&Same(tr.localScale,Vector3.one)&&q.x==0&&q.y==0&&q.z==0&&q.w==1,"Original LOD hierarchy/transform changed");}PinDependencies(r,AssetDatabase.GetAssetPath(e.Prefab));}PinFile(r,"Assets/Resources/NeonMapExternal/Buildings.asset");PinFile(r,"Assets/Editor/CityCompletion20261115/NeonC2AccessProposalPreflight.cs");
            var bank=AssetDatabase.LoadAssetAtPath<NeonMapBuildingVariantsBank>(Candidate);Need(bank!=null&&!bank.GeometryReviewed&&!bank.PhysicalEnvelopesReviewed&&bank.GeometrySha256==ExpectedGeometry,"Explicit old unpublished candidate required");
            var hashMethod=typeof(NeonMapBuildingVariantsBake).GetMethod("BankHash",BindingFlags.Static|BindingFlags.NonPublic);Need(hashMethod!=null&&(string)hashMethod.Invoke(null,new object[]{bank})==bank.GeometrySha256,"Old immutable complete-data digest changed");
            r.oldCandidateGeometry=bank.GeometrySha256;r.oldCandidateProducer=bank.SourceProducerSha256;r.currentProducer=Producer(r,false);
            Need(Producer(r,true)==bank.SourceProducerSha256,"Original producer cannot be reconstructed from EXACTLY the three Editor access changes, separately bound Lawn QA literal and exact previous vegetation source; no building/access geometry change is permitted");r.originalProducerReconstructed=true;
            foreach(var p in AllowedBefore())PinFile(r,p.Value);
            PinFile(r,Candidate);PinFile(r,"Assets/Resources/NeonMapBuildingVariants/Bank.asset");PinFile(r,"Assets/Resources/NeonMap/UrbanLayout.json");PinFile(r,"Assets/Resources/NeonMap/MasterPlan.txt");PinFile(r,Plan);
            foreach(var input in bank.InputProofs){string p=Path.Combine(bank.GenerationPath,input.RelativePath);Need(Hash(p)==input.Sha256,"Old immutable source/proof changed: "+p);PinFile(r,p);}
            var lodHash=typeof(NeonMapBuildingVariantsBake).GetMethod("LodHash",BindingFlags.Static|BindingFlags.NonPublic);Need(lodHash!=null,"Original pure native LOD fingerprint routine missing");
            foreach(var t in bank.Templates)
            {
                string p=AssetDatabase.GetAssetPath(t.Prefab),model=bank.GenerationPath+"/Models/"+t.Id+".glb";Need(Hash(p)==t.PrefabContentSha256&&Hash(model)==t.SourceSha256,"Actual persistent source prefab/model changed");PinFile(r,p);PinFile(r,model);PinDependencies(r,p);PinDependencies(r,model);
                var solids=t.Prefab.GetComponentsInChildren<Collider>(true);Need(solids.Length==1&&solids[0] is BoxCollider,"Actual source solid kind/count changed");var box=(BoxCollider)solids[0];Need(box.enabled&&!box.isTrigger&&box.transform==t.Prefab.transform&&Same(box.center,t.BoundsCenter)&&Same(box.size,t.Size),"Actual source solid bounds/transform changed");
                var group=t.Prefab.GetComponent<LODGroup>();Need(group!=null,"Actual source LODGroup missing");var lods=group.GetLODs();Need(lods.Length==3,"Actual three source LODs required");var renderers=new HashSet<Renderer>();bool first=true;Vector3 lo=default,hi=default;
                for(int i=0;i<3;i++){Need((string)lodHash.Invoke(null,new object[]{t.Prefab.transform,lods[i].renderers})==t.LodMeshHashes[i],"Actual imported vertices/UV/PBR/transforms differ from original native fingerprint");foreach(var renderer in lods[i].renderers){Need(renderer!=null&&renderers.Add(renderer)&&renderer.transform.IsChildOf(t.Prefab.transform),"Actual unique LOD renderer ownership changed");var filter=renderer.GetComponent<MeshFilter>();Need(filter!=null&&filter.sharedMesh!=null,"Actual source mesh missing");var matrix=t.Prefab.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;foreach(var vertex in filter.sharedMesh.vertices){var v=matrix.MultiplyPoint3x4(vertex);if(first){lo=hi=v;first=false;}else{lo=Vector3.Min(lo,v);hi=Vector3.Max(hi,v);}}}}
                Need(!first&&renderers.Count==t.Prefab.GetComponentsInChildren<Renderer>(true).Length&&Same(hi-lo,t.Size)&&Same((lo+hi)*.5f,t.BoundsCenter),"Actual all-LOD bounds differ from old physical container");
            }
            r.planSha256=Hash(Plan);Need(r.planSha256==ExpectedPlan,"Exact authored UNAPPROVED proposal changed");var inputPlan=JsonUtility.FromJson<NeonMapBuildingPhysicalEnvelopeBake.ReservationInput>(File.ReadAllText(Plan));Need(inputPlan!=null&&inputPlan.features!=null&&inputPlan.features.Length==3883&&inputPlan.mapSha256==bank.MapSha256&&inputPlan.buildingSha256==bank.BuildingSha256,"Explicit original-identity exterior proposal missing");Need(Hash(inputPlan.originalPlanPath)==inputPlan.originalPlanSha256&&inputPlan.originalPlanSha256==bank.PhysicalOriginalAccessPlanSha256,"Original feature identity source changed");PinFile(r,inputPlan.originalPlanPath);
            using(NeonMapBuildingVariants.UseAuditCandidate(bank))
            {
                var originals=new Dictionary<string,NeonMapParcelFrontageBank.Feature>(StringComparer.Ordinal);foreach(var f in inputPlan.features)Need(originals.TryAdd(f.id,f),"Duplicate authored feature");
                var failures=new Dictionary<string,PriorRow>(StringComparer.Ordinal);foreach(var row in prior.rows)if(!row.passed){Need(row.proof?.owner!=null&&failures.TryAdd(row.id,row),"Invalid/duplicate genuine failed feature");}Need(failures.Count==28,"Exact all28failed target inventory required");
                var changed=new ChangedFeatures{inputPlanSha256=ExpectedPlan,priorFailedNativeReportSha256=ExpectedPrior};
                var targetIds=new List<string>(failures.Keys);targetIds.Sort(StringComparer.Ordinal);
                foreach(string id in targetIds)
                {
                    Need(originals.TryGetValue(id,out var original)&&original.kind=="doorstep-apron","All actual failed IDs must be existing original aprons");SearchRow row;
                    try{row=Search(NeonMapUrbanLayout.Shared,original,failures[id]);}catch(Exception error){row=new SearchRow{id=id,buildingId=original.buildingId,original=original,priorError=failures[id].error,error=error.ToString()};}
                    r.rows.Add(row);r.tested++;
                    if(row.solved){r.solved++;originals[id]=row.proposed;changed.features.Add(row.proposed);}else r.failed++;
                    Debug.Log("ACTUAL ACCESS DESIGN "+r.tested+"/28 solved="+r.solved+" nativeAttempts="+row.nativeAttempts+" "+row.id);
                }
                Need(r.tested==28&&r.rows.Count==28,"No genuine failed ID may be omitted");
                // Preserve complete order and every non-target feature, even if
                // one target remains unavailable. The output stays UNAPPROVED.
                for(int i=0;i<inputPlan.features.Length;i++)inputPlan.features[i]=originals[inputPlan.features[i].id];r.changedFeatureCount=changed.features.Count;
                Directory.CreateDirectory(NativeRoot);r.newPlanPath=NativeRoot+"/Physical-Reservations-Search.UNAPPROVED.json";File.WriteAllText(r.newPlanPath,JsonUtility.ToJson(DerivedPlan(inputPlan,r),true),new UTF8Encoding(false));r.newPlanSha256=Hash(r.newPlanPath);
                File.WriteAllText(NativeRoot+"/Changed-Apron-Features.UNAPPROVED.json",JsonUtility.ToJson(changed,true),new UTF8Encoding(false));
            }
            r.completed=true;r.allTestedAccessFeaturesClear=r.failed==0&&r.solved==28;

        }
        catch(Exception e){r.error=e.ToString();Debug.LogException(e);}
        finally
        {
            NeonExactRoadWorld.AuditForce=force;r.protectedInputsUnchanged=true;foreach(var p in r.pins){p.after=Hash(p.path);if(p.before!=p.after)r.protectedInputsUnchanged=false;}
            r.finishedUtc=DateTime.UtcNow.ToString("o");Directory.CreateDirectory(Path.GetDirectoryName(Output));File.WriteAllText(Output,JsonUtility.ToJson(r,true),new UTF8Encoding(false));
        }
        EditorApplication.Exit(r.completed&&r.protectedInputsUnchanged&&r.allTestedAccessFeaturesClear?0:1);
    }
}
#endif
