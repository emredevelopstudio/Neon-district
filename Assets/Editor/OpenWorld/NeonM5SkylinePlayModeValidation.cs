#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Uses isolated preferences and an in-memory copy of an existing full garage.
[InitializeOnLoad]
public static class NeonM5SkylinePlayModeValidation
{
    const string Key = "NeonM5SkylinePlayModeValidation.active";
    static NeonM5SkylinePlayModeValidation() { EditorApplication.playModeStateChanged += Changed; }
    public static void Run()
    {
        NeonPhase5AIsolatedPrefs.Begin(Key);
        EditorSceneManager.OpenScene(NeonOpenWorldEditor.ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            new GameObject("M5 and Skyline validation").AddComponent<NeonM5SkylinePlayModeRunner>();
        else if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Key, false))
            NeonPhase5AIsolatedPrefs.ReturnToEditMode(Key);
    }
    public static void Finish(bool pass) => NeonPhase5AIsolatedPrefs.Complete(Key, pass);
}

public sealed class NeonM5SkylinePlayModeRunner : MonoBehaviour
{
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    IEnumerator Start()
    {
        var test = Test();
        while (true)
        {
            bool more = false; Exception error = null;
            try { more = test.MoveNext(); } catch (Exception e) { error = e; }
            if (error != null) { Debug.LogError("M5 SKYLINE PLAYMODE FAIL " + error); NeonM5SkylinePlayModeValidation.Finish(false); yield break; }
            if (!more) yield break;
            yield return test.Current;
        }
    }

