#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Independent acceptance checks. Driving tests submit input to the production
// controller; no physics tuning, pose correction or rail following is permitted.
[InitializeOnLoad]
public static class NeonRingValidation
{
    const string Active = "NeonRing.Validation.Active";
    const string Mode = "NeonRing.Validation.Mode";
    const string Vehicle = "NeonRing.Validation.Vehicle";
    static NeonRingValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Geometry()
    {
        var root = new GameObject("Neon Ring geometric acceptance");
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var asphalt = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/asphalt_02.mat");
            Require(asphalt != null, "PBR asphalt missing");
            var course = new GameObject("Course");course.transform.SetParent(root.transform);
            var ring = course.AddComponent<NeonRingCircuit>(); ring.Build(asphalt);
            var environment=course.AddComponent<NeonRingEnvironment>(); environment.Build(ring);
            var ground = AssetDatabase.LoadAssetAtPath<Material>("Assets/NeonDistrictPrototype/MaterialsV4/grass005.mat");
            for (int z=0;z<=3;z++) for(int x=8;x<=9;x++)
            {
                var tile = new GameObject("Acceptance world " + x + " " + z);tile.transform.SetParent(root.transform);
                OpenWorldLandscape.Generate(tile.transform,x,z,ground);
                NeonOpenWorldRoads.BuildChunk(tile.transform,x,z,asphalt,asphalt);
            }
            Physics.SyncTransforms();
            NeonRingCoreValidation.ValidateAccessAndPit();
            Require(environment.ForestSourceVertexCount>1000 && environment.TreeCount>=100 && environment.InstancedTreeCount>=800,"real forest meshes or placements unavailable");
            float length=NeonRingCircuit.Length, maxGrade=0,maxBend=0,maxEdgeGrade=0,maxGap=0;
            int rays=0,obstacles=0; var collisions=new List<string>();
            Require(length>=6000 && length<=7000,"length "+length);
            Require(Mathf.Abs(NeonRingCircuit.RoadWidth-13f)<.01f,"road width");
            for(float s=0;s<length;s+=2f)
            {
                Vector3 p=NeonRingCircuit.Point(s), q=NeonRingCircuit.Point(s+2f);
                maxGrade=Mathf.Max(maxGrade,Mathf.Abs(q.y-p.y)/new Vector2(q.x-p.x,q.z-p.z).magnitude);
                maxBend=Mathf.Max(maxBend,Vector3.Angle(NeonRingCircuit.Forward(s),NeonRingCircuit.Forward(s+2)));
                Require(Mathf.Abs(p.x)<4990 && Mathf.Abs(p.z)<4990,"outside 10km world");
                Require(Mathf.Abs(p.x)>1100 || Mathf.Abs(p.z)>1100,"inside city");
                foreach(float lateral in new[]{-5.5f,0,5.5f})
                {
                    Vector3 a=NeonRingCircuit.Surface(s,lateral),b=NeonRingCircuit.Surface(s+2,lateral);
                    maxEdgeGrade=Mathf.Max(maxEdgeGrade,Mathf.Abs(a.y-b.y)/new Vector2(a.x-b.x,a.z-b.z).magnitude);
                    var hits=Physics.RaycastAll(a+Vector3.up*.6f,Vector3.down,1.2f,~0,QueryTriggerInteraction.Ignore);
                    bool support=false;
                    foreach(var hit in hits)
                    {
                        if(hit.collider.GetComponentInParent<NeonRingCircuit>()!=null && Mathf.Abs(hit.point.y-a.y)<.05f) {support=true;maxGap=Mathf.Max(maxGap,Mathf.Abs(hit.point.y-a.y));}
                        else if(hit.point.y>a.y+.05f && collisions.Count<30) collisions.Add($"above road s={s:F0} lateral={lateral} collider={hit.collider.name} delta={hit.point.y-a.y:F2}");
                    }
                    Require(support,$"missing road support at {s:F1}/{lateral}");rays++;
                }
                foreach(var hit in Physics.OverlapBox(p+Vector3.up*1.1f,new Vector3(.95f,.65f,1.8f),Quaternion.LookRotation(NeonRingCircuit.Forward(s)),~0,QueryTriggerInteraction.Ignore))
                {
                    // The course surface is below this box; any overlapping
                    // static object is a real obstruction, including own props.
                    obstacles++;if(collisions.Count<30)collisions.Add($"obstruction s={s:F0} {hit.name}");
                }
            }
            Require(maxGrade<.04f,"center gradient "+maxGrade);
            Require(maxEdgeGrade<.04f,"edge gradient "+maxEdgeGrade);
            Require(Vector3.Distance(NeonRingCircuit.Point(0),NeonRingCircuit.Point(length))<.001f,"closure gap");
            Require(Vector3.Angle(NeonRingCircuit.Forward(0),NeonRingCircuit.Forward(length))<.01f,"closure tangent");
            Require(collisions.Count==0,string.Join("; ",collisions));
            // The original city roads stay navigable under every crossing.
            int underpassRays=0;
            foreach(float z in new[]{-4000f,-3000f})for(float x=4020;x<4980;x+=2)
            {
                Require(Physics.Raycast(new Vector3(x,1,z),Vector3.down,out var hit,2,~0,QueryTriggerInteraction.Ignore),"old road missing");
                Require(Mathf.Abs(hit.point.y)<.15f,"old road raised or covered");
                if(Physics.Raycast(new Vector3(x,.2f,z),Vector3.up,out var ceiling,4.8f,~0,QueryTriggerInteraction.Ignore))throw new Exception("underpass clearance "+ceiling.collider.name+" "+x+","+z);
                underpassRays++;
            }
            int meshCount=root.GetComponentsInChildren<MeshFilter>().Length;
            Debug.Log($"NEON RING GEOMETRY PASS length={length:F2}m width=13m maxGrade={maxGrade*100:F3}% maxEdgeGrade={maxEdgeGrade*100:F3}% maxHeadingChangePer2m={maxBend:F3}deg rays={rays} surfaceError={maxGap:F4}m obstacles={obstacles} oldRoadRays={underpassRays} meshes={meshCount} testMs={watch.ElapsedMilliseconds}");
            UnityEngine.Object.DestroyImmediate(root);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogError("NEON RING GEOMETRY FAIL "+e);UnityEngine.Object.DestroyImmediate(root);EditorApplication.Exit(1);}
    }
    public static void Entry()=>Prepare("entry");
    public static void Lap80()=>Prepare("lap80");
    public static void Lap100()=>Prepare("lap100");
    public static void Speed()=>Prepare("speed");
    public static void SpeedE92()=>Prepare("speed","bmw");
    public static void SpeedC63()=>Prepare("speed","c63_coupe");
    public static void SpeedG82()=>Prepare("speed","bmw_m4_g82");
    public static void SpeedSVJ()=>Prepare("speed","lamborghini_svj");
    public static void Access()=>Prepare("access");
    public static void Photos()=>Prepare("photos");
    public static void RenderPerformance()=>Prepare("render");
    static void Prepare(string mode, string vehicle="bmw_m4_f82")
    {
        if(SessionState.GetBool(NeonEditorTestPlayerPrefs.IsolationKey,false))throw new Exception("test already armed");
        NeonEditorTestPlayerPrefs.ClearMemory();SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,true);
        NeonEditorTestPlayerPrefs.SetString("NeonDistrict.Garage.ActiveVehicle.v1",vehicle);
        SessionState.SetString(Vehicle,vehicle);SessionState.SetString(Mode,mode);SessionState.SetBool(Active,true);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath,OpenSceneMode.Single);EditorApplication.isPlaying=true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Active,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode)
        {
            var driver=new GameObject("Neon Ring acceptance driver").AddComponent<NeonRingValidationDriver>();
            driver.Mode=SessionState.GetString(Mode,"lap80");driver.VehicleId=SessionState.GetString(Vehicle,"bmw_m4_f82");
        }
        if(state==PlayModeStateChange.EnteredEditMode)Cleanup();
    }
    public static void Cleanup(){Time.timeScale=1;SessionState.SetBool(Active,false);SessionState.SetBool(NeonEditorTestPlayerPrefs.IsolationKey,false);NeonEditorTestPlayerPrefs.ClearMemory();}
    public static void Require(bool okay,string reason){if(!okay)throw new Exception(reason);}
}
[DefaultExecutionOrder(10000)]
public sealed class NeonRingValidationDriver:MonoBehaviour
{
    public string Mode, VehicleId;
    PrototypeCarController car;Rigidbody body;NeonWorldStreamer streamer;
    FieldInfo throttle,steering,braking,handbrake;
    float previous,progress,target,releaseAt,startAt,maxSpeed,minSpeed=999,maxDeviation,maxTilt,minClearance=999;
    int steps,grounded3,airRun,maxAirRun,scenario;bool ready,released,done;
    double wallStart,nextLog;readonly List<float> frameTimes=new List<float>();readonly HashSet<Vector2Int> cells=new HashSet<Vector2Int>();
    IEnumerator Start()
    {
        yield return null;Time.timeScale=Mode=="photos" || Mode=="render"?1:2;
        car=FindFirstObjectByType<PrototypeCarController>();body=car.GetComponent<Rigidbody>();streamer=FindFirstObjectByType<NeonWorldStreamer>();
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        throttle=typeof(PrototypeCarController).GetField("throttle",flags);steering=typeof(PrototypeCarController).GetField("steering",flags);
        braking=typeof(PrototypeCarController).GetField("braking",flags);handbrake=typeof(PrototypeCarController).GetField("handbraking",flags);
        yield return new WaitForSeconds(1);
        try
        {
            if(Mode=="entry") { NeonRingIntegrationValidation.RunSessionChecks(car); Finish(true,"entrance teleport and session choices verified"); yield break; }
            if(Mode=="lap80")NeonRingIntegrationValidation.RunSessionChecks(car);
            var selection=car.GetComponent<VillaVehicleSelection>(); if(selection.ActiveVehicleId!=VehicleId){NeonRingValidation.Require(selection.BeginRaceSelection() && selection.TrySelectRaceVehicle(VehicleId,FindFirstObjectByType<GarageVehicleCollection>()),"Vehicle selection failed: "+VehicleId);} NeonRingValidation.Require(selection.ActiveVehicleId==VehicleId,"Vehicle not active: "+VehicleId);
            car.EngineRunning=true;body.constraints=RigidbodyConstraints.None;wallStart=Time.realtimeSinceStartupAsDouble;
            BeginScenario();
            if(Mode.StartsWith("lap")){ var session=car.GetComponent<NeonRingSession>();NeonRingValidation.Require(session!=null && session.StartSession(true),"timed session unavailable"); }
        }
        catch(Exception e){Finish(false,e.ToString());yield break;}
        bool drivingReady=ready;ready=false;var savedConstraints=body.constraints;body.constraints=RigidbodyConstraints.FreezeAll;
        var loadingSession=car.GetComponent<NeonRingSession>();bool sessionEnabled=loadingSession!=null && loadingSession.enabled;if(loadingSession!=null)loadingSession.enabled=false;
        int loadFrames=0;while((NeonRingRuntime.Instance==null || !NeonRingRuntime.Instance.EnvironmentReady) && loadFrames++<1200)yield return null;
        if(NeonRingRuntime.Instance==null || !NeonRingRuntime.Instance.EnvironmentReady){Finish(false,"staged environment did not complete");yield break;}
        body.constraints=savedConstraints;if(loadingSession!=null)loadingSession.enabled=sessionEnabled;ready=drivingReady;releaseAt=Time.time+2f;
        if(Mode=="photos" || Mode=="render")
        {
            ready=false;body.constraints=RigidbodyConstraints.FreezeAll;
            var load=typeof(NeonWorldStreamer).GetMethod("Build",BindingFlags.Instance|BindingFlags.NonPublic);var loaded=(System.Collections.IDictionary)typeof(NeonWorldStreamer).GetField("loaded",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(streamer);for(int z=0;z<=3;z++)for(int x=8;x<=9;x++){if(!loaded.Contains(new Vector2Int(x,z)))load.Invoke(streamer,new object[]{x,z});yield return null;}
            for(int i=0;i<50;i++)yield return null;
            try{NeonRingValidation.Require(NeonRingRuntime.Instance!=null && NeonRingRuntime.Instance.Circuit!=null,"streaming did not load circuit for camera");Debug.Log("NEON RING PHOTO STATE body="+body.position+" stream="+streamer.player.position+" chunks="+streamer.LoadedCount);}catch(Exception e){Finish(false,e.ToString());}
            if(done)yield break;
            yield return RunChecked(Capture());if(done)yield break;
            if(Mode=="render")yield return RunChecked(RenderBenchmark());
            Finish(true,"rendered actual open-world scene");
        }
    }
    void BeginScenario()
    {
        if(Mode=="access"){BeginAccess();return;}
        float s=Mode=="speed"?120:NeonRingCircuit.Length-15;
        body.position=NeonRingCircuit.Point(s)+Vector3.up*.8f;body.rotation=Quaternion.LookRotation(NeonRingCircuit.Forward(s));
        body.linearVelocity=body.angularVelocity=Vector3.zero;body.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();car.ClearDriverInput();
        previous=s;progress=0;steps=grounded3=airRun=maxAirRun=0;maxSpeed=maxDeviation=maxTilt=0;minSpeed=999;
        target=Mode=="lap100"?100:80;if(Mode=="speed")target=new[]{100,200,300}[scenario];
        releaseAt=Time.time+2f;released=false;ready=true;
    }
    void LateUpdate()
    {
        if(!ready||done)return;
        if(Mode=="access"){DriveAccess();return;}
        try
        {
            if(!released)
            {
                SetInputs(0,0,true);
                if(Time.time<releaseAt)return;
                int contacts=Contacts();if(contacts<3){if(Time.time>releaseAt+6)Finish(false,"cannot settle on road");return;}
                released=true;startAt=Time.time;
                // High speed acceptance starts with one explicit velocity only.
                // The full laps always accelerate using the engine normally.
                if(Mode=="speed")body.linearVelocity=NeonRingCircuit.Forward(previous)*(target/3.6f);
            }
            NeonRingCircuit.Nearest(body.position,out float s,out float lateral);
            float delta=Mathf.Repeat(s-previous+NeonRingCircuit.Length*.5f,NeonRingCircuit.Length)-NeonRingCircuit.Length*.5f;
            progress+=delta;previous=s;
            maxDeviation=Mathf.Max(maxDeviation,Mathf.Abs(lateral));maxSpeed=Mathf.Max(maxSpeed,car.SpeedKmh);minSpeed=Mathf.Min(minSpeed,car.SpeedKmh);
            maxTilt=Mathf.Max(maxTilt,Vector3.Angle(body.transform.up,Vector3.up));
            minClearance=Mathf.Min(minClearance,body.position.y-NeonRingCircuit.Point(s).y);
            float look=Mathf.Clamp(car.SpeedKmh*.17f,9f,32f);
            Vector3 aim=NeonRingCircuit.Point(s+look)-body.position;aim.y=0;
            float alpha=Mathf.DeltaAngle(body.rotation.eulerAngles.y,Mathf.Atan2(aim.x,aim.z)*Mathf.Rad2Deg)*Mathf.Deg2Rad;
            float angle=Mathf.Atan2(2f*2.7f*Mathf.Sin(alpha),aim.magnitude)*Mathf.Rad2Deg;
            // Slow for tight bends; the full lap is a driving test with braking,
            // not a claim that every hairpin is safe at the straight-line target.
            float wanted=target;
            for(float ahead=0;ahead<130;ahead+=10)
            {
                float turn=Vector3.Angle(NeonRingCircuit.Forward(s+ahead),NeonRingCircuit.Forward(s+ahead+10))*Mathf.Deg2Rad;
                float curveSpeed=Mathf.Sqrt(5.3f/Mathf.Max(.00001f,turn/10))*3.6f;
                wanted=Mathf.Min(wanted,Mathf.Sqrt(curveSpeed*curveSpeed+2*5f*ahead*12.96f));
            }
            if(Mode=="speed")wanted=target;
            SetInputs(car.SpeedKmh<wanted-1?Mathf.Clamp01((wanted-car.SpeedKmh)*.09f):0,car.SteeringInputForAngle(angle),car.SpeedKmh>wanted+2);
            cells.Add(NeonWorldStreamer.Cell(body.position));frameTimes.Add(Time.unscaledDeltaTime*1000);
            if(Time.realtimeSinceStartupAsDouble>nextLog){nextLog=Time.realtimeSinceStartupAsDouble+20;Debug.Log($"NEON RING DRIVE mode={Mode} progress={progress:F1} speed={car.SpeedKmh:F1} lateral={lateral:F2} cells={cells.Count} chunks={streamer.LoadedCount}");}
            if(Mathf.Abs(lateral)>6 || body.position.y<NeonRingCircuit.Point(s).y-.4f || maxTilt>35 || maxAirRun>12){Finish(false,"departed surface/contact safety envelope");return;}
            if(Mode=="speed" && progress>550)
            {
                Debug.Log($"NEON RING SPEED {(grounded3>steps*.98f && minSpeed>=target*.9f?"PASS":"FAIL")} injected={target} measured={minSpeed:F1}..{maxSpeed:F1}kmh distance={progress:F1} maxLateral={maxDeviation:F2} grounded={grounded3}/{steps}");
                if(grounded3<=steps*.98f || minSpeed<target*.9f){Finish(false,"high speed contact or speed retention");return;}
                scenario++;if(scenario==3){Finish(true,"100/200/300 km/h straight tests; one-time speed injection");return;}BeginScenario();
            }
            else if(Mode!="speed" && progress>NeonRingCircuit.Length+25){var session=car.GetComponent<NeonRingSession>();Finish(grounded3>steps*.98f && session.Timing.LapsCompleted>=1,"complete engine-driven timed lap; laps="+session.Timing.LapsCompleted);return;}
            if(Time.realtimeSinceStartupAsDouble-wallStart>900)Finish(false,"wall time timeout");
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    float[] accessStations;
    float AccessLength { get { EnsureAccess();return accessStations[accessStations.Length-1]; } }
    void EnsureAccess()
    {
        if(accessStations!=null)return;var line=NeonRingCircuit.AccessLine;accessStations=new float[line.Count];
        for(int i=1;i<line.Count;i++)accessStations[i]=accessStations[i-1]+Vector3.Distance(line[i-1],line[i]);
    }
    Vector3 AccessPoint(float s)
    {
        EnsureAccess();s=Mathf.Clamp(s,0,AccessLength);var line=NeonRingCircuit.AccessLine;
        for(int i=1;i<line.Count;i++)if(accessStations[i]>=s)return Vector3.Lerp(line[i-1],line[i],Mathf.InverseLerp(accessStations[i-1],accessStations[i],s));
        return line[line.Count-1];
    }
    void BeginAccess()
    {
        // This separate road-physics check traverses the access itself; entrance teleport is covered by Entry().
        var accessSession=car.GetComponent<NeonRingSession>();if(accessSession!=null)accessSession.enabled=false;
        NeonRingValidation.Require(NeonRingRuntime.EnsureAvailable(),"access course unavailable");
        EnsureAccess();float s=scenario==0?3:AccessLength-3,sign=scenario==0?1:-1;
        Vector3 f=(AccessPoint(s+sign*2)-AccessPoint(s-sign*2)).normalized;
        body.position=AccessPoint(s)+Vector3.up*.8f;body.rotation=Quaternion.LookRotation(f);
        body.linearVelocity=body.angularVelocity=Vector3.zero;body.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();car.ClearDriverInput();
        previous=s;progress=0;steps=grounded3=airRun=maxAirRun=0;maxSpeed=maxDeviation=maxTilt=0;minSpeed=999;
        releaseAt=Time.time+2;released=false;ready=true;
    }
    void DriveAccess()
    {
        try
        {
            var entrySession=car.GetComponent<NeonRingSession>();if(entrySession!=null && entrySession.MenuOpen)NeonRingValidation.Require(entrySession.StartSession(false),"entry menu free drive");
            if(!released){SetInputs(0,0,true);if(Time.time<releaseAt)return;if(Contacts()<3){if(Time.time>releaseAt+6)Finish(false,"access settle");return;}released=true;}
            var line=NeonRingCircuit.AccessLine;float best=float.PositiveInfinity,s=0;Vector3 surface=Vector3.zero;
            for(int i=1;i<line.Count;i++)
            {
                Vector3 a=line[i-1],d=line[i]-a,q=body.position-a;d.y=q.y=0;
                float t=Mathf.Clamp01(Vector3.Dot(q,d)/Mathf.Max(.001f,d.sqrMagnitude)),dist=(q-d*t).sqrMagnitude;
                if(dist<best){best=dist;s=Mathf.Lerp(accessStations[i-1],accessStations[i],t);surface=Vector3.Lerp(a,line[i],t);}
            }
            float sign=scenario==0?1:-1;progress+=Mathf.Abs(s-previous);previous=s;
            Vector3 aim=AccessPoint(s+sign*9)-body.position;aim.y=0;
            float alpha=Mathf.DeltaAngle(body.rotation.eulerAngles.y,Mathf.Atan2(aim.x,aim.z)*Mathf.Rad2Deg)*Mathf.Deg2Rad;
            float angle=Mathf.Atan2(5.4f*Mathf.Sin(alpha),aim.magnitude)*Mathf.Rad2Deg;
            SetInputs(car.SpeedKmh<34?.4f:0,car.SteeringInputForAngle(angle),car.SpeedKmh>38);
            maxSpeed=Mathf.Max(maxSpeed,car.SpeedKmh);maxDeviation=Mathf.Max(maxDeviation,Mathf.Sqrt(best));
            maxTilt=Mathf.Max(maxTilt,Vector3.Angle(body.transform.up,Vector3.up));
            if(maxDeviation>3.8f || body.position.y<surface.y-.4f || maxTilt>35 || maxAirRun>12){Finish(false,"access surface failure");return;}
            if((scenario==0 && s>AccessLength-5) || (scenario==1 && s<5))
            {
                Debug.Log($"NEON RING ACCESS direction={scenario} distance={progress:F1} maxSpeed={maxSpeed:F1} maxLateral={maxDeviation:F3} grounded={grounded3}/{steps}");
                if(grounded3<=steps*.98f){Finish(false,"access wheel contact");return;}
                if(++scenario==2){Finish(true,"driven entrance and exit using production wheel physics");return;}BeginAccess();
            }
            if(Time.realtimeSinceStartupAsDouble-wallStart>180)Finish(false,"access timeout");
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    void SetInputs(float gas,float turn,bool brake){throttle.SetValue(car,gas);steering.SetValue(car,turn);braking.SetValue(car,brake);handbrake.SetValue(car,false);}
    int Contacts(){int n=0;foreach(var w in car.wheels)if(w!=null&&w.collider!=null&&w.collider.GetGroundHit(out _))n++;return n;}
    void FixedUpdate(){if(!ready||!released||done)return;steps++;if(Contacts()>=3){grounded3++;airRun=0;}else maxAirRun=Mathf.Max(maxAirRun,++airRun);}
    IEnumerator RunChecked(IEnumerator work)
    {
        try
        {
            while(!done)
            {
                Exception failure=null;bool more=false;object next=null;
                try{more=work.MoveNext();if(more)next=work.Current;}catch(Exception e){failure=e;}
                if(failure!=null){Finish(false,failure.ToString());yield break;}
                if(!more)yield break;yield return next;
            }
        }
        finally{(work as IDisposable)?.Dispose();}
    }
    IEnumerator Capture()
    {
        var template=Resources.Load<Material>("NeonRingForest/BillboardTemplate");
        NeonRingValidation.Require(template!=null && template.enableInstancing && template.IsKeywordEnabled("_ALPHATEST_ON") && template.shader.isSupported && !ShaderUtil.ShaderHasError(template.shader),"referenced forest shader variant unavailable");
        string dir=Path.GetFullPath(Path.Combine(Application.dataPath,"../Projektmaterial/Vorschauen"));Directory.CreateDirectory(dir);
        var obj=new GameObject("Ring photographic camera");var cam=obj.AddComponent<Camera>();cam.enabled=false;cam.farClipPlane=4500;cam.fieldOfView=55;
        var data=cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();data.renderPostProcessing=true;data.antialiasing=UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        var rt=new RenderTexture(1600,900,24);var tex=new Texture2D(1600,900,TextureFormat.RGB24,false);
        try
        {
            Vector3 p=NeonRingCircuit.Point(250),f=NeonRingCircuit.Forward(250),side=new Vector3(-f.z,0,f.x);
            Vector3 gate=NeonRingCircuit.Entrance,gf=(NeonRingCircuit.AccessLine[45]-NeonRingCircuit.AccessLine[40]).normalized;
            var poses=new[]{p-f*100+side*90+Vector3.up*65,p-f*10+side*2+Vector3.up*1.6f,NeonRingCircuit.Point(1700)+Vector3.up*250,gate-gf*35+Vector3.up*6};
            var aims=new[]{p+f*80,p+f*100,NeonRingCircuit.Point(2000),gate+Vector3.up*3};
            for(int i=0;i<poses.Length;i++)
            {
                cam.transform.SetPositionAndRotation(poses[i],Quaternion.LookRotation(aims[i]-poses[i]));cam.targetTexture=rt;
                yield return null;
                cam.Render();RenderTexture.active=rt;
                tex.ReadPixels(new Rect(0,0,1600,900),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(dir,"NeonRing-"+i+".png"),tex.EncodeToPNG());
                var groundShader=Resources.Load<Shader>("NeonRing/GroundBlend");NeonRingValidation.Require(groundShader!=null && groundShader.isSupported && !ShaderUtil.ShaderHasError(groundShader),"Ring ground shader failed on active GPU");
            }
        }
        finally{cam.targetTexture=null;RenderTexture.active=null;Destroy(obj);Destroy(rt);Destroy(tex);}
    }
    IEnumerator RenderBenchmark()
    {
        var obj=new GameObject("Ring one-frame render benchmark");var cam=obj.AddComponent<Camera>();cam.enabled=false;cam.farClipPlane=1800;cam.fieldOfView=55;
        var data=obj.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();data.renderPostProcessing=true;data.antialiasing=UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        var rt=new RenderTexture(1600,900,24);var probe=new Texture2D(1,1,TextureFormat.RGB24,false);cam.targetTexture=rt;
        GameObject course=NeonRingRuntime.Instance.Circuit.gameObject;
        var environment=course.GetComponent<NeonRingEnvironment>();
        try
        {
            foreach(int view in new[]{0,1})
            {
                float station=view==0?250:1700;Vector3 p=NeonRingCircuit.Point(station),f=NeonRingCircuit.Forward(station);
                cam.transform.SetPositionAndRotation(p+Vector3.up*1.6f,Quaternion.LookRotation(f));
                for(int phase=0;phase<2;phase++)
                {
                    course.SetActive(phase==1);var timings=new List<double>();
                    for(int k=0;k<35;k++)
                    {
                        // Render submissions from instanced vegetation live for a frame.
                        // Yield between samples so repeated Camera.Render does not stack them.
                        yield return null;
                        var watch=System.Diagnostics.Stopwatch.StartNew();cam.Render();RenderTexture.active=rt;
                        probe.ReadPixels(new Rect(800,450,1,1),0,0);RenderTexture.active=null;watch.Stop();
                        if(k>=5)timings.Add(watch.Elapsed.TotalMilliseconds);
                    }
                    if(phase==1 && environment.LastSubmittedTreeTriangles>2000000){Finish(false,"forest exceeds two-million-triangle view budget");yield break;}
                    timings.Sort();Debug.Log($"NEON RING RENDER FRAME view={view} courseVisible={phase==1} resolution=1600x900 median={timings[15]:F2}ms p95={timings[28]:F2}ms; treeSubmeshInstances={(phase==1?environment.LastSubmittedTreeInstances:0)} treeTriangles={(phase==1?environment.LastSubmittedTreeTriangles:0)}; one render/frame, synchronous GPU readback, editor D3D11, not standalone FPS");
                }
            }
        }
        finally{course.SetActive(true);cam.targetTexture=null;RenderTexture.active=null;Destroy(obj);Destroy(rt);Destroy(probe);}
    }
    void Finish(bool pass,string reason)
    {
        if(done)return;if(pass && Mode=="speed" && NeonRingTerrainCache.CloneCount<2){pass=false;reason="baked terrain streaming path not exercised";}done=true;frameTimes.Sort();float p95=frameTimes.Count>0?frameTimes[Mathf.Min(frameTimes.Count-1,(int)(frameTimes.Count*.95f))]:0;
        Debug.Log($"NEON RING {VehicleId} {Mode} {(pass?"PASS":"FAIL")} {reason}; distance={progress:F1} maxSpeed={maxSpeed:F1}kmh maxLateral={maxDeviation:F3} maxTilt={maxTilt:F2} ground3={grounded3}/{steps} maxAirSteps={maxAirRun} minBodyClearance={minClearance:F3} cells={cells.Count} frameP95={p95:F2}ms; automated production-controller inputs, no manual test");
        NeonRingValidation.Cleanup();EditorApplication.Exit(pass?0:1);
    }
}
#endif
