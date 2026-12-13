using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Opt-in, nonpersistent F82 drive in the real Windows world. Ordinary play never installs this.</summary>
[DefaultExecutionOrder(12000)]
public sealed class NeonRoadSurfaceWindowsQa : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [Serializable] sealed class Result
    {
        public bool passed, diagnostic, muted, projectionPassed, headlights, canonicalAutobahnAsset;
        public string reason, vehicle, graphics, phase, asphaltMaterial;
        public Color asphaltTint;
        public float drivenMetres, plannedMetres, maxSpeedKmh, maxPathDeviation, elapsedSeconds, asphaltMetresPerTile;
        public int physicsSteps, groundedSteps, roadProbes, materialFailures, screenshots, initialPlacements, routeTeleports, projectionMaxDifference, projectionLuminanceRange;
        public List<Photo> photos = new List<Photo>();
    }
    [Serializable] sealed class Photo { public string name,file; public Vector3 position; public float speed,station; }
    sealed class Gate { public string name; public float station; public bool reverse; }
    readonly List<Vector3> path = new List<Vector3>();
    readonly List<float> stations = new List<float>();
    readonly List<Gate> gates = new List<Gate>();
    Result result = new Result();
    PrototypeCarController car; Rigidbody body;
    FieldInfo throttle, steering, braking, handbrake;
    string output, previews; double started; float station, lastProgressTime, nextProbe, nextReport;
    int segment, gateIndex, airSteps; bool driving, done;
    Vector3 previousPosition;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-road-surface-qa") < 0) return;
        new GameObject("Opt-in common asphalt Windows drive").AddComponent<NeonRoadSurfaceWindowsQa>();
    }
    IEnumerator Start()
    {
        Application.runInBackground = true;
        started = Time.realtimeSinceStartupAsDouble;
        string project = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        output = Path.Combine(project, "Projektmaterial", "EinheitlicherAsphalt");
        previews = Path.Combine(project, "Projektmaterial", "Vorschauen", "EinheitlicherAsphalt");
        Directory.CreateDirectory(output); Directory.CreateDirectory(previews);
        yield return Guard(Run());
    }
    IEnumerator Guard(IEnumerator work)
    {
        while (!done)
        {
            Exception error = null; bool more = false; object next = null;
            try { more = work.MoveNext(); if (more) next = work.Current; } catch (Exception e) { error = e; }
            if (error != null) { Finish(false, error.ToString()); yield break; }
            if (!more) yield break;
            yield return next;
        }
    }
    IEnumerator Run()
    {
        for (int i=0; i<30; i++) yield return null;
        result.diagnostic = NeonSaveSystem.IsDiagnosticRun;
        result.muted = NeonAudioOutput.TestMuted;
        Require(result.diagnostic && result.muted, "Diagnostic save protection or audio mute missing");
        result.canonicalAutobahnAsset = NeonRoadSurface.Shared == Resources.Load<Material>("NeonAutobahn20/Asphalt");
        Require(result.canonicalAutobahnAsset,"The shared surface is not the existing Autobahn asset");
        result.asphaltMaterial = NeonRoadSurface.Shared.name;
        result.asphaltTint = NeonRoadSurface.Shared.GetColor("_BaseColor");
        result.asphaltMetresPerTile = NeonRoadSurface.Shared.GetFloat("_MetresPerTile");
        result.graphics = SystemInfo.graphicsDeviceName + " / " + SystemInfo.graphicsDeviceType;
        Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "Windows graphics device required");
        car = FindAnyObjectByType<PrototypeCarController>(); Require(car != null, "Production vehicle absent");
        body = car.GetComponent<Rigidbody>();
        var pause = FindAnyObjectByType<NeonPauseMenu>();
        if (pause != null && NeonPauseMenu.IsPaused) typeof(NeonPauseMenu).GetMethod("Resume",Private).Invoke(pause,null);
        Time.timeScale = 1;
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar",Private).Invoke(walker,null);
        var villa = car.GetComponent<VillaGarageTransition>();
        if (villa != null && villa.InVilla) Require(villa.LeaveVilla(), "Could not leave villa");
        var selection = car.GetComponent<VillaVehicleSelection>(); Require(selection != null, "Vehicle selector absent");
        Require((bool)typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private).Invoke(selection,new object[]{"bmw_m4_f82",false}), "BMW M4 F82 unavailable");
        result.vehicle = selection.ActiveVehicleId; Require(result.vehicle == "bmw_m4_f82", "Incorrect vehicle");
        car.ResetDrivetrainForVehicleSelection(); car.ClearDriverInput(); car.EngineRunning = true;
        typeof(PrototypeCarController).GetField("manualTransmission",Private).SetValue(car,false);
        throttle = typeof(PrototypeCarController).GetField("throttle",Private);
        steering = typeof(PrototypeCarController).GetField("steering",Private);
        braking = typeof(PrototypeCarController).GetField("braking",Private);
        handbrake = typeof(PrototypeCarController).GetField("handbraking",Private);
        Require(throttle != null && steering != null && braking != null && handbrake != null,"Production input adapter unavailable");

        BuildRoute();
        body.constraints = RigidbodyConstraints.FreezeAll;
        body.position = path[0] + Vector3.up*.85f;
        body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(path[1]-path[0],Vector3.up));
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        Physics.SyncTransforms(); result.initialPlacements = 1;
        for (int i=0; i<8; i++) yield return null;
        body.constraints = RigidbodyConstraints.None;
        SetInputs(0,0,true);
        float settle = Time.realtimeSinceStartup + 6f;
        while (Contacts()<3 && Time.realtimeSinceStartup<settle) yield return null;
        Require(Contacts()>=3,"F82 wheel contact unavailable at city start");
        // Use the existing transient low-beam control so the tunnel images can
        // show the material under actual vehicle lighting. No preference writes.
        var lamps=car.GetComponent<NeonVehicleLightingSystem>();
        Require(lamps!=null,"Existing vehicle light controller absent");
        if(!lamps.HeadlightsOn)lamps.SetControls(false,false,false,true,false);
        lamps.RefreshLights();result.headlights=lamps.HeadlightsOn;
        Require(result.headlights,"Diagnostic low beam unavailable");
        ProjectionCheck();
        Capture("00-Innenstadt",false);
        previousPosition = body.position; lastProgressTime = Time.realtimeSinceStartup;
        driving = true;
        while (driving && !done) yield return null;
        if (done) yield break;
        SetInputs(0,0,true);
        float stop = Time.realtimeSinceStartup + 10f;
        while (car.SpeedKmh>1 && Time.realtimeSinceStartup<stop) yield return null;
        Require(result.drivenMetres > result.plannedMetres*.95f && station >= result.plannedMetres-8f, "Continuous route incomplete");
        Require(result.physicsSteps>1000 && result.groundedSteps>result.physicsSteps*.95f, "Insufficient wheel contact during drive");
        Require(result.materialFailures==0 && result.roadProbes>50, "Public-road material probes failed");
        Require(gateIndex==gates.Count,"Transition images missing");
        Capture("09-Stadtstrasse",false);
        Finish(true,"Continuous engine-driven BMW M4 F82: city, main road, entry ramp, motorway, Nordberg tunnel, exit ramp, city street; real Windows camera captures and common PBR material probes. One initial placement; no route teleports.");
    }
    void AddGps(Vector3 start,Vector3 destination)
    {
        var gps = new NeonGpsRoute();
        Require(gps.Calculate(start,new Vector2(destination.x,destination.z),NeonGpsRoute.TargetLevel.Ground),"Ground approach GPS unavailable: "+destination);
        var points=(IReadOnlyList<Vector3>)typeof(NeonGpsRoute).GetField("path3D",Private).GetValue(gps);
        foreach (Vector3 point in points) Add(point);
    }
    void Add(Vector3 point)
    {
        if(path.Count==0) { path.Add(point); return; }
        Vector3 from=path[path.Count-1]; float length=Vector3.Distance(from,point);
        if(length<.02f)return;
        int n=Mathf.CeilToInt(length/3f); for(int i=1;i<=n;i++)path.Add(Vector3.Lerp(from,point,i/(float)n));
    }
    float CurrentLength()
    {
        float total=0; for(int i=1;i<path.Count;i++)total+=Vector3.Distance(path[i-1],path[i]); return total;
    }
    void GateAt(string name,float s,bool reverse=false) { gates.Add(new Gate{name=name,station=s,reverse=reverse}); }
    void BuildRoute()
    {
        Vector3 start=new Vector3(3.5f,NeonOpenWorldRoads.RoadHeight,170);
        Vector3 main=new Vector3(3.5f,NeonOpenWorldRoads.RoadHeight,850);
        AddGps(start,main); GateAt("01-Innenstadt-Hauptstrasse",95);
        Vector3 entry=NeonAutobahnConnections.Port(-2000,-1,false);
        AddGps(main,entry); GateAt("02-Hauptstrasse-Auffahrt",CurrentLength()-12);
        for(int i=0;i<=360;i++)Add(NeonAutobahnConnections.Driving(-2000,-1,false,1-i/360f));
        GateAt("03-Auffahrt-Autobahn",CurrentLength()-12);
        for(float x=-1350;x<350;x+=3f)
        {
            Add(NeonPhase5A3Highway.LanePoint(x,-1,1));
            if(x>=-930 && x< -927)GateAt("04-Autobahn-Tunneleinfahrt",CurrentLength());
            if(x>=-501 && x< -498)GateAt("05-Tunnel",CurrentLength());
            if(x>=-72 && x< -69)GateAt("06-Tunnelausfahrt",CurrentLength(),true);
        }
        Add(NeonPhase5A3Highway.LanePoint(350,-1,1)); GateAt("07-Autobahn-Abfahrt",CurrentLength()-12);
        for(int i=0;i<=360;i++)Add(NeonAutobahnConnections.Driving(1000,-1,true,i/360f));
        GateAt("08-Abfahrt-Stadtstrasse",CurrentLength()-12);
        Vector3 exit=NeonAutobahnConnections.Port(1000,-1,true);
        AddGps(exit,new Vector3(996.5f,NeonOpenWorldRoads.RoadHeight,650));
        stations.Add(0); for(int i=1;i<path.Count;i++)stations.Add(stations[i-1]+Vector3.Distance(path[i-1],path[i]));
        gates.Sort((a,b)=>a.station.CompareTo(b.station)); result.plannedMetres=stations[stations.Count-1];
        Require(gates.Count==8 && result.plannedMetres>5000,"Route or transition gates incomplete");
        var csv=new System.Text.StringBuilder("station,x,y,z\n");
        for(int i=0;i<path.Count;i++)csv.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,"{0:F3},{1:F3},{2:F3},{3:F3}\n",stations[i],path[i].x,path[i].y,path[i].z);
        File.WriteAllText(Path.Combine(output,"Geplante-Fahrstrecke.csv"),csv.ToString());
        Debug.Log("COMMON ASPHALT DRIVE ROUTE: "+result.plannedMetres+" m; city -> entry -2000 east -> Nordberg -> exit 1000 -> city; production GPS approaches and existing ramp/lane surveys");
    }
    Vector3 At(float s)
    {
        s=Mathf.Clamp(s,0,stations[stations.Count-1]); int i=stations.BinarySearch(s);
        if(i>=0)return path[i]; i=~i; if(i<=0)return path[0]; if(i>=path.Count)return path[path.Count-1];
        return Vector3.Lerp(path[i-1],path[i],Mathf.InverseLerp(stations[i-1],stations[i],s));
    }
    void LateUpdate()
    {
        if(!driving||done)return;
        try
        {
            float best=float.PositiveInfinity,bestT=0; int bestIndex=segment;
            for(int i=Mathf.Max(0,segment-2);i<Mathf.Min(path.Count-1,segment+35);i++)
            {
                Vector3 a=path[i]+Vector3.up*.8f,d=path[i+1]-path[i];
                float t=Mathf.Clamp01(Vector3.Dot(body.position-a,d)/d.sqrMagnitude);
                float distance=(body.position-a-d*t).sqrMagnitude;
                if(distance<best){best=distance;bestIndex=i;bestT=t;}
            }
            segment=Mathf.Max(segment,bestIndex);
            float next=Mathf.Lerp(stations[bestIndex],stations[bestIndex+1],bestT);
            if(next>station+.2f){lastProgressTime=Time.realtimeSinceStartup;station=next;}
            float deviation=Vector2.Distance(new Vector2(body.position.x,body.position.z),new Vector2(At(station).x,At(station).z));
            result.maxPathDeviation=Mathf.Max(result.maxPathDeviation,deviation);
            result.drivenMetres+=Vector3.Distance(previousPosition,body.position);previousPosition=body.position;
            result.maxSpeedKmh=Mathf.Max(result.maxSpeedKmh,car.SpeedKmh);
            Require(deviation<7f && airSteps<75,"Vehicle left supported driving corridor at "+station+" / deviation "+deviation);
            Require(Time.realtimeSinceStartup-lastProgressTime<35f,"Vehicle stalled at "+station+" / "+body.position);
            float limit=body.position.y>3f?95f:65f;
            for(float ahead=3;ahead<=65;ahead+=7)
            {
                Vector3 a=At(station+ahead-4),b=At(station+ahead),c=At(station+ahead+4);
                Vector3 ab=b-a,bc=c-b,ac=c-a;
                float curvature=2f*Vector3.Cross(ab,bc).magnitude/Mathf.Max(.001f,ab.magnitude*bc.magnitude*ac.magnitude);
                float corner=Mathf.Clamp(Mathf.Sqrt(2.2f/Mathf.Max(curvature,.0001f))*3.6f,12f,95f);
                float approach=Mathf.Sqrt(corner*corner/(3.6f*3.6f)+2f*2.4f*Mathf.Max(0,ahead-5))*3.6f;
                limit=Mathf.Min(limit,approach);
            }
            float look=Mathf.Clamp(3.5f+car.SpeedKmh*.12f,4.5f,16f);
            Vector3 local=body.transform.InverseTransformPoint(At(station+look)+Vector3.up*.8f);
            float angle=Mathf.Atan2(2f*car.Wheelbase*local.x,Mathf.Max(1,local.x*local.x+local.z*local.z))*Mathf.Rad2Deg;
            SetInputs(car.SpeedKmh<limit-1?Mathf.Clamp(.14f+(limit-car.SpeedKmh)*.04f,.14f,.65f):0,
                car.SteeringInputForAngle(angle),car.SpeedKmh>limit+1.5f);
            if(station>=nextProbe){Probe();nextProbe=station+35f;}
            while(gateIndex<gates.Count && station>=gates[gateIndex].station)
            { Gate gate=gates[gateIndex++];result.phase=gate.name;Capture(gate.name,gate.reverse); }
            if(Time.realtimeSinceStartup>=nextReport){WriteProgress();nextReport=Time.realtimeSinceStartup+10;}
            if(station>=result.plannedMetres-5f)driving=false;
        }
        catch(Exception e){Finish(false,e.ToString());}
    }
    void FixedUpdate()
    {
        if(!driving||done)return;
        result.physicsSteps++; if(Contacts()>=3){result.groundedSteps++;airSteps=0;}else airSteps++;
    }
    int Contacts(){int n=0;if(car!=null)foreach(var wheel in car.wheels)if(wheel?.collider!=null&&wheel.collider.GetGroundHit(out _))n++;return n;}
    void SetInputs(float gas,float turn,bool brake){throttle.SetValue(car,gas);steering.SetValue(car,turn);braking.SetValue(car,brake);handbrake.SetValue(car,false);}
    void Probe()
    {
        RaycastHit? nearest=null;
        foreach(var hit in Physics.RaycastAll(body.position+Vector3.up*.25f,Vector3.down,3f,~0,QueryTriggerInteraction.Ignore))
            if(hit.collider.attachedRigidbody==null && hit.normal.y>.8f && (!nearest.HasValue||hit.distance<nearest.Value.distance))nearest=hit;
        Require(nearest.HasValue,"Road collider unavailable at "+body.position);
        var renderer=nearest.Value.collider.GetComponent<MeshRenderer>();result.roadProbes++;
        if(renderer==null || Array.IndexOf(renderer.sharedMaterials,NeonRoadSurface.Shared)<0)
        {result.materialFailures++;throw new InvalidOperationException("Actual driven surface uses different material: "+nearest.Value.collider.name);}
    }
    void Update(){if(!done&&Time.realtimeSinceStartupAsDouble-started>1500)Finish(false,"Windows drive exceeded 25 minutes");}
    void WriteProgress()
    {
        result.elapsedSeconds=(float)(Time.realtimeSinceStartupAsDouble-started);
        File.WriteAllText(Path.Combine(output,"Windows-Fahrt-Fortschritt.json"),JsonUtility.ToJson(result,true));
    }
    void Capture(string name,bool reverse)
    {
        var owner=new GameObject("Actual Windows world capture");var camera=owner.AddComponent<Camera>();camera.enabled=false;
        camera.nearClipPlane=.1f;camera.farClipPlane=1500f;camera.fieldOfView=62f;
        owner.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing=true;
        Vector3 forward=body.transform.forward*(reverse?-1:1);
        Vector3 eye=body.position-forward*7.5f+Vector3.up*3.2f;
        camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(body.position+forward*10f-eye));
        string file=Path.Combine(previews,name+".png");Render(camera,file,1600,900);Destroy(owner);
        result.photos.Add(new Photo{name=name,file=file,position=body.position,speed=car.SpeedKmh,station=station});result.screenshots++;
        Debug.Log("COMMON ASPHALT TRANSITION CAPTURE: "+name+" / "+body.position+" / station "+station);
    }
    static Color32[] Render(Camera camera,string file,int width,int height)
    {
        var target=new RenderTexture(width,height,24);var texture=new Texture2D(width,height,TextureFormat.RGB24,false);
        RenderTexture previous=RenderTexture.active;
        try{camera.targetTexture=target;camera.Render();RenderTexture.active=target;texture.ReadPixels(new Rect(0,0,width,height),0,0);texture.Apply();if(file!=null)File.WriteAllBytes(file,texture.EncodeToPNG());return texture.GetPixels32();}
        finally{camera.targetTexture=null;RenderTexture.active=previous;Destroy(target);Destroy(texture);}
    }
    void ProjectionCheck()
    {
        var root=new GameObject("Technical world-projection comparison fixture");
        var cameraObject=new GameObject("Projection comparison camera");var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;
        camera.cullingMask=1<<30;camera.orthographic=true;camera.orthographicSize=6;camera.nearClipPlane=.1f;camera.farClipPlane=100;
        camera.transform.SetPositionAndRotation(new Vector3(0,5020,0),Quaternion.Euler(90,0,0));
        var meshes=new List<Mesh>();
        try
        {
            GameObject whole=FixtureQuad(root.transform,-6,6,0,meshes);
            var a=Render(camera,Path.Combine(previews,"Projektion-Einzelflaeche.png"),512,512);whole.SetActive(false);
            FixtureQuad(root.transform,-6,0,1,meshes);FixtureQuad(root.transform,0,6,2,meshes);
            var b=Render(camera,Path.Combine(previews,"Projektion-Modulnaht.png"),512,512);
            int max=0,low=255,high=0,pink=0;
            for(int i=0;i<a.Length;i++)
            {
                max=Math.Max(max,Math.Max(Math.Abs(a[i].r-b[i].r),Math.Max(Math.Abs(a[i].g-b[i].g),Math.Abs(a[i].b-b[i].b))));
                int luminance=(a[i].r+a[i].g+a[i].b)/3;low=Math.Min(low,luminance);high=Math.Max(high,luminance);
                if(a[i].r>150&&a[i].b>150&&a[i].g<60)pink++;
            }
            result.projectionLuminanceRange=high-low;
            Require(high-low>5&&high>10&&pink<a.Length/100,"Projection capture is blank, uniform or a shader-error image");
            result.projectionMaxDifference=max;result.projectionPassed=max<=3;
            Require(result.projectionPassed,"World projection changes with mesh UVs/transforms: maximum pixel difference "+max);
        }
        finally{Destroy(root);Destroy(cameraObject);foreach(var mesh in meshes)Destroy(mesh);}
    }
    static GameObject FixtureQuad(Transform parent,float x0,float x1,int variant,List<Mesh> owned)
    {
        var go=new GameObject("Technical module "+variant);go.layer=30;go.transform.SetParent(parent,false);
        go.transform.SetPositionAndRotation(new Vector3(variant*123,5000,variant*277),Quaternion.Euler(0,variant*31,0));go.transform.localScale=Vector3.one*(1+variant*.7f);
        Vector3[] world={new Vector3(x0,5000,-6),new Vector3(x0,5000,6),new Vector3(x1,5000,-6),new Vector3(x1,5000,6)};
        for(int i=0;i<world.Length;i++)world[i]=go.transform.InverseTransformPoint(world[i]);
        var mesh=new Mesh{name="Explicit non-road projection fixture"};mesh.vertices=world;mesh.uv=new[]{Vector2.zero,Vector2.up*71,Vector2.right*.013f,Vector2.one*941};mesh.triangles=new[]{0,1,2,2,1,3};mesh.RecalculateNormals();mesh.RecalculateBounds();owned.Add(mesh);
        go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=NeonRoadSurface.Shared;renderer.shadowCastingMode=ShadowCastingMode.Off;
        var block=new MaterialPropertyBlock();block.SetVector("_BaseMap_ST",new Vector4(variant+13,variant*.03f+2,variant*191,variant*113));renderer.SetPropertyBlock(block);return go;
    }
    static void Require(bool condition,string reason){if(!condition)throw new InvalidOperationException(reason);}
    void Finish(bool passed,string reason)
    {
        if(done)return;done=true;driving=false;result.passed=passed;result.reason=reason;
        if(car!=null){car.ClearDriverInput();if(throttle!=null)SetInputs(0,0,true);}
        WriteProgress();File.WriteAllText(Path.Combine(output,"Windows-Fahrt.json"),JsonUtility.ToJson(result,true));
        Debug.Log((passed?"COMMON ASPHALT WINDOWS DRIVE PASS ":"COMMON ASPHALT WINDOWS DRIVE FAIL ")+JsonUtility.ToJson(result));
        Application.Quit(passed?0:1);
    }
}
