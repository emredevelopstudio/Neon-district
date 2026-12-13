using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Opt-in real MAIN-player imagery. Does not create terrain/plants or certify FPS.
[DefaultExecutionOrder(24000)]
public sealed class NeonMapGreenWindowsQa : MonoBehaviour
{
    const string Flag="-neon-map-green-qa",Scene="Assets/OpenWorld/NeonDistrictOpenWorld.unity",Map="455cb842a2a954a7600d7ef5950b521056b06c5254a70cb82ffc9cc80624278e";
    const string MatureFlag="-neon-map-green-mature-views";
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    [Serializable] sealed class Ground {public Vector3 point,normal;public string collider,colliderId,cover;public int triangle;public bool exactNativeTriangle;}
    [Serializable] sealed class View
    {
        public string name,selection,placementId,mapFillId,source,license,screenshot;
        public Vector2 seed;public Vector3 focus,eye,target;public float fov;
        public int chunkX,chunkZ,chunkRevision,loadedChunks,grassInstances,grassDraws,grassPatches,grassExpected,grassMissing,forestTrees,forestModels,forestBillboards,natureInstances;
        public long forestTriangles,forestModelTriangles,natureTriangles;
        public int actualRenderedFrames,focusRevision,rootMatricesExamined;
        public int hiddenDiagnosticVehicleRenderers,disabledDiagnosticVehicleColliders;
        public bool diagnosticVehicleHidden,diagnosticVehicleCollisionsDisabled;
        public bool nativeGroundSupported,actualVisibleRootWitness,actualSubmittedRootWitness,selectedPbrSubmitted,captureChecksPassed,visualReviewPassed=false,fpsMeasured=false;public int selectedPbrLod=-1;
        public int submittedRootFrame,submittedRootCandidates;public List<SubmissionWitness> actualGrassSubmissions=new List<SubmissionWitness>();
        public Ground support;public List<Ground> grassRoots=new List<Ground>();public NeonCityQaVehicleWitness.Snapshot stockVehicleBeforeCapture,stockVehicleAfterCapture;
        public int requiredMatureLod=-1;public bool actualMatureCollider,actualCrownClearance;public float approvedClearanceRadius,sourceRadius,cameraRootDistance;public string originalPoseSha256,screenshotSha256,matureBankGeometrySha256,matureSourceInputsSha256,matureBasePoseSha256;
        public NeonMatureTreeWorkTrace.Snapshot matureTrees;public bool selectedMaturePlacement,actualMatureSelectedSubmitted;public string originalPlacementSource,actualMatureSourceId;
    }
    [Serializable] sealed class Report
    {
        public string utc,buildGuid,mapSha256,natureGeometrySha256,gpu,cpu,api,quality,phase,error;
        public int width,height;public float renderScale;
        public string diagnosticVehicleRootId,diagnosticVehicleRootName;
        public int hiddenDiagnosticVehicleRenderers,disabledDiagnosticVehicleColliders;
        public bool diagnosticVehicleIsolationConfigured,diagnosticVehicleHidden,diagnosticVehicleCollisionsDisabled;
        public string vehicleIsolationScope="Only existing diagnostic vehicle descendants: renderers disabled plus forceRenderingOff, all owned colliders disabled and vehicle Rigidbody.detectCollisions=false. World/terrain/plants/colliders unchanged. This pure-world image run does not test vehicle support or driving.";
        public bool finished,captureChecksPassed,saveProtected,prefsWritesSuppressed,actualMainScene,visualReviewPassed=false,fpsMeasured=false;
        public string method="Six original-map regions, normal MAIN chunk/extension owners and original runtime plants only. Deterministic selection reads current source cover, reviewed nature placements, actual terrain collider triangles and cached grass matrices. Real native1920x1080 High scale1 framebuffer after3continuous focused seconds with stable chunk revision, complete grass coverage and actual gameplay-camera renders. Setup teleports and short screenshots are not driving or FPS acceptance; human pixel review remains separate. No synthetic scene, plant, terrain, collider or replacement camera is created.";
        public bool startupNormalLifecycleSettled;public int startupFrameBefore,startupFrameAfter;public long startupPhysicsBefore,startupPhysicsAfter;public string startupProfileVehicleId,startupSelectedVehicleId;
        public List<View> views=new List<View>();public List<string> failures=new List<string>();public NeonCityQaVehicleWitness.Snapshot initialStockVehicle;
        public bool matureViewsRequested,matureViewsCaptureChecksPassed;public List<View> matureViews=new List<View>();
        public string matureViewMethod="Optional four actual approved park override captures: two source families at near LOD0 and far LOD2. Camera ground and crown clearance are rechecked on the unchanged map; actual current-frame post-API mesh/PBR submissions are required. Near captures additionally require an active source stem collider. Far views have no grass requirement. No synthetic plants, replacement camera, cached-only witness, FPS or temporal-quality claim.";
        public bool matureBankSelected,matureFamilyCoverageComplete;
        public string matureBankGeometrySha256,matureSourceInputsSha256;
        public List<string> matureFamiliesPendingExplicitWindowsViews=new List<string>();
    }
    [Serializable] sealed class Ready {public string phase,state,buildGuid;public int width,height,frame;public bool focused,finished;public float renderScale;public double requiredStableSeconds=3;}
    [Serializable] sealed class SubmissionWitness {public Vector3 root;public Vector4 fade;public string mesh,material;public int frame;}
    struct SubmittedGrass {public Vector3 root;public Vector4 fade;public Mesh mesh;public Material material;}
    static NeonMapGreenWindowsQa capturing;
    internal static bool CapturingGrassSubmissions {get;private set;}
    readonly List<SubmittedGrass> submittedGrass=new List<SubmittedGrass>(2048);int submittedFrame=-1;string submissionFailure;
    // Only the opt-in picture runner records actual normal draw submissions.
    // A cached full-resolution root need not be drawn by a capped photo LOD.
    internal static void ObserveGrassSubmission(NeonInstancedGrass owner,Mesh mesh,Material material,Matrix4x4[] matrices,int count,Vector4 fade,Camera camera)
    {
        var qa=capturing;if(qa==null||owner!=qa.grass||camera!=qa.cameraView)return;
        if(qa.submittedFrame!=Time.frameCount){qa.submittedFrame=Time.frameCount;qa.submittedGrass.Clear();qa.submissionFailure=null;}
        var eye=camera.transform.position;
        for(int i=0;i<count;i++)
        {
            var m=matrices[i];var root=new Vector3(m.m03,m.m13,m.m23);if((root-eye).sqrMagnitude>20*20)continue;
            float dx=root.x-eye.x,dz=root.z-eye.z,d=Mathf.Sqrt(dx*dx+dz*dz);
            if(fade.y>0&&d<=fade.x||d>=fade.w)continue;
            if(qa.submittedGrass.Count>=65536){qa.submissionFailure="Actual diagnostic grass submission capture exceeded its explicit bound";return;}
            qa.submittedGrass.Add(new SubmittedGrass{root=root,fade=fade,mesh=mesh,material=material});
        }
    }
    readonly Report report=new Report();readonly WaitForEndOfFrame eof=new WaitForEndOfFrame();
    PrototypeCarController car;Rigidbody body;NeonWorldStreamer streamer;PrototypeFollowCamera follow;Camera cameraView;NeonInstancedGrass grass;NeonMapNaturalAssetBank bank;
    UniversalRenderPipelineAsset pipeline;NeonMapGrassMask mask;
    Renderer[] vehicleRenderers=Array.Empty<Renderer>();Collider[] vehicleColliders=Array.Empty<Collider>();
    string output;int high,focusRevision,renderedFrames,lastRender=-1;bool done,pinned;Vector3 eye,target;double hardDeadline;
    static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,Flag);if(Application.isEditor||at<0)return;
        if(at+1>=args.Length||!Path.IsPathRooted(args[at+1])){Debug.LogError("Absolute native green QA output required");Application.Quit(2);return;}
        // Do not let two diagnostic camera/streaming owners run together.
        foreach(var arg in args)if(arg.StartsWith("-neon-",StringComparison.Ordinal)&&arg!=Flag&&(arg.EndsWith("-qa",StringComparison.Ordinal)||arg.EndsWith("-suite",StringComparison.Ordinal)||arg=="-neon-city-visual-check"||arg=="-neon-performance"||arg=="-neon-landscape-drive"))
        {Debug.LogError("Native greenery QA requires its own player; conflicting flag "+arg);Application.Quit(2);return;}
        new GameObject("Opt-in MAIN native green image proof").AddComponent<NeonMapGreenWindowsQa>().output=args[at+1];
    }
    IEnumerator Start()
    {
        capturing=this;CapturingGrassSubmissions=true;
        Directory.CreateDirectory(output);hardDeadline=Time.realtimeSinceStartupAsDouble+1800;
        RenderPipelineManager.endCameraRendering+=Rendered;
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0&&!done)
        {
            bool more=false;object next=null;Exception error=null;
            try{more=stack.Peek().MoveNext();if(more)next=stack.Peek().Current;}catch(Exception e){error=e;}
            if(error!=null){Finish(false,error.ToString());yield break;}
            if(!more){(stack.Pop() as IDisposable)?.Dispose();continue;}if(next is IEnumerator nested)stack.Push(nested);else yield return next;
        }
    }
    void Rendered(ScriptableRenderContext context,Camera camera)
    {if(camera==cameraView&&camera.enabled&&camera.targetTexture==null&&!NeonWorldLoading.SuppressCameraRendering(camera)&&lastRender!=Time.frameCount){lastRender=Time.frameCount;renderedFrames++;}}
    void LateUpdate(){if(report.diagnosticVehicleIsolationConfigured)HideDiagnosticVehicle(false);if(pinned&&cameraView!=null)Pin();}
    void Pin(){cameraView.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Vector3.up));cameraView.fieldOfView=62;}
    void Update(){if(!done&&hardDeadline>0&&Time.realtimeSinceStartupAsDouble>hardDeadline)Finish(false,"Native greenery image proof timed out");}
    void OnApplicationFocus(bool focused){if(!focused)focusRevision++;}
    void OnApplicationPause(bool paused){if(paused)focusRevision++;}
    void Save(){if(output!=null)File.WriteAllText(Path.Combine(output,"Native-Green-Windows-QA.json"),JsonUtility.ToJson(report,true));}
    void WriteReady(string state)
    {File.WriteAllText(Path.Combine(output,"Ready.json"),JsonUtility.ToJson(new Ready{phase=report.phase,state=state,buildGuid=Application.buildGUID,width=Screen.width,height=Screen.height,frame=Time.frameCount,focused=Application.isFocused,finished=done,renderScale=pipeline!=null?pipeline.renderScale:0},true));}
    IEnumerator Run()
    {
        report.utc=DateTime.UtcNow.ToString("o");report.buildGuid=Application.buildGUID;report.phase="startup";Save();Application.runInBackground=true;
        Need(NeonSaveSystem.IsDiagnosticRun&&NeonAudioOutput.TestMuted,"Protected muted diagnostic required");
        Need(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-skip-menu")>=0,"Use existing -neon-skip-menu");
        Need(SceneManager.GetActiveScene().path==Scene&&NeonMapRebuildMode.Enabled&&SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"Actual rendered native MAIN required");
        if(!NeonReferenceWorldRevision.Enabled)Need(NeonExactRoadLayout.Shared.SourceMapSha256==Map,"Original MasterPlan changed");
        else
        {
            // The reference revision validates the real map bytes; its current
            // source map and reviewed scenery bank must agree before imagery.
            var authority=Resources.Load<TextAsset>("NeonReferenceWorld/Definition");
            var definition=authority==null?null:JsonUtility.FromJson<NeonReferenceWorldRevision.Definition>(authority.text);
            var reviewed=Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);
            Need(definition!=null&&definition.format==1&&definition.revision==NeonReferenceWorldRevision.Revision&&definition.currentMapSha256==NeonExactRoadLayout.Shared.SourceMapSha256&&reviewed!=null&&reviewed.format==1&&reviewed.geometryReviewed&&reviewed.mapSha256==definition.currentMapSha256,"Current reference map/definition/reviewed greenery bank disagree");
        }
        double deadline=Time.realtimeSinceStartupAsDouble+360;
        while(NeonWorldLoading.IsLoading||(car=FindFirstObjectByType<PrototypeCarController>())==null||!car.enabled||Time.timeScale<=0)
        {Need(Time.realtimeSinceStartupAsDouble<deadline,"Main startup timeout: "+NeonWorldLoading.Stage);yield return null;}
        if(NeonCityQaPlayerPrefs.Isolated)
        {
            report.startupFrameBefore=Time.frameCount;report.startupPhysicsBefore=car.PhysicsStepIndex;
            yield return NeonCityQaVehicleWitness.AwaitNormalStockStartup(car,deadline);
            report.startupFrameAfter=Time.frameCount;report.startupPhysicsAfter=car.PhysicsStepIndex;
            report.startupProfileVehicleId=car.GetComponent<NeonTuningProfile>().VehicleId;report.startupSelectedVehicleId=car.GetComponent<VillaVehicleSelection>().ActiveVehicleId;
            report.startupNormalLifecycleSettled=report.startupFrameAfter>=report.startupFrameBefore+2&&report.startupPhysicsAfter>=report.startupPhysicsBefore+2&&report.startupProfileVehicleId==NeonCityQaPlayerPrefs.VehicleId&&report.startupSelectedVehicleId==report.startupProfileVehicleId&&!NeonWorldLoading.IsLoading&&Time.timeScale>0&&car.isActiveAndEnabled;
            Need(report.startupNormalLifecycleSettled,"Actual normal vehicle Start/profile/fixed-step startup is incomplete");
        }
        body=car.GetComponent<Rigidbody>();streamer=FindFirstObjectByType<NeonWorldStreamer>();follow=FindFirstObjectByType<PrototypeFollowCamera>();cameraView=follow!=null?follow.GetComponent<Camera>():Camera.main;
        foreach(var item in FindObjectsByType<NeonInstancedGrass>(FindObjectsSortMode.None))if(!item.IsLocalSurface&&item.gameObject.scene.path==Scene){grass=item;break;}
        bank=Resources.Load<NeonMapNaturalAssetBank>(NeonMapNaturalAssetBank.Resource);mask=NeonMapGrassMask.Prepare();
        Need(body!=null&&streamer!=null&&cameraView!=null&&grass!=null&&grass.ResourcesReady&&bank!=null&&bank.geometryReviewed&&bank.mapSha256==(NeonReferenceWorldRevision.Enabled?NeonExactRoadLayout.Shared.SourceMapSha256:Map),"Normal streamed greenery dependencies missing");
        Need(FindFirstObjectByType<NeonMapNaturalAssets>()!=null,"Current reviewed real-PBR nature renderer not installed");
        high=Array.IndexOf(QualitySettings.names,"High");Need(high>=0&&NeonGameSettings.Instance!=null,"Authored High unavailable");NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(high);
        pipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;Need(pipeline!=null,"URP pipeline missing");pipeline.renderScale=1;
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
        var walker=car.GetComponent<GarageFirstPerson>();if(walker!=null&&walker.IsOnFoot)typeof(GarageFirstPerson).GetMethod("EnterCar",Hidden).Invoke(walker,null);
        var villa=car.GetComponent<VillaGarageTransition>();if(villa!=null&&villa.InVilla)Need(villa.LeaveVilla(),"Could not leave functional villa");
        car.ClearDriverInput();car.enabled=false;body.isKinematic=true;body.interpolation=RigidbodyInterpolation.None;streamer.player=car.transform;if(follow!=null)follow.enabled=false;
        if(NeonCityQaPlayerPrefs.Isolated)
        {
            NeonRoadExpansionRenderProof.EnsureWorldCamera(cameraView);double screenDeadline=Time.realtimeSinceStartupAsDouble+30;
            while(Screen.width!=1920||Screen.height!=1080||!cameraView.enabled||cameraView.targetTexture!=null){Need(Time.realtimeSinceStartupAsDouble<screenDeadline,"Stock vehicle witness requires settled native1080p production camera");yield return null;}
            report.initialStockVehicle=NeonCityQaVehicleWitness.Capture(car,cameraView);NeonCityQaVehicleWitness.AssertStock(report.initialStockVehicle,true);
        }
        Need(NeonSaveSystem.IsDiagnosticRun&&car.gameObject.scene.path==Scene,"Only the protected actual diagnostic vehicle may be hidden");
        report.diagnosticVehicleRootId=car.GetEntityId().ToString();report.diagnosticVehicleRootName=car.name;report.diagnosticVehicleIsolationConfigured=true;HideDiagnosticVehicle(true);
        Need(VehicleIsolationFailure()==null,"Actual diagnostic vehicle could not be isolated");
        FindFirstObjectByType<NeonCityLighting>()?.SetNight(false);
        NeonWorldLoading.DismissCover();NeonWorldLoading.ClearGarageLaunchCover();NeonLaunchCover.Hide();NeonRoadExpansionRenderProof.EnsureWorldCamera(cameraView);
        report.mapSha256=NeonReferenceWorldRevision.Enabled?NeonExactRoadLayout.Shared.SourceMapSha256:Map;report.natureGeometrySha256=bank.geometrySha256;report.saveProtected=report.prefsWritesSuppressed=NeonSaveSystem.IsDiagnosticRun;report.actualMainScene=true;
        report.gpu=SystemInfo.graphicsDeviceName;report.cpu=SystemInfo.processorType;report.api=SystemInfo.graphicsDeviceType.ToString();report.quality=QualitySettings.names[high];report.renderScale=pipeline.renderScale;
        var seeds=new[]{new Vector2(-600,-600),new Vector2(-1840,2800),new Vector2(-500,300),new Vector2(2350,2200),new Vector2(4750,1500),new Vector2(6500,-1900)};
        var names=new[]{"01-Stadtlawn","02-Originalpark","03-Originalstrassen-Allee","04-Originalwald-Rand","05-Originalhuegel","06-Suzuka-NativeGruen"};
        for(int index=0;index<seeds.Length;index++)yield return CaptureView(index,names[index],seeds[index]);
        Need(report.views.Count==6,"Native green image corpus incomplete");
        report.matureViewsRequested=Array.IndexOf(Environment.GetCommandLineArgs(),MatureFlag)>=0;
        if(report.matureViewsRequested)yield return CaptureMatureViews();
        ReadMatureCoverage();if(report.matureViewsRequested)Need(report.matureViewsCaptureChecksPassed&&report.matureFamilyCoverageComplete,"Explicit mature-family Windows coverage incomplete");Finish(true,null);
    }
    IEnumerator Prepare(Vector3 at,bool requireGrass=true)
    {
        var forward=pinned?target-eye:Vector3.forward;forward.y=0;if(forward.sqrMagnitude<.01f)forward=Vector3.forward;
        HideDiagnosticVehicle(true);
        body.position=at+Vector3.up*.85f;body.rotation=Quaternion.LookRotation(forward);car.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
        yield return NeonWorldLoading.Prepare(body.position);Need(NeonWorldLoading.Succeeded,"Actual normal preload failed: "+NeonWorldLoading.Error);
        car.enabled=false;if(follow!=null)follow.enabled=false;NeonWorldLoading.DismissCover();NeonWorldLoading.ClearGarageLaunchCover();NeonLaunchCover.Hide();if(pinned)Pin();
        // Loading may restore controller/body state or finish vehicle visuals.
        // Re-read ONLY this existing car subtree before terrain-support rays.
        HideDiagnosticVehicle(true);Physics.SyncTransforms();Need(VehicleIsolationFailure()==null,"Diagnostic vehicle isolation was lost during preload");
        // The actual main grass owner must also cover the physical map terrain
        // in Suzuka, even when the unchanged circuit has a separate local bank.
        if(!requireGrass)yield break;
        grass.BeginPreload(at);double deadline=Time.realtimeSinceStartupAsDouble+180;
        while(!grass.AreaReady(at,cameraView,out _,out _)){Need(Time.realtimeSinceStartupAsDouble<deadline,"Native MAIN grass coverage timeout: "+grass.LoadingDiagnostic(at,cameraView));yield return null;}
        grass.EndPreload();
    }
    bool TryGround(Vector2 p,out Ground proof,float margin=0)
    {
        proof=null;if(!NeonMapGrassSurface.InPhysicalDomain(p)||!mask.Clear(p,margin))return false;
        if(!Physics.Raycast(new Vector3(p.x,512,p.y),Vector3.down,out var hit,1024,~0,QueryTriggerInteraction.Ignore)||hit.normal.y<.6f||!NeonMapGrassSurface.IsGroundHit(hit,out byte kind)||NeonExactMapTerrain.WaterAt(p.x,p.y,out _))return false;
        proof=new Ground{point=hit.point,normal=hit.normal,collider=hit.collider.name,colliderId=hit.collider.GetEntityId().ToString(),triangle=hit.triangleIndex,cover=((NeonExactMapTerrain.Cover)kind).ToString(),exactNativeTriangle=true};return true;
    }
    Vector3 FindGround(Vector2 seed,NeonExactMapTerrain.Cover? cover,float range)
    {
        for(float radius=0;radius<=range;radius+=4)
        for(int step=0;step<(radius==0?1:32);step++)
        {
            float angle=step*Mathf.PI/16;var p=seed+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
            if(cover.HasValue&&NeonExactMapTerrain.CoverAt(p.x,p.y)!=cover.Value)continue;
            if(TryGround(p,out var support,2))return support.point;
        }
        throw new InvalidOperationException("No actual free native ground in bounded original-map region "+seed+" cover="+cover);
    }
    NeonMapNaturalAssetBank.Placement Plant(Vector2 seed,bool street)
    {
        NeonMapNaturalAssetBank.Placement best=null;float score=float.PositiveInfinity;
        foreach(var p in bank.placements)
        {
            if(!bank.species[p.species].tree||p.id.StartsWith("map:street-tree:",StringComparison.Ordinal)!=street)continue;
            if(!street&&NeonExactMapTerrain.CoverAt(p.position.x,p.position.z)!=NeonExactMapTerrain.Cover.Park)continue;
            float d=(new Vector2(p.position.x,p.position.z)-seed).sqrMagnitude;
            if(d<score||(d==score&&StringComparer.Ordinal.Compare(p.id,best?.id)<0)){score=d;best=p;}
        }
        Need(best!=null&&score<(street?2200*2200:650*650),"No actual published "+(street?"avenue":"park")+" tree in original region");return best;
    }
    Vector3 Forest(Vector2 seed,out string source)
    {
        float score=float.PositiveInfinity;Vector3 point=default;source=null;
        foreach(var chunk in NeonForestRenderer.Chunks)
        {
            if(chunk==null||!chunk.isActiveAndEnabled||NeonWorldStreamer.IsPreparingTransform(chunk.transform))continue;
            foreach(var cell in chunk.cells)foreach(var tree in cell.trees)
            {float d=(new Vector2(tree.position.x,tree.position.z)-seed).sqrMagnitude;if(d<score){score=d;point=tree.position;source="Original native forest tree species "+tree.species+" / "+chunk.name;}}
        }
        Need(source!=null&&score<300*300,"No loaded original forest tree near actual map region");return point;
    }
    IEnumerator CaptureView(int index,string name,Vector2 seed)
    {
        var v=new View{name=name,seed=seed,fov=62};report.views.Add(v);report.phase="load "+name;Save();
        var centre=new Vector3(seed.x,NeonExactMapTerrain.SurfaceHeight(seed.x,seed.y),seed.y);eye=centre+new Vector3(0,2,-6);target=centre+new Vector3(0,.5f,8);pinned=true;Pin();yield return Prepare(centre);
        Vector3 focus;var offset=new Vector2(-4,-6);float eyeHeight=1.65f,targetHeight=.4f;
        if(index==1||index==2)
        {
            var p=Plant(seed,index==2);focus=p.position;v.placementId=p.id;v.mapFillId=p.mapFillId;v.source=bank.species[p.species].source;v.license=bank.species[p.species].license;
            v.selection="Actual current reviewed NatureBank placement, nearest to original-map seed; no model instantiated";
            offset=index==1?new Vector2(-5,-7):new Vector2(-8,-12);targetHeight=index==1?1.25f:3.0f;
            if((new Vector2(focus.x,focus.z)-seed).sqrMagnitude>100*100){eye=focus+new Vector3(0,2,-8);target=focus+Vector3.up;Pin();yield return Prepare(focus);}
        }
        else if(index==3){focus=Forest(seed,out var source);v.source=source;v.selection="Actual loaded original forest tree; original position preserved";offset=new Vector2(-8,-12);targetHeight=5;}
        else
        {
            focus=FindGround(seed,index==0?NeonExactMapTerrain.Cover.Urban:index==4?NeonExactMapTerrain.Cover.Hills:(NeonExactMapTerrain.Cover?)null,index==0?300:160);
            v.selection="Bounded4m concentric scan from actual MasterPlan region; exact native MeshCollider triangle plus immutable source masks";
            if(index==0){offset=new Vector2(-2,-3);eyeHeight=.72f;targetHeight=.12f;}else if(index==4)offset=new Vector2(-5,-8);
        }
        // Choose a clear real camera support around the exact focus. Never
        // change the plant or replace the terrain to make the view possible.
        var cameraGround=FindGround(new Vector2(focus.x+offset.x,focus.z+offset.y),null,16);
        eye=cameraGround+Vector3.up*eyeHeight;target=focus+Vector3.up*targetHeight;Pin();v.focus=focus;v.eye=eye;v.target=target;
        yield return Prepare(cameraGround);Pin();HideDiagnosticVehicle(true);Physics.SyncTransforms();
        Need(VehicleIsolationFailure()==null,"Car obstruction remained before actual camera-ground ray");
        v.diagnosticVehicleHidden=report.diagnosticVehicleHidden;v.diagnosticVehicleCollisionsDisabled=report.diagnosticVehicleCollisionsDisabled;
        v.hiddenDiagnosticVehicleRenderers=report.hiddenDiagnosticVehicleRenderers;v.disabledDiagnosticVehicleColliders=report.disabledDiagnosticVehicleColliders;
        Need(TryGround(new Vector2(cameraGround.x,cameraGround.z),out v.support),"Actual camera terrain support disappeared");v.nativeGroundSupported=true;
        var cell=NeonWorldStreamer.Cell(cameraGround);v.chunkX=cell.x;v.chunkZ=cell.y;
        if(NeonWorldBounds.StreamsChunk(cell.x,cell.y))Need(streamer.IsChunkLoaded(cell),"Normal native chunk not loaded");
        NeonMatureTreeWorkTrace.ResetView(name);
        yield return Stable(v);
        Need(TryGround(new Vector2(cameraGround.x,cameraGround.z),out v.support),"Actual support lost before capture");
        v.grassInstances=grass.Instances;v.grassDraws=grass.DrawCalls;v.grassPatches=grass.PatchCount;grass.Coverage(cameraView,out v.grassExpected,out v.grassMissing);
        v.forestTrees=NeonForestRenderer.VisibleTrees;v.forestTriangles=NeonForestRenderer.Triangles;v.forestModels=NeonForestRenderer.NativeModelTrees;v.forestModelTriangles=NeonForestRenderer.NativeModelTriangles;v.forestBillboards=NeonForestRenderer.NativeBillboardFallbackTrees;
        v.natureInstances=NeonMapNaturalAssets.VisibleInstances;v.natureTriangles=NeonMapNaturalAssets.SubmittedTriangles;v.chunkRevision=streamer.ChunkRevision;v.loadedChunks=streamer.LoadedCount;v.focusRevision=focusRevision;
        v.matureTrees=NeonMatureTreeWorkTrace.Capture();
        ReadActualGrass(v);Need(v.grassInstances>0&&v.grassDraws>0&&v.grassExpected>0&&v.grassMissing==0&&v.actualVisibleRootWitness,"Actual visible native MAIN grass is absent/incomplete: "+name);
        if(index==1||index==2){ReadSelectedPbr(v);Need(v.natureInstances>0&&v.selectedPbrSubmitted,"Selected actual current PBR placement was not submitted by normal renderer");}
        if(index==3)Need(v.forestTrees>0&&v.forestModels>0&&v.forestModelTriangles<=NeonForestRenderer.MaximumNativeModelTriangles,"Actual bounded forest source models absent");
        Need(FramebufferFailure()==null,"Native image conditions changed before readback");
        if(report.initialStockVehicle!=null){v.stockVehicleBeforeCapture=NeonCityQaVehicleWitness.Capture(car,cameraView);NeonCityQaVehicleWitness.AssertSameConfig(report.initialStockVehicle,v.stockVehicleBeforeCapture,false);}
        var image=ScreenCapture.CaptureScreenshotAsTexture();try{Need(image!=null&&image.width==1920&&image.height==1080,"Native1080p readback missing");v.screenshot=name+".png";File.WriteAllBytes(Path.Combine(output,v.screenshot),image.EncodeToPNG());}finally{if(image!=null)Destroy(image);}
        if(report.initialStockVehicle!=null){v.stockVehicleAfterCapture=NeonCityQaVehicleWitness.Capture(car,cameraView);NeonCityQaVehicleWitness.AssertSameConfig(report.initialStockVehicle,v.stockVehicleAfterCapture,false);}
        v.captureChecksPassed=true;report.width=Screen.width;report.height=Screen.height;Save();
    }
    // The car remains the normal streaming anchor, but these are PURE WORLD
    // stills: its own shell/body must neither hide grass nor intercept support.
    // No world collider is ignored by TryGround or modified here.
    void HideDiagnosticVehicle(bool refresh)
    {
        if(car==null||body==null||!report.diagnosticVehicleIsolationConfigured)return;
        if(refresh){vehicleRenderers=car.GetComponentsInChildren<Renderer>(true);vehicleColliders=car.GetComponentsInChildren<Collider>(true);}
        int hidden=0,disabled=0;
        foreach(var renderer in vehicleRenderers)
        {
            if(renderer==null||!renderer.transform.IsChildOf(car.transform))continue;
            renderer.enabled=false;renderer.forceRenderingOff=true;hidden++;
        }
        foreach(var collider in vehicleColliders)
        {
            if(collider==null||!collider.transform.IsChildOf(car.transform))continue;
            collider.enabled=false;disabled++;
        }
        body.detectCollisions=false;
        report.hiddenDiagnosticVehicleRenderers=hidden;report.disabledDiagnosticVehicleColliders=disabled;
        report.diagnosticVehicleHidden=hidden>0;report.diagnosticVehicleCollisionsDisabled=disabled>0&&!body.detectCollisions;
    }
    string VehicleIsolationFailure()
    {
        if(!report.diagnosticVehicleIsolationConfigured||car==null||body==null||!report.diagnosticVehicleHidden||!report.diagnosticVehicleCollisionsDisabled||body.detectCollisions)return "Existing diagnostic vehicle isolation absent";
        foreach(var renderer in vehicleRenderers)if(renderer!=null&&renderer.transform.IsChildOf(car.transform)&&(renderer.enabled||!renderer.forceRenderingOff))return "Owned diagnostic vehicle renderer became visible";
        foreach(var collider in vehicleColliders)if(collider!=null&&collider.transform.IsChildOf(car.transform)&&collider.enabled)return "Owned diagnostic vehicle collider became enabled";
        return null;
    }
    string FramebufferFailure()
    {
        string isolation=VehicleIsolationFailure();if(isolation!=null)return isolation;
        if(!Application.isFocused)return "Application.isFocused=false";
        if(Screen.width!=1920||Screen.height!=1080)return "Native1920x1080 unavailable";
        if(cameraView==null||!cameraView.enabled||!cameraView.gameObject.activeInHierarchy||cameraView.targetTexture!=null||NeonWorldLoading.SuppressCameraRendering(cameraView))return "Actual screen camera unavailable";
        if(Time.timeScale<=0||QualitySettings.GetQualityLevel()!=high||pipeline==null||pipeline.renderScale!=1)return "High/scale1/unpaused required";
        if(Vector3.Distance(cameraView.transform.position,eye)>.01f||Quaternion.Angle(cameraView.transform.rotation,Quaternion.LookRotation(target-eye,Vector3.up))>.05f)return "Actual image camera overridden";
        return null;
    }
    IEnumerator Stable(View v)
    {
        report.phase="wait-focus "+v.name;Save();double deadline=Time.realtimeSinceStartupAsDouble+180,stable=-1;int revision=streamer.ChunkRevision,focus=focusRevision,startRendered=renderedFrames;string previous=null;
        while(true)
        {
            string state=FramebufferFailure();grass.Coverage(cameraView,out int expected,out int missing);
            if(state==null&&(NeonWorldLoading.IsLoading||expected==0||missing!=0))state="Waiting actual native grass/chunks";
            if(revision!=streamer.ChunkRevision||focus!=focusRevision){stable=-1;revision=streamer.ChunkRevision;focus=focusRevision;startRendered=renderedFrames;}
            if(state==null){if(stable<0){stable=Time.realtimeSinceStartupAsDouble;startRendered=renderedFrames;}if(Time.realtimeSinceStartupAsDouble-stable>=3&&renderedFrames-startRendered>=3){v.actualRenderedFrames=renderedFrames-startRendered;WriteReady("READY");yield return eof;Need(FramebufferFailure()==null&&focus==focusRevision&&revision==streamer.ChunkRevision,"Focus/chunks changed during capture gate");yield break;}}
            else stable=-1;
            string label=state??"STABILIZING";if(label!=previous){WriteReady(label);previous=label;}
            Need(Time.realtimeSinceStartupAsDouble<deadline,"Native image readiness timed out: "+label);yield return null;
        }
    }
    void ReadActualGrass(View view)
    {
        var cached=typeof(NeonInstancedGrass).GetField("patches",Hidden).GetValue(grass) as IDictionary;Need(cached!=null,"Actual grass cache missing");
        var originalRoots=new HashSet<Vector3>();
        foreach(DictionaryEntry entry in cached)
        {
            var patch=entry.Value;var owner=patch.GetType().GetField("owner").GetValue(patch) as Transform;if(owner==null||!owner.gameObject.activeInHierarchy||NeonWorldStreamer.IsPreparingTransform(owner))continue;
            var arrays=patch.GetType().GetField("plants").GetValue(patch) as Array;if(arrays==null)continue;
            ReadMatrices(arrays,originalRoots);
        }
        Need(submittedFrame==Time.frameCount&&submissionFailure==null,"Grass witnesses must come from this actual camera frame without truncated submissions: "+submissionFailure);
        view.submittedRootFrame=submittedFrame;view.submittedRootCandidates=submittedGrass.Count;
        var seen=new HashSet<Vector3>();
        foreach(var submitted in submittedGrass)
        {
            var root=submitted.root;if(!originalRoots.Contains(root)||!seen.Add(root))continue;view.rootMatricesExamined++;
            var screen=cameraView.WorldToViewportPoint(root+Vector3.up*.08f);if(screen.z<=0||screen.x<.05f||screen.x>.95f||screen.y<.05f||screen.y>.95f)continue;
            if(!TryGround(new Vector2(root.x,root.z),out var support)||Mathf.Abs(support.point.y-root.y)>=.4f)continue;
            var line=root+Vector3.up*.08f-eye;bool obstructed=false;
            foreach(var hit in Physics.RaycastAll(eye,line.normalized,line.magnitude-.15f,~0,QueryTriggerInteraction.Ignore))if(hit.collider.attachedRigidbody==null){obstructed=true;break;}
            if(obstructed)continue;
            view.grassRoots.Add(support);view.actualGrassSubmissions.Add(new SubmissionWitness{root=root,fade=submitted.fade,mesh=submitted.mesh.name,material=submitted.material.name,frame=submittedFrame});
            if(view.grassRoots.Count>=8)break;
        }
        // Actual API submission + original root membership, in-view projection,
        // terrain support and unobstructed sightline. Pixel quality is reviewed
        // separately; neither alpha coverage nor FPS is inferred from a matrix.
        view.actualSubmittedRootWitness=view.actualVisibleRootWitness=view.grassRoots.Count>0;
    }
    void ReadMatrices(Array values,HashSet<Vector3> roots)
    {
        foreach(var item in values)
        {
            if(item is Array nested){ReadMatrices(nested,roots);continue;}if(!(item is Matrix4x4 m))continue;
            var root=new Vector3(m.m03,m.m13,m.m23);if((root-eye).sqrMagnitude<=20*20)roots.Add(root);
        }
    }
    void ReadSelectedPbr(View view)
    {
        var renderer=FindFirstObjectByType<NeonMapNaturalAssets>();var batches=typeof(NeonMapNaturalAssets).GetField("batches",Hidden).GetValue(renderer) as List<Matrix4x4>[][];
        NeonMapNaturalAssetBank.Placement selected=null;foreach(var p in bank.placements)if(p.id==view.placementId){selected=p;break;}
        Need(selected!=null&&batches!=null,"Normal actual nature batches/placement missing");
        int selectedIndex=(int)typeof(NeonMapNaturalAssets).GetMethod("SpeciesIndex",Hidden).Invoke(renderer,new object[]{selected});
        view.selectedMaturePlacement=selectedIndex>=bank.species.Length;
        if(view.selectedMaturePlacement)
        {
            var trace=view.matureTrees;Need(trace!=null&&trace.selectedMatureBank,"Selected mature root fell back to the old bank");
            foreach(var draw in trace.submissions)if(draw.camera==cameraView.name&&draw.frame==Time.frameCount&&Array.IndexOf(draw.placementIds,selected.id)>=0&&draw.instances>0&&draw.submittedTriangles>0)view.actualMatureSelectedSubmitted=true;
            Need(view.actualMatureSelectedSubmitted,"Selected mature root lacks actual post-API submission in this capture frame");
            var palette=(NeonMapNaturalAssetBank.Species[])typeof(NeonMapNaturalAssets).GetField("renderSpecies",Hidden).GetValue(renderer);view.originalPlacementSource=view.source;view.actualMatureSourceId=palette[selectedIndex].id;view.source=palette[selectedIndex].source;view.license=palette[selectedIndex].license;
        }
        for(int lod=0;lod<batches[selectedIndex].Length;lod++)foreach(var matrix in batches[selectedIndex][lod])
            if(new Vector3(matrix.m03,matrix.m13,matrix.m23)==selected.position){view.selectedPbrSubmitted=true;view.selectedPbrLod=lod;return;}
    }
    // This opt-in extension never changes the six original-region cases above.
    string matureQaPoseSha256;MeshCollider[] matureQaTrunks;NeonMatureTreeBank matureQaBank;readonly Dictionary<string,NeonMapNaturalAssetBank.Placement> matureQaRoots=new Dictionary<string,NeonMapNaturalAssetBank.Placement>(StringComparer.Ordinal);
    IEnumerator CaptureMatureViews()
    {
        var mature=Resources.Load<NeonMatureTreeBank>(NeonMatureTreeBank.Resource);
        Need(mature!=null&&mature.approvedForRuntime&&mature.species.Length==2,"Explicit mature views require the actual approved two-family bank");
        matureQaBank=mature;var renderer=FindFirstObjectByType<NeonMapNaturalAssets>();Need(renderer!=null,"Actual nature renderer missing");matureQaTrunks=(MeshCollider[])typeof(NeonMapNaturalAssets).GetField("trunks",Hidden).GetValue(renderer);Need(matureQaTrunks!=null,"Actual source stem pool missing");
        matureQaPoseSha256=NeonMatureTreeBank.PoseHash(bank.placements);
        matureQaRoots.Clear();foreach(var p in bank.placements)matureQaRoots.Add(p.id,p);
        var inputs=Resources.Load<TextAsset>("NeonMatureTrees/SourceInputs");Need(inputs!=null&&NeonMatureTreeBank.Hash(inputs.bytes)==mature.sourceInputsSha256,"Actual current mature SourceInputs hash differs");
        var trace=NeonMatureTreeWorkTrace.Capture();Need(CurrentMatureBank(mature,trace),"Approved mature bank was not attached by normal gameplay");
        var ids=new[]{"mature:e08861d6-1f34-420b-8d40-dcadee15f22f","mature:cb00a6e8-b746-4ced-8ecd-ed8133ced095"};
        var labels=new[]{"Evergreen16","Broadleaf9"};
        for(int family=0;family<ids.Length;family++)
        {
            int species=Array.FindIndex(mature.species,s=>s.id==ids[family]);Need(species>=0,"Required genuine mature family missing: "+ids[family]);
            var roots=new List<NeonMatureTreeBank.Override>();foreach(var item in mature.overrides)if(item.species==species)roots.Add(item);
            // Rank only published unchanged park roots by proximity to the
            // original park region. Camera coordinates derive from each root.
            roots.Sort((a,b)=>{var pa=OriginalRoot(a.placementId);var pb=OriginalRoot(b.placementId);float da=(new Vector2(pa.position.x,pa.position.z)-new Vector2(-1840,2800)).sqrMagnitude,db=(new Vector2(pb.position.x,pb.position.z)-new Vector2(-1840,2800)).sqrMagnitude;int c=da.CompareTo(db);return c!=0?c:StringComparer.Ordinal.Compare(a.placementId,b.placementId);});
            Need(roots.Count>0,"No actual approved override for "+ids[family]);
            for(int range=0;range<2;range++)
            {
                int lod=range==0?0:2;bool captured=false;
                // Bounded real-map search, no substitute root or fake draw.
                for(int rootIndex=0;rootIndex<Math.Min(8,roots.Count)&&!captured;rootIndex++)
                {
                    var item=roots[rootIndex];var p=OriginalRoot(item.placementId);var source=mature.species[species];
                    Need(item.originalPoseSha256==NeonMatureTreeBank.PoseHash(p)&&p.id.StartsWith("map:park:",StringComparison.Ordinal),"Approved original park pose changed");
                    eye=p.position+new Vector3(0,2,-8);target=p.Matrix.MultiplyPoint3x4(source.bounds.center);pinned=true;Pin();yield return Prepare(p.position,false);
                    for(int angleIndex=0;angleIndex<16&&!captured;angleIndex++)
                    {
                        float distance=lod==0?8:110*Mathf.Max(1,p.scale),angle=(p.yaw+angleIndex*22.5f)*Mathf.Deg2Rad;
                        var xz=new Vector2(p.position.x+Mathf.Sin(angle)*distance,p.position.z+Mathf.Cos(angle)*distance);
                        if(!TryGround(xz,out var ground,.75f))continue;
                        eye=ground.point+Vector3.up*1.65f;target=p.Matrix.MultiplyPoint3x4(source.bounds.center);Pin();
                        float actualDistance=Vector3.Distance(eye,p.position);if(lod==0&&actualDistance>=10||lod==2&&(!NeonMatureTreeBank.FarEligible(source,p.scale,actualDistance*actualDistance)||actualDistance>=175))continue;
                        // A blocked world sightline is rejected, never hidden.
                        if(MatureSightlineBlocked(p,source))continue;
                        yield return Prepare(ground.point,false);Pin();HideDiagnosticVehicle(true);Physics.SyncTransforms();if(MatureSightlineBlocked(p,source))continue;
                        string name="Mature"+(family*2+range+1).ToString("D2")+"-"+labels[family]+(lod==0?"-NearDetail":"-Far");
                        NeonMatureTreeWorkTrace.ResetView(name);
                        // Probe real frames first: budget/cap exclusion remains
                        // a failed candidate; a cached matrix is insufficient.
                        double probeDeadline=Time.realtimeSinceStartupAsDouble+1;bool submitted=false;
                        do{yield return eof;var probe=NeonMatureTreeWorkTrace.Capture();submitted=HasMatureDraw(probe,mature,p,source.id,lod,true)&&(lod!=0||HasMatureCollider(probe,p,source.id));}while(!submitted&&Time.realtimeSinceStartupAsDouble<probeDeadline);
                        if(!submitted)continue;
                        var v=new View{name=name,selection="Actual approved unchanged park override; bounded camera support/sightline search. "+(lod==0?"Near-detail crop at production LOD0 below10m, unchanged ground-eye/FOV62; tall evergreen whole crown is outside this close frame.":"Actual production LOD2 beyond the reviewed scale-dependent far threshold; no grass requirement."),placementId=p.id,mapFillId=p.mapFillId,source=source.source,license=source.license,focus=p.position,eye=eye,target=target,fov=62,requiredMatureLod=lod,actualMatureSourceId=source.id,originalPlacementSource=bank.species[p.species].source,originalPoseSha256=item.originalPoseSha256,approvedClearanceRadius=item.clearanceRadius,sourceRadius=source.actualVertexRadius*p.scale,cameraRootDistance=actualDistance,matureBankGeometrySha256=mature.geometrySha256,matureSourceInputsSha256=mature.sourceInputsSha256,matureBasePoseSha256=mature.basePoseSha256};
                        Need(mask.Clear(new Vector2(p.position.x,p.position.z),item.clearanceRadius)&&item.clearanceRadius>=v.sourceRadius+1,"Current immutable source clearance failed");v.actualCrownClearance=true;
                        yield return StableMature(v,mature,p,source.id);
                        Need(TryGround(xz,out v.support,.75f),"Actual mature camera support disappeared");v.nativeGroundSupported=true;
                        var cell=NeonWorldStreamer.Cell(v.support.point);v.chunkX=cell.x;v.chunkZ=cell.y;if(NeonWorldBounds.StreamsChunk(cell.x,cell.y))Need(streamer.IsChunkLoaded(cell),"Actual mature camera chunk not loaded");
                        v.matureTrees=NeonMatureTreeWorkTrace.Capture();Need(HasMatureDraw(v.matureTrees,mature,p,source.id,lod,true),"Selected source lacks actual current-frame mesh/PBR draw");
                        v.selectedMaturePlacement=v.actualMatureSelectedSubmitted=v.selectedPbrSubmitted=true;v.selectedPbrLod=lod;v.actualMatureCollider=HasMatureCollider(v.matureTrees,p,source.id);Need(lod!=0||v.actualMatureCollider,"Near source stem collider absent");
                        v.natureInstances=NeonMapNaturalAssets.VisibleInstances;v.natureTriangles=NeonMapNaturalAssets.SubmittedTriangles;v.chunkRevision=streamer.ChunkRevision;v.loadedChunks=streamer.LoadedCount;v.focusRevision=focusRevision;
                        v.diagnosticVehicleHidden=report.diagnosticVehicleHidden;v.diagnosticVehicleCollisionsDisabled=report.diagnosticVehicleCollisionsDisabled;v.hiddenDiagnosticVehicleRenderers=report.hiddenDiagnosticVehicleRenderers;v.disabledDiagnosticVehicleColliders=report.disabledDiagnosticVehicleColliders;
                        Need(FramebufferFailure()==null&&!MatureSightlineBlocked(p,source),"Mature framebuffer/sightline conditions changed before readback");
                        if(report.initialStockVehicle!=null){v.stockVehicleBeforeCapture=NeonCityQaVehicleWitness.Capture(car,cameraView);NeonCityQaVehicleWitness.AssertSameConfig(report.initialStockVehicle,v.stockVehicleBeforeCapture,false);}
                        var image=ScreenCapture.CaptureScreenshotAsTexture();try{Need(image!=null&&image.width==1920&&image.height==1080,"Actual native mature1080p readback missing");v.screenshot=name+".png";var bytes=image.EncodeToPNG();File.WriteAllBytes(Path.Combine(output,v.screenshot),bytes);v.screenshotSha256=NeonMatureTreeBank.Hash(bytes);}finally{if(image!=null)Destroy(image);}
                        if(report.initialStockVehicle!=null){v.stockVehicleAfterCapture=NeonCityQaVehicleWitness.Capture(car,cameraView);NeonCityQaVehicleWitness.AssertSameConfig(report.initialStockVehicle,v.stockVehicleAfterCapture,false);}
                        v.captureChecksPassed=true;report.matureViews.Add(v);Save();captured=true;
                    }
                }
                Need(captured,"No genuinely submitted supported "+ids[family]+" LOD"+lod+" in bounded approved park search; mature Windows proof remains pending");
            }
        }
        Need(report.matureViews.Count==4,"All four actual mature near/far captures required");report.matureViewsCaptureChecksPassed=true;
    }
    NeonMapNaturalAssetBank.Placement OriginalRoot(string id)
    {if(matureQaRoots.TryGetValue(id,out var p))return p;throw new InvalidOperationException("Approved override has no original root: "+id);}
    bool MatureSightlineBlocked(NeonMapNaturalAssetBank.Placement p,NeonMapNaturalAssetBank.Species source)
    {
        var line=target-eye;
        foreach(var hit in Physics.RaycastAll(eye,line.normalized,line.magnitude,~0,QueryTriggerInteraction.Ignore))
        {
            // The selected tree's own unchanged production wood belongs in its
            // picture. Only that exact mesh/TRS is self-occlusion; every other
            // world/terrain/tree obstruction rejects the camera. No collider is
            // disabled or hidden by this read-only sightline test.
            if(hit.collider is MeshCollider stem&&stem.sharedMesh==source.trunk&&Vector3.Distance(stem.transform.position,p.position)<.001f&&Mathf.Abs(Mathf.DeltaAngle(stem.transform.eulerAngles.y,p.yaw))<.001f&&Vector3.Distance(stem.transform.localScale,Vector3.one*p.scale)<.0001f)continue;
            return true;
        }
        return false;
    }
    bool CurrentMatureBank(NeonMatureTreeBank mature,NeonMatureTreeWorkTrace.Snapshot trace)
    {return trace!=null&&trace.selectedMatureBank&&trace.bankGeometrySha256==mature.geometrySha256&&trace.sourceInputsSha256==mature.sourceInputsSha256&&trace.basePoseSha256==mature.basePoseSha256&&mature.baseGeometrySha256==bank.geometrySha256&&mature.basePoseSha256==matureQaPoseSha256;}
    bool HasMatureDraw(NeonMatureTreeWorkTrace.Snapshot trace,NeonMatureTreeBank mature,NeonMapNaturalAssetBank.Placement p,string sourceId,int lod,bool currentFrame)
    {
        if(!CurrentMatureBank(mature,trace))return false;
        foreach(var draw in trace.submissions)if(draw.sourceId==sourceId&&draw.camera==cameraView.name&&draw.lod==lod&&draw.frame>=trace.viewStartFrame&&(!currentFrame||draw.frame==Time.frameCount)&&draw.instances>0&&draw.submittedTriangles>0&&draw.placementIds!=null&&Array.IndexOf(draw.placementIds,p.id)>=0&&!string.IsNullOrEmpty(draw.meshSha256)&&!string.IsNullOrEmpty(draw.pbrSha256)&&!string.IsNullOrEmpty(draw.originalSourceSha256))return true;
        return false;
    }
    bool HasMatureCollider(NeonMatureTreeWorkTrace.Snapshot trace,NeonMapNaturalAssetBank.Placement p,string sourceId)
    {
        var source=Array.Find(matureQaBank.species,s=>s.id==sourceId);bool live=false;
        foreach(var stem in matureQaTrunks)if(stem!=null&&stem.enabled&&stem.gameObject.activeInHierarchy&&stem.sharedMesh==source.trunk&&Vector3.Distance(stem.transform.position,p.position)<.001f&&Mathf.Abs(Mathf.DeltaAngle(stem.transform.eulerAngles.y,p.yaw))<.001f&&Vector3.Distance(stem.transform.localScale,Vector3.one*p.scale)<.0001f){live=true;break;}
        if(!live)return false;
        foreach(var hit in trace.colliders)if(hit.sourceId==sourceId&&hit.placementId==p.id&&hit.frame>=trace.viewStartFrame&&hit.frame<=Time.frameCount&&hit.triangles>0&&!string.IsNullOrEmpty(hit.meshSha256)&&Vector3.Distance(hit.position,p.position)<.001f&&Mathf.Abs(hit.scale-p.scale)<.0001f&&Mathf.Abs(Mathf.DeltaAngle(hit.yaw,p.yaw))<.001f)return true;return false;
    }
    IEnumerator StableMature(View v,NeonMatureTreeBank mature,NeonMapNaturalAssetBank.Placement p,string sourceId)
    {
        report.phase="wait-focus "+v.name;Save();double deadline=Time.realtimeSinceStartupAsDouble+180,stable=-1;int revision=streamer.ChunkRevision,focus=focusRevision,startRendered=renderedFrames;string previous=null;
        while(true)
        {
            yield return eof;string state=FramebufferFailure();var trace=NeonMatureTreeWorkTrace.Capture();
            if(state==null&&(NeonWorldLoading.IsLoading||!HasMatureDraw(trace,mature,p,sourceId,v.requiredMatureLod,true)||v.requiredMatureLod==0&&!HasMatureCollider(trace,p,sourceId)))state="Waiting actual selected mature draw/collider";
            if(revision!=streamer.ChunkRevision||focus!=focusRevision){stable=-1;revision=streamer.ChunkRevision;focus=focusRevision;startRendered=renderedFrames;}
            if(state==null){if(stable<0){stable=Time.realtimeSinceStartupAsDouble;startRendered=renderedFrames;}if(Time.realtimeSinceStartupAsDouble-stable>=3&&renderedFrames-startRendered>=3){v.actualRenderedFrames=renderedFrames-startRendered;WriteReady("READY");Need(FramebufferFailure()==null&&focus==focusRevision&&revision==streamer.ChunkRevision,"Mature focus/chunks changed during capture gate");yield break;}}
            else stable=-1;string label=state??"STABILIZING";if(label!=previous){WriteReady(label);previous=label;}Need(Time.realtimeSinceStartupAsDouble<deadline,"Mature image readiness timed out: "+label);
        }
    }

    void ReadMatureCoverage()
    {
        var selected=NeonMatureTreeWorkTrace.Capture();report.matureBankSelected=selected.selectedMatureBank;report.matureBankGeometrySha256=selected.bankGeometrySha256;report.matureSourceInputsSha256=selected.sourceInputsSha256;
        report.matureFamiliesPendingExplicitWindowsViews.Clear();
        if(!selected.selectedMatureBank){report.matureFamiliesPendingExplicitWindowsViews.Add("No selected reviewed mature bank; fallback is not a mature-family pass");return;}
        foreach(var family in selected.families)
        {
            bool assigned=family.assigned>0,drawn=false,collider=false;
            var allViews=new List<View>(report.views);allViews.AddRange(report.matureViews);
            foreach(var v in allViews)if(v.matureTrees!=null&&v.matureTrees.selectedMatureBank&&v.matureTrees.bankGeometrySha256==selected.bankGeometrySha256)
            {
                foreach(var draw in v.matureTrees.submissions)if(draw.camera==cameraView.name&&draw.sourceId==family.sourceId&&draw.frame>=v.matureTrees.viewStartFrame&&draw.instances>0&&draw.submittedTriangles>0&&draw.placementIds.Length>0)drawn=true;
                foreach(var hit in v.matureTrees.colliders)if(hit.sourceId==family.sourceId&&hit.frame>=v.matureTrees.viewStartFrame&&hit.triangles>0)collider=true;
            }
            if(!assigned||!drawn||!collider)report.matureFamiliesPendingExplicitWindowsViews.Add(family.sourceId+": assigned="+assigned+", actualDraw="+drawn+", actualCollider="+collider+"; explicit extra current-bank Windows view remains pending");
        }
        report.matureFamilyCoverageComplete=report.matureFamiliesPendingExplicitWindowsViews.Count==0;
    }
    void Finish(bool captured,string error)
    {
        if(done)return;done=true;NeonMatureTreeWorkTrace.StopWitness();CapturingGrassSubmissions=false;report.finished=true;report.captureChecksPassed=captured;report.error=error;if(error!=null)report.failures.Add(error);report.phase=captured?"capture-checks-complete-pixel-review-pending":"FAILED";
        if(grass!=null)grass.EndPreload();Save();WriteReady(report.phase);Debug.Log("MAIN GREEN WINDOWS "+report.phase);Application.Quit(captured?0:1);
    }
    void OnDestroy(){NeonMatureTreeWorkTrace.StopWitness();if(capturing==this){capturing=null;CapturingGrassSubmissions=false;}RenderPipelineManager.endCameraRendering-=Rendered;if(grass!=null)grass.EndPreload();}
}