    IEnumerator Test()
    {
        var failures = new List<string>();
        yield return null; yield return null; yield return new WaitForFixedUpdate();
        var villa = FindFirstObjectByType<NeonMeditationVilla>();
        var car = FindFirstObjectByType<PrototypeCarController>();
        var collection = FindFirstObjectByType<GarageVehicleCollection>();
        Require(villa != null && car != null && collection != null, "scene systems missing");
        var transition = car.GetComponent<VillaGarageTransition>();
        var walker = car.GetComponent<GarageFirstPerson>();
        var selection = car.GetComponent<VillaVehicleSelection>();
        var menu = car.GetComponent<GarageVehicleUI>();
        var follow = FindFirstObjectByType<PrototypeFollowCamera>();
        Require(transition != null && walker != null && selection != null && menu != null && follow != null, "garage systems missing");
        string[] additions = { "bmw_m5_f90", "nissan_skyline_rb26" };
        foreach (string id in additions)
        {
            Require(Resources.Load<GameObject>(VillaVehicleSelection.ResourcePath(id)) != null, "model resource missing: " + id);
            bool owned = false; foreach (string value in collection.OwnedVehicleIds) if (value == id) owned = true;
            Require(owned, "vehicle not owned: " + id);
        }
        var previous = new NeonVillaGarageStorage.State();
        previous.homes.Add(new NeonVillaGarageStorage.Home { homeId = NeonMeditationVilla.PropertyId,
            vehicles = new List<string>{"bmw_m8_f92", "porsche_911_gt2_rs", "mercedes_s65_w222", "c63_coupe", "bmw_m4_f82", "bmw"} });
        NeonVillaGarageStorage.Restore(previous, collection.OwnedVehicleIds);
        var body = car.GetComponent<Rigidbody>();
        body.position = NeonMeditationVilla.Point(new Vector3(0, .8f, -21)); body.rotation = NeonMeditationVilla.Rotation;
        body.transform.SetPositionAndRotation(body.position, body.rotation);
        body.linearVelocity = NeonMeditationVilla.Rotation * Vector3.forward * .1f; Physics.SyncTransforms();
        yield return new WaitForFixedUpdate(); yield return null;
        Require(transition.InMeditation && walker.IsOnFoot && selection.IsInside, "could not enter second villa garage");
        Require(selection.ParkedCount == 5, "incorrect number of parked vehicles: " + selection.ParkedCount);
        foreach (string id in additions) Require(GameObject.Find("Villa parked - " + id) != null, "vehicle missing in garage: " + id);
        var snapshot = NeonVillaGarageStorage.Capture();
        Require(snapshot.skylineAndM5Added, "garage migration did not commit");
        var home = snapshot.homes.Find(h => h.homeId == NeonMeditationVilla.PropertyId);
        foreach (string id in previous.homes[0].vehicles) Require(home.vehicles.Contains(id), "old vehicle was lost: " + id);

        foreach (string id in additions)
        {
            var parked = GameObject.Find("Villa parked - " + id);
            Require(parked != null, "parked vehicle disappeared: " + id);
            bool reachable = false;
            foreach (Vector3 offset in new[]{new Vector3(-2.15f,0,0),new Vector3(2.15f,0,0),new Vector3(0,0,2.7f),new Vector3(0,0,-2.7f)})
            {
                Vector3 point = parked.transform.position + parked.transform.rotation * offset;
                point.y = parked.transform.position.y + .1f;
                if (walker.TryTransferFoot(point, parked.transform.rotation) && selection.IsVehicleReachable(id)) { reachable = true; break; }
            }
            Require(reachable, "vehicle unreachable " + id);
            Require(menu.TryOpenTarget(id), "vehicle menu did not open " + id);
            menu.PerformAction(0); yield return null; yield return new WaitForFixedUpdate(); yield return null;
            Require(selection.ActiveVehicleId == id && !walker.IsOnFoot, "could not select and enter " + id);
            var selected = car.transform.Find("Selected car - " + id);
            Require(selected != null, "selected visual missing " + id);
            Require(selected.GetComponentsInChildren<MeshRenderer>().Length > 0, "no visible meshes " + id);
            Require(follow.DriverEyeLocal.x * (id == "bmw_m5_f90" ? -1 : 1) > .2f, "driver seat on wrong side " + id);
            Capture(car.transform, follow.DriverEyeLocal, id, "-before-wipers");
            if (id == "bmw_m5_f90")
            {
                var visual = selected.GetComponent<M5F90Visuals>();
                var light = selected.GetComponent<M5F90Lighting>();
                var screen = selected.GetComponent<M5F90CockpitDisplay>();
                var instruments = selected.GetComponent<M5F90Instruments>();
                if (visual == null || visual.ConnectedWheelCount != 4) failures.Add("M5 wheels did not bind");
                if (visual == null || !visual.SteeringConnected) failures.Add("M5 steering wheel did not bind");
                if (visual == null || !visual.WipersConnected) failures.Add("M5 wipers did not bind");
                if (light == null || !light.Ready) failures.Add("M5 light surfaces did not bind");
                if (screen == null || !screen.Ready) failures.Add("M5 dashboard display did not bind");
                if (instruments == null || !instruments.Ready) failures.Add("M5 gauge pointers did not bind");
                if (instruments != null && instruments.Ready) CheckGauges(car, selected, instruments, "M5 F90 instrument pointer 1", "M5 F90 instrument pointer 0", failures);
                var blade = selected.Find("M5 F90 original wiper 0");
                if (blade == null) failures.Add("M5 wiper pivot missing");
                else
                {
                    Quaternion start = blade.localRotation; NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Fast);
                    float deadline = Time.realtimeSinceStartup + 2f, movement = 0;
                    while (Time.realtimeSinceStartup < deadline && movement <= 1f) { yield return null; movement = Mathf.Max(movement, Quaternion.Angle(start, blade.localRotation)); }
                    if (movement <= 1f) failures.Add("M5 wipers did not move when switched on");
                    Debug.Log("M5 WIPER MOTION degrees=" + movement);
                    Capture(car.transform, follow.DriverEyeLocal, id, "-wiping");
                    NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Off);
                    yield return new WaitForSeconds(1.3f);
                    Capture(car.transform, follow.DriverEyeLocal, id, "-wipers-parked");
                }
                Debug.Log("M5 TEST DETAILS wheels=" + (visual != null ? visual.ConnectedWheelCount : -1) + " steering=" + (visual != null && visual.SteeringConnected) + " wipers=" + (visual != null && visual.WipersConnected) + " lightSlots=" + (light != null ? light.SlotCount : -1) + " instruments=" + (instruments != null && instruments.Ready));
            }
            else
            {
                var visual = selected.GetComponent<SkylineRB26Visuals>();
                if (visual == null || visual.ConnectedWheelCount != 4) failures.Add("Skyline wheels did not bind");
                if (visual == null || !visual.SteeringConnected) failures.Add("Skyline steering wheel did not bind");
                if (visual == null || !visual.WipersConnected) failures.Add("Skyline wipers did not bind");
                if (visual == null || !visual.GaugesConnected) failures.Add("Skyline gauge pointers did not bind");
                else CheckGauges(car, selected, visual, "Skyline original tachometer needle", "Skyline original speedometer needle", failures);
                var lights = car.GetComponent<NeonVehicleLightingSystem>();
                Require(lights != null, "Skyline lights component missing");
                lights.SetControls(false,false,false,true,true); lights.RefreshLights();
                Require(lights.HeadlightsOn && lights.HighBeamOn, "Skyline headlight controls did not turn on");
                var rig = car.transform.Find("Vehicle lights");
                Require(rig != null, "Skyline lamp rig missing");
                foreach (string side in new[]{"Left ","Right "}) foreach (string kind in new[]{"low beam projector","high beam projector","tail","brake","reverse","front indicator","rear indicator"})
                {
                    var part = rig.Find(side+kind); var mf = part != null ? part.GetComponent<MeshFilter>() : null;
                    int count = mf != null && mf.sharedMesh != null ? mf.sharedMesh.vertexCount : 0;
                    Debug.Log("SKYLINE LIGHT " + side + kind + " vertices=" + count);
                    // This R34 has the reverse lamp on the left; the matching
                    // red unit on the right is the rear fog lamp.
                    if (count == 0 && !(side == "Right " && kind == "reverse")) failures.Add("Skyline light surface missing: " + side + kind);
                }
                var blade = selected.Find("Skyline original wiper pivot 0");
                if (blade == null) failures.Add("Skyline wiper pivot missing");
                else
                {
                    Quaternion start = blade.localRotation;
                    NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Fast);
                    float deadline = Time.realtimeSinceStartup + 2f, movement = 0;
                    while (Time.realtimeSinceStartup < deadline && movement <= 1f) { yield return null; movement = Mathf.Max(movement, Quaternion.Angle(start, blade.localRotation)); }
                    if (movement <= 1f) failures.Add("Skyline wipers did not move when switched on");
                    Debug.Log("SKYLINE WIPER MOTION degrees=" + movement);
                    Capture(car.transform, follow.DriverEyeLocal, id, "-wiping");
                    NeonWeatherSettings.SetWipers(NeonWeatherSettings.WiperMode.Off);
                    yield return new WaitForSeconds(1.3f);
                    Capture(car.transform, follow.DriverEyeLocal, id, "-wipers-parked");
                }
                Debug.Log("SKYLINE TEST DETAILS wheels=" + (visual != null ? visual.ConnectedWheelCount : -1) + " steering=" + (visual != null && visual.SteeringConnected) + " wipers=" + (visual != null && visual.WipersConnected) + " gauges=" + (visual != null && visual.GaugesConnected));
            }
            Capture(car.transform, follow.DriverEyeLocal, id);
            CaptureLighting(car, selected, id);
            Require(transition.TryCaptureInteriorState(out var save) && !save.onFoot, "seated save missing " + id);
            typeof(GarageFirstPerson).GetMethod("ExitCar", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(walker, null);
            yield return null;
            Require(walker.IsOnFoot, "could not exit " + id);
            Require(transition.TryRestoreInteriorState(save) && !walker.IsOnFoot, "could not restore seated " + id);
            typeof(GarageFirstPerson).GetMethod("ExitCar", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(walker, null);
            yield return null;
            Require(walker.IsOnFoot, "could not exit after restore " + id);
            Debug.Log("M5 SKYLINE PLAYMODE SELECT PASS " + id + " eye=" + follow.DriverEyeLocal);
        }
        Require(failures.Count == 0, string.Join("; ", failures));
        Debug.Log("M5 SKYLINE PLAYMODE PASS: migrated garage, both cars reachable, selectable, enterable and saveable");
        NeonM5SkylinePlayModeValidation.Finish(true);
    }

    static void CheckGauges(PrototypeCarController car, Transform model, Component component, string rpmName, string speedName, List<string> failures)
    {
        var rpm = model.Find(rpmName); var speed = model.Find(speedName);
        if (rpm == null || speed == null) { failures.Add("Gauge pivots missing: " + component.GetType().Name); return; }
        var field = typeof(PrototypeCarController).GetField("engineRpm", BindingFlags.Instance | BindingFlags.NonPublic);
        var update = component.GetType().GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
        var body = car.GetComponent<Rigidbody>();
        if (field == null || update == null || body == null) { failures.Add("Gauge test setup unavailable"); return; }
        float savedRpm = (float)field.GetValue(car); Vector3 savedVelocity = body.linearVelocity; bool running = car.EngineRunning, kinematic = body.isKinematic;
        RigidbodyConstraints constraints = body.constraints;
        try
        {
            body.isKinematic = false; body.constraints = RigidbodyConstraints.None; car.EngineRunning = true; field.SetValue(car, 1000f); body.linearVelocity = Vector3.zero; update.Invoke(component, null);
            Quaternion initialRpm = rpm.localRotation, initialSpeed = speed.localRotation;
            field.SetValue(car, 6000f); body.linearVelocity = car.transform.forward * (120f / 3.6f); update.Invoke(component, null);
            Debug.Log("GAUGE TEST PHYSICS kinematic=" + body.isKinematic + " constraints=" + body.constraints + " velocity=" + body.linearVelocity + " forward=" + car.transform.forward + " speed=" + car.SpeedKmh);
            if (Quaternion.Angle(initialRpm, rpm.localRotation) < 10f) failures.Add("RPM gauge did not respond: " + component.GetType().Name);
            if (Quaternion.Angle(initialSpeed, speed.localRotation) < 10f) failures.Add("Speed gauge did not respond: " + component.GetType().Name);
            Debug.Log("GAUGE MOTION PASS " + component.GetType().Name + " rpm=" + Quaternion.Angle(initialRpm, rpm.localRotation) + " speed=" + Quaternion.Angle(initialSpeed, speed.localRotation));
        }
        finally { field.SetValue(car, savedRpm); body.linearVelocity = savedVelocity; body.constraints = constraints; body.isKinematic = kinematic; car.EngineRunning = running; }
    }

    static void Capture(Transform target, Vector3 eye, string id, string suffix = "")
    {
        string dir = "Projektmaterial/M5-Skyline-Integration"; Directory.CreateDirectory(dir);
        var obj = new GameObject("QA camera"); var cam = obj.AddComponent<Camera>();
        cam.enabled = false; cam.allowHDR = false; cam.fieldOfView = 65f;
        cam.transform.position = target.TransformPoint(eye);
        cam.transform.rotation = target.rotation * Quaternion.Euler(3, 0, 0);
        var rt = new RenderTexture(1280,720,24); var tex = new Texture2D(1280,720,TextureFormat.RGB24,false);
        cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0,0,1280,720),0,0); tex.Apply();
        File.WriteAllBytes(Path.Combine(dir,id+"-cockpit"+suffix+".png"),tex.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null; Destroy(tex); Destroy(rt); Destroy(obj);
    }

    static void CaptureLighting(PrototypeCarController car, Transform model, string id)
    {
        var lights = car.GetComponent<NeonVehicleLightingSystem>(); var body = car.GetComponent<Rigidbody>();
        if (lights == null || body == null) return;
        var oldState = lights.CaptureState(); var oldPosition = body.position; var oldRotation = body.rotation;
        var braking = typeof(PrototypeCarController).GetField("braking", BindingFlags.Instance | BindingFlags.NonPublic);
        bool oldBraking = braking != null && (bool)braking.GetValue(car);
        var sunObject = new GameObject("Vehicle lighting audit sun"); var sun = sunObject.AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1.2f; sun.transform.rotation = Quaternion.Euler(45,-35,0);
        try
        {
            body.position = new Vector3(0,1000,0); body.rotation = Quaternion.identity;
            car.transform.SetPositionAndRotation(body.position,body.rotation); Physics.SyncTransforms();
            lights.ResetForVehicleSelection(); lights.SetControls(false,false,false,true,false); lights.RefreshLights();
            var special = model.GetComponent<M5F90Lighting>();
            var late = special != null ? typeof(M5F90Lighting).GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic) : null;
            if (special != null) late?.Invoke(special,null);
            CaptureExterior(car.transform,id,"front-low",new Vector3(0,.55f,7),new Vector3(0,-.12f,1.5f));
            CaptureExterior(car.transform,id,"rear-tail",new Vector3(0,.45f,-7),new Vector3(0,-.12f,-1.5f));
            if (braking != null)
            {
                braking.SetValue(car,true); lights.RefreshLights(); if (special != null) late?.Invoke(special,null);
                CaptureExterior(car.transform,id,"rear-brake",new Vector3(0,.45f,-7),new Vector3(0,-.12f,-1.5f));
            }
        }
        finally
        {
            if (braking != null) braking.SetValue(car,oldBraking);
            body.position=oldPosition; body.rotation=oldRotation; car.transform.SetPositionAndRotation(oldPosition,oldRotation); Physics.SyncTransforms();
            lights.RestoreState(oldState); Destroy(sunObject);
        }
    }
    static void CaptureExterior(Transform target,string id,string name,Vector3 eye,Vector3 look)
    {
        string dir="Projektmaterial/M5-Skyline-Integration"; Directory.CreateDirectory(dir);
        var obj=new GameObject("QA exterior camera");var cam=obj.AddComponent<Camera>();cam.enabled=false;cam.allowHDR=false;
        cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.06f,.12f,.16f);cam.fieldOfView=34;
        cam.transform.position=target.TransformPoint(eye);cam.transform.LookAt(target.TransformPoint(look));
        var rt=new RenderTexture(1280,720,24);var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);cam.targetTexture=rt;cam.Render();
        RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();
        File.WriteAllBytes(Path.Combine(dir,id+"-"+name+".png"),tex.EncodeToPNG());
        RenderTexture.active=null;cam.targetTexture=null;Destroy(tex);Destroy(rt);Destroy(obj);
    }
}
#endif
