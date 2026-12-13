#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

// Independent batch runs: RunCoast, RunForest or RunMotorsport, WITHOUT -quit,
// with -neon-stream-profile. One setup placement, then only controller inputs.
[InitializeOnLoad]
public static class NeonPhase5A2DistrictDriveValidation
{
    private const string Running = "NeonPhase5A2DistrictDrive.Running";
    private const string Started = "NeonPhase5A2DistrictDrive.Started";
    public const string RegionKey = "NeonPhase5A2DistrictDrive.Region";
    static NeonPhase5A2DistrictDriveValidation()
    { EditorApplication.playModeStateChanged += State; EditorApplication.update += CheckEntry; }
    public static void RunCoast() { Begin("Coast"); }
    public static void RunForest() { Begin("Forest"); }
    public static void RunMotorsport() { Begin("Motorsport"); }
    private static void Begin(string region)
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode required.");
        for (int i=0; i<SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Dirty scene; refusing to discard.");
        if (SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false)) throw new InvalidOperationException("Another isolated validation is active.");
        if (Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-stream-profile") < 0) throw new InvalidOperationException("Use -neon-stream-profile.");
        foreach (string path in Directory.GetFiles("Assets","*.cs",SearchOption.AllDirectories))
        {
            string normalized=path.Replace('\\','/');
            if (normalized.Contains("/Editor/") || normalized.EndsWith("/NeonEditorTestPlayerPrefs.cs")) continue;
            string source=File.ReadAllText(path);
            if (!Regex.IsMatch(source,@"\bPlayerPrefs\s*\.")) continue;
            if (source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;") && !source.Contains("UnityEngine.PlayerPrefs")) continue;
            throw new InvalidOperationException("Unisolated PlayerPrefs in " + path);
        }
        NeonEditorTestPlayerPrefs.ClearMemory(); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
        try
        {
            EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);
            SessionState.SetString(RegionKey,region); SessionState.SetBool(Running,true);
            SessionState.SetFloat(Started,(float)EditorApplication.timeSinceStartup); EditorApplication.isPlaying=true;
        }
        catch { Cleanup(); throw; }
    }
    private static void CheckEntry()
    { if (SessionState.GetBool(Running,false) && !EditorApplication.isPlaying && EditorApplication.timeSinceStartup-SessionState.GetFloat(Started,0f)>120f) Finish(false,"timed out entering Playmode"); }
    private static void State(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Running,false)) return;
        if (state==PlayModeStateChange.EnteredPlayMode) new GameObject("TEMP Phase5A2 district drive").AddComponent<NeonPhase5A2DistrictDriveRunner>();
        else if (state==PlayModeStateChange.EnteredEditMode) Cleanup();
    }
    public static void Finish(bool pass,string detail)
    {
        Debug.Log("PHASE5A2 DISTRICT DRIVE " + (pass ? "PASS: " : "FAIL: ") + detail + "; automated controller input, original Rigidbody and WheelColliders, one setup placement; not keyboard driving");
        Cleanup(); EditorApplication.Exit(pass ? 0 : 1);
    }
    private static void Cleanup()
    { Time.timeScale=1f; SessionState.SetBool(Running,false); SessionState.SetString(RegionKey,""); SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false); NeonEditorTestPlayerPrefs.ClearMemory(); }
}

