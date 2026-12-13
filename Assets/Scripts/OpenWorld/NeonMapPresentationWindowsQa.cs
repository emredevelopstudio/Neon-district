using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Real player-framebuffer comparisons, separate from every FPS measurement.
// Usage: -neon-skip-menu -neon-mute-audio -neon-map-presentation-qa ABS_FOLDER.
public sealed class NeonMapPresentationWindowsQa:MonoBehaviour
{
    const string Flag="-neon-map-presentation-qa";
    [Serializable] internal sealed class FocusEvent
    {public string utc,kind;public int frame,revision;public bool focused,applicationPaused;}
    internal static readonly List<FocusEvent> FocusEvents=new List<FocusEvent>();
    internal static int FocusRevision{get;private set;}
    internal static bool ApplicationPaused{get;private set;}
    void RecordFocus(string kind,bool focused)
    {FocusRevision++;FocusEvents.Add(new FocusEvent{utc=DateTime.UtcNow.ToString("o"),kind=kind,frame=Time.frameCount,revision=FocusRevision,focused=focused,applicationPaused=ApplicationPaused});}
    void OnApplicationFocus(bool focused)=>RecordFocus("focus",focused);
    void OnApplicationPause(bool paused){ApplicationPaused=paused;RecordFocus("pause",Application.isFocused);}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install(){if(!Application.isEditor&&Array.IndexOf(Environment.GetCommandLineArgs(),Flag)>=0)new GameObject("Map presentation Windows review").AddComponent<NeonMapPresentationWindowsQa>();}
    IEnumerator Start()
    {
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,Flag);
        if(at<0||at+1>=args.Length||!Path.IsPathRooted(args[at+1])){Application.Quit(2);yield break;}
        string output=args[at+1];Directory.CreateDirectory(output);
        NeonWorldMap map=null;double until=Time.realtimeSinceStartupAsDouble+360;
        while(Time.realtimeSinceStartupAsDouble<until)
        {map=FindFirstObjectByType<NeonWorldMap>();if(map!=null&&map.CanOpenMap&&!NeonWorldLoading.IsLoading&&Time.timeScale>0)break;yield return null;}
        if(map==null||!map.CanOpenMap){File.WriteAllText(Path.Combine(output,"Presentation-Error.txt"),"World startup unavailable");Application.Quit(1);yield break;}
        var stack=new Stack<IEnumerator>();stack.Push(map.RunPresentationProof(output));bool failed=false;
        while(stack.Count>0)
        {
            bool more=false;object value=null;Exception failure=null;
            try{more=stack.Peek().MoveNext();if(more)value=stack.Peek().Current;}catch(Exception e){failure=e;}
            if(failure!=null){Debug.LogException(failure);File.WriteAllText(Path.Combine(output,"Presentation-Error.txt"),failure.ToString());failed=true;break;}
            if(!more){stack.Pop();continue;}if(value is IEnumerator nested)stack.Push(nested);else yield return value;
        }
        NeonWorldMap.SetDiagnosticRouteBlockCullBypass(false);Application.Quit(failed?1:0);
    }
}

