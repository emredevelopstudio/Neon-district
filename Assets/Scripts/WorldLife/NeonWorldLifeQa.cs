using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

/// <summary>Opt-in Suzuka-only actual-scene inspection; setup uses teleports, not an automated driving claim.</summary>
[DefaultExecutionOrder(12500)]
public sealed class NeonWorldLifeQa : MonoBehaviour
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    [Serializable] sealed class GroupResult
    {
        public string id,name,image;
        public int expectedInstances,actualInstances,footProbes,scopeChecks,trackCorridorChecks,pitCorridorChecks,accessCorridorChecks,renderers,colliders,frameSamples;
        public float maxGap,maxEmbed,meanFrameMs,p95FrameMs;
        public Vector3 eye,target,carPosition;
        public bool passed,framebufferValid,circuitOwned;
    }
    [Serializable] sealed class StreamingResult
    {
        public string group;
        public Vector3 departure,remote;
        public float remoteDistance;
        public string originalInstanceId,reloadedInstanceId;
        public bool unloaded,reloaded;
    }
    [Serializable] sealed class Report
    {
        public bool passed,diagnostic,startupReady,internetOriginalsOnly=true,suzukaOnly,allGroupsSurveyed,overviewFramebufferValid;
        public string error,unity,gpu,groupFilter,scope="Suzuka circuit only",overviewImage,garageApproachImage,captureMethod="Actual main-scene framebuffer; production materials and lighting. Camera poses and vehicle setups are inspection teleports, not a driving benchmark.";
        public Vector3 overviewEye,overviewTarget;
        public float elapsed;
        public int expectedGroups,surveyedGroups,totalInstances,totalFootProbes,streamingUnloadChecks;
        public List<GroupResult> groups=new List<GroupResult>();
        public List<StreamingResult> streaming=new List<StreamingResult>();
    }
    readonly Report report=new Report();
    string output; bool done; double started,nextStatus;
    PrototypeCarController car; Rigidbody body; PrototypeFollowCamera follow; Camera camera;
    NeonWorldStreamer streamer; string currentGroup="startup";
    NeonWorldLifeRuntime.Group lastGroup;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Application.isEditor||Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-worldlife-qa")<0)return;
        new GameObject("Suzuka original scenery opt-in Windows survey").AddComponent<NeonWorldLifeQa>();
    }
    IEnumerator Start()
    {
        started=Time.realtimeSinceStartupAsDouble;nextStatus=started+15;Application.runInBackground=true;
        string[] args=Environment.GetCommandLineArgs();
        for(int i=0;i+1<args.Length;i++)
        {
            if(args[i]=="-neon-worldlife-output")output=args[i+1];
            if(args[i]=="-neon-worldlife-qa-group")report.groupFilter=args[i+1];
        }
        output=Path.GetFullPath(string.IsNullOrEmpty(output)?Path.Combine(Application.persistentDataPath,"WorldLife-QA"):output);
        Directory.CreateDirectory(output);
        report.unity=Application.unityVersion;report.gpu=SystemInfo.graphicsDeviceName+" / "+SystemInfo.graphicsDeviceType;
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0&&!done)
        {
            IEnumerator work=stack.Peek();bool more=false;object next=null;Exception error=null;
            try{more=work.MoveNext();if(more)next=work.Current;}catch(Exception e){error=e;}
            if(error!=null){Finish(false,error.ToString());break;}
            if(!more){(work as IDisposable)?.Dispose();stack.Pop();continue;}
            if(next is IEnumerator nested)stack.Push(nested);else yield return next;
        }
        while(stack.Count>0)(stack.Pop() as IDisposable)?.Dispose();
    }
    IEnumerator Run()
    {
        Screen.SetResolution(1600,900,FullScreenMode.Windowed);
        yield return null;yield return null;
        report.diagnostic=NeonSaveSystem.IsDiagnosticRun;Require(report.diagnostic,"Diagnostic save guard missing");
        Require(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null,"A visible GPU player is required");
        bool skip=Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-skip-menu")>=0;
        if(!skip)
        {
            while(NeonWorldLoading.ReleaseCount<1||NeonWorldLoading.IsLoading)yield return null;
            Require(NeonWorldLoading.Succeeded,"Startup load failed: "+NeonWorldLoading.Error);
        }
        car=FindFirstObjectByType<PrototypeCarController>();Require(car!=null,"Player missing");
        body=car.GetComponent<Rigidbody>();Require(body!=null,"Vehicle physics body missing");
        streamer=FindFirstObjectByType<NeonWorldStreamer>();Require(streamer!=null,"World streamer missing");
        var pause=FindFirstObjectByType<NeonPauseMenu>();
        if(!skip)while(pause==null||!pause.MainMenuOpen){pause=FindFirstObjectByType<NeonPauseMenu>();yield return null;}
        if(pause!=null&&NeonPauseMenu.IsPaused)typeof(NeonPauseMenu).GetMethod("Resume",Private).Invoke(pause,null);
        Time.timeScale=1;
        var walker=car.GetComponent<GarageFirstPerson>();
        if(walker!=null&&walker.IsOnFoot)typeof(GarageFirstPerson).GetMethod("EnterCar",Private).Invoke(walker,null);
        var villa=car.GetComponent<VillaGarageTransition>();if(villa!=null&&villa.InVilla)Require(villa.LeaveVilla(),"Could not leave house");
        car.ClearDriverInput();car.EngineRunning=false;
        body.isKinematic=false;body.constraints=RigidbodyConstraints.FreezeAll;
        follow=FindFirstObjectByType<PrototypeFollowCamera>();Require(follow!=null,"Gameplay camera controller missing");
        camera=follow.GetComponent<Camera>();Require(camera!=null,"Gameplay camera missing");
        streamer.player=car.transform;
        report.startupReady=true;
        while(NeonWorldLifeRuntime.Instance==null)yield return null;
        Require(NeonWorldLifeRuntime.Groups.Count>0,"No Suzuka scenery definitions");
        report.expectedGroups=NeonWorldLifeRuntime.Groups.Count;
        var ids=new HashSet<string>();
        foreach(var group in NeonWorldLifeRuntime.Groups)
        {
            Require(group.Suzuka&&group.Id.StartsWith("suzuka_",StringComparison.Ordinal)&&ids.Add(group.Id),"Outside-Suzuka or duplicate group definition: "+group.Id);
            Require(NeonSuzukaSite.Contains(group.Center),"Group center is outside Suzuka: "+group.Id);
            foreach(var placed in group.Placements)
                Require(NeonSuzukaSite.Contains(placed.Position),"Authored original asset is outside Suzuka: "+group.Id+"/"+placed.AssetId);
        }
        report.suzukaOnly=true;
        int visited=0;
        foreach(var group in NeonWorldLifeRuntime.Groups)
        {
            if(!string.IsNullOrEmpty(report.groupFilter)&&group.Id!=report.groupFilter)continue;
            yield return Survey(group);visited++;
        }
        Require(visited>0,"No survey groups matched");
        report.surveyedGroups=visited;report.allGroupsSurveyed=visited==report.expectedGroups;
        if(string.IsNullOrEmpty(report.groupFilter))Require(report.allGroupsSurveyed,"The full Suzuka survey did not inspect every defined group");
        Require(NeonWorldLifeRuntime.Instance.MissingAssetCount==0,"One or more prefab resources are missing");
        yield return VerifyStreaming();
        yield return CaptureOverview();
        yield return CaptureGarageApproach();
        Finish(true,null);
    }
    IEnumerator Survey(NeonWorldLifeRuntime.Group group)
    {
        currentGroup=group.Id;
        var row=new GroupResult{id=group.Id,name=group.Name,expectedInstances=group.Placements.Length,eye=group.SurveyEye,target=group.SurveyTarget};
        report.groups.Add(row);
        follow.enabled=true;
        body.linearVelocity=body.angularVelocity=Vector3.zero;
        body.position=group.SurveyCarPosition;
        Vector3 heading=Vector3.ProjectOnPlane(group.SurveyHeading,Vector3.up);
        body.rotation=Quaternion.LookRotation(heading.sqrMagnitude>.001f?heading:Vector3.forward);
        car.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
        row.carPosition=body.position;
        Require(group.Suzuka,"Outside-Suzuka group cannot be surveyed: "+group.Id);
        yield return PrepareSuzuka();
        Require(NeonWorldLoading.Succeeded&&!NeonWorldLoading.IsLoading,"Local loading failed at "+group.Id+": "+NeonWorldLoading.Error);
        double readyUntil=Time.realtimeSinceStartupAsDouble+90;
        while(!NeonWorldLifeRuntime.Instance.IsGroupReady(group.Id))
        {Require(Time.realtimeSinceStartupAsDouble<readyUntil,"Placement readiness timeout at "+group.Id);yield return null;}
        // Finish source visual-detail coroutines before inspecting the final view.
        for(int frame=0;frame<45;frame++)yield return null;
        var root=NeonWorldLifeRuntime.Instance.GetGroupRoot(group.Id);Require(root!=null,"Missing group root "+group.Id);
        Require(root.transform.IsChildOf(NeonSuzukaRuntime.Instance.Circuit.transform),"Group is not owned by the Suzuka circuit: "+group.Id);
        row.circuitOwned=true;
        Physics.SyncTransforms();
        var instances=root.GetComponentsInChildren<NeonWorldLifePlaced>();
        row.actualInstances=instances.Length;Require(instances.Length==group.Placements.Length,"Incomplete group "+group.Id);
        ValidateActiveScope();
        foreach(var placed in instances)
        {
            Require(Mathf.Abs(placed.transform.position.y-placed.GroundY)<.01f,"Prefab pivot differs from recorded ground: "+placed.name);
            var lod=placed.GetComponent<LODGroup>();Require(lod!=null,"Placed asset has no LOD group: "+placed.name);
            foreach(var renderer in lod.GetLODs()[0].renderers)
            {
                Require(renderer!=null,"Null LOD renderer");row.renderers++;
                foreach(var material in renderer.sharedMaterials)Require(material!=null&&material.shader!=null&&material.shader.name!="Hidden/InternalErrorShader","Broken rendered material "+placed.name);
            }
            row.colliders+=placed.GetComponentsInChildren<Collider>().Length;
            row.scopeChecks++;
            ProbeFeet(placed,lod.GetLODs()[0].renderers,row);
        }
        row.trackCorridorChecks=CheckCorridor(NeonSuzukaCircuit.Centerline,NeonSuzukaCircuit.RoadWidth*.5f+1f,"main track");
        row.pitCorridorChecks=CheckCorridor(NeonSuzukaCircuit.PitLine,5.5f,"pit lane");
        row.accessCorridorChecks=CheckCorridor(NeonSuzukaCircuit.AccessLine,7f,"access road");
        follow.enabled=false;
        camera.transform.SetPositionAndRotation(group.SurveyEye,Quaternion.LookRotation(group.SurveyTarget-group.SurveyEye));
        camera.fieldOfView=57f;camera.nearClipPlane=.10f;
        for(int frame=0;frame<30;frame++)yield return null;
        var frames=new List<float>();
        for(int frame=0;frame<60;frame++){yield return null;frames.Add(Time.unscaledDeltaTime*1000f);}
        frames.Sort();float total=0;foreach(float ms in frames)total+=ms;
        row.frameSamples=frames.Count;row.meanFrameMs=total/frames.Count;row.p95FrameMs=frames[Mathf.CeilToInt(frames.Count*.95f)-1];
        yield return new WaitForEndOfFrame();
        row.image=CaptureFramebuffer(group.Id);row.framebufferValid=true;
        row.passed=true;report.totalInstances+=row.actualInstances;report.totalFootProbes+=row.footProbes;
        lastGroup=group;
        Save();Debug.Log("WORLDLIFE GROUP PASS "+JsonUtility.ToJson(row));
    }
    void ProbeFeet(NeonWorldLifePlaced placed,Renderer[] renderers,GroupResult row)
    {
        var feet=new Dictionary<Vector2Int,Vector3>();float low=float.PositiveInfinity;
        var vertices=new List<Vector3>();
        foreach(var renderer in renderers)
        {
            var filter=renderer.GetComponent<MeshFilter>();Require(filter!=null&&filter.sharedMesh!=null,"Missing placed mesh");
            foreach(Vector3 vertex in filter.sharedMesh.vertices)
            {
                Vector3 p=placed.transform.InverseTransformPoint(renderer.transform.TransformPoint(vertex));vertices.Add(p);low=Mathf.Min(low,p.y);
            }
        }
        foreach(Vector3 local in vertices)
        {
            if(local.y>low+.030f)continue;
            Vector3 p=placed.transform.TransformPoint(local);
            var key=new Vector2Int(Mathf.RoundToInt(p.x*10),Mathf.RoundToInt(p.z*10));
            if(!feet.TryGetValue(key,out Vector3 prior)||p.y<prior.y)feet[key]=p;
        }
        Require(feet.Count>0,"No asset support feet "+placed.name);
        foreach(Vector3 p in feet.Values)
        {
            float top=float.NegativeInfinity;
            foreach(var hit in Physics.RaycastAll(p+Vector3.up*.12f,Vector3.down,.5f,~0,QueryTriggerInteraction.Ignore))
            {
                if(hit.collider.GetComponentInParent<NeonWorldLifePlaced>()!=null||hit.collider.transform.IsChildOf(car.transform)||hit.normal.y<.7f)continue;
                top=Mathf.Max(top,hit.point.y);
            }
            Require(!float.IsNegativeInfinity(top),"Unsupported asset foot "+placed.name+" at "+p);
            float gap=p.y-top;row.maxGap=Mathf.Max(row.maxGap,gap);row.maxEmbed=Mathf.Max(row.maxEmbed,-gap);row.footProbes++;
            Require(gap<=.06f&&gap>=-.08f,"Asset floats or is buried: "+placed.name+" at "+p+" gap="+gap);
        }
    }
    void ValidateActiveScope()
    {
        foreach(var placed in FindObjectsByType<NeonWorldLifePlaced>(FindObjectsSortMode.None))
        {
            Require(placed.GroupId.StartsWith("suzuka_",StringComparison.Ordinal),"Outside-Suzuka live asset: "+placed.name);
            Require(placed.transform.IsChildOf(NeonSuzukaRuntime.Instance.Circuit.transform),"Original asset has a non-Suzuka owner: "+placed.name);
            Require(NeonSuzukaSite.Contains(placed.transform.position),"Original asset pivot is outside Suzuka: "+placed.name);
            foreach(var renderer in placed.GetComponentsInChildren<Renderer>())
                Require(NeonSuzukaSite.Contains(renderer.bounds.min)&&NeonSuzukaSite.Contains(renderer.bounds.max),"Visible original asset extends outside Suzuka: "+placed.name);
            foreach(var collider in placed.GetComponentsInChildren<Collider>())
                Require(NeonSuzukaSite.Contains(collider.bounds.min)&&NeonSuzukaSite.Contains(collider.bounds.max),"Original asset collision extends outside Suzuka: "+placed.name);
        }
    }
    static int CheckCorridor(IReadOnlyList<Vector3> line,float halfWidth,string label)
    {
        int checkedSegments=0;
        // Full existing road widths plus 1m at either edge, through a 2.7m
        // vehicle-height volume. Height follows each source segment, preserving
        // the separation between Suzuka's bridge and the road underneath it.
        for(int i=0;i+1<line.Count;i++)
        {
            Vector3 delta=line[i+1]-line[i];float length=delta.magnitude;if(length<.001f)continue;
            Quaternion rotation=Quaternion.LookRotation(delta,Vector3.up);
            Vector3 center=(line[i]+line[i+1])*.5f+rotation*new Vector3(0,1.25f,0);
            foreach(var collider in Physics.OverlapBox(center,new Vector3(halfWidth,1.35f,length*.5f+.03f),rotation,~0,QueryTriggerInteraction.Ignore))
            {
                var placed=collider.GetComponentInParent<NeonWorldLifePlaced>();
                Require(placed==null,"Downloaded scenery obstructs "+label+" (including 1m safety margin), segment "+i+": "+(placed!=null?placed.name:""));
            }
            checkedSegments++;
        }
        Require(checkedSegments>0,"No source road segments for "+label);return checkedSegments;
    }
    IEnumerator PrepareSuzuka()
    {
        double deadline=Time.realtimeSinceStartupAsDouble+120;
        while(!NeonSuzukaRuntime.EnsureAvailable()||!NeonSuzukaRuntime.Instance.Ready)
        {Require(Time.realtimeSinceStartupAsDouble<deadline,"Suzuka load timeout");yield return null;}
        yield return NeonWorldLoading.PrepareLocal(NeonSuzukaRuntime.Instance.Grass,body.position);
        Require(NeonWorldLoading.Succeeded&&!NeonWorldLoading.IsLoading,"Suzuka local preparation failed: "+NeonWorldLoading.Error);
    }
    void SetVehicle(Vector3 position,Vector3 heading)
    {
        follow.enabled=true;body.linearVelocity=body.angularVelocity=Vector3.zero;
        body.position=position;body.rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(heading,Vector3.up).normalized);
        car.transform.SetPositionAndRotation(body.position,body.rotation);Physics.SyncTransforms();
    }
    IEnumerator VerifyStreaming()
    {
        currentGroup="Suzuka streaming unload/reload";
        var initial=NeonWorldLifeRuntime.Instance.GetGroupRoot(lastGroup.Id);
        Require(initial!=null,"Last inspected group is missing before streaming check");
        float best=-1,station=0;
        for(float s=0;s<NeonSuzukaCircuit.Length;s+=50f)
        {
            float distance=FlatDistance(NeonSuzukaCircuit.Point(s),lastGroup.Center);
            if(distance>best){best=distance;station=s;}
        }
        Require(best>750f,"Suzuka has no sufficiently distant streaming test location");
        var row=new StreamingResult{group=lastGroup.Id,departure=body.position,remote=NeonSuzukaCircuit.Point(station)+Vector3.up*.9f,remoteDistance=best,originalInstanceId=initial.GetEntityId().ToString()};
        report.streaming.Add(row);
        SetVehicle(row.remote,NeonSuzukaCircuit.Forward(station));yield return PrepareSuzuka();
        double until=Time.realtimeSinceStartupAsDouble+10;
        while(NeonWorldLifeRuntime.Instance.GetGroupRoot(lastGroup.Id)!=null)
        {Require(Time.realtimeSinceStartupAsDouble<until,"Suzuka scenery failed to unload beyond 750m: "+lastGroup.Id);yield return null;}
        row.unloaded=true;report.streamingUnloadChecks++;
        SetVehicle(lastGroup.SurveyCarPosition,lastGroup.SurveyHeading);yield return PrepareSuzuka();
        until=Time.realtimeSinceStartupAsDouble+90;
        while(!NeonWorldLifeRuntime.Instance.IsGroupReady(lastGroup.Id))
        {Require(Time.realtimeSinceStartupAsDouble<until,"Suzuka scenery failed to reload: "+lastGroup.Id);yield return null;}
        var reloaded=NeonWorldLifeRuntime.Instance.GetGroupRoot(lastGroup.Id);row.reloadedInstanceId=reloaded.GetEntityId().ToString();
        Require(row.reloadedInstanceId!=row.originalInstanceId&&reloaded.GetComponentsInChildren<NeonWorldLifePlaced>().Length==lastGroup.Placements.Length,"Suzuka reload did not rebuild the complete original group");
        ValidateActiveScope();row.reloaded=true;Save();
    }
    IEnumerator CaptureOverview()
    {
        currentGroup="Suzuka overview";
        SetVehicle(NeonSuzukaCircuit.Point(150f)+Vector3.up*.9f,NeonSuzukaCircuit.Forward(150f));yield return PrepareSuzuka();
        double until=Time.realtimeSinceStartupAsDouble+90;
        foreach(var group in NeonWorldLifeRuntime.Groups)
        {
            if(FlatDistance(group.Center,body.position)>440f)continue;
            while(!NeonWorldLifeRuntime.Instance.IsGroupReady(group.Id))
            {Require(Time.realtimeSinceStartupAsDouble<until,"Overview scenery readiness timeout: "+group.Id);yield return null;}
        }
        ValidateActiveScope();
        report.overviewEye=NeonSuzukaCircuit.Point(150f)-NeonSuzukaCircuit.Side(150f)*110f+Vector3.up*90f;
        report.overviewTarget=NeonSuzukaCircuit.Point(190f)+NeonSuzukaCircuit.Side(190f)*55f;
        follow.enabled=false;camera.transform.SetPositionAndRotation(report.overviewEye,Quaternion.LookRotation(report.overviewTarget-report.overviewEye));
        camera.fieldOfView=60f;camera.farClipPlane=Mathf.Max(1500f,camera.farClipPlane);
        for(int frame=0;frame<45;frame++)yield return null;
        yield return new WaitForEndOfFrame();
        report.overviewImage=CaptureFramebuffer("Suzuka-Original-Assets-Overview");report.overviewFramebufferValid=true;Save();
    }
    IEnumerator CaptureGarageApproach()
    {
        currentGroup="Suzuka garage 19 approach";
        SetVehicle(NeonSuzukaCircuit.PitPoint(299f)+Vector3.up*.9f,NeonSuzukaCircuit.Forward(299f));
        yield return PrepareSuzuka();
        Vector3 center=NeonSuzukaCircuit.Surface(299f,-33.4f);
        center.y=NeonSuzukaCircuit.GroundHeight(center.x,center.z)+.08f;
        Vector3 eye=center+Quaternion.LookRotation(NeonSuzukaCircuit.Side(299f))*new Vector3(8,3.5f,10);
        follow.enabled=false;
        camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(center+Vector3.up*.8f-eye));
        camera.fieldOfView=57f;
        for(int frame=0;frame<45;frame++)yield return null;
        yield return new WaitForEndOfFrame();
        report.garageApproachImage=CaptureFramebuffer("Suzuka-Garage-19-Frei");Save();
    }
    string CaptureFramebuffer(string name)
    {
        Require(!NeonWorldLoading.IsLoading,"Loading cover obscures capture");
        Texture2D pixels=ScreenCapture.CaptureScreenshotAsTexture();Require(pixels!=null,"Framebuffer unavailable");
        try
        {
            Color32[] colors=pixels.GetPixels32();int min=255,max=0,visible=0,sampled=0;
            for(int i=0;i<colors.Length;i+=127)
            {int value=Mathf.Max(colors[i].r,colors[i].g,colors[i].b);min=Mathf.Min(min,value);max=Mathf.Max(max,value);if(value>24)visible++;sampled++;}
            Require(max-min>24&&visible>sampled*.025f,"Blank screenshot; the visible game window is needed for "+name);
            string path=Path.Combine(output,name+".png");File.WriteAllBytes(path,pixels.EncodeToPNG());return path;
        }
        finally{Destroy(pixels);}
    }
    static float FlatDistance(Vector3 a,Vector3 b)=>Vector2.Distance(new Vector2(a.x,a.z),new Vector2(b.x,b.z));
    void Update()
    {
        if(done)return;double now=Time.realtimeSinceStartupAsDouble;
        if(now>=nextStatus)
        {
            nextStatus=now+15;
            Debug.Log($"WORLDLIFE QA STATUS elapsed={now-started:F1}s group={currentGroup} loading={NeonWorldLoading.IsLoading} stage={NeonWorldLoading.Stage} completed={report.groups.FindAll(g=>g.passed).Count} activeGroups={NeonWorldLifeRuntime.Instance?.ActiveGroupCount}");
        }
        if(now-started>900)Finish(false,"World-life survey exceeded 900 seconds");
    }
    void Save()=>File.WriteAllText(Path.Combine(output,"WorldLife-Windows-QA.json"),JsonUtility.ToJson(report,true));
    void Finish(bool passed,string error)
    {
        if(done)return;done=true;report.passed=passed;report.error=error;report.elapsed=(float)(Time.realtimeSinceStartupAsDouble-started);
        try{Save();}catch(Exception e){passed=false;Debug.LogException(e);}
        if(passed)Debug.Log("WORLDLIFE WINDOWS QA PASS "+JsonUtility.ToJson(report));else Debug.LogError("WORLDLIFE WINDOWS QA FAIL "+JsonUtility.ToJson(report));
        Application.Quit(passed?0:1);
    }
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
}
