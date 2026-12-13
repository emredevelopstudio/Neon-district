#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PlayerPrefs = NeonEditorTestPlayerPrefs;

[InitializeOnLoad]
public static class NeonChironValidation
{
    const string Flag = "NeonChironValidation.Running";
    const string Active = "NeonDistrict.Garage.ActiveVehicle.v1", Owned = "NeonDistrict.Garage.OwnedVehicles.v1";
    static NeonChironValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        foreach (string key in new[] { Active, Owned })
        { SessionState.SetString(Flag + key, PlayerPrefs.GetString(key, "")); SessionState.SetBool(Flag + key + "exists", PlayerPrefs.HasKey(key)); }
        PlayerPrefs.SetString(Active,"bmw");
        PlayerPrefs.SetString(Owned,"{\"vehicleIds\":[\"bmw\",\"c63_coupe\",\"bmw_m4_f82\",\"bmw_m4_g82\",\"lamborghini_svj\"]}");
        SessionState.SetBool(Flag, true);
        EditorSceneManager.OpenScene("Assets/OpenWorld/NeonDistrictOpenWorld.unity");
        EditorApplication.isPlaying = true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag,false))
            new GameObject("Chiron verification").AddComponent<NeonChironValidationRunner>();
    }
    public static void Restore()
    {
        foreach (string key in new[] { Active, Owned })
        { if (SessionState.GetBool(Flag+key+"exists",false)) PlayerPrefs.SetString(key,SessionState.GetString(Flag+key,"")); else PlayerPrefs.DeleteKey(key); }
        SessionState.SetBool(Flag,false);
    }
}