public sealed partial class NeonWorldMap
{
    [Serializable] sealed class PresentationEnvironment
    {
        public string utc,quality,pipeline,api;public int frame,focusRevision,qualityLevel,width,height,framebufferWidth,framebufferHeight,cameraPixelWidth,cameraPixelHeight,cameraScaledPixelWidth,cameraScaledPixelHeight;
        public float renderScale,bufferWidthScale,bufferHeightScale,timeScale;public bool focused,applicationPaused,mapOpen,cameraActive,cameraTargetsScreen,allowDynamicResolution,nativeFramebuffer;
    }
    [Serializable] sealed class PresentationPair
    {public NeonCityQaVehicleWitness.Snapshot vehicleBefore,vehicleAfter;public List<NeonCityQaVehicleWitness.Snapshot> vehicleCaptureBefore=new List<NeonCityQaVehicleWitness.Snapshot>(),vehicleCaptureAfter=new List<NeonCityQaVehicleWitness.Snapshot>();public List<PresentationEnvironment> environmentBefore=new List<PresentationEnvironment>(),environmentAfter=new List<PresentationEnvironment>();public string name,before,after,routeSha256,pixelMask;public int width,height,pixels,differentPixels,distinctColors,routePoints,routeSegments;public bool focused,routeUnchanged,pixelIdentical;}
    [Serializable] sealed class PresentationProof
    {public bool stockVehicleIsolation;public NeonCityQaVehicleWitness.Snapshot initialVehicle;public string quality,api;public int qualityLevel,width,height,nativeFramebufferCaptures;public float renderScale;public PresentationEnvironment initialEnvironment,finalEnvironment;public List<NeonMapPresentationWindowsQa.FocusEvent> focusEvents=NeonMapPresentationWindowsQa.FocusEvents;public string utc,buildGuid,mapSha256,startLaneId,endLaneId,navigationGeometrySha256;public Vector3 sampledRoadStart,sampledRoadEnd,actualFixturePosition;public float routeMetres;public bool actualRoadSupport;public bool passed,saveProtected,native1080,actualFramebuffer,FPSMeasured=false;public List<PresentationPair> pairs=new List<PresentationPair>();}
    static NeonEuropeanRoadNetwork.Lane PresentationGroundLane(NeonEuropeanRoadNetwork.Network network,Vector2 target)
    {
        // Same selection as the unchanged Full14 GPS case: actual map streets,
        // at least120m long, deterministic nearest midpoint; no raw-pixel route.
        NeonEuropeanRoadNetwork.Lane best=null;float score=float.PositiveInfinity;
        foreach(var lane in network.Lanes)
        {
            if(!lane.Road.SourceId.StartsWith("map:",StringComparison.Ordinal)||lane.Road.Kind!=NeonEuropeanRoadNetwork.RoadKind.Street||NeonEuropeanRoadNetwork.Length(lane.Points)<120)continue;
            var point=NeonEuropeanRoadNetwork.Sample(lane.Points,NeonEuropeanRoadNetwork.Length(lane.Points)*.5f);
            float distance=(new Vector2(point.x,point.z)-target).sqrMagnitude;
            if(distance<score){score=distance;best=lane;}
        }
        return best;
    }
    internal IEnumerator RunPresentationProof(string output)
    {
        if(!NeonSaveSystem.IsDiagnosticRun||!NeonAudioOutput.TestMuted)throw new InvalidOperationException("Protected muted test required");
        var proof=new PresentationProof{utc=DateTime.UtcNow.ToString("o"),buildGuid=Application.buildGUID,saveProtected=true,mapSha256=NeonExactRoadLayout.Shared.SourceMapSha256};
        void Save()=>File.WriteAllText(Path.Combine(output,"Map-Presentation-Windows-Proof.json"),JsonUtility.ToJson(proof,true));
        int high=Array.IndexOf(QualitySettings.names,"High");if(high<0)throw new InvalidOperationException("Authored High unavailable");
        if(NeonCityQaPlayerPrefs.Isolated){if(!NeonCityQaPlayerPrefs.LaunchValid)throw new InvalidOperationException(NeonCityQaPlayerPrefs.LaunchReason);if(NeonGameSettings.Instance==null)throw new InvalidOperationException("Authored High unavailable");NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(high);}
        var measuredPipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if(measuredPipeline==null)throw new InvalidOperationException("Actual URP pipeline unavailable");
        PresentationEnvironment ObserveEnvironment(Texture2D framebuffer=null)
        {
            var pipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;var camera=follow!=null?follow.GetComponent<Camera>():null;
            int quality=QualitySettings.GetQualityLevel();
            return new PresentationEnvironment{utc=DateTime.UtcNow.ToString("o"),frame=Time.frameCount,focusRevision=NeonMapPresentationWindowsQa.FocusRevision,
                qualityLevel=quality,quality=quality>=0&&quality<QualitySettings.names.Length?QualitySettings.names[quality]:null,pipeline=pipeline!=null?pipeline.name:null,
                api=SystemInfo.graphicsDeviceType.ToString(),renderScale=pipeline!=null?pipeline.renderScale:0,width=Screen.width,height=Screen.height,
                bufferWidthScale=ScalableBufferManager.widthScaleFactor,bufferHeightScale=ScalableBufferManager.heightScaleFactor,
                focused=Application.isFocused,applicationPaused=NeonMapPresentationWindowsQa.ApplicationPaused,mapOpen=IsOpen,timeScale=Time.timeScale,
                cameraActive=camera!=null&&camera.enabled&&camera.gameObject.activeInHierarchy,cameraTargetsScreen=camera!=null&&camera.targetTexture==null,
                allowDynamicResolution=camera!=null&&camera.allowDynamicResolution,cameraPixelWidth=camera!=null?camera.pixelWidth:0,cameraPixelHeight=camera!=null?camera.pixelHeight:0,
                cameraScaledPixelWidth=camera!=null?camera.scaledPixelWidth:0,cameraScaledPixelHeight=camera!=null?camera.scaledPixelHeight:0,
                framebufferWidth=framebuffer!=null?framebuffer.width:0,framebufferHeight=framebuffer!=null?framebuffer.height:0,
                nativeFramebuffer=framebuffer!=null&&framebuffer.width==1920&&framebuffer.height==1080};
        }
        void RequireEnvironment(PresentationEnvironment environment,int focusRevision=-1)
        {
            if(!environment.focused||environment.applicationPaused||focusRevision>=0&&environment.focusRevision!=focusRevision)throw new InvalidOperationException("Presentation focus/pause changed");
            if(environment.qualityLevel!=high||environment.quality!="High"||GraphicsSettings.currentRenderPipeline!=measuredPipeline||environment.renderScale!=1||environment.bufferWidthScale!=1||environment.bufferHeightScale!=1)throw new InvalidOperationException("Actual High/native scale1 environment changed");
            if(environment.width!=1920||environment.height!=1080||!environment.cameraActive||!environment.cameraTargetsScreen||environment.allowDynamicResolution)throw new InvalidOperationException("Actual native screen camera/framebuffer unavailable");
            // The ordinary large-map overlay owns timeScale0 and camera cullingMask0.
            // Follow behaviour is also suspended by OpenMap; its Camera stays active.
            if(environment.mapOpen?environment.timeScale!=0:environment.timeScale<=0)throw new InvalidOperationException("Ordinary map/minimap pause state changed");
        }
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);Application.runInBackground=true;
        NeonWorldLoading.DismissCover();NeonWorldLoading.ClearGarageLaunchCover();NeonLaunchCover.Hide();
        double until=Time.realtimeSinceStartupAsDouble+180,stable=0;
        File.WriteAllText(Path.Combine(output,"Ready.json"),"{\"phase\":\"waiting real1080 focus\"}");
        while(stable<3)
        {if(Time.realtimeSinceStartupAsDouble>until)throw new InvalidOperationException("Actual focused1080 player unavailable");yield return null;if(Application.isFocused&&Screen.width==1920&&Screen.height==1080)stable+=Time.unscaledDeltaTime;else stable=0;}
        var initialEnvironment=ObserveEnvironment();RequireEnvironment(initialEnvironment);
        proof.quality=initialEnvironment.quality;proof.qualityLevel=initialEnvironment.qualityLevel;proof.renderScale=initialEnvironment.renderScale;proof.api=initialEnvironment.api;proof.width=initialEnvironment.width;proof.height=initialEnvironment.height;
        proof.native1080=proof.width==1920&&proof.height==1080;var body=car.GetComponent<Rigidbody>();car.ClearDriverInput();body.linearVelocity=body.angularVelocity=Vector3.zero;body.isKinematic=true;
        if(follow!=null)follow.enabled=false;car.enabled=false;
        // The old raw target (400,-1800) lies28.2502m off the real lanes.
        // Use exactly the authored network and sampling strategy of Full14;
        // never widen MaxSnap, add a link, or move a source road for this proof.
        if(!NeonMapRebuildMode.Enabled)throw new InvalidOperationException("Native rebuilt map world required");
        var network=NeonEuropeanRoadNetwork.Shared;
        var startLane=PresentationGroundLane(network,new Vector2(0,600));
        var endLane=PresentationGroundLane(network,new Vector2(400,-1800));
        if(startLane==null||endLane==null)throw new InvalidOperationException("Actual comparison ground lanes missing");
        var start=NeonEuropeanRoadNetwork.Sample(startLane.Points,20);
        var end=NeonEuropeanRoadNetwork.Sample(endLane.Points,40);
        var route=new NeonGpsRoute();
        if(!route.Calculate(start+Vector3.up*.85f,new Vector2(end.x,end.z),NeonGpsRoute.TargetLevel.Ground)||route.Distance<1400||route.WorldPoints.Count<3)
            throw new InvalidOperationException("Actual sampled comparison lanes have no connected production GPS route");
        var tangent=(NeonEuropeanRoadNetwork.Sample(startLane.Points,23)-start).normalized;
        if(tangent.sqrMagnitude<.5f)throw new InvalidOperationException("Actual comparison tangent missing");
        var position=start+Vector3.up*.85f;var rotation=Quaternion.LookRotation(tangent);
        body.position=position;body.rotation=rotation;car.transform.SetPositionAndRotation(position,rotation);Physics.SyncTransforms();
        var streamer=FindFirstObjectByType<NeonWorldStreamer>();if(streamer==null)throw new InvalidOperationException("Actual world streamer missing");streamer.player=car.transform;
        yield return NeonWorldLoading.Prepare(position);
        if(!NeonWorldLoading.Succeeded)throw new InvalidOperationException("Comparison neighbourhood not ready: "+NeonWorldLoading.Error);
        body.position=position;body.rotation=rotation;car.transform.SetPositionAndRotation(position,rotation);Physics.SyncTransforms();
        NeonWorldLoading.DismissCover();NeonWorldLoading.ClearGarageLaunchCover();NeonLaunchCover.Hide();car.enabled=true;
        foreach(var hit in Physics.RaycastAll(start+Vector3.up*8,Vector3.down,10,~0,QueryTriggerInteraction.Ignore))
            if(NeonRoadFastTravel.IsRoadSurface(hit.collider)&&Mathf.Abs(hit.point.y-start.y)<.35f){proof.actualRoadSupport=true;break;}
        if(!proof.actualRoadSupport)throw new InvalidOperationException("Sampled comparison start lacks actual road collision");
        stable=0;until=Time.realtimeSinceStartupAsDouble+180;
        while(stable<3){if(Time.realtimeSinceStartupAsDouble>until)throw new InvalidOperationException("Post-load focused1080 player unavailable");yield return null;if(Application.isFocused&&Screen.width==1920&&Screen.height==1080)stable+=Time.unscaledDeltaTime;else stable=0;}
        WaypointLevel=NeonGpsRoute.TargetLevel.Ground;SetWaypoint(new Vector2(end.x,end.z));
        if(!routeAvailable||gps.Points.Count<3||gps.Distance<1400)throw new InvalidOperationException("Real connected sampled GPS comparison route unavailable");nextRouteUpdate=float.MaxValue;
        var navigation=Resources.Load<NeonExactNavigationBake>(NeonEuropeanRoadNetwork.ExactBakeResource);
        proof.initialEnvironment=ObserveEnvironment();RequireEnvironment(proof.initialEnvironment);
        proof.stockVehicleIsolation=NeonCityQaPlayerPrefs.Isolated;if(proof.stockVehicleIsolation){proof.initialVehicle=NeonCityQaVehicleWitness.Capture(car,follow.GetComponent<Camera>());NeonCityQaVehicleWitness.AssertStock(proof.initialVehicle,true);}
        proof.startLaneId=startLane.Id;proof.endLaneId=endLane.Id;proof.sampledRoadStart=start;proof.sampledRoadEnd=end;proof.actualFixturePosition=body.position;proof.routeMetres=gps.Distance;proof.navigationGeometrySha256=navigation!=null?navigation.networkGeometrySha256:null;
        Save();
        string RouteHash(){using(var bytes=new MemoryStream())using(var writer=new BinaryWriter(bytes)){foreach(var p in gps.Points){writer.Write(p.x);writer.Write(p.y);}writer.Flush();using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes.ToArray())).Replace("-","").ToLowerInvariant();}}
        IEnumerator Pair(string name,Rect crop)
        {
            bool mini=!IsOpen;
            var pair=new PresentationPair{name=name,routeSha256=RouteHash(),routePoints=gps.Points.Count,focused=true,pixelMask=mini?"Only the actual opaque minimap disk: radius0.45*width. Rectangle corners belong to the moving3D view and are excluded.":"Complete actual world-map viewport, every pixel."};proof.pairs.Add(pair);
            if(proof.stockVehicleIsolation){pair.vehicleBefore=NeonCityQaVehicleWitness.Capture(car,follow.GetComponent<Camera>());NeonCityQaVehicleWitness.AssertSameConfig(proof.initialVehicle,pair.vehicleBefore,true);}
            var pairEnvironment=ObserveEnvironment();RequireEnvironment(pairEnvironment);int captureFocusRevision=pairEnvironment.focusRevision;
            Color32[] previous=null;
            for(int arm=0;arm<2;arm++)
            {
                var beforeEnvironment=ObserveEnvironment();RequireEnvironment(beforeEnvironment,captureFocusRevision);pair.environmentBefore.Add(beforeEnvironment);
                SetDiagnosticRouteBlockCullBypass(arm==0);
                yield return new WaitForEndOfFrame();yield return new WaitForEndOfFrame();
                var captureEnvironment=ObserveEnvironment();RequireEnvironment(captureEnvironment,captureFocusRevision);
                pair.focused&=captureEnvironment.focused;if(!pair.focused)throw new InvalidOperationException("Presentation capture lost real focus");
                if(proof.stockVehicleIsolation){var witness=NeonCityQaVehicleWitness.Capture(car,follow.GetComponent<Camera>());NeonCityQaVehicleWitness.AssertSameConfig(proof.initialVehicle,witness,true);pair.vehicleCaptureBefore.Add(witness);}
                var full=ScreenCapture.CaptureScreenshotAsTexture();if(full==null||full.width!=1920||full.height!=1080)throw new InvalidOperationException("Native framebuffer capture missing");
                int x=Mathf.RoundToInt(crop.x),y=full.height-Mathf.RoundToInt(crop.yMax),w=Mathf.RoundToInt(crop.width),h=Mathf.RoundToInt(crop.height);
                var region=new Texture2D(w,h,TextureFormat.RGBA32,false);region.SetPixels(full.GetPixels(x,y,w,h));region.Apply();var pixels=region.GetPixels32();
                string suffix=arm==0?"unculled":"culled",image=Path.Combine(output,name+"-"+suffix+".png");File.WriteAllBytes(image,region.EncodeToPNG());
                bool Included(int pixel){if(!mini)return true;float dx=pixel%w+.5f-w*.5f,dy=pixel/w+.5f-h*.5f;return dx*dx+dy*dy<=w*w*.45f*.45f;}
                if(arm==0){pair.before=image;previous=pixels;pair.width=w;pair.height=h;var colors=new HashSet<uint>();for(int i=0;i<pixels.Length;i++)if(Included(i)){var p=pixels[i];pair.pixels++;colors.Add((uint)(p.r|p.g<<8|p.b<<16|p.a<<24));}pair.distinctColors=colors.Count;}
                else{pair.after=image;for(int i=0;i<pixels.Length;i++)if(Included(i)&&!pixels[i].Equals(previous[i]))pair.differentPixels++;}
                if(!IsOpen){pair.routeSegments=LastMinimapRouteSegmentCandidates;if(pair.routeSegments==0)throw new InvalidOperationException("Minimap route was not actually rendered");}
                var afterEnvironment=ObserveEnvironment(full);pair.environmentAfter.Add(afterEnvironment);RequireEnvironment(afterEnvironment,captureFocusRevision);
                if(!afterEnvironment.nativeFramebuffer)throw new InvalidOperationException("Actual captured framebuffer is not native1080");proof.nativeFramebufferCaptures++;
                UnityEngine.Object.Destroy(region);UnityEngine.Object.Destroy(full);
                if(proof.stockVehicleIsolation){var witness=NeonCityQaVehicleWitness.Capture(car,follow.GetComponent<Camera>());NeonCityQaVehicleWitness.AssertSameConfig(pair.vehicleCaptureBefore[arm],witness,true);NeonCityQaVehicleWitness.AssertCameraConfig(pair.vehicleCaptureBefore[arm],witness);pair.vehicleCaptureAfter.Add(witness);}
            }
            if(proof.stockVehicleIsolation){pair.vehicleAfter=NeonCityQaVehicleWitness.Capture(car,follow.GetComponent<Camera>());NeonCityQaVehicleWitness.AssertSameConfig(pair.vehicleBefore,pair.vehicleAfter,true);}
            pair.routeUnchanged=pair.routeSha256==RouteHash();pair.pixelIdentical=pair.differentPixels==0&&pair.distinctColors>8;
            Save();if(!pair.pixelIdentical||!pair.routeUnchanged)throw new InvalidOperationException("Actual map pixels/route changed: "+name+" different="+pair.differentPixels);
        }
        // Pin to the same stopped-car heading/span as the production dampers'
        // exact stationary target. The UI and clipping remain fully active.
        for(int turn=0;turn<4;turn++)
        {
            body.rotation=Quaternion.Euler(0,turn*90,0);car.transform.rotation=body.rotation;
            miniHeading=turn*90;headingVelocity=0;miniSpan=220;spanVelocity=0;headingInitialized=true;
            yield return null;
            float size=Mathf.Clamp(Screen.height*.23f,150f,220f);var crop=new Rect(Screen.safeArea.xMin+20f,Screen.height-Screen.safeArea.yMin-size-22f,size,size);
            yield return Pair("Minimap-"+(turn*90),crop);
        }
        if(!TryOpenMap())throw new InvalidOperationException("Actual world map unavailable");
        var viewport=LargeMapViewport(LargeMapPanel(),out _);center=new Vector2(0,0);worldSpan=2600;zoomAnimating=false;
        yield return Pair("Innenstadt",viewport);
        center=NeonMasterPlan.Frame.center;worldSpan=10500;yield return Pair("Gesamtkarte",viewport);
        center=NeonSuzukaSite.Bounds.center+new Vector2(-600,0);worldSpan=4200;yield return Pair("Suzuka",viewport);
        center=new Vector2(4300,-3300);worldSpan=3600;yield return Pair("NeonRing",viewport);
        SetDiagnosticRouteBlockCullBypass(false);ClearWaypoint();CloseMap();proof.finalEnvironment=ObserveEnvironment();RequireEnvironment(proof.finalEnvironment);
        proof.actualFramebuffer=proof.nativeFramebufferCaptures==16;if(!proof.actualFramebuffer)throw new InvalidOperationException("All16 actual framebuffer captures required");proof.passed=true;Save();
    }
}
