#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

// Automated drives of the actual streamed world and original vehicle. Invoke
// in batch mode without -quit. Positions are set once for setup, then motion
// is produced exclusively by the original controller and WheelColliders.
[InitializeOnLoad]
public static class NeonPhase5A3ActualDriveValidation
{
    private const string Running="NeonPhase5A3ActualDrive.Running", Started="NeonPhase5A3ActualDrive.Started", Mode="NeonPhase5A3ActualDrive.Mode";
    static NeonPhase5A3ActualDriveValidation(){EditorApplication.playModeStateChanged+=State;EditorApplication.update+=CheckEntry;}
    public static void RunHighway(){Begin("highway");}
    public static void RunHighwayWest(){Begin("highway-west");}
    public static void RunMountain(){Begin("mountain");}
    public static void RunResidential(){Begin("residential");}
    public static void RunResidentialAlternative(){Begin("residential-alternative");}
    private static void Begin(string mode)
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch mode required");
        for(int i=0;i<SceneManager.sceneCount;i++)if(SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Refusing to discard dirty scene");
        if(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false))throw new InvalidOperationException("Other isolated validation active");
        foreach(string path in Directory.GetFiles("Assets","*.cs",SearchOption.AllDirectories))
        {
            string n=path.Replace('\\','/');if(n.Contains("/Editor/")||n.EndsWith("/NeonEditorTestPlayerPrefs.cs"))continue;
            string source=File.ReadAllText(path);if(!Regex.IsMatch(source,@"\bPlayerPrefs\s*\."))continue;
            if(source.Contains("using PlayerPrefs = NeonEditorTestPlayerPrefs;")&&!source.Contains("UnityEngine.PlayerPrefs"))continue;
            throw new InvalidOperationException("Unisolated PlayerPrefs in "+path);
        }
        NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
        try{EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);SessionState.SetString(Mode,mode);SessionState.SetBool(Running,true);SessionState.SetFloat(Started,(float)EditorApplication.timeSinceStartup);EditorApplication.isPlaying=true;}
        catch{Cleanup();throw;}
    }
    private static void CheckEntry(){if(SessionState.GetBool(Running,false)&&!EditorApplication.isPlaying&&EditorApplication.timeSinceStartup-SessionState.GetFloat(Started,0f)>120f)Finish(false,"playmode entry timeout");}
    private static void State(PlayModeStateChange state)
    {if(!SessionState.GetBool(Running,false))return;if(state==PlayModeStateChange.EnteredPlayMode)new GameObject("TEMP Phase5A3 real vehicle drive").AddComponent<NeonPhase5A3ActualDriveRunner>();else if(state==PlayModeStateChange.EnteredEditMode)Cleanup();}
    public static string CurrentMode=>SessionState.GetString(Mode,"");
    public static void Finish(bool pass,string detail){Debug.Log("PHASE5A3 ACTUAL DRIVE "+(pass?"PASS: ":"FAIL: ")+detail+"; automated controller input; original Rigidbody and WheelColliders; one setup placement; not keyboard driving");Cleanup();EditorApplication.Exit(pass?0:1);}
    private static void Cleanup(){Time.timeScale=1f;SessionState.SetBool(Running,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();}
}

