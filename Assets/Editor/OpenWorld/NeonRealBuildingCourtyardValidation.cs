#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in native controls. Uses actual approved banks/LOD geometry and original
// terrain construction in an unsaved additive scene; never publishes anything.
public static class NeonRealBuildingCourtyardValidation
{
    [Serializable] sealed class Protected{public string path,beforeSha256,afterSha256;}
    [Serializable] sealed class Report
    {
        public string utc,finishedUtc,error,baselineInput,baselineSha256,frontageGeometrySha256,warehouseFeature,warehousePavingMesh,groundCollider,propsGeometrySha256;
        public bool passed,protectedInputsUnchanged,cleanupCompleted,bankWrites=false,WindowsProven=false,FPSMeasured=false;
        public int exactExistingStreetViews,positiveCourtyardViews,negativeControls,propPlacements,propPlacementCandidates,propLodTriangles,propPrismControls;
        public List<Protected> protectedFiles=new List<Protected>();
        public List<string> controls=new List<string>();
        public string fixtureKind="legacy-seven-street-plus-courtyard-v1",activeFamilyInput,activeFamilyInputSha256,sourceBuildingMetadataSha256,selectedBuildingGeometrySha256;
        public int currentNativeStreetViews,activeAssignedFamilyCount;
        public string scope="Native camera/geometry/actual terrain support controls only. Seven original160m street cases stay bit-exact; warehouse is a separately declared courtyard view with its vehicle on real original asphalt. No claim of8road accesses, Windows rendering or FPS.";
    }
    public static void RunFromSavedScene()
    {
        try
        {
            NeonMapEditorProjectGuard.Require();
            Require(Application.isBatchMode && !Application.isPlaying, "Explicit offline cold-batch bootstrap required");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                Require(!SceneManager.GetSceneAt(i).isDirty, "Dirty source scene prevents saved-scene bootstrap");
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
            Run();
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            if (Application.isBatchMode) EditorApplication.Exit(1); else throw;
        }
    }
    public static void Run()
    {
        string output=Argument("-neon-courtyard-proof-output");
        if(string.IsNullOrEmpty(output))throw new InvalidOperationException("Explicit fresh Tools proof output required");
        output=Path.GetFullPath(output);string tools=Path.GetFullPath("Tools")+Path.DirectorySeparatorChar;
        if(!output.StartsWith(tools,StringComparison.OrdinalIgnoreCase)||File.Exists(output))throw new InvalidOperationException("Fresh Tools-only native report path required");
        string baseline=Argument("-neon-courtyard-baseline-input")??"Tools/CityCompletion20261114/PipelineReadyC/PostNativeFinalR6FullWorldUpgrade1114C/Real-Building-Input.json";
        string activePath=Argument("-neon-courtyard-active-family-input"),activeSha=Argument("-neon-courtyard-active-family-input-sha256");
        bool currentActive=!string.IsNullOrEmpty(activePath);
        if(currentActive!=!string.IsNullOrEmpty(activeSha))throw new InvalidOperationException("Both current active-family input and exact SHA are required.");
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),baselineInput=baseline};
        if(currentActive){report.fixtureKind="current-active-family-courtyard-v1";report.activeFamilyInput=activePath;report.activeFamilyInputSha256=activeSha;report.scope="Current published assigned-family exports recomputed exactly from native geometry. Original body metadata retained; original historical family/camera snapshot not reused as current proof. Warehouse camera uses actual owner court/terrain/props, vehicle stays on original asphalt. No Windows/FPS/normal14 claim.";}
        Scene temporary=default,originalActive=SceneManager.GetActiveScene();GameObject holder=null,blocker=null;NeonMapParcelFrontageBank clone=null;
        var disabled=new List<MeshCollider>();
        try
        {
            var paths=new HashSet<string>(StringComparer.Ordinal){baseline,NeonMapParcelPropsBank.AssetPath,"Assets/Resources/NeonMap/ParcelFrontageBank.asset","Assets/Resources/NeonMapBuildingVariants/Bank.asset","Assets/Resources/NeonMap/UrbanLayout.json","Assets/Resources/NeonMap/MasterPlan.txt","Assets/Resources/NeonMap/ExactRoadBindings.json","Assets/Resources/NeonMap/ExactNavigationInputs.json","Assets/OpenWorld/NeonDistrictOpenWorld.unity","Packages/manifest.json","Packages/packages-lock.json"};
            if(currentActive)paths.Add(activePath);
            foreach(string extension in new[]{"*.cs","*.shader","*.hlsl","*.asmdef","*.asmref"})foreach(string path in Directory.GetFiles("Assets",extension,SearchOption.AllDirectories))paths.Add(path);
            foreach(string path in paths)report.protectedFiles.Add(new Protected{path=path,beforeSha256=Hash(path)});
            report.baselineSha256=Hash(baseline);
            Require(report.baselineSha256=="3c1b8f8706c768b2e10e9ce11461a2ef20e920ef0a6ed06162971b297ca07fff","Exact preserved C3 seven-case baseline required; do not replace it with the new export");
            var before=JsonUtility.FromJson<NeonRealBuildingQaInput>(File.ReadAllText(baseline));Require(before?.cases?.Count==7,"Original seven cases required");
            NeonExactRoadProfiles.PrepareAcceptedBake();var layout=NeonMapUrbanLayout.Shared;var network=NeonEuropeanRoadNetwork.Shared;
            var bank=Resources.Load<NeonMapParcelFrontageBank>(NeonMapParcelFrontageBank.ResourcePath);
            Require(NeonRealBuildingQaInput.CurrentCourtyardBank(bank)&&bank.geometrySha256==NeonMapParcelFrontageBuilder.GeometryHash(bank),"Fresh actually published frontage geometry with court ownership required");
            report.frontageGeometrySha256=bank.geometrySha256;
            NeonRealBuildingQaInput current=null;
            if(currentActive)
            {
                Require(Hash(activePath)==activeSha,"Current actual case file bytes changed");
                current=JsonUtility.FromJson<NeonRealBuildingQaInput>(File.ReadAllText(activePath));
                var selected=NeonRealBuildingQaInput.PublishedBank();
                Require(current!=null&&current.format==2&&current.coveragePolicy==NeonRealBuildingQaInput.CurrentActiveFamilyPolicy&&current.mapSha256==layout.MapSha256&&current.buildingSha256==layout.BuildingSha256&&current.bankGeometrySha256==selected.GeometrySha256,"Current complete input differs from actual published source/geometry");
                Require(layout.BuildingSha256=="915fac611a4f0e683acbe6525b99434e6f95f907b488ce80573b532013885b5e","Original building metadata changed");
                NeonRealBuildingQaInput.ValidateActiveFamilyCoverageIfDeclared(current,selected);
                report.sourceBuildingMetadataSha256=layout.BuildingSha256;report.selectedBuildingGeometrySha256=selected.GeometrySha256;
                report.activeAssignedFamilyCount=NeonRealBuildingQaInput.ActiveAssignedFamilyIds(selected).Length;
                foreach(var item in current.cases)
                {
                    if(item.viewKind==NeonRealBuildingQaInput.CourtyardKind)continue;
                    Require(string.IsNullOrEmpty(item.viewKind),"Unknown current camera contract");
                    var b=Building(layout,item.buildingId);Require(NeonMapBuildingVariants.TryGet(b,out var t,out var a)&&t.Id==item.templateId,"Actual current street model assignment missing");
                    Require(NeonRealBuildingQaInput.TryRoadCase(network,b,t,a,out var street,out _),"Current source has no original native street view within160m");
                    Require(NeonRealBuildingQaInput.TrySupportedCase(network,b,t,a,out var supported,out _),"Current source has no original native street view within160m");
                    Require(JsonUtility.ToJson(item)==JsonUtility.ToJson(street)&&JsonUtility.ToJson(street)==JsonUtility.ToJson(supported),"Current street export is not exactly recomputed from actual native source geometry");
                    var roundTrip=JsonUtility.FromJson<NeonRealBuildingQaInput.Case>(JsonUtility.ToJson(supported));
                    Require(JsonUtility.ToJson(roundTrip)==JsonUtility.ToJson(supported),"Current source Case JsonUtility roundtrip changed bits");report.currentNativeStreetViews++;
                }
            }
            else foreach(var old in before.cases)
            {
                var b=Building(layout,old.buildingId);Require(NeonMapBuildingVariants.TryGet(b,out var template,out var assignment),"Original street model assignment missing");
                Require(NeonRealBuildingQaInput.TryRoadCase(network,b,template,assignment,out var street,out _),"Original street case missing");
                Require(NeonRealBuildingQaInput.TrySupportedCase(network,b,template,assignment,out var supported,out _),"Original supported street case missing");
                Require(JsonUtility.ToJson(old)==JsonUtility.ToJson(street)&&JsonUtility.ToJson(street)==JsonUtility.ToJson(supported),"Existing street case changed float bits/pose/lane/camera/metadata: "+b.Id);report.exactExistingStreetViews++;
                var roundTrip=JsonUtility.FromJson<NeonRealBuildingQaInput.Case>(JsonUtility.ToJson(supported));
                Require(string.Equals(roundTrip.viewKind??"",supported.viewKind??"",StringComparison.Ordinal)&&JsonUtility.ToJson(roundTrip)==JsonUtility.ToJson(supported),"Exported default street kind/float metadata changed after actual JsonUtility roundtrip");
            }
            var owner=Building(layout,"map:block:16:22/building");Require(NeonMapBuildingVariants.TryGet(owner,out var warehouse,out var placement)&&warehouse.Id=="small_warehouse_office","Actual original warehouse assignment required");
            Require(!NeonRealBuildingQaInput.TryRoadCase(network,owner,warehouse,placement,out _,out _),"Warehouse still has no native street facade within160m; do not restamp it as road-access proof");
            Require(NeonRealBuildingQaInput.TrySupportedCase(network,owner,warehouse,placement,out var courtyard,out _)&&courtyard.viewKind==NeonRealBuildingQaInput.CourtyardKind,"Actual supported courtyard case missing");
            Require(NeonRealBuildingQaInput.TryResolveCourtyard(owner,courtyard,out var surface),"Actual courtyard/paving binding missing");
            Require(NeonMapParcelAccessGeometry.Check(owner,surface.feature,out _,out _,out var front)==null&&front!=null&&front.actualFrontPassed&&front.actualSatPassed,"Actual all-LOD/solid-owner2.2m headroom SAT must pass");
            if(currentActive)
            {
                int courts=0;foreach(var item in current.cases)if(item.viewKind==NeonRealBuildingQaInput.CourtyardKind)
                {Require(JsonUtility.ToJson(item)==JsonUtility.ToJson(courtyard),"Current warehouse court export differs from actual native owner/paving/camera");courts++;}
                Require(courts==1,"Exactly one genuine current warehouse court required");
            }
            report.warehouseFeature=surface.feature.id;report.warehousePavingMesh=surface.mesh.name;report.positiveCourtyardViews=1;
            CheckActualPropHeadroom(bank,courtyard.cameraSurfacePoint,report);
            Require(!NeonRealBuildingQaInput.TryCourtyardCase(network,owner,warehouse,placement,null,out _,out _),"Missing frontage bank accepted");Control(report,"missing approved frontage rejected");
            clone=UnityEngine.Object.Instantiate(bank);clone.mapSha256="stale";
            Require(!NeonRealBuildingQaInput.TryCourtyardCase(network,owner,warehouse,placement,clone,out _,out _),"Stale frontage bank accepted");Control(report,"stale original-map frontage rejected");UnityEngine.Object.DestroyImmediate(clone);clone=null;
            clone=UnityEngine.Object.Instantiate(bank);clone.visualReplacementGeometrySha256="stale";
            Require(!NeonRealBuildingQaInput.TryCourtyardCase(network,owner,warehouse,placement,clone,out _,out _),"Stale selected-model frontage accepted");Control(report,"stale model-dependent frontage rejected");UnityEngine.Object.DestroyImmediate(clone);clone=null;
            clone=UnityEngine.Object.Instantiate(bank);var foreign=JsonUtility.FromJson<NeonMapParcelFrontageBank.Feature>(JsonUtility.ToJson(surface.feature));foreign.buildingId="foreign-owner";clone.reviewedLoadingCourts=new[]{foreign};
            Require(!NeonRealBuildingQaInput.TryCourtyardCase(network,owner,warehouse,placement,clone,out _,out _),"Foreign-owned courtyard accepted");Control(report,"foreign courtyard owner rejected");UnityEngine.Object.DestroyImmediate(clone);clone=null;
            var unsafeFeature=JsonUtility.FromJson<NeonMapParcelFrontageBank.Feature>(JsonUtility.ToJson(surface.feature));unsafeFeature.center=owner.Center;
            Require(NeonMapParcelAccessGeometry.Check(owner,unsafeFeature,out _,out _,out _)!=null,"Unsafe real owner/headroom crossing accepted");Control(report,"actual owner-body headroom overlap rejected");
            temporary=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);holder=new GameObject("TEMP original courtyard terrain controls");SceneManager.MoveGameObjectToScene(holder,temporary);
            Drain(NeonExactMapTerrain.BuildChunk(holder.transform,owner.ChunkX,owner.ChunkZ,true));NeonMapUrbanLayout.BuildSourceBuilding(holder.transform,owner);Physics.SyncTransforms();
            Require(NeonRealBuildingQaInput.TryTerrainSupport(courtyard.cameraSurfacePoint,holder.transform,out var supportedGround),"Actual original terrain MeshCollider does not support the baked court within0.025m");
            Require(NeonRealBuildingQaInput.CourtyardHeadroomClear(courtyard.cameraSurfacePoint),"Actual terrain/warehouse positive headroom control blocked");report.groundCollider=supportedGround.collider.name;
            foreach(var collider in holder.GetComponentsInChildren<MeshCollider>(true))if(collider.enabled&&NeonMapGrassSurface.IsTerrainCollider(collider)){collider.enabled=false;disabled.Add(collider);}Physics.SyncTransforms();
            Require(!NeonRealBuildingQaInput.TryTerrainSupport(courtyard.cameraSurfacePoint,holder.transform,out _),"Missing actual terrain support accepted");Control(report,"actual native terrain support removal rejected");
            foreach(var collider in disabled)collider.enabled=true;disabled.Clear();Physics.SyncTransforms();
            Require(NeonRealBuildingQaInput.TryTerrainSupport(courtyard.cameraSurfacePoint,holder.transform,out _),"Original terrain support restoration failed");
            blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);blocker.name="TEMP headroom rejection control";SceneManager.MoveGameObjectToScene(blocker,temporary);blocker.transform.SetParent(holder.transform,true);blocker.transform.position=courtyard.cameraSurfacePoint+Vector3.up*.95f;blocker.transform.localScale=new Vector3(.6f,1.4f,.6f);Physics.SyncTransforms();
            Require(!NeonRealBuildingQaInput.CourtyardHeadroomClear(courtyard.cameraSurfacePoint),"Actual blocking headroom collider accepted");Control(report,"actual solid camera-headroom obstruction rejected");UnityEngine.Object.DestroyImmediate(blocker);blocker=null;Physics.SyncTransforms();
            Require(NeonRealBuildingQaInput.CourtyardHeadroomClear(courtyard.cameraSurfacePoint),"Camera-headroom restoration failed");
            Require((currentActive?report.exactExistingStreetViews==0&&report.currentNativeStreetViews==report.activeAssignedFamilyCount-1:report.exactExistingStreetViews==7)&&report.positiveCourtyardViews==1&&report.negativeControls==7&&report.propPrismControls==2,"Complete current/legacy native streets+one real warehouse courtyard/7negative and2prop-prism controls required");report.passed=true;
        }
        catch(Exception error){report.error=error.ToString();report.passed=false;Debug.LogException(error);}
        finally
        {
            foreach(var collider in disabled)if(collider!=null)collider.enabled=true;
            if(blocker!=null)UnityEngine.Object.DestroyImmediate(blocker);if(holder!=null)UnityEngine.Object.DestroyImmediate(holder);if(clone!=null)UnityEngine.Object.DestroyImmediate(clone);
            if(temporary.IsValid()&&temporary.isLoaded)EditorSceneManager.CloseScene(temporary,true);if(originalActive.IsValid()&&originalActive.isLoaded)SceneManager.SetActiveScene(originalActive);Physics.SyncTransforms();
            report.cleanupCompleted=!temporary.IsValid()||!temporary.isLoaded;report.protectedInputsUnchanged=true;
            foreach(var entry in report.protectedFiles){entry.afterSha256=Hash(entry.path);if(entry.beforeSha256!=entry.afterSha256)report.protectedInputsUnchanged=false;}
            report.passed&=report.cleanupCompleted&&report.protectedInputsUnchanged;report.finishedUtc=DateTime.UtcNow.ToString("o");Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllText(output,JsonUtility.ToJson(report,true));
        }
        Debug.Log("REAL COURTYARD NATIVE CONTROLS "+(report.passed?"PASS":"FAIL")+" -> "+output);if(Application.isBatchMode)EditorApplication.Exit(report.passed?0:1);
    }
    static void Drain(IEnumerator task){try{while(task.MoveNext())if(task.Current is IEnumerator nested)Drain(nested);}finally{(task as IDisposable)?.Dispose();}}
    static void CheckActualPropHeadroom(NeonMapParcelFrontageBank frontage,Vector3 point,Report report)
    {
        var props=Resources.Load<NeonMapParcelPropsBank>(NeonMapParcelPropsBank.ResourcePath);
        Require(props!=null&&props.approvedForRuntime&&props.actualGeometryReviewed&&props.frontageGeometrySha256==frontage.geometrySha256&&props.visualReplacementGeometrySha256==NeonMapBuildingVariants.SelectedGeometryHash&&NeonMapParcelPropsBake.GeometryHash(props)==props.geometrySha256,"Fresh actual prop bank after frontage rebuild required for courtyard headroom");
        report.propsGeometrySha256=props.geometrySha256;report.propPlacements=props.placements.Length;
        var prism=new Bounds(point+Vector3.up*1.15f,new Vector3(.64f,2.1f,.64f));
        Vector3 q=prism.center;
        Require(TrianglePrism(q+Vector3.right*.1f,q+Vector3.forward*.1f,q-Vector3.right*.1f,prism),"Prop-prism actual triangle positive control failed");
        Require(!TrianglePrism(q+Vector3.one*5+Vector3.right*.1f,q+Vector3.one*5+Vector3.forward*.1f,q+Vector3.one*5-Vector3.right*.1f,prism),"Prop-prism separated triangle negative control failed");report.propPrismControls=2;
        foreach(var placement in props.placements)
        {
            // Bounds only preselect. Every candidate's actual triangle in
            // EVERY authored LOD is transformed by its real part+placement.
            if(!placement.bounds.Intersects(prism))continue;report.propPlacementCandidates++;
            var entry=props.entries[placement.entry];
            foreach(var level in entry.levels)foreach(var part in level.parts)
            {
                Require(part.mesh!=null&&part.mesh.isReadable,"Actual prop source mesh unreadable during courtyard headroom check");
                var vertices=part.mesh.vertices;var indices=part.mesh.GetIndices(part.submesh);var matrix=placement.matrix*part.localMatrix;
                for(int i=0;i+2<indices.Length;i+=3)
                {
                    var a=matrix.MultiplyPoint3x4(vertices[indices[i]]);var b=matrix.MultiplyPoint3x4(vertices[indices[i+1]]);var c=matrix.MultiplyPoint3x4(vertices[indices[i+2]]);report.propLodTriangles++;
                    Require(!TrianglePrism(a,b,c,prism),"Actual placed prop LOD obstructs courtyard camera headroom: "+placement.id+" / "+entry.id);
                }
            }
        }
    }
    static bool TrianglePrism(Vector3 a,Vector3 b,Vector3 c,Bounds box)
    {
        a-=box.center;b-=box.center;c-=box.center;var ab=b-a;var bc=c-b;var ca=a-c;var ext=box.extents;
        bool Separate(Vector3 axis)
        {
            if(axis.x==0&&axis.y==0&&axis.z==0)return false;
            double P(Vector3 p)=>(double)axis.x*p.x+(double)axis.y*p.y+(double)axis.z*p.z;
            double aa=P(a),bb=P(b),cc=P(c),radius=(double)Mathf.Abs(axis.x)*ext.x+(double)Mathf.Abs(axis.y)*ext.y+(double)Mathf.Abs(axis.z)*ext.z;
            return Math.Max(aa,Math.Max(bb,cc))<-radius||Math.Min(aa,Math.Min(bb,cc))>radius;
        }
        foreach(var axis in new[]{Vector3.right,Vector3.up,Vector3.forward,Vector3.Cross(ab,bc)})if(Separate(axis))return false;
        foreach(var edge in new[]{ab,bc,ca})foreach(var axis in new[]{Vector3.right,Vector3.up,Vector3.forward})if(Separate(Vector3.Cross(edge,axis)))return false;
        return true;
    }
    static NeonMapUrbanLayout.Building Building(NeonMapUrbanLayout layout,string id){foreach(var b in layout.Buildings)if(b.Id==id)return b;throw new InvalidOperationException("Missing actual building "+id);}
    static void Control(Report report,string value){report.controls.Add(value);report.negativeControls++;}
    static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static string Argument(string key){var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,key);return i>=0&&i+1<args.Length?args[i+1]:null;}
    static string Hash(string path){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
}
#endif
