using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Proposed diagnostic source only. It never installs PerformanceQa, selects a
// vehicle, moves a camera/body, changes a source root, or grants acceptance.
public static class NeonMapWorldQaIsolation
{
    public const string Flag="-neon-map-world-isolate";
    public const string CapabilityFlag="-neon-map-world-isolation-capability";
    public static bool CapabilityRequested=>Array.IndexOf(Environment.GetCommandLineArgs(),CapabilityFlag)>=0;
    public enum Path { Forest, Nature, Meadow, City, ParcelPlants }
    static readonly string[] covered={"NeonForestRenderer","NeonNaturePresentation","NeonInstancedGrass","NeonCityVegetation","NeonMapParcelFrontage plants only"};
    [Serializable] public sealed class PathTrace
    {
        public string path;public int frames,ownersMaximum,sourceGroupsMaximum,missingCallbacks,duplicateCallbacks,suppressionMismatches;
        public long draws,instances,triangles,civilDraws,civilTriangles;
        public bool zeroOwnersInEveryFrame=true;
    }
    [Serializable] public sealed class ProbeTrace
    {
        public string mode,ownerToken,cameraId;public int frames,provenFrames,settingsMismatches,buildingRendererMaximum;
        public bool diagnosticOnly=true,isolationProven;public List<PathTrace> paths=new List<PathTrace>();
        [NonSerialized] internal readonly int[] currentOwners=new int[5];
        [NonSerialized] internal Camera expectedCamera;
    }
    [Serializable] public sealed class RunState
    {
        public int schema=1,registeredOwners,buildingRenderers;public string mode,ownerToken,buildGuid,cameraId,sourceRevision;
        public bool requested,applied,restored,diagnosticOnly=true,acceptanceEligible=false,promotionEligible=false;
        public string scope="Render-path upper bound only. Five legacy vegetation paths; native plant-bank rendering, embedded prefab vegetation, terrain/roads/physics/navigation/root generation remain active. Buildings covers published native mixed-architecture Renderer components only. Shadow mode changes URP real-time shadow distance only; baked/contact/projected shadows are excluded.";
        public string[] coveredPaths;
    }
    sealed class Owner
    {
        public MonoBehaviour owner;public Path path;public Camera camera;public int frame=-1,calls,groups;
        public bool eligible,suppressed;public long draws,instances,triangles,civilDraws,civilTriangles;
    }
    static readonly Dictionary<MonoBehaviour,Owner> owners=new Dictionary<MonoBehaviour,Owner>();
    static readonly Dictionary<Renderer,bool> buildings=new Dictionary<Renderer,bool>();
    static MonoBehaviour controller;static Camera gameplayCamera;static UniversalRenderPipelineAsset pipeline;
    static float oldShadowDistance;static bool applied;static string mode,token;
    public static bool Requested {get;private set;}
    public static bool Active=>applied&&controller!=null;
    [Serializable] sealed class Capability
    {
        public int schema=1;public string kind="map-world-three-probe-isolation",buildGuid,sourceRevision,assemblySha256,executableSha256;
        public bool nativePlayerProbe=true,benchmarkExecuted=false,diagnosticOnly=true,acceptanceEligible=false,promotionEligible=false;
        public string[] modes={"control","legacy-vegetation","urban-buildings","urp-realtime-shadows"};
        public string[] probes={"Innenstadt","Innenstadt-Fahrt","Innenstadt-Streamingfahrt"};
        public int[] minimumSeconds={15,16,60};public string[] paths=covered;
    }
    static string FileHash(string path)
    {using(var stream=System.IO.File.OpenRead(path))using(var hash=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void CapabilityProbe()
    {
        if(Application.isEditor||!CapabilityRequested)return;
        try
        {
            var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,CapabilityFlag);
            if(Application.platform!=RuntimePlatform.WindowsPlayer||at+1>=args.Length||!System.IO.Path.IsPathRooted(args[at+1])||!NeonSaveSystem.IsDiagnosticRun)throw new InvalidOperationException("Explicit protected native Windows capability probe required");
            var nav=Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);if(nav==null)throw new InvalidOperationException("Built navigation/source identity absent");
            string folder=System.IO.Path.GetFullPath(args[at+1]),path=System.IO.Path.Combine(folder,"MapWorld-Isolation-Capability.json");if(System.IO.File.Exists(path))throw new InvalidOperationException("Fresh capability output required");
            string exe;using(var process=System.Diagnostics.Process.GetCurrentProcess())exe=process.MainModule.FileName;
            var value=new Capability{buildGuid=Application.buildGUID,sourceRevision=nav.sourceRevision,assemblySha256=FileHash(System.IO.Path.Combine(Application.dataPath,"Managed/Assembly-CSharp.dll")),executableSha256=FileHash(exe)};
            System.IO.Directory.CreateDirectory(folder);System.IO.File.WriteAllText(path,JsonUtility.ToJson(value,true));Application.Quit(0);
        }
        catch(Exception error){Debug.LogError("ISOLATION CAPABILITY FAILED "+error);Application.Quit(2);}
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        owners.Clear();buildings.Clear();controller=null;gameplayCamera=null;pipeline=null;applied=false;mode=token=null;
        Requested=Array.IndexOf(Environment.GetCommandLineArgs(),Flag)>=0;
    }
    public static void Register(Path path,MonoBehaviour owner)
    {
        if(!Requested||owner==null)return;
        if(owners.TryGetValue(owner,out var previous)&&previous.path!=path)throw new InvalidOperationException("Isolation owner path changed");
        if(!owners.ContainsKey(owner))owners.Add(owner,new Owner{owner=owner,path=path});
    }
    public static void Unregister(MonoBehaviour owner){if(owner!=null)owners.Remove(owner);}
    public static void Bind(MonoBehaviour owner,Camera camera,UniversalRenderPipelineAsset asset,IEnumerable<GameObject> loadedChunks)
    {
        if(!Requested)return;
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,Flag),count=0;foreach(string value in args)if(value==Flag)count++;
        if(count!=1||at+1>=args.Length)throw new InvalidOperationException("One explicit MapWorld isolation mode required");
        string requested=args[at+1];if(requested!="control"&&requested!="legacy-vegetation"&&requested!="urban-buildings"&&requested!="urp-realtime-shadows")throw new InvalidOperationException("Unknown MapWorld isolation mode");
        foreach(string incompatible in new[]{"-neon-performance-qa","-neon-city-isolate","-neon-forest-qa","-neon-map-world-baseline","-neon-map-world-profile-cpu","-neon-real-building-qa","-neon-map-green-qa","-neon-map-presentation-qa","-neon-parcel-frontage-baseline","-neon-map-greenery-off","-neon-facade-baseline","-neon-urban-far-batching","-neon-urban-far-batching-off","-neon-urban-sync-prefabs","-neon-urban-live-geometry","-neon-native-lawn-far-fade-cull-on","-neon-native-lawn-far-fade-cull-off"})
            if(Array.IndexOf(args,incompatible)>=0)throw new InvalidOperationException("Simultaneous isolation/diagnostic controller forbidden: "+incompatible);
        if(Active||owner==null||camera==null||asset==null||!NeonSaveSystem.IsDiagnosticRun||!NeonCityQaPlayerPrefs.Isolated)throw new InvalidOperationException("Protected single-owner stock MapWorld isolation required");
        controller=owner;gameplayCamera=camera;pipeline=asset;oldShadowDistance=asset.shadowDistance;mode=requested;token=Guid.NewGuid().ToString("N");applied=true;
        // This one-time census is outside all measured intervals. Later owners
        // enter/leave through their actual subscription lifetime hooks.
        Census<NeonForestRenderer>(Path.Forest);Census<NeonNaturePresentation>(Path.Nature);Census<NeonInstancedGrass>(Path.Meadow);Census<NeonCityVegetation>(Path.City);Census<NeonMapParcelFrontage>(Path.ParcelPlants);
        foreach(var chunk in loadedChunks)RegisterLoadedChunk(chunk);
        RenderPipelineManager.beginCameraRendering+=BeforeCamera;
        BeforeCamera(default(ScriptableRenderContext),camera);
    }
    static void Census<T>(Path path) where T:MonoBehaviour
    {
        foreach(var owner in UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(owner.isActiveAndEnabled&&(!owners.TryGetValue(owner,out var actual)||actual.path!=path))throw new InvalidOperationException("Isolation renderer lifetime hook missing: "+typeof(T).Name);
    }
    public static void RegisterLoadedChunk(GameObject chunk)
    {
        if(!Active||chunk==null)return;
        foreach(var transform in chunk.GetComponentsInChildren<Transform>(true))
        {
            if(!transform.name.StartsWith("Map-native mixed district architecture ",StringComparison.Ordinal))continue;
            foreach(var renderer in transform.GetComponentsInChildren<Renderer>(true))
                if(!buildings.ContainsKey(renderer))buildings.Add(renderer,renderer.forceRenderingOff);
        }
    }
    static void BeforeCamera(ScriptableRenderContext context,Camera camera)
    {
        if(!Active||camera!=gameplayCamera)return;
        if(mode=="urban-buildings")foreach(var item in buildings)if(item.Key!=null)item.Key.forceRenderingOff=true;
        if(mode=="urp-realtime-shadows"&&pipeline!=null)pipeline.shadowDistance=0;
    }
    public static bool BeginDraw(Path path,MonoBehaviour owner,Camera camera,bool eligible,int sourceGroups)
    {
        if(!Active||camera!=gameplayCamera)return false;
        if(!owners.TryGetValue(owner,out var value)||value.path!=path)throw new InvalidOperationException("Unregistered diagnostic submission owner");
        int frame=Time.frameCount;
        if(value.frame!=frame){value.frame=frame;value.calls=0;value.draws=value.instances=value.triangles=value.civilDraws=value.civilTriangles=0;}
        value.calls++;value.camera=camera;value.eligible=eligible;value.groups=sourceGroups;value.suppressed=eligible&&mode=="legacy-vegetation";
        return value.suppressed;
    }
    public static void Submit(MonoBehaviour owner,Camera camera,Mesh mesh,int submesh,int count,bool civil=false)
    {
        if(!Active||camera!=gameplayCamera)return;
        if(!owners.TryGetValue(owner,out var value)||value.frame!=Time.frameCount||value.camera!=camera)throw new InvalidOperationException("Submission without matching fresh diagnostic callback");
        long triangles=mesh!=null?(long)mesh.GetIndexCount(submesh)/3*count:0;
        if(civil){value.civilDraws++;value.civilTriangles+=triangles;}
        else{value.draws++;value.instances+=count;value.triangles+=triangles;}
    }
    public static ProbeTrace BeginProbe()
    {
        if(!Active)return null;
        var value=new ProbeTrace{mode=mode,ownerToken=token,cameraId=gameplayCamera.GetEntityId().ToString(),expectedCamera=gameplayCamera};
        foreach(string name in covered)value.paths.Add(new PathTrace{path=name});return value;
    }
    public static bool Sample(ProbeTrace trace,Camera camera,int frame)
    {
        if(!Active)return trace==null;
        if(trace==null||camera!=gameplayCamera||trace.expectedCamera!=camera||trace.ownerToken!=token||frame!=Time.frameCount)return false;
        trace.frames++;bool valid=true;var pathOwners=trace.currentOwners;for(int i=0;i<5;i++)pathOwners[i]=0;
        // Five fixed counters rather than scene/hierarchy searches. No file IO.
        foreach(var value in owners.Values)
        {
            // The existing manual SRP subscriptions can still call a disabled
            // component. Subscription lifetime, not Behaviour.enabled, is the
            // exact owner census; the parcel path unregisters on OnDisable.
            if(value.owner==null)continue;
            int at=(int)value.path;pathOwners[at]++;var target=trace.paths[at];
            if(value.frame!=frame||value.camera!=camera){target.missingCallbacks++;valid=false;continue;}
            if(value.calls!=1){target.duplicateCallbacks++;valid=false;}
            target.sourceGroupsMaximum=Math.Max(target.sourceGroupsMaximum,value.groups);
            target.draws+=value.draws;target.instances+=value.instances;target.triangles+=value.triangles;target.civilDraws+=value.civilDraws;target.civilTriangles+=value.civilTriangles;
            if(mode=="legacy-vegetation"&&value.eligible&&(!value.suppressed||value.draws!=0||value.instances!=0||value.triangles!=0)){target.suppressionMismatches++;valid=false;}
        }
        for(int i=0;i<5;i++){var path=trace.paths[i];path.frames++;path.ownersMaximum=Math.Max(path.ownersMaximum,pathOwners[i]);path.zeroOwnersInEveryFrame&=pathOwners[i]==0;}
        int renderers=0;foreach(var item in buildings)if(item.Key!=null){renderers++;if(mode=="urban-buildings"&&!item.Key.forceRenderingOff){trace.settingsMismatches++;valid=false;}}
        trace.buildingRendererMaximum=Math.Max(trace.buildingRendererMaximum,renderers);
        if(pipeline==null||GraphicsSettings.currentRenderPipeline!=pipeline||mode=="urp-realtime-shadows"&&pipeline.shadowDistance!=0){trace.settingsMismatches++;valid=false;}
        trace.isolationProven=valid&&trace.settingsMismatches==0;
        foreach(var path in trace.paths)trace.isolationProven&=path.missingCallbacks==0&&path.duplicateCallbacks==0&&path.suppressionMismatches==0;
        if(valid)trace.provenFrames++;return valid;
    }
    public static RunState State()
    {
        var nav=Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);
        return new RunState{mode=mode,ownerToken=token,buildGuid=Application.buildGUID,sourceRevision=nav!=null?nav.sourceRevision:null,cameraId=gameplayCamera!=null?gameplayCamera.GetEntityId().ToString():"",requested=Requested,applied=applied,registeredOwners=owners.Count,buildingRenderers=buildings.Count,coveredPaths=covered};
    }
    public static RunState Release(MonoBehaviour owner)
    {
        var state=State();if(!applied||controller!=owner)return state;
        RenderPipelineManager.beginCameraRendering-=BeforeCamera;
        if(mode=="urban-buildings")foreach(var item in buildings)if(item.Key!=null)item.Key.forceRenderingOff=item.Value;
        if(mode=="urp-realtime-shadows"&&pipeline!=null)pipeline.shadowDistance=oldShadowDistance;
        applied=false;controller=null;gameplayCamera=null;pipeline=null;buildings.Clear();state.restored=true;return state;
    }
}

