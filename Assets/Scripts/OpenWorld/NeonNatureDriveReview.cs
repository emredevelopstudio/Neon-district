using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Profiling;

// Explicit diagnostic mode. Real F82 engine/WheelColliders, placement only
// between independently reported routes. Camera frames are actual scene renders.
[DefaultExecutionOrder(14000)]
public sealed class NeonNatureDriveReview:MonoBehaviour
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static string output;
    [Serializable] public class Leg {public int targetKmh,samples,stableSpeedFrames,missingFrames,maxMissing;public float maxKmh,maxDeviation,distance;public double seconds,meanFps,p95Ms,maxMs,maxGrassCpuMs,maxQueueLatencyMs,meanCpuMs,meanGpuMs;public int timingSamples,peakDrawCalls,peakGrassDraws,peakPatches,peakPending;public long peakCacheBytes,peakUnityBytes;public bool reached,completed;public string reason;}
    [Serializable] public class Report {public string build,gpu,mode="Actual BMW engine/wheels, 1080p camera.Render, uncapped, instrumented; setups between routes are teleports";public bool saveProtected,completed;public List<Leg> legs=new List<Leg>();}
    Report report=new Report();Leg leg;PrototypeCarController car;Rigidbody body;NeonInstancedGrass grass;NeonWorldStreamer streamer;
    FieldInfo gas,turn,brake,hand;Camera camera;RenderTexture rt;Texture2D texture;StreamWriter csv;
    readonly List<double> intervals=new List<double>();readonly FrameTiming[] timings=new FrameTiming[1];ulong stamp;
    ProfilerRecorder draws;bool driving,finished;double start,previous,stableSince,nextSample,nextImage;Vector3 startPosition;int captureIndex;float sign=1;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void Install(){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,"-neon-nature-drive");if(i<0||i+1>=a.Length||Application.isEditor)return;output=Path.GetFullPath(a[i+1]);new GameObject("Nature actual F82 recorder").AddComponent<NeonNatureDriveReview>();}
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);Application.runInBackground=true;Application.targetFrameRate=-1;QualitySettings.vSyncCount=0;AudioListener.volume=0;
        for(int f=0;f<60;f++)yield return null;
        report.saveProtected=NeonSaveSystem.IsDiagnosticRun;report.build=Application.buildGUID;report.gpu=SystemInfo.graphicsDeviceName;
        if(!report.saveProtected||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null){Finish("No save guard or GPU");yield break;}
        car=FindAnyObjectByType<PrototypeCarController>();body=car.GetComponent<Rigidbody>();streamer=FindAnyObjectByType<NeonWorldStreamer>();grass=FindAnyObjectByType<NeonInstancedGrass>();
        var pause=FindAnyObjectByType<NeonPauseMenu>();if(pause!=null&&NeonPauseMenu.IsPaused)typeof(NeonPauseMenu).GetMethod("Resume",Flags).Invoke(pause,null);
        var villa=car.GetComponent<VillaGarageTransition>();if(villa!=null&&villa.InVilla)villa.LeaveVilla();
        var selector=car.GetComponent<VillaVehicleSelection>();bool selected=(bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Flags).Invoke(selector,new object[]{"bmw_m4_f82",false});
        if(!selected){Finish("BMW F82 unavailable");yield break;}
        typeof(PrototypeCarController).GetField("manualTransmission",Flags).SetValue(car,false);
        gas=typeof(PrototypeCarController).GetField("throttle",Flags);turn=typeof(PrototypeCarController).GetField("steering",Flags);brake=typeof(PrototypeCarController).GetField("braking",Flags);hand=typeof(PrototypeCarController).GetField("handbraking",Flags);
        foreach(var c in FindObjectsByType<Camera>())c.enabled=false;
        camera=new GameObject("F82 nature test camera").AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=60;camera.nearClipPlane=.1f;camera.farClipPlane=1500;
        rt=new RenderTexture(1920,1080,24){antiAliasing=(GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)?.msaaSampleCount??1};camera.targetTexture=rt;texture=new Texture2D(1920,1080,TextureFormat.RGB24,false);
        draws=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count",1);
        csv=new StreamWriter(output+"/frames.csv");csv.WriteLine("target,seconds,actualKmh,frameMs,grassCpuMs,patches,pending,expectedVisibleTiles,missingVisibleTiles,lookAheadMetres,grassDraws,cacheBytes,lastQueueLatencyMs");
        streamer.player=car.transform;Time.timeScale=1;
        foreach(int speed in new[]{50,100,160,220}){
            leg=new Leg{targetKmh=speed};report.legs.Add(leg);intervals.Clear();sign=1;
            startPosition=NeonPhase5A3Highway.LanePoint(-3300,-1,1);body.constraints=RigidbodyConstraints.FreezeAll;body.linearVelocity=body.angularVelocity=Vector3.zero;body.position=startPosition+Vector3.up*.85f;body.rotation=Quaternion.LookRotation(NeonPhase5A3Highway.LanePoint(-3290,-1,1)-startPosition);Physics.SyncTransforms();
            car.ClearDriverInput();car.ResetDrivetrainForVehicleSelection();car.EngineRunning=true;Inputs(0,0,true);
            double warm=Time.realtimeSinceStartupAsDouble;while(Time.realtimeSinceStartupAsDouble-warm<6||(!grass.Settled&&Time.realtimeSinceStartupAsDouble-warm<20)){Render();yield return null;}
            if(speed==50)File.WriteAllText(output+"/sampling-benchmark.txt",grass.Benchmark(startPosition+new Vector3(0,0,65)));
            body.constraints=RigidbodyConstraints.None;for(int f=0;f<40;f++){Inputs(0,0,true);yield return new WaitForFixedUpdate();}
            start=previous=Time.realtimeSinceStartupAsDouble;stableSince=0;nextSample=start;nextImage=start+10;captureIndex=0;driving=true;
            while(driving&&!finished)yield return null;if(finished)yield break;
            leg.completed=true;Save();
        }
        report.completed=true;Finish("All requested speed routes completed; see per-route reached and readiness counters, not an automatic visual acceptance.");
    }
    void LateUpdate()
    {
        if(!driving||finished)return;
        double now=Time.realtimeSinceStartupAsDouble,dt=(now-previous)*1000;previous=now;
        float x=body.position.x;Vector3 road=NeonPhase5A3Highway.LanePoint(x,-1,1);float deviation=Mathf.Abs(body.position.z-road.z);leg.maxDeviation=Mathf.Max(leg.maxDeviation,deviation);leg.maxKmh=Mathf.Max(leg.maxKmh,car.SpeedKmh);leg.distance=x-startPosition.x;
        float look=Mathf.Clamp(5+car.SpeedKmh*.25f,8,65);Vector3 aim=NeonPhase5A3Highway.LanePoint(x+look,-1,1);Vector3 local=car.transform.InverseTransformPoint(aim+Vector3.up*.8f);float angle=Mathf.Atan2(2*car.Wheelbase*local.x,Mathf.Max(1,local.x*local.x+local.z*local.z))*Mathf.Rad2Deg;
        Inputs(car.SpeedKmh<leg.targetKmh-.5f?Mathf.Clamp(.20f+(leg.targetKmh-car.SpeedKmh)*.10f,.2f,1):0,car.SteeringInputForAngle(angle),car.SpeedKmh>leg.targetKmh+2);
        if(car.SpeedKmh>=leg.targetKmh*.95f){leg.stableSpeedFrames++;leg.reached=true;if(stableSince==0)stableSince=now;}else stableSince=0;
        Render();
        if(now-start>2){intervals.Add(dt);leg.samples++;grass.Coverage(camera,out int expected,out int missing);if(missing>0)leg.missingFrames++;leg.maxMissing=Math.Max(leg.maxMissing,missing);leg.maxGrassCpuMs=Math.Max(leg.maxGrassCpuMs,grass.MainThreadMs);leg.maxQueueLatencyMs=Math.Max(leg.maxQueueLatencyMs,grass.LastLatencyMs);leg.peakGrassDraws=Math.Max(leg.peakGrassDraws,grass.DrawCalls);leg.peakPatches=Math.Max(leg.peakPatches,grass.PatchCount);leg.peakPending=Math.Max(leg.peakPending,grass.PendingCount);leg.peakCacheBytes=Math.Max(leg.peakCacheBytes,grass.CacheBytes);leg.peakUnityBytes=Math.Max(leg.peakUnityBytes,UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong());if(draws.Valid&&draws.Count>0)leg.peakDrawCalls=Math.Max(leg.peakDrawCalls,(int)draws.LastValue);
            FrameTimingManager.CaptureFrameTimings();if(FrameTimingManager.GetLatestTimings(1,timings)>0&&timings[0].frameStartTimestamp!=stamp&&timings[0].gpuFrameTime>0){stamp=timings[0].frameStartTimestamp;leg.meanCpuMs+=timings[0].cpuMainThreadFrameTime;leg.meanGpuMs+=timings[0].gpuFrameTime;leg.timingSamples++;}
            if(now>=nextSample){nextSample=now+.25;csv.WriteLine(string.Join(",",new[]{(double)leg.targetKmh,now-start,car.SpeedKmh,dt,grass.MainThreadMs,grass.PatchCount,grass.PendingCount,expected,missing,grass.Ahead,grass.DrawCalls,grass.CacheBytes,grass.LastLatencyMs}.SelectInvariant()));csv.Flush();Save();}
        }
        if(now>=nextImage&&captureIndex<3){nextImage=now+12;Capture(leg.targetKmh+"-Fahrt-"+(captureIndex++));previous=Time.realtimeSinceStartupAsDouble;}
        if(deviation>5||body.position.y<road.y-2){EndLeg("Route deviation or wheel support lost");Finish(leg.reason);return;}
        if((stableSince>0&&now-stableSince>12&&leg.distance>500)||now-start>100||x>1700)EndLeg(leg.reached?"Requested speed reached; gentle highway curves and chunk seams driven":"Requested speed not reached within route/time limit");
    }
    void Render(){camera.transform.SetPositionAndRotation(body.position-car.transform.forward*6+Vector3.up*2.8f,Quaternion.LookRotation(car.transform.forward*14-Vector3.up*1.4f));if(RenderSettings.sun!=null){RenderSettings.sun.transform.rotation=Quaternion.Euler(48,135,0);RenderSettings.sun.intensity=1.6f;}camera.Render();}
    void Capture(string name){var old=RenderTexture.active;RenderTexture.active=rt;texture.ReadPixels(new Rect(0,0,1920,1080),0,0);texture.Apply();RenderTexture.active=old;File.WriteAllBytes(output+"/"+name+".png",texture.EncodeToPNG());}
    void EndLeg(string reason){driving=false;Inputs(0,0,true);leg.reason=reason;leg.seconds=Time.realtimeSinceStartupAsDouble-start;if(intervals.Count>0){double total=0;foreach(double n in intervals)total+=n;intervals.Sort();leg.meanFps=intervals.Count*1000/total;leg.p95Ms=intervals[Math.Min(intervals.Count-1,(int)(intervals.Count*.95))];leg.maxMs=intervals[intervals.Count-1];}if(leg.timingSamples>0){leg.meanCpuMs/=leg.timingSamples;leg.meanGpuMs/=leg.timingSamples;}Save();}
    void Inputs(float g,float t,bool b){gas.SetValue(car,g);turn.SetValue(car,t);brake.SetValue(car,b);hand.SetValue(car,false);}
    void Save(){File.WriteAllText(output+"/drive.json",JsonUtility.ToJson(report,true));}
    void Finish(string reason){finished=true;Save();csv?.Dispose();draws.Dispose();File.WriteAllText(output+"/complete.txt",reason);Debug.Log("NATURE F82 REVIEW "+reason);Application.Quit(report.completed?0:1);}
}
static class NeonNatureCsv {public static string[] SelectInvariant(this double[] numbers){var s=new string[numbers.Length];for(int i=0;i<s.Length;i++)s[i]=numbers[i].ToString("F3",CultureInfo.InvariantCulture);return s;}}
