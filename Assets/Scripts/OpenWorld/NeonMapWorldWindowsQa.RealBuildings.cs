using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Opt-in proof of the normal streamed instance. This code never instantiates
// the gallery model, alters its materials, or plans a replacement building.
[Serializable] public sealed partial class NeonRealBuildingQaInput
{
    public int format=2;
    public string expectedBuildGuid,mapSha256,buildingSha256,bankGeometrySha256,navigationGeometrySha256;
    public List<Case> cases=new List<Case>();
    [Serializable] public sealed class Case
    {
        public string buildingId,templateId,nameDe,laneId,roadSourceId;
        // Empty means the unchanged Format2 native street facade contract.
        public string viewKind,courtyardFeatureId,frontageGeometrySha256,pavingMeshName;
        public Vector3 cameraSurfacePoint;public int[] cameraSurfacePointBits;
        public Vector2 originalCenter,originalSize,originalFront;
        public float originalYaw,originalHeight,originalUniformScale,scale,station,cameraStation;
        public int[] originalBits,roadPointBits,cameraRoadPointBits;
        public int chunkX,chunkZ;
        public Vector3 roadPoint,roadForward,cameraRoadPoint,cameraEye,cameraTarget;
    }
    public static int Bits(float value)=>BitConverter.ToInt32(BitConverter.GetBytes(value),0);
    public static int[] OriginalBits(NeonMapUrbanLayout.Building b,float scale)=>new[]{Bits(b.Center.x),Bits(b.Center.y),Bits(b.Size.x),Bits(b.Size.y),Bits(b.Front.x),Bits(b.Front.y),Bits(b.Yaw),Bits(b.Height),Bits(b.UniformScale),Bits(scale)};
    public static int[] PointBits(Vector3 p)=>new[]{Bits(p.x),Bits(p.y),Bits(p.z)};
    public static bool Same(int[] a,int[] b){if(a==null||b==null||a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
    public static float Ground(NeonMapUrbanLayout.Building b)
    {
        return NeonMapBuildingPhysicalEnvelope.Ground(b,out _);
    }
    public static NeonMapBuildingVariantsBank PublishedBank()
    {
        NeonMapBuildingVariants.Prepare();var bank=Resources.Load<NeonMapBuildingVariantsBank>(NeonMapBuildingVariantsBank.ResourcePath);
        if(bank==null||bank.Format!=2||!bank.GeometryReviewed||bank.Assignments==null||bank.Assignments.Length==0||bank.GeometrySha256!=NeonMapBuildingVariants.SelectedGeometryHash)
            throw new InvalidOperationException("A published, actually reviewed format-2 replacement bank is required; an unpublished candidate is not a Windows reality proof.");
        return bank;
    }
    // Editor exporter uses actual source-lane segments, never a screen estimate
    // or a nearest global height field. Motorway/deck/circuit lanes are excluded.
    public static bool TryRoadCase(NeonEuropeanRoadNetwork.Network network,NeonMapUrbanLayout.Building b,NeonMapBuildingVariantsBank.Template template,NeonMapBuildingVariantsBank.Assignment assignment,out Case value,out float score)
    {
        value=null;score=float.PositiveInfinity;float ground=Ground(b);
        var nativeGroundIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var source in NeonExactRoadLayout.Shared.Lines)
            if(source.Class!=NeonMasterPlan.RoadClass.Motorway&&source.Class!=NeonMasterPlan.RoadClass.Track&&source.SourceKind!="clover")nativeGroundIds.Add(source.Id);
        foreach(var candidate in network.Lanes)
        {
            if(candidate.Road.Kind!=NeonEuropeanRoadNetwork.RoadKind.Street||!nativeGroundIds.Contains(candidate.Road.SourceId))continue;
            float offset=0;
            for(int i=1;i<candidate.Points.Count;i++)
            {
                var a=candidate.Points[i-1];var d=candidate.Points[i]-a;float length=d.magnitude;
                if(length<=0)continue;var dxz=new Vector2(d.x,d.z);float square=dxz.sqrMagnitude;
                float t=square>0?Mathf.Clamp01(Vector2.Dot(b.Center-new Vector2(a.x,a.z),dxz)/square):0;
                var p=Vector3.Lerp(a,candidate.Points[i],t);var away=new Vector2(p.x-b.Center.x,p.z-b.Center.y);
                float distance=away.magnitude,at=offset+length*t;
                // A street on the rear side is not labelled a facade view.
                // The lane itself supplies Y/level; a nearby bridge is not used.
                if(at<4||distance<3||distance>160||Vector2.Dot(away,b.Front)<=1||Mathf.Abs(p.y-ground)>6){offset+=length;continue;}
                float lateral=Vector2.Dot(away,new Vector2(b.Front.y,-b.Front.x));float current=distance*distance+lateral*lateral;
                if(current<score)
                {
                    score=current;var forward=d;forward.y=0;if(forward.sqrMagnitude<.01f){offset+=length;continue;}forward.Normalize();
                    var facade=new Vector3(b.Center.x,ground,b.Center.y)+Quaternion.Euler(0,b.Yaw,0)*(new Vector3(template.BoundsCenter.x,0,template.BoundsCenter.z)+template.Front*(template.Size.z*.45f))*assignment.Scale;
                    float cameraAt=at-4;var eyeRoad=NeonEuropeanRoadNetwork.Sample(candidate.Points,cameraAt);
                    value=new Case{buildingId=b.Id,templateId=template.Id,nameDe=template.NameDe,laneId=candidate.Id,roadSourceId=candidate.Road.SourceId,originalCenter=b.Center,originalSize=b.Size,originalFront=b.Front,originalYaw=b.Yaw,originalHeight=b.Height,originalUniformScale=b.UniformScale,scale=assignment.Scale,originalBits=OriginalBits(b,assignment.Scale),chunkX=b.ChunkX,chunkZ=b.ChunkZ,station=at,roadPoint=p,roadPointBits=PointBits(p),roadForward=forward,cameraStation=cameraAt,cameraRoadPoint=eyeRoad,cameraRoadPointBits=PointBits(eyeRoad),cameraEye=eyeRoad+Vector3.up*1.7f,cameraTarget=facade+Vector3.up*Mathf.Clamp(template.Size.y*assignment.Scale*.28f,2,8)};
                }
                offset+=length;
            }
        }
        return value!=null;
    }
}

public sealed partial class NeonMapWorldWindowsQa
{
    const string RealBuildingFlag="-neon-real-building-qa";
    bool realBuildingCamera;Vector3 realBuildingEye,realBuildingTarget;
    [Serializable] sealed class RealObjectProof
    {
        public string path,meshName,meshId;public int vertices,submeshes;
        public List<string> materialIds=new List<string>(),materialNames=new List<string>(),shaderIds=new List<string>();
    }
    [Serializable] sealed class RealBuildingProof
    {
        public string buildingId,templateId,originalSourceSha256,preparedSourceSha256,templateGeometrySha256,bankGeometrySha256,rootId,rootPath,chunkRootId,templatePrefabId,sourceId,laneId,actualRoadSupportColliderId,actualCameraRoadSupportColliderId;
        public int chunkX,chunkZ,chunkRevision,rendererCount,lodGroups,colliders;
        public Vector3 position,scale,cameraRoadPoint,cameraEye;public Quaternion rotation;
        public float cameraStation;
        public string viewKind,courtyardFeatureId,frontageGeometrySha256,actualPavingMeshId,actualPavingMaterialId,actualCameraGroundSupportColliderId;
        public Vector3 cameraSurfacePoint;public int actualPavingTriangle;
        public bool actualPavingSubmitted,actualCourtyardHeadroomClear;
        public bool completed,passed,actualNormalStreamedInstance,exactOriginalMetadata,templateMeshAndMaterialReferences,actualCameraFrustumAndNativeVisibility;
        public List<RealObjectProof> meshes=new List<RealObjectProof>();
        public List<string> visibleRendererIds=new List<string>();
        public string scope="Actual runtime EntityIds are process-local diagnostics, not input pointers. LOD renderer enabled/active state is deliberately excluded from prefab geometry equivalence.";
    }
    bool HasRealBuildingFlag()=>Array.IndexOf(Environment.GetCommandLineArgs(),RealBuildingFlag)>=0;
    void FinalizeQaKind()
    {
        result.qaKind=referenceBuildingCohort?"reference-building-family-fixed-view-subset":HasRealBuildingFlag()?"real-building-fixed-view-subset":profileCpu?"cpu-diagnostic-subset":result.baseline?"legacy-fixed-view-baseline":"map-world-full14";
        result.full14AcceptanceSuite=!HasRealBuildingFlag()&&!profileCpu&&!result.baseline&&result.probes.Count==14;
    }
    void PinRealBuildingCamera()
    {cameraView.transform.SetPositionAndRotation(realBuildingEye,Quaternion.LookRotation(realBuildingTarget-realBuildingEye,Vector3.up));cameraView.fieldOfView=62;}
    IEnumerator RunRealBuildingViews(NeonEuropeanRoadNetwork.Network network)
    {
        Require(!result.baseline&&!profileCpu,"Real-building views are a separate current-world fixed-view subset, not baseline/CPU/full14 acceptance");
        result.qaKind="real-building-fixed-view-subset";result.full14AcceptanceSuite=false;
        result.method+=" Real-building opt-in: normal streamed Template mesh/material references are checked before measurement. Original street views stay exact; a separately declared reviewed native courtyard can supply a walk-up camera with actual paving and terrain support. The car remains on native asphalt. No QA model/road/collider is instantiated. This subset does not replace normal14 driving acceptance.";
        var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,RealBuildingFlag);
        Require(index+1<args.Length&&Path.IsPathRooted(args[index+1]),"Absolute published real-building input JSON required");
        string inputJson=File.ReadAllText(args[index+1]);
        if(NeonReferenceWorldRevision.Enabled&&JsonUtility.FromJson<NeonReferenceBuildingQaInput>(inputJson).format==3){yield return RunReferenceBuildingViews(network);yield break;}
        var input=JsonUtility.FromJson<NeonRealBuildingQaInput>(inputJson);var bank=NeonRealBuildingQaInput.PublishedBank();var layout=NeonMapUrbanLayout.Shared;
        var nav=Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);
        Require(input!=null&&input.format==2&&input.expectedBuildGuid==Application.buildGUID&&input.mapSha256==layout.MapSha256&&input.buildingSha256==layout.BuildingSha256&&input.bankGeometrySha256==bank.GeometrySha256&&nav!=null&&input.navigationGeometrySha256==nav.networkGeometrySha256&&input.cases!=null&&input.cases.Count>0,"Real-building input is missing, stale, unbound to this build, or empty");
        NeonRealBuildingQaInput.ValidateActiveFamilyCoverageIfDeclared(input,bank);
        File.WriteAllText(Path.Combine(output,"RealBuilding-Input.json"),inputJson);
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var item in input.cases)
        {
            Require(item!=null&&ids.Add(item.buildingId),"Null/duplicate real-building case");
            NeonMapUrbanLayout.Building building=null;foreach(var b in layout.Buildings)if(b.Id==item.buildingId){building=b;break;}
            Require(building!=null&&NeonMapBuildingVariants.TryGet(building,out var template,out var assignment),"Case has no published real template at the original building ID");
            // Definite assignment is made explicit rather than trusting names.
            NeonMapBuildingVariants.TryGet(building,out template,out assignment);
            Require(item.templateId==template.Id&&item.chunkX==building.ChunkX&&item.chunkZ==building.ChunkZ&&NeonMapBuildingVariants.Matches(assignment,building)&&NeonRealBuildingQaInput.Same(item.originalBits,NeonRealBuildingQaInput.OriginalBits(building,assignment.Scale)),"Case original building metadata/assignment changed");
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
            var proof=InspectRealBuilding(building,template,assignment,bank,item);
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
            File.WriteAllText(Path.Combine(output,"RealBuilding-"+(ids.Count-1)+"-Instance.json"),JsonUtility.ToJson(proof,true));
            active=new Probe{name="Realmodell-"+(ids.Count-1)+"-"+SafeRealName(template.Id),mode="real-building-fixed-view",sourceId=building.Id+" / "+template.Id,start=body.position};result.probes.Add(active);
            yield return Measure(15);active.completed=proof.passed;active.end=body.position;yield return Photo();Write();NeonMapParcelFrontage.BeginPavingProof(null);
        }
        realBuildingCamera=false;result.target60Fps=true;foreach(var p in result.probes)if(p.fps<60||p.onePercentLow<60)result.target60Fps=false;
        Finish(result.failures.Count==0,"Real-building fixed-view subset complete; not14-probe driving acceptance. FPS target="+result.target60Fps);
    }
    static string SafeRealName(string value){foreach(char c in Path.GetInvalidFileNameChars())value=value.Replace(c,'_');return value.Replace('/','_').Replace('\\','_');}
    static bool SameVector(Vector3 a,Vector3 b)=>NeonRealBuildingQaInput.Same(NeonRealBuildingQaInput.PointBits(a),NeonRealBuildingQaInput.PointBits(b));
    static string RealId(UnityEngine.Object value)=>value==null?"null":value.GetEntityId().ToString();
    RealBuildingProof InspectRealBuilding(NeonMapUrbanLayout.Building b,NeonMapBuildingVariantsBank.Template template,NeonMapBuildingVariantsBank.Assignment assignment,NeonMapBuildingVariantsBank bank,NeonRealBuildingQaInput.Case item)
    {
        // Read the actual owner's loaded dictionary once outside measurement.
        // No global scene scan and no look-alike test prefab is accepted.
        var field=typeof(NeonWorldStreamer).GetField("loaded",Hidden);Require(field!=null,"Actual streamer loaded-owner field unavailable");
        var loaded=field.GetValue(streamer) as Dictionary<Vector2Int,GameObject>;
        Require(loaded!=null&&loaded.TryGetValue(new Vector2Int(b.ChunkX,b.ChunkZ),out var chunk)&&chunk!=null&&chunk.activeInHierarchy,"No active normal chunk owner for model");
        loaded.TryGetValue(new Vector2Int(b.ChunkX,b.ChunkZ),out chunk);
        string name=b.Id+" / licensed real model "+template.Id;Transform root=null;int matches=0;
        foreach(var candidate in chunk.GetComponentsInChildren<Transform>(true))if(candidate.name==name){root=candidate;matches++;}
        Require(matches==1&&root!=null&&root.gameObject.activeInHierarchy,"Expected exactly one active real model under its actual loaded chunk");
        var expectedPosition=new Vector3(b.Center.x,NeonRealBuildingQaInput.Ground(b),b.Center.y);
        Require(SameVector(root.position,expectedPosition)&&SameVector(root.localScale,Vector3.one*assignment.Scale)&&Quaternion.Angle(root.rotation,Quaternion.Euler(0,b.Yaw,0))<.001f,"Actual model pose/scale differs from its unchanged original map assignment");
        var proof=new RealBuildingProof{buildingId=b.Id,templateId=template.Id,originalSourceSha256=template.OriginalSha256,preparedSourceSha256=template.SourceSha256,templateGeometrySha256=template.GeometrySha256,bankGeometrySha256=bank.GeometrySha256,rootId=RealId(root),rootPath=HierarchyPath(root),chunkRootId=RealId(chunk),templatePrefabId=RealId(template.Prefab),sourceId=item.roadSourceId,laneId=item.laneId,chunkX=b.ChunkX,chunkZ=b.ChunkZ,chunkRevision=streamer.ChunkRevision,position=root.position,rotation=root.rotation,scale=root.localScale,exactOriginalMetadata=true,actualNormalStreamedInstance=true};
        CompareRealTree(template.Prefab.transform,root,"",root,proof,true);
        proof.rendererCount=root.GetComponentsInChildren<MeshRenderer>(true).Length;proof.lodGroups=root.GetComponentsInChildren<LODGroup>(true).Length;proof.colliders=root.GetComponentsInChildren<Collider>(true).Length;
        Require(proof.meshes.Count>0&&proof.rendererCount>0&&proof.lodGroups==1&&proof.colliders==1,"Real model must retain its actual three-LOD prefab and one source body collider");
        proof.templateMeshAndMaterialReferences=true;proof.completed=proof.passed=true;return proof;
    }
    void CompareRealTree(Transform expected,Transform actual,string path,Transform instanceRoot,RealBuildingProof proof,bool isRoot,int expectedLodLevels=3)
    {
        Require(isRoot||expected.name==actual.name,"Template child name/path changed: "+path);
        Require(expected.childCount==actual.childCount,"Template child ownership/count changed: "+path);
        if(!isRoot)Require(SameVector(expected.localPosition,actual.localPosition)&&SameVector(expected.localScale,actual.localScale)&&expected.localRotation.Equals(actual.localRotation),"Template child geometry transform changed: "+path);
        var em=expected.GetComponent<MeshFilter>();var am=actual.GetComponent<MeshFilter>();Require((em==null)==(am==null),"MeshFilter ownership changed: "+path);
        if(em!=null)
        {
            Require(em.sharedMesh!=null&&am.sharedMesh==em.sharedMesh,"Actual Template mesh asset reference differs: "+path);
            var row=new RealObjectProof{path=path,meshName=am.sharedMesh.name,meshId=RealId(am.sharedMesh),vertices=am.sharedMesh.vertexCount,submeshes=am.sharedMesh.subMeshCount};
            var er=expected.GetComponent<MeshRenderer>();var ar=actual.GetComponent<MeshRenderer>();Require(er!=null&&ar!=null,"Actual Template mesh renderer missing: "+path);
            var ea=er.sharedMaterials;var aa=ar.sharedMaterials;Require(ea.Length==aa.Length,"Template material slot count differs: "+path);
            for(int i=0;i<ea.Length;i++){Require(ea[i]!=null&&ea[i]==aa[i]&&ea[i].shader==aa[i].shader,"Actual Template PBR material/shader asset reference differs: "+path);row.materialIds.Add(RealId(aa[i]));row.materialNames.Add(aa[i].name);row.shaderIds.Add(RealId(aa[i].shader));}
            proof.meshes.Add(row);
        }
        var ec=expected.GetComponent<BoxCollider>();var ac=actual.GetComponent<BoxCollider>();Require((ec==null)==(ac==null),"Template body collider ownership differs: "+path);
        if(ec!=null)Require(SameVector(ec.center,ac.center)&&SameVector(ec.size,ac.size)&&ec.isTrigger==ac.isTrigger&&ec.sharedMaterial==ac.sharedMaterial&&ec.enabled==ac.enabled,"Actual Template body collider differs: "+path);
        var eg=expected.GetComponent<LODGroup>();var ag=actual.GetComponent<LODGroup>();Require((eg==null)==(ag==null),"Template LODGroup ownership differs: "+path);
        if(eg!=null)
        {
            var e=eg.GetLODs();var a=ag.GetLODs();Require(e.Length==expectedLodLevels&&a.Length==expectedLodLevels&&eg.fadeMode==ag.fadeMode&&eg.animateCrossFading==ag.animateCrossFading&&NeonRealBuildingQaInput.Bits(eg.size)==NeonRealBuildingQaInput.Bits(ag.size)&&SameVector(eg.localReferencePoint,ag.localReferencePoint),"Actual Template LODGroup contract differs");
            for(int i=0;i<expectedLodLevels;i++)
            {
                Require(NeonRealBuildingQaInput.Bits(e[i].screenRelativeTransitionHeight)==NeonRealBuildingQaInput.Bits(a[i].screenRelativeTransitionHeight)&&NeonRealBuildingQaInput.Bits(e[i].fadeTransitionWidth)==NeonRealBuildingQaInput.Bits(a[i].fadeTransitionWidth)&&e[i].renderers.Length==a[i].renderers.Length,"Actual Template LOD thresholds/count differ");
                for(int j=0;j<e[i].renderers.Length;j++)Require(e[i].renderers[j]!=null&&a[i].renderers[j]!=null&&SiblingPath(expected,e[i].renderers[j].transform)==SiblingPath(actual,a[i].renderers[j].transform),"Actual Template LOD renderer ownership differs");
            }
        }
        for(int i=0;i<expected.childCount;i++)CompareRealTree(expected.GetChild(i),actual.GetChild(i),path+"/"+i+":"+expected.GetChild(i).name,instanceRoot,proof,false,expectedLodLevels);
    }
    static string SiblingPath(Transform root,Transform child)
    {string value="";for(var p=child;p!=root;p=p.parent){if(p==null)throw new InvalidOperationException("LOD renderer is outside its owning template");value="/"+p.GetSiblingIndex()+value;}return value;}
}
