using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Opt-in Windows acceptance run. No pose or velocity writes during any measured route.</summary>
[DefaultExecutionOrder(-10000)]
public sealed class NeonAutobahn20DriveTest : MonoBehaviour
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    sealed class Case {public string Name;public bool Night,Main,Entry;public int Side,Lane;public readonly List<Vector3> Path=new List<Vector3>();}
    readonly List<Case> cases=new List<Case>();readonly List<float> frames=new List<float>();readonly HashSet<string> photos=new HashSet<string>();
    NeonAutobahnEnvironment tunnelEnvironment;PrototypeCarController car;Rigidbody body;NeonWorldStreamer streamer;VehicleNitro nitro;
    FieldInfo throttle,steering,braking,handbraking;MethodInfo boost,flames;
    Case current;int caseIndex=-1,segment,steps,grounded,missing,chunkCrossings;bool active,failed,finished;
    float progress,distance,maxSpeed,maxError,started,nextHeartbeat,lastMoving;Vector3 previous;Vector2Int lastCell;
    string output;float[] stations;bool speed100,speed200,speed300;int nitroSteps,tunnelSamples,tunnelLightSamples,legacySamples,aheadChecks,aheadMissing;
    bool finalCheck,speedProbe,mainSafe,eastLinkQa,eastMapOnly;RigidbodyConstraints originalConstraints;
    bool fullMotorwayQa, normalSpeed, driveFocused;
    double previousFrameTime;
    const string EastQaFlag = "-neon-east-link-test";
    const string EastMapFlag = "-neon-east-link-map-test";
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        string[] launch = Environment.GetCommandLineArgs();
        if (Array.IndexOf(launch,"-neon-autobahn20-test") < 0 &&
            Array.IndexOf(launch, EastQaFlag) < 0 && Array.IndexOf(launch, EastMapFlag) < 0) return;
        if(SceneManager.GetActiveScene().path=="Assets/OpenWorld/NeonDistrictOpenWorld.unity")new GameObject("A7 automated BMW acceptance").AddComponent<NeonAutobahn20DriveTest>();
    }
    IEnumerator Start()
    {
        Application.runInBackground=true;QualitySettings.vSyncCount=0;Application.targetFrameRate=60;
        car=FindAnyObjectByType<PrototypeCarController>();body=car.GetComponent<Rigidbody>();streamer=FindAnyObjectByType<NeonWorldStreamer>();
        // This older feature branch has private audio systems without the central
        // output gate. Disable them before their first Update in this muted test.
        foreach(var b in car.GetComponents<MonoBehaviour>())if(b.GetType().Name.Contains("Fmod")||b.GetType().Name.Contains("FMOD"))b.enabled=false;
        throttle=typeof(PrototypeCarController).GetField("throttle",Private);steering=typeof(PrototypeCarController).GetField("steering",Private);braking=typeof(PrototypeCarController).GetField("braking",Private);handbraking=typeof(PrototypeCarController).GetField("handbraking",Private);
        nitro=car.GetComponent<VehicleNitro>();boost=typeof(VehicleNitro).GetMethod("UpdateBoost",Private);flames=typeof(VehicleNitro).GetMethod("UpdateExhaustSparks",Private);
        if(nitro!=null)nitro.enabled=false;
        output=Path.GetFullPath(Path.Combine(Application.dataPath,"..","..","..","Projektmaterial"));
#if UNITY_EDITOR
        output=Path.GetFullPath(Path.Combine(Application.dataPath,"..","Projektmaterial"));
#endif
        eastMapOnly = Array.IndexOf(Environment.GetCommandLineArgs(), EastMapFlag) >= 0;
        eastLinkQa = eastMapOnly || Array.IndexOf(Environment.GetCommandLineArgs(), EastQaFlag) >= 0;
        string[] args = Environment.GetCommandLineArgs();
        fullMotorwayQa = Array.IndexOf(args, "-neon-autobahn-full-drive") >= 0;
        normalSpeed = Array.IndexOf(args, "-neon-autobahn-normal-drive") >= 0;
        int outputArg = Array.IndexOf(args, "-neon-autobahn-output");
        if (outputArg >= 0 && outputArg + 1 < args.Length) output = Path.GetFullPath(args[outputArg + 1]);
        Directory.CreateDirectory(PhotoDirectory);
        if (fullMotorwayQa || normalSpeed)
        {
            // Let saved display settings finish applying before forcing the
            // same framebuffer and quality as the performance comparisons.
            for (int frame = 0; frame < 45; frame++) yield return null;
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            int quality = Array.IndexOf(args, "-neon-autobahn-native") >= 0 ? QualitySettings.names.Length - 1 : 2;
            QualitySettings.SetQualityLevel(quality, true);
            NeonGraphicsQuality.Apply(quality);
            if (normalSpeed) NeonGraphicsQuality.ApplyFrameLimit(-1, false);
            for (int frame = 0; frame < 8; frame++) yield return null;
            if (Screen.width != 1920 || Screen.height != 1080)
            { End(false, "1920 × 1080 framebuffer unavailable"); yield break; }
            var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            File.WriteAllText(Path.Combine(output, "Settings.txt"), FormattableString.Invariant(
                $"Build={Application.buildGUID}\nGPU={SystemInfo.graphicsDeviceName}\nProfile={QualitySettings.names[quality]}\nFramebuffer={Screen.width}x{Screen.height}\nRenderScale={pipeline.renderScale:F2}\nUpscaler={pipeline.upscalingFilter}\n"));
        }
        yield return null;
        tunnelEnvironment=FindAnyObjectByType<NeonAutobahnEnvironment>();
        mainSafe = eastLinkQa || Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-autobahn-main-safe")>=0;
        if(Application.companyName!="NeonDistrictTests"&&!mainSafe){End(false,"Regular player requires -neon-autobahn-main-safe; no persistent test tuning allowed");yield break;}
        var selection=car.GetComponent<VillaVehicleSelection>();
        var apply=typeof(VillaVehicleSelection).GetMethod("ApplyModel",Private);
        var transient=typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Private);
        bool modelSelected=selection!=null&&(mainSafe?(transient!=null&&(bool)transient.Invoke(selection,new object[]{"bmw_m4_f82",false})):(apply!=null&&(bool)apply.Invoke(selection,new object[]{"bmw_m4_f82"})));
        if(!modelSelected){End(false,"F82 transient selection unavailable");yield break;}
        originalConstraints=body.constraints;
        car.ResetDrivetrainForVehicleSelection();car.EngineRunning=true;
        var follow=FindAnyObjectByType<PrototypeFollowCamera>();if(follow!=null){follow.SetVehicleCockpit("bmw_m4_f82");follow.SetShowroomActive(false);}
        var lighting=car.GetComponent<NeonVehicleLightingSystem>();if(lighting!=null&&!lighting.HeadlightsOn)lighting.SetControls(false,false,false,true,false);
        finalCheck=true;
        try
        {
            if (eastLinkQa) BuildEastLinkCases();
            else if (normalSpeed) AddNormalSpeedCases();
            else if (fullMotorwayQa) { AddEndToEndCases(); AddRampCases(); }
            else BuildCases();
        }
        catch (InvalidOperationException e) { End(false, e.Message); yield break; }
        int only=Array.IndexOf(args,"-neon-autobahn20-case");
        if(mainSafe&&!eastLinkQa&&!fullMotorwayQa&&!normalSpeed&&only<0)cases.RemoveRange(2,cases.Count-2);
        if (only >= 0)
        {
            if (only + 1 >= args.Length) { End(false, "missing case index"); yield break; }
            var selected = new List<Case>();
            foreach (string index in args[only + 1].Split(','))
            {
                if (!int.TryParse(index, out int i) || i < 0 || i >= cases.Count)
                { End(false, "unknown case index " + index); yield break; }
                selected.Add(cases[i]);
            }
            cases.Clear();
            cases.AddRange(selected);
        }
        Debug.Log("AUTOBAHN20 DRIVE BEGIN: actual BMW M4 F82, original controller/WheelColliders; scripted driver inputs; no save during main-safe run; hardware="+SystemInfo.graphicsDeviceName+"; resolution="+Screen.width+"x"+Screen.height);
        yield return BeginNext();
    }
    void AddRoute(Case c,Vector3 from,Vector3 to)
    {
        IReadOnlyList<Vector3> route;float length;
        if (eastLinkQa)
        {
            var gps = new NeonGpsRoute();
            if (!gps.CalculateFastest(from + Vector3.up * .8f, new Vector2(to.x, to.z), NeonGpsRoute.TargetLevel.Ground))
                throw new InvalidOperationException("Ostzubringer GPS missing: " + from + " -> " + to);
            route = gps.WorldPoints;
            length = gps.Distance;
            Debug.Log($"OSTZUBRINGER GPS {c.Name}: {gps.Distance:F0} m, estimated {gps.EstimatedSeconds:F0} s, sign {gps.NextSign}");
        }
        else if(mainSafe)
        {
            // Exercise the actual current main-player GPS contract, including
            // legal movements and height selection, without copying its system.
            Type type=Type.GetType("NeonGpsRoute, Assembly-CSharp");if(type==null)throw new InvalidOperationException("Main GPS unavailable");
            object gps=Activator.CreateInstance(type);Type level=type.GetNestedType("TargetLevel");
            object selectedLevel=Enum.Parse(level,to.y>3f?"Upper":"Ground");
            var calculate=type.GetMethod("Calculate",new[]{typeof(Vector3),typeof(Vector2),level});
            if(!(bool)calculate.Invoke(gps,new[]{(object)(from+Vector3.up*.8f),new Vector2(to.x,to.z),selectedLevel}))throw new InvalidOperationException("Main GPS missing "+from+" -> "+to);
            route=(IReadOnlyList<Vector3>)type.GetField("path3D",Private).GetValue(gps);length=(float)type.GetProperty("Distance").GetValue(gps);
        }
        else
        {
            var gps=new NeonAutobahnNavigation();if(!gps.FindRoute(from,to))throw new InvalidOperationException("GPS missing "+from+" -> "+to);route=gps.Route;length=gps.Length;
        }
        foreach(var point in route)if(c.Path.Count==0||(c.Path[c.Path.Count-1]-point).sqrMagnitude>.0025f)c.Path.Add(point);
        Debug.Log("AUTOBAHN20 route leg "+c.Name+" "+from+" -> "+to+" metres="+length+" provider="+(mainSafe?"main shared GPS":"feature navigation"));
    }
    void AccessStart(Case c,Vector3 start,Vector3 publicPort,Vector3 target)
    {
        AddRoute(c,publicPort,target);var path=new List<Vector3>(c.Path);c.Path.Clear();
        Vector3 end=path[0];Vector3 direction=(path[1]-path[0]).normalized;end+=direction*10f;
        Vector3 a=start;
        if(mainSafe&&start.x< -30f&&Mathf.Abs(start.z+90f)<1f)
        {
            for(float x=start.x;x< -30f;x+=1)c.Path.Add(new Vector3(x,.1f,-90));
            Vector3 p0=new Vector3(-30,.09f,-90),p1=new Vector3(-22,.09f,-90),p2=new Vector3(-23,.09f,-75),p3=new Vector3(-15,.09f,-75);
            for(int i=0;i<=40;i++){float t=i/40f,q=1-t;c.Path.Add(q*q*q*p0+3*q*q*t*p1+3*q*t*t*p2+t*t*t*p3);}
            start=p3;a=start;
        }
        if(start.x< -10f){for(float x=start.x;x< -8.3f;x+=1)c.Path.Add(new Vector3(x,start.y,start.z));a=new Vector3(-8.3f,start.y,start.z);}
        Vector3 b=a+Vector3.right*8,c1=end-direction*7f;for(int i=0;i<=20;i++){float t=i/20f,q=1-t;Vector3 point=q*q*q*a+3*q*q*t*b+3*q*t*t*c1+t*t*t*end;
            if(Mathf.Abs(start.z+75)<.01f)point.y=Mathf.Lerp(.1f,NeonOpenWorldRoads.RoadHeight,Mathf.Clamp01(point.x+8));
            c.Path.Add(point);}
        bool started=false;foreach(var p in path){if(!started&&(p-path[0]).sqrMagnitude>=100f)started=true;if(started)c.Path.Add(p);}
    }
    void BuildEastLinkCases()
    {
        Vector3 workshop = NeonTuningWorkshop.BayCenter;
        var suzuka = new Case { Name = "Werkstatt-Suzuka", Main = true, Side = -1 };
        AccessStart(suzuka, workshop, new Vector3(-3.5f, .025f, -110), NeonEastLink.SuzukaArrival);
        cases.Add(suzuka);

        var ring = new Case { Name = "Werkstatt-Neon-Ring", Main = true, Side = -1 };
        AccessStart(ring, workshop, new Vector3(-3.5f, .025f, -110), NeonRingCircuit.Entrance);
        cases.Add(ring);
        if (eastMapOnly) return;

        var exit = new Case { Name = "A7-Rennsport-Ost", Main = true, Side = -1 };
        AddRoute(exit, NeonPhase5A3Highway.LanePoint(3350f, -1, 1), new Vector3(3996.5f, .025f, 2120f));
        cases.Add(exit);
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-autobahn20-case") < 0) return;

        var bend = new Case { Name = "Stadtbogen-Diagnose", Main = true, Side = -1 };
        AddRoute(bend, new Vector3(3320f, .025f, -3.5f), new Vector3(3996.5f, .025f, -780f));
        cases.Add(bend);

        var sign = new Case { Name = "Suzuka-Beschilderung", Main = true, Side = -1 };
        AddRoute(sign, new Vector3(3996.5f, .025f, -1050f), NeonEastLink.SuzukaArrival);
        cases.Add(sign);
    }

    void BuildCases()
    {
        var villa=new Case{Name="Villa-Innenstadt-Auffahrt-Autobahn-Rennstreckenregion",Main=true,Side=-1};
        Vector3 east=NeonPhase5A3Highway.LanePoint(3200,-1,1);
        AccessStart(villa,new Vector3(-8.3f,.03f,2),new Vector3(3.5f,.025f,16),east);
        AddRoute(villa,east,new Vector3(3996.5f,.025f,-4650));cases.Add(villa);
        var shop=new Case{Name="Werkstatt-Auffahrt-Nordberg-andere-Ausfahrt-Innenstadt",Main=true,Side=1};
        Vector3 west=NeonPhase5A3Highway.LanePoint(-1000,1,1);
        // The main city's signalised pilot has real traffic. Leave the existing
        // apron southbound and use the southern grid for this road acceptance run.
        if(mainSafe)
        {
            Vector3 eastApproach=new Vector3(1003.5f,.025f,-200);
            AccessStart(shop,NeonTuningWorkshop.BayCenter,new Vector3(-3.5f,.025f,-110),eastApproach);
            AddRoute(shop,eastApproach,west);
        }
        else AccessStart(shop,NeonTuningWorkshop.BayCenter,new Vector3(3.5f,.025f,-60),west);
        AddRoute(shop,west,mainSafe?new Vector3(-700,.025f,747.5f):new Vector3(-3.5f,.025f,2));cases.Add(shop);
        var fast=new Case{Name="Hochgeschwindigkeit-100-200-300",Main=true,Side=-1};
        for(float x=-3500;x<=3500;x+=5)fast.Path.Add(NeonPhase5A3Highway.LanePoint(x,-1,1));cases.Add(fast);
        var night=new Case{Name="Nordberg-Nacht-Scheinwerfer",Main=true,Night=true,Side=-1};
        for(float x=-1100;x<=100;x+=5)night.Path.Add(NeonPhase5A3Highway.LanePoint(x,-1,1));cases.Add(night);
        AddRampCases();
    }

    void AddNormalSpeedCases()
    {
        var highway = new Case { Name = "Hochgeschwindigkeit-A7-220", Main = true, Side = -1 };
        for (float x = -3500f; x <= 3500f; x += 5f)
            highway.Path.Add(NeonPhase5A3Highway.LanePoint(x, -1, 1));
        cases.Add(highway);
        AddCountry("Landfahrt-Hafen-West", -2996.5f, -3760f, -2550f);
        AddCountry("Landfahrt-Wohnachse-Sued", -996.5f, -1920f, -1200f);

        void AddCountry(string name, float x, float from, float to)
        {
            var road = new Case { Name = name };
            for (float z = from; z <= to; z += 4f)
                road.Path.Add(new Vector3(x, NeonOpenWorldRoads.RoadHeight, z));
            cases.Add(road);
        }
    }

    void AddEndToEndCases()
    {
        foreach (int side in new[] { -1, 1 })
        {
            bool east = side < 0;
            float start = east ? NeonPhase5A3Highway.StartX : NeonPhase5A3Highway.EndX;
            float finish = east ? NeonPhase5A3Highway.EndX : NeonPhase5A3Highway.StartX;
            var route = new Case { Name = east ? "A7-West-nach-Ost" : "A7-Ost-nach-West", Main = true, Side = side };
            string id = east ? "autobahn20:terminal:east" : "autobahn20:terminal:west";
            var entry = Terminal(id + ":entry");
            var exit = Terminal(id + ":exit");
            Vector3 firstDirection = Vector3.ProjectOnPlane(entry[1] - entry[0], Vector3.up).normalized;
            route.Path.Add(entry[0] - firstDirection * 24f);
            route.Path.AddRange(entry);
            for (float x = start - side * 5f; east ? x < finish : x > finish; x -= side * 5f)
                route.Path.Add(NeonPhase5A3Highway.LanePoint(x, side, 1));
            route.Path.AddRange(exit);
            Vector3 lastDirection = Vector3.ProjectOnPlane(exit[exit.Count - 1] - exit[exit.Count - 2], Vector3.up).normalized;
            route.Path.Add(exit[exit.Count - 1] + lastDirection * 34f);
            cases.Add(route);
        }

        IReadOnlyList<Vector3> Terminal(string id)
        {
            foreach (var lane in NeonEuropeanRoadNetwork.Shared.Lanes)
                if (lane.Road.SourceId == id) return lane.Points;
            throw new InvalidOperationException("Missing directed terminal " + id);
        }
    }

    void AddRampCases()
    {
        foreach(float axis in NeonPhase5A3Highway.Junctions)foreach(int side in new[]{-1,1})foreach(bool before in new[]{true,false})
        {
            bool entry=NeonAutobahnConnections.Entry(side,before);var c=new Case{Name="Anschluss-"+axis+"-"+side+"-"+(entry?"Auffahrt":"Ausfahrt"),Side=side,Entry=entry};
            Vector3 port=NeonAutobahnConnections.Port(axis,side,before);float travel=side*(entry?-1:1);
            if(entry)for(int i=30;i>0;i--)c.Path.Add(port-Vector3.forward*(travel*i));
            else {float x=axis+(before?-650:650);for(int i=100;i>0;i-=5)c.Path.Add(NeonPhase5A3Highway.LanePoint(x+(side<0?-i:i),side,1));}
            for(int i=0;i<=180;i++){float u=entry?1-i/180f:i/180f;c.Path.Add(NeonAutobahnConnections.Driving(axis,side,before,u));}
            if(!entry)for(int i=1;i<=30;i++)c.Path.Add(port+Vector3.forward*(travel*i));
            else {float x=axis+(before?-650:650);for(int i=5;i<=100;i+=5)c.Path.Add(NeonPhase5A3Highway.LanePoint(x+(side<0?i:-i),side,1));}
            cases.Add(c);
        }
    }
    IEnumerator BeginNext()
    {
        active=false;caseIndex++;
        if(caseIndex>=cases.Count){End(!failed,"all routes finished");yield break;}
        current=cases[caseIndex];progress=distance=maxSpeed=maxError=0;steps=grounded=missing=chunkCrossings=segment=nitroSteps=tunnelSamples=tunnelLightSamples=legacySamples=0;speed100=speed200=speed300=false;aheadChecks=aheadMissing=0;frames.Clear();
        stations=new float[current.Path.Count];for(int i=1;i<stations.Length;i++)stations[i]=stations[i-1]+Vector3.Distance(current.Path[i-1],current.Path[i]);
        Time.timeScale=normalSpeed||current.Name.StartsWith("Hochgeschwindigkeit")||current.Night?1f:2f;
        var tuning=car.GetComponent<VehicleTuning>();bool tuned=true;
        if(tuning!=null&&!mainSafe){tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Engine,tuned?3:0);tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Transmission,tuned?(finalCheck?3:2):0);tuning.SetUpgradeLevel(VehicleTuning.Upgrade.Nitro,tuned?(finalCheck?3:2):0);}
        Debug.Log("AUTOBAHN20 TEST CONFIG: "+(mainSafe?"current upgrades preserved; transient F82 selection":(tuned?(finalCheck?"existing tuning Engine 3, Transmission 3, Nitro 3":"existing tuning Engine 3, Transmission 2, Nitro 2"):"stock tuning"))+"; no controller/physics changes; preference mode="+(mainSafe?"regular preferences retained, no test tuning writes":"isolated test player"));
        var day=FindAnyObjectByType<NeonCityLighting>();if(day!=null)typeof(NeonCityLighting).GetMethod("SetNight",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)?.Invoke(day,new object[]{current.Night});
        body.constraints=RigidbodyConstraints.FreezeAll;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
        Vector3 first=current.Path[0],heading=current.Path[1]-first;heading.y=0;
        body.position=first+Vector3.up*.8f;body.rotation=Quaternion.LookRotation(heading);body.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();SetInput(0,0,true);
        float deadline=Time.realtimeSinceStartup+120f;
        while(Time.realtimeSinceStartup<deadline&&!Support(first))yield return null;
        if(!Support(first)){End(false,"start surface unavailable "+current.Name);yield break;}
        yield return new WaitForSecondsRealtime(1f);
        var map=FindAnyObjectByType<NeonWorldMap>();
        bool workshopRoute = eastLinkQa && current.Name.StartsWith("Werkstatt-", StringComparison.Ordinal);
        if (eastLinkQa && map != null)
        {
            if (current.Name == "Suzuka-Beschilderung")
                typeof(NeonWorldMap).GetMethod("RouteToCircuit", Private).Invoke(map, new object[] { NeonSuzukaCircuit.Entrance });
            else if (current.Name == "A7-Rennsport-Ost")
                typeof(NeonWorldMap).GetMethod("RouteToCircuit", Private).Invoke(map, new object[] { NeonRingCircuit.Entrance });
        }
        if (workshopRoute && map == null) { End(false, "map component missing"); yield break; }
        if (map != null && current.Main && !fullMotorwayQa && !normalSpeed && (!eastLinkQa || workshopRoute))
        {
            Vector3 goal = eastLinkQa
                ? (current.Name == "Werkstatt-Suzuka" ? NeonSuzukaCircuit.Entrance : NeonRingCircuit.Entrance)
                : current.Path[current.Path.Count - 1];
            if (!eastLinkQa)
            {
                if (mainSafe) typeof(NeonWorldMap).GetMethod("ApplyWaypoint", Private)?.Invoke(map, new object[] { new Vector2(goal.x, goal.z), false });
                else map.SetWaypoint(new Vector2(goal.x, goal.z));
            }
            yield return null;yield return null;
            typeof(NeonWorldMap).GetMethod("OpenMap",Private).Invoke(map,null);
            if (workshopRoute)
            {
                typeof(NeonWorldMap).GetMethod("RouteToCircuit", Private).Invoke(map, new object[] { goal });
                bool hasRoute = (bool)typeof(NeonWorldMap).GetField("routeAvailable", Private).GetValue(map);
                var mapRoute = (NeonGpsRoute)typeof(NeonWorldMap).GetField("gps", Private).GetValue(map);
                if (!map.IsOpen || !hasRoute || mapRoute.EstimatedSeconds <= 0f)
                { End(false, "map did not open with the timed circuit route"); yield break; }
                Debug.Log("OSTZUBRINGER MAP PASS " + current.Name);
            }
            else typeof(NeonWorldMap).GetField("worldSpan", Private).SetValue(map, 10000f);
            yield return new WaitForSecondsRealtime(.3f);Photo("M-Weltkarte-"+current.Name);
            yield return new WaitForSecondsRealtime(.3f);
            typeof(NeonWorldMap).GetMethod("CloseMap",Private).Invoke(map,null);
        }
        if (eastMapOnly)
        {
            if (map == null) { End(false, "map component missing"); yield break; }
            yield return BeginNext();
            yield break;
        }
        body.constraints=originalConstraints;body.WakeUp();previous=body.position;lastCell=NeonWorldStreamer.Cell(previous);started=Time.realtimeSinceStartup;lastMoving=started;nextHeartbeat=started+20;active=true;
        previousFrameTime = Time.realtimeSinceStartupAsDouble;
        driveFocused = Application.isFocused;
        Debug.Log("AUTOBAHN20 CASE START: "+current.Name+"; night="+current.Night+"; route="+stations[stations.Length-1]+"; timeScale="+Time.timeScale+"; one setup placement, zero initial velocity, no further pose/velocity injection");
    }
    static bool Support(Vector3 p)
    {
        foreach(var h in Physics.RaycastAll(p+Vector3.up*.3f,Vector3.down,.65f))
            if(!h.collider.isTrigger&&h.collider.attachedRigidbody==null&&h.normal.y>.95f&&Mathf.Abs(h.point.y-p.y)<.045f)return true;
        return false;
    }
    void FixedUpdate()
    {
        if (!active || CheckRingArrival()) return;
        steps++;int contacts=0;foreach(var w in car.wheels)if(w.collider!=null&&w.collider.GetGroundHit(out _))contacts++;if(contacts>=3)grounded++;
        if(steps%10==0&&!Support(new Vector3(body.position.x,PathHeight(body.position.x),body.position.z)))
        {
            missing++;if(missing<=12)
            {
                var p=new Vector3(body.position.x,PathHeight(body.position.x),body.position.z);string details="";
                foreach(var h in Physics.RaycastAll(p+Vector3.up*.35f,Vector3.down,1f))details+=h.collider.name+" y="+h.point.y+" normal="+h.normal+"; ";
                Debug.Log("AUTOBAHN20 SURFACE PROBE "+current.Name+" expected="+p+" wheels="+contacts+" hits="+details);
            }
        }
        if(steps%10==0&&OnMain()&&car.SpeedKmh>160)
        {
            float target=progress+250;int i=segment;while(i<stations.Length-1&&stations[i]<target)i++;
            var cell=NeonWorldStreamer.Cell(current.Path[i]);aheadChecks++;if(!ChunkReady(cell.x,cell.y))aheadMissing++;
        }
        if(!current.Main)
        {
            var p=new Vector3(body.position.x,NeonOpenWorldRoads.RoadHeight,body.position.z);
            foreach(var hit in Physics.RaycastAll(p+Vector3.up*.25f,Vector3.down,.5f))if(hit.collider.name.StartsWith("Roads ",StringComparison.Ordinal)){legacySamples++;break;}
        }
        Drive();
    }
    bool CheckRingArrival()
    {
        if (!eastLinkQa || current.Name != "Werkstatt-Neon-Ring") return false;
        var session = car.GetComponent<NeonRingSession>();
        if (session == null || !session.MenuOpen) return false;
        float gateDistance = Vector3.Distance(previous, NeonRingCircuit.Entrance);
        float gridError = Vector3.Distance(body.position, NeonRingSession.StartPosition);
        bool enteredFromRoute = gateDistance < 20f && stations[stations.Length - 1] - progress < 23f && gridError < .15f;
        Debug.Log($"OSTZUBRINGER RING ARRIVAL: gate distance={gateDistance:F2} m, grid placement error={gridError:F3} m, route progress={progress:F1} m, menu open");
        active = false;
        StartCoroutine(FinishRingArrival(session, enteredFromRoute));
        return true;
    }

    IEnumerator FinishRingArrival(NeonRingSession session, bool enteredFromRoute)
    {
        Photo("Neon-Ring-Startmenue");
        yield return new WaitForSecondsRealtime(.35f);
        typeof(NeonRingSession).GetMethod("CloseMenu", Private).Invoke(session, null);
        CaseEnd(enteredFromRoute && missing == 0 && grounded >= steps * .94f && maxError < 3.5f && car.enabled,
            "public gate reached and production race menu opened");
    }

    float PathHeight(float x)
    {
        Vector2 p=new Vector2(body.position.x,body.position.z);float best=float.PositiveInfinity,height=current.Path[Mathf.Clamp(segment,0,current.Path.Count-1)].y;
        for(int i=Mathf.Max(0,segment-2);i<Mathf.Min(current.Path.Count-1,segment+8);i++)
        {
            Vector3 a=current.Path[i],b=current.Path[i+1];Vector2 origin=new Vector2(a.x,a.z),d=new Vector2(b.x-a.x,b.z-a.z);if(d.sqrMagnitude<.000001f)continue;
            float t=Mathf.Clamp01(Vector2.Dot(p-origin,d)/d.sqrMagnitude),error=(p-origin-d*t).sqrMagnitude;
            if(error<best){best=error;height=Mathf.Lerp(a.y,b.y,t);}
        }return height;
    }
    void Drive()
    {
        if(!active||finished)return;
        Vector3 p=body.position;float delta=Vector3.Distance(new Vector3(p.x,0,p.z),new Vector3(previous.x,0,previous.z));distance+=delta;previous=p;
        if(car.SpeedKmh>2)lastMoving=Time.realtimeSinceStartup;
        if(Time.realtimeSinceStartup-lastMoving>12){Photo(current.Name+"-Stillstand");Debug.Log("AUTOBAHN20 stuck body="+body.position+" input="+car.ThrottleInput+" enabled="+car.enabled+" engine="+car.EngineRunning+" villa="+car.GetComponent<VillaGarageTransition>().InVilla);CaseEnd(false,"stopped for twelve seconds");return;}
        int best=segment;float min=float.PositiveInfinity,bestS=progress;
        for(int i=Mathf.Max(0,segment-2);i<Mathf.Min(current.Path.Count-1,segment+35);i++)
        {
            var a=current.Path[i];var d=current.Path[i+1]-a;d.y=0;if(d.sqrMagnitude<.000001f)continue;float t=Mathf.Clamp01(Vector3.Dot(new Vector3(p.x-a.x,0,p.z-a.z),d)/d.sqrMagnitude);
            var q=a+d*t;float dist=(p.x-q.x)*(p.x-q.x)+(p.z-q.z)*(p.z-q.z);if(dist<min){min=dist;best=i;bestS=Mathf.Lerp(stations[i],stations[i+1],t);}
        }
        segment=best;progress=Mathf.Max(progress,bestS);maxError=Mathf.Max(maxError,Mathf.Sqrt(min));maxSpeed=Mathf.Max(maxSpeed,car.SpeedKmh);
        if(car.SpeedKmh>=99)speed100=true;if(car.SpeedKmh>=199)speed200=true;if(car.SpeedKmh>=300)speed300=true;
        if (min > 49f || p.y < -3 || delta > Mathf.Max(50f, car.SpeedKmh / 3.6f * Time.deltaTime * 1.5f + 10f))
        {
            Debug.Log($"AUTOBAHN20 deviation at {p}, guide {current.Path[segment]} -> {current.Path[segment + 1]}, heading {body.rotation.eulerAngles.y:F1}, speed {car.SpeedKmh:F1}");
            CaseEnd(false, "left road or unexpected jump");
            return;
        }
        var cell=NeonWorldStreamer.Cell(p);if(cell!=lastCell){chunkCrossings++;lastCell=cell;}
        float speed=TargetSpeed();
        if(progress>stations[stations.Length-1]-80)speed=Mathf.Min(speed,22);
        bool cityDriving=Mathf.Abs(p.x)<=1005&&Mathf.Abs(p.z)<=1005;
        float look = OnMain() ? Mathf.Clamp(car.SpeedKmh * .32f, 8, 65)
            : cityDriving ? Mathf.Clamp(2f + car.SpeedKmh * .02f, 2, 4)
            : Mathf.Clamp(car.SpeedKmh * (eastLinkQa ? .30f : .32f), 4, eastLinkQa ? 27 : 14);
        float targetS = progress + look;
        int ti = segment;
        while (ti < current.Path.Count - 2 && stations[ti + 1] < targetS) ti++;
        float span=stations[ti+1]-stations[ti];Vector3 target=Vector3.Lerp(current.Path[ti],current.Path[ti+1],span>.001?Mathf.Clamp01((targetS-stations[ti])/span):0);
        Vector3 diff=target-p;diff.y=0;float alpha=Mathf.DeltaAngle(body.rotation.eulerAngles.y,Mathf.Atan2(diff.x,diff.z)*Mathf.Rad2Deg)*Mathf.Deg2Rad;
        float wheel=Mathf.Atan2(2*car.Wheelbase*Mathf.Sin(alpha),Mathf.Max(1,diff.magnitude))*Mathf.Rad2Deg;
        float limit=car.maximumSteeringAngle/(1+.00012f*car.SpeedKmh*car.SpeedKmh);
        float steerInput = eastLinkQa || fullMotorwayQa || normalSpeed ? car.SteeringInputForAngle(wheel) : Mathf.Clamp(wheel / Mathf.Max(1f, limit), -1f, 1f);
        SetInput(car.SpeedKmh < speed - 1 ? 1f : 0f, steerInput, car.SpeedKmh > speed + 3);
        if (eastLinkQa && current.Name == "Stadtbogen-Diagnose" &&
            p.x > 3480f && p.x < 3610f && p.z > -35f && p.z < 0f && steps % 100 == 0)
        {
            string obstacles = "";
            Vector3 horizontal = (target - p);
            horizontal.y = 0f;
            foreach (float height in new[] { .12f, .30f, .50f })
            foreach (var hit in Physics.RaycastAll(new Vector3(p.x, .025f + height, p.z), horizontal.normalized, 12f))
                if (hit.collider.attachedRigidbody != body && !hit.collider.isTrigger)
                    obstacles += $"{hit.collider.name}@{hit.point} n={hit.normal}; ";
            Debug.Log($"OSTZUBRINGER STEER {p}: yaw={body.rotation.eulerAngles.y:F2}, velocity={body.linearVelocity}, target={target}, angle={wheel:F2}, input={steerInput:F2}, requested={car.RequestedSteeringAngle:F2}, actual={car.SteeringAngle:F2}, obstacles={obstacles}");
        }
        bool held=OnMain()&&speed>300&&car.SpeedKmh>180&&car.SpeedKmh<316;
        if(nitro!=null){boost.Invoke(nitro,new object[]{held,Time.deltaTime});if(nitro.IsBoosting)nitroSteps++;}
        if(NeonAutobahnScenery.TryTunnel(p,out var tunnel)&&p.x>tunnel.Start+50f&&p.x<tunnel.End-50f)
        {
            tunnelSamples++;var environment=tunnelEnvironment;
            if(environment!=null&&environment.TunnelBlend>.8f&&environment.ActiveLights>0&&environment.ActiveLights<=2)tunnelLightSamples++;
        }

        if (eastLinkQa)
        {
            if (current.Name == "A7-Rennsport-Ost" && p.x > 3628f && p.x < 3638f) Photo("Wegweiser-A7-Rennsport-Ost");
            if (p.x > 3650 && p.x < 3985 && p.z < -35 && p.z > -490) Photo("Stadtbogen-" + current.Name);
            if (p.x > 4015 && p.x < 4480 && p.z < -1530 && p.z > -1985) Photo("Suzuka-Bogen");
            if (Mathf.Abs(p.x - 4000) < 6 && Mathf.Abs(p.z + 1235) < 8) Photo("Wegweiser-Suzuka-und-Neon-Ring");
            if (progress >= stations[stations.Length - 1] - 18) Photo("Einfahrt-" + current.Name);
        }
        if(current.Main && !eastLinkQa)
        {
            string state=current.Night?"Nacht":"Tag";
            foreach(var t in NeonAutobahnScenery.Tunnels)
            {
                float center=(t.Start+t.End)*.5f;
                if(Mathf.Abs(p.x-center)<15f)Photo(t.Name+"-"+state+(speedProbe?"-ueber300-innen":"-innen"));
                if(Mathf.Abs(p.x-(current.Side<0?t.Start-55:t.End+55))<12f)Photo(t.Name+"-"+state+(speedProbe?"-ueber300-Portal":"-Portal"));
            }
            if(car.SpeedKmh>299)Photo("Autobahn-300");
            if(OnMain())Photo("Autobahn-"+state);
            if(!OnMain()&&p.y>1.8f&&p.y<5.8f)Photo(current.Name+"-Rampe");
            if(progress>35&&progress<45)Photo(current.Name+"-Abfahrt");
        }
        if(Time.realtimeSinceStartup>=nextHeartbeat){nextHeartbeat=Time.realtimeSinceStartup+20;Debug.Log($"AUTOBAHN20 PROGRESS {current.Name}: {progress:F0}m; speed={car.SpeedKmh:F1}; missing={missing}; contact={grounded}/{steps}; loaded={streamer.LoadedCount}; position={p}");}
        if(progress>=stations[stations.Length-1]-3){CaseEnd(missing==0&&grounded>=steps*.94f&&maxError<3.5f,"finished");return;}
        if(Time.realtimeSinceStartup-started>(current.Main?1800:180)){CaseEnd(false,"timeout");return;}
    }
    bool ChunkReady(int x,int z)
    {
        var api=typeof(NeonWorldStreamer).GetMethod("TryGetReadyChunk");
        if(api!=null)return (bool)api.Invoke(streamer,new object[]{x,z,null});
        var field=typeof(NeonWorldStreamer).GetField("loaded",Private);
        var chunks=field?.GetValue(streamer) as Dictionary<Vector2Int,GameObject>;
        return chunks!=null&&chunks.TryGetValue(new Vector2Int(x,z),out var chunk)&&chunk!=null&&chunk.activeInHierarchy;
    }
    bool OnMain()
    {
        Vector3 p=current.Path[Mathf.Clamp(segment,0,current.Path.Count-1)];return p.y>2&&Mathf.Abs(p.z-NeonPhase5A3Highway.CenterZ(p.x))<9&&Mathf.Abs(p.x)<3700;
    }
    float TargetSpeed()
    {
        bool fast=current.Name.StartsWith("Hochgeschwindigkeit");Vector3 p=current.Path[Mathf.Clamp(segment,0,current.Path.Count-1)];bool city=Mathf.Abs(p.x)<=1005&&Mathf.Abs(p.z)<=1005;
        float target=OnMain()?(fast?(normalSpeed?220:315):130):current.Main?(city?65:100):normalSpeed?70:45;
        if (current.Night) target = Mathf.Min(target, 100);
        if (eastLinkQa && !OnMain()) target = Mathf.Min(target, city ? 55f : 85f);
        for(int i=segment+1;i<current.Path.Count-2&&stations[i]<progress+180;i++)
        {
            Vector3 a=current.Path[i]-current.Path[i-1],b=current.Path[i+1]-current.Path[i];a.y=b.y=0;if(a.magnitude<.01f||b.magnitude<.01f)continue;
            float angle=Vector3.Angle(a,b)*Mathf.Deg2Rad,curvature=angle/Mathf.Max(.1f,(a.magnitude+b.magnitude)*.5f);
            float curveSpeed=Mathf.Min(target,Mathf.Sqrt(1.8f/Mathf.Max(.00001f,curvature))*3.6f);
            float permissible=Mathf.Sqrt(curveSpeed*curveSpeed/12.96f+2*2.2f*Mathf.Max(0,stations[i]-progress-8))*3.6f;target=Mathf.Min(target,permissible);
        }return Mathf.Max(city?8f:14f,target);
    }
    void LateUpdate()
    {
        if(!active)return;
        if(Time.realtimeSinceStartup-started>2)Photo(current.Name+"-Start");
        double now = Time.realtimeSinceStartupAsDouble;
        frames.Add((float)((now - previousFrameTime) * 1000.0));
        previousFrameTime = now;
        driveFocused &= Application.isFocused;
        if(nitro!=null)flames?.Invoke(nitro,null);
    }
    string PhotoDirectory => Path.Combine(output, "Vorschauen", eastLinkQa ? "Ostzubringer" : "Autobahn-2.0");
    void Photo(string name)
    {
        if(!photos.Add(name))return;
        ScreenCapture.CaptureScreenshot(Path.Combine(PhotoDirectory, name + ".png"));
    }
    void SetInput(float gas,float turn,bool brake){throttle.SetValue(car,gas);steering.SetValue(car,turn);braking.SetValue(car,brake);handbraking.SetValue(car,false);}
    void CaseEnd(bool pass,string why)
    {
        active=false;failed|=!pass;SetInput(0,0,true);string perf="";
        if (frames.Count > 0)
        {
            if (normalSpeed)
            {
                using var writer = new StreamWriter(Path.Combine(output, current.Name + "-frames.csv"));
                writer.WriteLine("frameMs");
                foreach (float frame in frames) writer.WriteLine(frame.ToString("F4", CultureInfo.InvariantCulture));
            }
            frames.Sort();
            int slow = Mathf.CeilToInt(frames.Count * .01f);
            double total = 0, slowTotal = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                total += frames[i];
                if (i >= frames.Count - slow) slowTotal += frames[i];
            }
            perf = $"; avgFPS={1000 * frames.Count / total:F2}; low1FPS={1000 * slow / slowTotal:F2}; focused={driveFocused}; frameMs p50={frames[frames.Count / 2]:F2} p95={frames[Mathf.Min(frames.Count - 1, (int)(frames.Count * .95f))]:F2} p99={frames[Mathf.Min(frames.Count - 1, (int)(frames.Count * .99f))]:F2} max={frames[frames.Count - 1]:F2}; samples={frames.Count}; captures included";
        }
        string result=$"AUTOBAHN20 CASE {(pass?"PASS":"FAIL")}: {current.Name}; {why}; route={progress:F1}m; distance={distance:F1}; maxSpeed={maxSpeed:F1}; target100={speed100}; target200={speed200}; target300={speed300}; nitroPhysicsSteps={nitroSteps}; legacyPortSamples={legacySamples}; tunnelLitSamples={tunnelLightSamples}/{tunnelSamples}; missing={missing}; >=3WheelContacts={grounded}/{steps}; deviationMax={maxError:F2}; ready250mAhead={aheadChecks-aheadMissing}/{aheadChecks}; chunks={chunkCrossings}; realSeconds={Time.realtimeSinceStartup-started:F1}; timeScale={Time.timeScale}"+perf;
        Debug.Log(result);
        File.AppendAllText(Path.Combine(output, eastLinkQa ? "Ostzubringer-Fahrtest.txt" : "Autobahn20-Fahrtest.txt"), result + Environment.NewLine);
        StartCoroutine(BeginNext());
    }
    void End(bool pass,string why)
    {
        if(finished)return;finished=true;active=false;Time.timeScale=1;
        Debug.Log("AUTOBAHN20 WINDOWS DRIVE "+(pass?"PASS: ":"FAIL: ")+why+"; scripted inputs; no audible sound test; no manual driving claim");
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-autobahn-hold")<0)Application.Quit(pass?0:1);
    }
}
