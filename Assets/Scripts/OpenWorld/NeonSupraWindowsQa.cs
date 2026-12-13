using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit diagnostic only, separate output and the normal save system disabled.
[DefaultExecutionOrder(-10000)]
public sealed class NeonSupraWindowsQa : MonoBehaviour
{
    const string Id = "toyota_supra_a80";
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    PrototypeCarController car;
    bool accelerate;
    string folder;
    readonly System.Collections.Generic.List<float> frameTimes = new System.Collections.Generic.List<float>();
    void Update() { if (accelerate && Time.unscaledDeltaTime > 0f) frameTimes.Add(Time.unscaledDeltaTime); }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (!Application.isEditor && SceneManager.GetActiveScene().path == "Assets/OpenWorld/NeonDistrictOpenWorld.unity" &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "-neon-supra-qa") >= 0)
            new GameObject("Supra Windows QA").AddComponent<NeonSupraWindowsQa>();
    }
    void FixedUpdate()
    {
        if (!accelerate || car == null) return;
        typeof(PrototypeCarController).GetField("throttle", Hidden).SetValue(car,1f);
        typeof(PrototypeCarController).GetField("braking", Hidden).SetValue(car,false);
    }
    static void Check(bool ok, string detail) { if (!ok) throw new InvalidOperationException(detail); }
    IEnumerator Start()
    {
        var run = Run();
        while (true)
        {
            bool more = false; Exception error = null;
            try { more = run.MoveNext(); } catch (Exception e) { error = e; }
            if (error != null) { Debug.LogError("SUPRA WINDOWS QA FAIL " + error); if (folder != null) File.WriteAllText(Path.Combine(folder,"FAILED.txt"),error.ToString()); Application.Quit(1); yield break; }
            if (!more) yield break; yield return run.Current;
        }
    }
    IEnumerator Run()
    {
        var args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args,"-neon-supra-output");
        folder = Path.GetFullPath(index >= 0 && index + 1 < args.Length ? args[index+1] : "SupraWindowsQA");
        Directory.CreateDirectory(folder); Application.runInBackground = true;
        for (int i=0;i<60;i++) yield return null;
        Check(NeonSaveSystem.IsDiagnosticRun,"Save isolation unavailable");
        car = FindFirstObjectByType<PrototypeCarController>(); var collection = FindFirstObjectByType<GarageVehicleCollection>();
        Check(car != null && collection != null && collection.TryAddOwnedVehicle(Id),"Supra ownership unavailable");
        var selection = car.GetComponent<VillaVehicleSelection>(); var apply = typeof(VillaVehicleSelection).GetMethod("ApplyModelInternal",Hidden);
        var body = car.GetComponent<Rigidbody>(); body.isKinematic = true;
        Check(selection != null && apply != null && (bool)apply.Invoke(selection,new object[] { Id,false }),"Supra selection failed");
        car.EngineRunning = true; yield return null; yield return null;
        var model = car.transform.Find("Selected car - " + Id); var visual = model != null ? model.GetComponent<ToyotaSupraA80Visuals>() : null;
        Check(visual != null && visual.BoundWheelCount == 4,"Original wheels unavailable");
        for (int i=0;i<4;i++) Check(visual.TriangleIndicesForWheel(i)>0,"Wheel geometry missing " + i);
        var audio = car.GetComponent<SupraTurboRecordedAudio>(); Check(audio != null && audio.Ready,"Supra audio clips unavailable");
        var lights = car.GetComponent<NeonVehicleLightingSystem>(); lights.ResetForVehicleSelection(); lights.SetControls(false,false,false,true,false); lights.RefreshLights();
        Check(lights.HeadlightsOn,"Headlights unavailable");
        body.isKinematic = false; body.position = new Vector3(0,.8f,200); body.rotation = Quaternion.identity;
        body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; Physics.SyncTransforms(); yield return new WaitForSeconds(3);
        var bankAudio=car.GetComponent<Supra900FmodEngine>();
        Check(bankAudio!=null && bankAudio.PlaybackReady,"Supra 900 FMOD bank did not start");
        body.isKinematic = true;
        var main = Camera.main; Check(main != null,"Main camera unavailable");
        var cam = new GameObject("Supra QA camera").AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false;
        var city = FindFirstObjectByType<NeonCityLighting>(); Check(city != null,"Day/night system unavailable");
        city.SetNight(false); while(city.IsTransitioning) yield return null; yield return new WaitForSeconds(1);
        Capture(cam,"day-front.png",new Vector3(3.5f,1.5f,5.4f),Vector3.zero);
        Capture(cam,"day-rear.png",new Vector3(-3.5f,1.5f,-5.4f),Vector3.zero);
        Capture(cam,"cockpit.png",new Vector3(-.36f,.34f,-.38f),new Vector3(-.36f,.25f,1.5f),65);
        city.SetNight(true); while(city.IsTransitioning) yield return null;
        lights.ResetForVehicleSelection(); lights.SetControls(false,false,false,true,false); lights.RefreshLights(); yield return new WaitForSeconds(1);
        Capture(cam,"night-front.png",new Vector3(3.5f,1.5f,5.4f),Vector3.zero);
        Capture(cam,"night-rear.png",new Vector3(-3.5f,1.5f,-5.4f),Vector3.zero);
        lights.SetControls(false,false,false,false,true); lights.RefreshLights(); Check(lights.HighBeamOn,"High beam control failed");
        Capture(cam,"night-highbeam.png",new Vector3(3.5f,1.5f,5.4f),Vector3.zero);
        lights.SetControls(false,false,true,false,false); lights.RefreshLights(); Check(lights.HazardOn && lights.LeftIndicatorOn && lights.RightIndicatorOn,"Hazard control failed");
        Capture(cam,"night-hazard.png",new Vector3(-3.5f,1.5f,-5.4f),Vector3.zero);
        lights.SetControls(false,false,true,false,false); lights.SetControls(true,false,false,false,false); lights.RefreshLights(); Check(lights.LeftIndicatorOn && !lights.RightIndicatorOn,"Left indicator control failed");
        lights.SetControls(false,true,false,false,false); lights.RefreshLights(); Check(lights.RightIndicatorOn && !lights.LeftIndicatorOn,"Right indicator control failed");
        typeof(PrototypeCarController).GetField("braking",Hidden).SetValue(car,true); lights.RefreshLights(); Check(lights.BrakeLightsOn,"Brake signal failed");
        var center=(Renderer)typeof(NeonVehicleLightingSystem).GetField("centerBrake",Hidden).GetValue(lights);
        Check(center!=null && center.enabled,"Original center brake light missing");
        Capture(cam,"night-brake.png",new Vector3(-3.5f,1.5f,-5.4f),Vector3.zero);
        typeof(PrototypeCarController).GetField("braking",Hidden).SetValue(car,false);
        typeof(PrototypeCarController).GetField("displayReverse",Hidden).SetValue(car,true); lights.RefreshLights(); Check(lights.ReverseLightsOn,"Reverse signal failed");
        Capture(cam,"night-reverse.png",new Vector3(-3.5f,1.5f,-5.4f),Vector3.zero);
        typeof(PrototypeCarController).GetField("displayReverse",Hidden).SetValue(car,false);
        lights.ResetForVehicleSelection();
        body.isKinematic = false; body.position = new Vector3(0,.8f,200); body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; Physics.SyncTransforms();
        car.ClearDriverInput(); car.EngineRunning = true; yield return new WaitForSeconds(2); accelerate = true; yield return new WaitForSeconds(6); accelerate = false;
        int grounded=0; foreach(var wheel in car.wheels) if(wheel.collider.GetGroundHit(out _)) grounded++;
        frameTimes.Sort(); float total=0f; foreach(float t in frameTimes) total+=t;
        int slowCount=Mathf.Max(1,Mathf.CeilToInt(frameTimes.Count*.01f)); float slow=0f;
        for(int i=frameTimes.Count-slowCount;i<frameTimes.Count;i++) if(i>=0) slow+=frameTimes[i];
        float meanFps=total>0f?frameTimes.Count/total:0f, lowFps=slow>0f?slowCount/slow:0f;
        long workingSet=System.Diagnostics.Process.GetCurrentProcess().WorkingSet64;
        File.WriteAllText(Path.Combine(folder,"RESULT.txt"),"SpeedKmhAfter6s="+car.SpeedKmh+"\nGrounded="+grounded+"\nRecordingReady="+audio.Ready+"\nSupra900PlaybackReady="+bankAudio.PlaybackReady+"\nAllLightControls=True\nFrameSamples="+frameTimes.Count+"\nMeanFPS="+meanFps+"\nOnePercentLowFPS="+lowFps+"\nWorkingSetBytes="+workingSet+"\n");
        Check(car.SpeedKmh>10 && grounded>=2,"Supra did not drive");
        Debug.Log("SUPRA WINDOWS QA PASS"); Application.Quit(0);
    }
    void Capture(Camera camera,string file,Vector3 eye,Vector3 target,float fov=35f)
    {
        camera.transform.position=car.transform.TransformPoint(eye); camera.transform.LookAt(car.transform.TransformPoint(target)); camera.fieldOfView=fov; camera.nearClipPlane=.02f;
        var rt=new RenderTexture(1920,1080,24); camera.targetTexture=rt; camera.Render(); RenderTexture.active=rt;
        var tex=new Texture2D(1920,1080,TextureFormat.RGB24,false); tex.ReadPixels(new Rect(0,0,1920,1080),0,0); tex.Apply(); File.WriteAllBytes(Path.Combine(folder,file),tex.EncodeToPNG());
        RenderTexture.active=null; camera.targetTexture=null; Destroy(tex); Destroy(rt);
    }
}