[DefaultExecutionOrder(10000)]
public sealed class NeonPhase5A3ActualDriveRunner:MonoBehaviour
{
    private struct Waypoint{public Vector3 P;public float Speed,S;}
    private readonly List<Waypoint> path=new List<Waypoint>();
    private readonly int[] frameHistogram=new int[50001]; private int frameCount, frameOverflow; private float frameMaximum; private double nextHeartbeat; private static readonly Vector3[] HairpinMarks={new Vector3(3870,0,3170),new Vector3(3110,0,3330),new Vector3(3880,0,3500),new Vector3(3100,0,3680)};
    private PrototypeCarController car;private Rigidbody body;private NeonWorldStreamer streamer;
    private FieldInfo throttle,steering,brake,handbrake;private RigidbodyConstraints originalConstraints;
    private bool active,done,isHighway,isResidential,startedLegacy,returnedLegacy;private Vector3 previous;
    private float travelled,progress,maxSpeed,maxError,minHeight=10000f,maxHeight=-10000f,entryEnd,exitStart,exitEnd,nextReport=500f;
    private int wrongDirectionSamples,westMainSamples;private int segment,steps,grounded,missing,roadSamples,highwaySamples,mountainSamples,residentialSamples,entrySamples,exitSamples,chunkCrossings,lastSampled=-1,peakLoaded;
    private readonly bool[] hairpins=new bool[4];private Vector2Int lastCell;private double started;private long initialMemory,peakMemory;private float nextMemory;
    private static float Smooth(float t){t=Mathf.Clamp01(t);return t*t*(3f-2f*t);}
    private void Add(Vector3 p,float speed)
    {if(path.Count>0&&Vector3.Distance(path[path.Count-1].P,p)<.01f)return;float s=path.Count==0?0:path[path.Count-1].S+Vector3.Distance(path[path.Count-1].P,p);path.Add(new Waypoint{P=p,Speed=speed,S=s});}
    private void TurnSouthToEast(float cx,float cz,float r)
    {for(int i=0;i<=20;i++){float a=Mathf.PI+Mathf.PI*.5f*i/20f;Add(new Vector3(cx+Mathf.Cos(a)*r,.025f,cz+Mathf.Sin(a)*r),13f);}}
    private void TurnEastToNorth(float cx,float cz,float r)
    {for(int i=0;i<=20;i++){float a=-Mathf.PI*.5f+Mathf.PI*.5f*i/20f;Add(new Vector3(cx+Mathf.Cos(a)*r,.025f,cz+Mathf.Sin(a)*r),13f);}}
    private static float RampCenter(float x,float axis,bool before)
    {
        float a=before?axis-400f:axis+7f,b=before?axis-7f:axis+400f,t=Mathf.Clamp01((x-a)/(b-a));
        float away=before?Smooth((t-.4f)/.6f):1f-Smooth(t/.6f);
        float width=before?7f*Smooth(t*4f):7f*Smooth((1f-t)*4f);
        return NeonPhase5A3Highway.CenterZ(x)-(NeonPhase5A3Highway.Edge+160f*away+width*.5f);
    }
    private void BuildHighway()
    {
        const float entry=-2000f,exit=1000f;float startX=entry-3.5f,ramStart=entry+7f;
        float entryZ=RampCenter(ramStart,entry,false);
        Add(new Vector3(startX,.025f,entryZ+60f),20f);Add(new Vector3(startX,.025f,entryZ+10.5f),13f);
        TurnSouthToEast(ramStart,entryZ+10.5f,10.5f);
        for(int i=1;i<=79;i++)
        {
            float t=i/79f,x=Mathf.Lerp(entry+7f,entry+400f,t),z=RampCenter(x,entry,false);
            float blend=Smooth((t-.60f)/.28f);z=Mathf.Lerp(z,NeonPhase5A3Highway.LanePoint(x,-1,1).z,blend);
            Add(new Vector3(x,.025f,z),t<.1f?20f:35f);
        }
        entryEnd=path[path.Count-1].S;
        for(float x=entry+410f;x<=exit-400f;x+=10f)
            Add(NeonPhase5A3Highway.LanePoint(x,-1,1),x>exit-600f?40f:75f);
        exitStart=path[path.Count-1].S;
        for(int i=1;i<=79;i++)
        {
            float t=i/79f,x=Mathf.Lerp(exit-400f,exit-7f,t),z=RampCenter(x,exit,true);
            float blend=Smooth((t-.02f)/.30f);z=Mathf.Lerp(NeonPhase5A3Highway.LanePoint(x,-1,1).z,z,blend);
            Add(new Vector3(x,.025f,z),t>.90f?15f:35f);
        }
        exitEnd=path[path.Count-1].S;float zExit=RampCenter(exit-7f,exit,true);
        TurnEastToNorth(exit-7f,zExit+10.5f,10.5f);
        Add(new Vector3(exit+3.5f,.025f,zExit+80f),20f);
    }
    // Mirror the proven eastbound itinerary about the two interchange axes.
    // Recalculate Z against the local motorway centreline: the alignment curves.
    private void BuildHighwayWest()
    {
        BuildHighway();
        var east=new List<Waypoint>(path);
        int entryIndex=east.FindIndex(p=>p.S>=entryEnd-.001f);
        int exitStartIndex=east.FindIndex(p=>p.S>=exitStart-.001f);
        int exitEndIndex=east.FindIndex(p=>p.S>=exitEnd-.001f);
        if(entryIndex<0||exitStartIndex<0||exitEndIndex<0)throw new InvalidOperationException("Missing highway route milestones");
        path.Clear();
        for(int i=0;i<east.Count;i++)
        {
            Vector3 old=east[i].P;float x=-1000f-old.x;
            Vector3 mirrored=new Vector3(x,old.y,NeonPhase5A3Highway.CenterZ(x)+NeonPhase5A3Highway.CenterZ(old.x)-old.z);
            Add(mirrored,east[i].Speed);
            if(i==entryIndex)entryEnd=path[path.Count-1].S;
            if(i==exitStartIndex)exitStart=path[path.Count-1].S;
            if(i==exitEndIndex)exitEnd=path[path.Count-1].S;
        }
    }
    private static NeonPhase5ARoadNetwork.Lane ResidentialLane(NeonPhase5ARoadNetwork.Network net,string id)
    {foreach(var lane in net.Lanes)if(lane.Id==id)return lane;throw new InvalidOperationException("Missing residential lane "+id);}
    private static Vector3 ResidentialNode(NeonPhase5ARoadNetwork.Network net,string id)
    {foreach(var node in net.Nodes)if(node.Id==id)return node.Position;throw new InvalidOperationException("Missing residential node "+id);}
    private static List<Vector3> TrimLane(IReadOnlyList<Vector3> points,float trim)
    {
        float total=0;for(int i=1;i<points.Count;i++)total+=Vector3.Distance(points[i-1],points[i]);
        if(total<2*trim+2)throw new InvalidOperationException("Residential lane too short");
        var result=new List<Vector3>();float d0=0;
        for(int i=1;i<points.Count;i++)
        {
            float step=Vector3.Distance(points[i-1],points[i]),d1=d0+step;
            if(result.Count==0&&d0<=trim&&d1>=trim)result.Add(Vector3.Lerp(points[i-1],points[i],(trim-d0)/step));
            if(d1>trim&&d1<total-trim)result.Add(points[i]);
            if(d0<total-trim&&d1>=total-trim){result.Add(Vector3.Lerp(points[i-1],points[i],(total-trim-d0)/step));break;}d0=d1;
        }
        return result;
    }
    private void AddCurve(Vector3 a,Vector3 control,Vector3 b)
    {for(int i=1;i<=16;i++){float t=i/16f,u=1-t;Add(u*u*a+2*u*t*control+t*t*b,15f);}}
    private void BuildResidential(bool alternative)
    {
        var net=NeonPhase5A3ResidentialRoads.Network;
        string[] ids=alternative
            ? new[]{"p5a3:res:west:f:0","p5a3:res:left:r:0","p5a3:res:diagonal:f:0","p5a3:res:east:f:0"}
            : new[]{"p5a3:res:west:f:0","p5a3:res:upper:f:0","p5a3:res:east:f:0"};
        var lanes=new List<NeonPhase5ARoadNetwork.Lane>();var samples=new List<List<Vector3>>();
        foreach(string id in ids){var lane=ResidentialLane(net,id);lanes.Add(lane);samples.Add(TrimLane(lane.Centerline,10f));}
        Vector3 west=ResidentialNode(net,"p5a3:res:w"),east=ResidentialNode(net,"p5a3:res:e");
        Vector3 initial=new Vector3(west.x-10.5f,.025f,west.z+80f),turn=new Vector3(west.x-10.5f,.025f,west.z+10f);
        Add(initial,24f);Add(turn,15f);AddCurve(turn,new Vector3(west.x-10.5f,.025f,west.z-1.7f),samples[0][0]);
        for(int i=0;i<lanes.Count;i++)
        {
            foreach(Vector3 point in samples[i])Add(point,24f);
            if(i+1<lanes.Count)
            {
                if(lanes[i].EndNodeId!=lanes[i+1].StartNodeId)throw new InvalidOperationException("Disconnected residential route");
                AddCurve(path[path.Count-1].P,ResidentialNode(net,lanes[i].EndNodeId),samples[i+1][0]);
            }
        }
        exitEnd=path[path.Count-1].S;Vector3 target=new Vector3(east.x+10.5f,.025f,east.z+10f);
        AddCurve(path[path.Count-1].P,new Vector3(east.x+10.5f,.025f,east.z-1.7f),target);
        Add(new Vector3(east.x+10.5f,.025f,east.z+80f),24f);
    }
    private void BuildMountain()
    {
        Vector3[] lane=NeonPhase5A3MountainRoad.GetLane(true);float entryZ=lane[0].z;
        Add(new Vector3(2996.5f,.025f,entryZ+60f),20f);Add(new Vector3(2996.5f,.025f,entryZ+10.5f),13f);
        TurnSouthToEast(3007f,entryZ+10.5f,10.5f);
        for(int i=1;i<lane.Length;i++)
        {
            if(lane[i].x<3007f||lane[i].x>3993f)continue;
            Vector3 a=lane[Mathf.Max(0,i-1)],b=lane[Mathf.Min(lane.Length-1,i+1)],v=(b-a).normalized;
            Vector3 aa=lane[Mathf.Max(0,i-2)],bb=lane[Mathf.Min(lane.Length-1,i+2)],w=(bb-aa).normalized;
            float speed=Mathf.Abs(v.x)<.97f&&Mathf.Abs(v.z)>.08f?25f:42f;
            Add(lane[i],speed);
        }
        exitEnd=path[path.Count-1].S;float endZ=lane[lane.Length-1].z;
        TurnEastToNorth(3993f,endZ+10.5f,10.5f);Add(new Vector3(4003.5f,.025f,endZ+80f),20f);
    }
    private IEnumerator Start()
    {
        yield return null;bool west=NeonPhase5A3ActualDriveValidation.CurrentMode=="highway-west";isHighway=west||NeonPhase5A3ActualDriveValidation.CurrentMode=="highway";isResidential=NeonPhase5A3ActualDriveValidation.CurrentMode=="residential"||NeonPhase5A3ActualDriveValidation.CurrentMode=="residential-alternative";
        car=FindFirstObjectByType<PrototypeCarController>();streamer=FindFirstObjectByType<NeonWorldStreamer>();body=car==null?null:car.GetComponent<Rigidbody>();
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;var type=typeof(PrototypeCarController);
        throttle=type.GetField("throttle",flags);steering=type.GetField("steering",flags);brake=type.GetField("braking",flags);handbrake=type.GetField("handbraking",flags);
        if(car==null||body==null||streamer==null||!streamer.enabled||streamer.player!=car.transform||throttle==null||steering==null||brake==null||handbrake==null){End(false,"missing vehicle, streamer or input");yield break;}
        try{if(west)BuildHighwayWest();else if(isHighway)BuildHighway();else if(isResidential)BuildResidential(NeonPhase5A3ActualDriveValidation.CurrentMode=="residential-alternative");else BuildMountain();}catch(Exception ex){End(false,"route setup: "+ex.Message);yield break;}
        if(path.Count<10){End(false,"route has too few points");yield break;}
        originalConstraints=body.constraints;body.constraints=RigidbodyConstraints.FreezeAll;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
        body.position=path[0].P+Vector3.up*.8f;body.rotation=Quaternion.Euler(0,west?0:180,0);Physics.SyncTransforms();previous=body.position;lastCell=NeonWorldStreamer.Cell(previous);started=Time.realtimeSinceStartupAsDouble;
        SetControls(0,0,true);Debug.Log($"PHASE5A3 DRIVE SETUP: mode={(isHighway?"highway":isResidential?"residential":"mountain")}; route={path[path.Count-1].S:F1}m; one start placement on existing road");
        float deadline=Time.realtimeSinceStartup+120f;
        while(Time.realtimeSinceStartup<deadline&&!RoadAt(path[0].P,"Roads ",1f))yield return null;
        startedLegacy=RoadAt(path[0].P,"Roads ",1f);if(!startedLegacy){End(false,"initial legacy road did not load");yield break;}
        Time.timeScale=isHighway?1f:2f;body.constraints=originalConstraints;body.WakeUp();active=true;initialMemory=peakMemory=Profiler.GetTotalAllocatedMemoryLong();nextMemory=Time.realtimeSinceStartup+1f;
        Debug.Log($"PHASE5A3 DRIVE RELEASE: mode={(isHighway?"highway":isResidential?"residential":"mountain")}; timeScale={Time.timeScale}; fixedDeltaTime={Time.fixedDeltaTime}; no further pose/velocity injection");
    }
    private void FixedUpdate()
    {
        if(!active||done||car==null||car.wheels==null)return;steps++;int count=0;
        foreach(var w in car.wheels)if(w!=null&&w.collider!=null&&w.collider.GetGroundHit(out _))count++;
        if(count>=3)grounded++;
    }
    private static float Dist2(Vector3 a,Vector3 b){float x=a.x-b.x,z=a.z-b.z;return x*x+z*z;}
    private void LateUpdate()
    {
        if(!active||done)return;float f=Time.unscaledDeltaTime*1000f;if(f>0&&!float.IsNaN(f)&&!float.IsInfinity(f))RecordFrame(f);
        if(Time.realtimeSinceStartup>=nextMemory){peakMemory=Math.Max(peakMemory,Profiler.GetTotalAllocatedMemoryLong());nextMemory=Time.realtimeSinceStartup+1f;}
        if(Time.realtimeSinceStartupAsDouble>=nextHeartbeat){nextHeartbeat=Time.realtimeSinceStartupAsDouble+30;Debug.Log($"PHASE5A3 DRIVE HEARTBEAT: mode={(isHighway?"highway":isResidential?"residential":"mountain")}; real={Time.realtimeSinceStartupAsDouble-started:F1}s; progress={progress:F1}m; allocatedMiB={Profiler.GetTotalAllocatedMemoryLong()/1048576f:F2}; frameSamples={frameCount}");}
        peakLoaded=Mathf.Max(peakLoaded,streamer.LoadedCount);Vector3 p=body.position;float delta=Mathf.Sqrt(Dist2(p,previous));if(delta>30f){End(false,"unexpected position jump");return;}travelled+=delta;previous=p;
        Vector2Int cell=NeonWorldStreamer.Cell(p);if(cell!=lastCell){chunkCrossings++;Debug.Log($"PHASE5A3 DRIVE CELL {lastCell}->{cell}; mode={(isHighway?"highway":isResidential?"residential":"mountain")}; speed={car.SpeedKmh:F1}; p={p.ToString("F1")}");lastCell=cell;}
        int begin=Mathf.Max(0,segment-2),end=Mathf.Min(path.Count-2,segment+20),best=segment;float nearest=float.PositiveInfinity,bestS=progress;Vector3 roadPosition=path[segment].P;
        for(int i=begin;i<=end;i++)
        {
            Vector3 a=path[i].P,d=path[i+1].P-a;d.y=0f;float t=d.sqrMagnitude>.0001f?Mathf.Clamp01(Vector3.Dot(new Vector3(p.x-a.x,0,p.z-a.z),d)/d.sqrMagnitude):0f;
            Vector3 q=Vector3.Lerp(path[i].P,path[i+1].P,t);float distance=Dist2(p,q),s=Mathf.Lerp(path[i].S,path[i+1].S,t);
            if(s<progress-2f||s>progress+Mathf.Max(5f,delta+3f)||distance>=nearest)continue;nearest=distance;bestS=s;best=i;roadPosition=q;
        }
        if(float.IsInfinity(nearest)){End(false,"route projection lost");return;}progress=Mathf.Max(progress,bestS);segment=Mathf.Max(segment,best);
        float error=Mathf.Sqrt(nearest);maxError=Mathf.Max(maxError,error);if(error>8f){End(false,"left planned road corridor: "+error.ToString("F2"));return;}
        maxSpeed=Mathf.Max(maxSpeed,car.SpeedKmh);minHeight=Mathf.Min(minHeight,p.y);maxHeight=Mathf.Max(maxHeight,p.y);
        float desiredSpeed=path[Mathf.Min(segment+1,path.Count-1)].Speed;
        for(int i=segment+1;i<path.Count&&path[i].S<progress+45f;i++)desiredSpeed=Mathf.Min(desiredSpeed,path[i].Speed);
        float look=Mathf.Clamp(car.SpeedKmh*.34f,6f,25f),targetS=progress+look;int ti=segment;while(ti<path.Count-2&&path[ti+1].S<targetS)ti++;
        float span=path[ti+1].S-path[ti].S;Vector3 target=Vector3.Lerp(path[ti].P,path[ti+1].P,span>.001f?Mathf.Clamp01((targetS-path[ti].S)/span):0f);
        Vector3 difference=target-p;difference.y=0;float heading=Mathf.Atan2(difference.x,difference.z)*Mathf.Rad2Deg;
        float alpha=Mathf.DeltaAngle(body.rotation.eulerAngles.y,heading)*Mathf.Deg2Rad;float wheel=Mathf.Atan2(2f*car.Wheelbase*Mathf.Sin(alpha),Mathf.Max(1f,difference.magnitude))*Mathf.Rad2Deg;
        float limit=car.maximumSteeringAngle/(1f+.00012f*car.SpeedKmh*car.SpeedKmh);
        SetControls(car.SpeedKmh<desiredSpeed-1f?.6f:0f,Mathf.Clamp(wheel/Mathf.Max(1f,limit),-.9f,.9f),car.SpeedKmh>desiredSpeed+2f);
        if(steps>0&&steps%15==0&&steps!=lastSampled)
        {
            lastSampled=steps;roadSamples++;Vector3 actualSample=new Vector3(p.x,roadPosition.y,p.z);bool any=RoadAt(actualSample,"Roads ",1.2f)||RoadAt(actualSample,isHighway?"Motorway carriageways":isResidential?"Phase 5A road surface":"Mountain roadway",1.2f);if(!any)missing++;
            if(isHighway&&RoadAt(actualSample,"Motorway carriageways",1.2f))
            {highwaySamples++;if(progress<entryEnd)entrySamples++;if(progress>=exitStart&&progress<=exitEnd)exitSamples++;if(NeonPhase5A3ActualDriveValidation.CurrentMode=="highway-west"&&progress>entryEnd+10f&&progress<exitStart-10f){westMainSamples++;if(p.z<=NeonPhase5A3Highway.CenterZ(p.x))wrongDirectionSamples++;}}
            if(!isHighway&&!isResidential&&RoadAt(actualSample,"Mountain roadway",1.2f))mountainSamples++;
            if(isResidential&&ResidentialAt(actualSample))residentialSamples++;
            if(progress>exitEnd&&RoadAt(actualSample,"Roads ",1.2f))returnedLegacy=true;
        }
        if(!isHighway&&!isResidential)
        {
            Vector3[] marks=HairpinMarks;
            for(int i=0;i<marks.Length;i++)if((i==0||hairpins[i-1])&&Dist2(p,marks[i])<25f*25f)hairpins[i]=true;
        }
        if(travelled>=nextReport){Debug.Log($"PHASE5A3 DRIVE PROGRESS: mode={(isHighway?"highway":isResidential?"residential":"mountain")}; distance={travelled:F1}; route={progress:F1}; speed={car.SpeedKmh:F1}; position={p.ToString("F1")}; missing={missing}; wheelSteps={grounded}/{steps}; entry={entrySamples}; highway={highwaySamples}; exit={exitSamples}; mountain={mountainSamples}");nextReport+=500f;}
        if(p.y< -5f){End(false,"vehicle below world");return;}
        if(progress>=path[path.Count-1].S-7f)
        {
            bool pass=startedLegacy&&returnedLegacy&&missing==0&&steps>0&&grounded>=steps*.9f;
            if(isHighway){pass&=travelled>2800f&&chunkCrossings>=2&&entrySamples>=5&&exitSamples>=5&&highwaySamples>=40;if(NeonPhase5A3ActualDriveValidation.CurrentMode=="highway-west")pass&=westMainSamples>=40&&wrongDirectionSamples==0;}
            else if(isResidential)pass&=travelled>800f&&residentialSamples>=40;
            else pass&=travelled>4000f&&mountainSamples>=40&&hairpins[0]&&hairpins[1]&&hairpins[2]&&hairpins[3]&&maxHeight-minHeight>65f&&p.y<20f;
            End(pass,"reached other legacy road");return;
        }
        if(Time.realtimeSinceStartupAsDouble-started>1000){End(false,"drive timeout");return;}
    }
    private static bool ResidentialAt(Vector3 p)
    {
        foreach(var hit in Physics.RaycastAll(new Vector3(p.x,p.y+3f,p.z),Vector3.down,8f))
            if(hit.collider!=null&&hit.collider.name=="Phase 5A road surface"&&hit.collider.transform.parent!=null&&hit.collider.transform.parent.name=="Phase 5A3 residential roads"&&Mathf.Abs(hit.point.y-p.y)<1.2f)return true;
        return false;
    }
    private static bool RoadAt(Vector3 p,string prefix,float tolerance)
    {foreach(var hit in Physics.RaycastAll(new Vector3(p.x,p.y+3f,p.z),Vector3.down,8f))if(hit.collider!=null&&hit.collider.name.StartsWith(prefix,StringComparison.Ordinal)&&Mathf.Abs(hit.point.y-p.y)<tolerance)return true;return false;}
    private void SetControls(float gas,float turn,bool stop){throttle.SetValue(car,gas);steering.SetValue(car,turn);brake.SetValue(car,stop);handbrake.SetValue(car,false);}
    private void RecordFrame(float ms){frameCount++;frameMaximum=Mathf.Max(frameMaximum,ms);if(ms>=5000f){frameHistogram[50000]++;frameOverflow++;}else frameHistogram[Mathf.Clamp(Mathf.FloorToInt(ms*10f),0,49999)]++;}
    private float Percentile(float q){if(frameCount==0)return 0f;int target=Mathf.CeilToInt(frameCount*q),sum=0;for(int i=0;i<frameHistogram.Length;i++){sum+=frameHistogram[i];if(sum>=target)return i==50000?frameMaximum:(i+1)*.1f;}return frameMaximum;}
    private void End(bool pass,string reason)
    {
        if(done)return;done=true;float p95=Percentile(.95f),p99=Percentile(.99f),max=frameMaximum;
        NeonPhase5A3ActualDriveValidation.Finish(pass,$"mode={NeonPhase5A3ActualDriveValidation.CurrentMode}; {reason}; distance={travelled:F1}m; route={progress:F1}m; speedMax={maxSpeed:F1}km/h; deviationMax={maxError:F2}m; vehicleHeightMin={minHeight:F2}m max={maxHeight:F2}m; entrySamples={entrySamples}; highwaySamples={highwaySamples}; westMainSamples={westMainSamples}; wrongDirectionSamples={wrongDirectionSamples}; exitSamples={exitSamples}; mountainSamples={mountainSamples}; residentialSamples={residentialSamples}; hairpins={Convert.ToInt32(hairpins[0])}{Convert.ToInt32(hairpins[1])}{Convert.ToInt32(hairpins[2])}{Convert.ToInt32(hairpins[3])}; startedLegacy={startedLegacy}; returnedLegacy={returnedLegacy}; chunkCrossings={chunkCrossings}; roadSamples={roadSamples}; missing={missing}; >=3WheelContact={grounded}/{steps}; loadedPeak={peakLoaded}; timeScale={Time.timeScale}; elapsedReal={Time.realtimeSinceStartupAsDouble-started:F1}s; headlessEditorFrameMs p95Upper={p95:F2} p99Upper={p99:F2} max={max:F2} samples={frameCount} overflowAbove5000ms={frameOverflow}; histogramResolutionMs=0.1; unityAllocatedMiB start={initialMemory/1048576f:F2} peak={peakMemory/1048576f:F2}; no player/GPU FPS");
    }
}
#endif
