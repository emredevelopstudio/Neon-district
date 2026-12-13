using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

// Real Windows Ridge circuit, original production ground/trees/grass. No race is
// started, no record is saved, no forced tree LOD or screenshot-only lighting.
public sealed class NeonRidgeMeadowQa : MonoBehaviour
{
    const string Flag = "-neon-ridge-meadow-qa";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static string requestedOutput;
    [Serializable] public sealed class Site
    {
        public string name, image, detailImage, roadImage, groundCollider;
        public int sample, expected, missing, visibleExpected, visibleMissing, submittedInstances, draws, registeredTrees;
        public Vector3 eye, roadPosition;
        public double loadSeconds;
        public bool passed, imageValid, detailValid, roadValid;
    }
    [Serializable] public sealed class Report
    {
        public string build, gpu, graphics, scene, reason;
        public string method = "Real Windows production Ridge circuit created by EnsureTrack, at its elevated additive-scene position. Three stationary locations at samples 0,250,500 use the production local loading gate, loaded collider heights and normal daylight. Main game framebuffers show wide meadow, close cover and road/trees. No driving, similarity score or invented vegetation density metric; images require visual inspection.";
        public bool passed, saveProtected, localSurface, shadersReady;
        public List<Site> sites = new List<Site>();
        public List<string> issues = new List<string>();
    }
    readonly Report report = new Report();
    string output;
    NeonRidgeCircuit circuit;
    NeonInstancedGrass grass;
    PrototypeCarController car;
    Rigidbody body;
    Camera camera;
    bool finished;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args,Flag);
        if (Application.isEditor || at < 0 || at+1 >= args.Length) return;
        requestedOutput = Path.GetFullPath(args[at+1]);
        new GameObject("Ridge meadow Windows acceptance").AddComponent<NeonRidgeMeadowQa>();
    }
    IEnumerator Start()
    {
        output = requestedOutput; Directory.CreateDirectory(output); Application.runInBackground = true;
        report.build = Application.buildGUID; report.gpu = SystemInfo.graphicsDeviceName;
        report.graphics = SystemInfo.graphicsDeviceType.ToString(); report.saveProtected = NeonSaveSystem.IsDiagnosticRun;
        var stack = new Stack<IEnumerator>(); stack.Push(Run());
        try
        {
            while (stack.Count > 0 && !finished)
            {
                var current = stack.Peek(); bool more = false; object next = null; Exception failure = null;
                try { more = current.MoveNext(); if (more) next = current.Current; } catch (Exception error) { failure = error; }
                if (failure != null) { Finish(false,failure.ToString()); break; }
                if (!more) { (current as IDisposable)?.Dispose(); stack.Pop(); continue; }
                if (next is IEnumerator nested) { stack.Push(nested); continue; }
                yield return next;
            }
            if (!finished) Finish(report.issues.Count == 0,"Three production Ridge locations captured. Coverage counters verify prepared tiles and submitted vegetation; PNG inspection determines visual quality. No driving was tested.");
        }
        finally { while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose(); }
    }
    IEnumerator Run()
    {
        Require(report.saveProtected,"Diagnostic save protection missing");
        Require(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null,"Real Windows graphics device required");
        Require(Array.IndexOf(Environment.GetCommandLineArgs(),"-neon-skip-menu") >= 0,"Use -neon-skip-menu for circuit diagnostics");
        for (int frame = 0; frame < 50; frame++) yield return null;
        car = FindFirstObjectByType<PrototypeCarController>(); camera = Camera.main;
        Require(car != null && camera != null,"Car or gameplay camera missing");
        body = car.GetComponent<Rigidbody>(); Require(body != null,"Vehicle body missing");
        var walker = car.GetComponent<GarageFirstPerson>();
        if (walker != null && walker.IsOnFoot) typeof(GarageFirstPerson).GetMethod("EnterCar",Private).Invoke(walker,null);
        Require(walker == null || !walker.IsOnFoot,"Could not leave walking state");
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        if (follow != null) { follow.enabled = false; follow.target = null; }
        var pause = FindFirstObjectByType<NeonPauseMenu>(); if (pause != null) pause.enabled = false;
        var villa = car.GetComponent<VillaGarageTransition>(); if (villa != null) villa.enabled = false;
        var hud = car.GetComponent<PrototypeDrivingHUD>(); if (hud != null) hud.enabled = false;
        var trial = car.GetComponent<PrototypeTimeTrial>(); if (trial != null) trial.enabled = false;
        var session = car.GetComponent<NeonRidgeSession>(); Require(session != null,"Ridge session missing");
        var ensure = typeof(NeonRidgeSession).GetMethod("EnsureTrack",Private); Require(ensure != null,"Production EnsureTrack unavailable");
        Require((bool)ensure.Invoke(session,null),"Production circuit creation failed"); session.enabled = false;
        circuit = FindFirstObjectByType<NeonRidgeCircuit>(); Require(circuit != null,"Built circuit missing");
        grass = circuit.GetComponentInChildren<NeonInstancedGrass>(true);
        Require(grass != null && grass.IsLocalSurface,"Ridge local meadow not installed by production creation");
        report.localSurface = grass.IsLocalSurface; report.scene = circuit.gameObject.scene.name;
        Require(circuit.transform.position.y > 2000,"Ridge test accidentally targets the exterior world");
        Physics.SyncTransforms();
        car.ClearDriverInput(); car.EngineRunning = false; car.enabled = false;
        body.linearVelocity = body.angularVelocity = Vector3.zero; body.isKinematic = true;
        foreach (var renderer in car.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
        FindFirstObjectByType<NeonCityLighting>()?.SetNight(false);
        Time.timeScale = 1; QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
        Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
        camera.enabled = true; camera.nearClipPlane = .05f; camera.farClipPlane = 1800;
        yield return null;
        int[] indices = { 0,250,500 };
        foreach (int index in indices)
        {
            Vector3 road = circuit.Point(index), forward = Vector3.ProjectOnPlane(circuit.Forward(index),Vector3.up).normalized;
            Vector3 side = new Vector3(-forward.z,0,forward.x);
            // Positive side avoids start-area garages/pit asphalt on the negative side.
            Vector3 ground = Ground(road+side*24,out string groundName);
            // This car is the local meadow target: keep it on the circuit and
            // synchronise both poses, never park this target outside its domain.
            body.position = road+Vector3.up*.85f; body.rotation = Quaternion.LookRotation(forward);
            body.transform.SetPositionAndRotation(body.position,body.rotation); Physics.SyncTransforms();
            Pose(ground+Vector3.up*1.45f,Ground(ground+forward*26+side*8,out _)+Vector3.up*.75f,60);
            yield return NeonWorldLoading.PrepareLocal(grass,ground);
            Require(NeonWorldLoading.Succeeded && string.IsNullOrEmpty(NeonWorldLoading.Error),"Ridge local gate failed at sample "+index+": "+NeonWorldLoading.Error);
            if(villa!=null)villa.enabled=false;
            double settle = Time.realtimeSinceStartupAsDouble+2;
            while (Time.realtimeSinceStartupAsDouble < settle) yield return null;
            var site = new Site { sample = index, name = "Ridge-"+index, roadPosition = road, groundCollider = groundName,
                loadSeconds = NeonWorldLoading.LastLoadSeconds, eye = camera.transform.position };
            report.sites.Add(site);
            site.passed = grass.AreaReady(ground,camera,out site.expected,out site.missing);
            grass.Coverage(camera,out site.visibleExpected,out site.visibleMissing);
            site.submittedInstances = grass.Instances; site.draws = grass.DrawCalls;
            var count = typeof(NeonNaturePresentation).GetMethod("TreeInstanceCount",BindingFlags.Public|BindingFlags.Static);
            Require(count != null,"Tree registration diagnostic unavailable");
            site.registeredTrees = (int)count.Invoke(null,new object[]{circuit.transform});
            Require(site.registeredTrees > 0,"No production original-tree instances registered for Ridge");
            Require(site.submittedInstances > 0 && site.draws > 0,"No local 3D vegetation submitted at Ridge sample "+index);
            yield return Capture(site.name+"-Wiese",(file,valid)=>{site.image=file;site.imageValid=valid;});
            Pose(ground+Vector3.up*.62f,Ground(ground+forward*5,out _)+Vector3.up*.12f,66);
            for (int frame=0;frame<4;frame++) yield return null;
            yield return Capture(site.name+"-Nah",(file,valid)=>{site.detailImage=file;site.detailValid=valid;});
            Pose(road-forward*8+Vector3.up*2.5f,road+forward*28+side*5+Vector3.up*.6f,60);
            for (int frame=0;frame<4;frame++) yield return null;
            yield return Capture(site.name+"-Strecke",(file,valid)=>{site.roadImage=file;site.roadValid=valid;});
            site.passed &= site.expected>0 && site.missing==0 && site.visibleExpected>0 && site.visibleMissing==0 && site.imageValid && site.detailValid && site.roadValid;
            if (!site.passed) Issue("Ridge coverage/framebuffer failed at sample "+index);
            Save(); Debug.Log("RIDGE MEADOW SITE "+JsonUtility.ToJson(site));
        }
        report.shadersReady = NeonVegetationWarmup.Ready; Require(report.shadersReady,"Ridge graphics warmup did not complete");
    }
    Vector3 Ground(Vector3 point,out string colliderName)
    {
        Vector3 chosen = point; float nearest = float.PositiveInfinity; colliderName = null;
        foreach (var hit in Physics.RaycastAll(point+Vector3.up*160,Vector3.down,320,~0,QueryTriggerInteraction.Ignore))
        {
            if (hit.collider == null || !hit.collider.transform.IsChildOf(circuit.transform) || hit.normal.y < .6f) continue;
            string name = hit.collider.name;
            if (name != "Ridge hills" && !name.EndsWith("grassy embankment",StringComparison.Ordinal)) continue;
            if (hit.distance >= nearest) continue;
            chosen = hit.point; colliderName = name; nearest = hit.distance;
        }
        Require(colliderName != null,"No loaded Ridge terrain collider beneath "+point); return chosen;
    }
    void Pose(Vector3 eye,Vector3 aim,float fov)
    { camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye)); camera.fieldOfView=fov; }
    IEnumerator Capture(string name,Action<string,bool> recorded)
    {
        yield return new WaitForEndOfFrame(); Texture2D pixels = null; string file = name+".png"; bool valid = false;
        try
        {
            pixels = ScreenCapture.CaptureScreenshotAsTexture();
            Require(pixels != null && pixels.width==1920 && pixels.height==1080,"Expected 1920x1080 Ridge framebuffer");
            var colours=pixels.GetPixels32(); int low=255,high=0,lit=0,samples=0;
            for(int i=0;i<colours.Length;i+=127){int value=Mathf.Max(colours[i].r,colours[i].g,colours[i].b);low=Math.Min(low,value);high=Math.Max(high,value);if(value>24)lit++;samples++;}
            valid=high-low>24&&lit>samples*.05f; Require(valid,"Empty Ridge framebuffer at "+name);
            File.WriteAllBytes(Path.Combine(output,file),pixels.EncodeToPNG());
        }
        finally{if(pixels!=null)Destroy(pixels);recorded(file,valid);}
    }
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    void Issue(string message){if(!report.issues.Contains(message))report.issues.Add(message);}
    void Save(){if(output!=null)File.WriteAllText(Path.Combine(output,"Ridge-Meadow-QA.json"),JsonUtility.ToJson(report,true));}
    void Finish(bool passed,string reason)
    {
        if(finished)return;finished=true;report.passed=passed;report.reason=reason;if(!passed)Issue(reason);Save();
        Debug.Log("RIDGE MEADOW QA "+(passed?"PASS ":"FAIL ")+reason);Application.Quit(passed?0:1);
    }
}
