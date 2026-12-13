#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor.SceneManagement;

// Owner-bound frontage is model-geometry dependent. Full-body front bounds are
// conservative; no visible door locator is invented. Native SAT is mandatory.
public static class NeonMapParcelAccessGeometry
{
    [Serializable] public sealed class SmokePin{public string path,beforeSha256,afterSha256;}
    [Serializable] public sealed class SmokeSample{public string templateId,kind,featureId,buildingId,error;public FrontRecord actual;}
    [Serializable] public sealed class SmokeReport
    {
        public string utc,finishedUtc,planPath,planSha256,visualReplacementGeometrySha256,error;
        public bool passed,protectedInputsUnchanged,bankAndPlanWrites=false;
        public int variantNegativeControls,ownerInteriorNegativeControls,positiveVariantFamilies,positiveOriginalBodies,clearanceBandControls;
        public List<SmokePin> protectedFiles=new List<SmokePin>();public List<SmokeSample> samples=new List<SmokeSample>();
        public string scope="Read-only exact selected model binding controls, actual owner-interior SAT rejection, one extended apron for every actual8 template families and two original-body aprons. Actual source all-LOD/collider front+SAT only; no plan/bank publication, whole-world, Windows or FPS claim.";
    }
    [Serializable] sealed class SmokeHeader{public NeonMapParcelFrontageBank.Pins pins;public NeonMapParcelFrontageBank.Feature[] features;}
    public static void RunControlsSmoke()
    {
        string output=Argument("-neon-parcel-access-smoke-output");if(string.IsNullOrEmpty(output))throw new InvalidOperationException("Explicit Tools-only smoke report output is required");
        output=Path.GetFullPath(output);string tools=Path.GetFullPath("Tools")+Path.DirectorySeparatorChar;
        if(!output.StartsWith(tools,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Smoke report must remain under project Tools");
        var report=new SmokeReport{utc=DateTime.UtcNow.ToString("o"),planPath=Argument("-neon-parcel-access-smoke-plan")??NeonMapParcelFrontageBuilder.DefaultPlan};
        bool force=NeonExactRoadWorld.AuditForce;
        try
        {
            var protectedPaths=new HashSet<string>(StringComparer.Ordinal);
            foreach(string extension in new[]{"*.cs","*.shader","*.hlsl","*.asmdef","*.asmref"})foreach(string p in Directory.GetFiles("Assets",extension,SearchOption.AllDirectories))protectedPaths.Add(p);
            foreach(string p in new[]{report.planPath,"Assets/Resources/NeonMap/MasterPlan.txt","Assets/Resources/NeonMap/ExactRoadBindings.json","Assets/Resources/NeonMap/UrbanLayout.json","Assets/Resources/NeonMapBuildingVariants/Bank.asset","Assets/Resources/NeonMapExternal/Buildings.asset","Assets/OpenWorld/NeonDistrictOpenWorld.unity","Packages/manifest.json","Packages/packages-lock.json"})protectedPaths.Add(p);
            foreach(string p in protectedPaths)report.protectedFiles.Add(new SmokePin{path=p,beforeSha256=FileHash(p)});
            report.planSha256=FileHash(report.planPath);var plan=JsonUtility.FromJson<SmokeHeader>(File.ReadAllText(report.planPath));
            NeonExactRoadWorld.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();
            // Fail before Shared can select any fresh/unreviewed preparation.
            NeonMapUrbanLayout.ValidateReviewedBakeDocument(File.ReadAllText("Assets/Resources/NeonMap/UrbanLayout.json"));
            var layout=NeonMapUrbanLayout.Shared;NeonMapBuildingVariants.Prepare();report.visualReplacementGeometrySha256=NeonMapBuildingVariants.SelectedGeometryHash;
            if(plan?.pins==null||plan.pins.visualReplacementGeometrySha256!=report.visualReplacementGeometrySha256)throw new InvalidOperationException("Smoke plan geometry pin differs from actual published selection");
            ValidateControls(layout,out report.variantNegativeControls,out report.ownerInteriorNegativeControls);report.clearanceBandControls=LastBandControlCount;
            var physicalBank=Resources.Load<NeonMapBuildingVariantsBank>(NeonMapBuildingVariantsBank.ResourcePath);bool sharedPhysical=NeonMapBuildingPhysicalEnvelope.Enabled(physicalBank);
            int expectedFamilies=sharedPhysical?NeonRealBuildingQaInput.ActiveAssignedFamilyIds(physicalBank).Length:8;
            if(sharedPhysical)report.scope="Schema1 actual shared physical source: one exterior apron for every currently assigned model family, two original body kinds and actual rejection/SAT controls. No legacy-eight restamp, Windows, interiors or FPS approval.";
            var testedFamilies=new HashSet<string>(StringComparer.Ordinal);var originalKinds=new HashSet<bool>();
            foreach(var feature in plan.features)
            {
                if(feature.kind!="doorstep-apron")continue;NeonMapUrbanLayout.Building owner=null;
                foreach(var b in layout.Buildings)if(b.Id==feature.buildingId){owner=b;break;}if(owner==null)throw new InvalidOperationException("Smoke owner missing: "+feature.buildingId);
                bool replacement=NeonMapBuildingVariants.TryGet(owner,out var template,out _);
                if(replacement)
                {
                    if(testedFamilies.Contains(template.Id))continue;
                    float inner=Vector2.Dot(feature.center-owner.Center,owner.Front)-feature.size.y*.5f;
                    if(!sharedPhysical&&inner>=owner.Size.y*.5f-.001f)continue; // Require an actual inward-extended sample.
                }
                else if(originalKinds.Contains(owner.ExternalModel))continue;
                var sample=new SmokeSample{templateId=replacement?template.Id:null,kind=replacement?"actual-extended-variant":"original-body",featureId=feature.id,buildingId=owner.Id};report.samples.Add(sample);
                sample.error=Check(owner,feature,out _,out _,out var actual);sample.actual=actual;
                if(sample.error!=null||actual==null||!actual.actualFrontPassed||!actual.actualSatPassed)throw new InvalidOperationException("Positive actual owner/front/SAT smoke failed: "+feature.id+" / "+sample.error);
                if(replacement){testedFamilies.Add(template.Id);report.positiveVariantFamilies++;}else{originalKinds.Add(owner.ExternalModel);report.positiveOriginalBodies++;}
                if(testedFamilies.Count==expectedFamilies&&originalKinds.Count==2)break;
            }
            if(report.variantNegativeControls!=2||report.ownerInteriorNegativeControls!=1||report.positiveVariantFamilies!=expectedFamilies||report.positiveOriginalBodies!=2||report.clearanceBandControls!=4)throw new InvalidOperationException("Nonvacuous smoke needs2 stale/missing variant negatives,1 actual interior SAT negative,8 actual extended families and2 original body kinds");
            report.passed=true;
        }
        catch(Exception e){report.error=e.ToString();report.passed=false;Debug.LogException(e);}
        finally
        {
            NeonExactRoadWorld.AuditForce=force;report.protectedInputsUnchanged=true;
            foreach(var pin in report.protectedFiles){pin.afterSha256=File.Exists(pin.path)?FileHash(pin.path):null;if(pin.afterSha256!=pin.beforeSha256)report.protectedInputsUnchanged=false;}
            if(!report.protectedInputsUnchanged)report.passed=false;report.finishedUtc=DateTime.UtcNow.ToString("o");Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(report,true));
        }
        Debug.Log("PARCEL ACCESS MODEL-FRONT SMOKE "+(report.passed?"PASS":"FAIL")+" variants="+report.positiveVariantFamilies+" originals="+report.positiveOriginalBodies+" negatives="+(report.variantNegativeControls+report.ownerInteriorNegativeControls));
        if(Application.isBatchMode)UnityEditor.EditorApplication.Exit(report.passed?0:1);else if(!report.passed)throw new InvalidOperationException(report.error??"Protected input changed during smoke");
    }
    [Serializable] public sealed class AccessFrontMeasurement
    {
        public string id,buildingId,kind,quarter,checkResult,error;
        public Vector2 center,size,ownerCenter,ownerFront;public float yaw,ownerYaw,expandedMinFront;
        public int[] ownerPoseFloatBits,featurePoseFloatBits;public int expandedMinFrontBits;
        public bool measurementValid,satPerformed=false;public FrontRecord actual;
    }
    [Serializable] public sealed class AccessFrontMeasurementReport
    {
        public string utc,finishedUtc,planPath,planSha256,visualReplacementGeometrySha256,error;
        public bool completed,validMeasurements,protectedInputsUnchanged,notPavingApproval=true,bankAndPlanWrites=false;
        public int expectedCount,attemptedCount,validCount,variantNegativeControls,ownerInteriorNegativeControls,clearanceBandControls;
        public List<SmokePin> protectedFiles=new List<SmokePin>();public List<AccessFrontMeasurement> measurements=new List<AccessFrontMeasurement>();
        public string scope="ALL2649 new access features measured from actual selected all-LOD/solid-collider geometry with exact pedestrian-band clipping. Ordinary front failures retain measurements. Per-feature SAT is not run; these measurements are not paving acceptance. Unsupported/nonfinite/missing witnesses invalidate the complete measurement set. No bank/plan/source writes.";
    }
    public static void RunMeasureAccessFronts()
    {
        string output=Argument("-neon-parcel-access-measure-output");if(string.IsNullOrEmpty(output))throw new InvalidOperationException("Explicit Tools-only access measurement output required");
        output=Path.GetFullPath(output);if(!output.StartsWith(Path.GetFullPath("Tools")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Access measurements must remain under project Tools");
        var report=new AccessFrontMeasurementReport{utc=DateTime.UtcNow.ToString("o"),planPath=Argument("-neon-parcel-access-measure-plan")??NeonMapParcelFrontageBuilder.DefaultPlan};bool force=NeonExactRoadWorld.AuditForce;
        try
        {
            var paths=new HashSet<string>(StringComparer.Ordinal);
            foreach(string extension in new[]{"*.cs","*.shader","*.hlsl","*.asmdef","*.asmref"})foreach(string p in Directory.GetFiles("Assets",extension,SearchOption.AllDirectories))paths.Add(p);
            foreach(string p in new[]{report.planPath,"Assets/Resources/NeonMap/MasterPlan.txt","Assets/Resources/NeonMap/ExactRoadBindings.json","Assets/Resources/NeonMap/UrbanLayout.json","Assets/Resources/NeonMapBuildingVariants/Bank.asset","Assets/Resources/NeonMapExternal/Buildings.asset","Assets/OpenWorld/NeonDistrictOpenWorld.unity","Packages/manifest.json","Packages/packages-lock.json"})paths.Add(p);
            foreach(string p in paths)report.protectedFiles.Add(new SmokePin{path=p,beforeSha256=FileHash(p)});
            report.planSha256=FileHash(report.planPath);var plan=JsonUtility.FromJson<SmokeHeader>(File.ReadAllText(report.planPath));
            NeonExactRoadWorld.AuditForce=true;NeonExactRoadProfiles.PrepareAcceptedBake();NeonMapUrbanLayout.ValidateReviewedBakeDocument(File.ReadAllText("Assets/Resources/NeonMap/UrbanLayout.json"));
            var layout=NeonMapUrbanLayout.Shared;NeonMapBuildingVariants.Prepare();report.visualReplacementGeometrySha256=NeonMapBuildingVariants.SelectedGeometryHash;
            if(plan?.pins==null||plan.pins.visualReplacementGeometrySha256!=report.visualReplacementGeometrySha256||plan.features.Length!=6246)throw new InvalidOperationException("Complete unchanged PlanB6246 with matching actual model geometry required");
            ValidateControls(layout,out report.variantNegativeControls,out report.ownerInteriorNegativeControls);report.clearanceBandControls=LastBandControlCount;
            var owners=new Dictionary<string,NeonMapUrbanLayout.Building>(StringComparer.Ordinal);foreach(var b in layout.Buildings)if(b.Placed)owners.Add(b.Id,b);
            foreach(var f in plan.features)if(f.kind=="doorstep-apron"||f.kind=="entry-approach"||f.kind=="loading-court")report.expectedCount++;
            if(report.expectedCount!=2649)throw new InvalidOperationException("All2649 new access records must be measured");
            foreach(var f in plan.features)
            {
                if(f.kind!="doorstep-apron"&&f.kind!="entry-approach"&&f.kind!="loading-court")continue;
                var m=new AccessFrontMeasurement{id=f.id,buildingId=f.buildingId,kind=f.kind,quarter=f.quarter,center=f.center,size=f.size,yaw=f.yaw,featurePoseFloatBits=new[]{FloatBits(f.center.x),FloatBits(f.center.y),FloatBits(f.size.x),FloatBits(f.size.y),FloatBits(f.yaw)}};report.measurements.Add(m);report.attemptedCount++;
                try
                {
                    if(!owners.TryGetValue(f.buildingId,out var owner)||owner.ParcelId!=f.parcelId)throw new InvalidOperationException("Measurement actual owner/parcel missing");m.ownerCenter=owner.Center;m.ownerFront=owner.Front;m.ownerYaw=owner.Yaw;m.ownerPoseFloatBits=new[]{FloatBits(owner.Center.x),FloatBits(owner.Center.y),FloatBits(owner.Front.x),FloatBits(owner.Front.y),FloatBits(owner.Yaw)};
                    m.expandedMinFront=float.PositiveInfinity;foreach(var p in NeonMapParcelFrontageBuilder.Rectangle(f.center,f.size,f.yaw,.18f))m.expandedMinFront=Mathf.Min(m.expandedMinFront,Vector2.Dot(p-owner.Center,owner.Front));m.expandedMinFrontBits=FloatBits(m.expandedMinFront);
                    // Exact same native front extraction and guard as Check;
                    // measurement mode skips only the later per-feature SAT.
                    m.checkResult=CheckCore(owner,f,true,out _,out _,out var actual,true);m.actual=actual;
                    bool ordinaryFrontFailure=m.checkResult=="local access crosses actual all-LOD/collider pedestrian-band front halfspace";
                    m.measurementValid=(m.checkResult==null||ordinaryFrontFailure)&&actual!=null&&actual.clearanceBandWitnessVertices>0&&float.IsFinite(actual.actualClearanceBandFront)&&float.IsFinite(actual.actualAllLodAndColliderFront)&&float.IsFinite(actual.pedestrianBandLow)&&float.IsFinite(actual.pedestrianBandHigh)&&float.IsFinite(m.expandedMinFront)&&actual.visualReplacementGeometrySha256==report.visualReplacementGeometrySha256;
                    if(m.measurementValid)report.validCount++;else m.error="Actual source front witness missing/unsupported/nonfinite: "+m.checkResult;
                }
                catch(Exception e){m.measurementValid=false;m.error=e.ToString();}
                if(report.attemptedCount%100==0)Debug.Log("ACCESS FRONT MEASUREMENT "+report.attemptedCount+"/2649 valid="+report.validCount);
            }
            report.validMeasurements=report.attemptedCount==2649&&report.validCount==2649&&report.variantNegativeControls==2&&report.ownerInteriorNegativeControls==1&&report.clearanceBandControls==4;
        }
        catch(Exception e){report.error=e.ToString();report.validMeasurements=false;Debug.LogException(e);}
        finally
        {
            NeonExactRoadWorld.AuditForce=force;report.protectedInputsUnchanged=true;
            foreach(var pin in report.protectedFiles){pin.afterSha256=File.Exists(pin.path)?FileHash(pin.path):null;if(pin.beforeSha256!=pin.afterSha256)report.protectedInputsUnchanged=false;}
            if(!report.protectedInputsUnchanged)report.validMeasurements=false;report.completed=true;report.finishedUtc=DateTime.UtcNow.ToString("o");Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(report,true));
        }
        Debug.Log("ACCESS FRONT MEASUREMENT "+(report.validMeasurements?"VALID":"INVALID")+" "+report.validCount+"/"+report.expectedCount+"; NOT PAVING APPROVAL");
        if(Application.isBatchMode)UnityEditor.EditorApplication.Exit(report.validMeasurements?0:1);else if(!report.validMeasurements)throw new InvalidOperationException(report.error??"Incomplete/invalid actual front measurement");
    }
    static int FloatBits(float value)=>BitConverter.ToInt32(BitConverter.GetBytes(value),0);
    static string Argument(string key){var args=Environment.GetCommandLineArgs();for(int i=0;i+1<args.Length;i++)if(args[i]==key)return args[i+1];return null;}
    static string FileHash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    [Serializable] public sealed class FrontRecord
    {
        public string buildingId,featureId,templateId,visualReplacementGeometrySha256;
        public float nominalFront,selectedTemplateFront,actualAllLodAndColliderFront,actualClearanceBandFront,pedestrianBandLow,pedestrianBandHigh;
        public int clearanceBandWitnessVertices;
        public Vector2 featureCenter,featureSize,ownerCenter,ownerFront;public float featureYaw,ownerYaw;
        public int meshTriangles,bodyColliders;
        public bool actualFrontPassed,actualSatPassed;
    }
    public static bool MatchesFeatureProof(NeonMapUrbanLayout.Building owner,NeonMapParcelFrontageBank.Feature feature,FrontRecord proof)
    {
        if(owner==null||feature==null||proof==null||proof.buildingId!=owner.Id||proof.featureId!=feature.id||feature.buildingId!=owner.Id||feature.parcelId!=owner.ParcelId||proof.visualReplacementGeometrySha256!=NeonMapBuildingVariants.SelectedGeometryHash)return false;
        bool Same(Vector2 a,Vector2 b)=>FloatBits(a.x)==FloatBits(b.x)&&FloatBits(a.y)==FloatBits(b.y);
        return Same(proof.featureCenter,feature.center)&&Same(proof.featureSize,feature.size)&&FloatBits(proof.featureYaw)==FloatBits(feature.yaw)&&Same(proof.ownerCenter,owner.Center)&&Same(proof.ownerFront,owner.Front)&&FloatBits(proof.ownerYaw)==FloatBits(owner.Yaw)&&float.IsFinite(proof.actualClearanceBandFront)&&float.IsFinite(proof.pedestrianBandLow)&&float.IsFinite(proof.pedestrianBandHigh)&&proof.clearanceBandWitnessVertices>0;
    }
    [Serializable] public sealed class NeighborRecord
    {
        public string featureId,accessOwnerId,parcelId,buildingId,templateId,visualReplacementGeometrySha256;
        public Vector2 featureCenter,featureSize,buildingCenter,buildingFront;public float featureYaw,buildingYaw,featureMargin,neighborMargin,pedestrianBandLow,pedestrianBandHigh;
        public int prismCorners,meshTriangles,bodyColliders;public bool actualSatPassed;
        public string policy="actual-all-LOD-and-solid-collider-pedestrian-prism; exact oriented clearance-square Minkowski sum; unchanged .08..2.2m vertical band";
    }
    // Convex hull of the exact feature rectangle plus the neighboring body's
    // ORIGINAL oriented clearance square. Inflating along feature axes instead
    // would silently change clearance for unequal building/feature yaw.
    static Vector2[] ClearanceHull(Vector2[] feature,Vector2[] offsets)
    {
        var p=new List<Vector2>();foreach(var a in feature)foreach(var b in offsets){var v=a+b;if(!float.IsFinite(v.x)||!float.IsFinite(v.y))throw new InvalidOperationException("Nonfinite native access-clearance polygon");p.Add(v);}
        p.Sort((a,b)=>{int c=a.x.CompareTo(b.x);return c!=0?c:a.y.CompareTo(b.y);});var unique=new List<Vector2>();foreach(var v in p)if(unique.Count==0||!unique[unique.Count-1].Equals(v))unique.Add(v);
        if(unique.Count<3)throw new InvalidOperationException("Native access-clearance polygon is degenerate");
        double Turn(Vector2 a,Vector2 b,Vector2 c)=>(double)(b.x-a.x)*(c.y-a.y)-(double)(b.y-a.y)*(c.x-a.x);
        var low=new List<Vector2>();foreach(var v in unique){while(low.Count>=2&&Turn(low[low.Count-2],low[low.Count-1],v)<=0)low.RemoveAt(low.Count-1);low.Add(v);}
        var high=new List<Vector2>();for(int i=unique.Count-1;i>=0;i--){var v=unique[i];while(high.Count>=2&&Turn(high[high.Count-2],high[high.Count-1],v)<=0)high.RemoveAt(high.Count-1);high.Add(v);}low.RemoveAt(low.Count-1);high.RemoveAt(high.Count-1);low.AddRange(high);
        if(low.Count<3)throw new InvalidOperationException("Native access-clearance hull has no area");return low.ToArray();
    }
    static void ClearancePrism(Vector2[] polygon,out Vector3[] prism,out Vector3[] edges,out Vector3[] normals,out float low,out float high)
    {
        low=float.PositiveInfinity;high=float.NegativeInfinity;foreach(var p in polygon){float y=NeonExactMapTerrain.SurfaceHeight(p.x,p.y);low=Mathf.Min(low,y+.08f);high=Mathf.Max(high,y+2.2f);}
        if(!float.IsFinite(low)||!float.IsFinite(high)||low>high)throw new InvalidOperationException("Invalid native neighbor pedestrian band");
        int n=polygon.Length;prism=new Vector3[n*2];edges=new Vector3[n+1];normals=new Vector3[n+1];edges[n]=Vector3.up;normals[n]=Vector3.up;
        for(int i=0;i<n;i++){prism[i]=new Vector3(polygon[i].x,low,polygon[i].y);prism[n+i]=new Vector3(polygon[i].x,high,polygon[i].y);var d=polygon[(i+1)%n]-polygon[i];edges[i]=new Vector3(d.x,0,d.y);normals[i]=Vector3.Cross(edges[i],Vector3.up);}
    }
    // Only access features reach this method. The original full-height 2D
    // physical envelope remains the BROAD PHASE, never a clearance approval.
    // Every potential neighbor is rebuilt from the actual selected source;
    // existing complete-axis SAT handles all mesh triangles and solid boxes.
    public static string CheckNeighbor(NeonMapUrbanLayout.Building neighbor,NeonMapParcelFrontageBank.Feature feature,float featureMargin,float neighborMargin,out NeighborRecord proof)
    {
        proof=null;if(neighbor==null||!neighbor.Placed||feature==null||string.IsNullOrEmpty(feature.id)||neighbor.Id==feature.buildingId)return "missing or invalid actual access-neighbor identity";
        if(!float.IsFinite(featureMargin)||!float.IsFinite(neighborMargin)||featureMargin<.18f||neighborMargin<neighbor.FootprintMargin+.25f)return "native access-neighbor clearance margin reduced";
        if(feature.kind!="doorstep-apron"&&feature.kind!="entry-approach"&&feature.kind!="loading-court")return "unsupported actual access-neighbor feature kind";
        NeonMapBuildingVariants.Prepare();string geometry=NeonMapBuildingVariants.SelectedGeometryHash;if(string.IsNullOrEmpty(geometry))return "actual neighbor selected geometry missing";
        proof=new NeighborRecord{featureId=feature.id,accessOwnerId=feature.buildingId,parcelId=feature.parcelId,buildingId=neighbor.Id,visualReplacementGeometrySha256=geometry,featureCenter=feature.center,featureSize=feature.size,featureYaw=feature.yaw,buildingCenter=neighbor.Center,buildingFront=neighbor.Front,buildingYaw=neighbor.Yaw,featureMargin=featureMargin,neighborMargin=neighborMargin};
        if(NeonMapBuildingVariants.TryGet(neighbor,out var template,out _))proof.templateId=template.Id;
        var polygon=ClearanceHull(NeonMapParcelFrontageBuilder.Rectangle(feature.center,feature.size,feature.yaw,featureMargin),NeonMapParcelFrontageBuilder.Rectangle(Vector2.zero,Vector2.zero,neighbor.Yaw,neighborMargin));
        ClearancePrism(polygon,out var prism,out var edges,out var normals,out float low,out float high);proof.prismCorners=polygon.Length;proof.pedestrianBandLow=low;proof.pedestrianBandHigh=high;
        Scene scene=default;GameObject holder=null;int triangles=0,boxes=0;
        try
        {
            scene=EditorSceneManager.NewPreviewScene();holder=new GameObject("TEMP actual native access neighbor SAT");SceneManager.MoveGameObjectToScene(holder,scene);
            if(NeonMapUrbanLayout.BuildSourceBuilding(holder.transform,neighbor)==null)return "actual access neighbor source missing";
            foreach(var collider in holder.GetComponentsInChildren<Collider>(true))
            {
                if(!collider.enabled||collider.isTrigger)continue;
                if(collider is BoxCollider box){boxes++;var p=BoxCorners(box);var e=new[]{p[1]-p[0],p[2]-p[0],p[4]-p[0]};var n=new[]{Vector3.Cross(e[0],e[1]),Vector3.Cross(e[0],e[2]),Vector3.Cross(e[1],e[2])};if(Intersects(prism,edges,normals,p,e,n))return "access clearance prism intersects actual neighbor BoxCollider "+neighbor.Id+" / "+box.name;}
                else if(collider is MeshCollider mesh&&mesh.sharedMesh!=null){string reason=Mesh(mesh.sharedMesh,mesh.transform,prism,edges,normals,ref triangles);if(reason!=null)return "actual neighbor "+neighbor.Id+" collider "+reason;}
                else return "unsupported solid access neighbor collider "+collider.GetType().Name;
            }
            foreach(var filter in holder.GetComponentsInChildren<MeshFilter>(true))if(filter.sharedMesh!=null&&filter.GetComponent<Renderer>()!=null){string reason=Mesh(filter.sharedMesh,filter.transform,prism,edges,normals,ref triangles);if(reason!=null)return "actual neighbor "+neighbor.Id+" all-LOD mesh "+reason;}
            if(holder.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length!=0)return "unsupported animated access-neighbor mesh";
            if(triangles==0||boxes==0)return "actual access-neighbor mesh/body witness missing";
            if(NeonMapBuildingVariants.SelectedGeometryHash!=geometry)return "actual access-neighbor selection changed during native proof";
            proof.actualSatPassed=true;return null;
        }
        finally{proof.meshTriangles=triangles;proof.bodyColliders=boxes;if(holder!=null)UnityEngine.Object.DestroyImmediate(holder);if(scene.IsValid())EditorSceneManager.ClosePreviewScene(scene);}
    }
    public static int LastNeighborBandControlCount{get;private set;}
    public static void ValidateNeighborBandControls()
    {
        LastNeighborBandControlCount=0;
        var a=NeonMapParcelFrontageBuilder.Rectangle(Vector2.zero,new Vector2(2,1),25,.18f);var b=NeonMapParcelFrontageBuilder.Rectangle(Vector2.zero,Vector2.zero,73,.43f);var hull=ClearanceHull(a,b);
        foreach(var x in a)foreach(var y in b)for(int i=0;i<hull.Length;i++){var edge=hull[(i+1)%hull.Length]-hull[i];var p=x+y-hull[i];if((double)edge.x*p.y-(double)edge.y*p.x < -.00001)throw new InvalidOperationException("Oriented native clearance square lost a Minkowski corner");}LastNeighborBandControlCount++;
        // Controlled mathematical SAT cases are not source/native mesh proof.
        var prism=new Vector3[hull.Length*2];var edges=new Vector3[hull.Length+1];var normals=new Vector3[hull.Length+1];edges[hull.Length]=normals[hull.Length]=Vector3.up;
        for(int i=0;i<hull.Length;i++){prism[i]=new Vector3(hull[i].x,.08f,hull[i].y);prism[i+hull.Length]=new Vector3(hull[i].x,2.2f,hull[i].y);var d=hull[(i+1)%hull.Length]-hull[i];edges[i]=new Vector3(d.x,0,d.y);normals[i]=Vector3.Cross(edges[i],Vector3.up);}
        foreach(var test in new[]{new Vector4(0,3.2f,0,0),new Vector4(0,1.4f,0,1),new Vector4(0,-1,0,0),new Vector4(10000,1,0,0)}){var t=new[]{new Vector3(test.x-2,test.y,-2),new Vector3(test.x+2,test.y,-2),new Vector3(test.x,test.y,2)};bool hit=Intersects(prism,edges,normals,t,TriangleEdges(t),new[]{Vector3.up});if(hit!=(test.w==1))throw new InvalidOperationException("Native neighbor prism roof/canopy/outside SAT control failed");LastNeighborBandControlCount++;}
        var crossing=new[]{new Vector3(-2,-1,0),new Vector3(2,3,0),new Vector3(0,3,2)};if(!Intersects(prism,edges,normals,crossing,TriangleEdges(crossing),new[]{Vector3.Cross(crossing[1]-crossing[0],crossing[2]-crossing[0])}))throw new InvalidOperationException("Native neighbor vertical crossing was missed");LastNeighborBandControlCount++;
    }

    public static string FrontLimit(NeonMapUrbanLayout.Building owner,out float front,out string templateId)
    {
        front=0;templateId=null;if(owner==null||!owner.Placed)return "missing placed owner";
        NeonMapBuildingVariants.Prepare();if(string.IsNullOrEmpty(NeonMapBuildingVariants.SelectedGeometryHash))return "missing selected model geometry";
        var physical=NeonMapBuildingPhysicalEnvelope.For(owner);front=physical.LocalFront;
        if(NeonReferenceWorldRevision.Enabled){if(!owner.ExternalModel)return "reference owner must use a measured modern source";templateId=owner.SourceAssetId;return null;}
        if(NeonMapBuildingVariants.TryGet(owner,out var template,out var assignment))
        {
            templateId=template.Id;
            if(template.Front!=Vector3.forward||!float.IsFinite(assignment.Scale)||assignment.Scale<=0)return "untrusted model front/scale";
            front=(template.BoundsCenter.z+template.Size.z*.5f)*assignment.Scale;
            if(!float.IsFinite(front)||front>physical.LocalFront+.001f)return "actual model front exceeds saved body envelope";
        }
        return null;
    }
    public static void ValidateControls(NeonMapUrbanLayout layout,out int variantNegative,out int ownerInteriorNegative)
    {
        variantNegative=ownerInteriorNegative=0;ValidateBandControls();NeonMapBuildingVariants.Prepare();string current=NeonMapBuildingVariants.SelectedGeometryHash;
        var fake=ScriptableObject.CreateInstance<NeonMapParcelFrontageBank>();
        try
        {
            fake.visualReplacementGeometrySha256=current;if(!NeonMapParcelFrontageBank.MatchesVisualGeometry(fake,current))throw new InvalidOperationException("Current variant binding positive control failed");
            fake.visualReplacementGeometrySha256="";if(NeonMapParcelFrontageBank.MatchesVisualGeometry(fake,current))throw new InvalidOperationException("Missing variant binding was accepted");variantNegative++;
            fake.visualReplacementGeometrySha256=current==new string('0',64)?new string('1',64):new string('0',64);if(NeonMapParcelFrontageBank.MatchesVisualGeometry(fake,current))throw new InvalidOperationException("Stale variant binding was accepted");variantNegative++;
        }
        finally{UnityEngine.Object.DestroyImmediate(fake);}
        NeonMapUrbanLayout.Building owner=null;
        foreach(var b in layout.Buildings)if(b.Placed&&(NeonReferenceWorldRevision.Enabled?b.ExternalModel:NeonMapBuildingVariants.TryGet(b,out _,out _))){owner=b;break;}
        if(owner==null)throw new InvalidOperationException("Actual replacement owner negative-control source missing");
        var crossing=new NeonMapParcelFrontageBank.Feature{id="negative-owner-interior",parcelId=owner.ParcelId,buildingId=owner.Id,kind="doorstep-apron",center=owner.Center,size=new Vector2(.2f,.2f),yaw=owner.Yaw,plants=Array.Empty<NeonMapParcelFrontageBank.Plant>()};
        // Do not let the front-plane check stand in for the actual SAT control.
        string reason=CheckCore(owner,crossing,false,out _,out int boxes,out _);
        if(reason==null||boxes==0||!reason.Contains("actual owner BoxCollider"))throw new InvalidOperationException("Actual source owner-interior SAT rejection control failed: "+reason);
        ownerInteriorNegative++;
    }
    public static string Check(NeonMapUrbanLayout.Building owner,NeonMapParcelFrontageBank.Feature feature,out int triangles,out int boxes,out FrontRecord proof)
        =>CheckCore(owner,feature,true,out triangles,out boxes,out proof);
    // Read-only actual source measurement, never paving/SAT acceptance.
    public static string MeasurePhysicalFront(NeonMapUrbanLayout.Building owner,NeonMapParcelFrontageBank.Feature feature,out FrontRecord proof)
        =>CheckCore(owner,feature,true,out _,out _,out proof,true);
    static string CheckCore(NeonMapUrbanLayout.Building owner,NeonMapParcelFrontageBank.Feature feature,bool frontGate,out int triangles,out int boxes,out FrontRecord proof,bool measureOnly=false)
    {
        triangles=boxes=0;proof=null;
        if(owner==null||!owner.Placed||owner.ParcelId!=feature.parcelId)return "missing or mismatched local-access owner";
        string frontReason=FrontLimit(owner,out float selectedFront,out string templateId);if(frontReason!=null)return frontReason;
        proof=new FrontRecord{buildingId=owner.Id,featureId=feature.id,templateId=templateId,visualReplacementGeometrySha256=NeonMapBuildingVariants.SelectedGeometryHash,nominalFront=owner.Size.y*.5f,selectedTemplateFront=selectedFront,featureCenter=feature.center,featureSize=feature.size,featureYaw=feature.yaw,ownerCenter=owner.Center,ownerFront=owner.Front,ownerYaw=owner.Yaw};
        var corners=NeonMapParcelFrontageBuilder.Rectangle(feature.center,feature.size,feature.yaw,.04f);
        float low=float.PositiveInfinity,high=float.NegativeInfinity;
        foreach(var p in corners){float y=NeonExactMapTerrain.SurfaceHeight(p.x,p.y);low=Mathf.Min(low,y+.08f);high=Mathf.Max(high,y+2.2f);}
        if(!float.IsFinite(low)||!float.IsFinite(high)||low>high)return "invalid actual pedestrian vertical band";
        var prism=new Vector3[8];for(int i=0;i<4;i++){prism[i]=new Vector3(corners[i].x,low,corners[i].y);prism[i+4]=new Vector3(corners[i].x,high,corners[i].y);}
        var edges=new[]{prism[1]-prism[0],prism[3]-prism[0],Vector3.up};
        var normals=new[]{Vector3.Cross(edges[0],edges[1]),Vector3.Cross(edges[0],edges[2]),Vector3.Cross(edges[1],edges[2])};
        var center=(prism[0]+prism[6])*.5f;var control=new[]{center+Vector3.right*.1f,center+Vector3.forward*.1f,center-Vector3.right*.1f};
        if(!Intersects(prism,edges,normals,control,TriangleEdges(control),new[]{Vector3.up}))return "owner access positive SAT control failed";
        for(int i=0;i<3;i++)control[i]+=Vector3.right*100000;
        if(Intersects(prism,edges,normals,control,TriangleEdges(control),new[]{Vector3.up}))return "owner access negative SAT control failed";
        Scene scene=default;GameObject holder=null;
        try
        {
            scene=EditorSceneManager.NewPreviewScene();holder=new GameObject("TEMP actual owner front and SAT proof");SceneManager.MoveGameObjectToScene(holder,scene);
            var built=NeonMapUrbanLayout.BuildSourceBuilding(holder.transform,owner);if(built==null)return "actual local-access source owner missing";
            if(measureOnly&&holder.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length!=0)return "unsupported animated owner geometry in front measurement";
            float actualFront=float.NegativeInfinity,bandFront=float.NegativeInfinity;int bandWitnesses=0;
            void Project(Vector3 p){RequireFinite(p);actualFront=Mathf.Max(actualFront,Vector2.Dot(new Vector2(p.x,p.z)-owner.Center,owner.Front));}
            void ProjectBand(Vector3 p){RequireFinite(p);bandFront=Mathf.Max(bandFront,Vector2.Dot(new Vector2(p.x,p.z)-owner.Center,owner.Front));bandWitnesses++;}
            // Full-height evidence is retained. The access halfspace uses only
            // exact triangle/12-edge box intersections with this same SAT band.
            foreach(var filter in holder.GetComponentsInChildren<MeshFilter>(true))if(filter.sharedMesh!=null&&filter.GetComponent<Renderer>()!=null)ReadFrontMesh(filter.sharedMesh,filter.transform,low,high,Project,ProjectBand);
            foreach(var collider in holder.GetComponentsInChildren<Collider>(true))
            {
                if(!collider.enabled||collider.isTrigger)continue;
                if(collider is BoxCollider box){var p=BoxCorners(box);foreach(var v in p)Project(v);ProjectBoxBand(p,low,high,ProjectBand);}
                else if(collider is MeshCollider mesh&&mesh.sharedMesh!=null)ReadFrontMesh(mesh.sharedMesh,mesh.transform,low,high,Project,ProjectBand);
                else return "unsupported solid owner collider "+collider.GetType().Name;
            }
            if(!float.IsFinite(actualFront))return "actual all-LOD/collider full-height front witness missing";
            proof.actualAllLodAndColliderFront=actualFront;proof.pedestrianBandLow=low;proof.pedestrianBandHigh=high;proof.clearanceBandWitnessVertices=bandWitnesses;
            if(!float.IsFinite(bandFront)||bandWitnesses==0)return "actual all-LOD/collider pedestrian-band front witness missing";
            proof.actualClearanceBandFront=bandFront;
            if(frontGate)foreach(var p in NeonMapParcelFrontageBuilder.Rectangle(feature.center,feature.size,feature.yaw,.18f))if(Vector2.Dot(p-owner.Center,owner.Front)<bandFront+.02f)return "local access crosses actual all-LOD/collider pedestrian-band front halfspace";
            proof.actualFrontPassed=true;
            if(measureOnly)return null; // Read-only front measurement; never SAT/paving approval.
            foreach(var collider in holder.GetComponentsInChildren<Collider>(true))
            {
                if(!collider.enabled||collider.isTrigger)continue;
                if(collider is BoxCollider box)
                {
                    boxes++;var p=BoxCorners(box);var e=new[]{p[1]-p[0],p[2]-p[0],p[4]-p[0]};var n=new[]{Vector3.Cross(e[0],e[1]),Vector3.Cross(e[0],e[2]),Vector3.Cross(e[1],e[2])};
                    if(Intersects(prism,edges,normals,p,e,n))return "local-access prism intersects actual owner BoxCollider "+box.name;
                }
                else if(collider is MeshCollider mesh&&mesh.sharedMesh!=null){string reason=Mesh(mesh.sharedMesh,mesh.transform,prism,edges,normals,ref triangles);if(reason!=null)return "owner collider "+reason;}
                else return "unsupported solid owner collider "+collider.GetType().Name;
            }
            foreach(var filter in holder.GetComponentsInChildren<MeshFilter>(true))
            {
                if(filter.sharedMesh==null||filter.GetComponent<Renderer>()==null)continue;
                string reason=Mesh(filter.sharedMesh,filter.transform,prism,edges,normals,ref triangles);if(reason!=null)return "owner all-LOD mesh "+reason;
            }
            if(holder.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length!=0)return "unsupported animated owner mesh";
            if(triangles==0||boxes==0)return "actual local-access source mesh/body witness missing";
            proof.actualSatPassed=true;return null;
        }
        finally{if(proof!=null){proof.meshTriangles=triangles;proof.bodyColliders=boxes;}if(holder!=null)UnityEngine.Object.DestroyImmediate(holder);if(scene.IsValid())EditorSceneManager.ClosePreviewScene(scene);}
    }
    public static int LastBandControlCount {get;private set;}
    static void RequireFinite(Vector3 p)
    {if(!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z))throw new InvalidOperationException("Nonfinite actual owner geometry in pedestrian-band projection");}
    static void ReadFrontMesh(Mesh mesh,Transform owner,float low,float high,Action<Vector3> full,Action<Vector3> band)
    {
        var local=mesh.vertices;var world=new Vector3[local.Length];
        for(int i=0;i<world.Length;i++){world[i]=owner.TransformPoint(local[i]);RequireFinite(world[i]);full(world[i]);}
        var indices=mesh.triangles;
        for(int i=0;i+2<indices.Length;i+=3)ProjectTriangleBand(new[]{world[indices[i]],world[indices[i+1]],world[indices[i+2]]},low,high,band);
    }
    static void ProjectTriangleBand(Vector3[] triangle,float low,float high,Action<Vector3> project)
    {
        foreach(var p in triangle)RequireFinite(p);
        float min=Mathf.Min(triangle[0].y,triangle[1].y,triangle[2].y),max=Mathf.Max(triangle[0].y,triangle[1].y,triangle[2].y);
        if(max<low||min>high)return;
        if(min>=low&&max<=high){foreach(var p in triangle)project(p);return;}
        var clipped=ClipY(new List<Vector3>(triangle),low,true);clipped=ClipY(clipped,high,false);
        foreach(var p in clipped)project(p);
    }
    static List<Vector3> ClipY(List<Vector3> input,float plane,bool keepAbove)
    {
        var output=new List<Vector3>();if(input.Count==0)return output;
        var previous=input[input.Count-1];float pv=(previous.y-plane)*(keepAbove?1:-1);
        foreach(var current in input)
        {
            float cv=(current.y-plane)*(keepAbove?1:-1);
            if((cv>=0)!=(pv>=0)){float t=(plane-previous.y)/(current.y-previous.y);var hit=Vector3.LerpUnclamped(previous,current,t);hit.y=plane;RequireFinite(hit);output.Add(hit);}
            if(cv>=0)output.Add(current);previous=current;pv=cv;
        }
        return output;
    }
    static void ProjectBoxBand(Vector3[] points,float low,float high,Action<Vector3> project)
    {
        if(points.Length!=8)throw new InvalidOperationException("Actual box requires eight transformed corners");
        foreach(var p in points){RequireFinite(p);if(p.y>=low&&p.y<=high)project(p);}
        // Binary corner indexing differs on one of x/y/z bits along each edge.
        // Twelve edges plus retained corners enumerate every clipped-box vertex.
        for(int i=0;i<8;i++)foreach(int bit in new[]{1,2,4})
        {
            int j=i^bit;if(j<=i)continue;var a=points[i];var b=points[j];float dy=b.y-a.y;if(dy==0)continue;
            foreach(float plane in new[]{low,high}){float t=(plane-a.y)/dy;if(t<0||t>1)continue;var hit=Vector3.LerpUnclamped(a,b,t);hit.y=plane;RequireFinite(hit);project(hit);}
        }
    }
    static void ValidateBandControls()
    {
        LastBandControlCount=0;const float low=.08f,high=2.2f;
        var prism=new[]{new Vector3(-1,low,-1),new Vector3(1,low,-1),new Vector3(1,low,1),new Vector3(-1,low,1),new Vector3(-1,high,-1),new Vector3(1,high,-1),new Vector3(1,high,1),new Vector3(-1,high,1)};
        var edges=new[]{prism[1]-prism[0],prism[3]-prism[0],Vector3.up};var normals=new[]{Vector3.up,Vector3.right,Vector3.forward};
        var roof=new[]{new Vector3(-2,high+1,-2),new Vector3(2,high+1,-2),new Vector3(0,high+1,2)};int witnesses=0;
        ProjectTriangleBand(roof,low,high,_=>witnesses++);
        if(witnesses!=0||Intersects(prism,edges,normals,roof,TriangleEdges(roof),new[]{Vector3.up}))throw new InvalidOperationException("Upper roof outside pedestrian band incorrectly obstructed access");LastBandControlCount++;
        var canopy=new[]{new Vector3(-2,1.4f,-2),new Vector3(2,1.4f,-2),new Vector3(0,1.4f,2)};witnesses=0;
        ProjectTriangleBand(canopy,low,high,_=>witnesses++);
        if(witnesses!=3||!Intersects(prism,edges,normals,canopy,TriangleEdges(canopy),new[]{Vector3.up}))throw new InvalidOperationException("Low canopy inside pedestrian band was not rejected by full SAT");LastBandControlCount++;
        var crossing=new[]{new Vector3(-2,-1,0),new Vector3(2,3,0),new Vector3(0,3,2)};witnesses=0;
        ProjectTriangleBand(crossing,low,high,_=>witnesses++);
        if(witnesses==0||!Intersects(prism,edges,normals,crossing,TriangleEdges(crossing),new[]{Vector3.Cross(crossing[1]-crossing[0],crossing[2]-crossing[0])}))throw new InvalidOperationException("Triangle crossing Y band with no original vertex inside was missed");LastBandControlCount++;
        var box=new Vector3[8];int index=0;var rotation=Quaternion.Euler(0,0,20);
        for(int z=-1;z<=1;z+=2)for(int y=-1;y<=1;y+=2)for(int x=-1;x<=1;x+=2)box[index++]=rotation*new Vector3(x*.5f,y*4,z*.5f);
        witnesses=0;foreach(var p in box)if(p.y>=low&&p.y<=high)throw new InvalidOperationException("Box crossing control accidentally has a vertex inside band");
        ProjectBoxBand(box,low,high,_=>witnesses++);
        if(witnesses==0)throw new InvalidOperationException("Twelve-edge rotated box crossing band was missed");LastBandControlCount++;
    }
    static Vector3[] BoxCorners(BoxCollider box)
    {
        var p=new Vector3[8];int i=0;for(int z=-1;z<=1;z+=2)for(int y=-1;y<=1;y+=2)for(int x=-1;x<=1;x+=2)p[i++]=box.transform.TransformPoint(box.center+Vector3.Scale(box.size*.5f,new Vector3(x,y,z)));return p;
    }
    static string Mesh(Mesh mesh,Transform transform,Vector3[] prism,Vector3[] edges,Vector3[] normals,ref int tested)
    {
        var vertices=mesh.vertices;var indices=mesh.triangles;
        for(int i=0;i+2<indices.Length;i+=3){tested++;var p=new[]{transform.TransformPoint(vertices[indices[i]]),transform.TransformPoint(vertices[indices[i+1]]),transform.TransformPoint(vertices[indices[i+2]])};foreach(var v in p)RequireFinite(v);var e=TriangleEdges(p);if(Intersects(prism,edges,normals,p,e,new[]{Vector3.Cross(e[0],e[1])}))return "triangle intersects local-access prism: "+mesh.name+" triangle "+i/3;}
        return null;
    }
    static Vector3[] TriangleEdges(Vector3[] p)=>new[]{p[1]-p[0],p[2]-p[1],p[0]-p[2]};
    static bool Intersects(Vector3[] a,Vector3[] ae,Vector3[] an,Vector3[] b,Vector3[] be,Vector3[] bn)
    {
        foreach(var axis in an)if(Separated(a,b,axis))return false;foreach(var axis in bn)if(Separated(a,b,axis))return false;
        foreach(var e in ae)foreach(var f in be)if(Separated(a,b,Vector3.Cross(e,f)))return false;return true;
    }
    static bool Separated(Vector3[] a,Vector3[] b,Vector3 axis)
    {
        float length=axis.magnitude;if(length<.0000001f)return false;axis/=length;float amin=float.PositiveInfinity,amax=float.NegativeInfinity,bmin=float.PositiveInfinity,bmax=float.NegativeInfinity;
        foreach(var p in a){float v=Vector3.Dot(p,axis);amin=Mathf.Min(amin,v);amax=Mathf.Max(amax,v);}foreach(var p in b){float v=Vector3.Dot(p,axis);bmin=Mathf.Min(bmin,v);bmax=Mathf.Max(bmax,v);}return amax<bmin-.00001f||bmax<amin-.00001f;
    }
}
#endif
