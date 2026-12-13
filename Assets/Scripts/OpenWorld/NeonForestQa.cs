using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>Opt-in production Windows graphics, exclusion, physics and performance evidence.</summary>
[DefaultExecutionOrder(15000)]
public sealed class NeonForestQa : MonoBehaviour
{
    const string Flag="-neon-forest-qa";
    static string output;
    static readonly WaitForEndOfFrame EndFrame=new WaitForEndOfFrame();
    [Serializable] public sealed class Probe
    {
        public string name,image;
        public string missingDiagnostic;
        public Vector3 eye;
        public int loadedTrees,visibleTrees,drawCalls,grassInstances,grassMissing,frames,nettles,wildflowers;
        public long treeTriangles;
        public float meanFps,p95Ms,maxMs,targetKmh,distance;
        public double forestCpuMeanMs;
    }
    [Serializable] public sealed class Report
    {
        public bool passed,saveProtected;
        public string gpu,api,unity,error,quality;
        public float renderScale,treeDetail;
        public int width,height,treeRays,protectedSurfaceChecks,trailSamples,collisionContacts;
        public int plantMaterialChecks,soilTrailChecks;
        public float collisionSpeedBefore,collisionSpeedAfter,carDistancePastTree,trailPhysicalDistance,trailMaximumDeviation;
        public List<Probe> probes=new List<Probe>();
        public string method="Real Windows production scene/framebuffer. 1080p uncapped daylight. 8-second settled frame samples per site, plus same-camera forests-hidden comparison. Loaded trunk raycasts, independently queried ground/road/building surfaces, trail swept-clearance and support. Actual production car Rigidbody driven into a trunk and propelled along a clear trail. Loading and screenshot time excluded. These are local-device measurements, not a 60 FPS guarantee for every PC or every world coordinate.";
    }
    Report report=new Report();Camera camera;Transform anchor;NeonWorldStreamer streamer;PrototypeCarController car;Rigidbody body;
    NeonForestContactProbe contacts;
    Vector3 viewPosition;Quaternion viewRotation;bool viewPinned;
    double deadline;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,Flag);output=at>=0&&at+1<args.Length?Path.GetFullPath(args[at+1]):null;
        if(output!=null)Application.runInBackground=true;
        SceneManager.sceneLoaded-=Loaded;if(output!=null)SceneManager.sceneLoaded+=Loaded;
    }
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.path=="Assets/OpenWorld/NeonDistrictOpenWorld.unity")new GameObject("Forest Windows acceptance test").AddComponent<NeonForestQa>();
    }
    IEnumerator Start()
    {
        Directory.CreateDirectory(output);deadline=Time.realtimeSinceStartupAsDouble+900;
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0)
        {
            bool next=false;object current=null;
            try{next=stack.Peek().MoveNext();if(next)current=stack.Peek().Current;}
            catch(Exception error){report.error=error.ToString();Debug.LogError("FOREST QA FAILED "+error);Finish(false);yield break;}
            if(!next){stack.Pop();continue;}
            if(current is IEnumerator nested){stack.Push(nested);continue;}
            yield return current;
        }
        Finish(true);
    }
    void Update(){if(Time.realtimeSinceStartupAsDouble>deadline){report.error="Forest QA timeout";Finish(false);}}
    void SetView(Vector3 position,Quaternion rotation)
    {viewPosition=position;viewRotation=rotation;viewPinned=true;camera.transform.SetPositionAndRotation(position,rotation);}
    void LateUpdate(){if(viewPinned&&camera!=null)camera.transform.SetPositionAndRotation(viewPosition,viewRotation);}
    void HoldDiagnosticControls()
    {
        car.enabled=false;
        var hud=car.GetComponent<PrototypeDrivingHUD>();if(hud!=null)hud.enabled=false;
        var trial=car.GetComponent<PrototypeTimeTrial>();if(trial!=null)trial.enabled=false;
        var follow=camera.GetComponent<PrototypeFollowCamera>();if(follow!=null)follow.enabled=false;
    }
    void Finish(bool passed)
    {
        enabled=false;report.passed=passed;NeonForestRenderer.HideForBenchmark=false;
        File.WriteAllText(Path.Combine(output,"report.json"),JsonUtility.ToJson(report,true));Debug.Log("FOREST QA "+(passed?"PASS":"FAIL"));Application.Quit(passed?0:1);
    }
    static void Require(bool condition,string error){if(!condition)throw new InvalidOperationException(error);}
    IEnumerator Run()
    {
        Require(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"Real GPU required");
        for(int i=0;i<50;i++)yield return null;
        report.saveProtected=NeonSaveSystem.IsDiagnosticRun;Require(report.saveProtected,"Diagnostic save guard absent");
        report.gpu=SystemInfo.graphicsDeviceName;report.api=SystemInfo.graphicsDeviceType.ToString();report.unity=Application.unityVersion;
        var args=Environment.GetCommandLineArgs();int qualityAt=Array.IndexOf(args,"-neon-forest-quality");
        if(qualityAt>=0&&qualityAt+1<args.Length&&int.TryParse(args[qualityAt+1],out int quality))
        {quality=Mathf.Clamp(quality,0,QualitySettings.names.Length-1);QualitySettings.SetQualityLevel(quality,false);NeonGraphicsQuality.Apply(quality);}
        report.quality=QualitySettings.names[QualitySettings.GetQualityLevel()];report.treeDetail=NeonNaturePresentation.DetailScale;
        var bank=Resources.Load<NeonForestBank>("NeonForest/Bank");Require(bank!=null,"Vegetation bank missing");
        foreach(var parts in new[]{bank.shrubs,bank.ferns,bank.nettles,bank.wildflowers})
        {
            Require(parts!=null&&parts.Length>0,"Understory model absent");
            foreach(var part in parts){Require(part.material.enableInstancing&&part.material.shader.isSupported&&part.material.GetTexture("_BaseMap")!=null,"URP plant material unsupported");report.plantMaterialChecks++;}
        }
        var pipeline=GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;report.renderScale=pipeline!=null?pipeline.renderScale:1;
        car=FindFirstObjectByType<PrototypeCarController>();streamer=FindFirstObjectByType<NeonWorldStreamer>();camera=Camera.main;
        Require(car!=null&&streamer!=null&&camera!=null,"Production world missing");
        var pause=FindFirstObjectByType<NeonPauseMenu>();if(pause!=null)pause.enabled=false;
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();if(follow!=null)follow.enabled=false;
        var hud=car.GetComponent<PrototypeDrivingHUD>();if(hud!=null)hud.enabled=false;
        var trial=car.GetComponent<PrototypeTimeTrial>();if(trial!=null)trial.enabled=false;
        var villa=car.GetComponent<VillaGarageTransition>();if(villa!=null)villa.enabled=false;
        car.ClearDriverInput();car.EngineRunning=false;car.enabled=false;body=car.GetComponent<Rigidbody>();body.isKinematic=true;
        body.position=new Vector3(-4900,-400,-4900);body.transform.position=body.position;
        anchor=new GameObject("Forest diagnostic streaming anchor").transform;streamer.player=anchor;
        contacts=car.gameObject.AddComponent<NeonForestContactProbe>();
        Time.timeScale=1;QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
        FindFirstObjectByType<NeonCityLighting>()?.SetNight(false);
        camera.enabled=true;camera.targetTexture=null;camera.nearClipPlane=.08f;camera.farClipPlane=1500;camera.fieldOfView=65;
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);for(int i=0;i<5;i++)yield return null;
        report.width=Screen.width;report.height=Screen.height;Require(report.width==1920&&report.height==1080,"1080p framebuffer absent");
        Vector2[] sites={new Vector2(-3205,3281.6f),new Vector2(-3550,3480),new Vector2(3300,3410),new Vector2(-2990,3100),new Vector2(-1814,1130),new Vector2(1420,2410)};
        string[] names={"01-Waldweg","02-Mischwald","03-Berghang","04-Waldrand-Wiese","05-Wildblumen-Vorstadt","07-Tiefland-Waldinseln"};
        for(int site=0;site<sites.Length;site++)
        {
            var p=sites[site];Vector3 ground=new Vector3(p.x,OpenWorldLandscape.GroundSurfaceHeight(p.x,p.y),p.y);
            float yaw=site==0?298:site==2?35:235;
            anchor.SetPositionAndRotation(ground,Quaternion.Euler(0,yaw,0));
            SetView(ground+Vector3.up*2.1f,Quaternion.Euler(2,yaw,0));
            yield return NeonWorldLoading.Prepare(ground);Require(NeonWorldLoading.Succeeded,"Forest preload: "+NeonWorldLoading.Error);
            HoldDiagnosticControls();
            double settle=Time.realtimeSinceStartupAsDouble+3;while(Time.realtimeSinceStartupAsDouble<settle)yield return null;
            if(site==0)yield return Capture(new Probe{name="00-Waldweg-vor-Physik"});
            var probe=new Probe{name=names[site],eye=camera.transform.position};
            yield return Measure(probe);yield return Capture(probe);report.probes.Add(probe);Save();
            if(site==0)
            {
                NeonForestRenderer.HideForBenchmark=true;
                var control=new Probe{name="01-same-view-forest-rendering-hidden",eye=camera.transform.position};
                yield return Measure(control);report.probes.Add(control);NeonForestRenderer.HideForBenchmark=false;
                yield return AuditLoaded();yield return PhysicsTests(ground);body.isKinematic=true;body.position=new Vector3(-4900,-400,-4900);Physics.SyncTransforms();
            }
            else if(site==5)yield return AuditLoaded();
        }
        yield return ClosePlantCapture();
        yield return Traverse();
        Require(report.treeRays>100&&report.protectedSurfaceChecks>100&&report.trailSamples>30,"Insufficient forest coverage checks");
        Require(report.collisionContacts>0&&report.carDistancePastTree<1.2f,"Car passed through a tree");
        Require(report.trailPhysicalDistance>12&&report.trailMaximumDeviation<2,"Physical woodland trail traversal failed");
        Require(report.plantMaterialChecks>=4&&report.soilTrailChecks>0,"New plant/soil rendering checks missing");
        Require(report.probes[0].visibleTrees>100&&report.probes[0].grassInstances>0,"The forest framebuffer was never rendered");
        foreach(var probe in report.probes)Require(probe.grassMissing==0,"Missing grass tiles during "+probe.name);
    }
    IEnumerator ClosePlantCapture()
    {
        NeonForestChunk selected=null;Matrix4x4 plant=default;float nearest=float.PositiveInfinity;
        foreach(var chunk in NeonForestRenderer.Chunks)if(chunk!=null&&chunk.isActiveAndEnabled)
            foreach(var cell in chunk.cells)if(cell.wildflowers!=null)foreach(var m in cell.wildflowers)
            {Vector3 p=m.GetColumn(3);float distance=(p-anchor.position).sqrMagnitude;if(distance<nearest){nearest=distance;selected=chunk;plant=m;}}
        Require(selected!=null,"No new wildflowers in loaded lowland woodland");
        Vector3 root=plant.GetColumn(3),eye=root+new Vector3(1.25f,1,-1.6f);
        anchor.position=root;SetView(eye,Quaternion.LookRotation(root+Vector3.up*.2f-eye));
        yield return NeonWorldLoading.Prepare(root);Require(NeonWorldLoading.Succeeded,"Close plant preload failed");
        HoldDiagnosticControls();
        for(int i=0;i<20;i++)yield return null;
        yield return Capture(new Probe{name="08-Neue-Wildblumen-Unterholz",eye=eye});
    }
    IEnumerator Traverse()
    {
        var start=new Vector3(-3003.5f,NeonOpenWorldRoads.RoadHeight+.1f,2740);
        anchor.SetPositionAndRotation(start,Quaternion.identity);
        SetView(start+Vector3.up*2.4f,Quaternion.Euler(2,0,0));
        yield return NeonWorldLoading.Prepare(start);Require(NeonWorldLoading.Succeeded,"Moving forest preload failed");
        HoldDiagnosticControls();
        double settle=Time.realtimeSinceStartupAsDouble+3;while(Time.realtimeSinceStartupAsDouble<settle)yield return null;
        var probe=new Probe {name="06-Waldrand-160kmh",targetKmh=160};var frames=new List<float>();double sum=0,cpu=0;
        var grass=FindAnyObjectByType<NeonInstancedGrass>();double began=Time.realtimeSinceStartupAsDouble,previous=began;
        while(Time.realtimeSinceStartupAsDouble-began<20)
        {
            float distance=(float)(Time.realtimeSinceStartupAsDouble-began)*(160f/3.6f);
            anchor.position=start+Vector3.forward*distance;SetView(anchor.position+Vector3.up*2.4f,Quaternion.Euler(2,0,0));
            yield return EndFrame;double now=Time.realtimeSinceStartupAsDouble;float ms=(float)((now-previous)*1000);previous=now;
            frames.Add(ms);sum+=ms;cpu+=NeonForestRenderer.CpuMs;
            probe.visibleTrees=Mathf.Max(probe.visibleTrees,NeonForestRenderer.VisibleTrees);probe.drawCalls=Mathf.Max(probe.drawCalls,NeonForestRenderer.DrawCalls);
            probe.treeTriangles=Math.Max(probe.treeTriangles,NeonForestRenderer.Triangles);
            probe.nettles=Mathf.Max(probe.nettles,NeonForestRenderer.VisibleNettles);probe.wildflowers=Mathf.Max(probe.wildflowers,NeonForestRenderer.VisibleWildflowers);
            if(grass!=null){probe.grassInstances=Math.Max(probe.grassInstances,grass.Instances);grass.Coverage(camera,out _,out int missing);probe.grassMissing=Math.Max(probe.grassMissing,missing);
                if(missing>0&&probe.missingDiagnostic==null){probe.missingDiagnostic=grass.LoadingDiagnostic(anchor.position,camera);Debug.Log("FOREST GRASS MISSING "+probe.missingDiagnostic);}}
            probe.distance=distance;
        }
        frames.Sort();probe.frames=frames.Count;probe.meanFps=(float)(frames.Count*1000/sum);probe.p95Ms=frames[(int)(frames.Count*.95)];probe.maxMs=frames[frames.Count-1];probe.forestCpuMeanMs=cpu/frames.Count;
        probe.eye=camera.transform.position;yield return Capture(probe);report.probes.Add(probe);Save();
        Require(probe.distance>800,"Insufficient moving forest coverage");
        Debug.Log("FOREST MOVING PROBE "+JsonUtility.ToJson(probe));
    }
    IEnumerator Measure(Probe probe)
    {
        var frames=new List<float>(1024);double total=0,cpu=0;double start=Time.realtimeSinceStartupAsDouble,previous=start;
        while(Time.realtimeSinceStartupAsDouble-start<8)
        {
            yield return EndFrame;double now=Time.realtimeSinceStartupAsDouble;float ms=(float)((now-previous)*1000);previous=now;
            Require(Vector3.Distance(camera.transform.position,viewPosition)<.05f,"Another controller moved the diagnostic camera");
            frames.Add(ms);total+=ms;cpu+=NeonForestRenderer.CpuMs;
            probe.visibleTrees=Mathf.Max(probe.visibleTrees,NeonForestRenderer.VisibleTrees);probe.drawCalls=Mathf.Max(probe.drawCalls,NeonForestRenderer.DrawCalls);
            probe.treeTriangles=Math.Max(probe.treeTriangles,NeonForestRenderer.Triangles);
            probe.nettles=Mathf.Max(probe.nettles,NeonForestRenderer.VisibleNettles);probe.wildflowers=Mathf.Max(probe.wildflowers,NeonForestRenderer.VisibleWildflowers);
            var grass=FindFirstObjectByType<NeonInstancedGrass>();if(grass!=null){probe.grassInstances=Math.Max(probe.grassInstances,grass.Instances);grass.Coverage(camera,out _,out int missing);probe.grassMissing=Math.Max(probe.grassMissing,missing);}
        }
        foreach(var chunk in NeonForestRenderer.Chunks)if(chunk!=null&&chunk.isActiveAndEnabled)probe.loadedTrees+=chunk.TreeCount;
        frames.Sort();probe.frames=frames.Count;probe.meanFps=(float)(frames.Count*1000/total);probe.p95Ms=frames[(int)(frames.Count*.95)];probe.maxMs=frames[frames.Count-1];probe.forestCpuMeanMs=cpu/frames.Count;
        Debug.Log("FOREST PROBE "+JsonUtility.ToJson(probe));
    }
    IEnumerator Capture(Probe probe)
    {
        yield return EndFrame;
        Require(Vector3.Distance(camera.transform.position,viewPosition)<.05f,"Screenshot camera no longer matches the requested site");
        var image=ScreenCapture.CaptureScreenshotAsTexture();Require(image!=null,"Screenshot missing");
        var pixels=image.GetPixels32();int visible=0;foreach(var p in pixels)if(p.r+p.g+p.b>30&&Math.Max(p.r,Math.Max(p.g,p.b))-Math.Min(p.r,Math.Min(p.g,p.b))>8)visible++;
        Require(visible>pixels.Length/12,"Blank framebuffer");
        probe.image=probe.name+".png";File.WriteAllBytes(Path.Combine(output,probe.image),image.EncodeToPNG());Destroy(image);
    }
    IEnumerator AuditLoaded()
    {
        var hits=new RaycastHit[64];int budget=0;
        foreach(var chunk in NeonForestRenderer.Chunks)
        {
            if(chunk==null||!chunk.isActiveAndEnabled)continue;
            foreach(var surface in chunk.GetComponentsInChildren<NeonTyreSurface>())
            {Require(surface.kind==NeonTyreSurface.Kind.Soil&&surface.GetComponent<MeshCollider>()!=null,"Forest path has no physical soil surface");report.soilTrailChecks++;}
            foreach(var cell in chunk.cells)foreach(var tree in cell.trees)
            {
                var species=chunk.bank.species[tree.species];Vector3 centre=tree.Matrix.MultiplyPoint3x4(Vector3.Lerp(species.stem[0],species.stem[1],.5f));
                bool hitStem=false;int count=Physics.RaycastNonAlloc(centre-Vector3.right*2,Vector3.right,hits,4,~0,QueryTriggerInteraction.Ignore);
                for(int i=0;i<count;i++)if(IsStem(hits[i].collider)&&hits[i].collider.transform.IsChildOf(chunk.transform)){hitStem=true;break;}
                Require(hitStem,"Missing trunk collision at "+tree.position);report.treeRays++;
                // Independently inspect the loaded physical surface underneath each placement.
                count=Physics.RaycastNonAlloc(tree.position+Vector3.up*80,Vector3.down,hits,120,~0,QueryTriggerInteraction.Ignore);
                float nearest=float.PositiveInfinity;Collider surface=null;
                for(int i=0;i<count;i++)
                {
                    var collider=hits[i].collider;if(collider.GetComponentInParent<NeonForestChunk>()!=null||collider.attachedRigidbody!=null)continue;
                    if(hits[i].distance<nearest){nearest=hits[i].distance;surface=collider;}
                }
                bool naturalGround=surface!=null&&(surface.name=="Ground"||surface.name.IndexOf("earth shoulders",StringComparison.OrdinalIgnoreCase)>=0);
                Require(naturalGround,"Vegetation overlaps protected/non-ground surface: "+tree.position+" / "+surface?.name);
                report.protectedSurfaceChecks++;
                if(++budget%160==0)yield return null;
            }
        }
        foreach(var route in NeonForestLayout.Trails)for(int s=1;s<route.Length;s++)
        {
            int steps=Mathf.CeilToInt(Vector2.Distance(route[s-1],route[s])/5);
            for(int i=0;i<=steps;i++)
            {
                Vector2 p=Vector2.Lerp(route[s-1],route[s],(float)i/steps);
                if(Vector2.Distance(p,new Vector2(anchor.position.x,anchor.position.z))>600)continue;
                float y=OpenWorldLandscape.GroundSurfaceHeight(p.x,p.y);
                var occupied=Physics.OverlapCapsule(new Vector3(p.x,y+.4f,p.y),new Vector3(p.x,y+2,p.y),1.2f,~0,QueryTriggerInteraction.Ignore);
                foreach(var collider in occupied)Require(!IsStem(collider),"Trunk blocks forest trail at "+p);
                Require(Physics.Raycast(new Vector3(p.x,y+2,p.y),Vector3.down,4,~0,QueryTriggerInteraction.Ignore),"Unsupported forest trail at "+p);
                report.trailSamples++;
            }
        }
    }
    IEnumerator PhysicsTests(Vector3 ground)
    {
        NeonForestLayout.Tree selected=default;NeonForestBank selectedBank=null;float nearest=200;
        foreach(var chunk in NeonForestRenderer.Chunks)if(chunk!=null&&chunk.isActiveAndEnabled)
            foreach(var cell in chunk.cells)foreach(var tree in cell.trees)
            {float d=Vector3.Distance(tree.position,ground);if(d<nearest){nearest=d;selected=tree;selectedBank=chunk.bank;}}
        Require(selectedBank!=null,"Collision-test specimen missing");
        Vector3 direction=Vector3.forward;
        var stem=selectedBank.species[selected.species];Vector3 target=selected.Matrix.MultiplyPoint3x4(stem.stem[1]);
        Vector3 start=target-direction*8;start.y=OpenWorldLandscape.GroundSurfaceHeight(start.x,start.z)+.8f;
        body.position=start;body.rotation=Quaternion.LookRotation(direction);body.constraints=RigidbodyConstraints.FreezeRotation;
        body.isKinematic=false;body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;body.linearVelocity=direction*12;
        foreach(var wheel in car.GetComponentsInChildren<WheelCollider>()){wheel.motorTorque=0;wheel.brakeTorque=0;}
        Physics.SyncTransforms();report.collisionSpeedBefore=12*3.6f;
        for(int step=0;step<Mathf.CeilToInt(2f/Time.fixedDeltaTime);step++)yield return new WaitForFixedUpdate();
        report.collisionContacts=contacts.hits;report.collisionSpeedAfter=body.linearVelocity.magnitude*3.6f;report.carDistancePastTree=Vector3.Dot(body.position-target,direction);
        body.isKinematic=true;
        // Use a straight, protected six-metre-wide section of the authored route.
        Vector2 a=Vector2.Lerp(NeonForestLayout.Trails[0][1],NeonForestLayout.Trails[0][2],.1f),b=Vector2.Lerp(NeonForestLayout.Trails[0][1],NeonForestLayout.Trails[0][2],.85f);
        direction=new Vector3(b.x-a.x,0,b.y-a.y).normalized;start=new Vector3(a.x,OpenWorldLandscape.GroundSurfaceHeight(a.x,a.y)+.8f,a.y);
        body.position=start;body.rotation=Quaternion.LookRotation(direction);body.isKinematic=false;body.linearVelocity=direction*6;
        for(int step=0;step<Mathf.CeilToInt(2.8f/Time.fixedDeltaTime);step++)
        {
            yield return new WaitForFixedUpdate();
            Vector3 velocity=body.linearVelocity;body.linearVelocity=new Vector3(direction.x*6,velocity.y,direction.z*6);
            float deviation=Mathf.Abs(Vector3.Dot(body.position-start,new Vector3(-direction.z,0,direction.x)));report.trailMaximumDeviation=Mathf.Max(report.trailMaximumDeviation,deviation);
        }
        report.trailPhysicalDistance=Vector3.Dot(body.position-start,direction);body.isKinematic=true;
        Debug.Log("FOREST PHYSICS contacts="+report.collisionContacts+" pastTree="+report.carDistancePastTree+" trail="+report.trailPhysicalDistance);
    }
    void Save()=>File.WriteAllText(Path.Combine(output,"report.json"),JsonUtility.ToJson(report,true));
    static bool IsStem(Collider collider)=>collider.name.StartsWith("Solid forest stems",StringComparison.Ordinal);
}
public sealed class NeonForestContactProbe : MonoBehaviour
{
    public int hits;
    void OnCollisionEnter(Collision collision){if(collision.collider.name.StartsWith("Solid forest stems",StringComparison.Ordinal))hits++;}
}
