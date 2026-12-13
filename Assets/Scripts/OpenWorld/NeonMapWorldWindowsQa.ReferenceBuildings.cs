using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

[Serializable] public sealed class NeonReferenceBuildingQaInput
{
    public int format=3;
    public string expectedBuildGuid,mapSha256,buildingSha256,bankGeometrySha256,navigationGeometrySha256;
    public string coveragePolicy="all-published-direct-external-families-v1";
    public string[] sourceFamilyIds;
    public List<NeonRealBuildingQaInput.Case> cases=new List<NeonRealBuildingQaInput.Case>();
    public static NeonMapExternalBuildingBank PublishedBank()
    {
        if(!NeonReferenceWorldRevision.Enabled)throw new InvalidOperationException("Current reference-world mode required");
        var bank=NeonMapExternalBuildingBank.Load();if(bank==null||bank.Format!=3||bank.Entries==null||bank.Entries.Length==0||bank.BakeHash!=NeonMapUrbanLayout.Shared.ExternalBankSha256)throw new InvalidOperationException("Actual current direct-source bank/urban binding missing");return bank;
    }
    public static bool TryEntry(NeonMapUrbanLayout.Building b,NeonMapExternalBuildingBank bank,out NeonMapExternalBuildingBank.Entry entry)
    {entry=null;if(b==null||!b.Placed||!b.ExternalModel||bank==null)return false;foreach(var e in bank.Entries)if(e.Id==b.SourceAssetId){entry=e;return true;}return false;}
    // Pure, nonpersistent camera geometry adapters. They confer no template-bank
    // acceptance; actual source instance identity is proved separately below.
    public static NeonMapBuildingVariantsBank.Template CameraMetadata(NeonMapExternalBuildingBank.Entry e)
    {return new NeonMapBuildingVariantsBank.Template{Id=e.Id,NameDe=e.Id,Size=e.Size,BoundsCenter=e.BoundsCenter,Front=e.Front};}
    public static NeonMapBuildingVariantsBank.Assignment PoseMetadata(NeonMapUrbanLayout.Building b,NeonMapExternalBuildingBank.Entry e)
    {return new NeonMapBuildingVariantsBank.Assignment{BuildingId=b.Id,ParcelId=b.ParcelId,SourceAssetId=b.SourceAssetId,TemplateId=e.Id,OriginalCenter=b.Center,OriginalSize=b.Size,OriginalFront=b.Front,OriginalYaw=b.Yaw,OriginalHeight=b.Height,OriginalUniformScale=b.UniformScale,Scale=b.UniformScale,ChunkX=b.ChunkX,ChunkZ=b.ChunkZ};}
    public static bool TryCase(NeonEuropeanRoadNetwork.Network n,NeonMapUrbanLayout.Building b,NeonMapExternalBuildingBank.Entry e,out NeonRealBuildingQaInput.Case item,out float score)
    {return NeonRealBuildingQaInput.TrySupportedCase(n,b,CameraMetadata(e),PoseMetadata(b,e),out item,out score);}
    public static void ValidateCoverage(NeonReferenceBuildingQaInput input,NeonMapExternalBuildingBank bank)
    {
        if(input==null||input.format!=3||input.coveragePolicy!="all-published-direct-external-families-v1"||input.sourceFamilyIds==null||input.cases==null)throw new InvalidOperationException("Unknown/incomplete current external-source cohort");
        var required=new HashSet<string>(StringComparer.Ordinal);foreach(var e in bank.Entries)if(!required.Add(e.Id))throw new InvalidOperationException("Duplicate actual external family");
        var declared=new HashSet<string>(StringComparer.Ordinal);foreach(string id in input.sourceFamilyIds)if(string.IsNullOrEmpty(id)||!declared.Add(id))throw new InvalidOperationException("Duplicate/empty declared source family");
        var observed=new HashSet<string>(StringComparer.Ordinal);foreach(var c in input.cases)if(c==null||!observed.Add(c.templateId))throw new InvalidOperationException("One genuine placed model case per source family required");
        if(required.Count!=input.cases.Count||!required.SetEquals(declared)||!required.SetEquals(observed))throw new InvalidOperationException("Incomplete actual current published source-family coverage");
    }
}

