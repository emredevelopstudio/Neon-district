using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using NeonDistrict.LivingCity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Opt-in measurement of the real rendered game. Setup teleports are separate
// from physical drives; the latter use the unchanged controller/WheelColliders.
[DefaultExecutionOrder(20000)]
public sealed partial class NeonMapWorldWindowsQa : MonoBehaviour
{
    const string Flag="-neon-map-world-qa";
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    [Serializable] sealed class CpuMarker {public string name,category,unit;public int samples;public double meanMs,maxMs;public long eventCount;}
    sealed class CpuRecorder {public string name,category;public ProfilerRecorder recorder;public double sum,max;public int samples;public long events;}
    [Serializable] sealed class Probe
    {
        public string name,sourceId,screenshot,mode;
        public NeonCityQaVehicleWitness.Snapshot vehicleBefore,vehicleAfter,vehiclePhoto,vehiclePhotoAfter;
        public Vector3 start,end;
        public int frames,loadedChunks,supportedWheelSamples,unsupportedWheelSamples,chunkRevisionBefore,chunkRevisionAfter,emergencySupportBefore,emergencySupportAfter;
        public double meanMs,p99Ms,maxMs,fps,onePercentLow,onePercentMeanMs,seconds,cpuMs,gpuMs;
        public int onePercentLowFrames;public bool quarantined,pendingIntervalIncomplete;public double pendingFrameAbortMs;public string measurementFailure;
        public List<WheelWitness> wheelWitnesses=new List<WheelWitness>();
        public long allocatedBytes,graphicsBytes,drawCalls,triangles;
        public NeonMapWorldQaIsolation.ProbeTrace isolation;
        public long drawCallsTotal,trianglesTotal;public int drawCounterFrames,unavailableDrawCounterFrames;
        public int timingReadingCount,uniqueTimingSamples,gpuSampleCount,cpuSampleCount,unstampedTimingReadings;public ulong firstTimingStamp,lastTimingStamp;
        public double gpuSampleSumMs,cpuFrameSampleSumMs,mainThreadSampleSumMs,renderThreadSampleSumMs,presentWaitSampleSumMs,gpuSampleMaximumMs;
        public float maxLaneError,distance,maximumSpeed,routeMetres;
        public double maximumStreamingSliceMs;
        // Lifetime maxima since player startup; these are not per-probe costs.
        public double lifetimeMaximumReconciliationMeshCommitMs,lifetimeMaximumReconciliationColliderCommitMs;
        public string slowestStreamingStage;
        public bool focused=true,completed,rendered,liveGpsWaypoint;
        public int gpsRefreshes,gpsUnavailableFrames;
        public List<float> frameMs=new List<float>();
        public string drivePathDump;public bool actualTrafficOwner;public Vector3 sensorHalfExtents;
        public string steeringReference;public int rearAxleWheelCount;public Vector3 rearAxleBodyOffset;
        public int obstacleBrakeSamples,junctionYieldSamples,sensorSaturations,driverFrames,invalidJunctionOutputs;
        public double obstacleLimitedSeconds,junctionYieldSeconds,stoppedWaitSeconds,driverCpuTotalMs,maximumDriverCpuMs;
        public double driverCpuMeanMs,minimapCpuMeanMs,routeRefreshCpuMeanMs;
        public bool photoControllerActive,photoKinematic,photoWaypoint;public int photoFrame;
        public double minimapCpuTotalMs,maximumMinimapCpuMs,routeRefreshCpuTotalMs,maximumRouteRefreshCpuMs;
        public int minimapCpuFrames,routeRefreshCpuFrames,maximumMinimapTriangleCandidates,maximumMinimapRouteSegments,maximumMinimapRouteJoins;
        // Actual native activity/cost counters, sampled only before/after
        // each measurement. Lifetime maxima are not per-probe frame timings.
        public bool urbanFarBatchingEnabled,diagnosticSynchronousPrefabs;
        public int urbanAsyncStartedDelta,urbanAsyncCompletedDelta,urbanAsyncCancelledDelta,urbanAsyncEmergencyCompletionsDelta,urbanAsyncPendingAtEnd;
        public int urbanFarBatchGroupDelta,urbanFarBatchRendererDelta,urbanFarBatchGroupsTotal,urbanFarBatchRenderersTotal;
        public long urbanFarBatchVerticesDelta,urbanFarBatchVerticesTotal;
        public double lifetimeUrbanMaximumSyncInstantiateMs,lifetimeUrbanMaximumAsyncStartMs,lifetimeUrbanMaximumAsyncPublishMs,lifetimeUrbanMaximumAsyncLatencyMs,lifetimeUrbanMaximumFarCombineMs;
        public float nativeAsyncIntegrationTargetMs;
        public long routeRefreshCountDelta;
        public List<DriverSample> driverSamples=new List<DriverSample>();
        public double mainThreadMs,renderThreadMs,presentWaitMs,wheelProbeCpuMs,cameraPinCpuMs;
        public List<CpuMarker> cpuMarkers=new List<CpuMarker>();
        public List<string> trafficCpuSamplesJson=new List<string>();
        public List<string> environmentCpuSamplesJson=new List<string>();
        public double grassCpuMeanMs,grassPlanningMeanMs,grassSamplingMeanMs,grassSnapshotMeanMs,grassCpuMaxMs;public int grassCpuFrames;
        // Actual matching gameplay-camera submissions sampled after rendering.
        // Sums are across nativeLawnSubmissionFrames, not endpoint/lifetime counts.
        public bool nativeLawnFarFadeCullConfigured;
        public int nativeLawnSubmissionFrames,nativeLawnFarFadeCullReadyFrames,nativeLawnFarFadeCulledInstancesMaximum;
        public long nativeLawnSubmittedTrianglesTotal,nativeLawnFarSubmittedInstancesTotal,nativeLawnFarBudgetInstancesTotal;
        public long nativeLawnFarFadeCulledInstancesTotal,nativeLawnFarFadeCulledTrianglesTotal;
    }
    [Serializable] sealed class Result
    {
        public string utc,buildGuid,gpu,cpu,api,quality,terrainPolicy,reason,phase;
        public string qaKind;public bool full14AcceptanceSuite;
        public bool diagnosticOnly,acceptanceEligible=true,promotionEligible=true;public string diagnosticKind;public NeonMapWorldQaIsolation.RunState isolation;
        public bool stockVehicleIsolation;public NeonCityQaVehicleWitness.Snapshot initialVehicle;
        public bool finished,passed,saveProtected,mapWorld,navigationRestored,target60Fps,night,baseline;
        public int width,height,nativeLines,placedBuildings;
        public float renderScale;
        public bool profilingSubset;
        public string onePercentLowMethod="1000 / arithmetic mean of the slowest ceil(frameCount * 0.01) measured frame intervals; P99 is reported separately";
        public List<FocusEvent> focusEvents=new List<FocusEvent>();
        public List<CpuMarker> availableTimeMarkers=new List<CpuMarker>();
        public string method="Actual Windows game framebuffer at 1920x1080 High, scale 1. Setup/loading and screenshots excluded. Fixed-view probes keep the vehicle kinematic; physical probes use the existing vehicle controller and WheelColliders with scripted steering/throttle/brake, no pose reset during measurement. Frame intervals are end-of-frame wall time. CPU/GPU and draw calls are recorded only when their engine counters are available. These sampled routes do not certify every road/junction.";
        public List<Probe> probes=new List<Probe>();
        public List<string> failures=new List<string>();
    }
    readonly Result result=new Result();readonly WaitForEndOfFrame frame=new WaitForEndOfFrame();
    PrototypeCarController car;Rigidbody body;NeonWorldStreamer streamer;PrototypeFollowCamera follow;Camera cameraView;
    string output;bool done,driving;Probe active;NeonEuropeanRoadNetwork.Lane lane;float progress;
    float requestedSpeed=60;Vector3[] drivePoints;double[] driveStations;
    double DriveLength=>driveStations==null?0:driveStations[driveStations.Length-1];
    FieldInfo throttle,steering,braking;
    NeonWorldMap worldMap; FieldInfo mapNextUpdate,mapAvailable;
    RigidbodyInterpolation drivingInterpolation;
    ProfilerRecorder drawCalls,triangles;
    readonly List<CpuRecorder> cpuRecorders=new List<CpuRecorder>();bool profileCpu;
    WheelCollider[] measuredWheels;double pinCpuSum;int pinCpuCount;
    NeonInstancedGrass measuredGrass;
    readonly FrameTiming[] timings=new FrameTiming[1];
    bool measuring,measurementInvalidated;string invalidationReason;double invalidationTime,measurementLastFrameTime;
    UniversalRenderPipelineAsset measuredPipeline;int measuredQuality,focusRevision,lastReadyFocusRevision,wheelWitnessCount;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor||NeonMapWorldQaIsolation.CapabilityRequested||Array.IndexOf(Environment.GetCommandLineArgs(),Flag)<0)return;
        new GameObject("Map world Windows measurements").AddComponent<NeonMapWorldWindowsQa>();
    }
    IEnumerator Start()
    {
        var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,Flag);
        profileCpu=Array.IndexOf(args,"-neon-map-world-profile-cpu")>=0;result.profilingSubset=profileCpu;
        if(i+1>=args.Length||!Path.IsPathRooted(args[i+1])){Debug.LogError("Absolute map QA folder required");Application.Quit(2);yield break;}
        output=args[i+1];Directory.CreateDirectory(output);Application.runInBackground=true;
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0&&!done)
        {
            bool more=false;object value=null;Exception error=null;
            try{more=stack.Peek().MoveNext();if(more)value=stack.Peek().Current;}catch(Exception e){error=e;}
            if(error!=null){Finish(false,error.ToString());yield break;}
            if(!more){stack.Pop();continue;}if(value is IEnumerator nested)stack.Push(nested);else yield return value;
        }
    }
    IEnumerator Run()
    {
        result.utc=DateTime.UtcNow.ToString("o");result.phase="startup";Write();
        Require(NeonSaveSystem.IsDiagnosticRun&&NeonAudioOutput.TestMuted,"Protected muted diagnostic required");
        result.baseline=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-map-world-baseline")>=0;
        Require((result.baseline?!NeonMapRebuildMode.Enabled:NeonMapRebuildMode.Enabled)&&SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"Rendered requested map-world variant required");
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
        double deadline=Time.realtimeSinceStartupAsDouble+360;
        while(NeonWorldLoading.IsLoading||(car=FindFirstObjectByType<PrototypeCarController>())==null||!car.enabled||Time.timeScale<=0)
        {Require(Time.realtimeSinceStartupAsDouble<deadline,"Startup timeout "+NeonWorldLoading.Stage);yield return null;}
        worldMap=FindFirstObjectByType<NeonWorldMap>();mapNextUpdate=typeof(NeonWorldMap).GetField("nextRouteUpdate",Hidden);mapAvailable=typeof(NeonWorldMap).GetField("routeAvailable",Hidden);
        if(worldMap!=null)worldMap.ClearWaypoint();
        body=car.GetComponent<Rigidbody>();streamer=FindFirstObjectByType<NeonWorldStreamer>();follow=FindFirstObjectByType<PrototypeFollowCamera>();cameraView=follow.GetComponent<Camera>();
        measuredWheels=car.GetComponentsInChildren<WheelCollider>();
        measuredGrass=FindFirstObjectByType<NeonInstancedGrass>();
        Require(body!=null&&streamer!=null&&NeonGameSettings.Instance!=null,"Production world dependencies missing");
        var walker=car.GetComponent<GarageFirstPerson>();if(walker!=null&&walker.IsOnFoot)typeof(GarageFirstPerson).GetMethod("EnterCar",Hidden).Invoke(walker,null);
        var villa=car.GetComponent<VillaGarageTransition>();if(villa!=null&&villa.InVilla)Require(villa.LeaveVilla(),"Could not leave functional villa");
        string preset = adaptiveUltraRun ? "Ultra" : "High";
        measuredQuality=Array.IndexOf(QualitySettings.names,preset);Require(measuredQuality>=0,"Missing graphics preset "+preset);
        NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(measuredQuality);
        var pipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if(pipeline!=null)pipeline.renderScale=1;measuredPipeline=pipeline;BindIsolation();
        if(adaptiveUltraRun) result.method=result.method.Replace("High, scale 1","Ultra, native scale 1, GPU-budgeted shadows and draw distances");
        drivingInterpolation=body.interpolation;car.ClearDriverInput();car.enabled=false;body.interpolation=RigidbodyInterpolation.None;body.isKinematic=true;body.linearVelocity=body.angularVelocity=Vector3.zero;streamer.player=car.transform;follow.enabled=false;
        NeonWorldLoading.DismissCover();NeonWorldLoading.ClearGarageLaunchCover();NeonLaunchCover.Hide();NeonRoadExpansionRenderProof.EnsureWorldCamera(cameraView);
        for(int n=0;n<5;n++)yield return frame;
        InitializeStockQaVehicle();
        result.width=Screen.width;result.height=Screen.height;Require(result.width==1920&&result.height==1080,"Native 1080p unavailable");
        result.gpu=SystemInfo.graphicsDeviceName;result.cpu=SystemInfo.processorType;result.api=SystemInfo.graphicsDeviceType.ToString();result.buildGuid=Application.buildGUID;result.quality=QualitySettings.names[QualitySettings.GetQualityLevel()];result.renderScale=pipeline!=null?pipeline.renderScale:1;result.saveProtected=true;result.mapWorld=!result.baseline;
        result.nativeLines=NeonExactRoadLayout.Shared.NativeLineCount;result.placedBuildings=0;if(!result.baseline)foreach(var b in NeonMapUrbanLayout.Shared.Buildings)if(b.Placed)result.placedBuildings++;
        result.terrainPolicy=result.baseline?"legacy world":NeonExactMapTerrain.PolicyId;
        result.method+=" Each probe requires3continuous seconds of real application focus and native1920x1080 framebuffer before measurement. Focus/pause/size loss aborts the run and preserves all partial frame intervals in quarantine. Fixed views last15seconds. No frame filtering or in-drive rearming.";
        yield return AwaitFocusedFramebuffer("initial");
        // Baseline reads the candidate only for identical fixed camera poses;
        // it is never routed or physically driven on candidate lanes.
        var network=result.baseline?NeonEuropeanRoadNetwork.RestoreExactBake(Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource)):NeonEuropeanRoadNetwork.Shared;result.navigationRestored=!result.baseline&&network.Lanes.Count>0;
        if(result.baseline)result.method+=" Baseline: retained pre-rebuild generators, identical candidate-derived fixed camera coordinates, no physical drive or candidate navigation enabled.";
        drawCalls=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count",1);triangles=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Triangles Count",1);
        if(profileCpu)StartCpuRecorders();
        if(HasRealBuildingFlag()){yield return RunRealBuildingViews(network);yield break;}
        var targets=new[]{new Vector2(0,0),new Vector2(-1000,1800),new Vector2(1200,1800),new Vector2(-1600,500),new Vector2(400,-1800),new Vector2(0,2800),new Vector2(0,-3300),new Vector2(-1600,-3700)};
        var names=new[]{"Innenstadt","Neo-West","Neo-Ost","Westend","Suedstadt","Gewerbepark-Nord","Industrie-Sued","Hafen"};
        for(int n=0;n<targets.Length;n++)
        {
            if(profileCpu&&n!=0&&n!=6)continue;
            if(NeonMapWorldQaIsolation.Requested&&n!=0)continue;
            lane=PickLane(network,targets[n],40,false);Require(lane!=null,"No measured native lane at "+names[n]);
            var p=NeonEuropeanRoadNetwork.Sample(lane.Points,NeonEuropeanRoadNetwork.Length(lane.Points)*.5f);var tangent=NeonEuropeanRoadNetwork.Tangent(lane.Points,false);
            yield return Setup(p,tangent);active=new Probe{name=names[n],mode="fixed-view",sourceId=lane.Road.SourceId,start=body.position};result.probes.Add(active);yield return Measure(15);active.completed=true;yield return Photo();Write();
        }
        for(int n=0;n<(result.baseline?0:4);n++)
        {
            if(profileCpu&&n!=0&&n!=2)continue;
            if(NeonMapWorldQaIsolation.Requested&&n!=0)continue;
            var target=n==0?targets[0]:n==1?targets[4]:n==2?targets[6]:new Vector2(500,2400);
            lane=PickLane(network,target,n==3?1200:220,n==3);if(lane==null){result.failures.Add("No sufficiently long physical drive lane for probe "+n);continue;}
            var start=NeonEuropeanRoadNetwork.Sample(lane.Points,25);var tangent=(NeonEuropeanRoadNetwork.Sample(lane.Points,28)-start).normalized;
            yield return Setup(start,tangent);active=new Probe{name=n==3?"A7-Fahrt":names[n==0?0:n==1?4:6]+"-Fahrt",mode="physical-controller",sourceId=lane.Road.SourceId,start=body.position};result.probes.Add(active);
            requestedSpeed=n==3?130:60;drivePlanName="Lane-"+n;PrepareDrivePath();BeginDriverTelemetry();
            yield return AwaitFocusedFramebuffer(active.name);
            progress=25;body.interpolation=drivingInterpolation;body.isKinematic=false;car.enabled=true;car.EngineRunning=true;car.ClearDriverInput();yield return new WaitForSecondsRealtime(1);driverStarted=previousDriverTime=Time.realtimeSinceStartupAsDouble;driving=true;
            throttle=typeof(PrototypeCarController).GetField("throttle",Hidden);steering=typeof(PrototypeCarController).GetField("steering",Hidden);braking=typeof(PrototypeCarController).GetField("braking",Hidden);
            yield return Measure(n==3?22:16);driving=false;car.ClearDriverInput();
            active.end=body.position;active.distance=progress-25;active.completed=active.distance>80&&active.maxLaneError<2.5f&&active.unsupportedWheelSamples==0&&active.invalidJunctionOutputs==0&&active.sensorSaturations==0;
            if(!active.completed)result.failures.Add(active.name+": physical route incomplete/unsupported, metres="+active.distance+" laneError="+active.maxLaneError+" unsupported="+active.unsupportedWheelSamples);
            yield return Photo();if(active.liveGpsWaypoint)worldMap.ClearWaypoint();car.enabled=false;body.linearVelocity=body.angularVelocity=Vector3.zero;body.isKinematic=true;Write();
        }
        if(!result.baseline)
        {
            // Real shared GPS route across city chunks. Reposition only during
            // setup; the measured drive never moves the body by transform.
            var startLane=PickLane(network,new Vector2(0,600),120,false);
            var endLane=PickLane(network,new Vector2(400,-1800),120,false);
            var start=NeonEuropeanRoadNetwork.Sample(startLane.Points,20);var end=NeonEuropeanRoadNetwork.Sample(endLane.Points,40);
            var gps=new NeonGpsRoute();
            if(gps.Calculate(start+Vector3.up*.8f,new Vector2(end.x,end.z),NeonGpsRoute.TargetLevel.Ground)&&gps.Distance>1400&&gps.WorldPoints.Count>2)
            {
                var path=new Vector3[gps.WorldPoints.Count];for(int i=0;i<path.Length;i++)path[i]=gps.WorldPoints[i];
                lane=new NeonEuropeanRoadNetwork.Lane(startLane.Road,true,0,path);requestedSpeed=80;drivePlanName="GPS-Streaming";PrepareDrivePath();
                yield return Setup(DrivePoint(5),(DrivePoint(8)-DrivePoint(5)).normalized);
                active=new Probe{name="Innenstadt-Streamingfahrt",mode="physical-GPS-route",sourceId="actual shared GPS",start=body.position,routeMetres=(float)DriveLength};result.probes.Add(active);
                Require(worldMap!=null,"Actual live GPS HUD missing");worldMap.SetWaypoint(new Vector2(end.x,end.z));active.liveGpsWaypoint=worldMap.HasWaypoint;
                BeginDriverTelemetry();yield return AwaitFocusedFramebuffer(active.name);progress=5;body.interpolation=drivingInterpolation;body.isKinematic=false;car.enabled=true;car.EngineRunning=true;car.ClearDriverInput();yield return new WaitForSecondsRealtime(1);driverStarted=previousDriverTime=Time.realtimeSinceStartupAsDouble;driving=true;
                throttle=typeof(PrototypeCarController).GetField("throttle",Hidden);steering=typeof(PrototypeCarController).GetField("steering",Hidden);braking=typeof(PrototypeCarController).GetField("braking",Hidden);
                yield return Measure(profileCpu?20:60);driving=false;car.ClearDriverInput();
                active.end=body.position;active.distance=progress-5;active.completed=active.distance>600&&active.maxLaneError<2.5f&&active.unsupportedWheelSamples==0&&active.invalidJunctionOutputs==0&&active.sensorSaturations==0;
                if(!active.completed)result.failures.Add("City GPS streaming drive failed: metres="+active.distance+" laneError="+active.maxLaneError+" unsupported="+active.unsupportedWheelSamples);
                yield return Photo();if(active.liveGpsWaypoint)worldMap.ClearWaypoint();car.enabled=false;body.linearVelocity=body.angularVelocity=Vector3.zero;body.isKinematic=true;Write();
            }
            else result.failures.Add("No connected >1400m actual city GPS route available for continuous drive");
        }
        var lighting=FindFirstObjectByType<NeonCityLighting>();if(lighting!=null&&!profileCpu&&!NeonMapWorldQaIsolation.Requested)
        {
            lane=PickLane(network,targets[0],40,false);var p=NeonEuropeanRoadNetwork.Sample(lane.Points,NeonEuropeanRoadNetwork.Length(lane.Points)*.5f);yield return Setup(p,NeonEuropeanRoadNetwork.Tangent(lane.Points,false));
            lighting.SetNight(true);yield return new WaitForSecondsRealtime(4);active=new Probe{name="Innenstadt-Nacht",mode="fixed-view",sourceId=lane.Road.SourceId,start=body.position};result.probes.Add(active);yield return Measure(15);active.completed=true;result.night=true;yield return Photo();
        }
        // Stable 60 means the measured 1% low also reaches 60; an average
        // above 60 must not conceal regularly visible slow frames.
        result.target60Fps=true;foreach(var probe in result.probes)if(probe.fps<60||probe.onePercentLow<60)result.target60Fps=false;
        Finish(!profileCpu&&result.failures.Count==0,profileCpu?"CPU diagnostic subset only; not the14-probe driving/FPS acceptance.":"Measurements complete; FPS target="+result.target60Fps+". Sampled routes only.");
    }
    static NeonEuropeanRoadNetwork.Lane PickLane(NeonEuropeanRoadNetwork.Network network,Vector2 target,float minimum,bool motorway)
    {
        NeonEuropeanRoadNetwork.Lane best=null;float score=float.PositiveInfinity;
        foreach(var candidate in network.Lanes)
        {
            if(!candidate.Road.SourceId.StartsWith("map:",StringComparison.Ordinal)||candidate.Road.Kind!=(motorway?NeonEuropeanRoadNetwork.RoadKind.Motorway:NeonEuropeanRoadNetwork.RoadKind.Street)||NeonEuropeanRoadNetwork.Length(candidate.Points)<minimum)continue;
            var p=NeonEuropeanRoadNetwork.Sample(candidate.Points,NeonEuropeanRoadNetwork.Length(candidate.Points)*.5f);float d=(new Vector2(p.x,p.z)-target).sqrMagnitude;if(d<score){score=d;best=candidate;}
        }return best;
    }
    IEnumerator Setup(Vector3 p,Vector3 tangent)
    {
        result.phase="loading "+lane.Road.SourceId;Write();car.enabled=false;body.interpolation=RigidbodyInterpolation.None;body.isKinematic=true;
        body.position=p+Vector3.up*.85f;body.rotation=Quaternion.LookRotation(tangent);car.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();PinCamera();
        yield return NeonWorldLoading.Prepare(body.position);Require(NeonWorldLoading.Succeeded,"Neighbourhood load failed: "+NeonWorldLoading.Error);
        body.position=p+Vector3.up*.85f;body.rotation=Quaternion.LookRotation(tangent);car.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();NeonWorldLoading.DismissCover();PinCamera();
        yield return new WaitForSecondsRealtime(3);
    }

    [Serializable] sealed class FocusEvent
    {public string utc,phase;public double seconds;public int frame,width,height;public bool focused,paused,duringMeasurement;}
    [Serializable] sealed class ReadyState
    {
        public string utc,buildGuid,phase,probe,state;public int frame,width,height,quality;
        public bool focused,cameraActive,nativeFramebuffer,finished;public float renderScale;
        public double requiredStableSeconds=3,stableSinceSeconds,deadlineSeconds;
    }
    // Native Unity state is the authority. UI automation can focus the actual
    // window, but cannot create a passing focus sample or a substituted surface.
    string FramebufferFailure()
    {
        string vehicleFailure=StockQaVehicleFailure();if(vehicleFailure!=null)return vehicleFailure;
        if(!Application.isFocused)return "Application.isFocused=false";
        if(Screen.width!=1920||Screen.height!=1080)return "Framebuffer is "+Screen.width+"x"+Screen.height+", expected1920x1080";
        if(cameraView==null||!cameraView.enabled||!cameraView.gameObject.activeInHierarchy||cameraView.targetTexture!=null)return "Real screen camera is not active";
        if(Time.timeScale<=0)return "Game time is paused";
        if(QualitySettings.GetQualityLevel()!=measuredQuality)return "Graphics preset changed";
        if(measuredPipeline!=null&&measuredPipeline.renderScale!=1)return "Native render scale changed";
        return null;
    }
    void WriteReady(string probe,string state,double stableSince=0,double deadline=0)
    {
        if(output==null)return;
        var ready=new ReadyState{utc=DateTime.UtcNow.ToString("o"),buildGuid=Application.buildGUID,phase=result.phase,probe=probe,state=state,frame=Time.frameCount,width=Screen.width,height=Screen.height,quality=QualitySettings.GetQualityLevel(),focused=Application.isFocused,cameraActive=cameraView!=null&&cameraView.enabled&&cameraView.gameObject.activeInHierarchy&&cameraView.targetTexture==null,nativeFramebuffer=Screen.width==1920&&Screen.height==1080,renderScale=measuredPipeline!=null?measuredPipeline.renderScale:1,stableSinceSeconds=stableSince,deadlineSeconds=deadline,finished=result.finished};
        File.WriteAllText(Path.Combine(output,"Ready.json"),JsonUtility.ToJson(ready,true));
    }
    IEnumerator AwaitFocusedFramebuffer(string probe)
    {
        double deadline=Time.realtimeSinceStartupAsDouble+180,stable=-1;string prior=null;int revision=focusRevision;
        result.phase="waiting-focus "+probe;Write();
        while(true)
        {
            double now=Time.realtimeSinceStartupAsDouble;string failure=FramebufferFailure();
            if(revision!=focusRevision){stable=-1;revision=focusRevision;}
            if(failure==null)
            {
                if(stable<0)stable=now;
                if(now-stable>=3){lastReadyFocusRevision=focusRevision;result.phase="ready "+probe;WriteReady(probe,"READY",stable,deadline);yield break;}
            }
            else stable=-1;
            string state=failure??"STABILIZING";
            // Only transitions are written; no per-frame filesystem polling
            // or screen capture contaminates the measured framebuffer loop.
            if(state!=prior){WriteReady(probe,state,stable,deadline);prior=state;}
            Require(now<deadline,"Focus/framebuffer readiness timeout for "+probe+": "+state);
            yield return null;
        }
    }
    void OnApplicationFocus(bool focused)
    {
        if(!focused)focusRevision++;
        if(result.focusEvents.Count<64)result.focusEvents.Add(new FocusEvent{utc=DateTime.UtcNow.ToString("o"),phase=result.phase,seconds=Time.realtimeSinceStartupAsDouble,frame=Time.frameCount,width=Screen.width,height=Screen.height,focused=focused,duringMeasurement=measuring});
        if(!focused&&measuring)InvalidateMeasurement("Native OnApplicationFocus(false)");
    }
    void OnApplicationPause(bool paused)
    {
        if(paused)focusRevision++;
        if(result.focusEvents.Count<64)result.focusEvents.Add(new FocusEvent{utc=DateTime.UtcNow.ToString("o"),phase=result.phase,seconds=Time.realtimeSinceStartupAsDouble,frame=Time.frameCount,width=Screen.width,height=Screen.height,focused=Application.isFocused,paused=paused,duringMeasurement=measuring});
        if(paused&&measuring)InvalidateMeasurement("Native OnApplicationPause(true)");
    }
    void InvalidateMeasurement(string reason)
    {if(measurementInvalidated)return;measurementInvalidated=true;invalidationReason=reason;invalidationTime=Time.realtimeSinceStartupAsDouble;if(active!=null)active.focused=false;}
    void Update()
    {
        // A minimized window may stop EndOfFrame. Normal Update still handles
        // the native invalidation and exits without requiring another focus.
        if(done||!measuring)return;string failure=FramebufferFailure();
        if(!measurementInvalidated&&failure==null)return;
        string reason=measurementInvalidated?invalidationReason+" at "+invalidationTime.ToString("R",System.Globalization.CultureInfo.InvariantCulture):failure;
        QuarantineMeasurement(reason,false);Finish(false,"Measurement aborted without rearming: "+reason);
    }
    void QuarantineMeasurement(string reason,bool throwAfter=true)
    {
        bool wasMeasuring=measuring;measuring=false;driving=false;if(car!=null)car.ClearDriverInput();
        active.focused&=Application.isFocused;active.quarantined=true;active.measurementFailure=reason;active.frames=active.frameMs.Count;active.end=body.position;
        active.pendingIntervalIncomplete=wasMeasuring;active.pendingFrameAbortMs=wasMeasuring?Math.Max(0,(Time.realtimeSinceStartupAsDouble-measurementLastFrameTime)*1000):0;
        active.chunkRevisionAfter=streamer.ChunkRevision;active.emergencySupportAfter=streamer.EmergencySupportCount;
        result.failures.Add(active.name+": invalid measurement; "+reason);result.phase="quarantined "+active.name;
        // All completed intervals remain unfiltered. A frame aborted before
        // EndOfFrame is retained separately as an explicitly incomplete span.
        File.WriteAllText(Path.Combine(output,"Quarantine-"+(result.probes.Count-1).ToString("D2")+".json"),JsonUtility.ToJson(active,true));
        WriteReady(active.name,"QUARANTINED");Write();
        if(throwAfter)throw new InvalidOperationException("Measurement aborted without rearming: "+reason);
    }
    static double SlowestOnePercentMean(List<float> sorted)
    {
        if(sorted.Count==0)throw new InvalidOperationException("No measured frame intervals");
        int count=Math.Max(1,(int)Math.Ceiling(sorted.Count*.01));double sum=0;
        for(int i=sorted.Count-count;i<sorted.Count;i++)sum+=sorted[i];
        return sum/count;
    }
    [Serializable] sealed class WheelRayHit
    {public string colliderId,colliderPath,colliderType;public int triangle,layer;public float distance;public Vector3 point,normal;public bool publicRoad,accessibleDriveway;}
    [Serializable] sealed class WheelRay
    {public string name;public Vector3 origin,direction;public float distance;public List<WheelRayHit> hits=new List<WheelRayHit>();}
    [Serializable] sealed class WheelWitness
    {
        public string utc,wheelId,wheelPath,sourceId,loadingStage;public int frame,wheelIndex,loadedChunks,chunkRevision,emergencySupports;
        public float station,speedKmh,radius,suspensionDistance,forceAppPointDistance;public double seconds;
        public bool loading,enabled,isGrounded;public Vector3 bodyPosition,wheelCentre,wheelPosition,wheelLossyScale,bodyVelocity;public Quaternion bodyRotation,wheelRotation;
        public List<WheelRay> rays=new List<WheelRay>();
    }
    static string HierarchyPath(Transform item)
    {string path=item.name;while(item.parent!=null){item=item.parent;path=item.name+"/"+path;}return path;}
    void CaptureUnsupportedWheel(WheelCollider wheel,int index)
    {
        if(wheelWitnessCount>=32)return;wheelWitnessCount++;
        wheel.GetWorldPose(out var wheelPosition,out var wheelRotation);var centre=wheel.transform.TransformPoint(wheel.center);var up=wheel.transform.up;
        var witness=new WheelWitness{utc=DateTime.UtcNow.ToString("o"),frame=Time.frameCount,seconds=Time.realtimeSinceStartupAsDouble,wheelIndex=index,wheelId=wheel.GetEntityId().ToString(),wheelPath=HierarchyPath(wheel.transform),sourceId=lane?.Road.SourceId,station=progress,speedKmh=car.SpeedKmh,bodyPosition=body.position,bodyRotation=body.rotation,bodyVelocity=body.linearVelocity,wheelCentre=centre,wheelPosition=wheelPosition,wheelRotation=wheelRotation,wheelLossyScale=wheel.transform.lossyScale,radius=wheel.radius,suspensionDistance=wheel.suspensionDistance,forceAppPointDistance=wheel.forceAppPointDistance,enabled=wheel.enabled,isGrounded=wheel.isGrounded,loading=NeonWorldLoading.IsLoading,loadingStage=NeonWorldLoading.Stage,loadedChunks=streamer.LoadedCount,chunkRevision=streamer.ChunkRevision,emergencySupports=streamer.EmergencySupportCount};
        float radius=wheel.radius*Mathf.Max(Mathf.Abs(wheel.transform.lossyScale.x),Mathf.Abs(wheel.transform.lossyScale.z));
        float length=2+radius+wheel.suspensionDistance*Mathf.Abs(wheel.transform.lossyScale.y);
        for(int ray=0;ray<6;ray++)
        {
            Vector3 offset=ray==1?wheel.transform.right*radius:ray==2?-wheel.transform.right*radius:ray==3?wheel.transform.forward*radius:ray==4?-wheel.transform.forward*radius:Vector3.zero;
            Vector3 direction=ray==5?Vector3.down:-up;var row=new WheelRay{name=ray==5?"vertical centre":"suspension envelope "+ray,origin=centre+offset-direction*.5f,direction=direction,distance=length};
            // Diagnostic evidence only. No hit changes GetGroundHit acceptance.
            var hits=Physics.RaycastAll(row.origin,row.direction,row.distance,Physics.AllLayers,QueryTriggerInteraction.Ignore);
            Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach(var hit in hits){var c=hit.collider;var surface=c.GetComponent<NeonExpansionSurface>();row.hits.Add(new WheelRayHit{colliderId=c.GetEntityId().ToString(),colliderPath=HierarchyPath(c.transform),colliderType=c.GetType().Name,triangle=hit.triangleIndex,layer=c.gameObject.layer,distance=hit.distance,point=hit.point,normal=hit.normal,publicRoad=surface!=null&&surface.PublicRoad,accessibleDriveway=surface!=null&&surface.AccessibleDriveway});}
            witness.rays.Add(row);
        }
        active.wheelWitnesses.Add(witness);
    }

    IEnumerator Measure(float seconds)
    {
        BeforeStockQaMeasure();active.isolation=NeonMapWorldQaIsolation.BeginProbe();
        if(!driving)yield return AwaitFocusedFramebuffer(active.name);
        string initialFailure=FramebufferFailure();if(initialFailure!=null||lastReadyFocusRevision!=focusRevision)QuarantineMeasurement(initialFailure??"Focus/pause event after readiness and before measurement");
        measurementInvalidated=false;invalidationReason=null;measuring=true;
        double main=0,render=0,present=0,wheelCpu=0,nextTrafficSample=0,grassCpu=0,grassPlanning=0,grassSampling=0,grassSnapshot=0;pinCpuSum=0;pinCpuCount=0;
        var trafficCapture=profileCpu?typeof(CityWorldTraffic).GetMethod("CaptureCpuFrame",BindingFlags.Public|BindingFlags.Static):null;
        var environmentCapture=profileCpu?typeof(NeonEnvironmentVehicle).GetMethod("CaptureCpuFrame",BindingFlags.Public|BindingFlags.Static):null;
        foreach(var entry in cpuRecorders){entry.sum=entry.max=0;entry.samples=0;entry.events=0;}
        result.phase="measuring "+active.name;WriteReady(active.name,"MEASURING");Write();active.loadedChunks=streamer.LoadedCount;active.chunkRevisionBefore=streamer.ChunkRevision;active.emergencySupportBefore=streamer.EmergencySupportCount;
        active.nativeLawnFarFadeCullConfigured=measuredGrass!=null&&measuredGrass.NativeLawnFarFadeCullEnabled;
        int urbanStartedBefore=NeonMapUrbanGeometryCache.AsyncStarted,urbanCompletedBefore=NeonMapUrbanGeometryCache.AsyncCompleted;
        int urbanCancelledBefore=NeonMapUrbanGeometryCache.AsyncCancelled,urbanEmergencyBefore=NeonMapUrbanGeometryCache.AsyncEmergencyCompletions;
        int urbanGroupsBefore=NeonUrbanSpatialStaticBatching.BatchedGroups,urbanRenderersBefore=NeonUrbanSpatialStaticBatching.BatchedRenderers;
        long urbanVerticesBefore=NeonUrbanSpatialStaticBatching.BatchedVertices;
        long routeRefreshAtStart=NeonWorldMap.RouteRefreshCount;
        double until=Time.realtimeSinceStartupAsDouble+seconds,last=Time.realtimeSinceStartupAsDouble;double cpu=0,gpu=0;int timingCount=0;ulong previousIsolationTimingStamp=0;float previousGpsUpdate=float.NaN;measurementLastFrameTime=last;
        while(Time.realtimeSinceStartupAsDouble<until)
        {
            yield return frame;
            if(NeonWorldMap.LastMinimapDrawFrame==Time.frameCount){active.minimapCpuFrames++;active.minimapCpuTotalMs+=NeonWorldMap.LastMinimapDrawMilliseconds;active.maximumMinimapCpuMs=Math.Max(active.maximumMinimapCpuMs,NeonWorldMap.LastMinimapDrawMilliseconds);active.maximumMinimapTriangleCandidates=Math.Max(active.maximumMinimapTriangleCandidates,NeonWorldMap.LastMinimapIndexedTriangleCandidates);active.maximumMinimapRouteSegments=Math.Max(active.maximumMinimapRouteSegments,NeonWorldMap.LastMinimapRouteSegmentCandidates);active.maximumMinimapRouteJoins=Math.Max(active.maximumMinimapRouteJoins,NeonWorldMap.LastMinimapRouteJoinCandidates);}
            if(NeonWorldMap.LastRouteRefreshFrame==Time.frameCount){active.routeRefreshCpuFrames++;active.routeRefreshCpuTotalMs+=NeonWorldMap.LastRouteRefreshMilliseconds;active.maximumRouteRefreshCpuMs=Math.Max(active.maximumRouteRefreshCpuMs,NeonWorldMap.LastRouteRefreshMilliseconds);}
            double now=Time.realtimeSinceStartupAsDouble;active.frameMs.Add((float)((now-last)*1000));last=now;measurementLastFrameTime=now;active.focused&=Application.isFocused;
            string nativeFailure=FramebufferFailure();if(measurementInvalidated||nativeFailure!=null)QuarantineMeasurement(measurementInvalidated?invalidationReason+" at "+invalidationTime.ToString("R",System.Globalization.CultureInfo.InvariantCulture):nativeFailure);
            SampleIsolation();active.maximumSpeed=Mathf.Max(active.maximumSpeed,car.SpeedKmh);
            if(streamer.LastBuildFrame>=Time.frameCount-1&&streamer.LastBuildMs>active.maximumStreamingSliceMs){active.maximumStreamingSliceMs=streamer.LastBuildMs;active.slowestStreamingStage=streamer.LastBuildStage;}
            FrameTimingManager.CaptureFrameTimings();if(FrameTimingManager.GetLatestTimings(1,timings)>0){cpu+=timings[0].cpuFrameTime;gpu+=timings[0].gpuFrameTime;main+=timings[0].cpuMainThreadFrameTime;render+=timings[0].cpuRenderThreadFrameTime;present+=timings[0].cpuMainThreadPresentWaitTime;timingCount++;AccumulateIsolationTiming(timings[0],ref previousIsolationTimingStamp);}
            if(measuredGrass!=null&&measuredGrass.NativeLawnDrawFrame==Time.frameCount&&measuredGrass.NativeLawnDrawCamera==cameraView)
            {
                active.nativeLawnSubmissionFrames++;
                if(measuredGrass.NativeLawnFarFadeCullReady)active.nativeLawnFarFadeCullReadyFrames++;
                active.nativeLawnSubmittedTrianglesTotal+=measuredGrass.NativeLawnTriangles;
                active.nativeLawnFarSubmittedInstancesTotal+=measuredGrass.NativeLawnFarInstances;
                active.nativeLawnFarBudgetInstancesTotal+=measuredGrass.NativeLawnFarBudgetInstances;
                active.nativeLawnFarFadeCulledInstancesTotal+=measuredGrass.NativeLawnFarFadeCulledInstances;
                active.nativeLawnFarFadeCulledTrianglesTotal+=measuredGrass.NativeLawnFarFadeCulledTriangles;
                active.nativeLawnFarFadeCulledInstancesMaximum=Math.Max(active.nativeLawnFarFadeCulledInstancesMaximum,measuredGrass.NativeLawnFarFadeCulledInstances);
            }
            if(profileCpu)
            {
                foreach(var entry in cpuRecorders)if(entry.recorder.Valid&&entry.recorder.Count>0){var sample=entry.recorder.GetSample(entry.recorder.Count-1);double ms=sample.Value*.000001;entry.sum+=ms;entry.max=Math.Max(entry.max,ms);entry.samples++;entry.events+=sample.Count;}
                if(now>=nextTrafficSample){nextTrafficSample=now+.1;if(trafficCapture!=null)active.trafficCpuSamplesJson.Add(JsonUtility.ToJson(trafficCapture.Invoke(null,null)));if(environmentCapture!=null)active.environmentCpuSamplesJson.Add(JsonUtility.ToJson(environmentCapture.Invoke(null,null)));}
                if(measuredGrass!=null){active.grassCpuFrames++;grassCpu+=measuredGrass.MainThreadMs;grassPlanning+=measuredGrass.PlanningMs;grassSampling+=measuredGrass.SamplingMs;grassSnapshot+=measuredGrass.GeometrySnapshotMs;active.grassCpuMaxMs=Math.Max(active.grassCpuMaxMs,measuredGrass.MainThreadMs);}
            }
            if(active.liveGpsWaypoint&&worldMap!=null)
            {float next=(float)mapNextUpdate.GetValue(worldMap);if(next!=previousGpsUpdate){active.gpsRefreshes++;previousGpsUpdate=next;}if(!worldMap.HasWaypoint||!(bool)mapAvailable.GetValue(worldMap))active.gpsUnavailableFrames++;}
            if(driving){long started=profileCpu?System.Diagnostics.Stopwatch.GetTimestamp():0;for(int wheelIndex=0;wheelIndex<measuredWheels.Length;wheelIndex++){var wheel=measuredWheels[wheelIndex];if(wheel.GetGroundHit(out _))active.supportedWheelSamples++;else{active.unsupportedWheelSamples++;CaptureUnsupportedWheel(wheel,wheelIndex);}}if(profileCpu)wheelCpu+=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;}
        }
        measuring=false;
        active.routeRefreshCountDelta=NeonWorldMap.RouteRefreshCount-routeRefreshAtStart;active.driverCpuMeanMs=active.driverFrames>0?active.driverCpuTotalMs/active.driverFrames:0;active.minimapCpuMeanMs=active.minimapCpuFrames>0?active.minimapCpuTotalMs/active.minimapCpuFrames:0;active.routeRefreshCpuMeanMs=active.routeRefreshCpuFrames>0?active.routeRefreshCpuTotalMs/active.routeRefreshCpuFrames:0;
        active.chunkRevisionAfter=streamer.ChunkRevision;active.emergencySupportAfter=streamer.EmergencySupportCount;
        active.frames=active.frameMs.Count;var sorted=new List<float>(active.frameMs);sorted.Sort();double sum=0;foreach(float value in sorted)sum+=value;active.seconds=sum/1000;active.meanMs=sum/Math.Max(1,sorted.Count);active.fps=1000/active.meanMs;active.p99Ms=sorted[Math.Min(sorted.Count-1,(int)(sorted.Count*.99))];active.maxMs=sorted[sorted.Count-1];active.onePercentLowFrames=Math.Max(1,(int)Math.Ceiling(sorted.Count*.01));active.onePercentMeanMs=SlowestOnePercentMean(sorted);active.onePercentLow=1000/active.onePercentMeanMs;active.cpuMs=timingCount>0?cpu/timingCount:0;active.gpuMs=timingCount>0?gpu/timingCount:0;active.allocatedBytes=UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();active.graphicsBytes=UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver();active.drawCalls=drawCalls.Valid?drawCalls.LastValue:-1;active.triangles=triangles.Valid?triangles.LastValue:-1;active.rendered=cameraView.enabled&&cameraView.targetTexture==null;
        active.urbanFarBatchingEnabled=NeonUrbanSpatialStaticBatching.Enabled;active.diagnosticSynchronousPrefabs=NeonMapUrbanGeometryCache.DiagnosticSynchronousPrefabs;
        active.urbanAsyncStartedDelta=NeonMapUrbanGeometryCache.AsyncStarted-urbanStartedBefore;active.urbanAsyncCompletedDelta=NeonMapUrbanGeometryCache.AsyncCompleted-urbanCompletedBefore;
        active.urbanAsyncCancelledDelta=NeonMapUrbanGeometryCache.AsyncCancelled-urbanCancelledBefore;active.urbanAsyncEmergencyCompletionsDelta=NeonMapUrbanGeometryCache.AsyncEmergencyCompletions-urbanEmergencyBefore;active.urbanAsyncPendingAtEnd=NeonMapUrbanGeometryCache.AsyncPending;
        active.urbanFarBatchGroupDelta=NeonUrbanSpatialStaticBatching.BatchedGroups-urbanGroupsBefore;active.urbanFarBatchRendererDelta=NeonUrbanSpatialStaticBatching.BatchedRenderers-urbanRenderersBefore;active.urbanFarBatchVerticesDelta=NeonUrbanSpatialStaticBatching.BatchedVertices-urbanVerticesBefore;
        active.urbanFarBatchGroupsTotal=NeonUrbanSpatialStaticBatching.BatchedGroups;active.urbanFarBatchRenderersTotal=NeonUrbanSpatialStaticBatching.BatchedRenderers;active.urbanFarBatchVerticesTotal=NeonUrbanSpatialStaticBatching.BatchedVertices;
        active.lifetimeUrbanMaximumSyncInstantiateMs=NeonMapUrbanGeometryCache.MaximumInstantiateMilliseconds;active.lifetimeUrbanMaximumAsyncStartMs=NeonMapUrbanGeometryCache.MaximumAsyncStartMilliseconds;
        active.lifetimeUrbanMaximumAsyncPublishMs=NeonMapUrbanGeometryCache.MaximumAsyncPublishMilliseconds;active.lifetimeUrbanMaximumAsyncLatencyMs=NeonMapUrbanGeometryCache.MaximumAsyncLatencyMilliseconds;
        active.lifetimeUrbanMaximumFarCombineMs=NeonUrbanSpatialStaticBatching.MaximumAtomicCombineMilliseconds;active.nativeAsyncIntegrationTargetMs=AsyncInstantiateOperation.GetIntegrationTimeMS();
        active.lifetimeMaximumReconciliationMeshCommitMs=NeonExactRoadWorld.MaximumReconciliationMeshCommitMilliseconds;
        active.lifetimeMaximumReconciliationColliderCommitMs=NeonExactRoadWorld.MaximumReconciliationColliderCommitMilliseconds;
        active.mainThreadMs=timingCount>0?main/timingCount:0;active.renderThreadMs=timingCount>0?render/timingCount:0;active.presentWaitMs=timingCount>0?present/timingCount:0;active.wheelProbeCpuMs=wheelCpu/Math.Max(1,active.frames);active.cameraPinCpuMs=pinCpuCount>0?pinCpuSum/pinCpuCount:0;
        active.grassCpuMeanMs=active.grassCpuFrames>0?grassCpu/active.grassCpuFrames:0;active.grassPlanningMeanMs=active.grassCpuFrames>0?grassPlanning/active.grassCpuFrames:0;active.grassSamplingMeanMs=active.grassCpuFrames>0?grassSampling/active.grassCpuFrames:0;active.grassSnapshotMeanMs=active.grassCpuFrames>0?grassSnapshot/active.grassCpuFrames:0;
        foreach(var entry in cpuRecorders)active.cpuMarkers.Add(new CpuMarker{name=entry.name,category=entry.category,unit="milliseconds; per-frame recorder sample, nested markers can overlap",samples=entry.samples,meanMs=entry.samples>0?entry.sum/entry.samples:0,maxMs=entry.max,eventCount=entry.events});
        AfterStockQaMeasure();
    }
    void StartCpuRecorders()
    {
        var handles=new List<ProfilerRecorderHandle>();ProfilerRecorderHandle.GetAvailable(handles);
        foreach(var handle in handles)
        {
            var description=ProfilerRecorderHandle.GetDescription(handle);string unit=description.UnitType.ToString();
            if(unit.IndexOf("Nanosecond",StringComparison.OrdinalIgnoreCase)<0)continue;
            string name=description.Name,category=description.Category.Name;result.availableTimeMarkers.Add(new CpuMarker{name=name,category=category,unit=unit});
            string key=name.ToLowerInvariant();bool selected=false;foreach(string match in new[]{"physics","behaviour","playerloop","renderloop","gui","scriptrun","gfx","wait","skin","particle","camera","main thread","animation","director"})if(key.Contains(match)){selected=true;break;}
            if(!selected||cpuRecorders.Count>=96)continue;
            try{var recorder=new ProfilerRecorder(handle,1,ProfilerRecorderOptions.StartImmediately|ProfilerRecorderOptions.WrapAroundWhenCapacityReached|ProfilerRecorderOptions.SumAllSamplesInFrame|ProfilerRecorderOptions.CollectOnlyOnCurrentThread);if(recorder.Valid)cpuRecorders.Add(new CpuRecorder{name=name,category=category,recorder=recorder});else recorder.Dispose();}catch(Exception error){Debug.LogWarning("Optional CPU recorder unavailable: "+name+" / "+error.Message);}
        }
        result.method+=" CPU diagnostic subset: native recorder availability is listed; missing markers are not assumed zero. Timing markers overlap and must not be summed. No full-suite acceptance is granted.";
        Write();
    }
    void LateUpdate()
    {
        if(done||car==null||body==null)return;
        if(driving&&lane!=null)
        {
            long driverTick=System.Diagnostics.Stopwatch.GetTimestamp();float length=(float)DriveLength;
            progress=ProjectDriveStation(body.position,progress);var onLane=DrivePoint(progress);active.maxLaneError=Mathf.Max(active.maxLaneError,Vector2.Distance(new Vector2(onLane.x,onLane.z),new Vector2(body.position.x,body.position.z)));
            // Ackermann's L/tan(delta) is rear-axle geometry. Keep progress,
            // lane-error acceptance and all safety/stop rules at the body;
            // only the pure-pursuit reference and its projection use the axle.
            var steeringOrigin=body.position+body.rotation*driverRearAxleBodyOffset;
            float steeringStation=ProjectDriveStation(steeringOrigin,progress);
            var target=DrivePoint(Mathf.Min(length,steeringStation+Mathf.Clamp(car.SpeedKmh*.18f,3,25)))-steeringOrigin;target.y=0;float heading=Vector3.SignedAngle(body.rotation*Vector3.forward,target,Vector3.up)*Mathf.Deg2Rad;float angle=Mathf.Atan2(2*car.Wheelbase*Mathf.Sin(heading),target.magnitude)*Mathf.Rad2Deg;float curve=PreviewDriveSpeed(length);
            if(Mathf.Abs(angle)>8)curve=Mathf.Min(curve,38);if(Mathf.Abs(angle)>16)curve=Mathf.Min(curve,25);
            if(Time.unscaledTime>=nextSafety)UpdateDriverSafety(curve);float desired=Mathf.Min(curve,safetyKmh);
            bool brake=car.SpeedKmh>desired+1.5f||desired<1||progress>length-20;float demand=!brake&&car.SpeedKmh<desired-.8f?Mathf.Clamp01((desired-car.SpeedKmh)*.25f):0;
            throttle?.SetValue(car,demand);float steer=car.SteeringInputForAngle(angle);steering?.SetValue(car,steer);braking?.SetValue(car,brake);DriverTrace(curve,desired,steer,brake,demand);
            double driverMs=(System.Diagnostics.Stopwatch.GetTimestamp()-driverTick)*1000.0/System.Diagnostics.Stopwatch.Frequency;active.driverFrames++;active.driverCpuTotalMs+=driverMs;active.maximumDriverCpuMs=Math.Max(active.maximumDriverCpuMs,driverMs);
        }PinCamera();
    }
    float PreviewDriveSpeed(float length)=>PreviewAt(length,progress);
    void PrepareDrivePath(){drivePoints=new Vector3[lane.Points.Count];driveStations=new double[drivePoints.Length];for(int i=0;i<drivePoints.Length;i++){drivePoints[i]=lane.Points[i];if(i>0)driveStations[i]=driveStations[i-1]+Vector3.Distance(drivePoints[i-1],drivePoints[i]);}DumpPreparedDrivePath();}
    Vector3 DrivePoint(double station)
    {
        if(station<=0)return drivePoints[0];if(station>=DriveLength)return drivePoints[drivePoints.Length-1];int index=Array.BinarySearch(driveStations,station);if(index>=0)return drivePoints[index];index=~index;return Vector3.Lerp(drivePoints[index-1],drivePoints[index],(float)((station-driveStations[index-1])/(driveStations[index]-driveStations[index-1])));
    }
    [Serializable] sealed class DriverSample
    {
        public double elapsed;public float station,speedKmh,curveLimitKmh,desiredKmh,obstacleDistance,stopLineDistance,throttle,steering;
        public bool brake,junctionYield,sensorSaturated;public string blockerId,reason;public Vector3 position;
    }
    [Serializable] sealed class DumpPoint {public Vector3 world;public int xBits,yBits,zBits;public double station;}
    [Serializable] sealed class DumpStation {public double station;public Vector3 world;public bool straight;public float radius,curvatureSpeedKmh,previewSpeedKmh;}
    [Serializable] sealed class DrivePathDump
    {
        public int format=1;public string name,utc,buildGuid,sourceRevision,networkGeometrySha256,mapSha256,sourceKind;
        public string scope="Exact copied QA input route; all original float bits retained. Analysis stations do not replace or smooth geometry. This export does not certify driving or grant junction priority.";
        public double length;public float requestedKmh;public List<DumpPoint> points=new List<DumpPoint>();public List<DumpStation> samples=new List<DumpStation>();
    }
    CityWorldTraffic traffic;
    readonly RaycastHit[] driverHits=new RaycastHit[96];
    readonly Dictionary<Collider,int> driverBlockerIds=new Dictionary<Collider,int>();
    Vector3 driverLocalCenter,driverHalf,driverRearAxleBodyOffset;float driverFront;
    string drivePlanName,drivePathDumpPath,driverBlocker,driverReason;
    float nextSafety,nextDriverTrace,safetyKmh,obstacleDistance=-1,stopLineDistance=-1;
    double driverStarted,previousDriverTime;bool junctionYield,sensorSaturated;
    void BeginDriverTelemetry()
    {
        if(traffic==null)traffic=FindAnyObjectByType<CityWorldTraffic>();Require(traffic!=null,"Genuine public-traffic owner required for physical QA");
        Require(car.wheels!=null&&car.wheels.Length==4,"Actual four-wheel steering geometry required");
        Vector3 rearCentres=Vector3.zero;int rearCount=0;
        foreach(var wheel in car.wheels)
        {
            Require(wheel!=null&&wheel.collider!=null&&wheel.collider.enabled&&wheel.collider.attachedRigidbody==body,"Actual enabled ego WheelCollider required");
            if(wheel.steering)continue;
            rearCentres+=wheel.collider.transform.TransformPoint(wheel.collider.center);rearCount++;
        }
        Require(rearCount==2,"Exactly two actual non-steering rear wheels required");
        // Capture metres in the body-oriented frame from actual collider
        // centres, including hierarchy scale. Steering then uses the current
        // Rigidbody pose rather than mixing interpolated wheel transforms.
        driverRearAxleBodyOffset=Quaternion.Inverse(body.transform.rotation)*(rearCentres/rearCount-body.transform.position);
        active.steeringReference="Actual non-steering WheelCollider midpoint; current Rigidbody position/rotation";
        active.rearAxleWheelCount=rearCount;active.rearAxleBodyOffset=driverRearAxleBodyOffset;
        bool found=false;Bounds local=default;
        foreach(var collider in car.GetComponentsInChildren<Collider>())
        {
            if(!collider.enabled||collider.isTrigger||collider is WheelCollider||collider.attachedRigidbody!=body)continue;
            // Bounds are conservative sensor dimensions, never collider or
            // road-geometry acceptance. Physical vehicle colliders stay intact.
            var b=collider.bounds;for(int i=0;i<8;i++){Vector3 w;if(collider is BoxCollider box)w=box.transform.TransformPoint(box.center+Vector3.Scale(box.size*.5f,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));else w=new Vector3((i&1)==0?b.min.x:b.max.x,(i&2)==0?b.min.y:b.max.y,(i&4)==0?b.min.z:b.max.z);var p=body.transform.InverseTransformPoint(w);if(!found){local=new Bounds(p,Vector3.zero);found=true;}else local.Encapsulate(p);}
        }
        Require(found,"Actual ego body collider envelope missing");
        driverLocalCenter=new Vector3(local.center.x,Mathf.Clamp(local.center.y,.05f,.35f),local.center.z);
        driverHalf=new Vector3(Mathf.Max(.4f,local.extents.x)+.08f,.32f,Mathf.Max(1,local.extents.z)+.08f);driverFront=local.max.z;
        driverStarted=previousDriverTime=Time.realtimeSinceStartupAsDouble;nextSafety=nextDriverTrace=0;driverBlockerIds.Clear();safetyKmh=requestedSpeed;
        active.drivePathDump=drivePathDumpPath;active.actualTrafficOwner=true;active.sensorHalfExtents=driverHalf;
    }
    string DriverBlockerId(Collider collider)
    {
        if(collider==null)return null;if(!driverBlockerIds.TryGetValue(collider,out int id)){id=driverBlockerIds.Count+1;driverBlockerIds.Add(collider,id);}
        var actor=collider.attachedRigidbody;var npc=actor!=null?actor.GetComponent<CityWorldTrafficDriver>():null;
        return "body-"+id+":"+(npc!=null&&npc.Route!=null?npc.Route.Id:actor!=null?actor.name:collider.name);
    }
    bool SupportingFace(RaycastHit hit,float station)
    {
        var c=hit.collider;if(c.attachedRigidbody!=null||hit.normal.y<.65f)return false;
        var tag=c.GetComponent<NeonExpansionSurface>();
        bool known=tag!=null&&(tag.PublicRoad||tag.AccessibleDriveway)||c.name.StartsWith(NeonExactMapTerrain.TerrainName,StringComparison.Ordinal)||c.name==NeonExactRoadWorld.PavementName;
        return known&&hit.point.y<=DrivePoint(Math.Min(DriveLength,station)).y+.25f;
    }
    void ScanDriverVolume(Vector3 centre,Quaternion rotation,Vector3 direction,float range,float offset,ref float nearest,ref Collider blocker)
    {
        if(range<=.001f)return;int count=Physics.BoxCastNonAlloc(centre,driverHalf,direction,driverHits,rotation,range,Physics.AllLayers,QueryTriggerInteraction.Ignore);
        if(count>=driverHits.Length){sensorSaturated=true;nearest=0;return;}
        for(int i=0;i<count;i++)
        {
            var hit=driverHits[i];var c=hit.collider;if(c==null||c.attachedRigidbody==body||c.transform.IsChildOf(car.transform)||SupportingFace(hit,progress+offset+hit.distance))continue;
            float distance=offset+hit.distance;if(distance<nearest){nearest=distance;blocker=c;}
        }
    }
    static float SafeStopKmh(float availableTravel,float reactionDistance,float standGap)
    {return Mathf.Sqrt(2*4*Mathf.Max(0,availableTravel-reactionDistance-standGap))*3.6f;}
    void UpdateDriverSafety(float curveLimit)
    {
        float speed=car.SpeedKmh/3.6f;var forward=body.rotation*Vector3.forward;var ahead=DrivePoint(Math.Min(DriveLength,progress+Mathf.Clamp(15+2*speed,15,70)));
        traffic.ObservePlayerJunction(body.position,forward,speed,ahead);
        junctionYield=traffic.QueryPlayerJunction(body.position,forward,speed,ahead,out float stopDistance,out string holder,out string rule);
        float limit=curveLimit;stopLineDistance=junctionYield?stopDistance:-1;driverReason=null;driverBlocker=null;
        if(junctionYield){if(float.IsNaN(stopDistance)||float.IsInfinity(stopDistance)){active.invalidJunctionOutputs++;limit=0;driverReason="invalid junction stop distance: mandatory safe stop";}else{limit=Mathf.Min(limit,SafeStopKmh(stopDistance,0,driverFront+2));driverReason="junction: "+rule;}driverBlocker=holder;}
        sensorSaturated=false;float nearest=float.PositiveInfinity;Collider collider=null;
        float range=Mathf.Clamp(speed*speed/8+speed*.55f+6,18,230);
        // The real immediate envelope remains checked. A long tangential cast
        // at an R5 corner would hit the outer kerb outside the future route.
        ScanDriverVolume(body.position+body.rotation*driverLocalCenter,body.rotation,forward,.5f,0,ref nearest,ref collider);
        // Follow the actual 3D route for the complete braking horizon. Tight
        // curves use short chords; no unbounded tangent or corner-cutting ray.
        for(float s=0;s<range;)
        {
            float step=SensorPathStep(RadiusAt(progress+s)),next=Mathf.Min(range,s+step);
            var p=DrivePoint(Math.Min(DriveLength,progress+s));var q=DrivePoint(Math.Min(DriveLength,progress+next));var d=q-p;float length=d.magnitude;if(length<.001f)break;
            var rotation=Quaternion.LookRotation(d/length,Vector3.up);float bodyLift=body.position.y-DrivePoint(progress).y;
            ScanDriverVolume(p+Vector3.up*bodyLift+rotation*driverLocalCenter,rotation,d/length,length,s,ref nearest,ref collider);
            s=next;
        }
        obstacleDistance=float.IsPositiveInfinity(nearest)?-1:nearest;
        if(!float.IsPositiveInfinity(nearest))
        {
            float obstacleLimit=SafeStopKmh(nearest,speed*.45f,2.5f);
            if(obstacleLimit<limit){limit=obstacleLimit;driverBlocker=DriverBlockerId(collider);driverReason=sensorSaturated?"sensor saturated: mandatory safe stop":"actual Physics obstacle";}
            active.obstacleBrakeSamples++;
        }
        if(junctionYield)active.junctionYieldSamples++;if(sensorSaturated)active.sensorSaturations++;
        safetyKmh=Mathf.Max(0,limit);nextSafety=Time.unscaledTime+.1f;
    }
    static float SensorPathStep(float radius)=>radius<30?.75f:3;
    float ProjectDriveStation(Vector3 point,float prior)
    {
        double lo=Math.Max(0,prior-10),hi=Math.Min(DriveLength,prior+40);int first=Array.BinarySearch(driveStations,lo);if(first<0)first=Math.Max(0,~first-1);
        float best=float.PositiveInfinity,station=prior;
        for(int i=first;i+1<drivePoints.Length&&driveStations[i]<=hi;i++)
        {
            var a=drivePoints[i];var d=drivePoints[i+1]-a;float planar=d.x*d.x+d.z*d.z;if(planar<1e-10f)continue;
            float t=Mathf.Clamp01(((point.x-a.x)*d.x+(point.z-a.z)*d.z)/planar);double s=driveStations[i]+(driveStations[i+1]-driveStations[i])*t;if(s<lo||s>hi)continue;
            var p=a+d*t;if(Mathf.Abs(p.y-point.y)>2.5f)continue;float distance=(new Vector2(p.x-point.x,p.z-point.z)).sqrMagnitude;
            if(distance<best){best=distance;station=(float)s;}
        }
        return station;
    }
    float RadiusAt(float station)
    {
        var a=DrivePoint(station)-DrivePoint(Math.Max(0,station-1));var b=DrivePoint(Math.Min(DriveLength,station+1))-DrivePoint(station);a.y=b.y=0;
        float area=Mathf.Abs(a.x*b.z-a.z*b.x);return area<.00001f?float.PositiveInfinity:a.magnitude*b.magnitude*(a+b).magnitude/(2*area);
    }
    float PreviewAt(float length,float at)
    {
        float limit=requestedSpeed/3.6f;for(float station=Mathf.Max(1,at);station<Mathf.Min(length-1,at+100);station+=2)
        {float radius=RadiusAt(station);if(float.IsPositiveInfinity(radius))continue;limit=Mathf.Min(limit,Mathf.Sqrt(3.4f*radius+8*Mathf.Max(0,station-at-3)));}return limit*3.6f;
    }
    void DumpPreparedDrivePath()
    {
        if(output==null)return;var header=Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);
        var dump=new DrivePathDump{name=drivePlanName,utc=DateTime.UtcNow.ToString("o"),buildGuid=Application.buildGUID,length=DriveLength,requestedKmh=requestedSpeed,sourceKind=drivePlanName=="GPS-Streaming"?"exact GPS.WorldPoints":"exact selected network Lane.Points",sourceRevision=header!=null?header.sourceRevision:null,networkGeometrySha256=header!=null?header.networkGeometrySha256:null,mapSha256=header!=null?header.mapSha256:null};
        for(int i=0;i<drivePoints.Length;i++){var p=drivePoints[i];dump.points.Add(new DumpPoint{world=p,xBits=BitConverter.SingleToInt32Bits(p.x),yBits=BitConverter.SingleToInt32Bits(p.y),zBits=BitConverter.SingleToInt32Bits(p.z),station=driveStations[i]});}
        for(float s=0;s<=DriveLength;s+=1){float radius=RadiusAt(s);bool straight=float.IsPositiveInfinity(radius);dump.samples.Add(new DumpStation{station=s,world=DrivePoint(s),straight=straight,radius=straight?0:radius,curvatureSpeedKmh=straight?requestedSpeed:Mathf.Sqrt(3.4f*radius)*3.6f,previewSpeedKmh=PreviewAt((float)DriveLength,s)});}
        drivePathDumpPath=Path.Combine(output,"DrivePath-"+drivePlanName+".json");File.WriteAllText(drivePathDumpPath,JsonUtility.ToJson(dump,true));
    }
    void DriverTrace(float curve,float desired,float steer,bool brake,float demand)
    {
        double now=Time.realtimeSinceStartupAsDouble,dt=Math.Max(0,now-previousDriverTime);previousDriverTime=now;
        if(obstacleDistance>=0&&safetyKmh<curve)active.obstacleLimitedSeconds+=dt;if(junctionYield)active.junctionYieldSeconds+=dt;
        if(desired<1&&car.SpeedKmh<2)active.stoppedWaitSeconds+=dt;
        if(Time.unscaledTime<nextDriverTrace)return;nextDriverTrace=Time.unscaledTime+.1f;
        active.driverSamples.Add(new DriverSample{elapsed=now-driverStarted,station=progress,position=body.position,speedKmh=car.SpeedKmh,curveLimitKmh=curve,desiredKmh=desired,obstacleDistance=obstacleDistance,stopLineDistance=stopLineDistance,junctionYield=junctionYield,sensorSaturated=sensorSaturated,blockerId=driverBlocker,reason=driverReason,throttle=demand,steering=steer,brake=brake});
    }

    void PinCamera(){if(realBuildingCamera){PinRealBuildingCamera();return;}long started=profileCpu?System.Diagnostics.Stopwatch.GetTimestamp():0;if(cameraView!=null&&car!=null){var position=body!=null&&body.isKinematic?body.position:car.transform.position;var forward=body!=null&&body.isKinematic?body.rotation*Vector3.forward:car.transform.forward;cameraView.transform.SetPositionAndRotation(position-forward*7+Vector3.up*2.6f,Quaternion.LookRotation(forward*12-Vector3.up*1.5f));cameraView.fieldOfView=62;}if(profileCpu){pinCpuSum+=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;pinCpuCount++;}}
    IEnumerator Photo(){yield return frame;BeforeStockQaPhoto();active.photoControllerActive=car.enabled;active.photoKinematic=body.isKinematic;active.photoWaypoint=worldMap!=null&&worldMap.HasWaypoint;active.photoFrame=Time.frameCount;active.screenshot=Path.Combine(output,active.name+".png");ScreenCapture.CaptureScreenshot(active.screenshot);yield return frame;AfterStockQaPhoto();}
    static void Require(bool value,string reason){if(!value)throw new InvalidOperationException(reason);}
    void Write(){if(output!=null)File.WriteAllText(Path.Combine(output,"MapWorld-Windows-QA.json"),JsonUtility.ToJson(result,true));}
    void Finish(bool pass,string reason){if(done)return;done=true;measuring=false;driving=false;result.finished=true;result.passed=pass;result.reason=reason;FinalizeQaKind();FinishIsolation();drawCalls.Dispose();triangles.Dispose();foreach(var entry in cpuRecorders)entry.recorder.Dispose();WriteReady(active?.name,pass?"FINISHED":"FAILED");Write();Debug.Log("MAP WORLD WINDOWS QA "+(pass?"COMPLETE ":"FAIL ")+reason);Application.Quit(pass?0:1);}
    readonly bool adaptiveUltraRun = Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-ultra-60") >= 0;
}