public sealed partial class NeonMapWorldWindowsQa
{
    void BindIsolation()
    {
        if(!NeonMapWorldQaIsolation.Requested)return;
        var loaded=(Dictionary<Vector2Int,GameObject>)typeof(NeonWorldStreamer).GetField("loaded",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(streamer);
        NeonMapWorldQaIsolation.Bind(this,cameraView,measuredPipeline,loaded.Values);
        result.isolation=NeonMapWorldQaIsolation.State();result.diagnosticOnly=true;result.profilingSubset=true;result.diagnosticKind="map-world-three-probe-render-path-isolation";result.acceptanceEligible=result.promotionEligible=false;
        result.method+=" DIAGNOSTIC ONLY: three original authored probes (Innenstadt15s, Innenstadt-Fahrt16s, GPS streaming60s), unchanged stock vehicle/controller/camera/routes/focus/raw intervals. Hidden paths never establish visual quality or ordinary FPS acceptance. Control mode has the same witness instrumentation. Source geometry/population/physics/navigation remain active. Normal unflagged Full14 retains all14 authored cases.";
    }
    void SampleIsolation()
    {
        if(!NeonMapWorldQaIsolation.Active)return;
        if(!NeonMapWorldQaIsolation.Sample(active.isolation,cameraView,Time.frameCount))QuarantineMeasurement("Isolation state/callback/submission witness mismatch");
        if(drawCalls.Valid&&triangles.Valid){active.drawCounterFrames++;active.drawCallsTotal+=drawCalls.LastValue;active.trianglesTotal+=triangles.LastValue;}else active.unavailableDrawCounterFrames++;
    }
    void AccumulateIsolationTiming(FrameTiming timing,ref ulong previousStamp)
    {
        if(!NeonMapWorldQaIsolation.Active)return;
        active.timingReadingCount++;ulong stamp=timing.frameStartTimestamp;
        if(stamp==0){active.unstampedTimingReadings++;return;}if(stamp<=previousStamp)return;
        previousStamp=stamp;active.uniqueTimingSamples++;if(active.firstTimingStamp==0)active.firstTimingStamp=stamp;active.lastTimingStamp=stamp;
        if(double.IsFinite(timing.gpuFrameTime)&&timing.gpuFrameTime>0){active.gpuSampleCount++;active.gpuSampleSumMs+=timing.gpuFrameTime;active.gpuSampleMaximumMs=Math.Max(active.gpuSampleMaximumMs,timing.gpuFrameTime);}
        if(double.IsFinite(timing.cpuFrameTime)&&timing.cpuFrameTime>0)
        {
            active.cpuSampleCount++;active.cpuFrameSampleSumMs+=timing.cpuFrameTime;
            if(double.IsFinite(timing.cpuMainThreadFrameTime)&&timing.cpuMainThreadFrameTime>=0)active.mainThreadSampleSumMs+=timing.cpuMainThreadFrameTime;
            if(double.IsFinite(timing.cpuRenderThreadFrameTime)&&timing.cpuRenderThreadFrameTime>=0)active.renderThreadSampleSumMs+=timing.cpuRenderThreadFrameTime;
            if(double.IsFinite(timing.cpuMainThreadPresentWaitTime)&&timing.cpuMainThreadPresentWaitTime>=0)active.presentWaitSampleSumMs+=timing.cpuMainThreadPresentWaitTime;
        }
    }
    void FinishIsolation()
    {
        if(!NeonMapWorldQaIsolation.Requested)return;
        result.qaKind="map-world-three-probe-isolation-diagnostic";result.full14AcceptanceSuite=false;result.diagnosticOnly=true;result.profilingSubset=true;result.acceptanceEligible=result.promotionEligible=false;
        result.isolation=NeonMapWorldQaIsolation.Release(this);
    }
    void OnDisable(){NeonMapWorldQaIsolation.Release(this);}
    void OnDestroy(){NeonMapWorldQaIsolation.Release(this);}
}