public sealed partial class NeonMapWorldWindowsQa
{
    bool referenceBuildingCohort;
    IEnumerator RunReferenceBuildingViews(NeonEuropeanRoadNetwork.Network network)
    {
        referenceBuildingCohort=true;
        Require(NeonReferenceWorldRevision.Enabled,"Explicit new reference revision required");
        Require(!result.baseline&&!profileCpu,"Real-building views are a separate current-world fixed-view subset, not baseline/CPU/full14 acceptance");
        result.qaKind="reference-building-family-fixed-view-subset";result.full14AcceptanceSuite=false;
        result.method+=" Current reference external-bank opt-in: exact normally streamed published-source prefab mesh/material/LOD/collider references are checked before measurement. Plain metadata adapters are used only by the shared camera-coordinate selector; no replacement bank is fabricated. Original street views stay exact; a separately declared reviewed native courtyard can supply a walk-up camera with actual paving and terrain support. The car remains on native asphalt. No QA model/road/collider is instantiated. This subset does not replace normal14 driving acceptance.";
        var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,RealBuildingFlag);
        Require(index+1<args.Length&&Path.IsPathRooted(args[index+1]),"Absolute published real-building input JSON required");
        string inputJson=File.ReadAllText(args[index+1]);var input=JsonUtility.FromJson<NeonReferenceBuildingQaInput>(inputJson);var bank=NeonReferenceBuildingQaInput.PublishedBank();var layout=NeonMapUrbanLayout.Shared;
        var nav=Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);
        Require(input!=null&&input.format==3&&input.expectedBuildGuid==Application.buildGUID&&input.mapSha256==layout.MapSha256&&input.buildingSha256==layout.BuildingSha256&&input.bankGeometrySha256==bank.BakeHash&&nav!=null&&input.navigationGeometrySha256==nav.networkGeometrySha256&&input.cases!=null&&input.cases.Count>0,"Real-building input is missing, stale, unbound to this build, or empty");
        NeonReferenceBuildingQaInput.ValidateCoverage(input,bank);
        File.WriteAllText(Path.Combine(output,"ReferenceBuilding-Input.json"),inputJson);
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var item in input.cases)
        {
            Require(item!=null&&ids.Add(item.buildingId),"Null/duplicate real-building case");
            NeonMapUrbanLayout.Building building=null;foreach(var b in layout.Buildings)if(b.Id==item.buildingId){building=b;break;}
            Require(NeonReferenceBuildingQaInput.TryEntry(building,bank,out var entry),"Case has no current direct-source external model at this exact body ID");
            var template=NeonReferenceBuildingQaInput.CameraMetadata(entry);var assignment=NeonReferenceBuildingQaInput.PoseMetadata(building,entry);
            Require(item.templateId==template.Id&&item.chunkX==building.ChunkX&&item.chunkZ==building.ChunkZ&&building.ExternalModel&&building.SourceAssetId==entry.Id&&NeonRealBuildingQaInput.Same(item.originalBits,NeonRealBuildingQaInput.OriginalBits(building,assignment.Scale)),"Case original building metadata/assignment changed");
            var declared=new[]{NeonRealBuildingQaInput.Bits(item.originalCenter.x),NeonRealBuildingQaInput.Bits(item.originalCenter.y),NeonRealBuildingQaInput.Bits(item.originalSize.x),NeonRealBuildingQaInput.Bits(item.originalSize.y),NeonRealBuildingQaInput.Bits(item.originalFront.x),NeonRealBuildingQaInput.Bits(item.originalFront.y),NeonRealBuildingQaInput.Bits(item.originalYaw),NeonRealBuildingQaInput.Bits(item.originalHeight),NeonRealBuildingQaInput.Bits(item.originalUniformScale),NeonRealBuildingQaInput.Bits(item.scale)};
            Require(NeonRealBuildingQaInput.Same(declared,item.originalBits),"JSON original coordinate numbers do not match their exact exported float bits");
            Require(NeonRealBuildingQaInput.TrySupportedCase(network,building,template,assignment,out var expected,out _),"No actual native street or reviewed courtyard viewpoint");
            bool courtyard=item.viewKind==NeonRealBuildingQaInput.CourtyardKind;
            Require(string.Equals(item.viewKind??"",expected.viewKind??"",StringComparison.Ordinal),"Declared street/courtyard camera contract differs");
            Require(item.laneId==expected.laneId&&item.roadSourceId==expected.roadSourceId&&NeonRealBuildingQaInput.Bits(item.station)==NeonRealBuildingQaInput.Bits(expected.station)&&NeonRealBuildingQaInput.Same(item.roadPointBits,expected.roadPointBits)&&SameVector(item.roadPoint,expected.roadPoint)&&SameVector(item.roadForward,expected.roadForward)&&SameVector(item.cameraEye,expected.cameraEye)&&SameVector(item.cameraTarget,expected.cameraTarget),"Case native lane projection/camera coordinates differ from current actual geometry");
            Require(NeonRealBuildingQaInput.Bits(item.cameraStation)==NeonRealBuildingQaInput.Bits(expected.cameraStation)&&NeonRealBuildingQaInput.Same(item.cameraRoadPointBits,expected.cameraRoadPointBits)&&SameVector(item.cameraRoadPoint,expected.cameraRoadPoint),"Case declared road-camera station differs from its exact native contract");
            if(courtyard)Require(item.courtyardFeatureId==expected.courtyardFeatureId&&item.frontageGeometrySha256==expected.frontageGeometrySha256&&item.pavingMeshName==expected.pavingMeshName&&SameVector(item.cameraSurfacePoint,expected.cameraSurfacePoint)&&NeonRealBuildingQaInput.Same(item.cameraSurfacePointBits,expected.cameraSurfacePointBits),"Reviewed courtyard feature/paving/camera point differs");
            lane=null;foreach(var candidate in network.Lanes)if(candidate.Id==item.laneId){lane=candidate;break;}Require(lane!=null,"Actual exported lane is absent");
            realBuildingCamera=false;yield return Setup(item.roadPoint,item.roadForward);
            Require(streamer.IsChunkLoaded(new Vector2Int(building.ChunkX,building.ChunkZ)),"Building's normal streamed chunk is not loaded from the measured road viewpoint");
            var proof=InspectReferenceBuilding(building,entry,bank,item);
            foreach(var hit in Physics.RaycastAll(item.roadPoint+Vector3.up,Vector3.down,2,~0,QueryTriggerInteraction.Ignore))
                if(hit.collider is MeshCollider&&hit.collider.name==NeonExactRoadWorld.AsphaltName&&Mathf.Abs(hit.point.y-item.roadPoint.y)<.025f){proof.actualRoadSupportColliderId=RealId(hit.collider);break;}
            Require(!string.IsNullOrEmpty(proof.actualRoadSupportColliderId),"Actual exported lane point has no matching physical native asphalt support");
            NeonRealBuildingQaInput.CourtyardSurface courtyardSurface=null;
            if(courtyard)
            {
                Require(NeonRealBuildingQaInput.TryResolveCourtyard(building,item,out courtyardSurface)&&NeonMapParcelFrontage.UsesPublishedBank(courtyardSurface.bank),"Actual approved courtyard bank is not the active normal world source");
                var loadedField=typeof(NeonWorldStreamer).GetField("loaded",Hidden);var loadedOwners=(Dictionary<Vector2Int,GameObject>)loadedField.GetValue(streamer);
                Require(loadedOwners.TryGetValue(new Vector2Int(building.ChunkX,building.ChunkZ),out var groundChunk)&&groundChunk!=null,"Normal courtyard chunk missing");
                Require(NeonRealBuildingQaInput.TryTerrainSupport(item.cameraSurfacePoint,groundChunk.transform,out var groundHit),"Actual courtyard point has no matching original native terrain MeshCollider within0.025m");
                Require(NeonRealBuildingQaInput.CourtyardHeadroomClear(item.cameraSurfacePoint),"Courtyard camera pedestrian headroom is obstructed by a real solid collider");
                proof.viewKind=item.viewKind;proof.courtyardFeatureId=item.courtyardFeatureId;proof.frontageGeometrySha256=item.frontageGeometrySha256;proof.cameraSurfacePoint=item.cameraSurfacePoint;
                proof.actualCameraGroundSupportColliderId=RealId(groundHit.collider);proof.actualPavingMeshId=RealId(courtyardSurface.mesh);proof.actualPavingMaterialId=RealId(courtyardSurface.bank.paving);proof.actualPavingTriangle=courtyardSurface.triangle;proof.actualCourtyardHeadroomClear=true;
                NeonMapParcelFrontage.BeginPavingProof(courtyardSurface.mesh);
            }
            else
            {
                foreach(var hit in Physics.RaycastAll(item.cameraRoadPoint+Vector3.up,Vector3.down,2,~0,QueryTriggerInteraction.Ignore))
                    if(hit.collider is MeshCollider&&hit.collider.name==NeonExactRoadWorld.AsphaltName&&Mathf.Abs(hit.point.y-item.cameraRoadPoint.y)<.025f){proof.actualCameraRoadSupportColliderId=RealId(hit.collider);break;}
                Require(!string.IsNullOrEmpty(proof.actualCameraRoadSupportColliderId),"Actual camera lane station has no matching physical native asphalt support");
            }
            proof.cameraStation=item.cameraStation;proof.cameraRoadPoint=item.cameraRoadPoint;proof.cameraEye=item.cameraEye;
            realBuildingEye=item.cameraEye;realBuildingTarget=item.cameraTarget;realBuildingCamera=true;PinRealBuildingCamera();
            for(int ready=0;ready<3;ready++)yield return frame;
            var loadedRoots=(Dictionary<Vector2Int,GameObject>)typeof(NeonWorldStreamer).GetField("loaded",Hidden).GetValue(streamer);
            loadedRoots.TryGetValue(new Vector2Int(building.ChunkX,building.ChunkZ),out var actualChunk);Require(actualChunk!=null,"Model chunk unloaded before facade camera");
            var planes=GeometryUtility.CalculateFrustumPlanes(cameraView);
            foreach(var renderer in actualChunk.GetComponentsInChildren<MeshRenderer>(true))
                if(renderer.enabled&&renderer.gameObject.activeInHierarchy&&renderer.isVisible&&((1<<renderer.gameObject.layer)&cameraView.cullingMask)!=0&&GeometryUtility.TestPlanesAABB(planes,renderer.bounds))
                    for(var owner=renderer.transform;owner!=null&&owner!=actualChunk.transform;owner=owner.parent)if(RealId(owner)==proof.rootId){proof.visibleRendererIds.Add(RealId(renderer));break;}
            Require(proof.visibleRendererIds.Count>0,"No real template renderer visible in the active facade camera");proof.actualCameraFrustumAndNativeVisibility=true;
            if(courtyard){Require(NeonMapParcelFrontage.WasPavingSubmitted(cameraView,courtyardSurface.mesh),"The actual native paving mesh was not submitted by the normal production frontage renderer");proof.actualPavingSubmitted=true;}
            File.WriteAllText(Path.Combine(output,"ReferenceBuilding-"+(ids.Count-1)+"-Instance.json"),JsonUtility.ToJson(proof,true));
            active=new Probe{name="Referenzmodell-"+(ids.Count-1)+"-"+SafeRealName(template.Id),mode="reference-building-fixed-view",sourceId=building.Id+" / "+template.Id,start=body.position};result.probes.Add(active);
            yield return Measure(15);active.completed=proof.passed;active.end=body.position;yield return Photo();Write();NeonMapParcelFrontage.BeginPavingProof(null);
        }
        realBuildingCamera=false;result.target60Fps=true;foreach(var p in result.probes)if(p.fps<60||p.onePercentLow<60)result.target60Fps=false;
        Finish(result.failures.Count==0,"Current external-source family fixed-view subset complete; no visual/AAA or14-probe driving acceptance. FPS target="+result.target60Fps);
    }
    RealBuildingProof InspectReferenceBuilding(NeonMapUrbanLayout.Building b,NeonMapExternalBuildingBank.Entry entry,NeonMapExternalBuildingBank bank,NeonRealBuildingQaInput.Case item)
    {
        var loaded=(Dictionary<Vector2Int,GameObject>)typeof(NeonWorldStreamer).GetField("loaded",Hidden).GetValue(streamer);
        Require(loaded!=null&&loaded.TryGetValue(new Vector2Int(b.ChunkX,b.ChunkZ),out var chunk)&&chunk!=null&&chunk.activeInHierarchy,"Actual normal streamed model owner is unavailable");
        loaded.TryGetValue(new Vector2Int(b.ChunkX,b.ChunkZ),out chunk);Transform root=null;int count=0;
        foreach(var candidate in chunk.GetComponentsInChildren<Transform>(true))if(candidate.name==b.Id+" / "+entry.Id){root=candidate;count++;}
        Require(count==1&&root!=null&&root.gameObject.activeInHierarchy,"Exactly one actual direct-source model root required under the normal loaded owner");
        Require(SameVector(root.position,new Vector3(b.Center.x,NeonRealBuildingQaInput.Ground(b),b.Center.y))&&SameVector(root.localScale,Vector3.one*b.UniformScale)&&Quaternion.Angle(root.rotation,Quaternion.Euler(0,b.Yaw,0))<.001f,"Actual source model body pose/scale differs from current placement metadata");
        var p=new RealBuildingProof{buildingId=b.Id,templateId=entry.Id,originalSourceSha256=entry.OriginalSha256,preparedSourceSha256=entry.SourceSha256,templateGeometrySha256=entry.GeometrySha256,bankGeometrySha256=bank.BakeHash,rootId=RealId(root),rootPath=HierarchyPath(root),chunkRootId=RealId(chunk),templatePrefabId=RealId(entry.Prefab),sourceId=item.roadSourceId,laneId=item.laneId,chunkX=b.ChunkX,chunkZ=b.ChunkZ,chunkRevision=streamer.ChunkRevision,position=root.position,rotation=root.rotation,scale=root.localScale,exactOriginalMetadata=true,actualNormalStreamedInstance=true};
        var sourceGroup=entry.Prefab.GetComponent<LODGroup>();Require(sourceGroup!=null,"Published source LODGroup missing");int levels=sourceGroup.GetLODs().Length;Require(levels==3||levels==4,"Actual source must provide declared3/4 LOD levels");
        CompareRealTree(entry.Prefab.transform,root,"",root,p,true,levels);p.rendererCount=root.GetComponentsInChildren<MeshRenderer>(true).Length;p.lodGroups=root.GetComponentsInChildren<LODGroup>(true).Length;p.colliders=root.GetComponentsInChildren<Collider>(true).Length;
        Require(p.meshes.Count>0&&p.rendererCount>0&&p.lodGroups==1&&p.colliders==1,"Source renderer/LOD/full body-collider ownership incomplete");p.templateMeshAndMaterialReferences=true;p.completed=p.passed=true;return p;
    }
}
