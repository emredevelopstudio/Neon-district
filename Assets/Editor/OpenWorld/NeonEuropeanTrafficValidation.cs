#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Batch regression: real generators, full directed topology, navigation,
/// and physical road probes. Does not save scenes or touch player preferences.</summary>
public static class NeonEuropeanTrafficValidation
{
    private static readonly List<string> errors=new List<string>();
    private static int checks,physicalSamples;
    private static void Check(bool value,string message){checks++;if(!value&&errors.Count<1000)errors.Add(message);}
    public static void RunVisual()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Use an isolated batch editor.");
        errors.Clear();checks=physicalSamples=0;Physical(NeonEuropeanRoadNetwork.Shared);
        string report=$"EUROPEAN VISUAL {(errors.Count==0?"PASS":"FAIL")}: checks={checks}; physicalSamples={physicalSamples}; errors={errors.Count}\n"+string.Join("\n",errors);
        File.WriteAllText("Projektmaterial/Strassenrichtungen/Sichtpruefung.txt",report);Debug.Log(report);
        if(errors.Count>0)throw new InvalidOperationException("European traffic visual regression failed");
    }
    public static void Run()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Use an isolated batch editor.");
        errors.Clear();checks=physicalSamples=0;
        var network=NeonEuropeanRoadNetwork.Shared;
        Graph(network);Debug.Log("EUROPEAN graph checks complete; errors="+errors.Count);
        Navigation(network);Debug.Log("EUROPEAN GPS checks complete; errors="+errors.Count);
        Pilot();CityLogicValidation.Run();Physical(network);
        string report=$"EUROPEAN TRAFFIC {(errors.Count==0?"PASS":"FAIL")}: roads={network.Roads.Count}; lanes={network.Lanes.Count}; movements={network.Movements.Count}; checks={checks}; physicalSamples={physicalSamples}; errors={errors.Count}\n"+string.Join("\n",errors);
        Directory.CreateDirectory("Projektmaterial/Strassenrichtungen");File.WriteAllText("Projektmaterial/Strassenrichtungen/Validierung.txt",report);
        Debug.Log(report);
        if(errors.Count>0)throw new InvalidOperationException("European traffic regression failed: "+errors[0]);
    }
    private static void Graph(NeonEuropeanRoadNetwork.Network n)
    {
        var second=NeonEuropeanRoadNetwork.Build();
        Check(n.Lanes.Count==second.Lanes.Count&&n.Movements.Count==second.Movements.Count,"Non-deterministic graph");
        var ids=new HashSet<string>();
        var outgoing=new HashSet<string>();foreach(var movement in n.Movements)outgoing.Add(movement.From.Id);
        foreach(var lane in n.Lanes)
        {
            Check(ids.Add(lane.Id),"Duplicate lane "+lane.Id);
            Check(lane.Points.Count>=2&&NeonEuropeanRoadNetwork.Length(lane.Points)>.001f,"Empty lane "+lane.Id);
            if(lane.Road.OneWay)Check(lane.Forward,"Wrong-way one-way lane "+lane.Id);
            if(lane.EndsAtBarrier)Check(!outgoing.Contains(lane.Id),"Closed motorway endpoint connects onward "+lane.Id);
            // Measure against the actual road generator, not the offset helper.
            if(!lane.Road.OneWay)foreach(Vector3 p in lane.Points)
            {
                float best=float.PositiveInfinity,side=0f;
                var line=lane.Road.Points;
                for(int i=1;i<line.Count;i++)
                {
                    Vector3 d=line[i]-line[i-1];float t=Mathf.Clamp01(Vector3.Dot(p-line[i-1],d)/d.sqrMagnitude);
                    Vector3 q=line[i-1]+d*t;float distance=(q-p).sqrMagnitude;
                    if(distance<best){best=distance;side=Vector3.Dot(p-q,NeonEuropeanRoadNetwork.Right(lane.Forward?d:-d));}
                }
                Check(side>.4f&&side<lane.Road.Width*.5f,"Lane crosses centre/edge "+lane.Id+" at "+p+" side="+side);
            }
            if(lane.Road.Kind==NeonEuropeanRoadNetwork.RoadKind.Roundabout)
            {
                for(int i=1;i<lane.Points.Count;i++)
                {
                    Vector3 centre=lane.Road.SourceId.StartsWith(NeonEuropeanRoadNetwork.MasterPlanRoundaboutPrefix,StringComparison.Ordinal)
                        ?NeonMasterPlanRoundabouts.Center:new Vector3(1500,0,500);
                    Vector3 a=lane.Points[i-1]-centre,b=lane.Points[i]-centre;
                    Check(a.x*b.z-a.z*b.x>0f,"Clockwise roundabout "+lane.Id);
                }
            }
        }
        int merges=0,diverges=0,roundEntries=0,signals=0;
        foreach(var m in n.Movements)
        {
            Check(m.From.End==m.To.Start,"Movement jumps nodes "+m.Id);
            Check(m.From.Road!=m.To.Road,"Immediate U-turn "+m.Id);
            Check(Vector3.Distance(m.From.Points[m.From.Points.Count-1],m.Points[0])<.01f&&Vector3.Distance(m.To.Points[0],m.Points[m.Points.Count-1])<.01f,"Disconnected movement "+m.Id);
            Check(Vector3.Dot(NeonEuropeanRoadNetwork.Tangent(m.From.Points,true),NeonEuropeanRoadNetwork.Tangent(m.To.Points,false))>-.87f,"Reversing movement "+m.Id);
            if(m.Direction==NeonEuropeanRoadNetwork.Turn.Merge){merges++;Check(m.To.Index==1&&m.Rule==NeonEuropeanRoadNetwork.Priority.MergeYield,"Wrong motorway merge "+m.Id);}
            if(m.Direction==NeonEuropeanRoadNetwork.Turn.Diverge){diverges++;Check(m.From.Index==1,"Exit from inner motorway lane "+m.Id);}
            if(m.Direction==NeonEuropeanRoadNetwork.Turn.LaneChange)
                Check(m.From.Road.SourceId==m.To.Road.SourceId&&m.Rule==NeonEuropeanRoadNetwork.Priority.LaneChangeYield&&NeonEuropeanRoadNetwork.Length(m.Points)>40f,"Unsafe lane-change link "+m.Id);
            if(m.Rule==NeonEuropeanRoadNetwork.Priority.YieldToCirculating)roundEntries++;
            if(m.Rule==NeonEuropeanRoadNetwork.Priority.Signal)signals++;
        }
        Check(merges==6&&diverges==6,"Expected four junction plus two terminal entrances/exits, got "+merges+"/"+diverges);
        if(merges!=6||diverges!=6)
            foreach(var lane in n.Lanes)if(lane.Road.Kind==NeonEuropeanRoadNetwork.RoadKind.Ramp)
            {
                int links=0;foreach(var m in n.Movements)if(m.From==lane&&m.Direction==NeonEuropeanRoadNetwork.Turn.Merge||m.To==lane&&m.Direction==NeonEuropeanRoadNetwork.Turn.Diverge)links++;
                if(links!=1)Check(false,"Missing motorway connection: "+lane.Id+" nodes="+lane.Start+">"+lane.End);
            }
        int expectedRoundEntries=NeonMasterPlanRoundabouts.Enabled?8:4;
        Check(roundEntries==expectedRoundEntries,"Expected "+expectedRoundEntries+" yield-controlled roundabout entrances, got "+roundEntries);
        Check(signals==12,"Expected twelve signal-controlled workshop movements, got "+signals);
        for(int z=0;z<10;z++)for(int x=0;x<10;x++)foreach(var s in NeonOpenWorldRoads.GetLaneSegments(x,z))
        {
            Vector3 mid=(s.start+s.end)*.5f,d=s.end-s.start;
            if(Mathf.Abs(d.z)<.001f)
            {
                float axis=Mathf.Abs(mid.z-100f)<10f?100f:Mathf.Round(mid.z/1000f)*1000f;
                Check(d.x>0?mid.z<axis:mid.z>axis,"Legacy horizontal lane on left at "+mid);
            }
        }
    }
    private static Vector2 XZ(Vector3 p)=>new Vector2(p.x,p.z);
    private static bool RouteTo(NeonGpsRoute gps,Vector3 start,Vector3 destination)=>
        gps.Calculate(start,XZ(destination),destination.y>NeonOpenWorldRoads.RoadHeight+3f?NeonGpsRoute.TargetLevel.Upper:NeonGpsRoute.TargetLevel.Ground);
    private static void Navigation(NeonEuropeanRoadNetwork.Network n)
    {
        var gps=new NeonGpsRoute();
        Vector3 workshopStart=new Vector3(3.5f,NeonOpenWorldRoads.RoadHeight,80f);
        var sources=new HashSet<string>();
        foreach(var lane in n.Lanes)
            if(!lane.Road.SourceId.StartsWith("p5a2:axis:",StringComparison.Ordinal)&&lane.Road.Kind!=NeonEuropeanRoadNetwork.RoadKind.Motorway&&lane.Road.Kind!=NeonEuropeanRoadNetwork.RoadKind.Ramp&&sources.Add(lane.Road.SourceId))
            Check(RouteTo(gps,workshopStart,NeonEuropeanRoadNetwork.Sample(lane.Points,NeonEuropeanRoadNetwork.Length(lane.Points)*.5f)),"No legal city-to-region route: "+lane.Road.SourceId);
        Check(RouteTo(gps,workshopStart,NeonPhase5A3Highway.LanePoint(0,-1,0)),"Inner eastbound motorway lane inaccessible from an entrance");
        Check(RouteTo(gps,workshopStart,NeonPhase5A3Highway.LanePoint(0,1,0)),"Inner westbound motorway lane inaccessible from an entrance");
        // Run through every directed lane and every permitted connector.
        foreach(var lane in n.Lanes)
        {
            float length=NeonEuropeanRoadNetwork.Length(lane.Points),margin=Mathf.Min(1f,length*.2f);
            Vector3 a=NeonEuropeanRoadNetwork.Sample(lane.Points,margin),b=NeonEuropeanRoadNetwork.Sample(lane.Points,length-margin);
            if(Vector3.Distance(a,b)<.1f)continue;
            Check(RouteTo(gps,a,b),"GPS cannot drive lane "+lane.Id);
        }
        foreach(var move in n.Movements)
        {
            var a=move.From.Points;var b=move.To.Points;
            Vector3 start=NeonEuropeanRoadNetwork.Sample(a,Mathf.Max(0f,NeonEuropeanRoadNetwork.Length(a)-4f));
            Vector3 end=NeonEuropeanRoadNetwork.Sample(b,4f);
            Check(RouteTo(gps,start,end),"GPS cannot follow manoeuvre "+move.Id);
            Check(gps.Distance<Vector3.Distance(start,end)+100f,"GPS detours around permitted manoeuvre "+move.Id);
        }
        var one=new NeonGpsRoute(new[]{new NeonGpsRoute.RoadInput("a","b",new[]{new Vector2(0,0),new Vector2(100,0)},true)});
        Check(one.Calculate(new Vector2(10,0),new Vector2(90,0)),"One-way forward rejected");
        Check(!one.Calculate(new Vector2(90,0),new Vector2(10,0)),"One-way reverse accepted");
        var arrival=new NeonGpsRoute(new[]{
            new NeonGpsRoute.RoadInput("east:a","east:b",new[]{new Vector3(0,Y,-3.5f),new Vector3(100,Y,-3.5f)},"same-street"),
            new NeonGpsRoute.RoadInput("west:a","west:b",new[]{new Vector3(100,Y,3.5f),new Vector3(0,Y,3.5f)},"same-street")});
        Check(arrival.Calculate(new Vector3(90,Y,3.5f),new Vector2(10,-3.5f))&&arrival.Points[arrival.Points.Count-1].y>0f,"Map arrival forces an unreachable opposite lane");
        var bridge=new NeonGpsRoute(new[]{new NeonGpsRoute.RoadInput("top:a","top:b",new[]{new Vector3(-50,6,0),new Vector3(50,6,0)}),new NeonGpsRoute.RoadInput("low:a","low:b",new[]{new Vector3(0,0,-50),new Vector3(0,0,50)})});
        Check(!bridge.Calculate(new Vector3(-25,6,0),new Vector2(0,25)),"False bridge to ground connection");
        Check(bridge.Calculate(new Vector3(-25,6,0),new Vector2(25,0)),"Elevated lane unavailable");
        // Same contract for tunnels: separate node IDs and height forbid an
        // accidental connection to a road on the terrain above the tunnel.
        var tunnel=new NeonGpsRoute(new[]{new NeonGpsRoute.RoadInput("t:a","t:b",new[]{new Vector3(-50,-8,0),new Vector3(50,-8,0)}),new NeonGpsRoute.RoadInput("g:a","g:b",new[]{new Vector3(0,0,-50),new Vector3(0,0,50)})});
        Check(!tunnel.Calculate(new Vector3(-25,-8,0),new Vector2(0,25)),"False tunnel to surface connection");
        Check(tunnel.Calculate(new Vector3(-25,-8,0),new Vector2(25,0)),"Tunnel forward route rejected");
    }
    private static void Pilot()
    {
        var pilot=NeonDistrict.LivingCity.CityRoadNetwork.BuildPilot();
        foreach(var r in pilot.Routes)
        {
            Check(r.TrafficMovement!=null&&r.TrafficMovement.Rule==NeonEuropeanRoadNetwork.Priority.Signal,"AI route lacks shared signal rule "+r.Id);
            Vector3 a=r.Points[0],b=r.Points[r.Points.Length-1];
            Vector3 into=(r.Points[1]-a).normalized,outof=(b-r.Points[r.Points.Length-2]).normalized;
            Check(Vector3.Dot(a-NeonDistrict.LivingCity.CityRoadNetwork.Center,NeonEuropeanRoadNetwork.Right(into))>3f,"AI approach uses left lane "+r.Id);
            Check(Vector3.Dot(b-NeonDistrict.LivingCity.CityRoadNetwork.Center,NeonEuropeanRoadNetwork.Right(outof))>3f,"AI turn exits into opposing lane "+r.Id);
            Check(Vector3.Distance(r.Sample(r.StopDistance),r.TrafficMovement.Points[0])<.1f,"AI stop differs from shared stop line "+r.Id);
        }
    }
    private static void Physical(NeonEuropeanRoadNetwork.Network n)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var root=new GameObject("TEMP European traffic physical audit");
        var material=new Material(Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard"));
        material.color=new Color(.11f,.12f,.13f);
        var paint=new Material(material){color=Color.white};var paving=new Material(material){color=new Color(.45f,.46f,.44f)};
        try
        {
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)NeonOpenWorldRoads.BuildChunk(root.transform,x,z,material,paint);
            NeonPhase5ARoadMeshes.Build(NeonPhase5AIntegration.PilotNetwork,root.transform,material,paving,paint,true);
            NeonPhase5A3ResidentialRoads.BuildChunk(root.transform,3,6,material,paving,paint);
            Type ring=Type.GetType("NeonRingCircuit, Assembly-CSharp");
            if(ring!=null)
            {
                var ringObject=new GameObject("TEMP existing Neon Ring collision source");ringObject.transform.SetParent(root.transform,false);
                var component=ringObject.AddComponent(ring);ring.GetMethod("Build").Invoke(component,new object[]{material});
            }
            var original=GameObject.CreatePrimitive(PrimitiveType.Cube);original.name="Original workshop road";original.transform.SetParent(root.transform);original.transform.position=new Vector3(0,Y-.05f,5);original.transform.localScale=new Vector3(16,.1f,130);
            var apron=GameObject.CreatePrimitive(PrimitiveType.Cube);apron.name="Raceway entrance apron";apron.transform.SetParent(root.transform);apron.transform.position=new Vector3(2014,-.025f,650);apron.transform.localScale=new Vector3(14,.1f,34);
            original.GetComponent<Renderer>().sharedMaterial=material;apron.GetComponent<Renderer>().sharedMaterial=material;
            var workshopObject=new GameObject("TEMP existing workshop collision source");workshopObject.transform.SetParent(root.transform,false);
            var workshop=workshopObject.AddComponent<NeonTuningWorkshop>();
            typeof(NeonTuningWorkshop).GetMethod("Build",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(workshop,null);
            Physics.SyncTransforms();
            foreach(var box in workshop.GetComponentsInChildren<BoxCollider>())if(box.name=="Driveway apron")NeonAutobahnPublicConnection.Ensure(root.transform,box,material);
            foreach(var lane in n.Lanes)ProbePath(lane.Points,lane.Id,10f);
            foreach(var move in n.Movements)ProbePath(move.Points,move.Id,2f);
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-traffic-previews")>=0)Previews(root.transform);
        }
        finally{UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(material);UnityEngine.Object.DestroyImmediate(paint);UnityEngine.Object.DestroyImmediate(paving);}
    }
    private static void Previews(Transform root)
    {
        if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)throw new InvalidOperationException("Preview needs a graphics device");
        Directory.CreateDirectory("Projektmaterial/Vorschauen/Strassenrichtungen");
        var lightObject=new GameObject("Audit daylight");lightObject.transform.SetParent(root);lightObject.transform.rotation=Quaternion.Euler(65,20,0);
        var light=lightObject.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.7f;
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.65f,.65f,.65f);
        var cameraObject=new GameObject("Audit camera");cameraObject.transform.SetParent(root);
        var camera=cameraObject.AddComponent<Camera>();camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.25f,.29f,.25f);camera.farClipPlane=1500f;
        var target=new RenderTexture(1600,1000,24);camera.targetTexture=target;
        try
        {
            Capture("01-Werkstatt",new Vector3(0,100,100),80);
            Capture("02-Kreuzung",new Vector3(500,100,500),85);
            Capture("03-Kreisverkehr",new Vector3(1500,200,500),85);
            Capture("04-Autobahn",new Vector3(-2000,800,2500),260);
            foreach(var movement in NeonEuropeanRoadNetwork.Shared.Movements)
                if(movement.Rule==NeonEuropeanRoadNetwork.Priority.YieldToCirculating)
                {
                    var lane=movement.From;Vector3 f=NeonEuropeanRoadNetwork.Tangent(lane.Points,true);
                    Vector3 sign=lane.Points[lane.Points.Count-1]+NeonEuropeanRoadNetwork.Right(f)*(lane.Road.Width*.5f-.7f);
                    camera.orthographic=false;camera.fieldOfView=40f;camera.transform.position=sign-f*11f+Vector3.up*3.5f;
                    camera.transform.LookAt(sign+Vector3.up*2.7f);Save("05-Kreisverkehr-Schilder");break;
                }
            void Capture(string name,Vector3 position,float size)
            {
                camera.transform.position=position;camera.transform.rotation=Quaternion.Euler(90,0,0);camera.orthographicSize=size;Save(name);
            }
            void Save(string name)
            {
                // Warm the first camera submission before reading the preview.
                camera.Render();
                camera.Render();
                RenderTexture previous=RenderTexture.active;RenderTexture.active=target;
                var texture=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                try{texture.ReadPixels(new Rect(0,0,target.width,target.height),0,0);texture.Apply();File.WriteAllBytes("Projektmaterial/Vorschauen/Strassenrichtungen/"+name+".png",texture.EncodeToPNG());}
                finally{RenderTexture.active=previous;UnityEngine.Object.DestroyImmediate(texture);}
            }
        }
        finally{camera.targetTexture=null;target.Release();UnityEngine.Object.DestroyImmediate(target);}
    }
    private const float Y=NeonOpenWorldRoads.RoadHeight;
    private static void ProbePath(IReadOnlyList<Vector3> path,string id,float step)
    {
        float length=NeonEuropeanRoadNetwork.Length(path);int count=Mathf.Max(1,Mathf.CeilToInt(length/step));
        bool reported=false;
        for(int i=0;i<=count;i++)
        {
            float station=length*i/count;
            Vector3 center=NeonEuropeanRoadNetwork.Sample(path,station);
            Vector3 tangent=NeonEuropeanRoadNetwork.Sample(path,Mathf.Min(length,station+.25f))-NeonEuropeanRoadNetwork.Sample(path,Mathf.Max(0f,station-.25f));
            foreach(float offset in new[]{-.75f,0f,.75f})
            {
            Vector3 p=center+NeonEuropeanRoadNetwork.Right(tangent)*offset;physicalSamples++;
            bool road=false;string obstruction=null;
            foreach(var hit in Physics.RaycastAll(p+Vector3.up*1.5f,Vector3.down,2f))
            {
                if(Mathf.Abs(hit.point.y-p.y)<.08f)road=true;
                if(hit.point.y>p.y+.08f)obstruction=hit.collider.name;
            }
            if(road&&obstruction==null)checks++;
            else if(!reported){Check(false,"Road gap/obstruction "+id+" at "+p+" obstacle="+obstruction);reported=true;}
            }
        }
    }
}
#endif