[DefaultExecutionOrder(10000)]
public sealed class NeonPhase5A2DistrictDriveRunner : MonoBehaviour
{
    private struct Point { public Vector3 P; public float S, Speed; }
    private readonly List<Point> path=new List<Point>();
    private readonly List<float> frameMs=new List<float>();
    private readonly List<double> chunkBuildMs=new List<double>();
    private PrototypeCarController car; private NeonWorldStreamer streamer; private Rigidbody body;
    private RigidbodyConstraints originalConstraints;
    private FieldInfo throttle,steering,brake,handbrake;
    private NeonPhase5A2RegionalRoads.Road road;
    private string region; private Vector3 last;
    private float travelled,progress,curveEnd,maxSpeed,maxError,nextReport=250f;
    private int segment,steps,grounded,roadSamples,missingRoad,regionalSamples,legacyExitSamples,chunkCrossings,peakLoaded,lastSampledStep=-1;
    private Vector2Int lastCell; private bool ready,done,legacyStart;
    private long allocatedStart,allocatedPeak; private double started,nextMemory;
    private void Append(Vector3 p,float speed)
    {
        if (path.Count>0 && Vector3.Distance(path[path.Count-1].P,p)<.01f) return;
        float s=path.Count==0 ? 0f : path[path.Count-1].S+Vector3.Distance(path[path.Count-1].P,p);
        path.Add(new Point { P=p,S=s,Speed=speed });
    }
    private void BuildRoute()
    {
        region=SessionState.GetString(NeonPhase5A2DistrictDriveValidation.RegionKey,"");
        foreach (var candidate in NeonPhase5A2RegionalRoads.Roads) if (candidate.Region==region) road=candidate;
        if (road==null || region=="Airport") throw new InvalidOperationException("Unknown district: "+region);
        Vector3 begin=road.Point(0f,496.5f), end=road.Point(1f,496.5f);
        Vector3 incoming=road.NorthEast ? Vector3.right : Vector3.left;
        Vector3 outgoing=road.NorthEast ? Vector3.back : Vector3.forward;
        Append(begin-incoming*200f,45f); Append(begin,48f);
        for (int i=1;i<=128;i++) Append(road.Point(i/128f,496.5f),48f);
        curveEnd=path[path.Count-1].S; Append(end+outgoing*250f,48f);
        Debug.Log($"PHASE5A2 DISTRICT ROUTE: region={region}; planned={path[path.Count-1].S:F1}m; start={path[0].P.ToString("F1")}; end={path[path.Count-1].P.ToString("F1")}; 128 new-curve samples");
    }
    private IEnumerator Start()
    {
        yield return null;
        car=FindFirstObjectByType<PrototypeCarController>(); streamer=FindFirstObjectByType<NeonWorldStreamer>(); body=car==null?null:car.GetComponent<Rigidbody>();
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic; var type=typeof(PrototypeCarController);
        throttle=type.GetField("throttle",flags); steering=type.GetField("steering",flags); brake=type.GetField("braking",flags); handbrake=type.GetField("handbraking",flags);
        if (car==null || body==null || streamer==null || !streamer.enabled || streamer.player!=car.transform || throttle==null || steering==null || brake==null || handbrake==null)
        { End(false,"missing original vehicle, controls or active streamer"); yield break; }
        try { BuildRoute(); } catch(Exception ex) { End(false,"route setup: "+ex.Message); yield break; }
        Application.logMessageReceived+=CaptureStreamBuild;
        originalConstraints=body.constraints; body.constraints=RigidbodyConstraints.FreezeAll;
        body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero;
        Vector3 start=path[0].P; start.y=.8f; body.position=start;
        body.rotation=Quaternion.Euler(0f,road.NorthEast ? 90f : -90f,0f);
        Physics.SyncTransforms(); last=body.position; lastCell=NeonWorldStreamer.Cell(last); started=Time.realtimeSinceStartupAsDouble;
        SetControls(0f,0f,true);
        Debug.Log($"PHASE5A2 DISTRICT SETUP: region={region}; one placement on old road, frozen until new curve and old road stream.");
        float deadline=Time.realtimeSinceStartup+120f; Vector3 midpoint=road.Point(.5f,496.5f);
        while(Time.realtimeSinceStartup<deadline && (!HasRegional(midpoint) || !HasLegacy(path[0].P))) yield return null;
        legacyStart=HasLegacy(path[0].P);
        if (!HasRegional(midpoint) || !legacyStart) { End(false,"regional or start legacy collider did not stream"); yield break; }
        Time.timeScale=1f; body.constraints=originalConstraints; body.WakeUp(); ready=true;
        allocatedStart=Profiler.GetTotalAllocatedMemoryLong(); allocatedPeak=allocatedStart; nextMemory=Time.realtimeSinceStartupAsDouble+1;
        Debug.Log($"PHASE5A2 DISTRICT RELEASE: region={region}; timeScale=1; fixedDeltaTime={Time.fixedDeltaTime}; no further pose/velocity injection");
    }
    private void CaptureStreamBuild(string condition,string trace,LogType type)
    {
        if(!condition.StartsWith("STREAM PROFILE BUILD:",StringComparison.Ordinal)) return;
        var m=Regex.Match(condition,@"buildMs=([^;]+)");
        if(m.Success && double.TryParse(m.Groups[1].Value,NumberStyles.Float,CultureInfo.CurrentCulture,out double ms)) chunkBuildMs.Add(ms);
    }
    private void FixedUpdate()
    {
        if(!ready || done || car==null || car.wheels==null) return;
        steps++; int contacts=0;
        foreach(var wheel in car.wheels) if(wheel!=null && wheel.collider!=null && wheel.collider.GetGroundHit(out _)) contacts++;
        if(contacts>=3) grounded++;
    }
    private static float Dist2(Vector3 a,Vector3 b) { float x=a.x-b.x,z=a.z-b.z; return x*x+z*z; }
    private void LateUpdate()
    {
        if(!ready || done) return;
        float frame=Time.unscaledDeltaTime*1000f; if(frame>0f && !float.IsNaN(frame)) frameMs.Add(frame);
        peakLoaded=Mathf.Max(peakLoaded,streamer.LoadedCount);
        double now=Time.realtimeSinceStartupAsDouble;
        if(now>=nextMemory) { allocatedPeak=Math.Max(allocatedPeak,Profiler.GetTotalAllocatedMemoryLong()); nextMemory=now+1; }
        Vector3 p=body.position; float delta=Mathf.Sqrt(Dist2(p,last)); if(delta>30f) { End(false,"unexpected position jump"); return; }
        travelled+=delta; last=p; Vector2Int cell=NeonWorldStreamer.Cell(p);
        if(cell!=lastCell) { chunkCrossings++; Debug.Log($"PHASE5A2 DISTRICT CELL: region={region}; {lastCell}->{cell}; pos={p.ToString("F1")}; speed={car.SpeedKmh:F1}"); lastCell=cell; }
        int begin=Mathf.Max(0,segment-2), end=Mathf.Min(path.Count-2,segment+18); float closest=float.PositiveInfinity,bestS=progress; int best=segment;
        for(int i=begin;i<=end;i++)
        {
            Vector3 a=path[i].P,d=path[i+1].P-a; d.y=0f;
            float t=d.sqrMagnitude>0f ? Mathf.Clamp01(Vector3.Dot(new Vector3(p.x-a.x,0f,p.z-a.z),d)/d.sqrMagnitude) : 0f;
            Vector3 q=a+d*t; float distance=Dist2(p,q),s=Mathf.Lerp(path[i].S,path[i+1].S,t);
            if(s<progress-2f || s>progress+Mathf.Max(5f,delta+3f) || distance>=closest) continue;
            closest=distance; bestS=s; best=i;
        }
        if(float.IsInfinity(closest)) { End(false,"route projection lost"); return; }
        progress=Mathf.Max(progress,bestS); segment=Mathf.Max(segment,best); float error=Mathf.Sqrt(closest); maxError=Mathf.Max(maxError,error);
        if(error>8f) { End(false,"vehicle left road corridor: "+error.ToString("F2")); return; }
        float speed=car.SpeedKmh; maxSpeed=Mathf.Max(maxSpeed,speed); float desiredSpeed=path[Mathf.Min(segment+1,path.Count-1)].Speed;
        for(int i=segment+1;i<path.Count && path[i].S<progress+35f;i++) desiredSpeed=Mathf.Min(desiredSpeed,path[i].Speed);
        float look=Mathf.Clamp(speed*.34f,7f,25f),desired=progress+look; int ti=segment;
        while(ti<path.Count-2 && path[ti+1].S<desired) ti++;
        float span=path[ti+1].S-path[ti].S;
        Vector3 target=Vector3.Lerp(path[ti].P,path[ti+1].P,span>.001f ? Mathf.Clamp01((desired-path[ti].S)/span) : 0f);
        Vector3 diff=target-p; diff.y=0f; float heading=Mathf.Atan2(diff.x,diff.z)*Mathf.Rad2Deg;
        float alpha=Mathf.DeltaAngle(body.rotation.eulerAngles.y,heading)*Mathf.Deg2Rad;
        float wheelAngle=Mathf.Atan2(2f*car.Wheelbase*Mathf.Sin(alpha),Mathf.Max(1f,diff.magnitude))*Mathf.Rad2Deg;
        float limit=car.maximumSteeringAngle/(1f+.00012f*speed*speed);
        SetControls(speed < desiredSpeed - 1f ? .6f : 0f,Mathf.Clamp(wheelAngle/Mathf.Max(1f,limit),-.9f,.9f),speed>desiredSpeed+2f);
        if(steps>0 && steps%15==0 && steps!=lastSampledStep)
        {
            lastSampledStep=steps; roadSamples++; if(!HasRoad(p)) missingRoad++;
            if(progress>300f && progress<curveEnd-100f && HasRegional(p)) regionalSamples++;
            if(progress>curveEnd+100f && HasLegacy(p)) legacyExitSamples++;
        }
        if(travelled>=nextReport)
        { Debug.Log($"PHASE5A2 DISTRICT PROGRESS: region={region}; travelled={travelled:F1}m; pos={p.ToString("F1")}; speed={speed:F1}; deviation={error:F2}; regionSamples={regionalSamples}; legacyExit={legacyExitSamples}; missing={missingRoad}; wheelSteps={grounded}/{steps}"); nextReport+=250f; }
        if(p.y < -5f) End(false,"vehicle fell below world");
        else if(progress>=path[path.Count-1].S-8f)
        {
            bool pass=legacyStart && travelled>=1150f && regionalSamples>=10 && legacyExitSamples>=5 && missingRoad==0 && steps>0 && grounded>=steps*.9f;
            End(pass,"reached other legacy road; new region collider and >=90% three-wheel contact required");
        }
        else if(now-started>300f) End(false,"drive timed out");
    }
    private void SetControls(float gas,float turn,bool stopping)
    { throttle.SetValue(car,gas); steering.SetValue(car,turn); brake.SetValue(car,stopping); handbrake.SetValue(car,false); }
    private static bool SurfaceAt(Vector3 p,Func<Collider,bool> predicate)
    {
        foreach(var h in Physics.RaycastAll(new Vector3(p.x,100f,p.z),Vector3.down,200f))
            if(h.collider!=null && predicate(h.collider) && Mathf.Abs(h.point.y-NeonOpenWorldRoads.RoadHeight)<.04f) return true;
        return false;
    }
    private static bool HasLegacy(Vector3 p) => SurfaceAt(p,c=>c.name.StartsWith("Roads ",StringComparison.Ordinal));
    private bool HasRegional(Vector3 p) => SurfaceAt(p,c=>c.name=="Regional road "+region);
    private static bool HasRoad(Vector3 p) => SurfaceAt(p,c=>c.name.StartsWith("Roads ",StringComparison.Ordinal) || c.name.StartsWith("Regional road ",StringComparison.Ordinal));
    private static float Percentile(List<float> values,float q)
    { if(values.Count==0) return 0f; values.Sort(); return values[Mathf.Clamp(Mathf.CeilToInt(values.Count*q)-1,0,values.Count-1)]; }
    private void End(bool pass,string why)
    {
        if(done) return; done=true; Application.logMessageReceived-=CaptureStreamBuild;
        double maxBuild=0; foreach(double ms in chunkBuildMs) maxBuild=Math.Max(maxBuild,ms);
        float p95=Percentile(frameMs,.95f),p99=Percentile(frameMs,.99f),max=frameMs.Count==0?0f:frameMs[frameMs.Count-1];
        NeonPhase5A2DistrictDriveValidation.Finish(pass,$"region={region}; {why}; travelled={travelled:F1}m; progress={progress:F1}m; maxSpeed={maxSpeed:F1}km/h; maxDeviation={maxError:F2}m; chunkCrossings={chunkCrossings}; loadedPeak={peakLoaded}; roadSamples={roadSamples}; missingRoad={missingRoad}; regionalColliderSamples={regionalSamples}; legacyStart={legacyStart}; legacyExitSamples={legacyExitSamples}; >=3WheelContact={grounded}/{steps}; elapsedReal={Time.realtimeSinceStartupAsDouble-started:F1}s; timeScale=1; editor-headless frameMs p95={p95:F2} p99={p99:F2} max={max:F2} count={frameMs.Count}; chunkBuildCount={chunkBuildMs.Count} chunkBuildMaxMs={maxBuild:F2}; UnityAllocatedStartMiB={allocatedStart/1048576f:F2} peakMiB={allocatedPeak/1048576f:F2}; not GPU/player FPS");
    }
    private void OnDestroy() { Application.logMessageReceived-=CaptureStreamBuild; }
}
#endif
