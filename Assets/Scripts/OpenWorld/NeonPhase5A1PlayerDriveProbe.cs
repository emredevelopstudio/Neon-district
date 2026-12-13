// Temporary player-only integration diagnostic. Install only under the explicit
// -neon-phase5a1-player-drive flag. Never changes PlayerPrefs or game assets.
// Validates an existing west-to-east route including four roundabout arcs;
// it does not test north/south ports, villa/tuning, or manual keyboard control.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

[DefaultExecutionOrder(10000)]
public sealed class NeonPhase5A1PlayerDriveProbe : MonoBehaviour
{
    private string screenshotFolder;
    private readonly List<string> screenshots = new List<string>();
    private bool capturedWest, capturedRoundabout, capturedEast;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "-neon-phase5a1-player-drive") < 0) return;
        // Keep this opt-in diagnostic running if another window briefly takes focus.
        // The profiler independently excludes unfocused frames from its statistics.
        Application.runInBackground = true;
        foreach (string forbidden in new[] { "-neon-player-test", "-neon-city-fps-drive", "-neon-chunk-profile", "-neon-phase4-turn", "-neon-phase43-road-drive", "-neon-city-visual-check", "-neon-phase2-visual", "-neon-phase4-photo", "-neon-phase44-photo", "-neon-phase4-lod-capture", "-neon-visual-check" })
        {
            if (Array.IndexOf(args, forbidden) < 0) continue;
            Debug.LogError("PHASE5A1 PLAYER FAIL: incompatible diagnostic flag " + forbidden);
            Application.Quit(1);
            return;
        }
        new GameObject("TEMP Phase5A1 Windows-player drive").AddComponent<NeonPhase5A1PlayerDriveProbe>();
    }
    private struct Point { public Vector3 P; public float Speed; public string Name; public float S; }
    private readonly List<Point> path=new List<Point>();
    private readonly List<float> roundMarkers=new List<float>();
    private PrototypeCarController car;
    private Rigidbody body;
    private NeonWorldStreamer streamer;
    private RigidbodyConstraints originalConstraints;
    private FieldInfo throttle,steering,brake,handbrake;
    private Vector3 last;
    private float travelled,progress,maxSpeed,maxError,nextReport=250f;
    private int segment,steps,grounded,roadSamples,missingRoad,crossings;
    private bool ready,done,startedInOld,enteredPilot,returnedOld;
    private Vector2Int previousCell;
    private double started;
    private const float RoadY=NeonPhase5ARoadNetwork.SurfaceHeight;
    private static Vector3 At(float x,float z)=>new Vector3(x,RoadY,z);

    private static NeonPhase5ARoadNetwork.Lane Lane(NeonPhase5ARoadNetwork.Network net,string name)
    { foreach(var lane in net.Lanes) if(lane.Id==name) return lane; throw new InvalidOperationException("Missing lane " + name); }
    private static Vector3 Node(NeonPhase5ARoadNetwork.Network net,string id)
    { foreach(var n in net.Nodes) if(n.Id==id) return n.Position; throw new InvalidOperationException("Missing node " + id); }
    private static List<Vector3> Trim(IReadOnlyList<Vector3> source,float trim)
    {
        float total=0; for(int i=1;i<source.Count;i++) total+=Vector3.Distance(source[i-1],source[i]);
        if(total<=2f*trim+2f) throw new InvalidOperationException("Lane too short for test route");
        var p=new List<Vector3>(); float s=0;
        for(int i=1;i<source.Count;i++)
        {
            float d=Vector3.Distance(source[i-1],source[i]), e=s+d;
            if(p.Count==0 && s<=trim && e>=trim) p.Add(Vector3.Lerp(source[i-1],source[i],(trim-s)/d));
            if(e>trim && e<total-trim) p.Add(source[i]);
            if(s<total-trim && e>=total-trim) { p.Add(Vector3.Lerp(source[i-1],source[i],(total-trim-s)/d)); break; }
            s=e;
        }
        return p;
    }
    private void Append(Vector3 p,float speed,string name)
    {
        p.y=RoadY;
        if(path.Count>0 && Vector3.Distance(path[path.Count-1].P,p)<.01f) return;
        float s=path.Count==0 ? 0f : path[path.Count-1].S+Vector3.Distance(path[path.Count-1].P,p);
        path.Add(new Point{P=p,Speed=speed,Name=name,S=s});
    }
    private void Curve(Vector3 a,Vector3 control,Vector3 b,float speed,string label)
    {
        for(int i=1;i<=12;i++) { float t=i/12f,u=1f-t; Append(u*u*a+2f*u*t*control+t*t*b,speed,label); }
    }
    private void BuildRoute()
    {
        var net=NeonPhase5AIntegration.PilotNetwork;
        string[] ids={"p5a:link:w:f:0","p5a:middle-outer:3:r:0","p5a:inner-middle:2:r:0","p5a:round-approach:2:r:0",
            "p5a:round:2:f:0","p5a:round:3:f:0","p5a:round:0:f:0","p5a:round:1:f:0",
            "p5a:round-approach:2:f:0","p5a:inner-middle:2:f:0","p5a:middle-outer:3:f:0",
            "p5a:outer-road:4:f:0","p5a:outer-road:5:f:0","p5a:outer-road:6:f:0","p5a:outer-road:7:f:0","p5a:outer-road:8:f:0","p5a:link:e:f:0"};
        var lanes=new List<NeonPhase5ARoadNetwork.Lane>(); var sliced=new List<List<Vector3>>();
        foreach(string id in ids) { var l=Lane(net,id); lanes.Add(l); sliced.Add(Trim(l.Centerline,10f)); }
        Vector3 west=Node(net,"p5a:port:w"), east=Node(net,"p5a:port:e");
        Append(At(west.x-3.5f,west.z+140f),28f,"old west start");
        Vector3 turnStart=At(west.x-3.5f,west.z+9f);
        Append(turnStart,18f,"west entrance");
        Curve(turnStart,At(west.x-3.5f,west.z-1.7f),sliced[0][0],16f,"west entrance");
        for(int i=0;i<lanes.Count;i++)
        {
            float speed=ids[i].Contains("round:") ? 19f : ids[i].Contains("outer-road") ? 42f : 28f;
            foreach(Vector3 p in sliced[i]) Append(p,speed,ids[i]);
            if(ids[i].Contains("p5a:round:")) roundMarkers.Add(path[path.Count-1].S);
            if(i+1<lanes.Count)
            {
                if(lanes[i].EndNodeId!=lanes[i+1].StartNodeId) throw new InvalidOperationException("Route is disconnected at " + ids[i]);
                Vector3 end=path[path.Count-1].P;
                Curve(end,Node(net,lanes[i].EndNodeId),sliced[i+1][0],16f,"junction " + lanes[i].EndNodeId);
            }
        }
        Vector3 exit=path[path.Count-1].P;
        Vector3 exitEnd=At(east.x+3.5f,east.z+9f);
        Curve(exit,At(east.x+3.5f,east.z-1.7f),exitEnd,16f,"east exit");
        Append(At(east.x+3.5f,east.z+140f),28f,"old east finish");
        if(path.Count<30 || path[path.Count-1].S<2000f || roundMarkers.Count!=4) throw new InvalidOperationException("Test route is shorter than 2 km or has no full roundabout.");
        Debug.Log($"PHASE5A1 ROUTE planned={path[path.Count-1].S:F1}m; points={path.Count}; 4 roundabout arcs; west legacy to east legacy; curvatures are test waypoints, not traffic AI");
    }
    private IEnumerator Start()
    {
        yield return null;
        // The game's saved display settings can override command-line size.
        // This is a diagnostic-only object, so set the requested test size
        // without changing the saved settings or the normal gameplay path.
        Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
        yield return null;
        if (Screen.width != 1920 || Screen.height != 1080)
        { End(false, "requested 1920x1080 unavailable; actual=" + Screen.width + "x" + Screen.height); yield break; }
        car=FindFirstObjectByType<PrototypeCarController>(); streamer=FindFirstObjectByType<NeonWorldStreamer>();
        body=car==null ? null : car.GetComponent<Rigidbody>();
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var type=typeof(PrototypeCarController);
        throttle=type.GetField("throttle",flags); steering=type.GetField("steering",flags); brake=type.GetField("braking",flags); handbrake=type.GetField("handbraking",flags);
        if(car==null || body==null || streamer==null || !streamer.enabled || streamer.player!=car.transform || throttle==null || steering==null || brake==null || handbrake==null)
        { End(false,"missing vehicle, active streamer, or inputs"); yield break; }
        try { BuildRoute(); }
        catch(Exception e) { End(false,"route setup: "+e.Message); yield break; }
        try
        {
            // Player data is <project>/Builds/OpenWorldWindows/<exe>_Data.
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
            screenshotFolder = Path.Combine(project, "Projektmaterial", "Vorschauen", "Phase5A1-Player-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0,8));
            if (Directory.Exists(screenshotFolder)) throw new IOException("Screenshot folder already exists");
            Directory.CreateDirectory(screenshotFolder);
            Debug.Log("PHASE5A1 PLAYER SCREENSHOTS: " + screenshotFolder + "; screenshots during physical drive");
        }
        catch (Exception e) { End(false, "unable to create screenshot folder: " + e.Message); yield break; }
        originalConstraints=body.constraints; body.constraints=RigidbodyConstraints.FreezeAll;
        body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero;
        Vector3 p=path[0].P; p.y=.8f; body.position=p; body.rotation=Quaternion.Euler(0f,180f,0f); Physics.SyncTransforms();
        last=body.position; previousCell=NeonWorldStreamer.Cell(last); startedInOld=previousCell.x==5; started=Time.realtimeSinceStartupAsDouble;
        SetControls(0f,0f,true);
        Debug.Log("PHASE5A1 DRIVE SETUP: one placement on legacy west road; vehicle frozen pending streamed pilot and road collider.");
        float deadline=Time.realtimeSinceStartup+120f;
        while(Time.realtimeSinceStartup<deadline)
        {
            var chunk=streamer.transform.Find("Chunk 06-05");
            if(chunk!=null && chunk.Find("Phase 5A streamed road network/Phase 5A road surface")!=null && RoadAt(path[0].P)) break;
            yield return null;
        }
        if(!RoadAt(path[0].P) || streamer.transform.Find("Chunk 06-05/Phase 5A streamed road network/Phase 5A road surface")==null)
        { End(false,"streamed colliders did not become ready"); yield break; }
        body.constraints=originalConstraints; body.WakeUp(); ready=true;
        Time.timeScale=1f;
        Debug.Log("PHASE5A1 PLAYER RELEASE: timeScale=1, fixedDeltaTime="+Time.fixedDeltaTime+"; no further pose/velocity injection; window="+Screen.width+"x"+Screen.height+"; focused="+Application.isFocused+"; vSync="+QualitySettings.vSyncCount+"; targetFPS="+Application.targetFrameRate);
    }
    private void FixedUpdate()
    {
        if(!ready || done || car==null || car.wheels==null) return;
        steps++; int contact=0;
        foreach(var w in car.wheels) if(w!=null && w.collider!=null && w.collider.GetGroundHit(out _)) contact++;
        if(contact>=3) grounded++;
    }
    private static float Dist2(Vector3 a,Vector3 b) { float x=a.x-b.x,z=a.z-b.z; return x*x+z*z; }
    private void LateUpdate()
    {
        if(!ready || done) return;
        Vector3 p=body.position; float delta=Mathf.Sqrt(Dist2(p,last));
        if(delta>30f) { End(false,"unexpected position jump during drive"); return; }
        travelled+=delta; last=p;
        Vector2Int cell=NeonWorldStreamer.Cell(p);
        if(cell!=previousCell) { crossings++; Debug.Log($"PHASE5A1 DRIVE CELL {previousCell} -> {cell}; pos={p.ToString("F1")}; speed={car.SpeedKmh:F1}"); previousCell=cell; }
        if(cell.x==6 && cell.y==5) enteredPilot=true;
        if(enteredPilot && p.x>2000f && Mathf.Abs(p.x-2000f)<8f) returnedOld=true;
        int start=Mathf.Max(0,segment-2), end=Mathf.Min(path.Count-2,segment+18);
        float closest=float.PositiveInfinity,bestS=progress; int best=segment;
        for(int i=start;i<=end;i++)
        {
            Vector3 a=path[i].P,b=path[i+1].P,d=b-a; d.y=0;
            float t=d.sqrMagnitude>0 ? Mathf.Clamp01(Vector3.Dot(new Vector3(p.x-a.x,0,p.z-a.z),d)/d.sqrMagnitude) : 0;
            Vector3 q=a+d*t; float distance=Dist2(p,q); float s=Mathf.Lerp(path[i].S,path[i+1].S,t);
            if(s<progress-2f || s>progress+Mathf.Max(5f,delta+3f) || distance>=closest) continue;
            closest=distance; bestS=s; best=i;
        }
        if(float.IsInfinity(closest)) { End(false,"route projection lost"); return; }
        progress=Mathf.Max(progress,bestS); segment=Mathf.Max(segment,best);
        if (enteredPilot && !capturedWest) { capturedWest=true; Capture("01-west-anschluss.png"); }
        if (path[segment].Name.Contains("p5a:round:") && !capturedRoundabout) { capturedRoundabout=true; Capture("02-kreisverkehr.png"); }
        if (returnedOld && !capturedEast) { capturedEast=true; Capture("03-ost-anschluss.png"); }
        float error=Mathf.Sqrt(closest); maxError=Mathf.Max(maxError,error);
        if(error>9f) { End(false,"vehicle left route corridor: deviation="+error.ToString("F2")); return; }
        float speed=car.SpeedKmh; maxSpeed=Mathf.Max(maxSpeed,speed);
        float targetSpeed=path[Mathf.Min(segment+1,path.Count-1)].Speed;
        // Anticipate low speed junctions before reaching their waypoints.
        for(int i=segment; i<path.Count && path[i].S<progress+35f; i++) targetSpeed=Mathf.Min(targetSpeed,path[i].Speed);
        float look=Mathf.Clamp(speed*.34f,5f,16f), desired=progress+look;
        int tIndex=segment; while(tIndex<path.Count-2 && path[tIndex+1].S<desired) tIndex++;
        float span=path[tIndex+1].S-path[tIndex].S;
        Vector3 target=Vector3.Lerp(path[tIndex].P,path[tIndex+1].P,span>.001f ? Mathf.Clamp01((desired-path[tIndex].S)/span) : 0f);
        Vector3 diff=target-p; diff.y=0f;
        float heading=Mathf.Atan2(diff.x,diff.z)*Mathf.Rad2Deg;
        float alpha=Mathf.DeltaAngle(body.rotation.eulerAngles.y,heading)*Mathf.Deg2Rad;
        float wheel=Mathf.Atan2(2f*car.Wheelbase*Mathf.Sin(alpha),Mathf.Max(1f,diff.magnitude))*Mathf.Rad2Deg;
        float limit=car.maximumSteeringAngle/(1f+.00012f*speed*speed);
        float turn=Mathf.Clamp(wheel/Mathf.Max(1f,limit),-.95f,.95f);
        SetControls(speed<targetSpeed-1f ? .60f : 0f,turn,speed>targetSpeed+2f);
        if(steps%15==0) { roadSamples++; if(!RoadAt(p)) missingRoad++; }
        if(travelled>=nextReport)
        {
            Debug.Log($"PHASE5A1 DRIVE PROGRESS: travelled={travelled:F1}m; route={progress:F1}m; planned={path[path.Count-1].S:F1}m; pos={p.ToString("F1")}; speed={speed:F1}; error={error:F2}; missing={missingRoad}; ground={grounded}/{steps}; section={path[segment].Name}");
            nextReport+=250f;
        }
        if(p.y < -5f) End(false,"vehicle fell below world");
        else if(progress>=path[path.Count-1].S-8f)
        {
            bool arcs=roundMarkers.Count==4; foreach(float marker in roundMarkers) arcs &= progress>=marker;
            bool pass=travelled>=2000f && startedInOld && enteredPilot && returnedOld && crossings>=2 && arcs && missingRoad==0 && steps>0 && grounded>=steps*.9f;
            End(pass,"reached endpoint; min 2km, four roundabout arcs, start/end on legacy, chunk transitions and >=90% three-wheel contact required");
        }
        else if(Time.realtimeSinceStartupAsDouble-started>900f) End(false,"drive timeout");
    }
    private void SetControls(float gas,float turn,bool stopping)
    { throttle.SetValue(car,gas); steering.SetValue(car,turn); brake.SetValue(car,stopping); handbrake.SetValue(car,false); }
    private static bool RoadAt(Vector3 p)
    {
        foreach(var h in Physics.RaycastAll(new Vector3(p.x,100f,p.z),Vector3.down,200f))
            if(h.collider!=null && (h.collider.name.StartsWith("Roads ",StringComparison.Ordinal) || h.collider.name=="Phase 5A road surface") && Mathf.Abs(h.point.y-NeonOpenWorldRoads.RoadHeight)<.04f) return true;
        return false;
    }
    private void Capture(string filename)
    {
        if (string.IsNullOrEmpty(screenshotFolder)) return;
        string path = Path.Combine(screenshotFolder, filename);
        if (File.Exists(path)) { Debug.LogError("PHASE5A1 PLAYER SCREENSHOT refused overwrite: " + path); return; }
        screenshots.Add(path);
        ScreenCapture.CaptureScreenshot(path);
        Debug.Log("PHASE5A1 PLAYER SCREENSHOT requested: " + path + "; position=" + body.position.ToString("F1") + "; section=" + this.path[segment].Name);
    }
    private void End(bool pass,string why)
    {
        if(done) return; done=true; ready=false;
        if (car != null && throttle != null && steering != null && brake != null && handbrake != null) SetControls(0f, 0f, true);
        int arcs=0; foreach(float m in roundMarkers) if(progress>=m) arcs++;
        string detail=$"{why}; travelled={travelled:F1}m; routeProgress={progress:F1}m; maxSpeed={maxSpeed:F1}km/h; maxDeviation={maxError:F2}m; roundArcs={arcs}/4; startedOld={startedInOld}; enteredPilot={enteredPilot}; returnedOld={returnedOld}; chunkCrossings={crossings}; roadSamples={roadSamples}; missingRoad={missingRoad}; >=3WheelContact={grounded}/{steps}; elapsedReal={Time.realtimeSinceStartupAsDouble-started:F1}s";
        StartCoroutine(FinishAfterScreenshots(pass,detail));
    }
    private IEnumerator FinishAfterScreenshots(bool pass,string detail)
    {
        // Unity writes ScreenCapture files asynchronously; wait before quitting.
        yield return new WaitForSecondsRealtime(3f);
        int available=0;
        foreach (string file in screenshots)
            if (File.Exists(file) && new FileInfo(file).Length > 2048) available++;
        bool screenshotsComplete = screenshots.Count == 3 && available == 3;
        if (!screenshotsComplete) pass=false;
        Debug.Log("PHASE5A1 PLAYER " + (pass ? "PASS: " : "FAIL: ") + detail + "; screenshots=" + available + "/3; one setup placement; original WheelColliders and automated inputs; no manual keyboard test; screenshotFolder=" + screenshotFolder);
        Application.Quit(pass ? 0 : 1);
    }
}
