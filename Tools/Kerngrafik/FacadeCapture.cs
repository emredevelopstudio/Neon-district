using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Standalone observer loaded only by the instrumented copy of the Windows player.
public sealed class FacadeCapture : MonoBehaviour
{
    static readonly string[] Sites = { "Boulevard", "Wohnviertel", "Gewerbe", "Waldstrasse" };
    static readonly string[] Buildings = { "map:block:128:1/building", "map:block:127:5/building/1", "map:block:185:3/building" };
    YieldInstruction end;
    RenderTexture editorTarget;
    int lastRender = -1;
    Camera view;
    Vector3 eye, aim;
    float fov = 53;
    string output;
    bool baseline;
    long unexpectedUploads;
    PrototypeCarController car;
    Rigidbody body;
    NeonCityLighting lighting;
    public static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-passanten") < 0) return;
        var owner = new GameObject("Facade capture");
        DontDestroyOnLoad(owner);
        owner.AddComponent<FacadeCapture>();
    }
    void LateUpdate()
    {
        if (!view) return;
        view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim-eye));
        view.fieldOfView = fov;
        if (editorTarget && Time.frameCount-lastRender>2) view.Render();
    }
    void CameraFinished(ScriptableRenderContext context, Camera camera)
    {
        if (camera == view) lastRender = Time.frameCount;
    }
    IEnumerator PrepareInBatchEditor(IEnumerator preparation)
    {
        // The batch editor omits Unity's end-of-frame coroutine phase.
        // Submit the actual gameplay camera so the production loading gate
        // can observe real completed URP frames in this process as well.
        var stack = new Stack<IEnumerator>();
        stack.Push(preparation);
        try
        {
            while (stack.Count > 0)
            {
                var current = stack.Peek();
                if (!current.MoveNext())
                {
                    (stack.Pop() as IDisposable)?.Dispose();
                    continue;
                }
                if (current.Current is WaitForEndOfFrame)
                {
                    var active = Camera.main;
                    if (active && active.isActiveAndEnabled) active.Render();
                    yield return null;
                }
                else if (current.Current is IEnumerator nested && !(nested is CustomYieldInstruction))
                    stack.Push(nested);
                else yield return current.Current;
            }
        }
        finally { while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose(); }
    }
    void Photo(string label, string folder = null)
    {
        Texture2D image;
        if (editorTarget)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = editorTarget;
            image = new Texture2D(editorTarget.width,editorTarget.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,image.width,image.height),0,0);
            image.Apply();
            RenderTexture.active = previous;
        }
        else image = ScreenCapture.CaptureScreenshotAsTexture();
        if (image.width != 1920 || image.height != 1080) throw new Exception("Unexpected output resolution");
        File.WriteAllBytes(Path.Combine(folder ?? output, label+".png"),image.EncodeToPNG());
        Destroy(image);
    }
    void DrivePose(NeonExactRoadLayout.Footpoint road,float t)
    {
        var line=road.Line;
        double length=Math.Min(56,line.LengthMetres);
        double start=Math.Max(0,Math.Min(road.StationMetres-length*.5,line.LengthMetres-length));
        double station=start+t*length;
        int i=0;
        while(i<line.PointCount-2 && line.StationAtPoint(i+1)<station)i++;
        var a=line.GroundPointAt(i);
        var b=line.GroundPointAt(i+1);
        var tangent=(b-a).normalized;
        var side=Vector3.Cross(Vector3.up,tangent).normalized;
        float fraction=(float)((station-line.StationAtPoint(i))/Math.Max(.001,line.StationAtPoint(i+1)-line.StationAtPoint(i)));
        var p=Vector3.Lerp(a,b,fraction)+Vector3.up*.68f+side*Mathf.Min(1.6f,line.Width*.2f);
        body.position=p; car.transform.SetPositionAndRotation(p,Quaternion.LookRotation(tangent));
        eye=p-tangent*6.3f+Vector3.up*2.25f+side*(1.35f*Mathf.Sin(t*Mathf.PI*2));
        aim=p+tangent*5.5f+Vector3.up*.78f;
    }
    void IdentifyFrontMaterials()
    {
        // Cast against the visible render triangles, independently of gameplay colliders.
        var screen = new[]{new Vector2(.028f,.83f),new Vector2(.06f,.48f),new Vector2(.40f,.78f),
            new Vector2(.675f,.65f),new Vector2(.35f,.33f),new Vector2(.50f,.70f)};
        var rays = screen.Select(p=>view.ViewportPointToRay(new Vector3(p.x,p.y))).ToArray();
        var distance = rays.Select(ray=>55f).ToArray();
        var hit = rays.Select(ray=>"kein MeshRenderer").ToArray();
        foreach (var renderer in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            if (!renderer.enabled || !renderer.isVisible || renderer.bounds.SqrDistance(eye)>55*55) continue;
            var candidates = rays.Select(ray=>renderer.bounds.IntersectRay(ray)).ToArray();
            if (!candidates.Any(value=>value)) continue;
            var filter = renderer.GetComponent<MeshFilter>();
            var mesh = filter ? filter.sharedMesh : null;
            if (!mesh || !mesh.isReadable) continue;
            var matrix = renderer.localToWorldMatrix;
            var points = mesh.vertices;
            var materials = renderer.sharedMaterials;
            for (int j=0;j<materials.Length;j++)
            {
                int sub = renderer.isPartOfStaticBatch ? renderer.subMeshStartIndex+j : j;
                if (sub>=mesh.subMeshCount || mesh.GetTopology(sub)!=MeshTopology.Triangles) continue;
                var triangles = mesh.GetTriangles(sub);
                for (int k=0;k<triangles.Length;k+=3)
                {
                    Vector3 a=matrix.MultiplyPoint3x4(points[triangles[k]]);
                    Vector3 u=matrix.MultiplyPoint3x4(points[triangles[k+1]])-a;
                    Vector3 v=matrix.MultiplyPoint3x4(points[triangles[k+2]])-a;
                    for (int n=0;n<rays.Length;n++)
                    {
                        if (!candidates[n]) continue;
                        var ray=rays[n]; var perpendicular=Vector3.Cross(ray.direction,v);
                        float det=Vector3.Dot(u,perpendicular);
                        if (Mathf.Abs(det)<.000001f) continue;
                        Vector3 from=ray.origin-a;
                        float x=Vector3.Dot(from,perpendicular)/det;
                        if (x<0 || x>1) continue;
                        Vector3 cross=Vector3.Cross(from,u);
                        float y=Vector3.Dot(ray.direction,cross)/det;
                        float z=Vector3.Dot(v,cross)/det;
                        if (y<0 || x+y>1 || z<0 || z>=distance[n]) continue;
                        distance[n]=z;
                        hit[n]=renderer.transform.parent?.name+"/"+renderer.name+" sub="+sub+" "+
                            materials[j]?.name+" shader="+materials[j]?.shader?.name;
                    }
                }
            }
        }
        for(int i=0;i<hit.Length;i++) Debug.Log("FACADE RAY "+screen[i]+" at "+distance[i]+" "+hit[i]);
    }
    IEnumerator Prepare(Vector3 anchor)
    {
        // Streaming coverage follows the gameplay camera as well as the car.
        // Release the previous photo pose before moving to a different district.
        if (view)
        {
            var previousFollow = view.GetComponent<PrototypeFollowCamera>();
            if (previousFollow) previousFollow.enabled = true;
            view = null;
        }
        car.enabled = false;
        body.isKinematic = true;
        body.position = anchor;
        car.transform.position = anchor;
        Physics.SyncTransforms();
        var preparation = NeonWorldLoading.Prepare(anchor);
        yield return editorTarget ? PrepareInBatchEditor(preparation) : preparation;
        if (!NeonWorldLoading.Succeeded) throw new Exception(NeonWorldLoading.Error);
        NeonWorldLoading.DismissCover();
        NeonWorldLoading.ClearGarageLaunchCover();
        NeonLaunchCover.Hide();
        body.isKinematic = true;
        body.position = anchor;
        car.transform.position = anchor;
        view = Camera.main;
        if (editorTarget) view.targetTexture = editorTarget;
        var follow = view.GetComponent<PrototypeFollowCamera>();
        if (follow) follow.enabled = false;
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (canvas.renderMode != RenderMode.WorldSpace) canvas.enabled = false;
    }
    IEnumerator Start()
    {
        Application.runInBackground = true;
        if (Application.isEditor)
        {
            editorTarget = new RenderTexture(1920,1080,24,RenderTextureFormat.ARGB32);
            editorTarget.Create();
            RenderPipelineManager.endCameraRendering += CameraFinished;
        }
        else end = new WaitForEndOfFrame();
        output = Environment.GetEnvironmentVariable("NEON_FACADE_OUTPUT");
        string label = Path.GetFileName(output);
        baseline = label.StartsWith("Vorher", StringComparison.Ordinal);
        bool detailViews = label.EndsWith("-Details", StringComparison.Ordinal);
        bool nightViews = label == "Hauptbuild-Nacht";
        for (int i=0;i<55;i++) yield return null;
        car = FindFirstObjectByType<PrototypeCarController>();
        if (!car || !NeonSaveSystem.IsDiagnosticRun) throw new Exception("Protected production scene required");
        body = car.GetComponent<Rigidbody>();
        lighting = FindFirstObjectByType<NeonCityLighting>();
        FindFirstObjectByType<NeonWorldStreamer>().player = car.transform;
        var uploads = Recorder.Get("Shader.CreateGPUProgram");
        uploads.enabled = true;
        GraphicsSettings.logWhenShaderIsCompiled = true;
        Debug.Log("FACADE DEVICE "+SystemInfo.graphicsDeviceName+" build="+Application.buildGUID);
        if (!uploads.isValid || !SystemInfo.graphicsDeviceName.Contains("Intel")) throw new Exception("Intel GPU and program recorder required");
        var selected = (Environment.GetEnvironmentVariable("NEON_FACADE_SITES") ?? string.Join(",",Sites)).Split(',');
        for (int s=0;s<Sites.Length;s++)
        {
            if (!selected.Contains(Sites[s])) continue;
            if (nightViews && s!=0) continue;
            bool forest = s==3;
            var b = forest ? null : NeonMapUrbanLayout.Shared.Buildings.Single(x=>x.Id==Buildings[s]);
            Vector2 seed = forest ? new Vector2(2232,2187) : b.Center;
            var road = NeonExactRoadLayout.Shared.Nearest(seed);
            var origin = road.Position3D;
            var tangent = new Vector3(road.TangentXZ.x,0,road.TangentXZ.y).normalized;
            var side = Vector3.Cross(Vector3.up,tangent);
            yield return Prepare(origin-tangent*15+Vector3.up*.75f);
            var front = forest ? Vector3.forward : new Vector3(b.Front.x,0,b.Front.y).normalized;
            var right = Vector3.Cross(Vector3.up,front);
            var wall = forest ? origin : new Vector3(seed.x,origin.y,seed.y)+front*b.Size.y*.5f;
            var overview = forest ? new Vector3(2232.053f,1.8f,2187.029f) : wall+front*(s==1?32:26)+right*(s==2?19:12)+Vector3.up*(s==1?4.5f:2.4f);
            var target = forest ? new Vector3(2250.153f,6.026f,2198.106f) : wall+Vector3.up*(s==0?6.2f:s==1?5.4f:3.2f);
            if (nightViews)
            {
                // Keep the photographic comparison independent of damage acquired during the timed drive.
                body.detectCollisions = false;
                var damage = car.GetComponent<VehicleDamageController>();
                if (damage && damage.NeedsRepair) damage.RepairAll();
                NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
                lighting.SetNight(true);
                eye=overview+side; aim=target; fov=53;
                for (int i=0;i<180;i++) yield return end;
                Photo("Boulevard-Nacht-Ultra");
                continue;
            }
            if (detailViews)
            {
                var hud = car.GetComponent<PrototypeDrivingHUD>();
                if (hud) hud.enabled = false;
                NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(5);
                if (baseline)
                {
                    var pipeline = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
                    pipeline.msaaSampleCount = 1;
                    pipeline.renderScale = 1;
                    pipeline.upscalingFilter = UpscalingFilterSelection.Linear;
                }
                lighting.SetNight(false);
                aim = wall+right*(s==0?2:-2)+Vector3.up*(s==0?7:6);
                eye = aim+front*(s==0?9:12)+right*(s==0?5:-6)-Vector3.up*1.7f;
                Vector3 screenRight = Vector3.Cross(Vector3.up, (aim-eye).normalized).normalized;
                if (s==1) aim += screenRight*1.65f;
                fov = s==0?27:23;
                for (int i=0;i<100;i++) yield return end;
                Photo(Sites[s]+"-Detail");
                if (Environment.GetEnvironmentVariable("NEON_FACADE_RAYS")=="1") IdentifyFrontMaterials();
                var cameraData = view.GetUniversalAdditionalCameraData();
                var history = cameraData.history?.GetHistoryForRead<TaaHistory>();
                Debug.Log("FACADE HISTORY "+Sites[s]+" aa="+cameraData.antialiasing+
                          " post="+cameraData.renderPostProcessing+" version="+(history?.GetAccumulationVersion()??-1)+
                          " texture="+(history?.GetAccumulationTexture()?.rt?.width??0));
                if (s==0)
                {
                    eye += screenRight*.85f;
                    for (int i=0;i<72;i++) yield return end;
                    Photo("Boulevard-Parallaxe");
                }
                var probeFolder = Environment.GetEnvironmentVariable("NEON_FACADE_SURFACE_PROBE");
                if (!baseline && !string.IsNullOrEmpty(probeFolder))
                {
                    // Isolate the contribution of the photographed surfaces in this
                    // diagnostic process. Keep the reference and masked views outside the release.
                    var entry = NeonMapExternalBuildingBank.Load().Entries.Single(item=>item.Id==b.SourceAssetId);
                    var materials = entry.Prefab.GetComponentsInChildren<MeshRenderer>(true)
                        .SelectMany(renderer=>renderer.sharedMaterials)
                        .Append(Resources.Load<Material>("NeonMapFacade/FrontBrick"))
                        .Where(material=>material && material.IsKeywordEnabled("_NEON_FACADE_SCAN"))
                        .Distinct().ToDictionary(material=>material,material=>material.GetTexture("_DetailAlbedoMap"));
                    Directory.CreateDirectory(probeFolder);
                    Photo("Materialprobe-"+Sites[s]+"-Original",probeFolder);
                    try
                    {
                        foreach (var material in materials.Keys) material.SetTexture("_DetailAlbedoMap",Texture2D.blackTexture);
                        for (int i=0;i<64;i++) yield return end;
                        Photo("Materialprobe-"+Sites[s]+"-Dunkel",probeFolder);
                    }
                    finally
                    {
                        foreach (var item in materials) item.Key.SetTexture("_DetailAlbedoMap",item.Value);
                    }
                    Debug.Log("FACADE SCANS "+Sites[s]+" "+string.Join(", ",materials.Select(item=>item.Key.name+"="+item.Value?.name)));
                }
                continue;
            }
            foreach (int level in new[]{3,5})
            foreach (bool night in new[]{false,true})
            {
                NeonGameSettings.Instance.ApplyDiagnosticGraphicsPreset(level);
                var pipe=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
                if (baseline)
                {
                    // The comparison protocol already measured the previous player at these resolutions.
                    pipe.msaaSampleCount=1;
                    pipe.renderScale=level==3?.9f:1;
                    pipe.upscalingFilter=level==3?UpscalingFilterSelection.STP:UpscalingFilterSelection.Linear;
                }
                QualitySettings.vSyncCount=0;
                Application.targetFrameRate=-1;
                lighting.SetNight(night);
                eye=overview; aim=target; fov=53;
                for (int i=0;i<100;i++) yield return null;
                var key=Sites[s]+"-"+(night?"Nacht":"Tag")+"-"+(level==3?"Hoch":"Ultra");
                var data=view.GetUniversalAdditionalCameraData();
                Debug.Log("FACADE SETTINGS "+key+" scale="+pipe.renderScale+" filter="+pipe.upscalingFilter+" aa="+data.antialiasing+" samples="+pipe.msaaSampleCount);
                if (!baseline && (Mathf.Abs(pipe.renderScale-(level==3?.9f:1))>.001f || pipe.msaaSampleCount!=1 ||
                    data.antialiasing!=AntialiasingMode.TemporalAntiAliasing ||
                    (level==3 && pipe.upscalingFilter!=UpscalingFilterSelection.STP)))
                    throw new Exception("Unexpected production preset "+key);
                var times=new double[360];
                long count=0;
                yield return end;
                double last=Time.realtimeSinceStartupAsDouble;
                for (int i=0;i<times.Length;i++)
                {
                    eye=overview+side*(2*(i/359f-.5f));
                    yield return end;
                    double now=Time.realtimeSinceStartupAsDouble;
                    times[i]=(now-last)*1000;last=now;count+=uploads.sampleBlockCount;
                }
                File.WriteAllLines(Path.Combine(output,key+".csv"),times.Select(x=>x.ToString("F4",CultureInfo.InvariantCulture)));
                Array.Sort(times);
                Debug.Log("FACADE RESULT "+key+" median="+((times[179]+times[180])*.5).ToString("F3",CultureInfo.InvariantCulture)+" uploads="+count);
                if (!baseline && !Application.isEditor) unexpectedUploads += count;
                if (level==5 && (!night || s==0)) Photo(key);
                if (level==5 && !night && s<2)
                {
                    aim=wall+right*(s==0?2:-2)+Vector3.up*(s==0?7:6);
                    eye=aim+front*(s==0?9:12)+right*(s==0?5:-6)-Vector3.up*1.7f;
                    fov=43;
                    for (int i=0;i<64;i++) yield return null;
                    yield return end;
                    Photo(Sites[s]+"-Nah");
                }
                if (!baseline)
                {
                    // Repeatable driving-camera pass on the local road. Keep the chase angle
                    // slightly off-axis so the moving vehicle traverses its own history.
                    fov=58;
                    for (int i=-48;i<360;i++)
                    {
                        float t=Mathf.Max(i,0)/359f;
                        DrivePose(road,t);
                        yield return end;
                        double now=Time.realtimeSinceStartupAsDouble;
                        if(i>=0){times[i]=(now-last)*1000;count+=uploads.sampleBlockCount;}
                        else count=0;
                        last=now;
                    }
                    File.WriteAllLines(Path.Combine(output,key+"-Fahrt.csv"),times.Select(x=>x.ToString("F4",CultureInfo.InvariantCulture)));
                    Array.Sort(times);
                    Debug.Log("FACADE DRIVE "+key+" median="+((times[179]+times[180])*.5).ToString("F3",CultureInfo.InvariantCulture)+" uploads="+count);
                    if(!Application.isEditor) unexpectedUploads += count;
                    if(s==0 && !night)
                    {
                        // A stationary roadside camera exercises object motion independently
                        // of camera motion. Then let history settle at the identical final pose.
                        DrivePose(road,.5f);
                        var centre=body.position;
                        var along=car.transform.forward;
                        var fixedEye=centre+car.transform.right*8-along*1.6f+Vector3.up*1.65f;
                        var fixedAim=centre+along*.8f+Vector3.up*.65f;
                        for(int i=0;i<40;i++)
                        {
                            DrivePose(road,(142+i)/359f);
                            eye=fixedEye; aim=fixedAim;
                            yield return end;
                            if(i>=37)Photo(key+"-Auto-"+i);
                        }
                        for(int i=0;i<48;i++)yield return end;
                        Photo(key+"-Auto-Standreferenz");
                    }
                    body.position=origin-tangent*15+Vector3.up*.75f;
                    car.transform.position=body.position;
                }
            }
        }
        for (int s=0;!detailViews && s<2;s++)
        {
            var pos=s==0?new Vector3(1702,.78f,-1904):new Vector3(-1595,.78f,-3831);
            var heading=Quaternion.Euler(0,s==0?115f:32f,0);
            body.rotation=heading;car.transform.rotation=heading;
            yield return Prepare(pos);
            eye=pos-heading*Vector3.forward*5.6f+Vector3.up*1.65f;
            aim=eye+heading*Quaternion.Euler(4,0,0)*Vector3.forward*15;fov=57;
            lighting.SetNight(true);
            for(int i=0;i<110;i++) yield return null;
            yield return end; Photo(s==0?"Gleis-7-Nacht":"Driftkai-Nacht");
        }
        if (unexpectedUploads != 0) throw new Exception("GPU programs created in measured frames: "+unexpectedUploads);
        Debug.Log("FACADE CAPTURE COMPLETE");
        Application.Quit(0);
    }
}