[DefaultExecutionOrder(20000)]
public sealed class NeonChironValidationRunner : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    PrototypeCarController car;
    bool driving, done;
    float started;
    int grounded;
    IEnumerator Start()
    {
        started = Time.realtimeSinceStartup;
        yield return null; yield return new WaitForSeconds(2);
        car = FindFirstObjectByType<PrototypeCarController>();
        var villa = FindFirstObjectByType<VillaGarageTransition>();
        var walker = FindFirstObjectByType<GarageFirstPerson>();
        var selection = FindFirstObjectByType<VillaVehicleSelection>();
        if (car == null || villa == null || walker == null || selection == null) { Finish(false,"missing scene components"); yield break; }
        if (!villa.EnterVilla()) { Finish(false,"garage entry failed"); yield break; }
        yield return new WaitForSeconds(1);
        var parked = GameObject.Find("Villa parked - bugatti_chiron");
        if (parked == null) { Finish(false,"Chiron not granted/displayed in existing collection"); yield break; }
        int wheelCount=0; foreach (Transform t in parked.GetComponentsInChildren<Transform>()) if (t.name.StartsWith("wheel mesh") || t.name == "wheel") wheelCount++;
        if (wheelCount != 4) { Finish(false,"expected four wheel meshes, got="+wheelCount); yield break; }
        var character = walker.PlayerTransform.GetComponent<CharacterController>();
        character.enabled=false; character.transform.position=parked.transform.position+new Vector3(-1.9f,.1f,0); character.enabled=true;
        Physics.SyncTransforms();
        if (!walker.TryEnterNearbyVehicle() || selection.ActiveVehicleId != "bugatti_chiron" || walker.IsOnFoot) { Finish(false,"garage selection and entry failed"); yield break; }
        yield return null;
        var visuals=car.GetComponentInChildren<ChironVehicleVisuals>(); var audio=car.GetComponent<ChironEngineAudio>();
        var follow=FindFirstObjectByType<PrototypeFollowCamera>();
        if (visuals == null || !visuals.Ready || audio == null || !audio.Ready || follow.ForceChaseView) { Finish(false,"visual/audio/cockpit binding failed"); yield break; }
        Debug.Log("CHIRON_BINDINGS_PASS four wheels, cockpit wheel, speed needle, digital instruments, W16 clips, selectable cockpit");
        Capture(car.transform.TransformPoint(new Vector3(-3.8f,1.1f,4.8f)),car.transform.position+Vector3.up*.0f,42,"Chiron-Garage");
        Capture(car.transform.TransformPoint(follow.DriverEyeLocal), car.transform.TransformPoint(follow.DriverEyeLocal+new Vector3(0,-.06f,1)),65,"Chiron-Cockpit-Stand");
        visuals.UpdateReadings(120,4200,"4");
        if (visuals.DisplayedSpeed!=120 || visuals.DisplayedGear!="4" || visuals.DisplayedRpm!=4200) { Finish(false,"live display values failed"); yield break; }
        Capture(car.transform.TransformPoint(follow.DriverEyeLocal),car.transform.TransformPoint(follow.DriverEyeLocal+new Vector3(0,-.06f,1)),65,"Chiron-Cockpit-120");
        Transform steering=null; foreach (Transform t in visuals.GetComponentsInChildren<Transform>()) if(t.name=="steering_Pivot") steering=t;
        Quaternion steered=steering.localRotation;
        typeof(PrototypeCarController).GetField("currentSteeringAngle",Private).SetValue(car,20f);
        for(int i=0;i<20;i++) visuals.SendMessage("LateUpdate");
        if(Quaternion.Angle(steered,steering.localRotation)<5) { Finish(false,"steering wheel did not animate"); yield break; }
        Debug.Log("CHIRON_INSTRUMENTS_PASS speed=120 gear=4 rpm=4200; steering wheel responds");
        Capture(car.transform.TransformPoint(follow.DriverEyeLocal),car.transform.TransformPoint(follow.DriverEyeLocal+new Vector3(0,-.06f,1)),65,"Chiron-Cockpit-Lenken");
        if (!villa.LeaveVilla()) { Finish(false,"regular garage exit failed"); yield break; }
        yield return null;
        var body=car.GetComponent<Rigidbody>();
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube); floor.name="Chiron temporary drive floor";
        floor.transform.position=new Vector3(150,19.75f,150); floor.transform.localScale=new Vector3(100,.5f,100);
        body.isKinematic=false; body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero;
        body.position=new Vector3(150,20.8f,125); body.rotation=Quaternion.identity;
        body.transform.SetPositionAndRotation(body.position,body.rotation); Physics.SyncTransforms(); body.WakeUp();
        car.EngineRunning=true;
        yield return new WaitForSeconds(1.5f);
        Vector3 origin=body.position; driving=true;
        yield return new WaitForSeconds(3); driving=false;
        float speed=car.SpeedKmh, distance=Vector3.Distance(body.position,origin);
        if(grounded==0 || speed<5 || distance<3 || audio.DrivenRpm<850 || visuals.DisplayedSpeed<3) { Finish(false,"driving failed speed="+speed+" distance="+distance+" ground="+grounded+" rpm="+audio.DrivenRpm); yield break; }
        Debug.Log("CHIRON_DRIVE_PASS speed="+speed+" km/h distance="+distance+" m grounded="+grounded+" rpm="+audio.DrivenRpm);
        car.EngineRunning=false; yield return null; yield return null;
        if(audio.DrivenRpm>1 || visuals.DisplayedRpm>1) { Finish(false,"engine stop telemetry failed"); yield break; }
        Finish(true,"garage grant/entry, four-wheel drive animation, cockpit, live speed/rpm/gear, steering, engine stop; silent test, no listening assessment");
    }
    void LateUpdate()
    {
        if(!driving || car==null) return;
        var type=typeof(PrototypeCarController);
        type.GetField("throttle",Private).SetValue(car,1f); type.GetField("steering",Private).SetValue(car,0f);
        type.GetField("braking",Private).SetValue(car,false); type.GetField("handbraking",Private).SetValue(car,false);
    }
    void FixedUpdate()
    { if(driving && car!=null) foreach(var w in car.wheels) if(w.collider.GetGroundHit(out _)) { grounded++; break; } }
    void Update() { if(!done && Time.realtimeSinceStartup-started>180) Finish(false,"timeout"); }
    void Capture(Vector3 position,Vector3 target,float fov,string name)
    {
        var node=new GameObject("Chiron capture camera"); var camera=node.AddComponent<Camera>();
        camera.enabled=false; camera.nearClipPlane=.025f; camera.farClipPlane=100; camera.fieldOfView=fov;
        node.transform.position=position; node.transform.LookAt(target);
        var texture=new RenderTexture(1600,900,24); camera.targetTexture=texture; camera.Render();
        var previous=RenderTexture.active; RenderTexture.active=texture;
        var png=new Texture2D(1600,900,TextureFormat.RGB24,false); png.ReadPixels(new Rect(0,0,1600,900),0,0); png.Apply();
        Directory.CreateDirectory("Projektmaterial/Vorschauen"); File.WriteAllBytes("Projektmaterial/Vorschauen/"+name+".png",png.EncodeToPNG());
        RenderTexture.active=previous; camera.targetTexture=null; Destroy(png); texture.Release(); Destroy(texture); Destroy(node);
    }
    void Finish(bool success,string detail)
    {
        if(done)return; done=true; driving=false; NeonChironValidation.Restore();
        Debug.Log("CHIRON_VALIDATION_"+(success?"PASS ":"FAIL ")+detail);
        EditorApplication.Exit(success?0:1);
    }
}
#endif
